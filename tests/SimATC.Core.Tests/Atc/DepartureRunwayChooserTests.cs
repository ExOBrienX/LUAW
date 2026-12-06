using SimATC.Core.Atc;
using SimATC.Core.Geo;

namespace SimATC.Core.Tests.Atc;

/// <summary>ADR-202 (rama experimental 0.9.8): pista de salida de cada vuelo cuando hay varias abiertas.</summary>
public class DepartureRunwayChooserTests
{
    // TEST DATA: dos paralelas hacia el este, la "norte" 1100 m al norte de la "sur"; la sur, más corta.
    private static DepartureOption North(double taxi = 1000, int queue = 0) =>
        new("09L", new GeoPoint(0.01, 0), 90, 3600, taxi, queue);

    private static DepartureOption South(double taxi = 1000, int queue = 0) =>
        new("09R", new GeoPoint(0, 0), 90, 2600, taxi, queue);

    [Theory]
    [InlineData(0, "09L")]   // va al norte: gira a la izquierda, sale por la del norte
    [InlineData(180, "09R")] // va al sur: la del sur
    public void It_departs_from_the_runway_on_the_side_of_its_turn(double bearing, string expected)
    {
        DepartureOption[] o = [North(), South()];
        Assert.Equal(expected, o[DepartureRunwayChooser.Pick(o, bearing, needsLongRunway: false)].Ident);
    }

    [Fact]
    public void Straight_ahead_the_shorter_taxi_wins()
    {
        DepartureOption[] o = [North(taxi: 1800), South(taxi: 900)];
        Assert.Equal("09R", o[DepartureRunwayChooser.Pick(o, 95, needsLongRunway: false)].Ident);
    }

    [Fact]
    public void A_long_queue_sends_it_to_the_other_runway()
    {
        // ADR-092: todas a la "suya" cargaban una pista.
        DepartureOption[] o = [North(queue: 3), South()];
        Assert.Equal("09R", o[DepartureRunwayChooser.Pick(o, 0, needsLongRunway: false)].Ident);
    }

    [Fact]
    public void A_heavy_takes_the_long_runway()
    {
        DepartureOption[] o = [North(taxi: 1600), South(taxi: 900)];
        Assert.Equal("09L", o[DepartureRunwayChooser.Pick(o, 95, needsLongRunway: true)].Ident);
        Assert.Equal("09R", o[DepartureRunwayChooser.Pick(o, 95, needsLongRunway: false)].Ident);
    }

    [Fact]
    public void A_runway_pointing_to_the_destination_is_preferred()
    {
        // Dos cabeceras con rumbos distintos (como una diagonal): va hacia el sureste.
        DepartureOption[] o = [new("09", new GeoPoint(0, 0), 90, 3000, 1000, 0), new("12", new GeoPoint(0, 0.005), 120, 3000, 1100, 0)];
        Assert.Equal("12", o[DepartureRunwayChooser.Pick(o, 125, needsLongRunway: false)].Ident);
    }

    [Fact]
    public void Without_a_route_it_is_never_chosen()
    {
        DepartureOption[] none = [North(taxi: double.NaN) with { TaxiM = null }];
        Assert.Equal(-1, DepartureRunwayChooser.Pick(none, 0, false));
        DepartureOption[] o = [North() with { TaxiM = null }, South(taxi: 5000)];
        Assert.Equal("09R", o[DepartureRunwayChooser.Pick(o, 0, false)].Ident);
    }
}
