using System.Drawing.Drawing2D;

namespace WifiAudio.Sender;

/// <summary>
/// Diálogo de mensaje con el mismo aspecto que la ventana principal (tema claro/oscuro, color de acento,
/// esquinas redondeadas). Reemplaza a MessageBox.
/// </summary>
public sealed class ThemedDialog : Form
{
    private readonly string _title;
    private readonly string _message;
    private readonly bool _mono;
    private readonly bool _withCopy;

    private readonly ThemedLabel _header = new(13f, bold: true);
    private readonly RoundedHost _host = new();
    private readonly TextBox _box = new();
    private readonly ModernButton _ok = new() { Text = "Aceptar", Primary = true };
    private readonly ModernButton _copy = new() { Text = "Copiar" };

    public static void ShowMessage(IWin32Window? owner, string title, string message, bool monospace = false, bool copyButton = false)
    {
        using var dlg = new ThemedDialog(title, message, monospace, copyButton, hasOwner: owner != null);
        if (owner != null) dlg.ShowDialog(owner);
        else dlg.ShowDialog();
    }

    private ThemedDialog(string title, string message, bool monospace, bool withCopy, bool hasOwner)
    {
        _title = title;
        _message = message.Replace("\r\n", "\n").Replace("\n", "\r\n");
        _mono = monospace;
        _withCopy = withCopy;

        Text = "WiFi Audio";
        Font = new Font("Segoe UI", 9.5f);
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowIcon = false;
        ShowInTaskbar = !hasOwner;
        StartPosition = FormStartPosition.Manual;
        BackColor = Theme.Back;
        ForeColor = Theme.Text;
        DoubleBuffered = true;

        _header.Text = _title;
        _header.AutoSize = false;
        _header.ApplyTheme();

        _box.Multiline = true;
        _box.ReadOnly = true;
        _box.WordWrap = true;
        _box.BorderStyle = BorderStyle.None;
        _box.TabStop = false;
        _box.Font = monospace ? new Font("Consolas", 9.5f) : new Font("Segoe UI", 10f);
        _box.BackColor = Theme.Field;
        _box.ForeColor = Theme.Text;
        _box.Text = _message;
        _box.HandleCreated += (_, _) => Theme.ApplyScrollTheme(_box.Handle);

        _host.Controls.Add(_box);
        _host.Padding = new Padding(0);

        _ok.DialogResult = DialogResult.OK;
        _ok.AutoSize = false;
        _copy.AutoSize = false;
        _copy.Click += (_, _) =>
        {
            try { Clipboard.SetText(_message); _copy.Text = "Copiado"; } catch { }
        };

        Controls.Add(_header);
        Controls.Add(_host);
        Controls.Add(_ok);
        if (_withCopy) Controls.Add(_copy);

        AcceptButton = _ok;
        CancelButton = _ok;
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Theme.ApplyToWindow(Handle);
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);

        int pad = Theme.S(this, 24);
        int gap = Theme.S(this, 14);
        int hostPad = Theme.S(this, 14);
        int w = Theme.S(this, 580);
        int inner = w - 2 * pad;

        // Título
        _header.Size = _header.GetPreferredSize(new Size(inner, 0));
        _header.Width = inner;
        _header.Location = new Point(pad, pad);

        // Botones (medidas)
        int btnH = Theme.S(this, 36);
        int btnMin = Theme.S(this, 96);
        _ok.Size = new Size(Math.Max(btnMin, _ok.GetPreferredSize(Size.Empty).Width), btnH);
        _copy.Size = new Size(Math.Max(btnMin, _copy.GetPreferredSize(Size.Empty).Width), btnH);

        // Cuerpo del mensaje
        int textW = inner - 2 * hostPad;
        var flags = TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.TextBoxControl;
        int textH = TextRenderer.MeasureText(_message, _box.Font, new Size(textW, int.MaxValue), flags).Height + Theme.S(this, 8);

        var wa = Screen.FromControl(this).WorkingArea;
        int chromeH = Height - ClientSize.Height;
        int fixedH = pad + _header.Height + gap + 2 * hostPad + Theme.S(this, 18) + btnH + pad;
        int maxText = Math.Max(Theme.S(this, 120), (int)(wa.Height * 0.9) - chromeH - fixedH);
        bool scrolls = textH > maxText;
        int boxH = scrolls ? maxText : Math.Max(textH, Theme.S(this, 40));
        _box.ScrollBars = scrolls ? ScrollBars.Vertical : ScrollBars.None;

        _host.Location = new Point(pad, _header.Bottom + gap);
        _host.Size = new Size(inner, boxH + 2 * hostPad);
        _box.Location = new Point(hostPad, hostPad);
        _box.Size = new Size(textW, boxH);

        int y = _host.Bottom + Theme.S(this, 18);
        _ok.Location = new Point(w - pad - _ok.Width, y);
        _copy.Location = new Point(_ok.Left - Theme.S(this, 10) - _copy.Width, y);

        ClientSize = new Size(w, y + btnH + pad);

        // Centrado sobre la ventana principal (o la pantalla)
        var area = Owner != null ? Owner.Bounds : wa;
        int x = area.Left + (area.Width - Width) / 2;
        int top = area.Top + (area.Height - Height) / 2;
        x = Math.Max(wa.Left, Math.Min(x, wa.Right - Width));
        top = Math.Max(wa.Top, Math.Min(top, wa.Bottom - Height));
        Location = new Point(x, top);
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        _ok.Select();
        _box.SelectionStart = 0;
        _box.SelectionLength = 0;
    }

    /// <summary>Panel de esquinas redondeadas que aloja el texto.</summary>
    private sealed class RoundedHost : Panel
    {
        public RoundedHost()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnPaintBackground(PaintEventArgs e) => e.Graphics.Clear(Theme.Back);

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var rect = new Rectangle(0, 0, Width - 1, Height - 1);
            using var path = Theme.RoundRect(rect, Theme.S(this, 10));
            using (var fill = new SolidBrush(Theme.Field)) g.FillPath(fill, path);
            using var pen = new Pen(Theme.FieldBorder);
            g.DrawPath(pen, path);
        }
    }
}
