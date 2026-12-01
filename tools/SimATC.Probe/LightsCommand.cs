using SimATC.Core.Geo;
using SimATC.Core.Simulation;
using SimATC.Sim;

/// <summary>
/// Prueba de luces de un modelo de tráfico (ADR-193, pedido de Marco): pone un avión frente al tuyo, mirándote, y con teclas
/// enciende o apaga cada luz con los mismos eventos que usa LUAW con los IA. Sirve para ver qué luces tiene cada modelo
/// (FSLTL, AIG) y cómo se ven.
/// Uso: <c>dotnet run --project tools/SimATC.Probe -- --lights "texto del título" [metros]</c>, con MSFS abierto y tu avión en
/// tierra. Si el texto coincide con varios títulos, usa el primero y lista otros.
/// </summary>
internal static class LightsCommand
{
    private static readonly (ConsoleKey Key, LightFlags Flag, string Name)[] Keys =
    [
        (ConsoleKey.N, LightFlags.Nav, "navegación (N)"),
        (ConsoleKey.B, LightFlags.Beacon, "anticolisión/beacon (B)"),
        (ConsoleKey.S, LightFlags.Strobe, "estrobos (S)"),
        (ConsoleKey.L, LightFlags.Landing, "aterrizaje (L)"),
        (ConsoleKey.T, LightFlags.Taxi, "rodaje/taxi (T)"),
        (ConsoleKey.O, LightFlags.Logo, "logo (O)"),
        (ConsoleKey.W, LightFlags.Wing, "ala (W)"),
    ];

    public static async Task<int> RunAsync(string search, double meters)
    {
        using var bridge = new SimConnectBridge(_ => { });
        UserAircraftState? user = null;
        bridge.UserStateUpdated += s => user = s;
        bridge.Start();
        for (var i = 0; i < 40 && (!bridge.IsConnected || user is null); i++)
            await Task.Delay(250);
        if (!bridge.IsConnected || user is not { } me)
        {
            Console.WriteLine("Sin conexión con MSFS (o sin datos de tu avión) en 10 s.");
            return 1;
        }
        var titles = (await bridge.EnumerateAircraftTitlesAsync(CancellationToken.None))
            .Where(t => t.Contains(search, StringComparison.OrdinalIgnoreCase)).Distinct().Order(StringComparer.OrdinalIgnoreCase).ToList();
        if (titles.Count == 0)
        {
            Console.WriteLine($"Ningún título contiene \"{search}\".");
            return 1;
        }
        var title = titles[0];
        Console.WriteLine($"Modelo: {title}");
        if (titles.Count > 1)
            Console.WriteLine("Otros que coinciden: " + string.Join(" | ", titles.Skip(1).Take(8)));

        // Delante de tu avión, mirándote (se ven las luces de frente).
        var at = GeoMath.Destination(me.Position, me.HeadingTrueDeg, meters);
        var heading = GeoMath.NormalizeDeg(me.HeadingTrueDeg + 180);
        var id = await bridge.SpawnParkedAsync(new ParkedSpawnRequest(title, "LIGHT1", at, me.AltitudeMslFt, heading, 2), CancellationToken.None);
        Console.WriteLine($"Creado a {meters:0} m delante de ti (objeto {id}).");
        var lights = LightFlags.None;
        var engines = false;
        void Show()
        {
            Console.WriteLine();
            foreach (var (_, flag, name) in Keys)
                Console.WriteLine($"  [{(lights.HasFlag(flag) ? "X" : " ")}] {name}");
            Console.WriteLine($"  [{(engines ? "X" : " ")}] motores (E)");
            Console.WriteLine("  1 = estacionado, 2 = rodaje, 3 = despegue/aproximación, 4 = en tierra tras aterrizar, A = todas, 0 = ninguna, Q = salir");
        }
        Show();
        while (true)
        {
            var key = Console.ReadKey(intercept: true).Key;
            if (key == ConsoleKey.Q)
                break;
            // Las mismas combinaciones que usa LUAW en cada fase (DepartureAgent.Lights y AirborneAgent.Lights).
            lights = key switch
            {
                ConsoleKey.A => Keys.Aggregate(LightFlags.None, (f, k) => f | k.Flag),
                ConsoleKey.D0 or ConsoleKey.NumPad0 => LightFlags.None,
                ConsoleKey.D1 or ConsoleKey.NumPad1 => LightFlags.Nav,
                ConsoleKey.D2 or ConsoleKey.NumPad2 => LightFlags.Nav | LightFlags.Beacon | LightFlags.Taxi,
                ConsoleKey.D3 or ConsoleKey.NumPad3 => LightFlags.Nav | LightFlags.Beacon | LightFlags.Strobe | LightFlags.Landing,
                ConsoleKey.D4 or ConsoleKey.NumPad4 => LightFlags.Nav | LightFlags.Beacon | LightFlags.Strobe | LightFlags.Landing | LightFlags.Taxi,
                _ => Keys.FirstOrDefault(k => k.Key == key) is { Flag: not LightFlags.None } k ? lights ^ k.Flag : lights,
            };
            if (key == ConsoleKey.E)
            {
                engines = !engines;
                bridge.SetEngines(id, engines, 2);
            }
            bridge.SetLights(id, lights);
            Show();
        }
        bridge.Remove(id);
        await Task.Delay(500);
        Console.WriteLine("Avión quitado.");
        return 0;
    }
}
