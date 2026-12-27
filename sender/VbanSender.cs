using System.Net;
using System.Net.Sockets;
using System.Text;
using NAudio.Wave;

namespace WifiAudio.Sender;

public enum PairState { Stopped, Unverified, Searching, Paired, Lost }

/// <summary>
/// Captura dos canales de un driver ASIO y los envía como stream VBAN (PCM 24 bits, estéreo).
/// </summary>
public sealed class VbanSender : IDisposable
{
    private const int FramesPerPacket = 128;                    // 128 * 2 canales * 3 bytes = 768 bytes de audio
    private const int Channels = 2;
    private const int HeaderSize = 28;

    private AsioOut? _asio;
    private UdpClient? _udp;
    private readonly byte[] _packet = new byte[HeaderSize + FramesPerPacket * Channels * 3];
    private readonly float[] _acc = new float[FramesPerPacket * Channels];
    private float[] _tmp = Array.Empty<float>();
    private int _accCount;
    private uint _counter;
    private int _first0;                                        // canal inicial, base 0
    private long _lastAudioTick;

    // Emparejamiento: el plugin de OBS responde con paquetes "WACK" al origen de los paquetes VBAN.
    private CancellationTokenSource? _cts;
    private long _lastAck;
    private long _startTick;
    private bool _verify;
    private string _streamName = "";

    public volatile float PeakL;
    public volatile float PeakR;

    public bool Running { get; private set; }
    public int MsSinceLastAudio => (int)(Environment.TickCount64 - Interlocked.Read(ref _lastAudioTick));

    public PairState Pairing
    {
        get
        {
            if (!Running) return PairState.Stopped;
            if (!_verify) return PairState.Unverified;
            long now = Environment.TickCount64;
            long ack = Interlocked.Read(ref _lastAck);
            if (ack == 0) return now - _startTick < 4000 ? PairState.Searching : PairState.Lost;
            return now - ack <= 2000 ? PairState.Paired : PairState.Lost;
        }
    }

    public static string[] DriverNames() => AsioOut.GetDriverNames();

    public void Start(Settings s)
    {
        Stop();
        if (string.IsNullOrWhiteSpace(s.Driver))
            throw new InvalidOperationException("Selecciona un driver ASIO.");

        // Destino
        IPAddress? ip;
        if (!IPAddress.TryParse(s.TargetIp.Trim(), out ip))
        {
            ip = Dns.GetHostAddresses(s.TargetIp.Trim()).FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork);
            if (ip == null)
                throw new InvalidOperationException("IP de destino no válida.");
        }

        _first0 = Math.Max(0, s.FirstChannel - 1);
        int srIndex = s.SampleRate switch
        {
            44100 => 16,
            48000 => 3,
            _ => throw new InvalidOperationException("Frecuencia no soportada (usa 44100 o 48000).")
        };

        // Cabecera VBAN fija (se actualiza solo el contador de trama)
        Array.Clear(_packet);
        Encoding.ASCII.GetBytes("VBAN").CopyTo(_packet, 0);
        _packet[4] = (byte)srIndex;                              // sub-protocolo 0 (audio) + índice de frecuencia
        _packet[5] = FramesPerPacket - 1;
        _packet[6] = Channels - 1;
        _packet[7] = 2;                                          // PCM entero de 24 bits
        var name = Encoding.ASCII.GetBytes(s.StreamName.Length > 16 ? s.StreamName[..16] : s.StreamName);
        Array.Copy(name, 0, _packet, 8, name.Length);
        _counter = 0;
        _accCount = 0;

        _udp = new UdpClient();
        _udp.Connect(ip, s.Port);
        try
        {
            // Evita que un "puerto inalcanzable" (OBS aún no escucha) rompa los envíos siguientes.
            _udp.Client.IOControl((IOControlCode)(-1744830452), new byte[] { 0 }, null);
        }
        catch { /* no crítico */ }

        _streamName = s.StreamName.Length > 16 ? s.StreamName[..16] : s.StreamName;
        _verify = s.VerifyPairing;
        _startTick = Environment.TickCount64;
        Interlocked.Exchange(ref _lastAck, 0);
        _cts = new CancellationTokenSource();
        var udpForAck = _udp;
        var token = _cts.Token;
        _ = Task.Run(() => AckLoop(udpForAck, token));

