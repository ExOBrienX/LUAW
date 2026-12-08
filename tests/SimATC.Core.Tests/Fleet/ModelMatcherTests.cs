using SimATC.Core.Fleet;

namespace SimATC.Core.Tests.Fleet;

public class ModelMatcherTests
{
    // TEST DATA: catálogo y reglas inventados.
    private static AircraftModel M(string title, string type, string airline, WakeCategory wake = WakeCategory.Medium) =>
        new(title, ModelSource.Fsltl, type, airline, wake, 2, 34, ["GATE"], []);

    private static readonly AircraftModel XyzA320A = M("X_A320_XYZ_1", "A320", "XYZ");
    private static readonly AircraftModel XyzA320B = M("X_A320_XYZ_2", "A320", "XYZ");
    private static readonly AircraftModel RuleOnly = M("X_A20N_XYZ_RULE", "A20N", "XYZ");
    private static readonly AircraftModel GenA320 = M("X_A320_ZZZZ", "A320", "");
    private static readonly AircraftModel GenA319 = M("X_A319_ZZZZ", "A319", "");
    private static readonly AircraftModel GenB738 = M("X_B738_ZZZZ", "B738", "");
    private static readonly AircraftModel GenB788 = M("X_B788_ZZZZ", "B788", "", WakeCategory.Heavy);

    private static ModelMatcher Matcher() => new(
        [XyzA320A, XyzA320B, RuleOnly, GenA320, GenA319, GenB738, GenB788],
        [
            new FsltlRule("XYZ", "A21N", ["X_A20N_XYZ_RULE", "NO_EXISTE"]),
            new FsltlRule("", "A318", ["X_A319_ZZZZ"]),
        ]);

    [Fact]
    public void AirlineLivery_OfRequestedType_Wins()
    {
        var m = Matcher().Match("xyz", "a320", "CC-ABC");

        Assert.Equal(MatchKind.AirlineLivery, m!.Kind);
        Assert.Contains(m.Model, new[] { XyzA320A, XyzA320B });
    }

    [Fact]
    public void AirlineLivery_FromFsltlRule_IgnoresMissingModels()
    {
        var m = Matcher().Match("XYZ", "A21N", "k");

        Assert.Equal(MatchKind.AirlineLivery, m!.Kind);
        Assert.Equal(RuleOnly, m.Model);
    }

    [Fact]
    public void NoAirlineLivery_FallsBackToGenericOfSameType()
    {
        var m = Matcher().Match("QQQ", "B738", "k");

        Assert.Equal(MatchKind.GenericSameType, m!.Kind);
        Assert.Equal(GenB738, m.Model);
    }

    [Fact]
    public void TypeWithoutModel_UsesGenericRuleEquivalent()
    {
        var m = Matcher().Match("QQQ", "A318", "k"); // A318 → genérico A319 según la regla

        Assert.Equal(MatchKind.GenericSameType, m!.Kind);
        Assert.Equal(GenA319, m.Model);
    }

    [Fact]
    public void UnknownType_UsesSimilarTypeOfSameFamily()
    {
        var m = Matcher().Match("QQQ", "B78X", "k");

        Assert.Equal(MatchKind.SimilarType, m!.Kind);
        Assert.Equal(GenB788, m.Model);
    }

    [Fact]
    public void NothingSimilar_NeverFails()
    {
        var m = Matcher().Match("QQQ", "ZZ99", "k");

        Assert.NotNull(m);
        Assert.Equal(MatchKind.AnySameCategory, m.Kind);
        Assert.Equal(WakeCategory.Medium, m.Model.Wake);
    }

    [Fact]
    public void Choice_IsStableForTheSameKey()
    {
        var a = Matcher().Match("XYZ", "A320", "CC-ABC")!.Model;
        var b = Matcher().Match("XYZ", "A320", "CC-ABC")!.Model;

        Assert.Equal(a, b);
    }

    [Fact]
    public void EmptyCatalog_ReturnsNull()
    {
        Assert.Null(new ModelMatcher([], []).Match("XYZ", "A320", "k"));
    }

    // TEST DATA: Wizz Air y Wizz Air UK con libreas; Wizz Air Malta y Wizz Air Abu Dhabi sin ninguna (reporte de 2026-12-07).
    private static readonly (string, string)[] WizzNames =
    [
        ("WZZ", "Wizz Air"), ("WUK", "Wizz Air UK"), ("WMT", "Wizz Air Malta"), ("WAZ", "Wizz Air Abu Dhabi"),
        ("WIZ", "Wizzard Airlines"), ("ABC", "Air"), ("ABD", "Air Berlin"),
    ];

    private static ModelMatcher WizzMatcher() => new(
        [M("X_A321_WZZ", "A321", "WZZ"), M("X_A320_WZZ", "A320", "WZZ"), M("X_A321_WUK", "A321", "WUK"),
         M("X_A320_ABC", "A320", "ABC"), GenA320], []);

    [Fact]
    public void LinkBrands_AirlineWithoutLiveries_UsesItsBrand()
    {
        var m = WizzMatcher();
        Assert.False(m.HasLivery("WMT"));

        var links = m.LinkBrands(WizzNames);

        Assert.Equal([("WAZ", "WZZ"), ("WMT", "WZZ")], links);
        Assert.True(m.HasLivery("wmt "));
        Assert.Equal("X_A321_WZZ", m.Match("WMT", "A321", "k")!.Model.Title);
        Assert.Equal(MatchKind.AirlineLivery, m.Match("WMT", "A320", "k")!.Kind);
        Assert.Equal(["A320", "A321"], m.TypesFor("WMT"));
        // La que tiene libreas propias no se toca, y "Wizzard" no es "Wizz" (palabra completa).
        Assert.Equal("X_A321_WUK", m.Match("WUK", "A321", "k")!.Model.Title);
        Assert.False(m.HasLivery("WIZ"));
        // Un nombre de marca muy corto ("Air") no arrastra a otras.
        Assert.False(m.HasLivery("ABD"));
    }

    [Fact]
    public void LinkBrands_RealAirlineNames_LinkWizzAirMalta()
    {
        var airlines = SimATC.Core.Comms.AirlineTelephony.Load(
            SimATC.Core.Comms.AirlineTelephony.PathFor(Path.Combine(AppContext.BaseDirectory, "Data")));
        var m = WizzMatcher();

        var links = m.LinkBrands(airlines.Names);

        Assert.Contains(("WMT", "WZZ"), links);
        Assert.DoesNotContain(links, l => l.Airline == "WUK" || l.Airline == "WZZ");
    }
}
