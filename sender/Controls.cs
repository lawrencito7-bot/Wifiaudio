using System.Drawing.Drawing2D;

namespace WifiAudio.Sender;

public interface IThemed
{
    void ApplyTheme();
}

/// <summary>Etiqueta que toma sus colores del tema.</summary>
public sealed class ThemedLabel : Label, IThemed
{
    public bool Sub { get; set; }

    public ThemedLabel(float size = 9.5f, bool bold = false, bool sub = false)
    {
        AutoSize = true;
        Sub = sub;
        Font = new Font(bold ? "Segoe UI Semibold" : "Segoe UI", size);
    }

    public void ApplyTheme()
    {
        ForeColor = Sub ? Theme.SubText : Theme.Text;
        BackColor = Theme.SurfaceFor(this);
    }
}

/// <summary>Tarjeta de esquinas redondeadas con título; sus filas se apilan hacia abajo.</summary>
public sealed class CardPanel : TableLayoutPanel
{
    public CardPanel(string title)
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        ColumnCount = 1;
        ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Dock = DockStyle.Top;
        Padding = new Padding(18, 14, 18, 8);
        Margin = new Padding(0, 0, 0, 14);

        var t = new ThemedLabel(10.5f, bold: true) { Text = title, Margin = new Padding(0, 0, 0, 12) };
        AddRow(t);
    }

    public void AddRow(Control c)
    {
        RowStyles.Add(new RowStyle(SizeType.AutoSize));
        if (c is Label) c.Anchor = AnchorStyles.Left;
        else c.Dock = DockStyle.Fill;
        Controls.Add(c, 0, RowCount++);
    }

    protected override void OnPaintBackground(PaintEventArgs e) => e.Graphics.Clear(Theme.Back);

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var rect = new Rectangle(0, 0, Width - 1, Height - 1);
        using var path = Theme.RoundRect(rect, Theme.S(this, 12));
        using (var fill = new SolidBrush(Theme.Surface)) g.FillPath(fill, path);
        using var pen = new Pen(Theme.Border);
        g.DrawPath(pen, path);
    }
}

/// <summary>Botón plano de esquinas redondeadas: principal (acento), secundario o de peligro.</summary>
public sealed class ModernButton : Button, IThemed
{
    private bool _hover;
    private bool _down;
    private Font? _bold;

    public bool Primary { get; set; }
    public bool Danger { get; set; }

    public ModernButton()
    {
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Cursor = Cursors.Hand;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(8, 0, 8, 0);
        MinimumSize = new Size(0, 34);
        Margin = new Padding(0, 0, 8, 8);
    }

    public void ApplyTheme() => Invalidate();

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; _down = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { _down = true; Invalidate(); base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { _down = false; Invalidate(); base.OnMouseUp(e); }
    protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Theme.SurfaceFor(this));
        g.SmoothingMode = SmoothingMode.AntiAlias;

        Color fill, border, text;
        if (!Enabled)
        {
            fill = Theme.Field; border = Theme.FieldBorder; text = Theme.SubText;
        }
        else if (Danger)
        {
            fill = _down ? Theme.Mix(Theme.Danger, Color.Black, 0.2f) : _hover ? Theme.Mix(Theme.Danger, Color.Black, 0.1f) : Theme.Danger;
            border = fill; text = Color.White;
        }
        else if (Primary)
        {
            fill = _down ? Theme.AccentDown : _hover ? Theme.AccentHover : Theme.Accent;
            border = fill; text = Theme.AccentText;
        }
        else
        {
            fill = _down ? Theme.Border : _hover ? Theme.Hover : Theme.Field;
            border = Theme.FieldBorder; text = Theme.Text;
        }

        var rect = new Rectangle(0, 0, Width - 1, Height - 1);
        using var path = Theme.RoundRect(rect, Theme.S(this, 8));
        using (var b = new SolidBrush(fill)) g.FillPath(b, path);
        using (var p = new Pen(border)) g.DrawPath(p, path);

