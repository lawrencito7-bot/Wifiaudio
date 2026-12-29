using System.Diagnostics;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;

namespace WifiAudio.Sender;

public sealed record UpdateInfo(Version Version, string AssetName, string AssetUrl, string? Sha256);

/// <summary>Busca, descarga e instala actualizaciones desde las releases oficiales de GitHub.</summary>
public static class Updater
{
    private const string Repo = "lawrencito7-bot/Wifiaudio";

    private static readonly HttpClient Http = CreateClient();

    public static Version Current { get; } =
        ParseVersion(typeof(Updater).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion)
        ?? new Version(0, 0, 0);

    public static string CurrentText => Current.ToString(3);

    private static HttpClient CreateClient()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("WifiAudioSender/1.0");
        c.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return c;
    }

    private static Version? ParseVersion(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        text = text.Trim().TrimStart('v', 'V');
        int i = text.IndexOfAny(new[] { '+', '-', ' ' });
        if (i >= 0) text = text[..i];
        if (!Version.TryParse(text, out var v)) return null;
        return new Version(v.Major, v.Minor, Math.Max(0, v.Build));
    }

    /// <summary>Devuelve la versión nueva disponible, o null si ya está al día o no hay releases.</summary>
    public static async Task<UpdateInfo?> CheckAsync(CancellationToken ct = default)
    {
        using var resp = await Http.GetAsync($"https://api.github.com/repos/{Repo}/releases/latest", ct);
        if (resp.StatusCode == HttpStatusCode.NotFound) return null; // todavía no hay releases
        resp.EnsureSuccessStatusCode();

        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
        var root = doc.RootElement;
        var latest = ParseVersion(root.GetProperty("tag_name").GetString());
        if (latest == null || latest <= Current) return null;

        string prefix = Environment.Is64BitProcess ? "WifiAudio-Sender-Setup-" : "WifiAudio-Sender-x86-Setup-";
        foreach (var a in root.GetProperty("assets").EnumerateArray())
        {
            string name = a.GetProperty("name").GetString() ?? "";
            if (!name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ||
                !name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                continue;

            string url = a.GetProperty("browser_download_url").GetString() ?? "";
            string? sha = null;
            if (a.TryGetProperty("digest", out var d) && d.ValueKind == JsonValueKind.String)
            {
                string? ds = d.GetString();
                if (ds != null && ds.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase)) sha = ds[7..];
            }
            if (url.Length > 0) return new UpdateInfo(latest, name, url, sha);
        }
        return null;
    }

    /// <summary>Descarga el instalador a una carpeta temporal y comprueba su huella SHA-256 si GitHub la ofrece.</summary>
    public static async Task<string> DownloadAsync(UpdateInfo info, CancellationToken ct = default)
    {
        string dir = Path.Combine(Path.GetTempPath(), "WifiAudioUpdate");
        Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, info.AssetName);

        using (var resp = await Http.GetAsync(info.AssetUrl, HttpCompletionOption.ResponseHeadersRead, ct))
        {
            resp.EnsureSuccessStatusCode();
            await using var fs = File.Create(path);
            await resp.Content.CopyToAsync(fs, ct);
        }

        if (info.Sha256 != null)
        {
            await using var s = File.OpenRead(path);
            string hash = Convert.ToHexString(await SHA256.HashDataAsync(s, ct));
            if (!hash.Equals(info.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                s.Close();
                File.Delete(path);
                throw new InvalidOperationException("La descarga está dañada (la huella SHA-256 no coincide).");
            }
        }
        return path;
    }

    /// <summary>Ejecuta el instalador sin ventanas; cierra y vuelve a abrir la aplicación.</summary>
    public static void LaunchInstaller(string path) =>
        Process.Start(new ProcessStartInfo(path, "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /CLOSEAPPLICATIONS")
        {
            UseShellExecute = true,
        });
}
