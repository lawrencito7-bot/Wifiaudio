namespace WifiAudio.Sender;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        using var mutex = new Mutex(true, "WifiAudioSender.SingleInstance", out bool isNew);
        if (!isNew)
        {
            MessageBox.Show("WiFi Audio Sender ya está en ejecución (revisa el área de notificación).",
                "WiFi Audio", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm(args.Contains("--minimized")));
    }
}
