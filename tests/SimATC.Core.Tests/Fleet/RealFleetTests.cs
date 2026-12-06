using SimATC.Core.Airports;
using SimATC.Core.Fleet;
using SimATC.Core.Traffic;
using SimATC.Core.World;

namespace SimATC.Core.Tests.Fleet;

/// <summary>
/// ADR-166 (KMIA 2026-11-25): aviones blancos de Qatar y Etihad, aerolíneas ficticias e históricas, un A321 a Doha y un CRJ7
/// desde San Francisco.
/// </summary>
public class RealFleetTests
{
    // TEST DATA: catálogo inventado con los nombres que usan los paquetes.
    private static AircraftModel M(string title, string type, string airline, WakeCategory wake = WakeCategory.Medium, bool cargo = false) =>
        new(title, ModelSource.Fsltl, type, airline, wake, 2, wake == WakeCategory.Heavy ? 60 : 34, [cargo ? "CARGO" : "GATE"], []);

    private static ModelMatcher Matcher() => new(
        [
            M("T_A21N_QQQ_Airways-STUB", "A21N", "QQQ"),
            M("T_A359_QQQ", "A359", "QQQ", WakeCategory.Heavy),
            M("T_B77L_QQQ_Cargo", "B77L", "QQQ", WakeCategory.Heavy, cargo: true),
            M("T_A320_SSS-STUB", "A320", "SSS"),
            M("T_A320_OLD_Historical", "A320", "OLD"),
            M("T_A320_MIX", "A320", "MIX"),
            M("T_A320_MIX_Historical", "A320", "MIX"),
            M("T_A320_VVV_Virtual_Fictional", "A320", "VVV"),
            M("T_A320_NNN", "A320", "NNN"),
            M("T_CRJ7_NNN", "CRJ7", "NNN"),
            M("T_B788_NNN", "B788", "NNN", WakeCategory.Heavy),
            M("T_A320_ZZZZ", "A320", ""),
        ], []);

    [Fact]
    public void White_and_old_liveries_are_only_used_by_airlines_without_another_one()
    {
        var m = Matcher();
        Assert.Equal(["A359", "B77L"], m.TypesFor("QQQ"));
        Assert.True(m.HasLivery("QQQ"));
        Assert.False(m.HasLivery("SSS"));
        Assert.Equal(["A320"], m.TypesFor("SSS"));
        Assert.Equal("T_A320_SSS-STUB", m.Match("SSS", "A320", "k")!.Model.Title);
        Assert.True(m.OnlyPlaceholders("SSS"));
    }

    /// <summary>
    /// ADR-201 (reporte de PANC: la única librea de Ravn en FSLTL es "…Ravn Alaska_Historical"): una pintura antigua es la
    /// librea de la aerolínea si no tiene otra; con una actual, la antigua nunca sale.
    /// </summary>
    [Fact]
    public void An_old_livery_is_used_when_it_is_the_only_one()
    {
        var m = Matcher();
        Assert.True(m.HasLivery("OLD"));
        Assert.True(m.OnlyOldLivery("OLD"));
        Assert.Equal("T_A320_OLD_Historical", m.MatchOwn("OLD", "A320", "k", cargo: false)!.Model.Title);
        Assert.False(m.OnlyOldLivery("MIX"));
        for (var i = 0; i < 20; i++)
            Assert.Equal("T_A320_MIX", m.Match("MIX", "A320", "k" + i)!.Model.Title);
        Assert.False(m.OnlyOldLivery("QQQ"));
        Assert.False(m.OnlyPlaceholders("OLD"));
    }

    [Fact]
    public void Fictional_liveries_are_never_used()
    {
        Assert.Empty(Matcher().TypesFor("VVV"));
        Assert.Equal("T_A320_ZZZZ", Matcher().Match("VVV", "A320", "k")!.Model.Title);
    }

    [Fact]
    public void A_passenger_flight_never_gets_a_freighter()
    {
        var m = Matcher();
        Assert.Null(m.MatchOwn("QQQ", "B77L", "k", cargo: false));
        Assert.NotNull(m.MatchOwn("QQQ", "B77L", "k", cargo: true));
        Assert.Null(m.MatchOwn("QQQ", "A320", "k", cargo: false)); // sin librea de ese tipo no cae a la genérica
    }