        try
        {
            var asio = new AsioOut(s.Driver);
            _asio = asio;
            int needed = _first0 + Channels;
            if (asio.DriverInputChannelCount < needed)
                throw new InvalidOperationException(
                    $"El driver solo ofrece {asio.DriverInputChannelCount} entradas y se necesitan {needed}.");

            asio.AudioAvailable += OnAudio;
            asio.InitRecordAndPlayback(null, needed, s.SampleRate);
            Interlocked.Exchange(ref _lastAudioTick, Environment.TickCount64);
            asio.Play();
            Running = true;
        }
        catch
        {
            Stop();
            throw;
        }
    }

    private void OnAudio(object? sender, AsioAudioAvailableEventArgs e)
    {
        try
        {
            Interlocked.Exchange(ref _lastAudioTick, Environment.TickCount64);
            int ch = e.InputBuffers.Length;
            int frames = e.SamplesPerBuffer;
            int total = frames * ch;
            if (_tmp.Length < total) _tmp = new float[total];
            e.GetAsInterleavedSamples(_tmp);

            float pl = 0, pr = 0;
            for (int i = 0; i < frames; i++)
            {
                float l = _tmp[i * ch + _first0];
                float r = _tmp[i * ch + _first0 + 1];
                pl = Math.Max(pl, Math.Abs(l));
                pr = Math.Max(pr, Math.Abs(r));
                _acc[_accCount++] = l;
                _acc[_accCount++] = r;
                if (_accCount == _acc.Length)
                {
                    SendPacket();
                    _accCount = 0;
                }
            }
            if (pl > PeakL) PeakL = pl;
            if (pr > PeakR) PeakR = pr;
        }
        catch
        {
            // Nunca dejar escapar excepciones al hilo del driver ASIO.
        }
    }

    private async Task AckLoop(UdpClient udp, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                var r = await udp.ReceiveAsync(ct);
                if (IsAckForUs(r.Buffer))
                    Interlocked.Exchange(ref _lastAck, Environment.TickCount64);
            }
            catch (OperationCanceledException) { break; }
            catch (ObjectDisposedException) { break; }
            catch (SocketException)
            {
                try { await Task.Delay(100, ct); } catch { break; }
            }
            catch { break; }
        }
    }

    /// <summary>Formato del acuse: "WACK", versión 1, banderas, nombre (16 bytes), contador (uint32).</summary>
    private bool IsAckForUs(byte[] b)
    {
        if (b.Length < 26 || b[0] != (byte)'W' || b[1] != (byte)'A' || b[2] != (byte)'C' || b[3] != (byte)'K' || b[4] != 1)
            return false;
        string name = Encoding.ASCII.GetString(b, 6, 16).TrimEnd('\0');
        return name == _streamName;
    }

    private void SendPacket()
    {
        BitConverter.TryWriteBytes(_packet.AsSpan(24, 4), _counter++);
        int p = HeaderSize;
        for (int i = 0; i < _acc.Length; i++)
        {
            int v = (int)Math.Round(Math.Clamp(_acc[i], -1f, 1f) * 8388607f);
            _packet[p++] = (byte)v;
            _packet[p++] = (byte)(v >> 8);
            _packet[p++] = (byte)(v >> 16);
        }
        try { _udp?.Send(_packet, p); }
        catch { /* red caída o receptor ausente: se ignora y se sigue enviando */ }
    }

    public void Stop()
    {
        Running = false;
        try { _cts?.Cancel(); } catch { }
        try { _cts?.Dispose(); } catch { }
        _cts = null;
        try { _asio?.Stop(); } catch { }
        try { if (_asio != null) _asio.AudioAvailable -= OnAudio; } catch { }
        try { _asio?.Dispose(); } catch { }
        _asio = null;
        try { _udp?.Dispose(); } catch { }
        _udp = null;
        PeakL = PeakR = 0;
    }

    public void Dispose() => Stop();
}
