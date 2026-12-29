using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace WifiAudio.Sender;

public sealed class MainForm : Form
{
    private readonly Settings _cfg = Settings.Load();
    private readonly VbanSender _tx = new();

    // Origen
    private readonly ModernSelect _console = new();
    private readonly ModernSelect _driver = new();
    private readonly ModernSelect _source = new();
    private readonly ThemedLabel _note = new(9f, sub: true) { MaximumSize = new Size(358, 0), Margin = new Padding(0, 0, 0, 10) };
    private readonly ModernButton _refreshDrivers = new() { Text = "Actualizar lista" };
    private readonly ModernButton _diag = new() { Text = "Diagnóstico ASIO" };
    private readonly ModernButton _help = new() { Text = "¿Cómo asigno Main o un bus en la consola?" };

    // Destino
    private readonly ModernTextBox _ip = new();
    private readonly ModernTextBox _name = new() { MaxLength = 16 };
    private readonly ModernTextBox _port = new() { MaxLength = 5, DigitsOnly = true };
    private readonly ModernSelect _rate = new();

    // Opciones
    private readonly ToggleSwitch _verify = new() { Text = "Verificar emparejamiento" };
    private readonly ToggleSwitch _autoStream = new() { Text = "Transmitir al abrir la app" };
    private readonly ToggleSwitch _winStart = new() { Text = "Iniciar con Windows" };
    private readonly ToggleSwitch _autoUpdate = new() { Text = "Actualizar automáticamente" };

    // Estado
    private readonly StatusPill _pill = new();
    private readonly ModernButton _btn = new() { Text = "Iniciar transmisión", Primary = true };
    private readonly LevelMeter _meterL = new();
    private readonly LevelMeter _meterR = new();
    private readonly ThemedLabel _hint = new(9f, sub: true) { MaximumSize = new Size(358, 0), Visible = false, Margin = new Padding(0, 4, 0, 10) };
    private readonly ThemedLabel _status = new(9f, sub: true) { MaximumSize = new Size(358, 0), Text = "Detenido", Margin = new Padding(0, 4, 0, 10) };

    // Actualizaciones
    private readonly ModernButton _checkUpdate = new() { Text = "Buscar actualizaciones" };
    private readonly ModernButton _installNow = new() { Text = "Actualizar ahora", Primary = true, Visible = false };
    private readonly ThemedLabel _updateText = new(9f, sub: true) { MaximumSize = new Size(480, 0), Text = "Versión " + Updater.CurrentText };
    private readonly System.Windows.Forms.Timer _updateTimer = new() { Interval = 4000 };
    private UpdateInfo? _pending;
    private bool _firstUpdateCheck = true;
    private bool _updating;

    private readonly NotifyIcon _tray = new();
    private readonly ContextMenuStrip _trayMenu = new();
    private readonly System.Windows.Forms.Timer _uiTimer = new() { Interval = 50 };
    private readonly System.Windows.Forms.Timer _retryTimer = new() { Interval = 5000 };
    private readonly Dictionary<Color, Icon> _icons = new();

    private readonly bool _startMinimized;
    private bool _wantRunning;
    private bool _loading;
    private PairState? _shownState;
    private bool _shownWaiting;

    public MainForm(bool startMinimized)
    {
        _startMinimized = startMinimized;

        Text = "WiFi Audio";
        Font = new Font("Segoe UI", 9.5f);
        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScroll = true;
        DoubleBuffered = true;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;

        BuildLayout();
        LoadToUi();
        ApplyThemeAll();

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

        _trayMenu.Items.Add("Abrir", null, (_, _) => RestoreFromTray());
        _trayMenu.Items.Add("Salir", null, (_, _) => Close());
        _tray.ContextMenuStrip = _trayMenu;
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

        Microsoft.Win32.SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
    }

    // ------------------------------------------------------------------ interfaz
    private TableLayoutPanel _table = null!;

