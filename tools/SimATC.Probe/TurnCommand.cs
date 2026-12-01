using SimATC.Core.Geo;
using SimATC.Core.Simulation;
using SimATC.Sim;

/// <summary>
/// Prueba del ladeo al virar en tierra (ADR-196, video de Marco en EGLL): pone un avión delante del tuyo que rueda en un
/// circuito (recta de 200 m, media vuelta a la derecha de 40 m de radio, recta de vuelta y otra media vuelta) y con una
/// tecla cambia cómo se escribe la velocidad de giro (ROTATION VELOCITY BODY Y): sin escribir (como hoy), con signo + o −.
/// Sirve para ver si el modelo deja de ladearse al empezar cada viraje, y con qué signo.
/// Uso: <c>dotnet run --project tools/SimATC.Probe -- --turn "texto del título" [metros]</c>, con MSFS abierto y tu avión en
/// tierra en un lugar abierto (una pista larga): el circuito va hacia la derecha de tu rumbo, unos 80 m.
/// </summary>
internal static class TurnCommand
{
    private const double StraightM = 200;
    private const double RadiusM = 40;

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

        // Arranca delante de tu avión con tu mismo rumbo; el circuito queda a la derecha.
        var start = GeoMath.Destination(me.Position, me.HeadingTrueDeg, meters);
        var h0 = me.HeadingTrueDeg;
        var id = await bridge.SpawnParkedAsync(new ParkedSpawnRequest(title, "TURN1", start, me.AltitudeMslFt, h0, 2), CancellationToken.None);
        Console.WriteLine($"Creado a {meters:0} m delante de ti (objeto {id}).");
        await Task.Delay(1500);
        bridge.SetEngines(id, true, 2);
        bridge.SetLights(id, LightFlags.Nav | LightFlags.Beacon | LightFlags.Taxi);

        // Altura del suelo: la que mide el simulador bajo el avión (como LUAW con los IA en tierra).
        var groundFt = me.AltitudeMslFt;
        var lockObj = new object();
        bridge.ObjectAltitude += (oid, alt, agl) =>
        {
            if (oid == id && agl < 50)
                lock (lockObj)
                    groundFt += (alt - groundFt) * 0.5;
        };

        var speedKt = 15.0;
        var sign = 0;
        var s = 0.0;
        var sinceAltitude = 0.0;
        var loop = 2 * StraightM + 2 * Math.PI * RadiusM;
        bridge.Frame += f =>
        {
            if (f.Paused)
                return;
            var v = speedKt * 0.514444;
            s = (s + v * f.RealSeconds) % loop;
            var (x, y, heading, turning) = At(s);
            var at = GeoMath.Destination(GeoMath.Destination(start, h0, y), h0 + 90, x);
            double alt;
            lock (lockObj)
                alt = groundFt;
            var yaw = turning ? v / RadiusM * 180 / Math.PI : 0;
            bridge.SetPose(id, new AircraftPose(at, alt, GeoMath.NormalizeDeg(h0 + heading), 0, 0, true, speedKt, speedKt, 1, 0, 0, yaw));
            sinceAltitude += f.RealSeconds;
            if (sinceAltitude >= 1)
            {
                sinceAltitude = 0;
                bridge.RequestAltitude(id);
            }
        };

        void Show()
        {
            bridge.GroundYawRateSign = sign;
            Console.WriteLine();
            Console.WriteLine($"  Velocidad de giro: {(sign == 0 ? "NO se escribe (como hoy)" : sign > 0 ? "se escribe con signo +" : "se escribe con signo −")}  (Y cambia)");
            Console.WriteLine($"  Velocidad: {speedKt:0} kt  (+ / − cambian de 5 en 5)   Q = salir");
        }
        Show();
        while (true)
        {
            var key = Console.ReadKey(intercept: true).Key;
            if (key == ConsoleKey.Q)
                break;
            if (key == ConsoleKey.Y)
                sign = sign == 0 ? 1 : sign > 0 ? -1 : 0;
            else if (key is ConsoleKey.OemPlus or ConsoleKey.Add)
                speedKt = Math.Min(30, speedKt + 5);
            else if (key is ConsoleKey.OemMinus or ConsoleKey.Subtract)
                speedKt = Math.Max(5, speedKt - 5);
            Show();
        }
        bridge.GroundYawRateSign = 0;
        bridge.Remove(id);
        await Task.Delay(500);
        Console.WriteLine("Avión quitado.");
        return 0;
    }

    /// <summary>Punto del circuito (x a la derecha, y adelante, en metros), rumbo relativo y si está virando.</summary>
    private static (double X, double Y, double Heading, bool Turning) At(double s)
    {
        if (s < StraightM)
            return (0, s, 0, false);
        s -= StraightM;
        var arc = Math.PI * RadiusM;
        if (s < arc)
        {
            var phi = s / RadiusM;
            return (RadiusM - RadiusM * Math.Cos(phi), StraightM + RadiusM * Math.Sin(phi), phi * 180 / Math.PI, true);
        }
        s -= arc;
        if (s < StraightM)
            return (2 * RadiusM, StraightM - s, 180, false);
        s -= StraightM;
        var p = s / RadiusM;
        return (RadiusM + RadiusM * Math.Cos(p), -RadiusM * Math.Sin(p), 180 + p * 180 / Math.PI, true);
    }
}
