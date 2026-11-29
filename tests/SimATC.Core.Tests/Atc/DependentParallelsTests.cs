using SimATC.Core.Airports;
using SimATC.Core.Atc;
using SimATC.Core.Taxi;

namespace SimATC.Core.Tests.Atc;

/// <summary>
/// Paralelas cercanas en modo dependiente (ADR-118): RKSI tiene dos pares a ~420 m. Con poca demanda, una pista de cada par;
/// con mucha, también la otra del par, pero solo una para llegadas y la otra para salidas. Datos reales de RKSI.
/// </summary>
public class DependentParallelsTests
{
    private static readonly Lazy<AirportData> Rksi = new(() =>
        SimAirports.Load("RKSI.json"));
    private static readonly Lazy<TaxiGraph> Graph = new(() => TaxiGraph.Build(Rksi.Value));

    private static readonly (string A, string B)[] Pairs = [("33L", "33R"), ("34L", "34R")];

    /// <summary>
    /// Por defecto desde ADR-176 (antes solo con la FAA o a pedido): con mucha demanda las dos del par, pero nunca las dos para
    /// lo mismo ni mixtas: una de llegadas y la otra de salidas (EGCC 05R llegadas y 05L salidas, reporte de un usuario).
    /// </summary>
    [Fact]
    public void By_default_close_parallels_split_arrivals_and_departures()
    {
        var plan = RunwayPlanner.Plan(Rksi.Value, Graph.Value, ["33L"], 330, 5, arrivalsPerHour: 45, departuresPerHour: 45);
        foreach (var (a, b) in Pairs)
        {
            Assert.False(plan.Arrival.Contains(a) && plan.Arrival.Contains(b), plan.Reason);
            Assert.False(plan.Departure.Contains(a) && plan.Departure.Contains(b), plan.Reason);
        }
        Assert.True(plan.Segregated, plan.Reason);
    }

    [Fact]
    public void Low_demand_uses_one_runway_of_each_pair()
    {
        var plan = RunwayPlanner.Plan(Rksi.Value, Graph.Value, ["33L"], 330, 5, arrivalsPerHour: 10, departuresPerHour: 10, dependentParallels: true);
        // Con poca demanda (ADR-137): como mucho dos pistas, y de cada par cercano, una sola.
        var used = plan.Arrival.Union(plan.Departure).ToList();
        Assert.True(used.Count <= 2, plan.Reason);
        foreach (var (a, b) in Pairs)
            Assert.False(used.Contains(a) && used.Contains(b) && !plan.Segregated, plan.Reason);
    }

    [Fact]
    public void High_demand_opens_the_close_parallel_only_as_arrivals_and_departures_apart()
    {
        var plan = RunwayPlanner.Plan(Rksi.Value, Graph.Value, ["33L"], 330, 5, arrivalsPerHour: 45, departuresPerHour: 45, dependentParallels: true);
        var used = plan.Arrival.Union(plan.Departure).ToList();
        Assert.True(used.Count >= 3, plan.Reason);
        Assert.True(plan.Segregated, plan.Reason);
        foreach (var (a, b) in Pairs)
        {
            // Si se usan las dos del par: una solo llegadas y la otra solo salidas.
            if (used.Contains(a) && used.Contains(b))
                Assert.True(plan.Arrival.Contains(a) != plan.Arrival.Contains(b) && plan.Departure.Contains(a) != plan.Departure.Contains(b), plan.Reason);
        }
    }

    private static readonly Lazy<AirportData> Kewr = new(() =>
        SimAirports.Load("KEWR.json"));

    /// <summary>
    /// En EE. UU. la FAA opera las paralelas cercanas en modo dependiente (ADR-145), con llegadas por la exterior y salidas por
    /// la interior, la de la terminal: KEWR aterriza por la 04R y despega por la 04L (290 m entre ejes). Antes salía una sola
    /// pista mixta y el Headless kewr-busy terminaba con 34 esperas.
    /// </summary>
    [Fact]
    public void Kewr_lands_on_the_outer_runway_and_departs_from_the_inner_one()
    {
        var plan = RunwayPlanner.Plan(Kewr.Value, TaxiGraph.Build(Kewr.Value), ["04L", "04R"], 40, 8, arrivalsPerHour: 30, departuresPerHour: 30);
        Assert.Equal(["04R"], plan.Arrival);
        Assert.Equal(["04L"], plan.Departure);
    }
}

/// <summary>
/// ADR-179 (prueba de Marco en EGCC, 2026-11-28): con viento del oeste el reparto mandaba las llegadas a la 23L, cuyas salidas
/// W e Y no tienen camino a los puestos en los datos del simulador, y todas se retiraban. Como opera el aeropuerto: oeste,
/// llegadas 23R y salidas 23L; este, llegadas 05R y salidas 05L.
/// </summary>
public class ManchesterRunwaysTests
{
    private static readonly Lazy<AirportData> Egcc = new(() => SimAirports.Load("EGCC.json"));
    private static readonly Lazy<TaxiGraph> Graph = new(() => TaxiGraph.Build(Egcc.Value));

    [Theory]
    [InlineData("23L", 230, "23R", "23L")]
    [InlineData("05L", 50, "05R", "05L")]
    public void Arrivals_go_where_their_exits_reach_the_stands(string current, double wind, string arrival, string departure)
    {
        var plan = RunwayPlanner.Plan(Egcc.Value, Graph.Value, [current], wind, 8, arrivalsPerHour: 20, departuresPerHour: 24);
        Assert.Equal([arrival], plan.Arrival);
        Assert.Equal([departure], plan.Departure);
    }

    /// <summary>
    /// ADR-183 (log de Marco 17:51): al cargar su plan de SimBrief con salida 23R, el reparto pasó a "23R mixta" con 53 llegadas
    /// y 28 salidas por hora. Con esa demanda el plan no deshace la segregada: el piloto sale por la 23L, como en la realidad.
    /// </summary>
    [Fact]
    public void A_busy_segregated_pair_is_not_merged_for_the_pilot_plan()
    {
        var plan = RunwayPlanner.Plan(Egcc.Value, Graph.Value, ["23L", "23R"], 200, 11, arrivalsPerHour: 53, departuresPerHour: 28,
            planDeparture: "23R");
        Assert.Equal(["23R"], plan.Arrival);
        Assert.Equal(["23L"], plan.Departure);
    }
}
