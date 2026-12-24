using SimATC.Core.Airports;
using SimATC.Core.Atc;
using SimATC.Core.Engine;
using SimATC.Core.Fleet;
using SimATC.Core.Geo;
using SimATC.Core.Simulation;
using SimATC.Core.Taxi;
using SimATC.Core.Tests.Airports;

namespace SimATC.Core.Tests.Engine;

/// <summary>
/// ADR-228: estela en las salidas según OACI Doc 4444 §5.8.3.1 (Enmienda 9: categoría SUPER), también con el piloto, y pistas
/// dependientes vistas por el piloto con las mismas reglas que los IA. Aeropuerto TEST DATA.
/// </summary>
public class TowerWakeTests
{
    private const WakeCategory L = WakeCategory.Light, M = WakeCategory.Medium, H = WakeCategory.Heavy, J = WakeCategory.Super;

    [Theory]
    [InlineData(J, J, 0)]
    [InlineData(J, H, 120)]
    [InlineData(J, M, 180)]
    [InlineData(J, L, 180)]
    [InlineData(H, J, 0)]
    [InlineData(H, H, 0)]
    [InlineData(H, M, 120)]
    [InlineData(H, L, 120)]
    [InlineData(M, H, 0)]
    [InlineData(M, M, 0)]
    [InlineData(M, L, 120)]
    [InlineData(L, L, 0)]
    [InlineData(J, WakeCategory.Unknown, 180)] // sin dato, como media
    [InlineData(WakeCategory.Unknown, L, 120)]
    public void Departure_wake_times_follow_doc_4444(WakeCategory leader, WakeCategory follower, double seconds) =>
        Assert.Equal(seconds, TowerControl.DepartureWakeS(leader, follower));

    [Theory]
    [InlineData(J, H, 5)]
    [InlineData(J, M, 7)]
    [InlineData(J, L, 8)]
    [InlineData(H, H, 4)]
    [InlineData(H, M, 5)]
    [InlineData(H, L, 6)]
    [InlineData(M, L, 5)]
    public void Approach_wake_distances_follow_doc_4444(WakeCategory leader, WakeCategory follower, double nm) =>
        Assert.Equal(nm, Core.Flight.ArrivalSequencer.SpacingNm(leader, follower));

    private static AirportData TwoRunways()
    {
        var a = TestAirports.Small();
        // Segunda pista paralela a 300 m al oeste: solo la usa el piloto en estos tests.
        return a with { Runways = [a.Runways[0], Runway.FromCenter(TestAirports.At(-300, 0), 180, 2000, 45, 1000, 18, RunwayDesignator.Right, 36, RunwayDesignator.Left)] };
    }

    private static (TrafficEngine Engine, FakeSimBridge Bridge) NewEngine()
    {
        var bridge = new FakeSimBridge(default);
        bridge.Start();
        return (new TrafficEngine(bridge, _ => { }), bridge);
    }

    private static DepartureAgent AddAi(TrafficEngine engine, FakeSimBridge bridge, AirportData airport, uint id, int stand, WakeCategory wake)
    {
        var agent = DepartureAgent.Plan(id, "TST" + id, airport, TaxiGraph.Build(airport), stand, 0, true, AircraftPerformance.MediumJet,
            DepartureTimings.Default, 2, wake: wake)!;
        bridge.Spawned[id] = new ParkedSpawnRequest("T", agent.Callsign, airport.Parkings[stand].Position, 1000, 270, 2);
        engine.Add(agent);
        return agent;
    }

    private static double Run(TrafficEngine e, FakeSimBridge b, Func<bool> until, double max)
    {
        var t = 0.0;
        for (; t < max && !until(); t += 1.0 / 30)
        {
            b.RaiseFrame(new FrameInfo(1.0 / 30, 1, false));
            e.OnFrame(new FrameInfo(1.0 / 30, 1, false));
        }
        return t;
    }

    [Theory]
    [InlineData(H, 120)]
    [InlineData(M, 180)]
    public void Ai_waits_behind_a_departing_super(WakeCategory follower, double seconds)
    {
        var (engine, bridge) = NewEngine();
        var airport = TestAirports.Small();
        var first = AddAi(engine, bridge, airport, 1000, 1, J);
        Run(engine, bridge, () => first.Phase == DeparturePhase.Taxi && first.TaxiProgress > 100, 1200);
        var second = AddAi(engine, bridge, airport, 1001, 0, follower);
        Run(engine, bridge, () => first.Phase >= DeparturePhase.Climb, 2400);
        Assert.True(second.Phase < DeparturePhase.TakeoffRoll, second.Phase.ToString());
        Assert.True(first.Phase >= DeparturePhase.Climb, $"{first.Phase} / {second.Phase}");
        var gap = Run(engine, bridge, () => second.Phase >= DeparturePhase.TakeoffRoll, 900);
        Assert.InRange(gap, seconds - 2, seconds + 60);
    }

