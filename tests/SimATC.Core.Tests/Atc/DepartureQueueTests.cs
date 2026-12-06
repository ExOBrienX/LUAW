using SimATC.Core.Airports;
using SimATC.Core.Atc;
using SimATC.Core.Taxi;

namespace SimATC.Core.Tests.Atc;

/// <summary>
/// ADR-213: la cola real de salidas sube la demanda del reparto. Log de KMIA en Alto a x16: con 34 llegadas y 35 salidas por
/// hora quedó una sola pista de salidas (08R) y hubo 10 o más esperando durante 40 minutos. Datos reales de KMIA.
/// </summary>
public class DepartureQueueTests
{
    private static void Log(string s) => TestContext.Current.TestOutputHelper?.WriteLine(s);

    private static readonly Lazy<AirportData> Kmia = new(() => SimAirports.Load("KMIA.json"));
    private static readonly Lazy<TaxiGraph> Graph = new(() => TaxiGraph.Build(Kmia.Value));

    [Theory]
    [InlineData(35, 30, 0, 35)]
    [InlineData(35, 30, 3, 35)]   // una cola normal no cambia nada
    [InlineData(35, 36, 10, 57)]  // 36 + 7 de más vaciados en 20 min
    [InlineData(60, 36, 5, 60)]   // si lo programado ya es más, manda lo programado
    public void Queue_raises_the_departure_demand(double scheduled, int takeoffs, int queue, double expected) =>
        Assert.Equal(expected, RunwayPlanner.DepartureDemandWithQueue(scheduled, takeoffs, queue), 1);

    private static int DepartureRunways(double departures)
    {
        var plan = RunwayPlanner.Plan(Kmia.Value, Graph.Value, ["08R", "09"], 80, 11, arrivalsPerHour: 34, departuresPerHour: departures, lahsoWeather: true);
        Log($"{departures}/h: {plan.Reason}");
        return plan.Departure.Count;
    }

    [Fact]
    public void A_long_queue_at_KMIA_opens_a_second_departure_runway()
    {
        var withQueue = Math.Ceiling(RunwayPlanner.DepartureDemandWithQueue(35, 36, 10) / 8) * 8;
        Assert.True(DepartureRunways(withQueue) >= 2);
    }
}
