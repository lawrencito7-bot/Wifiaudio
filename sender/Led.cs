using System.Drawing.Drawing2D;

namespace WifiAudio.Sender;

/// <summary>Luz circular de estado (verde / rojo / ámbar / gris).</summary>
public sealed class Led : Control
{
    private Color _color = Color.Gray;

    public Led()
    {
        Size = new Size(22, 22);
        DoubleBuffered = true;
    }

    public Color LedColor
    {
        get => _color;
        set
        {
            if (_color == value) return;
            _color = value;
            Invalidate();
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var rect = new Rectangle(1, 1, Width - 3, Height - 3);
        using var fill = new SolidBrush(_color);
        e.Graphics.FillEllipse(fill, rect);
        using var pen = new Pen(Color.FromArgb(110, 0, 0, 0), 1.5f);
        e.Graphics.DrawEllipse(pen, rect);
    }
}
