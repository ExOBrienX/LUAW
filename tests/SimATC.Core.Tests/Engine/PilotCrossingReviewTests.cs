using SimATC.Core.Airports;
using SimATC.Core.Atc;
using SimATC.Core.Engine;
using SimATC.Core.Fleet;
using SimATC.Core.Geo;
using SimATC.Core.Simulation;
using SimATC.Core.Taxi;
using SimATC.Core.Tests.Airports;

namespace SimATC.Core.Tests.Engine;

public class PilotCrossingReviewTests
{
    private static (TrafficEngine, FakeSimBridge, DepartureAgent) Setup()
    {
        var a = TestAirports.Small();
        var points = a.TaxiPoints.ToList();
        points.Add(new(TaxiPointType.Normal, HoldShortOrientation.Forward, TestAirports.At(0, 0)));      // 9
        points.Add(new(TaxiPointType.HoldShort, HoldShortOrientation.Forward, TestAirports.At(75, 0)));  // 10
        points.Add(new(TaxiPointType.HoldShort, HoldShortOrientation.Forward, TestAirports.At(-75, 0))); // 11
        points.Add(new(TaxiPointType.Normal, HoldShortOrientation.Forward, TestAirports.At(-250, 0)));   // 12
        var paths = a.TaxiPaths.Where(p => p.Type is not (TaxiPathType.Runway or TaxiPathType.Parking)).ToList();
        TaxiPath P(TaxiPathType t, int s, int e, int n) => new(t, 20, 0, RunwayDesignator.None, s, e, n);
        paths.AddRange([P(TaxiPathType.Runway, 0, 9, 0), P(TaxiPathType.Runway, 9, 1, 0), P(TaxiPathType.Taxi, 5, 10, 1),
            P(TaxiPathType.Taxi, 10, 9, 1), P(TaxiPathType.Taxi, 9, 11, 1), P(TaxiPathType.Taxi, 11, 12, 1),
            P(TaxiPathType.Parking, 12, 0, 0), P(TaxiPathType.Parking, 7, 1, 0)]);
        var parkings = a.Parkings.ToList();
        parkings[0] = parkings[0] with { Position = TestAirports.At(-360, 0), HeadingTrueDeg = 270 };
        var airport = a with { TaxiPoints = points, TaxiPaths = paths, Parkings = parkings };
        var graph = TaxiGraph.Build(airport);
        var bridge = new FakeSimBridge(default);
        bridge.Start();
        var engine = new TrafficEngine(bridge, _ => { });
        var agent = DepartureAgent.Plan(1000, "TST001", airport, graph, 0, 0, true, AircraftPerformance.MediumJet,
            DepartureTimings.Default, 2, entryFilter: e => e.HoldNode == 2)!;
        bridge.Spawned[1000] = new ParkedSpawnRequest("T", "TST001", airport.Parkings[0].Position, 1000, 270, 2);
        engine.Add(agent);
        Assert.NotEmpty(agent.Crossings);
        return (engine, bridge, agent);
    }

    private static void Run(TrafficEngine e, FakeSimBridge b, Func<bool> until, double max)
    {
        for (var t = 0.0; t < max && !until(); t += 1.0 / 30)
        {
            b.RaiseFrame(new FrameInfo(1.0 / 30, 1, false));
            e.OnFrame(new FrameInfo(1.0 / 30, 1, false));
        }
    }

    [Fact]
    public void A_pilot_sees_runway_occupied_while_ai_crosses()
    {
        var (e, b, a) = Setup();
        e.Control.Tower.SetPilot(0, PilotTowerClearance.Ready);
        Run(e, b, () => a.CrossingRunway == 0, 1800);
        Assert.Equal(0, a.CrossingRunway);
        Run(e, b, () => false, 1);
        Assert.Equal(0, a.CrossingRunway);
        var st = e.Control.Tower.PilotStatus;
        Assert.True(st.OccupiedBy == "TST001", $"IA cruzando pero {st}; Free={st.Free} TakeoffClear={st.TakeoffClear}");
    }

    /// <summary>
    /// ADR-227: el piloto espera en el mismo punto donde el IA quiere cruzar. El IA queda parado detrás y la Torre no puede ver la
    /// pista ocupada por él: se esperarían los dos para siempre.
    /// </summary>
    [Fact]
    public void Ai_stuck_behind_the_pilot_does_not_close_the_runway_to_him()
    {
        var (e, b, a) = Setup();
        e.Control.Tower.SetPilot(0, PilotTowerClearance.Ready);
        b.State = b.State with { Position = a.Projection.ToGeo(a.TaxiPath.PointAt(a.Crossings[0].HoldS)), OnGround = true };
        b.Emit();
        Run(e, b, () => a.Hold == HoldKind.UserAircraft && a.SpeedKt < 0.5 && a.TaxiLimitS - a.TaxiProgress < 3, 1800);
        Assert.Equal(HoldKind.UserAircraft, a.Hold);
        Run(e, b, () => false, 5);
        Assert.Null(e.Control.Tower.PilotStatus.OccupiedBy);
        // Con la pista dada al piloto, el que estaba autorizado no entra aunque el piloto le deje el paso.
        e.Control.Tower.SetPilot(0, PilotTowerClearance.LineUp);
        b.State = b.State with { Position = TestAirports.At(0, 900) };
        b.Emit();
        Run(e, b, () => a.CrossingRunway == 0, 120);
        Assert.True(a.CrossingRunway < 0);
        e.Control.Tower.SetPilot(0, PilotTowerClearance.None);
        b.State = b.State with { Position = TestAirports.At(0, -5000), OnGround = false };
        b.Emit();
        Run(e, b, () => a.CrossingRunway == 0, 300);
        Assert.Equal(0, a.CrossingRunway);
    }

    [Theory]
    [InlineData(PilotTowerClearance.LineUp)]
    [InlineData(PilotTowerClearance.Takeoff)]
    public void B_ai_not_cleared_to_cross_when_pilot_holds_runway(PilotTowerClearance c)
    {
        var (e, b, a) = Setup();
        e.Control.Tower.SetPilot(0, c);
        Run(e, b, () => a.CrossingRunway == 0, 1800);
        Assert.True(a.CrossingRunway < 0, $"IA autorizado a cruzar con el piloto en {c}");
    }
}
