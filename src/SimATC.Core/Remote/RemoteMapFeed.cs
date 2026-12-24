using System.Buffers;
using System.Text.Json;
using SimATC.Core.Airports;
using SimATC.Core.Geo;
using SimATC.Core.Taxi;

namespace SimATC.Core.Remote;

/// <summary>Qué es una línea de procedimiento en la segunda pantalla (define su color, como en el radar de LUAW).</summary>
public enum RemoteProcedureKind
{
    Sid,
    Star,
    Approach,
    SidRecommended,
}

/// <summary>Un tramo de procedimiento ya con sus giros, y si es aproximado (se dibuja punteado).</summary>
public sealed record RemoteSegment(IReadOnlyList<GeoPoint> Points, bool Approximate);

/// <summary>Un punto de procedimiento: nombre, posición, restricciones ("≥FL100 250kt") y si es aproximado.</summary>
public sealed record RemoteWaypoint(string Ident, GeoPoint Position, string Constraints, bool Approximate);

/// <summary>Una línea de procedimiento (SID, STAR, aproximación) para la segunda pantalla.</summary>
public sealed record RemoteProcedure(RemoteProcedureKind Kind, string Name, IReadOnlyList<RemoteSegment> Segments, IReadOnlyList<RemoteWaypoint> Waypoints);

/// <summary>
/// Lo que cambia con el plan y el ATC: pistas en uso por rol, flechas de sentido de las calles, ruta del plan (ya con los arcos
/// de giro), procedimientos, rodaje del piloto con su punto de espera y la altitud de transición.
/// </summary>
public sealed record RemotePlanData(
    IReadOnlyList<string> ArrivalRunways,
    IReadOnlyList<string> DepartureRunways,
    IReadOnlyList<(GeoPoint Position, double HeadingDeg)> FlowArrows,
    IReadOnlyList<GeoPoint> PlanLine,
    IReadOnlyList<(GeoPoint Position, string Name)> PlanPoints,
    IReadOnlyList<RemoteProcedure> Procedures,
    IReadOnlyList<GeoPoint> UserRoute,
    GeoPoint? UserHoldShort,
    double TransitionAltitudeFt);

/// <summary>
/// Arma los mensajes del mapa de la segunda pantalla (RF-44b, ADR-220) con los mismos datos que dibuja el radar de LUAW:
/// el aeropuerto (pavimento con su ancho, calles, pistas, puestos, puntos de espera y nombres de calles) y el plan. Se mandan
/// solo cuando cambian; el móvil los dibuja con los colores de LUAW.
/// </summary>
public static class RemoteMapFeed
{
    /// <summary>Separación mínima entre dos etiquetas de la misma calle (m), como en el radar.</summary>
    public const double TaxiNameSpacingM = 250;

