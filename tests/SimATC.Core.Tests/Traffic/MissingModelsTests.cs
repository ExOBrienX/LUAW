using SimATC.Core.Airports;
using SimATC.Core.Fleet;
using SimATC.Core.Traffic;

namespace SimATC.Core.Tests.Traffic;

/// <summary>
/// ADR-181 (idea de Marco): con solo FSLTL en SCEL, al terminar la carga avisar qué aerolíneas de ahí no tienen modelos y qué se
/// hizo en su lugar.
/// </summary>
public class MissingModelsTests
{
    // TEST DATA: catálogo y aerolíneas inventados (como en SCEL: la principal sin librea).
    private static AircraftModel M(string title, string type, string airline) =>
        new(title, ModelSource.Fsltl, type, airline, WakeCategory.Medium, 2, 34, ["GATE"], []);

    private static readonly ModelMatcher Matcher = new(
        [M("T_A320_AAA", "A320", "AAA"), M("T_A20N_BBB", "A20N", "BBB"), M("T_A320_ZZZZ", "A320", "")], []);

    private static RouteList Routes() => new("TEST", new RouteSource("test", "", 0, ""), true, null,
        [
            new RouteAirline("NOL", "NOL", true, false, [], ["XXXX"], []) { Weight = 40 },
            new RouteAirline("AAA", "AAA", true, false, [], ["XXXX"], []) { Weight = 30 },
            new RouteAirline("BBB", "BBB", true, false, [], ["XXXX"], []) { Weight = 20 },
            new RouteAirline("GEN", "GEN", true, false, [], ["XXXX"], []) { Weight = 9.5 },
            new RouteAirline("ONE", "ONE", true, false, [], ["XXXX"], []) { Weight = 0.5 }, // menos del 1 %
        ]);

    [Fact]
    public void Airlines_without_models_are_reported_with_what_was_done_instead()
    {
        var stand = SimAirports.Load("SCEL.json").Parkings[0];
        ParkedAircraft P(string airline, string type) =>
            new(airline, type, airline + "1", Matcher.Match(airline, type, airline)!, 0, stand);
        List<ParkedAircraft> parked = [P("AAA", "A320"), P("BBB", "A20N"), P("BBB", "A320"), P("GEN", "A320")];

        var report = MissingModels.Report(Routes(), Matcher, parked);

        Assert.Equal(["NOL", "BBB", "GEN"], report.Select(r => r.Icao));
        Assert.Equal(MissingKind.NotParked, report[0].Kind);
        Assert.Equal(40, report[0].SharePct, 1);
        Assert.Equal(MissingKind.SomeGeneric, report[1].Kind); // tiene A20N, el A320 fue genérico
        Assert.Equal(MissingKind.Generic, report[2].Kind);
        Assert.DoesNotContain(report, r => r.Icao is "AAA" or "ONE");
    }
}