    [Theory]
    [InlineData("A320", 2300, true)]
    [InlineData("A320", 6600, false)] // Miami-Doha
    [InlineData("CRJ7", 2240, false)] // San Francisco-Miami
    [InlineData("CRJ7", 600, true)]
    [InlineData("B788", 6600, true)]
    [InlineData("B788", 200, false)] // corto, y la aerolínea tiene otros
    public void The_type_must_reach_the_destination(string type, double nm, bool ok)
    {
        var a = new RouteAirline("NNN", "NNN", true, false, [], ["XXXX"], []) { LegsNm = [nm] };
        Assert.Equal(ok, ParkedFleetPlanner.Flies(a, Matcher().MatchOwn("NNN", type, "k", cargo: false)!.Model, otherTypes: true));
    }

    [Fact]
    public void The_route_list_knows_its_distances_and_single_flights_weigh_less()
    {
        // TEST DATA: coordenadas redondas.
        var airports = WorldAirports.Parse(["ICAO,Lat,Lon,ElevFt", "AAAA,0,0,0", "BBBB,0,10,0", "CCCC,0,50,0"]);
        WorldLeg[] legs = [new("NNN1", "NNN", "AAAA", "BBBB"), new("NNN2", "NNN", "AAAA", "BBBB"), new("NNN3", "NNN", "AAAA", "CCCC")];
        var a = Assert.Single(TrafficDirector.BuildRouteList("AAAA", legs, airports).Airlines);
        // Dos indicativos a BBBB pesan su raíz (ADR-190); uno solo a CCCC, la mitad.
        Assert.Equal(Math.Sqrt(2) + TrafficDirector.SingleCallsignWeight, a.Weight, 6);
        Assert.Equal(2, a.LegsNm.Count);
        Assert.InRange(a.LegsNm.Min(), 595, 605);
    }

    /// <summary>ADR-171 (KMIA): 10 de los 16 B738 de American eran retro; Frontier repetía la misma matrícula.</summary>
    [Fact]
    public void Special_liveries_are_rare_and_never_repeat()
    {
        var m = new ModelMatcher([M("T_B738_American", "B738", "AAL"), M("T_B738_American_TWA", "B738", "AAL"), M("T_B738_American_AIRCAL", "B738", "AAL"),
            M("T_B738_American_N123AA", "B738", "AAL")], []);
        var used = new HashSet<string>();
        var plain = 0;
        for (var i = 0; i < 200; i++)
        {
            var title = m.MatchOwn("AAL", "B738", $"AAL{i}", false, used)!.Model.Title;
            Assert.True(title == "T_B738_American" || used.Add(title), title);
            if (title == "T_B738_American")
                plain++;
        }
        Assert.True(plain >= 197);
        Assert.True(Enumerable.Range(0, 200).Count(i => m.MatchOwn("AAL", "B738", $"AAL{i}", false)!.Model.Title == "T_B738_American") > 120);
    }

    [Fact]
    public void A_mixed_airline_that_never_flies_home_from_there_is_cargo()
    {
        // TEST DATA: como Korean en Miami (de Anchorage a São Paulo) y Qatar (a Doha).
        var text = "Callsign,AirportCodes\nKAL1,RKSI-RJAA\nKAL2,RKSI-PANC\nKAL3,RKSS-RKPC\nKAL4,RKSI-PANC-KMIA-SBKP\nQTR1,OTHH-EGLL\nQTR2,OTHH-KMIA\n";
        var routes = WorldRoutes.ParseZone(new StringReader(text), new HashSet<string> { "KMIA" }, new SimATC.Core.Geo.GeoPoint(0, 0), 1);
        Assert.True(routes.NeverFromHome("KAL", "KMIA"));
        Assert.False(routes.NeverFromHome("QTR", "KMIA"));
        // Turkish vuela a Santiago con escala en São Paulo: es de pasajeros.
        text = "Callsign,AirportCodes\nTHY1,LTFM-LTAC\nTHY2,LTFM-LTAI\nTHY3,LTFM-SBGR-SCEL\n";
        Assert.False(WorldRoutes.ParseZone(new StringReader(text), new HashSet<string> { "SCEL" }, new SimATC.Core.Geo.GeoPoint(0, 0), 1)
            .NeverFromHome("THY", "SCEL"));
    }

