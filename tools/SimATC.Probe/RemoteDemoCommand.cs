using System.Net;
using SimATC.Core.Airports;
using SimATC.Core.Efb;
using SimATC.Core.Geo;
using SimATC.Core.Remote;

/// <summary>
/// Demostración de la segunda pantalla (RF-44b, ADR-220) sin simulador: servidor en 127.0.0.1 con aviones y radio de
/// prueba que se mueven, para ver la página del móvil en un navegador. Ctrl+C para salir.
/// </summary>
internal static class RemoteDemoCommand
{
    /// <param name="firstPort">Uno propio: así la demostración nunca se confunde con LUAW si está abierto.</param>
    public static async Task<int> RunAsync(int firstPort = RemoteProtocol.DefaultPort + 20)
    {
        const string key = "DEMO234567";
        using var server = new RemoteScreenServer(key, Console.WriteLine, IPAddress.Loopback,
            File.Exists(WorldMap.DefaultPath) ? WorldMap.DefaultPath : Path.GetFullPath(Path.Combine("data", "map", "world-50m.json")));
        // Las siluetas del radar, desde el repo (en la app salen de sus recursos).
        foreach (var png in Directory.Exists(Path.Combine("src", "SimATC.App", "Assets", "Planes")) ? Directory.GetFiles(Path.Combine("src", "SimATC.App", "Assets", "Planes"), "*.png") : [])
            server.AddFile($"/img/{Path.GetFileName(png)}", File.ReadAllBytes(png), "image/png");
        // Los controles del móvil: la demo acepta las órdenes y devuelve el estado (en LUAW las ejecuta de verdad).
        var mode = SimATC.Core.CommsMode.Text;
        var panel = RemoteCommands.PanelRadar;
        var typed = new System.Collections.Concurrent.ConcurrentQueue<string>();
        var tuned = false;
        // TEST DATA: "Qué decir ahora" de la demo.
        byte[] Say() => RemoteSayFeed.Build(new RemoteSayView("Pide el rodaje a Demo Ground.", tuned ? null : "Demo Ground 121.900 (COM1)",
            "ATIS SCEL 132.100", "Demo Departure 119.700", "4521",
            [new RemoteSuggestion("DEMO123, request taxi", "DEMO one two three, request taxi"), new RemoteSuggestion("DEMO123, ready to copy", null)],
            [new RemoteAsk("Siempre", "say again", "Que repita el último mensaje"), new RemoteAsk("En tierra", "request runway 17R", "Otra pista para despegar")],
            [("QNH", "1015"), ("Pista", "17L")], "Se envía por COM1"));
        server.PublishState(RemoteCommands.State(mode, panel));
        server.PublishSay(Say());
        // TEST DATA: parte D (aviso abierto, plan, pushback y ajustes) de la demo.
        var demoAt = new GeoPoint(-33.393, -70.786);
        var noticeOpen = true;
        string depRwy = "17L", sid = "DEMO1A", turn = "left", trafficLevel = "Medio";
        var pushOpen = false;
        bool pushing = false, pushDone = false;
        double pushHdg = 175, pushStartT = 0, pushProgress = 0, nowT = 0;
        const double StandHdg = 85;
        GeoPoint PushHome() => GeoMath.Destination(GeoMath.Destination(demoAt, 265, 25), 220, 25);
        var pushEnd = PushHome();
        static GeoPoint Lerp(GeoPoint a, GeoPoint b, double f) => new(a.LatDeg + (b.LatDeg - a.LatDeg) * f, a.LonDeg + (b.LonDeg - a.LonDeg) * f);
        GeoPoint[] PushPath() => [demoAt, GeoMath.Destination(demoAt, 265, 25), pushEnd];
        var voice = true;
        int len = 20, deg = 90, rad = 20, end = 5, volume = 80;
        byte[] Alert() => RemotePanelFeed.Alert(
            noticeOpen ? new RemoteNotice(1, "¿Por qué pista sales?", "Tu plan sale por la 17R, pero en SCEL la pista de salidas en uso es la 17L.",
                "Usar la de LUAW (17L)", "Mantener la de mi plan (17R)", false) : null,
            new RemoteToast(1, "Cambio de pista de salida: ahora sales por la " + depRwy + "."));
        byte[] Plan() => RemotePanelFeed.FlightPlan(new RemoteFlightPlanView(true, "DEMO123 · SCEL → SCIE", "Plan cargado de SimBrief.", false, true,
            ["La STAR del plan no empalma con la pista en uso."], [new RemoteRow("Tipo", "A20N"), new RemoteRow("Crucero", "FL240")],
            "Pistas en uso: 17L salidas, 17R llegadas.", "",
            new RemoteRunwayPick([new SimATC.Core.Atc.RunwayOption("17L", true, "salidas"), new SimATC.Core.Atc.RunwayOption("17R", true, "llegadas"),
                new SimATC.Core.Atc.RunwayOption("35R", false, "")], depRwy, true, ""),
            new RemoteProcedurePick(["DEMO1A", "DEMO2B · no empalma con tu ruta"], sid, ["DEMO1", "DEMO2"], "DEMO1", ["Empalma con tu ruta"], ["DEMO2B: no empalma"],
                [new SimATC.Core.Plan.LegRow("DEMO1", "Directo", "A050", "")]),
            new RemoteRunwayPick([new SimATC.Core.Atc.RunwayOption("20", true, "")], "20", false, "Se elige en vuelo."),
            new RemoteProcedurePick(["DEMO3C"], "DEMO3C", [], null, [], [], []),
            new RemoteProcedurePick(["RNAV 20"], "RNAV 20", [], null, ["La de la pista en uso"], [], []),
            [new RemoteFix("DEMO1", "DEMO1A", "5000", true), new RemoteFix("DEMO2", "UL300", "FL240", false)]));
        byte[] Push()
        {
            // Lejos del puesto: "no se alcanza" (en rojo), como el planificador de LUAW.
            var far = GeoMath.DistanceM(demoAt, pushEnd) > 120;
            var crew = pushDone ? "Pushback terminado, frenos puestos." : pushing ? "Empujando…" : "";
            return RemotePanelFeed.Pushback(new RemotePushView(true, "Cola a la izquierda, 45 m", pushOpen, turn, len, deg, rad, end,
                $"{GeoMath.DistanceM(demoAt, pushEnd) + 10:0} m", $"{pushHdg:000}°", "sur", far ? "No se alcanza con este radio." : "Termina sobre la calle",
                far ? "bad" : "ok", !far && !pushing && !pushDone, !pushing && !pushDone, pushing, pushDone, pushProgress, crew,
                pushOpen ? PushPath() : [], pushHdg));
        }
        byte[] Cfg() => RemotePanelFeed.Settings(
        [
            new RemoteSetting("voice", "Voz", "Voz activada", "bool", voice ? "1" : "0"),
            new RemoteSetting("volume", "Voz", "Volumen", "num", volume.ToString(System.Globalization.CultureInfo.InvariantCulture), Min: 0, Max: 100, Step: 5),
            new RemoteSetting("traffic", "Tráfico", "Nivel de tráfico", "choice", trafficLevel, ["Bajo", "Medio", "Alto"]),
        ]);
        void PublishD()
        {
            server.PublishAlert(Alert());
            server.PublishFlightPlan(Plan());
            server.PublishPush(Push());
            server.PublishSettings(Cfg());
        }
        PublishD();
        server.CommandReceived += c =>
        {
            Console.WriteLine($"Orden del móvil: {c.Name} = {c.Value}");
            switch (c.Name)
            {
                case RemoteCommands.Mode:
                    mode = Enum.Parse<SimATC.Core.CommsMode>(c.Value);
                    break;
                case RemoteCommands.Panel:
                    panel = c.Value;
                    break;
                case RemoteCommands.Say:
                    typed.Enqueue(c.Value);
                    break;
                case RemoteCommands.Tune when c.Value == RemoteCommands.TuneStep:
                    tuned = true;
                    break;
                case RemoteCommands.Notice:
                    noticeOpen = false;
                    break;
                case RemoteCommands.Pick:
                    var (field, option) = RemoteCommands.Split(c.Value);
                    if (field == "deprwy")
                        depRwy = option;
                    else if (field == "sid")
                        sid = option;
                    break;
                case RemoteCommands.Push:
                    var (k, v) = RemoteCommands.Split(c.Value, '=');
                    var n = int.TryParse(v, out var x) ? x : 0;
                    switch (k)
                    {
                        case "open": pushOpen = true; pushDone = false; pushProgress = 0; break;
                        case "start" when pushOpen && !pushing: pushing = true; pushStartT = nowT; break;
                        case "stop": pushing = false; break;
                        case "reset": pushEnd = PushHome(); pushHdg = 175; break;
                        case "close": pushOpen = pushing = pushDone = false; pushProgress = 0; break;
                        case RemoteCommands.PushTo when RemoteCommands.TryParsePushTo(v, out var at, out var h): pushEnd = at; pushHdg = Math.Round(h); break;
                        case "left" or "straight" or "right": turn = k; break;
                        case "len": len = n; break;
                        case "deg": deg = n; break;
                        case "rad": rad = n; break;
                        case "end": end = n; break;
                    }
                    break;
                case RemoteCommands.Set:
                    var (sk, sv) = RemoteCommands.Split(c.Value);
                    if (sk == "voice")
                        voice = sv == "1";
                    else if (sk == "volume")
                        volume = int.Parse(sv, System.Globalization.CultureInfo.InvariantCulture);
                    else if (sk == "traffic")
                        trafficLevel = sv;
                    break;
            }
            server.PublishState(RemoteCommands.State(mode, panel));
            server.PublishSay(Say());
            PublishD();
        };
        if (!server.Start(firstPort))
            return 1;
        Console.WriteLine($"Abre {RemoteProtocol.Url("127.0.0.1", server.Port, key)}");
        using var cts = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };

