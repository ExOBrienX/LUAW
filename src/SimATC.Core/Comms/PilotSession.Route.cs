using SimATC.Core.Airports;
using SimATC.Core.Geo;
using SimATC.Core.Plan;
using SimATC.Core.Text;

namespace SimATC.Core.Comms;

/// <summary>Un punto de la ruta del piloto en orden: fijo del plan o de la aproximación, o el umbral.</summary>
public readonly record struct RoutePoint(string Ident, GeoPoint Position);

/// <summary>
/// Dónde va el piloto en su ruta (0.9.8, pregunta de Marco con un dibujo): el tramo en que está (entre <see cref="From"/> y
/// <see cref="To"/>) y las millas que le quedan por la ruta hasta el final (el umbral, con llegada conocida).
/// </summary>
public readonly record struct RouteProgress(string From, string To, double RemainingNm, double OffRouteNm);

/// <summary>
/// La ruta del piloto en orden y su avance por ella (0.9.8). Antes, "lo que queda por delante" eran los fijos más cerca del
/// aeropuerto que el avión: si la ruta primero se aleja (vuelta para entrar a la final, como la ILS 02 de SCIE vía DAPSO), la
/// esquina más lejana se descartaba como "ya pasada", la distancia salía en diagonal y el ATC lo creía alto.
/// Ahora se busca el tramo de la ruta más cercano al avión y se suma desde ahí, fijo por fijo, como lo volaría.
/// </summary>
public sealed partial class PilotSession
{
    /// <summary>Un tramo anterior al último elegido se toma solo si está más cerca que esto (m): no se retrocede por un roce.</summary>
    private const double RouteBackPenaltyM = 5 * Nm;

    private int _routeNext = -1;
    private FlightPlan? _routeNextPlan;

    /// <summary>
    /// La ruta en orden: los fijos del plan (sin los calculados por SimBrief) y, con llegada conocida, los de la aproximación
    /// (transición y final, sin repetir los del plan) y el umbral de la pista.
    /// </summary>
    private List<RoutePoint> OrderedRoute(ArrivalInfo? arrival)
    {
        var route = new List<RoutePoint>();
        var end = arrival is not null ? LandingEnd(arrival) : null;
        foreach (var f in ctx.Plan.Fixes)
        {
            if (f.IsPseudo || end is { } e && GeoMath.DistanceM(f.Position, e.Threshold) < 1 * Nm)
                continue;
            Add(route, f.Ident, f.Position);
        }
        if (arrival?.Procedure is { } a && end is not null)
        {
            foreach (var t in a.Transitions)
            {
                if (t.Name != arrival.Transition)
                    continue;
                foreach (var leg in t.Legs)
                    AddLeg(route, leg);
            }
            foreach (var leg in a.FinalLegs)
                AddLeg(route, leg);
        }
        if (end is { } th)
            Add(route, arrival!.Runway, th.Threshold);
        return route;

        static void AddLeg(List<RoutePoint> route, ProcedureLeg leg)
        {
            if (leg.FixIcao.Length == 0 || leg.FixIcao.StartsWith("RW", StringComparison.Ordinal)
                || leg.FixPosition.LatDeg == 0 && leg.FixPosition.LonDeg == 0)
                return;
            Add(route, leg.FixIcao, leg.FixPosition);
        }

        static void Add(List<RoutePoint> route, string ident, GeoPoint p)
        {
            // Sin repetir el anterior: la STAR termina donde empieza la transición (mismo fijo o pegado).
            if (route.Count > 0 && (route[^1].Ident == ident || GeoMath.DistanceM(route[^1].Position, p) < 0.3 * Nm))
                return;
            route.Add(new RoutePoint(ident, p));
        }
    }

    /// <summary>
    /// Índice del primer punto de <paramref name="route"/> que le queda por delante: el final del tramo más cercano al avión
    /// (con un directo, el fijo del directo). Recuerda el último para no volver atrás si la ruta pasa dos veces cerca.
    /// </summary>
    private int NextRouteIndex(List<RoutePoint> route, GeoPoint here, out double offRouteM)
    {
        offRouteM = 0;
        if (route.Count == 0)
            return 0;
        if (!ReferenceEquals(_routeNextPlan, ctx.Plan))
        {
            _routeNextPlan = ctx.Plan;
            _routeNext = -1;
        }
        if (_directFix is { } direct)
        {
            for (var i = Math.Max(0, _routeNext); i < route.Count; i++)
            {
                if (route[i].Ident == direct)
                {
                    offRouteM = 0;
                    return i;
                }
            }
        }
        if (route.Count == 1)
            return 0;
        var best = 1;
        var bestScore = double.MaxValue;
        var bestDist = double.MaxValue;
        for (var i = 1; i < route.Count; i++)
        {
            var (dist, t) = SegmentDistance(here, route[i - 1].Position, route[i].Position);
            var score = dist + (i < _routeNext ? RouteBackPenaltyM : 0);
            if (score < bestScore)
            {
                bestScore = score;
                bestDist = dist;
                // Pasado el final del tramo (t = 1): el siguiente es el que sigue a ese final. Antes del comienzo del primer
                // tramo (t = 0, aún sin llegar al primer fijo): ese primer fijo.
                best = t >= 1 && i < route.Count - 1 ? i + 1 : t <= 0 && i == 1 ? 0 : i;
            }
        }
        offRouteM = bestDist;
        _routeNext = best;
        return best;
    }

