using SimATC.Core.Atc;
using SimATC.Core.Traffic;

namespace SimATC.Core.Tests.Traffic;

public class TrafficClockTests
{
    private static readonly DateTime Pc = new(2026, 11, 30, 2, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Sim = new(2026, 11, 30, 14, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void ByDefaultItIsThePcClockEvenWithSimTimeAndSimrate()
    {
        var c = new TrafficClock(() => Pc);
        c.Sync(Sim);
        c.Advance(1, 8, paused: false);
        Assert.Equal(Pc, c.Now);
        Assert.Equal(TimeSpan.Zero, c.TakeJump());
    }

    [Fact]
    public void ExperimentalFollowsSimTimeAndSimrateAndStopsOnPause()
    {
        var c = new TrafficClock(() => Pc) { UseSimulatorTime = true };
        Assert.Equal(Pc, c.Now); // sin muestra todavía: la del PC
        c.Sync(Sim);
        c.Advance(10, 8, paused: false);
        Assert.Equal(Sim.AddSeconds(80), c.Now);
        c.Advance(10, 8, paused: true);
        Assert.Equal(Sim.AddSeconds(80), c.Now);
        c.Sync(Sim.AddSeconds(79)); // la muestra manda sobre lo estimado
        Assert.Equal(Sim.AddSeconds(79), c.Now);
    }

    [Fact]
    public void JumpsAreReportedOnceAndSmallCorrectionsAreNot()
    {
        var c = new TrafficClock(() => Pc) { UseSimulatorTime = true };
        c.Sync(Sim);
        Assert.Equal(Sim - Pc, c.TakeJump()); // de la hora del PC a la del simulador
        Assert.Equal(TimeSpan.Zero, c.TakeJump());
        c.Sync(Sim.AddSeconds(30));
        Assert.Equal(TimeSpan.Zero, c.TakeJump());
        c.Sync(Sim.AddHours(-3)); // el piloto atrasa la hora en el simulador
        Assert.Equal(TimeSpan.FromHours(-3) - TimeSpan.FromSeconds(30), c.TakeJump());
        c.UseSimulatorTime = false; // volver a la hora del PC también es un salto
        Assert.Equal(Pc - Sim.AddHours(-3), c.TakeJump());
    }

    [Fact]
    public void Switching_on_and_off_before_the_director_takes_it_is_no_jump()
    {
        var c = new TrafficClock(() => Pc);
        c.Sync(Sim);
        c.UseSimulatorTime = true;
        c.UseSimulatorTime = false; // log de Marco: "Traffic time jump: -+0,0 h"
        Assert.Equal(TimeSpan.Zero, c.TakeJump());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    [InlineData(double.NaN)]
    [InlineData(3600)] // año 1: hora del menú, sin vuelo cargado
    public void InvalidAbsoluteTimeIsIgnored(double seconds) => Assert.Null(AmbientWeather.FromAbsoluteTime(seconds));

    [Fact]
    public void AbsoluteTimeIsSecondsSinceYearOne()
    {
        var s = Sim.Ticks / (double)TimeSpan.TicksPerSecond;
        Assert.Equal(Sim, AmbientWeather.FromAbsoluteTime(s));
    }
}

public class TrafficDirectorShiftTests
{
    [Fact]
    public void ShiftMovesDatesButNeverTheEmptyOnesNorOverflows()
    {
        var t = new DateTime(2026, 11, 30, 14, 0, 0, DateTimeKind.Utc);
        Assert.Equal(t.AddHours(-3), TrafficDirector.Shift(t, TimeSpan.FromHours(-3)));
        Assert.Equal(DateTime.MinValue, TrafficDirector.Shift(DateTime.MinValue, TimeSpan.FromHours(5)));
        Assert.Equal(DateTime.MaxValue, TrafficDirector.Shift(DateTime.MaxValue, TimeSpan.FromHours(-5)));
        var early = new DateTime(1, 1, 1, 1, 0, 0);
        Assert.Equal(early, TrafficDirector.Shift(early, TimeSpan.FromHours(-2)));
        Assert.Equal(DateTimeKind.Utc, TrafficDirector.Shift(t, TimeSpan.FromHours(1)).Kind);
    }
}
