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
    private readonly Button _refreshDrivers = new() { Text = "Actualizar lista", AutoSize = true };
    private readonly Button _diag = new() { Text = "Diagnóstico ASIO", AutoSize = true };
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
    private readonly Label _status = new() { AutoSize = true, MaximumSize = new Size(440, 0), Text = "Detenido" };

    private readonly CheckBox _autoUpdate = new() { Text = "Instalar actualizaciones automáticamente", AutoSize = true };
    private readonly Button _checkUpdate = new() { Text = "Buscar actualizaciones", AutoSize = true };
    private readonly Button _installNow = new() { Text = "Actualizar ahora", AutoSize = true, Visible = false };
    private readonly Label _updateText = new() { AutoSize = true, MaximumSize = new Size(440, 0), Text = "Versión " + Updater.CurrentText };
    private readonly System.Windows.Forms.Timer _updateTimer = new() { Interval = 4000 };
    private UpdateInfo? _pending;
    private bool _firstUpdateCheck = true;
    private bool _updating;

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
        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScroll = true;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;

        BuildLayout();
        LoadToUi();
        ApplyPairState(PairState.Stopped);

        _console.SelectedIndexChanged += (_, _) => OnConsoleChanged();
        _help.Click += (_, _) => ShowHelp();
        _autoUpdate.CheckedChanged += (_, _) => { if (!_loading) SaveFromUi(); };
        _checkUpdate.Click += async (_, _) => await CheckForUpdatesAsync(manual: true, atStartup: false);
        _installNow.Click += async (_, _) => await ApplyUpdateAsync();
        _updateTimer.Tick += async (_, _) =>
        {
            bool first = _firstUpdateCheck;
            _firstUpdateCheck = false;
            _updateTimer.Interval = 6 * 60 * 60 * 1000; // luego, cada 6 horas
            await CheckForUpdatesAsync(manual: false, atStartup: first);
        };
        _refreshDrivers.Click += (_, _) => RefreshDrivers();
        _diag.Click += (_, _) => ShowDiagnostics();
        _btn.Click += (_, _) => Toggle();
        _uiTimer.Tick += (_, _) => OnUiTick();
        _retryTimer.Tick += (_, _) =>
        {
            if (_driver.Items.Count == 0 && !_tx.Running)
            {
                RefreshDrivers();
                if (_driver.Items.Count == 0) return;
            }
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
            _updateTimer.Start();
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
    private TableLayoutPanel _table = null!;

    private void BuildLayout()
    {
        var t = _table = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Dock = DockStyle.None,
            ColumnCount = 2,
            Padding = new Padding(12),
            MinimumSize = new Size(470, 0),
        };
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 140));
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        int row = 0;
        void Add(string label, Control c)
        {
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            t.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 5, 0, 5) }, 0, row);
            c.Dock = (c is Label || c is Button || c is Led || c is FlowLayoutPanel) ? DockStyle.None : DockStyle.Fill;
            c.Margin = new Padding(3, 3, 3, 3);
            t.Controls.Add(c, 1, row);
            row++;
        }
        void AddWide(Control c)
        {
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            c.Margin = new Padding(3, 3, 3, 3);
            t.Controls.Add(c, 0, row);
            t.SetColumnSpan(c, 2);
            row++;
        }

        // --- Estado y control arriba, para que siempre se vean ---
        var pairPanel = new FlowLayoutPanel { AutoSize = true, WrapContents = false, FlowDirection = FlowDirection.LeftToRight };
        _led.Margin = new Padding(0, 0, 8, 0);
        pairPanel.Controls.Add(_led);
        pairPanel.Controls.Add(_pairText);
        Add("Emparejamiento:", pairPanel);

        _btn.Dock = DockStyle.Fill;
        AddWide(_btn);
        Add("Nivel L:", _meterL);
        Add("Nivel R:", _meterR);
        AddWide(_status);

        // --- Consola y fuente ---
        Add("Consola:", _console);
        Add("Driver ASIO (PC 1):", _driver);
        Add("Fuente a transmitir:", _source);
        AddWide(_note);
        var tools = new FlowLayoutPanel
        {
            AutoSize = true,
            WrapContents = true,
            FlowDirection = FlowDirection.LeftToRight,
            MaximumSize = new Size(450, 0),
        };
        tools.Controls.Add(_refreshDrivers);
        tools.Controls.Add(_diag);
        tools.Controls.Add(_help);
        AddWide(tools);

        // --- Red ---
        Add("IP de la PC de OBS:", _ip);
        Add("Nombre del stream:", _name);
        Add("Puerto UDP:", _port);
        Add("Frecuencia (Hz):", _rate);

        // --- Opciones ---
        AddWide(_verify);
        AddWide(_autoStream);
        AddWide(_winStart);
        AddWide(_autoUpdate);

        var updRow = new FlowLayoutPanel { AutoSize = true, WrapContents = true, FlowDirection = FlowDirection.LeftToRight, MaximumSize = new Size(450, 0) };
        updRow.Controls.Add(_checkUpdate);
        updRow.Controls.Add(_installNow);
        AddWide(updRow);
        AddWide(_updateText);

        Controls.Add(t);
    }

    /// <summary>Ajusta la ventana al contenido y a la pantalla; si no cabe, aparece barra de desplazamiento.</summary>
    private void FitToContent()
    {
        var wa = Screen.FromControl(this).WorkingArea;
        var pref = _table.PreferredSize;
        int chromeH = Height - ClientSize.Height;
        int chromeW = Width - ClientSize.Width;
        int maxH = wa.Height - chromeH - 16;
        bool scrolls = pref.Height > maxH;
        int h = scrolls ? maxH : pref.Height;
        int w = pref.Width + (scrolls ? SystemInformation.VerticalScrollBarWidth : 0);
        ClientSize = new Size(w, h);
        Location = new Point(wa.Left + Math.Max(0, (wa.Width - (w + chromeW)) / 2),
                             wa.Top + Math.Max(0, (wa.Height - (h + chromeH)) / 2));
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        FitToContent();
    }

    private void LoadToUi()
    {
        _loading = true;

        string[] drivers = ReadDrivers();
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

        SelectDriver(profile, _cfg.Driver);
        ReportDriverCount();

        _ip.Text = _cfg.TargetIp;
        _name.Text = _cfg.StreamName;
        _port.Value = Math.Clamp(_cfg.Port, 1024, 65535);
        _rate.Items.AddRange(new object[] { "44100", "48000" });
        _rate.SelectedItem = _cfg.SampleRate == 44100 ? "44100" : "48000";
        _verify.Checked = _cfg.VerifyPairing;
        _autoStream.Checked = _cfg.AutoStream;
        _winStart.Checked = _cfg.WindowsStartup;
        _autoUpdate.Checked = _cfg.AutoUpdate;

        _loading = false;
    }

    private string[] ReadDrivers()
    {
        try { return VbanSender.DriverNames(); }
        catch (Exception ex)
        {
            _driverError = ex.Message;
            return Array.Empty<string>();
        }
    }

    private string? _driverError;

    private void SelectDriver(ConsoleProfile profile, string preferred)
    {
        var drivers = _driver.Items.Cast<string>().ToArray();
        string pick = preferred;
        if (string.IsNullOrEmpty(pick) || !drivers.Contains(pick))
            pick = drivers.FirstOrDefault(d => MatchesHint(d, profile)) ?? drivers.FirstOrDefault() ?? "";
        if (pick != "") _driver.SelectedItem = pick;
    }

    private void ReportDriverCount()
    {
        if (_driver.Items.Count == 0)
            SetStatus("No se encontró ningún driver ASIO" +
                      (_driverError != null ? " (" + _driverError + ")" : "") +
                      ". Pulsa «Diagnóstico ASIO» para ver el detalle.");
    }

    private void RefreshDrivers()
    {
        string current = _driver.SelectedItem as string ?? _cfg.Driver;
        _driverError = null;
        _driver.Items.Clear();
        _driver.Items.AddRange(ReadDrivers());
        if (_console.SelectedItem is ConsoleProfile p) SelectDriver(p, current);
        if (_driver.Items.Count == 0) ReportDriverCount();
        else SetStatus($"Se encontraron {_driver.Items.Count} driver(s) ASIO.");
    }

    private void ShowDiagnostics()
    {
        string report = AsioDiagnostics.Report();
        try { Clipboard.SetText(report); report += "\n(Informe copiado al portapapeles.)"; } catch { }
        MessageBox.Show(report, "Diagnóstico ASIO", MessageBoxButtons.OK, MessageBoxIcon.Information);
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
        _cfg.AutoUpdate = _autoUpdate.Checked;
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

    // ------------------------------------------------------------------ actualizaciones
    private async Task CheckForUpdatesAsync(bool manual, bool atStartup)
    {
        if (_updating) return;
        try
        {
            if (manual) _updateText.Text = "Buscando actualizaciones…";
            var info = await Updater.CheckAsync();
            if (info == null)
            {
                _pending = null;
                _installNow.Visible = false;
                if (manual) _updateText.Text = $"Estás al día (versión {Updater.CurrentText}).";
                return;
            }

            _pending = info;
            _installNow.Visible = true;
            _updateText.Text = $"Hay una versión nueva: {info.Version.ToString(3)} (instalada: {Updater.CurrentText}).";

            // Una actualización automática interrumpe la transmisión unos segundos, así que no se aplica
            // en mitad de una transmisión ya emparejada: se hace al abrir la app o cuando no hay emparejamiento.
            bool safe = atStartup || !_tx.Running || _tx.Pairing != PairState.Paired;
            if (_cfg.AutoUpdate && !manual)
            {
                if (safe) await ApplyUpdateAsync();
                else _updateText.Text += " Se instalará al reiniciar la app o cuando no haya transmisión; o pulsa «Actualizar ahora».";
            }
        }
        catch (Exception ex)
        {
            if (manual) _updateText.Text = "No se pudo buscar actualizaciones: " + ex.Message;
        }
    }

    private async Task ApplyUpdateAsync()
    {
        if (_pending == null || _updating) return;
        _updating = true;
        _installNow.Enabled = false;
        try
        {
            var info = _pending;
            _updateText.Text = $"Descargando la versión {info.Version.ToString(3)}…";
            string path = await Updater.DownloadAsync(info);
            _updateText.Text = "Instalando… la aplicación se reiniciará sola.";
            Updater.LaunchInstaller(path);
            Close(); // el instalador espera a que esta app termine y la vuelve a abrir
        }
        catch (Exception ex)
        {
            _updateText.Text = "No se pudo actualizar: " + ex.Message;
            _updating = false;
            _installNow.Enabled = true;
        }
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
        _updateTimer.Stop();
        _tx.Dispose();
        _tray.Visible = false;
        _tray.Dispose();
        base.OnFormClosing(e);
    }
}
