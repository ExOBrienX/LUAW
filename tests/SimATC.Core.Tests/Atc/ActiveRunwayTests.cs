using SimATC.Core.Airports;
using SimATC.Core.Atc;

namespace SimATC.Core.Tests.Atc;

/// <summary>Pista en uso según el viento (RF-23), con los datos reales de SCEL (17L/17R y 35L/35R, rumbo ~177°).</summary>
public class ActiveRunwayTests
{
    private static readonly Lazy<AirportData> Scel = new(() =>
        SimAirports.Load("SCEL.json"));

    [Theory]
    [InlineData(180, 15, "17L/17R")] // viento del sur: despegues al sur
    [InlineData(0, 15, "35L/35R")]   // del norte: al norte
    [InlineData(200, 12, "17L/17R")]
    public void Picks_the_ends_with_headwind_and_uses_parallels_together(double windFrom, double kt, string expected)
    {
        var s = new ActiveRunwaySelector(Scel.Value);
        s.Update(windFrom, kt, 0);
        Assert.Equal(expected, s.Current!.Label);
    }

    /// <summary>Prueba de Marco 2026-11-09: un aeropuerto sin pistas (RJ3KM, un parque) hacía caer la app al llegar el METAR.</summary>
    [Fact]
    public void An_airport_without_runways_has_no_runway_in_use_and_does_not_throw()
    {
        var s = new ActiveRunwaySelector(Scel.Value with { Runways = [] });
        Assert.False(s.Update(180, 15, 0));
        Assert.Null(s.Current);
    }

    /// <summary>Dentro del aeropuerto cargado (en un puesto o en la pista) se sigue en él; a 10 km, no.</summary>
    [Fact]
    public void The_pilot_inside_the_loaded_airport_stays_in_it()
    {
        var a = Scel.Value;
        Assert.True(AirportLocator.Inside(a.Parkings[^1].Position, a));
        Assert.True(AirportLocator.Inside(a.Runways[0].Primary.Position, a));
        Assert.False(AirportLocator.Inside(SimATC.Core.Geo.GeoMath.Destination(a.Reference, 90, 10000), a));
    }

    [Fact]
    public void Components_are_right()
    {
        var w = WindComponents.For(180, 210, 20); // 30° a la derecha
        Assert.Equal(17.3, w.HeadwindKt, 1);
        Assert.Equal(10, w.CrosswindKt, 1);
        Assert.Equal(10, WindComponents.For(180, 0, 10).TailwindKt, 6);
    }

    [Fact]
    public void Keeps_the_runway_while_the_tailwind_is_within_the_limit()
    {
        var s = new ActiveRunwaySelector(Scel.Value);
        s.Update(180, 10, 0); // 17
        Assert.False(s.Update(0, 4, 60)); // 4 kt de cola: se queda
        Assert.Equal("17L/17R", s.Current!.Label);
        Assert.True(s.Update(0, 8, 60)); // 8 kt de cola: cambia
        Assert.Equal("35L/35R", s.Current!.Label);
    }

    [Fact]
    public void Returns_to_the_preferred_runway_only_after_the_wind_stays_favorable()
    {
        var s = new ActiveRunwaySelector(Scel.Value, ["17L", "17R"]);
        s.Update(0, 12, 0); // norte fuerte: 35
        Assert.Equal("35L/35R", s.Current!.Label);
        s.Update(0, 2, 60); // se calma: la 35 sigue dentro de los límites; aún no pasaron 10 min
        Assert.Equal("35L/35R", s.Current!.Label);
        for (var i = 0; i < 10; i++)
            s.Update(0, 2, 60);
        Assert.Equal("17L/17R", s.Current!.Label);
    }

    [Fact]
    public void Calm_wind_at_start_uses_the_preferred_runway_and_forced_wins()
    {
        var s = new ActiveRunwaySelector(Scel.Value, ["17L", "17R"]);
        s.Update(0, 1, 0);
        Assert.Equal("17L/17R", s.Current!.Label);
        s.Forced = "35R";
        s.Update(180, 20, 1);
        Assert.Equal("35L/35R", s.Current!.Label);
        Assert.Equal("elegida a mano", s.Current.Reason);
    }

