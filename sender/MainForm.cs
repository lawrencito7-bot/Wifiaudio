using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace WifiAudio.Sender;

public sealed class MainForm : Form
{
    private readonly Settings _cfg = Settings.Load();
    private readonly VbanSender _tx = new();

    private readonly ComboBox _console = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly ComboBox _driver = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly ComboBox _source = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly Label _note = new() { AutoSize = true, MaximumSize = new Size(300, 0), ForeColor = Color.DimGray };
    private readonly Button _help = new() { Text = "¿Cómo asigno Main o un bus en la consola?", AutoSize = true };
    private readonly TextBox _ip = new();
    private readonly TextBox _name = new() { MaxLength = 16 };
    private readonly NumericUpDown _port = new() { Minimum = 1024, Maximum = 65535 };
    private readonly ComboBox _rate = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly CheckBox _verify = new() { Text = "Verificar emparejamiento con el plugin de OBS", AutoSize = true };
    private readonly CheckBox _autoStream = new() { Text = "Transmitir automáticamente al abrir", AutoSize = true };
    private readonly CheckBox _winStart = new() { Text = "Iniciar con Windows (minimizado)", AutoSize = true };
    private readonly ProgressBar _meterL = new() { Minimum = 0, Maximum = 100 };
    private readonly ProgressBar _meterR = new() { Minimum = 0, Maximum = 100 };
    private readonly Led _led = new();
    private readonly Label _pairText = new() { AutoSize = true, MaximumSize = new Size(300, 0), Text = "Detenido", Anchor = AnchorStyles.Left };
    private readonly Button _btn = new() { Text = "Iniciar transmisión", Height = 38 };
    private readonly Label _status = new() { AutoSize = true, MaximumSize = new Size(420, 0), Text = "Detenido" };

    private readonly NotifyIcon _tray = new();
    private readonly System.Windows.Forms.Timer _uiTimer = new() { Interval = 50 };
    private readonly System.Windows.Forms.Timer _retryTimer = new() { Interval = 5000 };
    private readonly Dictionary<Color, Icon> _icons = new();

    private readonly bool _startMinimized;
    private bool _wantRunning;
    private bool _loading;
    private PairState? _shownState;

    public MainForm(bool startMinimized)
    {
        _startMinimized = startMinimized;

        Text = "WiFi Audio – Consola → VBAN";
        ClientSize = new Size(480, 640);
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;

        BuildLayout();
        LoadToUi();
        ApplyPairState(PairState.Stopped);

        _console.SelectedIndexChanged += (_, _) => OnConsoleChanged();
        _help.Click += (_, _) => ShowHelp();
        _btn.Click += (_, _) => Toggle();
        _uiTimer.Tick += (_, _) => OnUiTick();
        _retryTimer.Tick += (_, _) =>
        {
            if (_wantRunning && !_tx.Running && TryStart()) UpdateButton();
        };

        var menu = new ContextMenuStrip();
        menu.Items.Add("Abrir", null, (_, _) => RestoreFromTray());
        menu.Items.Add("Salir", null, (_, _) => Close());
        _tray.ContextMenuStrip = menu;
        _tray.DoubleClick += (_, _) => RestoreFromTray();

        Resize += (_, _) =>
        {
            if (WindowState == FormWindowState.Minimized)
            {
                Hide();
                _tray.Visible = true;
            }
        };

        Shown += (_, _) =>
        {
            _uiTimer.Start();
            _retryTimer.Start();
            if (_cfg.AutoStream)
            {
                _wantRunning = true;
                TryStart();
                UpdateButton();
            }
            if (_startMinimized) WindowState = FormWindowState.Minimized;
        };
    }

