namespace WifiAudio.Sender;

/// <summary>Un par estéreo de canales ASIO que se puede transmitir.</summary>
public sealed record SourceOption(string Label, int FirstChannel)
{
    public override string ToString() => Label;
}

/// <summary>Datos específicos de cada consola: nombre del driver, pares de canales útiles y ayuda de ruteo.</summary>
public sealed class ConsoleProfile
{
    public required string Name { get; init; }
    public required string[] DriverHints { get; init; }
    public required SourceOption[] Sources { get; init; }
    public required string Note { get; init; }
    public required string Help { get; init; }

    public override string ToString() => Name;

    private static SourceOption[] Pairs(int channels, Func<int, string> label)
    {
        var list = new List<SourceOption>();
        for (int first = 1; first + 1 <= channels; first += 2)
            list.Add(new SourceOption(label(first), first));
        return list.ToArray();
    }

    public static readonly ConsoleProfile[] All =
    {
        new()
        {
            Name = "Behringer XR18 / MR18 / XR16 / XR12",
            DriverHints = new[] { "XR18", "X18", "XR16", "XR12", "MR18", "X-AIR", "XAIR", "X AIR" },
            Sources = new[] { new SourceOption("USB 17-18 · Main LR o bus asignado (recomendado)", 17) }
                .Concat(Pairs(16, a => $"USB {a}-{a + 1} · entradas {a}-{a + 1}"))
                .ToArray(),
            Note = "Main LR o un bus se eligen en la consola: asígnalo a USB 17/18 (USB Sends).",
            Help =
                "XR18 / MR18 (X AIR Edit):\n\n" +
                "1. Abre X AIR Edit y ve a In/Out → USB Sends.\n" +
                "2. En USB 17 y USB 18 elige el origen: Main L / Main R, o los dos lados de un bus estéreo (Bus 1-6, FX).\n" +
                "3. Si hay opción de punto de toma, usa post-fader para que respete el volumen.\n" +
                "4. En esta app deja 'USB 17-18'. Usa 48 kHz.\n\n" +
                "Si quieres transmitir otra cosa, repite el paso 2 con otro origen; la app no cambia.\n" +
                "XR16/XR12 tienen menos canales USB: elige un par que exista en tu modelo."
        },
        new()
        {
            Name = "Behringer X32 / M32 (tarjeta X-USB o X-UF)",
            DriverHints = new[] { "X32", "X-USB", "X-UF", "M32", "Behringer" },
            Sources = Pairs(32, a => $"Salida de tarjeta {a}-{a + 1}"),
            Note = "Requiere tarjeta X-USB/X-UF. Main LR o un bus se asignan en Routing → Card Out.",
            Help =
                "X32 / M32 (pasos generales; confirma los nombres de pantalla en tu firmware):\n\n" +
                "1. Necesitas la tarjeta de expansión X-USB (o X-UF) con su driver ASIO instalado.\n" +
                "2. Routing → Card Out: cada bloque de 8 canales de tarjeta tiene un origen. Para sacar mezclas, elige 'OUT 1-8' o 'OUT 9-16' en el bloque que vayas a usar.\n" +
                "3. Routing → Out (salidas): en las salidas elegidas pon como origen 'Main L/R' o el bus que quieras transmitir.\n" +
                "4. Aquí elige el par de tarjeta que corresponda a esas salidas.\n\n" +
                "Usa los medidores de la app para comprobar que llega la señal correcta."
        },
        new()
        {
            Name = "Behringer FLOW 8",
            DriverHints = new[] { "FLOW 8", "FLOW8", "FLOW" },
            Sources = new[]
            {
                new SourceOption("Canales 1-2 · Main LR (modo USB Streaming)", 1),
                new SourceOption("Canales 9-10 · Main LR (modo USB Recording)", 9),
                new SourceOption("Canales 3-4", 3),
                new SourceOption("Canales 5-6", 5),
                new SourceOption("Canales 7-8", 7),
            },
            Note = "La FLOW 8 solo envía por USB la mezcla Main y las entradas (no buses).",
            Help =
                "FLOW 8:\n\n" +
                "1. Instala el driver ASIO de FLOW 8 (Windows) y conecta la consola por USB.\n" +
                "2. En la consola: MENU → USB-MODE.\n" +
                "   • STREAMING: la mezcla principal (Main) llega en los canales 1-2.\n" +
                "   • RECORDING: llegan las entradas individuales y la mezcla Main L/R al final (canales 9-10).\n" +
                "3. Elige en esta app el par que corresponda al modo y confirma con los medidores.\n" +
                "4. Si hay cortes, aumenta el tamaño de búfer ASIO en el panel de control de FLOW 8.\n\n" +
                "Los buses de monitor y FX no se pueden enviar por USB en esta consola."
        },
        new()
        {
            Name = "Otra interfaz ASIO (genérica)",
            DriverHints = Array.Empty<string>(),
            Sources = Pairs(64, a => $"Canales {a}-{a + 1}"),
            Note = "Elige el driver y el par de canales de entrada ASIO a transmitir.",
            Help =
                "Interfaz genérica:\n\nElige el driver ASIO y el par de canales de entrada. " +
                "La mezcla o bus que llegue a ese par depende de la configuración de tu interfaz."
        },
    };
}