    [Fact]
    public void Pilot_waits_three_minutes_behind_a_super_and_none_flying_one()
    {
        var (engine, bridge) = NewEngine();
        var first = AddAi(engine, bridge, TestAirports.Small(), 1000, 0, J);
        engine.Control.Tower.SetPilot(0, PilotTowerClearance.Ready);
        Run(engine, bridge, () => first.Phase >= DeparturePhase.Climb, 2400);
        Run(engine, bridge, () => false, 1);
        Assert.InRange(engine.Control.Tower.PilotStatus.WakeWaitS, 175, 180);
        engine.Control.Tower.PilotWake = J;
        Run(engine, bridge, () => false, 1);
        Assert.Equal(0, engine.Control.Tower.PilotStatus.WakeWaitS);
    }

    [Theory]
    [InlineData(M, false)]
    [InlineData(H, true)]
    public void Ai_waits_the_wake_of_the_pilot(WakeCategory pilot, bool waits)
    {
        var (engine, bridge) = NewEngine();
        var ai = AddAi(engine, bridge, TestAirports.Small(), 1000, 0, M);
        var tower = engine.Control.Tower;
        tower.PilotWake = pilot;
        tower.SetPilot(0, PilotTowerClearance.LineUp);
        bridge.State = bridge.State with { Position = TestAirports.At(0, 900), OnGround = true };
        bridge.Emit();
        Run(engine, bridge, () => ai.Phase == DeparturePhase.HoldingShort, 1800);
        tower.SetPilot(0, PilotTowerClearance.Takeoff);
        // Despega y ya va a 5 km: la separación por distancia no lo frena, solo la estela.
        bridge.State = bridge.State with { Position = TestAirports.At(0, -5000), OnGround = false };
        bridge.Emit();
        Run(engine, bridge, () => ai.Phase == DeparturePhase.LinedUp, 300);
        var rolled = Run(engine, bridge, () => ai.Phase >= DeparturePhase.TakeoffRoll, 300);
        Assert.True(ai.Phase >= DeparturePhase.TakeoffRoll, $"{ai.Phase} {ai.Hold}");
        Assert.True(waits ? rolled > 60 : rolled < 30, $"{rolled:F0} s alineado");
    }

    [Fact]
    public void Pilot_waits_while_a_dependent_runway_is_in_use()
    {
        var (engine, bridge) = NewEngine();
        var ai = AddAi(engine, bridge, TwoRunways(), 1000, 0, M);
        var tower = engine.Control.Tower;
        tower.SetLinkedRunways([(0, 1, true)], 2);
        tower.SetPilot(1, PilotTowerClearance.Ready);
        Run(engine, bridge, () => ai.Phase == DeparturePhase.TakeoffRoll, 2400);
        Run(engine, bridge, () => false, 1);
        Assert.False(tower.PilotStatus.Free, tower.PilotStatus.ToString());
        Assert.Null(tower.PilotStatus.OccupiedBy); // no está en su pista: no se dice "in front of you"
    }

    [Fact]
    public void Ai_does_not_enter_a_dependent_runway_given_to_the_pilot()
    {
        var (engine, bridge) = NewEngine();
        var ai = AddAi(engine, bridge, TwoRunways(), 1000, 0, M);
        var tower = engine.Control.Tower;
        tower.SetLinkedRunways([(0, 1, true)], 2);
        tower.SetPilot(1, PilotTowerClearance.LineUp);
        Run(engine, bridge, () => ai.Phase == DeparturePhase.LineUp, 1800);
        Assert.Equal(DeparturePhase.HoldingShort, ai.Phase);
        tower.SetPilot(1, PilotTowerClearance.None);
        Run(engine, bridge, () => ai.Phase >= DeparturePhase.Climb, 600);
        Assert.True(ai.Phase >= DeparturePhase.Climb, ai.Phase.ToString());
    }

    [Fact]
    public void Pilot_is_not_cleared_with_an_arrival_close_on_a_converging_runway()
    {
        var tower = new TowerControl();
        tower.SetLinkedRunways([(0, 1, false)], 2);
        tower.SetPilot(1, PilotTowerClearance.Ready);
        tower.SetArrival(0, 40);
        tower.Update([], null, 0.05);
        Assert.False(tower.PilotStatus.TakeoffClear, tower.PilotStatus.ToString());
        tower.ClearArrivals();
        tower.SetArrival(0, 200);
        tower.Update([], null, 0.05);
        Assert.True(tower.PilotStatus.TakeoffClear, tower.PilotStatus.ToString());
    }
}
