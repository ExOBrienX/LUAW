using SimATC.Core.Airports;
using SimATC.Core.Geo;
using SimATC.Core.Plan;

namespace SimATC.Core.Tests.Plan;

/// <summary>Tramos sin punto final (rumbo hasta altitud o hasta vectores, MANUAL) con su viraje estimado (ADR-102).</summary>
public class ProcedureGeometryTests
{
    private static readonly GeoPoint Start = new(-33.39, -70.79); // TEST DATA

    [Theory]
    [InlineData(0, 90, TurnDirection.None, true)]
    [InlineData(0, 90, TurnDirection.Left, false)] // a la izquierda aunque sea el lado largo (270°)
    [InlineData(170, 350, TurnDirection.Right, true)]
    public void Turn_then_straight_turns_smoothly_to_the_course(double heading, double course, TurnDirection turn, bool right)
    {
        var pts = ProcedureGeometry.TurnThenStraight(Start, heading, course, turn, 2 * 1852);
        Assert.True(pts.Count > 3, "sin viraje");
        var prev = heading;
        var total = 0.0;
        for (var i = 1; i < pts.Count - 1; i++)
        {
            var h = GeoMath.InitialBearingDeg(pts[i - 1], pts[i]);
            var d = GeoMath.AngleDiffDeg(prev, h);
            Assert.True(Math.Abs(d) <= 10, $"quiebre de {d:0}° en el punto {i}");
            Assert.True(right ? d >= -1 : d <= 1, $"gira para el otro lado ({d:0}°)");
            total += Math.Abs(d);
            prev = h;
        }
        var last = GeoMath.InitialBearingDeg(pts[^2], pts[^1]);
        Assert.True(Math.Abs(GeoMath.AngleDiffDeg(last, course)) < 1, $"termina en {last:0}°");
    }

    [Fact]
    public void Same_heading_is_straight()
    {
        var pts = ProcedureGeometry.TurnThenStraight(Start, 90, 91, TurnDirection.None, 1852);
        Assert.Equal(2, pts.Count);
        Assert.Equal(1852, GeoMath.DistanceM(pts[0], pts[1]), 0);
    }

    private static ProcedureLeg Leg(LegType type, string fix, GeoPoint at, double course = 0) =>
        new(type, fix, "XX", "W", at, false, TurnDirection.None, course, false, 0, false,
            AltitudeConstraint.None, 0, 0, SpeedConstraint.None, -1, 0, default, 0, false, false, false, false);

    /// <summary>
    /// Prueba de Marco (EDDF TUTO1D, 2026-11-27): tras "desde DF444 rumbo 245 hasta vectores" viene "curso 065 a DF554". Por
    /// dónde llega a DF554 lo decide el ATC: ese tramo va punteado, no como si fuera exacto.
    /// </summary>
    [Fact]
    public void The_leg_after_vectors_is_drawn_approximate()
    {
        var a = Start; // TEST DATA
        var b = GeoMath.Destination(a, 245, 15000);
        var c = GeoMath.Destination(b, 160, 12000);
        var shape = ProcedureGeometry.Build(
            [Leg(LegType.IF, "AAAAA", a), Leg(LegType.TF, "BBBBB", b), Leg(LegType.FM, "BBBBB", b, 245), Leg(LegType.CF, "CCCCC", c, 65)],
            null, 0, 0, 10000);
        var last = shape.Segments[^1];
        Assert.True(last.Approximate);
        Assert.True(GeoMath.DistanceM(last.Points[^1], c) < 1);
        Assert.False(shape.Segments[0].Approximate); // AAAAA-BBBBB sigue exacto
    }

    /// <summary>
    /// ADR-191 (EGLL MAXI1G y BPK7G desde la 27L): "FA RW27L, rumbo 268 hasta 583 ft" y "CI 268" antes de "CF LON55". El FA sale
    /// de la cabecera (en el otro extremo de la pista): la salida no vuelve a ella ni da una vuelta, y el CI termina donde corta el
    /// curso del CF.
    /// </summary>
    [Fact]
    public void A_sid_starting_with_fa_from_the_runway_never_goes_back_or_loops()
    {
        var scel = SimAirports.Load("SCEL.json");
        var end = ProcedureGeometry.FindRunwayEnd(scel, "17L")!.Value;
        var threshold = GeoMath.Destination(end.LiftoffEnd, end.HeadingDeg + 180, 3500); // TEST DATA: la cabecera, atrás
        var fix = GeoMath.Destination(GeoMath.Destination(end.LiftoffEnd, end.HeadingDeg, 4 * 1852), end.HeadingDeg - 90, 2 * 1852);
        var fa = Leg(LegType.FA, "RW17L", threshold, end.HeadingDeg) with { FixType = "R", AltitudeConstraint = AltitudeConstraint.AtOrAbove, Altitude1Ft = scel.ElevationFt + 600 };
        var ci = Leg(LegType.CI, "", default, end.HeadingDeg);
        var cf = Leg(LegType.CF, "FIXAA", fix, GeoMath.NormalizeDeg(end.HeadingDeg - 30));
        var sid = new Procedure("TEST1A", [], [new RunwayTransition(17, RunwayDesignator.Left, [fa, ci, cf])], []);
        var shape = ProcedureGeometry.Sid(sid, scel, "17L", null);
        var points = shape.Segments.SelectMany(s => s.Points).ToList();
        var proj = new LocalProjection(end.LiftoffEnd);
        double Along(GeoPoint p)
        {
            var l = proj.ToLocal(p);
            var h = end.HeadingDeg * GeoMath.DegToRad;
            return l.EastM * Math.Sin(h) + l.NorthM * Math.Cos(h);
        }
        // Nunca detrás del extremo de despegue (antes volvía 3,5 km a la cabecera).
        Assert.All(points, p => Assert.True(Along(p) > -50, $"vuelve {Along(p):0} m atrás"));
        // Sin vueltas: el rumbo nunca gira más de 90° respecto de la pista antes del fijo.
        for (var i = 1; i < points.Count; i++)
        {
            if (GeoMath.DistanceM(points[i - 1], points[i]) < 1)
                continue;
            var h = GeoMath.InitialBearingDeg(points[i - 1], points[i]);
            Assert.True(Math.Abs(GeoMath.AngleDiffDeg(end.HeadingDeg, h)) < 90, $"rumbo {h:0}° en el punto {i}");
        }
        Assert.True(GeoMath.DistanceM(points[^1], fix) < 1);
    }
}
