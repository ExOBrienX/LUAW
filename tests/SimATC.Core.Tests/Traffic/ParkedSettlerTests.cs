using SimATC.Core.Fleet;
using SimATC.Core.Geo;
using SimATC.Core.Simulation;
using SimATC.Core.Traffic;
using SimATC.Core.Tests.Airports;

namespace SimATC.Core.Tests.Traffic;

/// <summary>ADR-232 (reporte en Barajas, 2026-12-19): estacionados creados de lejos quedaban flotando a ~3 m.</summary>
public class ParkedSettlerTests
{
    private static async Task<(FakeSimBridge Bridge, ParkedTraffic Parked, List<string> Log)> Setup()
    {
        var bridge = new FakeSimBridge(default) { GroundElevationFt = 2000 };
        bridge.Start();
        var parked = new ParkedTraffic();
        var log = new List<string>();
        _ = new ParkedSettler(bridge, parked, log.Add);
        // TEST DATA: rutas y modelo inventados.
        var routes = new RouteList("TEST", new RouteSource("test", "", 0, ""), true, null, [new RouteAirline("XYZ", "XYZ", true, false, ["A320"], ["D1"], [])]);
        var matcher = new ModelMatcher([new AircraftModel("T_A320_XYZ", ModelSource.Fsltl, "A320", "XYZ", WakeCategory.Medium, 2, 34, ["GATE"], [])], []);
        await parked.PopulateAsync(bridge, TestAirports.Small(), routes, matcher, TrafficLimits.Default, 2, null, _ => { }, TestContext.Current.CancellationToken);
        Assert.Equal(2, parked.Snapshot().Count);
        return (bridge, parked, log);
    }

    private static void Fly(FakeSimBridge bridge, GeoPoint at, double seconds)
    {
        bridge.State = bridge.State with { Position = at };
        bridge.Emit();
        for (var t = 0.0; t < seconds; t += 0.1)
            bridge.RaiseFrame(new FrameInfo(0.1, 1, false));
    }

    [Fact]
    public async Task Only_the_floating_one_is_set_down_and_only_when_the_pilot_is_near()
    {
        var (bridge, parked, log) = await Setup();
        using var _ = bridge;
        var items = parked.Snapshot();
        bridge.ParkedAglFt[items[0].ObjectId] = 21.4; // 3 m más alto que un A320 apoyado (11,4 ft)
        bridge.ParkedAglFt[items[1].ObjectId] = 11.4;

        Fly(bridge, GeoMath.Destination(items[0].Position, 0, 100 * 1852), 40);
        Assert.Empty(bridge.Poses);

        Fly(bridge, GeoMath.Destination(items[0].Position, 0, 5 * 1852), 40);
        var pose = Assert.Single(bridge.Poses);
        Assert.Equal(items[0].ObjectId, pose.Key);
        Assert.True(pose.Value.OnGround);
        Assert.Equal(items[0].Position, pose.Value.Position); // no se mueve de lado
        Assert.Equal(items[0].HeadingDeg, pose.Value.HeadingTrueDeg);
        Assert.Equal(2011, pose.Value.AltitudeFt, 1.0);
        Assert.Single(log); // un solo aviso
    }

    [Fact]
    public async Task One_that_left_the_stand_is_not_touched()
    {
        var (bridge, parked, _) = await Setup();
        using var __ = bridge;
        var item = parked.Snapshot()[0];
        Fly(bridge, item.Position, 1); // ya empezó la vuelta con él en la lista
        bridge.ParkedAglFt[item.ObjectId] = 30;
        parked.Release(item.ObjectId);
        bridge.RequestAltitude(item.ObjectId);
        Assert.Empty(bridge.Poses);
    }
}