    // ------------------------------------------------------------------ interfaz
    private void BuildLayout()
    {
        var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Padding = new Padding(14) };
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150));
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        int row = 0;
        void Add(string label, Control c)
        {
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            t.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 8, 0, 8) }, 0, row);
            c.Dock = (c is Label || c is Button || c is Led) ? DockStyle.None : DockStyle.Fill;
            c.Margin = new Padding(3, 5, 3, 5);
            t.Controls.Add(c, 1, row);
            row++;
        }
        void AddWide(Control c)
        {
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            c.Margin = new Padding(3, 5, 3, 5);
            t.Controls.Add(c, 0, row);
            t.SetColumnSpan(c, 2);
            row++;
        }

        Add("Consola:", _console);
        Add("Driver ASIO (PC 1):", _driver);
        Add("Fuente a transmitir:", _source);
        AddWide(_note);
        AddWide(_help);
        Add("IP de la PC de OBS:", _ip);
        Add("Nombre del stream:", _name);
        Add("Puerto UDP:", _port);
        Add("Frecuencia (Hz):", _rate);
        AddWide(_verify);
        AddWide(_autoStream);
        AddWide(_winStart);
        Add("Nivel L:", _meterL);
        Add("Nivel R:", _meterR);

        var pairPanel = new FlowLayoutPanel { AutoSize = true, WrapContents = false, FlowDirection = FlowDirection.LeftToRight };
        _led.Margin = new Padding(0, 0, 8, 0);
        pairPanel.Controls.Add(_led);
        pairPanel.Controls.Add(_pairText);
        Add("Emparejamiento:", pairPanel);

        _btn.Dock = DockStyle.Fill;
        AddWide(_btn);
        AddWide(_status);

        Controls.Add(t);
    }

    private void LoadToUi()
    {
        _loading = true;

        string[] drivers;
        try { drivers = VbanSender.DriverNames(); }
        catch { drivers = Array.Empty<string>(); }
        _driver.Items.AddRange(drivers);

        _console.Items.AddRange(ConsoleProfile.All);
        ConsoleProfile? profile = ConsoleProfile.All.FirstOrDefault(p => p.Name == _cfg.Console);
        if (profile == null)
        {
            // Primera vez: se adivina la consola a partir de los drivers ASIO instalados.
            profile = ConsoleProfile.All
                .Where(p => p.DriverHints.Length > 0)
                .FirstOrDefault(p => drivers.Any(d => MatchesHint(d, p)))
                ?? ConsoleProfile.All[0];
        }
        _console.SelectedItem = profile;
        FillSources(profile, _cfg.FirstChannel);

        string pick = _cfg.Driver;
        if (string.IsNullOrEmpty(pick) || !drivers.Contains(pick))
            pick = drivers.FirstOrDefault(d => MatchesHint(d, profile)) ?? drivers.FirstOrDefault() ?? "";
        if (pick != "") _driver.SelectedItem = pick;

        _ip.Text = _cfg.TargetIp;
        _name.Text = _cfg.StreamName;
        _port.Value = Math.Clamp(_cfg.Port, 1024, 65535);
        _rate.Items.AddRange(new object[] { "44100", "48000" });
        _rate.SelectedItem = _cfg.SampleRate == 44100 ? "44100" : "48000";
        _verify.Checked = _cfg.VerifyPairing;
        _autoStream.Checked = _cfg.AutoStream;
        _winStart.Checked = _cfg.WindowsStartup;

        _loading = false;
    }

    private static bool MatchesHint(string driver, ConsoleProfile p) =>
        p.DriverHints.Any(h => driver.Contains(h, StringComparison.OrdinalIgnoreCase));

    private void FillSources(ConsoleProfile p, int preferredFirstChannel)
    {
        _source.Items.Clear();
        _source.Items.AddRange(p.Sources);
        _source.SelectedItem = p.Sources.FirstOrDefault(s => s.FirstChannel == preferredFirstChannel) ?? p.Sources[0];
        _note.Text = p.Note;
    }

    private void OnConsoleChanged()
    {
        if (_loading || _console.SelectedItem is not ConsoleProfile p) return;
        FillSources(p, -1); // al cambiar de consola se vuelve a la fuente recomendada
        var driver = _driver.Items.Cast<string>().FirstOrDefault(d => MatchesHint(d, p));
        if (driver != null) _driver.SelectedItem = driver;
    }

    private void ShowHelp()
    {
        if (_console.SelectedItem is ConsoleProfile p)
            MessageBox.Show(p.Help, "Cómo elegir la mezcla en " + p.Name, MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private void SaveFromUi()
    {
        if (_console.SelectedItem is ConsoleProfile p) _cfg.Console = p.Name;
        _cfg.Driver = _driver.SelectedItem as string ?? "";
        if (_source.SelectedItem is SourceOption so) _cfg.FirstChannel = so.FirstChannel;
        _cfg.TargetIp = _ip.Text.Trim();
        _cfg.StreamName = string.IsNullOrWhiteSpace(_name.Text) ? "XR18LR" : _name.Text.Trim();
        _cfg.Port = (int)_port.Value;
        _cfg.SampleRate = int.Parse((string)(_rate.SelectedItem ?? "48000"));
        _cfg.VerifyPairing = _verify.Checked;
        _cfg.AutoStream = _autoStream.Checked;
        _cfg.WindowsStartup = _winStart.Checked;
        _cfg.Save();
        SetWindowsStartup(_cfg.WindowsStartup);
    }

    // ------------------------------------------------------------------ transmisión
    private void Toggle()
    {
        if (_tx.Running || _wantRunning)
        {
            _wantRunning = false;
            _tx.Stop();
            SetStatus("Detenido");
        }
        else
        {
            _wantRunning = true;
            TryStart();
        }
        UpdateButton();
    }

    private bool TryStart()
    {
        SaveFromUi();
        try
        {
            _tx.Start(_cfg);
            SetStatus($"Transmitiendo a {_cfg.TargetIp}:{_cfg.Port}  (stream '{_cfg.StreamName}')");
            return true;
        }
        catch (Exception ex)
        {
            SetStatus("Error: " + ex.Message + "  – reintentando cada 5 s");
            return false;
        }
    }

    private void UpdateButton() =>
        _btn.Text = (_tx.Running || _wantRunning) ? "Detener transmisión" : "Iniciar transmisión";

    private void OnUiTick()
    {
        float l = _tx.PeakL, r = _tx.PeakR;
        _tx.PeakL = 0;
        _tx.PeakR = 0;
        _meterL.Value = ToPercent(l);
        _meterR.Value = ToPercent(r);

        // Vigilancia: si el driver deja de entregar audio (consola apagada / USB desconectado), se reintenta.
        if (_tx.Running && _tx.MsSinceLastAudio > 3000)
        {
            _tx.Stop();
            SetStatus("El driver dejó de entregar audio – reintentando…");
            UpdateButton();
        }

        ApplyPairState(_tx.Pairing);
    }

    private static int ToPercent(float peak)
    {
        if (peak <= 0.001f) return 0;
        double db = 20 * Math.Log10(peak);
        return (int)Math.Clamp((db + 60) / 60 * 100, 0, 100);
    }

    // ------------------------------------------------------------------ luz de emparejamiento
    private static readonly Color Green = Color.FromArgb(46, 204, 64);
    private static readonly Color Red = Color.FromArgb(255, 65, 54);
    private static readonly Color Amber = Color.FromArgb(255, 176, 0);

    private void ApplyPairState(PairState st)
    {
        if (_shownState == st) return;
        _shownState = st;

        (Color color, string text) = st switch
        {
            PairState.Paired => (Green, $"Emparejado con OBS ({_cfg.TargetIp})"),
            PairState.Lost => (Red, "Sin conexión con OBS (¿plugin activo, IP/puerto/nombre correctos?)"),
            PairState.Searching => (Amber, "Buscando el plugin de OBS…"),
            PairState.Unverified => (Color.Gray, "Transmitiendo (emparejamiento no verificado)"),
            _ => (Color.Gray, "Detenido"),
        };
        _led.LedColor = color;
        _pairText.Text = text;

        var icon = IconFor(color);
        Icon = icon;
        _tray.Icon = icon;
        string tip = "WiFi Audio – " + text;
        _tray.Text = tip.Length > 63 ? tip[..63] : tip;
    }

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr handle);

    private Icon IconFor(Color color)
    {
        if (_icons.TryGetValue(color, out var cached)) return cached;
        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);
            using var fill = new SolidBrush(color);
            g.FillEllipse(fill, 3, 3, 26, 26);
            using var pen = new Pen(Color.FromArgb(170, 0, 0, 0), 2);
            g.DrawEllipse(pen, 3, 3, 26, 26);
        }
        IntPtr h = bmp.GetHicon();
        using var temp = Icon.FromHandle(h);
        var icon = (Icon)temp.Clone();
        DestroyIcon(h);
        _icons[color] = icon;
        return icon;
    }

    // ------------------------------------------------------------------ varios
    private void SetStatus(string text) => _status.Text = text;

    private void RestoreFromTray()
    {
        Show();
        WindowState = FormWindowState.Normal;
        Activate();
        _tray.Visible = false;
    }

    private static void SetWindowsStartup(bool on)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true);
            if (key == null) return;
            if (on) key.SetValue("WifiAudioSender", $"\"{Environment.ProcessPath}\" --minimized");
            else key.DeleteValue("WifiAudioSender", false);
        }
        catch { /* sin permisos: se ignora */ }
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        _uiTimer.Stop();
        _retryTimer.Stop();
        _tx.Dispose();
        _tray.Visible = false;
        _tray.Dispose();
        base.OnFormClosing(e);
    }
}