    /// <summary>Los aeropuertos (el principal primero, después destino y alterno) en un mensaje.</summary>
    public static byte[] BuildAirports(IReadOnlyList<AirportData> airports)
    {
        var buffer = new ArrayBufferWriter<byte>(64 * 1024);
        using (var w = new Utf8JsonWriter(buffer))
        {
            w.WriteStartObject();
            w.WriteString("t", "airports");
            w.WriteStartArray("list");
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var a in airports)
            {
                if (seen.Add(a.Icao))
                    WriteAirport(w, a);
            }
            w.WriteEndArray();
            w.WriteEndObject();
        }
        return buffer.WrittenSpan.ToArray();
    }

    private static void Num(Utf8JsonWriter w, double v, int decimals) => w.WriteNumberValue(Math.Round(v, decimals));

    private static void Geo(Utf8JsonWriter w, GeoPoint p)
    {
        Num(w, p.LatDeg, 6);
        Num(w, p.LonDeg, 6);
    }

    private static void WriteAirport(Utf8JsonWriter w, AirportData airport)
    {
        var graph = TaxiGraph.Build(airport);
        var proj = graph.Projection;
        w.WriteStartObject();
        w.WriteString("icao", airport.Icao);
        w.WriteStartArray("ref");
        Geo(w, airport.Reference);
        w.WriteEndArray();

        // Nodos del grafo (calles y puestos) en lat, lon; los tramos se refieren a ellos por índice.
        w.WriteStartArray("nodes");
        for (var n = 0; n < graph.NodeCount; n++)
            Geo(w, proj.ToGeo(graph.Position(n)));
        w.WriteEndArray();

        // Línea central de las calles: cada tramo una vez, sin los de pista (quedan bajo la pista).
        w.WriteStartArray("taxi");
        for (var n = 0; n < graph.NodeCount; n++)
        {
            foreach (var (to, type, _) in graph.Neighbors(n))
            {
                if (to < n || type == TaxiPathType.Runway)
                    continue;
                w.WriteNumberValue(n);
                w.WriteNumberValue(to);
            }
        }
        w.WriteEndArray();

        // Pavimento: tramo con su ancho real (redondeado a 2 m), como el radar.
        w.WriteStartArray("pave");
        var pointCount = airport.TaxiPoints.Count;
        foreach (var path in airport.TaxiPaths)
        {
            if (path.Type is not (TaxiPathType.Taxi or TaxiPathType.Path or TaxiPathType.Parking))
                continue;
            var to = path.Type == TaxiPathType.Parking ? pointCount + path.End : path.End;
            if (path.Start < 0 || path.Start >= pointCount || to < 0 || to >= graph.NodeCount)
                continue;
            w.WriteNumberValue(path.Start);
            w.WriteNumberValue(to);
            w.WriteNumberValue(Math.Round(Math.Clamp(path.WidthM > 1 ? path.WidthM : 15, 4, 80) / 2) * 2);
        }
        w.WriteEndArray();

        // Nombres de las calles: en el medio de los tramos de más de 40 m, sin repetir una calle a menos de 250 m.
        w.WriteStartArray("names");
        var placed = new List<(LocalPoint Pos, string Name)>();
        for (var n = 0; n < graph.NodeCount; n++)
        {
            foreach (var (to, type, name) in graph.Neighbors(n))
            {
                if (to < n || name.Length == 0 || type is TaxiPathType.Runway or TaxiPathType.Parking)
                    continue;
                var a = graph.Position(n);
                var b = graph.Position(to);
                if (LocalPoint.Distance(a, b) < 40)
                    continue;
                var mid = new LocalPoint((a.EastM + b.EastM) / 2, (a.NorthM + b.NorthM) / 2);
                var tooClose = false;
                foreach (var (pos, other) in placed)
                {
                    if (other == name && Math.Abs(pos.EastM - mid.EastM) + Math.Abs(pos.NorthM - mid.NorthM) < TaxiNameSpacingM)
                    {
                        tooClose = true;
                        break;
                    }
                }
                if (tooClose)
                    continue;
                placed.Add((mid, name));
                w.WriteStartArray();
                Geo(w, proj.ToGeo(mid));
                w.WriteStringValue(name);
                w.WriteEndArray();
            }
        }
        w.WriteEndArray();

        // Pistas: [lat1, lon1, lat2, lon2, ancho, cabecera 1, cabecera 2].
        w.WriteStartArray("rwy");
        foreach (var r in airport.Runways)
        {
            w.WriteStartArray();
            Geo(w, r.Primary.Position);
            Geo(w, r.Secondary.Position);
            Num(w, r.WidthM, 0);
            w.WriteStringValue(r.Primary.Ident);
            w.WriteStringValue(r.Secondary.Ident);
            w.WriteEndArray();
        }
        w.WriteEndArray();

        // Puestos: [lat, lon, radio m, nombre].
        w.WriteStartArray("stands");
        foreach (var p in airport.Parkings)
        {
            if (p.Type == ParkingType.Vehicle)
                continue;
            w.WriteStartArray();
            Geo(w, p.Position);
            Num(w, p.RadiusM, 1);
            w.WriteStringValue(p.DisplayName);
            w.WriteEndArray();
        }
        w.WriteEndArray();

        // Puntos de espera de pista: [lat, lon, marcado (1) o deducido (0)].
        w.WriteStartArray("holds");
        var holds = new HashSet<(int, bool)>();
        foreach (var e in graph.RunwayEntries)
        {
            if (!holds.Add((e.HoldNode, e.HoldIsMarked)))
                continue;
            w.WriteStartArray();
            Geo(w, proj.ToGeo(graph.Position(e.HoldNode)));
            w.WriteNumberValue(e.HoldIsMarked ? 1 : 0);
            w.WriteEndArray();
        }
        w.WriteEndArray();
        w.WriteEndObject();
    }

    /// <summary>El plan y lo que pinta el ATC, en un mensaje.</summary>
    public static byte[] BuildPlan(RemotePlanData d)
    {
        var buffer = new ArrayBufferWriter<byte>(16 * 1024);
        using (var w = new Utf8JsonWriter(buffer))
        {
            w.WriteStartObject();
            w.WriteString("t", "plan");
            w.WriteNumber("ta", Math.Round(d.TransitionAltitudeFt));
            w.WriteStartArray("arr");
            foreach (var r in d.ArrivalRunways)
                w.WriteStringValue(r);
            w.WriteEndArray();
            w.WriteStartArray("dep");
            foreach (var r in d.DepartureRunways)
                w.WriteStringValue(r);
            w.WriteEndArray();
            w.WriteStartArray("flow");
            foreach (var (p, h) in d.FlowArrows)
            {
                Geo(w, p);
                Num(w, h, 0);
            }
            w.WriteEndArray();
            w.WriteStartArray("line");
            foreach (var p in d.PlanLine)
            {
                Num(w, p.LatDeg, 5);
                Num(w, p.LonDeg, 5);
            }
            w.WriteEndArray();
            w.WriteStartArray("fixes");
            foreach (var (p, name) in d.PlanPoints)
            {
                w.WriteStartArray();
                Num(w, p.LatDeg, 5);
                Num(w, p.LonDeg, 5);
                w.WriteStringValue(name);
                w.WriteEndArray();
            }
            w.WriteEndArray();
            w.WriteStartArray("procs");
            foreach (var proc in d.Procedures)
            {
                w.WriteStartObject();
                w.WriteString("kind", proc.Kind switch
                {
                    RemoteProcedureKind.Sid => "sid",
                    RemoteProcedureKind.Star => "star",
                    RemoteProcedureKind.SidRecommended => "rec",
                    _ => "app",
                });
                w.WriteString("name", proc.Name);
                w.WriteStartArray("segs");
                foreach (var s in proc.Segments)
                {
                    w.WriteStartObject();
                    if (s.Approximate)
                        w.WriteBoolean("ap", true);
                    w.WriteStartArray("p");
                    foreach (var p in s.Points)
                    {
                        Num(w, p.LatDeg, 5);
                        Num(w, p.LonDeg, 5);
                    }
                    w.WriteEndArray();
                    w.WriteEndObject();
                }
                w.WriteEndArray();
                w.WriteStartArray("wps");
                foreach (var wp in proc.Waypoints)
                {
                    w.WriteStartArray();
                    Num(w, wp.Position.LatDeg, 5);
                    Num(w, wp.Position.LonDeg, 5);
                    w.WriteStringValue(wp.Ident);
                    w.WriteStringValue(wp.Constraints);
                    w.WriteNumberValue(wp.Approximate ? 1 : 0);
                    w.WriteEndArray();
                }
                w.WriteEndArray();
                w.WriteEndObject();
            }
            w.WriteEndArray();
            w.WriteStartArray("taxi");
            foreach (var p in d.UserRoute)
                Geo(w, p);
            w.WriteEndArray();
            if (d.UserHoldShort is { } hold)
            {
                w.WriteStartArray("hold");
                Geo(w, hold);
                w.WriteEndArray();
            }
            w.WriteEndObject();
        }
        return buffer.WrittenSpan.ToArray();
    }
}
