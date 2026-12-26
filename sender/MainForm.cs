using Microsoft.Win32;

namespace WifiAudio.Sender;

public sealed class MainForm : Form
{
    private readonly Settings _cfg = Settings.Load();
    private readonly VbanSender _tx = new();

    private readonly ComboBox _driver = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly NumericUpDown _firstCh = new() { Minimum = 1, Maximum = 128 };
    private readonly TextBox _ip = new();
    private readonly TextBox _name = new() { MaxLength = 16 };
    private readonly NumericUpDown _port = new() { Minimum = 1024, Maximum = 65535 };
    private readonly ComboBox _rate = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly CheckBox _autoStream = new() { Text = "Transmitir automáticamente al abrir", AutoSize = true };
    private readonly CheckBox _winStart = new() { Text = "Iniciar con Windows (minimizado)", AutoSize = true };
    private readonly ProgressBar _meterL = new() { Minimum = 0, Maximum = 100 };
    private readonly ProgressBar _meterR = new() { Minimum = 0, Maximum = 100 };
    private readonly Button _btn = new() { Text = "Iniciar transmisión", Height = 38 };
    private readonly Label _status = new() { AutoSize = true, Text = "Detenido" };

    private readonly NotifyIcon _tray = new();
    private readonly System.Windows.Forms.Timer _uiTimer = new() { Interval = 50 };
    private readonly System.Windows.Forms.Timer _retryTimer = new() { Interval = 5000 };

    private readonly bool _startMinimized;
    private bool _wantRunning;

    public MainForm(bool startMinimized)
    {
        _startMinimized = startMinimized;

        Text = "WiFi Audio – XR18 → VBAN";
        ClientSize = new Size(470, 430);
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        Icon = SystemIcons.Application;

        BuildLayout();
        LoadToUi();

        _btn.Click += (_, _) => Toggle();
        _uiTimer.Tick += (_, _) => UpdateMeters();
        _retryTimer.Tick += (_, _) =>
        {
            if (_wantRunning && !_tx.Running && TryStart()) UpdateButton();
        };

        var menu = new ContextMenuStrip();
        menu.Items.Add("Abrir", null, (_, _) => RestoreFromTray());
        menu.Items.Add("Salir", null, (_, _) => Close());
        _tray.ContextMenuStrip = menu;
        _tray.Icon = SystemIcons.Application;
        _tray.Text = "WiFi Audio Sender";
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

    private void BuildLayout()
    {
        var t = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            Padding = new Padding(14),
        };
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150));
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        int row = 0;
        void Add(string label, Control c)
        {
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            t.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 8, 0, 8) }, 0, row);
            c.Dock = DockStyle.Fill;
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

        Add("Driver ASIO (PC 1):", _driver);
        Add("Primer canal (L):", _firstCh);
        Add("IP de la PC de OBS:", _ip);
        Add("Nombre del stream:", _name);
        Add("Puerto UDP:", _port);
        Add("Frecuencia (Hz):", _rate);
        AddWide(_autoStream);
        AddWide(_winStart);
        Add("Nivel L:", _meterL);
        Add("Nivel R:", _meterR);
        _btn.Dock = DockStyle.Fill;
        AddWide(_btn);
        AddWide(_status);

        Controls.Add(t);
    }

    private void LoadToUi()
    {
        string[] drivers;
        try { drivers = VbanSender.DriverNames(); }
        catch { drivers = Array.Empty<string>(); }
        _driver.Items.AddRange(drivers);

        string pick = _cfg.Driver;
        if (string.IsNullOrEmpty(pick) || !drivers.Contains(pick))
        {
            // Intenta adivinar el driver de la XR18 / X-Air
            pick = drivers.FirstOrDefault(d =>
                       d.Contains("XR", StringComparison.OrdinalIgnoreCase) ||
                       d.Contains("X18", StringComparison.OrdinalIgnoreCase) ||
                       d.Contains("X-AIR", StringComparison.OrdinalIgnoreCase) ||
                       d.Contains("XAIR", StringComparison.OrdinalIgnoreCase) ||
                       d.Contains("Behringer", StringComparison.OrdinalIgnoreCase))
                   ?? drivers.FirstOrDefault() ?? "";
        }
        if (pick != "") _driver.SelectedItem = pick;

        _firstCh.Value = Math.Clamp(_cfg.FirstChannel, 1, 128);
        _ip.Text = _cfg.TargetIp;
        _name.Text = _cfg.StreamName;
        _port.Value = Math.Clamp(_cfg.Port, 1024, 65535);
        _rate.Items.AddRange(new object[] { "44100", "48000" });
        _rate.SelectedItem = _cfg.SampleRate == 44100 ? "44100" : "48000";
        _autoStream.Checked = _cfg.AutoStream;
        _winStart.Checked = _cfg.WindowsStartup;
    }

    private void SaveFromUi()
    {
        _cfg.Driver = _driver.SelectedItem as string ?? "";
        _cfg.FirstChannel = (int)_firstCh.Value;
        _cfg.TargetIp = _ip.Text.Trim();
        _cfg.StreamName = string.IsNullOrWhiteSpace(_name.Text) ? "XR18LR" : _name.Text.Trim();
        _cfg.Port = (int)_port.Value;
        _cfg.SampleRate = int.Parse((string)(_rate.SelectedItem ?? "48000"));
        _cfg.AutoStream = _autoStream.Checked;
        _cfg.WindowsStartup = _winStart.Checked;
        _cfg.Save();
        SetWindowsStartup(_cfg.WindowsStartup);
    }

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

    private void UpdateMeters()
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
    }

    private static int ToPercent(float peak)
    {
        if (peak <= 0.001f) return 0;
        double db = 20 * Math.Log10(peak);
        return (int)Math.Clamp((db + 60) / 60 * 100, 0, 100);
    }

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