    /// <summary>Distancia (m) del punto al tramo a→b y dónde cae su proyección (0 = en a, 1 = en b), en un plano local.</summary>
    private static (double DistanceM, double T) SegmentDistance(GeoPoint p, GeoPoint a, GeoPoint b)
    {
        var cos = Math.Cos(p.LatDeg * Math.PI / 180);
        const double m = 111_320;
        double X(GeoPoint g) => GeoMath.NormalizeLonDeg(g.LonDeg - p.LonDeg) * cos * m;
        double Y(GeoPoint g) => (g.LatDeg - p.LatDeg) * m;
        double ax = X(a), ay = Y(a), bx = X(b), by = Y(b);
        double dx = bx - ax, dy = by - ay;
        var len2 = dx * dx + dy * dy;
        var t = len2 < 1 ? 0 : Math.Clamp(-(ax * dx + ay * dy) / len2, 0, 1);
        double qx = ax + t * dx, qy = ay + t * dy;
        return (Math.Sqrt(qx * qx + qy * qy), t);
    }

    /// <summary>Millas por la ruta desde el avión: hasta el siguiente punto y de ahí, tramo por tramo, hasta el final.</summary>
    private static double RemainingAlong(List<RoutePoint> route, int next, GeoPoint here)
    {
        if (next >= route.Count)
            return 0;
        var total = GeoMath.DistanceM(here, route[next].Position);
        for (var i = next + 1; i < route.Count; i++)
            total += GeoMath.DistanceM(route[i - 1].Position, route[i].Position);
        return total / Nm;
    }

    /// <summary>Cada cuánto (s) va al log el estado del piloto en ruta, y en la llegada (más seguido: ahí decide el ATC).</summary>
    public const double TrackLogEveryS = 60;
    public const double ArrivalTrackLogEveryS = 20;

    private double _trackLoggedAtS = double.NegativeInfinity;

    /// <summary>
    /// Una línea para el log con lo que el ATC sabe del piloto (0.9.8: en SCIE el 360 por alto no se pudo revisar porque el log
    /// no tenía la altura): altura, velocidades, régimen, tramo de la ruta, millas por ella y en línea recta. null si no toca.
    /// </summary>
    public string? TrackLine(double nowS)
    {
        if (Phase is < PilotPhase.Airborne or >= PilotPhase.Landed || ctx.OnGround?.Invoke() == true)
            return null;
        if (nowS - _trackLoggedAtS < (Phase >= PilotPhase.Arrival ? ArrivalTrackLogEveryS : TrackLogEveryS))
            return null;
        _trackLoggedAtS = nowS;
        if (Progress() is not { } pr || ctx.PilotPosition() is not { } here)
            return null;
        var dest = Arrival is { } a && LandingEnd(a) is { } end ? end.Threshold : ctx.Plan.Destination.Position ?? here;
        return Tr.F("{0}: {1:0} ft, {2:0} kt ({3:0} kt sobre el suelo), {4:+0;-0;0} ft/min, tramo {5} → {6}{7}, {8:0.0} NM por la ruta ({9:0.0} en línea recta), fase {10}.",
            Callsign, ctx.AltitudeFt?.Invoke() ?? 0, ctx.IndicatedAirspeedKt?.Invoke() ?? 0, ctx.GroundSpeedKt?.Invoke() ?? 0,
            ctx.VerticalSpeedFpm?.Invoke() ?? 0, pr.From, pr.To, pr.OffRouteNm >= 2 ? Tr.F(" (a {0:0.0} NM de la ruta)", pr.OffRouteNm) : "",
            pr.RemainingNm, GeoMath.DistanceM(here, dest) / Nm, Phase);
    }

    /// <summary>En qué tramo de su ruta va el piloto y cuánto le queda por ella (para el log y la vigilancia), o null.</summary>
    public RouteProgress? Progress()
    {
        if (ctx.PilotPosition() is not { } here)
            return null;
        var route = OrderedRoute(Arrival);
        if (route.Count == 0)
            return null;
        var next = NextRouteIndex(route, here, out var off);
        var from = next > 0 ? route[next - 1].Ident : "—";
        return new RouteProgress(from, route[Math.Min(next, route.Count - 1)].Ident, RemainingAlong(route, next, here), off / Nm);
    }
}
