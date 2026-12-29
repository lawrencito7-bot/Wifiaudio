using System.Text.Json;

namespace WifiAudio.Sender;

public sealed class Settings
{
    public string Console { get; set; } = "";
    public string Driver { get; set; } = "";
    public int FirstChannel { get; set; } = 17;      // canal ASIO (base 1) que se envía como L; el siguiente es R
    public string TargetIp { get; set; } = "192.168.1.100";
    public string StreamName { get; set; } = "XR18LR";
    public int Port { get; set; } = 6980;
    public int SampleRate { get; set; } = 48000;
    public bool VerifyPairing { get; set; } = true;  // espera la confirmación del plugin de OBS
    public bool AutoStream { get; set; } = true;
    public bool WindowsStartup { get; set; }
    public bool AutoUpdate { get; set; } = true;

    private static string FilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "WifiAudio", "sender.json");

    public static Settings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new Settings();
        }
        catch { /* configuración dañada: se usan los valores por defecto */ }
        return new Settings();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { /* no es crítico */ }
    }
}
