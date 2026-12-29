namespace WifiAudio.Sender;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();

        using var mutex = new Mutex(true, "WifiAudioSender.SingleInstance", out bool isNew);
        if (!isNew)
        {
            ThemedDialog.ShowMessage(null, "WiFi Audio ya está abierto",
                "WiFi Audio Sender ya está en ejecución. Revisa el área de notificación, junto al reloj.");
            return;
        }

        Application.Run(new MainForm(args.Contains("--minimized")));
    }
}
