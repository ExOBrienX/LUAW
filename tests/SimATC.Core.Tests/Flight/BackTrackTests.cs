using SimATC.Core.Airports;
using SimATC.Core.Engine;
using SimATC.Core.Flight;
using SimATC.Core.Geo;
using SimATC.Core.Taxi;

namespace SimATC.Core.Tests.Flight;

/// <summary>
/// ADR-183 (prueba de Marco, DLH903 EGCC-EGKK): la KIDL1G sube de HOLLY a WILLO y la transición WILLO del ILS 26L vuelve a
/// 22MID, al lado de HOLLY. La IA no vuela ese ida y vuelta: va de HOLLY a 22MID, como con un "directo" del control.
/// </summary>
public class BackTrackTests
{
    [Fact]
    public void The_published_out_and_back_to_the_holding_fix_is_cut()
    {
        var egkk = SimAirports.Load("EGKK.json");
        var l = FlightPlanner.LandingFor(egkk, TaxiGraph.Build(egkk), "26L", PerformanceCategory.MediumJet)!;
        var from = GeoMath.Destination(egkk.Reference, 330, 120 * 1852); // TEST DATA: desde el noroeste, como de Manchester
        var (path, star, approach) = FlightPlanner.Arrival(egkk, l, from, onlyStar: "KIDL1G");
        var names = Enumerable.Range(0, path.Count).Select(i => path[i].Name).Where(n => n.Length > 0).ToList();
        Assert.Equal("KIDL1G", star);
        Assert.NotNull(approach);
        Assert.Contains("HOLLY", names);
        Assert.Contains("MAY", names);
        Assert.DoesNotContain("WILLO", names);
    }

    [Fact]
    public void Nothing_is_cut_when_the_transition_does_not_come_back()
    {
        var a = new GeoPoint(51, 0); // TEST DATA: una línea recta de la STAR que sigue derecho en la aproximación
        List<PathInput> points = [.. Enumerable.Range(0, 10).Select(i => new PathInput(GeoMath.Destination(a, 90, i * 5 * 1852), $"P{i}", PathSection.Star))];
        FlightPlanner.CutBackTrack(points, 5);
        Assert.Equal(10, points.Count);
    }
}
