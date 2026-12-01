using SimATC.Core;
using SimATC.Core.Airports;
using SimATC.Core.Engine;
using SimATC.Core.Fleet;
using SimATC.Core.Flight;
using SimATC.Core.Geo;
using SimATC.Core.Simulation;
using SimATC.Core.Taxi;
using SimATC.Sim;

/// <summary>
/// Una sola llegada de prueba con el motor de LUAW (ADR-196, pedido de Marco): aparece en la final a pocas millas, aterriza,
/// sale por una calle y rueda a un puesto, igual que el tráfico IA pero solo ella, para mirar todo el recorrido de cerca.
/// La tecla Y cambia cómo se escribe la velocidad de giro en tierra (no se escribe, signo +, signo −).
/// Uso: <c>dotnet run --project tools/SimATC.Probe -- --arrival ICAO PISTA "texto del título" [millas, 12 por defecto: desde menos de ~10 el plan de llegada vuelve a salir a buscar la aproximación]</c>, con MSFS abierto,
/// LUAW cerrado y tu avión en ese aeropuerto.
/// </summary>
internal static class ArrivalCommand
{
    /// <summary>Todo lo que muestra va también a <c>probe-arrival.log</c> (carpeta actual); un error queda escrito y no cierra de golpe.</summary>
    public static async Task<int> RunAsync(string icao, string runway, string search, double startNm)
    {
        var path = Path.GetFullPath("probe-arrival.log");
        using var file = new StreamWriter(path, append: false) { AutoFlush = true };
        var console = Console.Out;
        Console.SetOut(new TeeWriter(console, file));
        Console.WriteLine($"Log de esta prueba: {path}");
        try
        {
            return await RunCoreAsync(icao, runway, search, startNm);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"ERROR: {ex}");
            Console.WriteLine("Presiona Enter para salir.");
            Console.ReadLine();
            return 1;
        }
        finally
        {
            Console.SetOut(console);
        }
    }

    /// <summary>Una tecla si hay; sin consola interactiva (entrada redirigida) nunca hay.</summary>
    private static ConsoleKey? TryReadKey()
    {
        try
        {
            return !Console.IsInputRedirected && Console.KeyAvailable ? Console.ReadKey(intercept: true).Key : null;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    private sealed class TeeWriter(TextWriter a, TextWriter b) : TextWriter
    {
        private readonly Lock _lock = new();
        public override System.Text.Encoding Encoding => a.Encoding;

        public override void Write(char value)
        {
            lock (_lock)
            {
                a.Write(value);
                b.Write(value);
            }
        }

        public override void WriteLine(string? value)
        {
            lock (_lock)
            {
                a.WriteLine(value);
                b.WriteLine(value);
            }
        }
    }

    private static async Task<int> RunCoreAsync(string icao, string runway, string search, double startNm)
    {
        using var bridge = new SimConnectBridge(m => Console.WriteLine($"  [sim] {m}"));
        UserAircraftState? user = null;
        bridge.UserStateUpdated += s => user = s;
        bridge.Start();
        for (var i = 0; i < 40 && (!bridge.IsConnected || user is null); i++)
            await Task.Delay(250);
        if (!bridge.IsConnected || user is null)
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
            Console.WriteLine("Otros que coinciden (para elegir otro, pon más del título): " + string.Join(" | ", titles.Skip(1).Take(10)));

        var provider = new AirportProvider(bridge, new AirportCache(AppPaths.AirportCache));
        var (airport, _) = await provider.GetAsync(icao.ToUpperInvariant(), false, CancellationToken.None);
        var graph = TaxiGraph.Build(airport);
        if (FlightPlanner.LandingFor(airport, graph, runway.ToUpperInvariant(), PerformanceCategory.MediumJet) is not { } landing0)
        {
            Console.WriteLine($"{airport.Icao} no tiene la pista {runway}.");
            return 1;
        }

        // El puesto de pasajeros más cerca por rodaje desde la salida prevista, sin media vuelta (como BestExit).
        var minRoll = FlightPlanner.MinRolloutM(PerformanceCategory.MediumJet);
        var stand = -1;
        var bestLength = double.MaxValue;
        var exitNode = graph.RunwayEntries[landing0.ExitEntry];
        for (var i = 0; i < airport.Parkings.Count; i++)
        {
            if (airport.Parkings[i].Type is not (ParkingType.GateMedium or ParkingType.GateHeavy))
                continue;
            if (graph.FindRoute(exitNode.EntryNode, graph.ParkingNode(i)) is not { } r || graph.HasUTurn(r, exitNode.RunwayNode))
                continue;
            var length = 0.0;
            for (var k = 0; k + 1 < r.Nodes.Count; k++)
                length += LocalPoint.Distance(graph.Position(r.Nodes[k]), graph.Position(r.Nodes[k + 1]));
            if (length < bestLength)
                (bestLength, stand) = (length, i);
        }
        if (stand < 0)
        {
            Console.WriteLine("No hay un puesto de pasajeros al que se llegue desde esa pista.");
            return 1;
        }
        var landing = FlightPlanner.BestExit(graph, landing0.TowardSide(airport.Parkings[stand].Position, minRoll), stand, minRoll);
        Console.WriteLine($"{airport.Icao} pista {landing.Ident}: salida por {graph.RunwayEntries[landing.ExitEntry].TaxiwayName}, " +
                          $"puesto {airport.Parkings[stand].Name} {airport.Parkings[stand].Number} ({bestLength:0} m de rodaje).");

        var engine = new TrafficEngine(bridge, m => Console.WriteLine($"  {DateTime.Now:HH:mm:ss} {m}")) { ActiveAirportIcao = airport.Icao };
        bridge.Frame += engine.OnFrame;
        engine.ArrivalPreview = (f, pl) => DepartureAgent.ArrivalRouteFor(graph, pl, f.StandIndex);
        DepartureAgent? ground = null;
        engine.ArrivalHandoff = f =>
        {
            if (f.Landing is not { } l || l.ExitEntry < 0)
                return null;
            ground = DepartureAgent.PlanArrival(f.ObjectId, f.Callsign, airport, graph, graph.RunwayEntries[l.ExitEntry], f.StandIndex,
                f.Position, f.HeadingDeg, f.SpeedKt, AircraftPerformance.MediumJet, 2, 0, 34, WakeCategory.Medium);
            return ground;
        };
        var parked = false;
        engine.ArrivalParked += _ => parked = true;

        var from = GeoMath.Destination(landing.Threshold, GeoMath.NormalizeDeg(landing.HeadingDeg + 180), startNm * 1852);
        var (path, _, _) = FlightPlanner.Arrival(airport, landing, from, landing.HeadingDeg);
        var model = new AircraftModel(title, ModelSource.Fsltl, "A320", "", WakeCategory.Medium, 2, 34, ["GATE"], []);
        var flight = new AirborneAgent("TST001", "TST", "A320", "XXXX", airport.Icao, model, PerformanceCategory.MediumJet, path, from,
            landing.ElevationFt + startNm * 318, landing.HeadingDeg, 210, -800, 30_000, landing)
        { ControlledArrival = true, StandIndex = stand };
        engine.AddFlight(flight);
        Console.WriteLine($"Llegada TST001 a {startNm:0.0} NM de la {landing.Ident}. Mira con la cámara libre o de drone.");

        var sign = 0;
        void Show()
        {
            bridge.GroundYawRateSign = sign;
            Console.WriteLine($"  Velocidad de giro en tierra: {(sign == 0 ? "NO se escribe (como hoy)" : sign > 0 ? "signo +" : "signo −")}  (Y cambia, Q sale)");
        }
        Show();
        var nextStatus = DateTime.UtcNow;
        while (true)
        {
            // Dónde está, cada 3 s: para saber hacia dónde mirar y en qué fase va.
            if (DateTime.UtcNow >= nextStatus)
            {
                nextStatus = DateTime.UtcNow.AddSeconds(3);
                var me = user is { } u ? u.Position : airport.Reference;
                if (ground is { } g)
                    Console.WriteLine($"  [estado] en tierra: {g.Phase}, {g.SpeedKt:0} kt, rumbo {g.HeadingDeg:0}°, a {GeoMath.DistanceM(me, g.Pose(1).Position):0} m de ti");
                else
                    Console.WriteLine($"  [estado] {flight.Phase}, {flight.AltitudeFt:0} ft, {flight.SpeedKt:0} kt, " +
                                      $"a {GeoMath.DistanceM(flight.Position, landing.Threshold) / 1852:0.0} NM de la cabecera, " +
                                      $"a {GeoMath.DistanceM(me, flight.Position) / 1852:0.0} NM de ti, " +
                                      (flight.Injected ? $"en el simulador (objeto {flight.ObjectId})" : flight.SpawnPending ? "creándose…" : "todavía no creado"));
            }
            if (TryReadKey() is { } key)
            {
                if (key == ConsoleKey.Q)
                    break;
                if (key == ConsoleKey.Y)
                {
                    sign = sign == 0 ? 1 : sign > 0 ? -1 : 0;
                    Show();
                }
            }
            if (parked)
            {
                Console.WriteLine("Llegó a su puesto. Q para quitarlo y salir.");
                parked = false;
            }
            await Task.Delay(100);
        }
        bridge.GroundYawRateSign = 0;
        engine.Clear();
        await Task.Delay(1500);
        Console.WriteLine("Listo.");
        return 0;
    }
}