    /// <summary>
    /// ADR-086 (cualquier aeropuerto): una pista corta cruzada (TEST DATA: 09/27 de 1000 m) no se usa para aviones de línea
    /// aunque tenga más viento de frente.
    /// </summary>
    [Fact]
    public void A_short_crossing_runway_is_not_used_for_airliners()
    {
        var r = Scel.Value.Runways[0];
        var shortRwy = r with
        {
            HeadingTrueDeg = 90, LengthM = 1000,
            Primary = r.Primary with { Number = 9, Designator = RunwayDesignator.None, HeadingTrueDeg = 90 },
            Secondary = r.Secondary with { Number = 27, Designator = RunwayDesignator.None, HeadingTrueDeg = 270 },
        };
        var airport = Scel.Value with { Runways = [.. Scel.Value.Runways, shortRwy] };
        var s = new ActiveRunwaySelector(airport);
        s.Update(90, 20, 0);
        Assert.DoesNotContain("09", s.Current!.Ends);
    }

    // TEST DATA: dos pistas largas paralelas (07/25) y otra (18/36) donde el escenario solo permite despegar por la 18.
    private static AirportData ParallelsAndADepartureRunway()
    {
        var a = Scel.Value;
        var south = SimATC.Core.Geo.GeoMath.Destination(a.Reference, 180, 1000);
        var west = SimATC.Core.Geo.GeoMath.Destination(a.Reference, 270, 3500);
        return a with
        {
            Approaches = [],
            Runways =
            [
                Rwy(a.Runways[0], west, 180, 4000, (18, RunwayDesignator.None), (36, RunwayDesignator.None), true),
                Rwy(a.Runways[0], a.Reference, 70, 3900, (7, RunwayDesignator.Left), (25, RunwayDesignator.Right), false),
                Rwy(a.Runways[0], south, 70, 3900, (7, RunwayDesignator.Right), (25, RunwayDesignator.Left), false),
            ],
        };
    }

    private static Runway Rwy(Runway like, SimATC.Core.Geo.GeoPoint start, double heading, double lengthM, (int N, RunwayDesignator D) p,
        (int N, RunwayDesignator D) s, bool departuresOnly) => like with
    {
        LengthM = lengthM,
        HeadingTrueDeg = heading,
        Center = SimATC.Core.Geo.GeoMath.Destination(start, heading, lengthM / 2),
        Primary = new RunwayEnd(p.N, p.D, start, heading) { LandingAllowed = !departuresOnly },
        Secondary = new RunwayEnd(s.N, s.D, SimATC.Core.Geo.GeoMath.Destination(start, heading, lengthM), (heading + 180) % 360)
            { LandingAllowed = !departuresOnly, TakeoffAllowed = !departuresOnly },
    };

    /// <summary>
    /// Reporte de un usuario, 2026-12-15 (EDDF, 200° 6 kt): eligió la 18, que solo sirve para despegar, y quedó una sola pista para
    /// 140 operaciones por hora. Las llegadas van por las paralelas y la 18 se suma para las salidas (ADR-237).
    /// </summary>
    [Theory]
    [InlineData(200, 6, "25L/25R")]
    [InlineData(180, 25, "25L/25R")]
    [InlineData(60, 8, "07L/07R")]
    [InlineData(0, 0, "07L/07R")]
    public void A_departures_only_runway_is_never_the_one_in_use_but_joins_the_plan(double windFrom, double kt, string expected)
    {
        var a = ParallelsAndADepartureRunway();
        var s = new ActiveRunwaySelector(a);
        s.Update(windFrom, kt, 0);
        Assert.Equal(expected, s.Current!.Label);
        if (kt >= 20)
            return;
        var plan = RunwayPlanner.Plan(a, SimATC.Core.Taxi.TaxiGraph.Build(a), s.Current.Ends, windFrom, kt, arrivalsPerHour: 70, departuresPerHour: 70);
        Assert.DoesNotContain("18", plan.Arrival);
        Assert.True(plan.Departure.Contains("18"), plan.Reason);
        Assert.DoesNotContain("36", plan.Departure);
    }