    private static TableLayoutPanel Labeled(string caption, Control c)
    {
        var t = new TableLayoutPanel
        {
            ColumnCount = 1,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 0, 0, 12),
        };
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        t.Controls.Add(new ThemedLabel(8.5f, sub: true) { Text = caption, Margin = new Padding(2, 0, 0, 4) }, 0, 0);
        c.Dock = DockStyle.Fill;
        c.Margin = Padding.Empty;
        t.Controls.Add(c, 0, 1);
        return t;
    }

    private static TableLayoutPanel TwoColumns(Control a, Control b)
    {
        var t = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Fill, Margin = Padding.Empty };
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        a.Margin = new Padding(0, 0, 6, 0);
        b.Margin = new Padding(6, 0, 0, 0);
        t.Controls.Add(a, 0, 0);
        t.Controls.Add(b, 1, 0);
        return t;
    }

    private static TableLayoutPanel MeterRow(string caption, LevelMeter meter)
    {
        var t = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 6) };
        t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        t.Controls.Add(new ThemedLabel(9f, bold: true, sub: true) { Text = caption, Margin = new Padding(0, 0, 10, 0), Anchor = AnchorStyles.Left }, 0, 0);
        meter.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        meter.Margin = Padding.Empty;
        t.Controls.Add(meter, 1, 0);
        return t;
    }

    private void BuildLayout()
    {
        var root = _table = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2,
            Dock = DockStyle.None,
            Padding = new Padding(22, 18, 22, 12),
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 410));
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 410));

        // --- Cabecera: título y estado ---
        var header = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 16) };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var titles = new TableLayoutPanel { ColumnCount = 1, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Margin = Padding.Empty };
        titles.Controls.Add(new ThemedLabel(17f, bold: true) { Text = "WiFi Audio", Margin = Padding.Empty }, 0, 0);
        titles.Controls.Add(new ThemedLabel(9f, sub: true) { Text = "Consola Behringer → VBAN → OBS", Margin = new Padding(1, 0, 0, 0) }, 0, 1);
        header.Controls.Add(titles, 0, 0);
        _pill.Anchor = AnchorStyles.Right;
        _pill.Margin = Padding.Empty;
        header.Controls.Add(_pill, 1, 0);
        root.Controls.Add(header, 0, 0);
        root.SetColumnSpan(header, 2);

        // --- Columna izquierda: transmisión y destino ---
        var left = new TableLayoutPanel { ColumnCount = 1, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Top, Margin = new Padding(0, 0, 8, 0) };
        left.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        left.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        left.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var tx = new CardPanel("Transmisión");
        _btn.AutoSize = false;
        _btn.Height = 46;
        _btn.Margin = new Padding(0, 0, 0, 12);
        tx.AddRow(_btn);
        tx.AddRow(MeterRow("L", _meterL));
        tx.AddRow(MeterRow("R", _meterR));
        tx.AddRow(_hint);
        tx.AddRow(_status);
        left.Controls.Add(tx, 0, 0);

        var dest = new CardPanel("Destino");
        dest.AddRow(Labeled("IP de la PC con OBS", _ip));
        dest.AddRow(Labeled("Nombre del stream", _name));
        dest.AddRow(TwoColumns(Labeled("Puerto UDP", _port), Labeled("Frecuencia (Hz)", _rate)));
        left.Controls.Add(dest, 0, 1);

        // --- Columna derecha: origen y opciones ---
        var right = new TableLayoutPanel { ColumnCount = 1, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Top, Margin = new Padding(8, 0, 0, 0) };
        right.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        right.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        right.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var origin = new CardPanel("Origen del audio");
        origin.AddRow(Labeled("Consola", _console));
        origin.AddRow(Labeled("Driver ASIO", _driver));
        origin.AddRow(Labeled("Fuente a transmitir", _source));
        origin.AddRow(_note);
        var tools = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true, FlowDirection = FlowDirection.LeftToRight, MaximumSize = new Size(368, 0), Margin = Padding.Empty };
        tools.Controls.Add(_refreshDrivers);
        tools.Controls.Add(_diag);
        tools.Controls.Add(_help);
        origin.AddRow(tools);
        right.Controls.Add(origin, 0, 0);

        var options = new CardPanel("Opciones");
        options.AddRow(_verify);
        options.AddRow(_autoStream);
        options.AddRow(_winStart);
        options.AddRow(_autoUpdate);
        right.Controls.Add(options, 0, 1);

        root.Controls.Add(left, 0, 1);
        root.Controls.Add(right, 1, 1);

        // --- Pie: versión y actualizaciones ---
        var footer = new TableLayoutPanel { ColumnCount = 3, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Fill, Margin = new Padding(0, 4, 0, 0) };
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _updateText.Anchor = AnchorStyles.Left;
        footer.Controls.Add(_updateText, 0, 0);
        _checkUpdate.Margin = new Padding(0, 0, 8, 0);
        _installNow.Margin = Padding.Empty;
        footer.Controls.Add(_checkUpdate, 1, 0);
        footer.Controls.Add(_installNow, 2, 0);
        root.Controls.Add(footer, 0, 2);
        root.SetColumnSpan(footer, 2);

        Controls.Add(root);
    }

    // ------------------------------------------------------------------ tema
    private void ApplyThemeAll()
    {
        BackColor = Theme.Back;
        ForeColor = Theme.Text;
        _table.BackColor = Theme.Back;
        ApplyThemeTo(this);
        _trayMenu.Renderer = new ThemedRenderer();
        _trayMenu.BackColor = Theme.Surface;
        _trayMenu.ForeColor = Theme.Text;
        foreach (ToolStripItem item in _trayMenu.Items) { item.ForeColor = Theme.Text; item.BackColor = Theme.Surface; }
        if (IsHandleCreated) Theme.ApplyToWindow(Handle);
        _shownState = null;
        ApplyPairState(_tx.Pairing);
        Invalidate(true);
    }

    private static void ApplyThemeTo(Control root)
    {
        foreach (Control c in root.Controls)
        {
            if (c is IThemed themed) themed.ApplyTheme();
            else if (c is Panel || c is TableLayoutPanel || c is FlowLayoutPanel) c.BackColor = Theme.SurfaceFor(c);
            if (c.HasChildren) ApplyThemeTo(c);
        }
    }

    private void OnUserPreferenceChanged(object? sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category != UserPreferenceCategory.General &&
            e.Category != UserPreferenceCategory.Color &&
            e.Category != UserPreferenceCategory.VisualStyle) return;
        if (!IsHandleCreated || IsDisposed) return;
        BeginInvoke(new Action(() =>
        {
            Theme.Refresh();
            ApplyThemeAll();
        }));
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Theme.ApplyToWindow(Handle);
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
        _port.Text = Math.Clamp(_cfg.Port, 1024, 65535).ToString();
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
        int port = int.TryParse(_port.Text, out var p2) ? Math.Clamp(p2, 1024, 65535) : 6980;
        _port.Text = port.ToString();
        _cfg.Port = port;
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

    private void UpdateButton()
    {
        bool on = _tx.Running || _wantRunning;
        _btn.Text = on ? "Detener transmisión" : "Iniciar transmisión";
        _btn.Danger = on;
        _btn.Primary = !on;
        _btn.Invalidate();
    }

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

    // ------------------------------------------------------------------ estado de emparejamiento
    private void ApplyPairState(PairState st)
    {
        // Quiere transmitir pero aún no arranca (consola apagada o driver sin dispositivo): se está reintentando.
        bool waiting = _wantRunning && !_tx.Running;
        if (_shownState == st && _shownWaiting == waiting) return;
        _shownState = st;
        _shownWaiting = waiting;

        (Color color, string text, string hint) = waiting
            ? (Theme.Warning, "Buscando la consola…", "")
            : st switch
        {
            PairState.Paired => (Theme.Success, $"Emparejado con OBS · {_cfg.TargetIp}", ""),
            PairState.Lost => (Theme.Danger, "Sin conexión con OBS",
                "Revisa que OBS esté abierto con el plugin activo y que la IP, el puerto y el nombre del stream coincidan."),
            PairState.Searching => (Theme.Warning, "Buscando OBS…", ""),
            PairState.Unverified => (Theme.SubText, "Transmitiendo · sin verificar", ""),
            _ => (Theme.SubText, "Detenido", ""),
        };
        _pill.SetState(color, text);
        _hint.Text = hint;
        _hint.Visible = hint.Length > 0;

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
        Microsoft.Win32.SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
        _uiTimer.Stop();
        _retryTimer.Stop();
        _updateTimer.Stop();
        _tx.Dispose();
        _tray.Visible = false;
        _tray.Dispose();
        base.OnFormClosing(e);
    }
}