    /// <summary>
    /// ADR-176 (reportes de un usuario, Heathrow y Manchester): Qatar figuraba a Bruselas y Múnich desde Heathrow, Korean a París
    /// y Ethiopian de Manchester a Marsella: números de código compartido en vuelos de otras. Los tramos dentro de una región que
    /// no es la suya no se cargan; los de quinta libertad entre regiones y los de las aerolíneas de la región, sí.
    /// </summary>
    [Fact]
    public void Codeshare_numbers_inside_a_foreign_region_are_dropped()
    {
        // TEST DATA: aerolíneas como las del reporte.
        var text = "Callsign,AirportCodes\nQTR1,OTHH-EGLL\nQTR2,OTHH-OMDB\nQTR3,OTHH-OERK\nQTR4,EGLL-EBBR\nQTR5,EDDM-EGLL\n"
                   + "QTR6,OTHH-OKKK\nQTR7,OTHH-OOMS\nQTR8,OTHH-VIDP\nQTR9,OTHH-OPKC\n"
                   + "SIA1,WSSS-EGCC-KIAH\nSIA2,WSSS-WMKK\nSIA3,EGCC-LEMD\nSIA4,WSSS-WIII\nSIA5,WSSS-VTBS\nSIA6,WSSS-RJTT\n"
                   + "RYR1,EGLL-LEMD\nRYR2,EIDW-LFPG\nFDX1,KMEM-LFPG\nFDX2,LFPG-EGLL\nFDX3,KMEM-KIND\nFDX4,KMEM-KLAX\n";
        var zone = new HashSet<string> { "EGLL", "EGCC" };
        var routes = WorldRoutes.ParseZone(new StringReader(text), zone, new SimATC.Core.Geo.GeoPoint(0, 0), 1);
        string[] Destinations(string icao) => [.. routes.DeparturesFrom(icao).Select(l => $"{l.Callsign}-{l.Destination}")];
        Assert.DoesNotContain("SIA3-LEMD", Destinations("EGCC"));
        Assert.Contains("SIA1-KIAH", Destinations("EGCC"));
        Assert.DoesNotContain("QTR4-EBBR", Destinations("EGLL"));
        Assert.DoesNotContain(routes.ArrivalsTo("EGLL"), l => l.Callsign == "QTR5");
        Assert.Contains(routes.ArrivalsTo("EGLL"), l => l.Callsign == "QTR1");
        Assert.Contains("RYR1-LEMD", Destinations("EGLL")); // europea en Europa
        // Las de carga se dejan (sus alimentadores dentro de Europa son reales).
        var withCargo = WorldRoutes.ParseZone(new StringReader(text), zone, new SimATC.Core.Geo.GeoPoint(0, 0), 1, a => a == "FDX");
        Assert.Contains(withCargo.ArrivalsTo("EGLL"), l => l.Callsign == "FDX2");
        Assert.DoesNotContain(routes.ArrivalsTo("EGLL"), l => l.Callsign == "FDX2");
    }

    /// <summary>ADR-176: un A320 de Qatar a Doha (2830 NM) o un 737 de Delta a Boston, teniendo anchos instalados.</summary>
    [Theory]
    [InlineData(2830, true, false)]
    [InlineData(2830, false, true)] // sin anchos, el pasillo único sigue
    [InlineData(2300, true, true)]
    public void Long_legs_go_in_a_widebody_when_the_airline_has_one(double nm, bool hasWide, bool ok)
    {
        var a = new RouteAirline("NNN", "NNN", true, false, [], ["XXXX"], []) { LegsNm = [nm] };
        Assert.Equal(ok, ParkedFleetPlanner.Flies(a, Matcher().MatchOwn("NNN", "A320", "k", cargo: false)!.Model, otherTypes: true, hasWide));
        Assert.True(Matcher().HasWidebody("NNN"));
        Assert.False(Matcher().HasWidebody("SSS"));
    }