        bool strong = Primary || Danger;
        var font = strong ? (_bold ??= new Font(Font, FontStyle.Bold)) : Font;
        TextRenderer.DrawText(g, Text, font, ClientRectangle, text,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
            TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }
}

/// <summary>Interruptor deslizante con texto.</summary>
public sealed class ToggleSwitch : Control, IThemed
{
    private bool _checked;
    public event EventHandler? CheckedChanged;

    public ToggleSwitch()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        TabStop = true;
        Cursor = Cursors.Hand;
        Height = 32;
        Margin = new Padding(0, 0, 0, 4);
    }

    public bool Checked
    {
        get => _checked;
        set
        {
            if (_checked == value) return;
            _checked = value;
            Invalidate();
            CheckedChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public void ApplyTheme() => Invalidate();

    protected override void OnClick(EventArgs e) { Focus(); Checked = !Checked; base.OnClick(e); }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

    protected override bool IsInputKey(Keys keyData) => keyData == Keys.Space || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Space) { Checked = !Checked; e.Handled = true; }
        base.OnKeyDown(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Theme.SurfaceFor(this));
        g.SmoothingMode = SmoothingMode.AntiAlias;

        int tw = Theme.S(this, 40), th = Theme.S(this, 22);
        int y = (Height - th) / 2;
        var track = new Rectangle(0, y, tw - 1, th - 1);
        using (var path = Theme.RoundRect(track, th / 2))
        {
            using (var b = new SolidBrush(_checked ? Theme.Accent : Theme.Field)) g.FillPath(b, path);
            using var p = new Pen(Focused ? Theme.Accent : (_checked ? Theme.Accent : Theme.FieldBorder), Focused ? 2f : 1f);
            g.DrawPath(p, path);
        }

        int d = th - Theme.S(this, 8);
        int pad = Theme.S(this, 4);
        int x = _checked ? tw - d - pad - 1 : pad;
        using (var knob = new SolidBrush(_checked ? Theme.AccentText : Theme.SubText))
            g.FillEllipse(knob, x, y + (th - d) / 2, d, d);

        var textRect = new Rectangle(tw + Theme.S(this, 12), 0, Math.Max(0, Width - tw - Theme.S(this, 12)), Height);
        TextRenderer.DrawText(g, Text, Font, textRect, Theme.Text,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }
}

/// <summary>Medidor de nivel con color verde / ámbar / rojo.</summary>
public sealed class LevelMeter : Control, IThemed
{
    private int _value;

    public LevelMeter()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Height = 10;
    }

    public int Value
    {
        get => _value;
        set
        {
            value = Math.Clamp(value, 0, 100);
            if (value == _value) return;
            _value = value;
            Invalidate();
        }
    }

    public void ApplyTheme() => Invalidate();

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Theme.SurfaceFor(this));
        g.SmoothingMode = SmoothingMode.AntiAlias;

        var track = new Rectangle(0, 0, Width - 1, Height - 1);
        using (var path = Theme.RoundRect(track, Height / 2))
        {
            using var b = new SolidBrush(Theme.Field);
            g.FillPath(b, path);
            using var p = new Pen(Theme.FieldBorder);
            g.DrawPath(p, path);
        }

        int w = (int)((Width - 1) * (_value / 100.0));
        if (w < Height / 2) return;
        Color c = _value < 70 ? Theme.Success : _value < 90 ? Theme.Warning : Theme.Danger;
        using var fillPath = Theme.RoundRect(new Rectangle(0, 0, w, Height - 1), Height / 2);
        using var fill = new SolidBrush(c);
        g.FillPath(fill, fillPath);
    }
}

/// <summary>Píldora de estado: punto de color y texto.</summary>
public sealed class StatusPill : Control, IThemed
{
    private Color _color = Color.Gray;

