using SimATC.Core.Airports;
using SimATC.Core.Atc;
using SimATC.Core.Engine;
using SimATC.Core.Flight;
using SimATC.Core.Taxi;


namespace SimATC.Core.Tests.Atc;

/// <summary>
/// LAHSO (experimental 0.9.8; FAA JO 7110.65BB §3-10-4 c, AIM 4-3-11): en KMIA la 09 y la 12 se cruzan; una de las dos
/// aterriza y espera antes del cruce, así las dos pueden ser de llegadas a la vez. Datos reales de KMIA.
/// </summary>
public class LahsoTests
{
    private static void Log(string s) => TestContext.Current.TestOutputHelper?.WriteLine(s);

    private static readonly Lazy<AirportData> Kmia = new(() => SimAirports.Load("KMIA.json"));
    private static readonly Lazy<TaxiGraph> Graph = new(() => TaxiGraph.Build(Kmia.Value));

    private static (int Runway, RunwayEnd End) End(string ident)
    {
        var a = Kmia.Value;
        for (var i = 0; i < a.Runways.Count; i++)
        {
            if (a.Runways[i].Primary.Ident == ident)
                return (i, a.Runways[i].Primary);
            if (a.Runways[i].Secondary.Ident == ident)
                return (i, a.Runways[i].Secondary);
        }
        throw new InvalidOperationException(ident);
    }

    [Theory]
    [InlineData("09", "12")]
    [InlineData("12", "09")]
    public void Limit_is_before_the_crossing_and_exits_stop_there(string ident, string other)
    {
        var (r, end) = End(ident);
        var (o, _) = End(other);
        var limit = Lahso.LimitM(Kmia.Value, Graph.Value, r, end, o);
        Assert.NotNull(limit);
        Assert.InRange(limit!.Value, 0, Kmia.Value.Runways[r].LengthM);
        var landing = FlightPlanner.LandingFor(Kmia.Value, Graph.Value, ident, PerformanceCategory.MediumJet)!;
        Log($"{ident} antes de {other}: límite {limit:0} m de {Kmia.Value.Runways[r].LengthM:0}; salidas "
                         + string.Join(", ", landing.ExitList!.Select(e => $"{e.TurnStartM:0}/{e.NodeAlongM:0}")));
        foreach (var c in Enum.GetValues<PerformanceCategory>())
        {
            var held = Lahso.Restrict(FlightPlanner.LandingFor(Kmia.Value, Graph.Value, ident, c)!, limit.Value, FlightPlanner.MinRolloutM(c), other);
            Log($"  {c}: {(held is null ? "no cabe" : $"sale a {held.ExitAlongM:0} m")}");
            if (held is not null)
            {
                Assert.Equal(other, held.HoldShortOf);
                Assert.All(held.ExitList!, e => Assert.True(e.NodeAlongM <= limit.Value));
            }
        }
    }

    /// <summary>Las dos pueden esperar antes del cruce: espera la más corta (la 12, 2853 m), los pesados van a la 09.</summary>
    [Fact]
    public void With_09_and_12_for_arrivals_the_shorter_12_holds_short()
    {
        var rule = Assert.Single(RunwayPlanner.HoldShortRules(Kmia.Value, Graph.Value, ["09", "12"]));
        Assert.Equal(("12", "09"), (rule.Ident, rule.HoldRunway));
        Assert.Empty(RunwayPlanner.HoldShortRules(Kmia.Value, Graph.Value, ["08L", "09"]));
    }

    /// <summary>Con LAHSO, dos de llegadas que se cruzan nunca quedan sin una regla de espera, con cualquier demanda.</summary>
    [Theory]
    [InlineData(20, 20)]
    [InlineData(44, 36)]
    [InlineData(60, 10)]
    public void Crossing_arrival_runways_always_have_a_hold_short_rule(double arrivals, double departures)
    {
        var plan = RunwayPlanner.Plan(Kmia.Value, Graph.Value, ["12"], 130, 6, arrivalsPerHour: arrivals, departuresPerHour: departures, lahsoWeather: true);
        Log(plan.Reason);
        if (plan.Arrival.Contains("09") && plan.Arrival.Contains("12"))
            Assert.Single(plan.HoldShort);
        else
            Assert.Empty(plan.HoldShort);
    }

    [Fact]
    public void Without_good_weather_there_is_no_lahso()
    {
        var plan = RunwayPlanner.Plan(Kmia.Value, Graph.Value, ["12"], 130, 6, arrivalsPerHour: 44, departuresPerHour: 36);
        Assert.Empty(plan.HoldShort);
        Assert.False(plan.Arrival.Contains("09") && plan.Arrival.Contains("12"), plan.Reason);
    }

    /// <summary>La frase de §8.3b, como JO 7110.65BB §3-10-5 b; en español, las dos piezas del Doc 4444.</summary>
    [Fact]
    public void Clearance_says_hold_short_of_the_other_runway()
    {
        var dir = Path.Combine(AppContext.BaseDirectory, "Data");
        var f = new Dictionary<string, string> { ["callsign"] = "AAL123", ["runway"] = "12", ["hold_runway"] = "09" };
        Assert.Equal("AAL123, runway 12 cleared to land, hold short of runway 09",
            SimATC.Core.Comms.Phraseology.Load(SimATC.Core.Comms.Phraseology.PathFor(dir, SimATC.Core.Comms.AtcLanguage.English)).Canonical("atc.cleared_to_land_hold_short", f));
        Assert.Equal("AAL123, pista 12, autorizado a aterrizar, mantenga fuera de pista 09",
            SimATC.Core.Comms.Phraseology.Load(SimATC.Core.Comms.Phraseology.PathFor(dir, SimATC.Core.Comms.AtcLanguage.Spanish)).Canonical("atc.cleared_to_land_hold_short", f));
    }

    [Theory]
    [InlineData(9000, null, true)]
    [InlineData(9000, 2500.0, true)]
    [InlineData(4000, null, false)]
    [InlineData(9000, 800.0, false)]
    public void Weather_minima_are_1000_ft_and_3_sm(double visibilityM, double? ceilingFt, bool ok) =>
        Assert.Equal(ok, Lahso.WeatherAllows(visibilityM, ceilingFt));
}