        // Si hay un aeropuerto en la caché de LUAW (SCEL), se dibuja entero; si no, solo las pistas de prueba.
        var cached = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LUAW", "cache", "airports", "SCEL.json");
        var airport = File.Exists(cached) ? AirportCache.Deserialize(File.ReadAllText(cached))?.Airport : null;
        // TEST DATA: un aeropuerto inventado con dos pistas paralelas, una ruta y unos aviones.
        var center = airport?.Reference ?? new GeoPoint(-33.39, -70.79);
        Runway[] runways =
        [
            Runway.FromCenter(GeoMath.Destination(center, 265, 800), 175, 3800, 45, 1600, 17, RunwayDesignator.Left, 35, RunwayDesignator.Right),
            Runway.FromCenter(GeoMath.Destination(center, 85, 800), 175, 3750, 55, 1600, 17, RunwayDesignator.Right, 35, RunwayDesignator.Left),
        ];
        var route = new List<(GeoPoint, string)>
        {
            (GeoMath.Destination(center, 175, 2000), "RW17L"), (GeoMath.Destination(center, 180, 15000), "DEMO1"),
            (GeoMath.Destination(center, 200, 40000), "DEMO2"), (GeoMath.Destination(center, 230, 90000), "DEMO3"),
        };
        if (airport is not null)
            server.PublishAirports(RemoteMapFeed.BuildAirports([airport]));
        // TEST DATA: plan con una SID inventada (un tramo publicado y uno aproximado) y una ruta de rodaje recta.
        var sidA = GeoMath.Destination(center, 175, 6000);
        var sidB = GeoMath.Destination(center, 200, 20000);
        var sidC = GeoMath.Destination(center, 215, 40000);
        server.PublishPlan(RemoteMapFeed.BuildPlan(new RemotePlanData(
            ["17L"], ["17R"], [(GeoMath.Destination(center, 90, 300), 175.0)],
            SimATC.Core.Plan.RouteGeometry.FlyBy([.. route.Select(r => r.Item1)]), route,
            [new RemoteProcedure(RemoteProcedureKind.Sid, "DEMO1A",
                [new RemoteSegment([GeoMath.Destination(center, 175, 2000), sidA], true), new RemoteSegment([sidA, sidB, sidC], false)],
                [new RemoteWaypoint("DEM01", sidA, "≥3000", false), new RemoteWaypoint("DEMO1", sidB, "FL080", false), new RemoteWaypoint("DEMO2", sidC, "", false)])],
            [center, GeoMath.Destination(center, 175, 400), GeoMath.Destination(center, 175, 900)], GeoMath.Destination(center, 175, 900), 6000)));
        var feed = new EfbRadarFeed();
        var radio = new RemoteRadioFeed();
        var lines = new List<RemoteLine>();
        string[] said =
        [
            "Demo Ground, DEMO123, stand 12, request taxi.",
            "DEMO123, Demo Ground, taxi to holding point runway 17L via A, B.",
            "Taxi to holding point runway 17L via A, B, DEMO123.",
            "TST456, contact Demo Tower 118.1.",
        ];
        var t0 = DateTime.UtcNow;
        var s = 0;
        while (!cts.IsCancellationRequested)
        {
            var t = (DateTime.UtcNow - t0).TotalSeconds;
            nowT = t;
            // Con el planificador abierto, el avión del piloto está en el puesto y se empuja en 6 s por la línea.
            if (pushing)
            {
                pushProgress = Math.Min(1, (t - pushStartT) / 6);
                if (pushProgress >= 1)
                {
                    pushing = false;
                    pushDone = true;
                }
                server.PublishPush(Push());
            }
            var pushAt = pushProgress < 0.5 ? GeoMath.Destination(demoAt, 265, 50 * pushProgress)
                : Lerp(GeoMath.Destination(demoAt, 265, 25), pushEnd, (pushProgress - 0.5) * 2);
            var me = pushOpen || pushDone
                ? new EfbOwnship(pushProgress > 0 ? pushAt : demoAt, pushProgress >= 1 ? pushHdg : StandHdg, 1600, 0, true, 3, 35.8)
                : new EfbOwnship(GeoMath.Destination(center, 175, 100 + t * 8), 175, 1600, 15, true, 3, 35.8);
            EfbTarget[] traffic =
            [
                new(1, "TST456", "A320", GeoMath.Destination(center, 355, 12000 - t * 70), 175, 3500 - t * 3, 140, false, false, "SCFA", "SCEL", 3, 34.1, false, "Aproximación"),
                new(2, "TST789", "B789", GeoMath.Destination(center, 200, 20000 + t * 120), 230, 7000 + t * 12, 250, false, false, "SCEL", "KMIA", 4, 60.1, false, "Ascenso"),
                new(3, "TST321", "A21N", GeoMath.Destination(center, 120, 900), 265, 1600, 0, true, false, "SCEL", "SCIE", 3, 35.8, true, "Rodaje"),
                new(4, "TST100", "B738", GeoMath.Destination(center, 60, 1100), 90, 1600, 0, true, true, Shape: 3, SpanM: 35.8),
                new(5, "TST101", "A320", GeoMath.Destination(center, 70, 1150), 90, 1600, 0, true, true, Shape: 1, SpanM: 27),
            ];
            server.PublishRadar(feed.Build(me, traffic, t, route, airport is null ? runways : null));
            var news = false;
            while (typed.TryDequeue(out var text))
            {
                lines.Add(new RemoteLine(DateTime.UtcNow, "DEMO123", "TÚ", "pilot", text, false));
                news = true;
            }
            if (news)
                server.PublishRadio(radio.Build(new RemoteRadioHeader("Demo Ground", "121.900", "Rodaje", "DEMO123"), lines));
            if (s++ % 8 == 0)
            {
                var i = lines.Count % said.Length;
                lines.Add(new RemoteLine(DateTime.UtcNow, i % 2 == 0 ? "DEMO123" : "Demo Ground", i % 2 == 0 ? "TÚ" : "GND",
                    i == 3 ? "ai" : i % 2 == 0 ? "pilot" : "atc", said[i], i == 1));
                server.PublishRadio(radio.Build(new RemoteRadioHeader("Demo Ground", "121.900", "Rodaje", "DEMO123"), lines));
            }
            try
            {
                await Task.Delay(500, cts.Token);
            }
            catch (OperationCanceledException)
            {
            }
        }
        return 0;
    }
}