    public StatusPill()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        AutoSize = true;
        Font = new Font("Segoe UI Semibold", 9.5f);
    }

    public void SetState(Color color, string text)
    {
        _color = color;
        Text = text;
        PerformLayout();
        Parent?.PerformLayout();
        Invalidate();
    }

    public void ApplyTheme() => Invalidate();

    public override Size GetPreferredSize(Size proposedSize)
    {
        var ts = TextRenderer.MeasureText(Text, Font);
        return new Size(Theme.S(this, 38) + ts.Width, Theme.S(this, 34));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var surface = Theme.SurfaceFor(this);
        g.Clear(surface);
        g.SmoothingMode = SmoothingMode.AntiAlias;

        var rect = new Rectangle(0, 0, Width - 1, Height - 1);
        using (var path = Theme.RoundRect(rect, Height / 2))
        {
            using var b = new SolidBrush(Theme.Mix(surface, _color, Theme.IsDark ? 0.18f : 0.12f));
            g.FillPath(b, path);
            using var p = new Pen(Theme.Mix(surface, _color, 0.55f));
            g.DrawPath(p, path);
        }

        int d = Theme.S(this, 10);
        using (var dot = new SolidBrush(_color))
            g.FillEllipse(dot, Theme.S(this, 14), (Height - d) / 2, d, d);

        var textRect = new Rectangle(Theme.S(this, 14) + d + Theme.S(this, 8), 0, Width, Height);
        TextRenderer.DrawText(g, Text, Font, textRect, Theme.Text,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
    }
}

/// <summary>Campo de texto con borde redondeado y anillo de acento al enfocarlo.</summary>
public sealed class ModernTextBox : Control, IThemed
{
    public TextBox Inner { get; } = new() { BorderStyle = BorderStyle.None };
    public bool DigitsOnly { get; set; }

    public ModernTextBox()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.ContainerControl, true);
        Controls.Add(Inner);
        Height = 38;
        Inner.GotFocus += (_, _) => Invalidate();
        Inner.LostFocus += (_, _) => Invalidate();
        Inner.TextChanged += (_, e) => OnTextChanged(e);
        Inner.KeyPress += (_, e) =>
        {
            if (DigitsOnly && !char.IsControl(e.KeyChar) && !char.IsDigit(e.KeyChar)) e.Handled = true;
        };
        ApplyTheme();
    }

    public int MaxLength
    {
        get => Inner.MaxLength;
        set => Inner.MaxLength = value;
    }

    public override string Text
    {
        get => Inner.Text;
        set => Inner.Text = value ?? "";
    }

    public void ApplyTheme()
    {
        Inner.BackColor = Theme.Field;
        Inner.ForeColor = Theme.Text;
        Invalidate();
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        int pad = Theme.S(this, 12);
        Inner.Width = Math.Max(10, Width - pad * 2);
        Inner.Location = new Point(pad, Math.Max(0, (Height - Inner.Height) / 2));
    }

    protected override void OnMouseDown(MouseEventArgs e) { Inner.Focus(); base.OnMouseDown(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Theme.SurfaceFor(this));
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var rect = new Rectangle(0, 0, Width - 1, Height - 1);
        using var path = Theme.RoundRect(rect, Theme.S(this, 8));
        using (var b = new SolidBrush(Theme.Field)) g.FillPath(b, path);
        bool focus = Inner.Focused;
        using var p = new Pen(focus ? Theme.Accent : Theme.FieldBorder, focus ? 2f : 1f);
        g.DrawPath(p, path);
    }
}

/// <summary>Lista desplegable con aspecto moderno (sustituye al ComboBox).</summary>
public sealed class ModernSelect : Control, IThemed
{
    private int _index = -1;
    private bool _hover;

    public List<object> Items { get; } = new();
    public event EventHandler? SelectedIndexChanged;

