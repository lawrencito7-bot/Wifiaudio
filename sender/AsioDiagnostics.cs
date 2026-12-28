using System.Text;
using Microsoft.Win32;
using NAudio.Wave;

namespace WifiAudio.Sender;

/// <summary>Informe de los drivers ASIO instalados, en las vistas de registro de 64 y de 32 bits.</summary>
public static class AsioDiagnostics
{
    public static string Report()
    {
        var sb = new StringBuilder();
        sb.AppendLine($"Esta aplicación es de {(Environment.Is64BitProcess ? "64" : "32")} bits, " +
                      $"Windows es de {(Environment.Is64BitOperatingSystem ? "64" : "32")} bits.");

        var views = new[]
        {
            (RegistryView.Registry64, "Drivers ASIO de 64 bits"),
            (RegistryView.Registry32, "Drivers ASIO de 32 bits"),
        };
        foreach (var (view, label) in views)
        {
            sb.AppendLine().AppendLine(label + ":");
            try
            {
                using var baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
                using var asio = baseKey.OpenSubKey(@"SOFTWARE\ASIO");
                var names = asio?.GetSubKeyNames() ?? Array.Empty<string>();
                if (names.Length == 0) sb.AppendLine("  (ninguno)");
                foreach (var n in names) sb.AppendLine("  • " + n);
            }
            catch (Exception ex)
            {
                sb.AppendLine("  error: " + ex.Message);
            }
        }

        sb.AppendLine().AppendLine("Lista que ve esta aplicación:");
        try
        {
            var list = AsioOut.GetDriverNames();
            if (list.Length == 0) sb.AppendLine("  (ninguno)");
            foreach (var n in list) sb.AppendLine("  • " + n);
        }
        catch (Exception ex)
        {
            sb.AppendLine("  error: " + ex.Message);
        }

        sb.AppendLine().AppendLine(
            "Si el driver de la consola aparece solo en 'de 32 bits', usa el instalador x86 del emisor. " +
            "Si no aparece en ninguna lista, reinstala el driver de la consola y reinicia Windows.");
        return sb.ToString();
    }
}
