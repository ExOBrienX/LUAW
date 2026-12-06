using SimATC.Core.Airports;
using SimATC.Core.Engine;
using SimATC.Core.Flight;
using SimATC.Core.Geo;
using SimATC.Core.Taxi;

namespace SimATC.Core.Atc;

/// <summary>
/// Una pista de llegadas que aterriza y espera antes de otra que la cruza (LAHSO, experimental 0.9.8): sus llegadas salen
/// por una calle antes de <see cref="LimitM"/> (desde el umbral), así la otra pista de llegadas queda libre.
/// </summary>
public sealed record HoldShortRule(int RunwayIndex, string Ident, int HoldRunwayIndex, string HoldRunway, double LimitM);

/// <summary>
/// Aterrizar y esperar antes de una pista que cruza (FAA JO 7110.65BB §3-10-4 c, §3-10-5 b; AIM 4-3-11). Solo en EE. UU.
/// (la OACI no tiene LAHSO), con techo de al menos 1000 ft y 3 SM de visibilidad (AIM 4-3-11). El piloto que la acepta sale
/// por la primera calle conveniente antes del punto de espera (AIM 4-3-11): aquí, una salida que queda antes del cruce y
/// después del recorrido mínimo de su categoría. Si no hay una así, ese avión no puede aceptarla y va a la otra pista.
/// </summary>
public static class Lahso
{
    /// <summary>Techo mínimo (ft) y visibilidad mínima (m, 3 SM) para LAHSO (AIM 4-3-11).</summary>
    public const double MinCeilingFt = 1000;
    public const double MinVisibilityM = 3 * 1609.344;

    /// <summary>
    /// Del eje de la pista que se cruza al punto de espera (m). APROXIMADO: unos 250 ft, la distancia típica de la marca de
    /// espera de una pista de aviones de línea; los datos del simulador no dicen dónde está la marca de LAHSO.
    /// </summary>
    public const double HoldShortFromAxisM = 76;

    /// <summary>¿El tiempo permite LAHSO? Sin techo medido (cielo despejado), solo la visibilidad.</summary>
    public static bool WeatherAllows(double visibilityM, double? ceilingFt) =>
        visibilityM >= MinVisibilityM && (ceilingFt is not { } c || c >= MinCeilingFt);

    /// <summary>
    /// Hasta dónde (m desde el umbral de <paramref name="end"/>) puede quedar el nodo de la calle de salida para esperar antes
    /// de la pista <paramref name="other"/>, o null si no se cruzan.
    /// </summary>
    public static double? LimitM(AirportData airport, TaxiGraph graph, int runway, RunwayEnd end, int other)
    {
        var p = graph.Projection;
        var a1 = p.ToLocal(airport.Runways[runway].Primary.Position);
        var a2 = p.ToLocal(airport.Runways[runway].Secondary.Position);
        var b1 = p.ToLocal(airport.Runways[other].Primary.Position);
        var b2 = p.ToLocal(airport.Runways[other].Secondary.Position);
        double rx = a2.EastM - a1.EastM, ry = a2.NorthM - a1.NorthM, sx = b2.EastM - b1.EastM, sy = b2.NorthM - b1.NorthM;
        var den = rx * sy - ry * sx;
        if (Math.Abs(den) < 1e-6)
            return null;
        var t = ((b1.EastM - a1.EastM) * sy - (b1.NorthM - a1.NorthM) * sx) / den;
        var u = ((b1.EastM - a1.EastM) * ry - (b1.NorthM - a1.NorthM) * rx) / den;
        if (t <= 0 || t >= 1 || u <= 0 || u >= 1)
            return null;
        var x = new LocalPoint(a1.EastM + t * rx, a1.NorthM + t * ry);
        var thr = p.ToLocal(end.Position);
        var h = end.HeadingTrueDeg * GeoMath.DegToRad;
        var along = (x.EastM - thr.EastM) * Math.Sin(h) + (x.NorthM - thr.NorthM) * Math.Cos(h);
        // A lo largo de esta pista, la distancia al eje de la otra crece con 1/sin(ángulo entre las dos).
        var cross = Math.Abs(Math.Sin(GeoMath.AngleDiffDeg(airport.Runways[runway].HeadingTrueDeg, airport.Runways[other].HeadingTrueDeg) * GeoMath.DegToRad));
        return along - HoldShortFromAxisM / Math.Max(cross, 0.2);
    }

    /// <summary>
    /// La llegada con solo las salidas antes de <paramref name="limitM"/>, eligiendo la primera después de
    /// <paramref name="minRollM"/>; null si ninguna sirve (ese avión no puede esperar antes del cruce).
    /// </summary>
    public static LandingRunway? Restrict(LandingRunway landing, double limitM, double minRollM, string? holdRunway = null)
    {
        if (landing.ExitList is not { Count: > 0 } list)
            return null;
        var before = new List<RunwayExit>(list.Count);
        foreach (var e in list)
        {
            if (e.NodeAlongM <= limitM)
                before.Add(e);
        }
        RunwayExit? chosen = null;
        foreach (var e in before)
        {
            if (e.TurnStartM >= minRollM)
            {
                chosen = e;
                break;
            }
        }
        return chosen is { } c ? (landing with { ExitList = before, Exits = before.ConvertAll(e => e.TurnStartM), HoldShortOf = holdRunway }).WithExit(c) : null;
    }

    /// <summary>¿Una llegada de esta categoría puede esperar antes del cruce en esa pista?</summary>
    public static bool Fits(AirportData airport, TaxiGraph graph, string ident, double limitM, PerformanceCategory category) =>
        FlightPlanner.LandingFor(airport, graph, ident, category) is { } l && Restrict(l, limitM, FlightPlanner.MinRolloutM(category)) is not null;
}