    public ModernSelect()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        TabStop = true;
        Cursor = Cursors.Hand;
        Height = 38;
    }

    public int SelectedIndex
    {
        get => _index;
        set
        {
            if (value < -1 || value >= Items.Count) value = -1;
            bool changed = _index != value;
            _index = value;
            Invalidate();
            if (changed) SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public object? SelectedItem
    {
        get => _index >= 0 && _index < Items.Count ? Items[_index] : null;
        set => SelectedIndex = value == null ? -1 : Items.IndexOf(value);
    }

    public void ApplyTheme() => Invalidate();

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
    protected override void OnClick(EventArgs e) { Focus(); ShowMenu(); base.OnClick(e); }

    protected override bool IsInputKey(Keys keyData) =>
        keyData is Keys.Up or Keys.Down || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode is Keys.Space or Keys.Enter or Keys.F4) { ShowMenu(); e.Handled = true; }
        else if (e.KeyCode == Keys.Down && _index < Items.Count - 1) { SelectedIndex = _index + 1; e.Handled = true; }
        else if (e.KeyCode == Keys.Up && _index > 0) { SelectedIndex = _index - 1; e.Handled = true; }
        base.OnKeyDown(e);
    }

    private void ShowMenu()
    {
        if (Items.Count == 0) return;
        var menu = new ContextMenuStrip
        {
            ShowImageMargin = false,
            Font = Font,
            Renderer = new ThemedRenderer(),
            BackColor = Theme.Surface,
            ForeColor = Theme.Text,
            MinimumSize = new Size(Width, 0),
        };
        for (int i = 0; i < Items.Count; i++)
        {
            int index = i;
            var item = new ToolStripMenuItem(Items[i].ToString() ?? "")
            {
                ForeColor = Theme.Text,
                BackColor = Theme.Surface,
                Padding = new Padding(6, 6, 6, 6),
            };
            if (i == _index) item.Font = new Font(Font, FontStyle.Bold);
            item.Click += (_, _) => SelectedIndex = index;
            menu.Items.Add(item);
        }
        menu.Closed += (_, _) => BeginInvoke(new Action(menu.Dispose));
        menu.Show(this, new Point(0, Height + Theme.S(this, 2)));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Theme.SurfaceFor(this));
        g.SmoothingMode = SmoothingMode.AntiAlias;

        var rect = new Rectangle(0, 0, Width - 1, Height - 1);
        using (var path = Theme.RoundRect(rect, Theme.S(this, 8)))
        {
            using (var b = new SolidBrush(_hover ? Theme.Hover : Theme.Field)) g.FillPath(b, path);
            using var p = new Pen(Focused ? Theme.Accent : Theme.FieldBorder, Focused ? 2f : 1f);
            g.DrawPath(p, path);
        }

        int pad = Theme.S(this, 12);
        int arrowW = Theme.S(this, 28);
        var textRect = new Rectangle(pad, 0, Math.Max(0, Width - pad - arrowW), Height);
        string text = SelectedItem?.ToString() ?? "";
        TextRenderer.DrawText(g, text, Font, textRect, Theme.Text,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

        // Flecha
        int cx = Width - Theme.S(this, 18), cy = Height / 2, a = Theme.S(this, 4);
        using var pen = new Pen(Theme.SubText, 1.8f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        g.DrawLines(pen, new[] { new Point(cx - a, cy - a / 2), new Point(cx, cy + a / 2), new Point(cx + a, cy - a / 2) });
    }
}

/// <summary>Colores del menú desplegable: toman el tema actual.</summary>
public sealed class ThemedColors : ProfessionalColorTable
{
    public override Color ToolStripDropDownBackground => Theme.Surface;
    public override Color MenuBorder => Theme.FieldBorder;
    public override Color MenuItemBorder => Theme.Hover;
    public override Color MenuItemSelected => Theme.Hover;
    public override Color MenuItemSelectedGradientBegin => Theme.Hover;
    public override Color MenuItemSelectedGradientEnd => Theme.Hover;
    public override Color ImageMarginGradientBegin => Theme.Surface;
    public override Color ImageMarginGradientMiddle => Theme.Surface;
    public override Color ImageMarginGradientEnd => Theme.Surface;
    public override Color SeparatorDark => Theme.Border;
    public override Color SeparatorLight => Theme.Border;
}

public sealed class ThemedRenderer : ToolStripProfessionalRenderer
{
    public ThemedRenderer() : base(new ThemedColors()) => RoundedEdges = false;

    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        e.TextColor = Theme.Text;
        base.OnRenderItemText(e);
    }
}
