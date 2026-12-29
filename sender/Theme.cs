using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace WifiAudio.Sender;

/// <summary>Colores de la interfaz. Siguen el modo claro/oscuro y el color de acento de Windows.</summary>
public static class Theme
{
    public static bool IsDark { get; private set; }
    public static Color Back { get; private set; }
    public static Color Surface { get; private set; }
    public static Color Border { get; private set; }
    public static Color Text { get; private set; }
    public static Color SubText { get; private set; }
    public static Color Field { get; private set; }
    public static Color FieldBorder { get; private set; }
    public static Color Hover { get; private set; }
    public static Color Accent { get; private set; }
    public static Color AccentHover { get; private set; }
    public static Color AccentDown { get; private set; }
    public static Color AccentText { get; private set; }
    public static Color Success { get; private set; }
    public static Color Warning { get; private set; }
    public static Color Danger { get; private set; }

    static Theme() => Refresh();

    public static void Refresh()
    {
        bool dark = false;
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            dark = key?.GetValue("AppsUseLightTheme") is int v && v == 0;
        }
        catch { /* se usa el tema claro */ }
        IsDark = dark;

        if (dark)
        {
            Back = Color.FromArgb(32, 32, 32);
            Surface = Color.FromArgb(44, 44, 44);
            Border = Color.FromArgb(64, 64, 64);
            Text = Color.FromArgb(242, 242, 242);
            SubText = Color.FromArgb(160, 160, 160);
            Field = Color.FromArgb(56, 56, 56);
            FieldBorder = Color.FromArgb(82, 82, 82);
            Hover = Color.FromArgb(68, 68, 68);
            Success = Color.FromArgb(76, 217, 100);
            Warning = Color.FromArgb(255, 189, 46);
            Danger = Color.FromArgb(255, 99, 92);
        }
        else
        {
            Back = Color.FromArgb(243, 243, 243);
            Surface = Color.White;
            Border = Color.FromArgb(224, 224, 224);
            Text = Color.FromArgb(28, 28, 28);
            SubText = Color.FromArgb(104, 104, 104);
            Field = Color.FromArgb(250, 250, 250);
            FieldBorder = Color.FromArgb(204, 204, 204);
            Hover = Color.FromArgb(238, 238, 238);
            Success = Color.FromArgb(30, 160, 63);
            Warning = Color.FromArgb(214, 140, 0);
            Danger = Color.FromArgb(214, 48, 49);
        }

        var accent = ReadAccent();
        if (dark && Luma(accent) < 110) accent = Mix(accent, Color.White, 0.35f);
        if (!dark && Luma(accent) > 200) accent = Mix(accent, Color.Black, 0.25f);
        Accent = accent;
        AccentHover = Mix(accent, dark ? Color.White : Color.Black, 0.12f);
        AccentDown = Mix(accent, dark ? Color.White : Color.Black, 0.22f);
        AccentText = Luma(accent) > 150 ? Color.Black : Color.White;
    }

    private static Color ReadAccent()
    {
        try
        {
            if (Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\DWM", "AccentColor", null) is int v)
                return Color.FromArgb(v & 0xFF, (v >> 8) & 0xFF, (v >> 16) & 0xFF); // el valor viene como ABGR
        }
        catch { /* color por defecto */ }
        return Color.FromArgb(0, 120, 212);
    }

    public static double Luma(Color c) => 0.299 * c.R + 0.587 * c.G + 0.114 * c.B;

    public static Color Mix(Color a, Color b, float t) => Color.FromArgb(
        (int)(a.R + (b.R - a.R) * t),
        (int)(a.G + (b.G - a.G) * t),
        (int)(a.B + (b.B - a.B) * t));

    /// <summary>Color de fondo sobre el que está un control: el de la tarjeta o el de la ventana.</summary>
    public static Color SurfaceFor(Control c)
    {
        for (var p = c.Parent; p != null; p = p.Parent)
            if (p is CardPanel) return Surface;
        return Back;
    }

    /// <summary>Convierte píxeles de diseño (96 ppp) a píxeles reales de la pantalla del control.</summary>
    public static int S(Control c, int px) => (int)Math.Round(px * c.DeviceDpi / 96.0);

    public static GraphicsPath RoundRect(Rectangle r, int radius)
    {
        var path = new GraphicsPath();
        radius = Math.Max(0, Math.Min(radius, Math.Min(r.Width, r.Height) / 2));
        if (radius == 0)
        {
            path.AddRectangle(r);
            return path;
        }
        int d = radius * 2;
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    // ------------------------------------------------------------ ventana (barra de título oscura, etc.)
    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
    private static extern int SetWindowTheme(IntPtr hwnd, string subAppName, string? subIdList);

    private static int ToColorRef(Color c) => c.R | (c.G << 8) | (c.B << 16);

    /// <summary>Barras de desplazamiento oscuras/claras según el tema, para un control hijo.</summary>
    public static void ApplyScrollTheme(IntPtr hwnd)
    {
        try { SetWindowTheme(hwnd, IsDark ? "DarkMode_Explorer" : "Explorer", null); }
        catch { }
    }

    public static void ApplyToWindow(IntPtr hwnd)
    {
        try
        {
            int dark = IsDark ? 1 : 0;
            DwmSetWindowAttribute(hwnd, 20, ref dark, 4);            // barra de título oscura (Windows 10 20H1+)
            int caption = ToColorRef(Back);
            DwmSetWindowAttribute(hwnd, 35, ref caption, 4);         // color de la barra de título (Windows 11)
            int text = ToColorRef(Text);
            DwmSetWindowAttribute(hwnd, 36, ref text, 4);            // color del texto del título (Windows 11)
            int border = ToColorRef(Border);
            DwmSetWindowAttribute(hwnd, 34, ref border, 4);          // color del borde (Windows 11)
            SetWindowTheme(hwnd, IsDark ? "DarkMode_Explorer" : "Explorer", null); // barras de desplazamiento
        }
        catch { /* versiones antiguas de Windows: se ignora */ }
    }
}
