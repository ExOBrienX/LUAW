using SimATC.App.Audio;

/// <summary>
/// Prueba de mandos para el botón de hablar (V-16, ADR-198): lista los mandos que ve Windows (joystick, HOTAS, volante,
/// DualSense…) y muestra en vivo cada botón que se aprieta, con el mismo lector que usa LUAW. No necesita el simulador.
/// Uso: <c>dotnet run --project tools/SimATC.Probe -- --joystick</c>. Q o Esc para salir.
/// </summary>
internal static class JoystickCommand
{
    public static async Task<int> RunAsync()
    {
        var pads = PttPad.Connected();
        if (pads.Count == 0)
        {
            Console.WriteLine("Windows no ve ningún mando. Conéctalo y revisa que aparezca en \"Configurar dispositivos de juego USB\" (joy.cpl).");
            return 1;
        }
        Console.WriteLine("Mandos conectados:");
        foreach (var p in pads)
            Console.WriteLine($"  [{p.Id}] {p.Name} ({p.Key})");
        Console.WriteLine("Aprieta botones (Q o Esc para salir)…");

        var before = PttPad.Snapshot();
        while (true)
        {
            if (!Console.IsInputRedirected && Console.KeyAvailable && Console.ReadKey(intercept: true).Key is ConsoleKey.Q or ConsoleKey.Escape)
                break;
            var now = PttPad.Snapshot();
            foreach (var (id, state) in now)
            {
                var old = before.GetValueOrDefault(id);
                var key = pads.FirstOrDefault(p => p.Id == id).Key ?? $"#{id}";
                for (var b = 0; b < PttPad.MaxButton; b++)
                {
                    var mask = 1ul << b;
                    if ((state & mask) != 0 && (old & mask) == 0)
                        Console.WriteLine($"  {DateTime.Now:HH:mm:ss.f}  {PttPad.Label(key, b + 1)}  apretado");
                    else if ((state & mask) == 0 && (old & mask) != 0)
                        Console.WriteLine($"  {DateTime.Now:HH:mm:ss.f}  {PttPad.Label(key, b + 1)}  suelto");
                }
            }
            before = now;
            await Task.Delay(40);
        }
        return 0;
    }
}