    /// <summary>Con viento flojo gana el sentido con paralelas; con viento fuerte, el de más viento de frente (ADR-237).</summary>
    [Theory]
    [InlineData(170, 6, "25L/25R")]
    [InlineData(170, 20, "18")]
    public void Light_wind_prefers_parallels_over_a_single_runway(double windFrom, double kt, string expected)
    {
        var a = ParallelsAndADepartureRunway();
        var r = a.Runways[0];
        a = a with { Runways = [r with { Primary = r.Primary with { LandingAllowed = true }, Secondary = r.Secondary with { LandingAllowed = true, TakeoffAllowed = true } }, a.Runways[1], a.Runways[2]] };
        var s = new ActiveRunwaySelector(a);
        s.Update(windFrom, kt, 0);
        Assert.Equal(expected, s.Current!.Label);
    }

    /// <summary>Una sola pista donde solo se aterriza por un lado: con viento de cola fuerte se usa el otro (ADR-237).</summary>
    [Theory]
    [InlineData(0, 14, "36")]
    [InlineData(0, 4, "18")]
    public void A_one_way_landing_runway_is_not_used_with_a_strong_tailwind(double windFrom, double kt, string expected)
    {
        var a = ParallelsAndADepartureRunway();
        var r = a.Runways[0];
        a = a with { Runways = [r with { Primary = r.Primary with { LandingAllowed = true }, Secondary = r.Secondary with { TakeoffAllowed = true } }] };
        var s = new ActiveRunwaySelector(a);
        s.Update(windFrom, kt, 0);
        Assert.Equal(expected, s.Current!.Label);
    }

    /// <summary>
    /// Llegadas por las 35 y salidas por una pista cruzada al norte: las salidas ruedan de frente a las llegadas que vuelven, así
    /// que las dos calles paralelas se reparten, una por sentido (ADR-237, EDDF: todos usaban la N).
    /// </summary>
    [Fact]
    public void Parallel_taxiways_are_split_when_departures_go_to_a_crossing_runway_ahead()
    {
        var a = Scel.Value;
        // TEST DATA: pista ficticia de salidas, 4 km al norte del aeropuerto y hacia el este.
        var north = SimATC.Core.Geo.GeoMath.Destination(a.Reference, 357, 4000);
        a = a with { Runways = [.. a.Runways, Rwy(a.Runways[0], north, 87, 3000, (9, RunwayDesignator.None), (27, RunwayDesignator.None), true)] };
        var g = SimATC.Core.Taxi.TaxiGraph.Build(a);
        var fake = a.Runways.Count - 1;
        var arrival = Enumerable.Range(0, fake).First(i => a.Runways[i].Primary.Ident.EndsWith('L') || a.Runways[i].Secondary.Ident.EndsWith('L'));
        (int, bool) landing = (arrival, a.Runways[arrival].Primary.Ident.StartsWith("35", StringComparison.Ordinal));
        g.SetFlows([(fake, true)]);
        var without = g.FlowEdgeCount;
        g.SetFlows([(fake, true)], [landing]);
        Assert.True(g.FlowEdgeCount > without, $"{without} → {g.FlowEdgeCount}");
        var headings = g.FlowArrows().Select(x => x.HeadingDeg).ToList();
        Assert.Contains(headings, h => Math.Abs(SimATC.Core.Geo.GeoMath.AngleDiffDeg(h, 357)) < 10);
        Assert.Contains(headings, h => Math.Abs(SimATC.Core.Geo.GeoMath.AngleDiffDeg(h, 177)) < 10);
        // Hacia el otro lado (salidas en el mismo sentido en que vuelven las llegadas) no se reparten.
        (int, bool) opposite = (landing.Item1, !landing.Item2);
        g.SetFlows([(fake, true)], [opposite]);
        Assert.Equal(without, g.FlowEdgeCount);
    }
}
