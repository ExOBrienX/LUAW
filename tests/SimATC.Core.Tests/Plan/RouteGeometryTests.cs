using SimATC.Core.Geo;
using SimATC.Core.Plan;

namespace SimATC.Core.Tests.Plan;

/// <summary>Ruta del plan con arcos de giro fly-by (como la dibuja un FMS).</summary>
public class RouteGeometryTests
{
    private static readonly GeoPoint A = new(-33.0, -71.0);

    [Fact]
    public void A_straight_route_has_no_arcs()
    {
        var b = GeoMath.Destination(A, 90, 50_000);
        var c = GeoMath.Destination(b, 90, 50_000);
        Assert.Equal(3, RouteGeometry.FlyBy([A, b, c]).Count);
    }

    [Fact]
    public void A_right_angle_turn_is_an_arc_tangent_to_both_legs()
    {
        var corner = GeoMath.Destination(A, 90, 80_000);
        var end = GeoMath.Destination(corner, 180, 80_000);
        var pts = RouteGeometry.FlyBy([A, corner, end]);
        Assert.True(pts.Count > 10);
        // No pasa por la esquina: el punto más cercano está a r·(√2 − 1) ≈ 4.1 km de ella.
        var closest = pts.Min(p => GeoMath.DistanceM(p, corner));
        Assert.InRange(closest, 3_500, 4_700);
        // El arco empieza 10 km antes de la esquina, sobre el primer tramo, y termina 10 km después, sobre el segundo.
        var arc = pts.Skip(1).Take(pts.Count - 2).ToList();
        Assert.InRange(GeoMath.DistanceM(arc[0], corner), 9_500, 10_500);
        Assert.InRange(GeoMath.DistanceM(arc[^1], corner), 9_500, 10_500);
        Assert.InRange(GeoMath.InitialBearingDeg(A, arc[0]), 89, 91);
    }

    [Fact]
    public void Short_legs_shrink_the_radius_so_the_arc_fits()
    {
        var corner = GeoMath.Destination(A, 90, 6_000);
        var end = GeoMath.Destination(corner, 0, 6_000);
        var pts = RouteGeometry.FlyBy([A, corner, end]);
        // El arco empieza a mitad del tramo (3 km), no 10 km antes (antes del punto anterior).
        Assert.InRange(GeoMath.DistanceM(pts[1], corner), 2_900, 3_100);
    }

    /// <summary>ADR-185: el 360° para el radar empieza y termina en el avión, hacia el lado pedido, con ~1,5 NM de radio a 220 kt.</summary>
    [Fact]
    public void An_orbit_starts_and_ends_at_the_aircraft_on_the_requested_side()
    {
        var right = RouteGeometry.Orbit(A, 0, 220, right: true);
        Assert.True(GeoMath.DistanceM(right[0], A) < 1);
        Assert.True(GeoMath.DistanceM(right[^1], A) < 1);
        var east = right.Max(p => p.LonDeg);
        Assert.True(east > A.LonDeg, "a la derecha con rumbo norte, el círculo va al este");
        var across = right.Max(p => GeoMath.DistanceM(p, A));
        Assert.InRange(across, 4_500, 6_500); // diámetro: 2 × ~2,8 km
        var left = RouteGeometry.Orbit(A, 0, 220, right: false);
        Assert.True(left.Min(p => p.LonDeg) < A.LonDeg);
    }

    /// <summary>
    /// ADR-185 (EGKK, KIDL1G a WILLO y la transición de vuelta hacia HOLLY): la inversión en la unión de dos procedimientos se
    /// dibuja como la lágrima que vuela el avión, pasando el punto, no como una punta sobre la misma línea.
    /// </summary>
    [Fact]
    public void A_reversal_at_the_junction_is_drawn_as_a_teardrop()
    {
        var holly = A;
        var willo = GeoMath.Destination(holly, 0, 20_000);
        var back = GeoMath.Destination(willo, 185, 18_000);
        var pts = SimATC.Core.Flight.FlightPlanner.RoundForDrawing([willo, back], SimATC.Core.Flight.PathSection.Approach, leadIn: holly);
        Assert.True(pts.Count > 5);
        // Pasa el punto (más al norte que WILLO) y se abre al costado antes de volver.
        Assert.True(pts.Max(p => p.LatDeg) > willo.LatDeg);
        Assert.True(pts.Max(p => GeoMath.DistanceM(p, willo)) > 3_000);
        Assert.True(GeoMath.DistanceM(pts[^1], back) < 1);
    }
}