    /// <summary>ADR-176: con un vuelo diario salían 3 de Korean en Heathrow; el tope es uno por vuelo si alcanza para llenar.</summary>
    [Fact]
    public void Each_airline_parks_about_one_aircraft_per_flight()
    {
        List<(RouteAirline, double)> pax =
        [
            (new RouteAirline("BIG", "BIG", true, false, [], [], []) { Weight = 30 }, 30),
            (new RouteAirline("ONE", "ONE", true, false, [], [], []) { Weight = 1 }, 1),
            (new RouteAirline("TWO", "TWO", true, false, [], [], []) { Weight = 2 }, 2),
        ];
        var caps = ParkedFleetPlanner.FlightCaps(pax, target: 8, cap: 12);
        Assert.Equal(1, caps["ONE"]);
        Assert.Equal(2, caps["TWO"]);
        Assert.Equal(12, caps["BIG"]); // nunca más que el tope general
        // Si no alcanza para el total, sube parejo.
        Assert.True(ParkedFleetPlanner.FlightCaps(pax, target: 40, cap: 40)["ONE"] > 1);
    }

    /// <summary>
    /// ADR-180 (reporte de un usuario y prueba de Marco en EGCC): Sunclass, danesa y con ~1 % de los vuelos de Manchester (vuelos
    /// para un operador de ahí), salía con varios A330. Una extranjera chica estaciona uno solo; una extranjera grande (Ryanair)
    /// y las del país no cambian.
    /// </summary>
    [Fact]
    public void A_small_foreign_airline_parks_a_single_aircraft()
    {
        // TEST DATA: aerolíneas como las de Manchester.
        var text = "Callsign,AirportCodes\nVKG1,EKCH-ENGM\nVKG2,EKCH-ESMS\nVKG3,EKCH-LEPA\nVKG4,EGCC-GCLP\nRYR1,EIDW-EGCC\nRYR2,EGCC-LEMD\n"
                   + "EZY1,EGCC-LEPA\nEZY2,EGGW-EGCC\n";
        var routes = WorldRoutes.ParseZone(new StringReader(text), new HashSet<string> { "EGCC" }, new SimATC.Core.Geo.GeoPoint(0, 0), 1);
        Assert.True(routes.IsForeign("VKG", "EGCC"));
        Assert.False(routes.IsForeign("EZY", "EGCC"));
        Assert.False(routes.IsForeign("VKG", "EKCH"));
        Assert.Equal(WorldRoutes.CountryCode("EGLL"), WorldRoutes.CountryCode("EGCC"));
        Assert.Equal(WorldRoutes.CountryCode("KJFK"), WorldRoutes.CountryCode("KMIA"));

        List<(RouteAirline, double)> pax =
        [
            (new RouteAirline("EZY", "EZY", true, false, [], [], []) { Weight = 60 }, 60),
            (new RouteAirline("RYR", "RYR", true, false, [], [], []) { Weight = 30, Foreign = true }, 30),
            (new RouteAirline("VKG", "VKG", true, false, [], [], []) { Weight = 2, Foreign = true }, 2),
            (new RouteAirline("LOC", "LOC", true, false, [], [], []) { Weight = 2 }, 2),
        ];
        var caps = ParkedFleetPlanner.FlightCaps(pax, target: 200, cap: 40);
        Assert.Equal(1, caps["VKG"]); // aunque el tope suba para llenar
        Assert.True(caps["LOC"] > 1);
        Assert.True(caps["RYR"] > 1);
    }

    [Fact]
    public void A_route_that_keeps_failing_is_tried_less_and_less()
    {
        Assert.Equal(TrafficDirector.RetryDirectMinutes, TrafficDirector.RetryAfterMinutes(1));
        Assert.Equal(4 * TrafficDirector.RetryDirectMinutes, TrafficDirector.RetryAfterMinutes(3));
        Assert.Equal(TrafficDirector.RetryDirectMaxMinutes, TrafficDirector.RetryAfterMinutes(40));
    }
}
