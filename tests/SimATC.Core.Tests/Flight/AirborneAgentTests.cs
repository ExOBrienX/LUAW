using SimATC.Core.Airports;
using SimATC.Core.Engine;
using SimATC.Core.Flight;
using SimATC.Core.Geo;
using SimATC.Core.Taxi;
using SimATC.Core.Units;

namespace SimATC.Core.Tests.Flight;

/// <summary>Vuelos IA en el aire (etapas 6 y 7) con los datos reales de SCEL.</summary>
public class AirborneAgentTests
{
    private const double Nm = UnitConversions.MetersPerNauticalMile;

    private static readonly Lazy<AirportData> Scel = new(() =>
        SimAirports.Load("SCEL.json"));

    private static readonly Lazy<TaxiGraph> Graph = new(() => TaxiGraph.Build(Scel.Value));

    // TEST DATA: aeropuertos de destino aproximados para los vuelos de prueba.
    private static readonly GeoPoint Scie = new(-36.7727, -73.0631);
    private static readonly GeoPoint North = new(-31.4, -70.9);

    [Fact]
    public void Departure_uses_a_sid_that_heads_to_the_destination()
    {
        var (path, sid) = FlightPlanner.Departure(Scel.Value, "17L", Scie, "SCIE");
        Assert.True(path.Count > 3);
        Assert.Equal(PathSection.Sid, path[0].Section);
        Assert.Equal(PathSection.Enroute, path.End.Section);
        Assert.True(path.LengthM > 200 * Nm, $"{path.LengthM / Nm:0} NM");
        Assert.NotNull(sid);
    }

    [Fact]
    public void Landing_runway_exits_after_the_minimum_rollout()
    {
        var l = FlightPlanner.LandingFor(Scel.Value, Graph.Value, "17R", PerformanceCategory.MediumJet)!;
        Assert.InRange(l.ExitAlongM, FlightPlanner.MinRolloutM(PerformanceCategory.MediumJet), 3800);
    }

    [Theory]
    [InlineData("17R")]
    [InlineData("35L")]
    public void An_arrival_descends_follows_the_approach_and_lands(string runway)
    {
        var l = FlightPlanner.LandingFor(Scel.Value, Graph.Value, runway, PerformanceCategory.MediumJet)!;
        var (path, _, _) = FlightPlanner.Arrival(Scel.Value, l, North);
        var heading = GeoMath.InitialBearingDeg(North, Scel.Value.Reference);
        var a = new AirborneAgent("LAN205", "LAN", "A320", "SCDA", "SCEL", null, PerformanceCategory.MediumJet, path, North,
            25_000, heading, 420, 0, 35_000, l) { LandingCleared = true, ControlledArrival = true };
        var maxBank = 0.0;
        var minAglBeforeFinal = double.MaxValue;
        var touchdownM = double.NaN;
        var t = 0.0;
        while (a.Phase != FlightPhase.Landed && t < 3 * 3600)
        {
            a.Step(0.1);
            t += 0.1;
            if (a.Phase == FlightPhase.Rollout && double.IsNaN(touchdownM))
                touchdownM = GeoMath.DistanceM(l.Threshold, a.Position);
            var p = a.Pose(1);
            maxBank = Math.Max(maxBank, Math.Abs(p.BankDeg));
            if (a.Phase is FlightPhase.Descent or FlightPhase.Approach)
                minAglBeforeFinal = Math.Min(minAglBeforeFinal, a.AglFt);
        }
        Assert.True(a.Phase == FlightPhase.Landed, $"{a.Phase} a los {t:0} s, {a.AltitudeFt:0} ft, quedan {a.RemainingNm:0.0} NM, {a.Section}");
        Assert.True(maxBank <= 26, $"alabeo {maxBank:0}°");
        // Toca en la zona de toma (≈ 300 m, donde apunta la senda), no al principio de la pista.
        Assert.InRange(touchdownM, 200, 750);
        Assert.True(minAglBeforeFinal > 900, $"bajó a {minAglBeforeFinal:0} ft antes de la final");
        // Salió de la pista donde se eligió, a velocidad de rodaje.
        Assert.True(GeoMath.DistanceM(a.Position, a.Landing!.ExitPoint) < 60);
        Assert.InRange(a.SpeedKt, 20, 35);
    }

    [Theory]
    [InlineData("17R")]
    [InlineData("35L")]
    public void An_arrival_meets_the_chart_altitude_and_speed_constraints(string runway)
    {
        var l = FlightPlanner.LandingFor(Scel.Value, Graph.Value, runway, PerformanceCategory.MediumJet)!;
        var (path, _, _) = FlightPlanner.Arrival(Scel.Value, l, North);
        var constrained = Enumerable.Range(0, path.Count).Count(i => path[i].MinAltFt > 0 || path[i].MaxAltFt > 0 || path[i].SpeedMaxKt > 0);
        Assert.True(constrained >= 2, $"{constrained} puntos con restricciones");
        var a = new AirborneAgent("LAN205", "LAN", "A320", "SCDA", "SCEL", null, PerformanceCategory.MediumJet, path, North,
            25_000, GeoMath.InitialBearingDeg(North, Scel.Value.Reference), 420, 0, 35_000, l) { LandingCleared = true, ControlledArrival = true };
        var problems = new List<string>();
        var last = a.TargetIndex;
        for (var t = 0.0; t < 3 * 3600 && a.Phase != FlightPhase.Landed; t += 0.1)
        {
            a.Step(0.1);
            // Al pasar un punto (el avión apunta al siguiente), se revisa su restricción.
            for (var j = last; j < a.TargetIndex; j++)
            {
                var p = path[j];
                var ias = a.SpeedKt / (1 + 0.02 * a.AltitudeFt / 1000);
                if (p.MinAltFt > 0 && a.AltitudeFt < p.MinAltFt - 150)
                    problems.Add($"{p.Name}: {a.AltitudeFt:0} ft bajo el mínimo {p.MinAltFt:0}");
                if (p.MaxAltFt > 0 && a.AltitudeFt > p.MaxAltFt + 250)
                    problems.Add($"{p.Name}: {a.AltitudeFt:0} ft sobre el máximo {p.MaxAltFt:0}");
                if (p.SpeedMaxKt > 0 && ias > p.SpeedMaxKt + 15)
                    problems.Add($"{p.Name}: {ias:0} kt sobre {p.SpeedMaxKt:0}");
            }
            last = a.TargetIndex;
        }
        Assert.Equal(FlightPhase.Landed, a.Phase);
        Assert.True(problems.Count == 0, string.Join("; ", problems));
    }

    [Fact]
    public void A_departure_climbs_to_cruise_and_follows_its_route()
    {
        var (path, _) = FlightPlanner.Departure(Scel.Value, "17L", Scie, "SCIE");
        var start = path[0].Position;
        var a = new AirborneAgent("LAN205", "LAN", "A320", "SCEL", "SCIE", null, PerformanceCategory.MediumJet, path, start,
            Scel.Value.ElevationFt + 1500, 172, 180, 2000,
            FlightPlanner.CruiseAltitude(PerformanceCategory.MediumJet, path.LengthM / Nm), null) { OriginElevationFt = Scel.Value.ElevationFt };
        var reachedCruise = false;
        for (var t = 0.0; t < 3600 && a.Phase != FlightPhase.Finished; t += 0.1)
        {
            a.Step(0.1);
            reachedCruise |= a.Phase == FlightPhase.Cruise;
        }
        Assert.True(reachedCruise, $"{a.Phase}, {a.AltitudeFt:0} ft, quedan {a.RemainingNm:0} NM");
        Assert.Equal(FlightPhase.Finished, a.Phase); // llegó a SCIE (no es el aeropuerto cargado)
        Assert.True(GeoMath.DistanceM(a.Position, Scie) < 5 * Nm);
    }

    [Theory]
    [InlineData(0, 25, 0)]     // 25 NM al norte, hacia el sur: directo a la final de 12 NM
    [InlineData(180, 20, 0)]   // 20 NM al sur (detrás del umbral de 17R), hacia el norte: viento en cola y base
    [InlineData(270, 30, 90)]  // 30 NM al oeste, hacia el este
    public void A_nearby_live_arrival_gets_vectors_without_turning_back(double bearingFromAirport, double nm, double trackDeg)
    {
        var l = FlightPlanner.LandingFor(Scel.Value, Graph.Value, "17R", PerformanceCategory.MediumJet)!;
        var start = GeoMath.Destination(Scel.Value.Reference, bearingFromAirport, nm * Nm);
        var (path, star, _) = FlightPlanner.Arrival(Scel.Value, l, start, trackDeg);
        Assert.Null(star);
        var a = new AirborneAgent("LAN757", "LAN", "A20N", "SBGR", "SCEL", null, PerformanceCategory.MediumJet, path, start,
            9000, trackDeg, 280, -1000, 9000, l) { LandingCleared = true, ControlledArrival = true };
        var maxFromAirport = 0.0;
        var t = 0.0;
        while (a.Phase != FlightPhase.Landed && t < 3600)
        {
            a.Step(0.1);
            t += 0.1;
            maxFromAirport = Math.Max(maxFromAirport, GeoMath.DistanceM(a.Position, Scel.Value.Reference) / Nm);
        }
        Assert.True(a.Phase == FlightPhase.Landed, $"{a.Phase} a los {t:0} s, {a.AltitudeFt:0} ft, motor y al aire {a.GoArounds} ({a.LastGoAroundReason})");
        Assert.Equal(0, a.GoArounds);
        Assert.True(maxFromAirport < nm + 8, $"se alejó a {maxFromAirport:0} NM");
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(180, 0)]     // desde el sur, volando al norte (prueba de Marco: la entrada de la aproximación al norte)
    [InlineData(90, 270)]
    [InlineData(270, 90)]
    public void An_arrival_from_any_side_never_makes_full_circles(double bearingFromAirport, double trackDeg)
    {
        foreach (var runway in new[] { "17L", "35R" })
        {
            var l = FlightPlanner.LandingFor(Scel.Value, Graph.Value, runway, PerformanceCategory.MediumJet)!;
            var start = GeoMath.Destination(Scel.Value.Reference, bearingFromAirport, 110 * Nm);
            var (path, star, _) = FlightPlanner.Arrival(Scel.Value, l, start, trackDeg);
            var a = new AirborneAgent("LAN1152", "LAN", "B789", "SCIE", "SCEL", null, PerformanceCategory.MediumJet, path, start,
                24_000, trackDeg, 400, -1000, 24_000, l) { LandingCleared = true, ControlledArrival = true };
            var turned = 0.0;
            var last = a.HeadingDeg;
            for (var t = 0.0; t < 2 * 3600 && a.Phase != FlightPhase.Landed; t += 0.1)
            {
                a.Step(0.1);
                turned += Math.Abs(GeoMath.AngleDiffDeg(last, a.HeadingDeg));
                last = a.HeadingDeg;
            }
            Assert.True(a.Phase == FlightPhase.Landed, $"{runway} desde {bearingFromAirport}°: {a.Phase}, motor y al aire {a.GoArounds} ({a.LastGoAroundReason})");
            // Una llegada razonable gira, en total, menos de una vuelta y media (540°).
            Assert.True(turned < 540, $"{runway} desde {bearingFromAirport}° por {star ?? "vectores"}: giró {turned:0}° en total");
        }
    }

    [Theory]
    [InlineData(180, "17L")]   // SKU80: del sur a 17L (la ILS empieza al norte)
    [InlineData(0, "35R")]
    public void An_arrival_never_overflies_the_airport_before_the_final(double bearingFromAirport, string runway)
    {
        var l = FlightPlanner.LandingFor(Scel.Value, Graph.Value, runway, PerformanceCategory.MediumJet)!;
        var start = GeoMath.Destination(Scel.Value.Reference, bearingFromAirport, 120 * Nm);
        var (path, star, _) = FlightPlanner.Arrival(Scel.Value, l, start, GeoMath.InitialBearingDeg(start, Scel.Value.Reference));
        for (var i = 0; i < path.Count; i++)
        {
            if (path[i].Section == PathSection.Final)
                break;
            // La carta puede pasar sobre el aeropuerto (SCEL: el VOR AMB está en el aeródromo, a 10.000 ft o más); se revisan
            // los tramos que arma LUAW (vectores y unión con la aproximación).
            if (path[i].Section == PathSection.Star || path[i].IsFix)
                continue;
            var d = GeoMath.DistanceM(path[i].Position, l.Threshold) / Nm;
            Assert.True(d > 2.5 || FlightPlanner.IsOnFinal(l, path[i].Position, 1 * Nm),
                $"{star}: el punto {i} ({path[i].Name}) pasa a {d:0.0} NM del umbral, fuera de la final");
        }
    }

    [Fact]
    public void Go_around_climbs_and_comes_back_to_the_final()
    {
        var l = FlightPlanner.LandingFor(Scel.Value, Graph.Value, "17R", PerformanceCategory.MediumJet)!;
        var start = GeoMath.Destination(l.Threshold, l.HeadingDeg + 180, 1 * Nm);
        var a = new AirborneAgent("LAN205", "LAN", "A320", "SCDA", "SCEL", null, PerformanceCategory.MediumJet,
            FlightPlanner.Direct(start, l.Threshold, "RW17R"), start, l.ElevationFt + 300, l.HeadingDeg, 140, -700, 35_000, l)
            { ControlledArrival = true };
        a.GoAround(FlightPlanner.GoAround(l, start), l.ElevationFt + 3000);
        var t = 0.0;
        while (a.Phase != FlightPhase.Landed && t < 3600)
        {
            a.Step(0.1);
            t += 0.1;
        }
        Assert.True(a.Phase == FlightPhase.Landed, $"{a.Phase} a los {t:0} s, {a.AltitudeFt:0} ft, quedan {a.RemainingNm:0.0} NM, {a.Section}");
        Assert.Equal(1, a.GoArounds);
    }

    /// <summary>
    /// Espera cerca de la pista (KMIA 2026-12-02, ETH3518 sobre BILZZ): baja en la espera a la altitud que su descenso pide en
    /// el fijo, así al salir entra a la final sin motor y al aire por ir alto.
    /// </summary>
    [Fact]
    public void A_hold_close_to_the_runway_descends_to_the_fix_altitude_and_lands_without_going_around()
    {
        var l = FlightPlanner.LandingFor(Scel.Value, Graph.Value, "17R", PerformanceCategory.MediumJet)!;
        var (path, _, _) = FlightPlanner.Arrival(Scel.Value, l, North);
        var a = new AirborneAgent("LAN205", "LAN", "A320", "SCDA", "SCEL", null, PerformanceCategory.MediumJet, path, North,
            25_000, GeoMath.InitialBearingDeg(North, Scel.Value.Reference), 420, 0, 35_000, l) { LandingCleared = true, ControlledArrival = true };
        for (var t = 0.0; t < 3600 && a.RemainingNm > 18; t += 0.1)
            a.Step(0.1);
        var entryFt = a.AltitudeFt;
        a.Hold();
        Assert.Equal(FlightPhase.Holding, a.Phase);
        Assert.True(a.HoldAltitudeFt <= entryFt, $"espera a {a.HoldAltitudeFt:0} ft, entró a {entryFt:0} ft");
        for (var t = 0.0; t < 8 * 60; t += 0.1)
            a.Step(0.1);
        Assert.True(a.AltitudeFt <= a.HoldAltitudeFt + 150, $"{a.AltitudeFt:0} ft en la espera a {a.HoldAltitudeFt:0} ft");
        a.ResumeFromHolding();
        for (var t = 0.0; t < 3600 && a.Phase != FlightPhase.Landed; t += 0.1)
            a.Step(0.1);
        Assert.Equal(FlightPhase.Landed, a.Phase);
        Assert.Equal(0, a.GoArounds);
    }

    /// <summary>
    /// ADR-213 (LAE2864, KMIA): quien entra a la espera muy arriba de su altitud no sale hasta haber bajado; si no, llega
    /// alto a la final y hace motor y al aire.
    /// </summary>
    [Fact]
    public void A_high_hold_is_not_left_until_it_has_descended()
    {
        var l = FlightPlanner.LandingFor(Scel.Value, Graph.Value, "17R", PerformanceCategory.MediumJet)!;
        var (path, _, _) = FlightPlanner.Arrival(Scel.Value, l, North);
        // Empieza a ~25 NM de la pista y a 25 000 ft: muy alto para su perfil, como LAE2864.
        var k = 0;
        while (k + 1 < path.Count && path[k].RemainingM > 25 * 1852)
            k++;
        var start = path[k].Position;
        var a = new AirborneAgent("LAN205", "LAN", "A320", "SCDA", "SCEL", null, PerformanceCategory.MediumJet, path, start,
            25_000, GeoMath.InitialBearingDeg(start, Scel.Value.Reference), 300, 0, 35_000, l) { LandingCleared = true, ControlledArrival = true };
        a.Step(0.1);
        a.Hold();
        Assert.True(a.AltitudeFt > a.HoldAltitudeFt + AirborneAgent.HoldExitMarginFt, $"{a.AltitudeFt:0} ft, espera a {a.HoldAltitudeFt:0} ft");
        Assert.False(a.HoldDescended);
        var t2 = 0.0;
        for (; t2 < 30 * 60 && !a.HoldDescended; t2 += 0.1)
            a.Step(0.1);
        Assert.True(a.HoldDescended, $"{a.AltitudeFt:0} ft tras {t2 / 60:0} min, espera a {a.HoldAltitudeFt:0} ft");
        Assert.Equal(FlightPhase.Holding, a.Phase);
    }

    /// <summary>
    /// Espera en circuito (ADR-076, pedido de Marco): sobre el próximo fijo de la ruta, virajes a la derecha y alejamiento
    /// de 1 min; se queda cerca del fijo, vuelve a pasar sobre él y al salir sigue su ruta hasta aterrizar.
    /// </summary>
    [Fact]
    public void A_holding_arrival_flies_a_racetrack_over_the_fix_and_then_lands()
    {
        var l = FlightPlanner.LandingFor(Scel.Value, Graph.Value, "17R", PerformanceCategory.MediumJet)!;
        var (path, _, _) = FlightPlanner.Arrival(Scel.Value, l, North);
        var a = new AirborneAgent("LAN205", "LAN", "A320", "SCDA", "SCEL", null, PerformanceCategory.MediumJet, path, North,
            25_000, GeoMath.InitialBearingDeg(North, Scel.Value.Reference), 420, 0, 35_000, l) { LandingCleared = true, ControlledArrival = true };
        for (var t = 0.0; t < 120; t += 0.1)
            a.Step(0.1);
        a.Hold();
        Assert.Equal(FlightPhase.Holding, a.Phase);
        Assert.NotEqual("", a.HoldFixName);
        var fix = Enumerable.Range(0, path.Count).Select(i => path[i]).First(p => p.Name == a.HoldFixName).Position;
        var passes = 0;
        var near = false;
        var maxNm = 0.0;
        var startNm = GeoMath.DistanceM(a.Position, fix) / 1852;
        for (var t = 0.0; t < 20 * 60; t += 0.1)
        {
            a.Step(0.1);
            var nm = GeoMath.DistanceM(a.Position, fix) / 1852;
            if (t > 300)
                maxNm = Math.Max(maxNm, nm); // ya en el circuito
            if (nm < 1 && !near)
                passes++;
            near = nm < 1;
        }
        Assert.True(passes >= 3, $"pasó {passes} veces sobre {a.HoldFixName} (empezó a {startNm:0.0} NM)");
        // En altura: 1,5 min de alejamiento a ~320 kt reales y virajes anchos (inclinación máx. 25°): hasta ~14 NM del fijo.
        Assert.InRange(maxNm, 2, 16);
        a.ResumeFromHolding();
        for (var t = 0.0; t < 3 * 3600 && a.Phase != FlightPhase.Landed; t += 0.1)
            a.Step(0.1);
        Assert.Equal(FlightPhase.Landed, a.Phase);
    }

    /// <summary>
    /// GEC8479 (EDDF, 2026-12-15): su llegada pasaba por encima del aeropuerto y esperaba ahí; al salir de la espera saltó al
    /// umbral, el punto más cercano, 8754 ft más arriba, e hizo motor y al aire. Ahora sigue desde el fijo de la espera.
    /// </summary>
    [Fact]
    public void Leaving_a_hold_over_the_airport_continues_the_arrival_in_order()
    {
        var l = FlightPlanner.LandingFor(Scel.Value, Graph.Value, "17R", PerformanceCategory.MediumJet)!;
        GeoPoint Out(double deg, double nm) => GeoMath.Destination(l.Threshold, l.HeadingDeg + deg, nm * Nm);
        // TEST DATA: llegada desde el sur que cruza el campo, se aleja y vuelve por la final.
        var over = GeoMath.Destination(l.Threshold, l.HeadingDeg + 90, 1.5 * Nm);
        var path = new FlightPath([
            (Out(0, 40), "SOUTH", PathSection.Star),
            (over, "OVER", PathSection.Star),
            (Out(150, 18), "BASE", PathSection.Approach),
            (Out(180, 14), "FINAL", PathSection.Approach),
            (l.Threshold, "", PathSection.Final),
        ]);
        var start = Out(0, 25);
        var a = new AirborneAgent("GEC8479", "GEC", "A321", "SCTE", "SCEL", null, PerformanceCategory.MediumJet, path, start,
            12_000, GeoMath.InitialBearingDeg(start, over), 280, 0, 35_000, l) { StartTarget = 1, LandingCleared = true, ControlledArrival = true };
        a.Hold();
        Assert.Equal("OVER", a.HoldFixName);
        for (var t = 0.0; t < 15 * 60 || GeoMath.DistanceM(a.Position, over) > 2 * Nm; t += 0.1)
            a.Step(0.1);
        a.ResumeFromHolding();
        a.Step(0.1);
        Assert.True(a.RemainingNm > 25, $"quedan {a.RemainingNm:0.0} NM");
        for (var t = 0.0; t < 3600 && a.Phase != FlightPhase.Landed; t += 0.1)
            a.Step(0.1);
        Assert.Equal(FlightPhase.Landed, a.Phase);
        Assert.Equal(0, a.GoArounds);
    }

    /// <summary>El piloto en la secuencia (ADR-076): el IA detrás reduce por él; con el IA adelante, cuenta "uno antes".</summary>
    [Fact]
    public void The_pilot_is_part_of_the_arrival_sequence()
    {
        var l = FlightPlanner.LandingFor(Scel.Value, Graph.Value, "17R", PerformanceCategory.MediumJet)!;
        var (path, _, _) = FlightPlanner.Arrival(Scel.Value, l, North);
        var a = new AirborneAgent("LAN205", "LAN", "A320", "SCDA", "SCEL", null, PerformanceCategory.MediumJet, path, North,
            25_000, GeoMath.InitialBearingDeg(North, Scel.Value.Reference), 420, 0, 35_000, l) { ControlledArrival = true };
        var seq = new ArrivalSequencer();
        // El piloto 2 NM adelante del IA, en la misma pista.
        var ahead = new PilotArrival(l.RunwayIndex, a.RemainingM - 2 * 1852, 250, 20_000, SimATC.Core.Fleet.WakeCategory.Medium);
        seq.Update([a], (_, _) => false, ahead);
        Assert.True(a.SequenceSpeedKt > 0, "el IA de atrás no redujo por el piloto");
        Assert.Equal(0, seq.PilotAhead);
        // El piloto 20 NM detrás: el IA aterriza antes.
        var behind = ahead with { RemainingM = a.RemainingM + 20 * 1852 };
        seq.Update([a], (_, _) => false, behind);
        Assert.Equal(1, seq.PilotAhead);
        Assert.Equal(0, a.SequenceSpeedKt);
    }

    /// <summary>
    /// ADR-185 (EGKK): un avión en espera no le quita el primer lugar a uno que vuela a la misma distancia (dentro de 3 NM) ni
    /// se lo turna mientras da vueltas en el circuito: antes salía de la espera y mandaba a esperar al que venía volando.
    /// </summary>
    [Fact]
    public void A_holding_arrival_stays_behind_one_flying_at_a_similar_distance()
    {
        var l = FlightPlanner.LandingFor(Scel.Value, Graph.Value, "17R", PerformanceCategory.MediumJet)!;
        var (path, _, _) = FlightPlanner.Arrival(Scel.Value, l, North);
        var heading = GeoMath.InitialBearingDeg(North, Scel.Value.Reference);
        var flying = new AirborneAgent("LAN205", "LAN", "A320", "SCDA", "SCEL", null, PerformanceCategory.MediumJet, path, North,
            25_000, heading, 420, 0, 35_000, l) { ControlledArrival = true };
        var holding = new AirborneAgent("SKU101", "SKU", "A320", "SCDA", "SCEL", null, PerformanceCategory.MediumJet, path, North,
            25_000, heading, 420, 0, 35_000, l) { ControlledArrival = true };
        for (var t = 0.0; t < 20; t += 0.1)
            holding.Step(0.1); // ~1,5 NM más adelante
        Assert.True(holding.RemainingM < flying.RemainingM);
        holding.Hold();
        var seq = new ArrivalSequencer();
        for (var i = 0; i < 60; i++) // un minuto: el de adelante todavía no tiene el hueco para que salga de la espera
        {
            seq.Update([holding, flying], (_, _) => false);
            Assert.Equal(FlightPhase.Holding, holding.Phase);
            Assert.NotEqual(FlightPhase.Holding, flying.Phase);
            holding.Step(1);
            flying.Step(1);
        }
    }

    /// <summary>ADR-082 (AIP SCEL 2.1): 17L y 17R son paralelas; la demanda abre y cierra la segunda pista con histéresis.</summary>
    [Fact]
    public void Parallel_arrivals_at_scel_by_demand()
    {
        Assert.Equal("17R", ParallelRunways.PartnerOf(Scel.Value, "17L"));
        Assert.Equal("35L", ParallelRunways.PartnerOf(Scel.Value, "35R"));
        var parallel = false;
        Assert.Equal(["17L"], ParallelRunways.LandingSet(Scel.Value, ["17L"], 2, ref parallel));
        Assert.Equal(["17L", "17R"], ParallelRunways.LandingSet(Scel.Value, ["17L"], 4, ref parallel));
        Assert.Equal(["17L", "17R"], ParallelRunways.LandingSet(Scel.Value, ["17L"], 2, ref parallel)); // histéresis
        Assert.Equal(["17L"], ParallelRunways.LandingSet(Scel.Value, ["17L"], 1, ref parallel));
        // Solo 2 llegadas, pero a 3 NM una de otra: la secuencia viene comprimida y se abre la paralela.
        Assert.True(ParallelRunways.Compressed([30, 27]));
        Assert.False(ParallelRunways.Compressed([30, 15]));
        // Por tiempo estimado al umbral (ADR-131): menos de 110 s entre dos aterrizajes es demasiado junto.
        Assert.True(ParallelRunways.CompressedEta([600, 520, 900]));
        Assert.False(ParallelRunways.CompressedEta([600, 300, 900]));
        Assert.False(ParallelRunways.CompressedEta([400]));
        Assert.Equal(["17L", "17R"], ParallelRunways.LandingSet(Scel.Value, ["17L"], 2, ref parallel, compressed: true));
    }

    /// <summary>ADR-082: un IA que iba a la 17R recibe en vuelo la llegada a la 17L, sigue sin saltos y aterriza en la 17L.</summary>
    [Fact]
    public void An_arrival_is_rerouted_in_flight_to_another_runway_and_lands_there()
    {
        var l17R = FlightPlanner.LandingFor(Scel.Value, Graph.Value, "17R", PerformanceCategory.MediumJet)!;
        var (path, _, _) = FlightPlanner.Arrival(Scel.Value, l17R, North);
        var a = new AirborneAgent("LAN205", "LAN", "A320", "SCDA", "SCEL", null, PerformanceCategory.MediumJet, path, North,
            25_000, GeoMath.InitialBearingDeg(North, Scel.Value.Reference), 420, 0, 35_000, l17R) { LandingCleared = true, ControlledArrival = true };
        for (var t = 0.0; t < 300; t += 0.1)
            a.Step(0.1);
        var l17L = FlightPlanner.LandingFor(Scel.Value, Graph.Value, "17L", PerformanceCategory.MediumJet)!;
        var (newPath, _, _) = FlightPlanner.Arrival(Scel.Value, l17L, a.Position, a.HeadingDeg);
        Assert.True(a.Reroute(newPath, l17L));
        a.LandingCleared = true;
        var last = a.Position;
        var maxStepM = 0.0;
        for (var t = 0.0; t < 3 * 3600 && a.Phase != FlightPhase.Landed; t += 0.1)
        {
            a.Step(0.1);
            maxStepM = Math.Max(maxStepM, GeoMath.DistanceM(last, a.Position));
            last = a.Position;
        }
        Assert.Equal(FlightPhase.Landed, a.Phase);
        Assert.Equal("17L", a.Landing!.Ident);
        Assert.True(maxStepM < 30, $"salto de {maxStepM:0} m en 0,1 s");
    }

    /// <summary>
    /// ADR-085 (prueba de Marco SCEL→SCIE): un vuelo de paso que va al aeropuerto que quedó activo se toma como llegada
    /// controlada (pista, puesto, nivel retenido) y aterriza; uno que se libera ya no está controlado.
    /// </summary>
    [Fact]
    public void A_pass_through_flight_is_adopted_as_controlled_arrival_and_lands()
    {
        var l17L = FlightPlanner.LandingFor(Scel.Value, Graph.Value, "17L", PerformanceCategory.MediumJet)!;
        var (path, _, _) = FlightPlanner.Arrival(Scel.Value, l17L, North);
        var a = new AirborneAgent("JAT691", "JAT", "A21N", "SCSE", "SCEL", null, PerformanceCategory.MediumJet, path, North,
            25_000, GeoMath.InitialBearingDeg(North, Scel.Value.Reference), 420, 0, 25_000, null);
        Assert.False(a.ControlledArrival);
        for (var t = 0.0; t < 120; t += 0.1)
            a.Step(0.1);
        var (newPath, _, _) = FlightPlanner.Arrival(Scel.Value, l17L, a.Position, a.HeadingDeg);
        Assert.True(a.Adopt(newPath, l17L, stand: 7));
        Assert.True(a.ControlledArrival);
        Assert.Equal(7, a.StandIndex);
        Assert.False(double.IsNaN(a.ClearedAltitudeFt));
        Assert.False(a.Adopt(newPath, l17L, stand: 8)); // una sola vez
        a.ClearedAltitudeFt = double.NaN;
        a.LandingCleared = true;
        for (var t = 0.0; t < 3 * 3600 && a.Phase is not (FlightPhase.Landed or FlightPhase.Finished); t += 0.1)
            a.Step(0.1);
        Assert.Equal(FlightPhase.Landed, a.Phase);

        var b = new AirborneAgent("SKU1628", "SKU", "A21N", "SCTE", "SCEL", null, PerformanceCategory.MediumJet, path, North,
            25_000, 180, 420, 0, 35_000, l17L) { ControlledArrival = true, StandIndex = 3 };
        b.Release();
        Assert.False(b.ControlledArrival);
        Assert.Equal(-1, b.StandIndex);
    }

    /// <summary>
    /// ADR-088: un vuelo de paso que ya va por su llegada a la pista en uso, a menos de 12 NM, al activarse su aeropuerto se
    /// adopta sin cambiar su ruta (una ruta nueva desde ahí daba una vuelta de 35 NM) y aterriza; antes terminaba a 3 NM y
    /// desaparecía.
    /// </summary>
    [Fact]
    public void A_flight_on_final_is_adopted_straight_in_and_lands()
    {
        var l17L = FlightPlanner.LandingFor(Scel.Value, Graph.Value, "17L", PerformanceCategory.MediumJet)!;
        var (path, _, _) = FlightPlanner.Arrival(Scel.Value, l17L, North);
        var a = new AirborneAgent("LAN301", "LAN", "A320", "SCFA", "SCEL", null, PerformanceCategory.MediumJet, path, North,
            25_000, 180, 420, 0, 35_000, l17L);
        for (var t = 0.0; t < 3 * 3600 && a.RemainingNm > 8; t += 0.1)
            a.Step(0.1);
        Assert.InRange(a.RemainingNm, 7, 8);
        var other = l17L with { ExitAlongM = l17L.ExitAlongM }; // la misma pista, leída del aeropuerto activo
        Assert.False(a.AdoptOnFinal(FlightPlanner.LandingFor(Scel.Value, Graph.Value, "35R", PerformanceCategory.MediumJet)!, 4));
        Assert.True(a.AdoptOnFinal(other, stand: 4));
        Assert.True(a.ControlledArrival);
        Assert.Equal(4, a.StandIndex);
        a.LandingCleared = true;
        var maxTurn = 0.0;
        for (var t = 0.0; t < 900 && a.Phase is not (FlightPhase.Landed or FlightPhase.Finished); t += 0.1)
        {
            a.Step(0.1);
            if (a.Phase is not (FlightPhase.Rollout or FlightPhase.Landed))
                maxTurn = Math.Max(maxTurn, Math.Abs(GeoMath.AngleDiffDeg(a.HeadingDeg, l17L.HeadingDeg)));
        }
        Assert.Equal(FlightPhase.Landed, a.Phase);
        Assert.True(maxTurn < 20, $"giró {maxTurn:0}° fuera del eje");
    }

    /// <summary>
    /// ADR-187 (reporte del formulario, EGLL 27R): una llegada en final que se libera porque su aeropuerto deja de ser el
    /// activo termina el aterrizaje y queda en la pista; antes, a 3 NM se daba por terminada y subía a 3000 ft ("touch and go").
    /// </summary>
    [Fact]
    public void A_released_arrival_on_final_lands_instead_of_climbing_away()
    {
        var l17L = FlightPlanner.LandingFor(Scel.Value, Graph.Value, "17L", PerformanceCategory.MediumJet)!;
        var (path, _, _) = FlightPlanner.Arrival(Scel.Value, l17L, North);
        var a = new AirborneAgent("LAN301", "LAN", "A320", "SCFA", "SCEL", null, PerformanceCategory.MediumJet, path, North,
            25_000, 180, 420, 0, 35_000, l17L) { ControlledArrival = true, StandIndex = 4 };
        for (var t = 0.0; t < 3 * 3600 && a.RemainingNm > 6; t += 0.1)
            a.Step(0.1);
        Assert.Equal(FlightPhase.Final, a.Phase);
        a.Release();
        Assert.True(a.LandsWithoutAtc);
        var lowest = a.AltitudeFt;
        var climbedAfterLow = 0.0;
        for (var t = 0.0; t < 900 && a.Phase != FlightPhase.Finished; t += 0.1)
        {
            a.Step(0.1);
            lowest = Math.Min(lowest, a.AltitudeFt);
            climbedAfterLow = Math.Max(climbedAfterLow, a.AltitudeFt - lowest);
        }
        Assert.Equal(FlightPhase.Finished, a.Phase);
        Assert.True(climbedAfterLow < 50, $"subió {climbedAfterLow:0} ft después de bajar");
        // Detenida en la salida: no se mueve más.
        var at = a.Position;
        for (var t = 0.0; t < 60; t += 0.1)
            a.Step(0.1);
        Assert.True(GeoMath.DistanceM(at, a.Position) < 1);
    }

    /// <summary>
    /// ADR-187: un vuelo que nunca fue controlado (su destino no es el aeropuerto activo: el piloto en otro aeropuerto de Londres)
    /// también aterriza en su pista en vez de subir recto a 3000 ft a 3 NM del final.
    /// </summary>
    [Fact]
    public void A_flight_to_another_airport_lands_there_instead_of_climbing_away()
    {
        var l17L = FlightPlanner.LandingFor(Scel.Value, Graph.Value, "17L", PerformanceCategory.MediumJet)!;
        var (path, _, _) = FlightPlanner.Arrival(Scel.Value, l17L, North);
        var a = new AirborneAgent("LAN302", "LAN", "A320", "SCFA", "SCEL", null, PerformanceCategory.MediumJet, path, North,
            25_000, 180, 420, 0, 35_000, l17L);
        Assert.False(a.ControlledArrival);
        a.LandWithoutAtc();
        var lowest = a.AltitudeFt;
        var climbed = 0.0;
        for (var t = 0.0; t < 3 * 3600 && a.Phase != FlightPhase.Finished; t += 0.1)
        {
            a.Step(0.1);
            lowest = Math.Min(lowest, a.AltitudeFt);
            if (a.RemainingNm < 5)
                climbed = Math.Max(climbed, a.AltitudeFt - lowest);
        }
        Assert.Equal(FlightPhase.Finished, a.Phase);
        Assert.True(climbed < 50, $"subió {climbed:0} ft cerca de la pista");
        Assert.True(a.AltitudeFt < l17L.ElevationFt + 200, $"terminó a {a.AltitudeFt:0} ft");
    }

    /// <summary>
    /// 0.9.8 (SCIE, log de Marco): un vuelo creado cuando su destino no era el activo (marcado para aterrizar sin ATC) y adoptado
    /// después, cuando el piloto llegó a ese aeropuerto, termina como llegada controlada (rueda a su puesto): antes desaparecía
    /// al aterrizar.
    /// </summary>
    [Fact]
    public void An_adopted_flight_no_longer_lands_without_atc()
    {
        var l17L = FlightPlanner.LandingFor(Scel.Value, Graph.Value, "17L", PerformanceCategory.MediumJet)!;
        var (path, _, _) = FlightPlanner.Arrival(Scel.Value, l17L, North);
        var a = new AirborneAgent("LAN302", "LAN", "A320", "SCFA", "SCEL", null, PerformanceCategory.MediumJet, path, North,
            25_000, 180, 420, 0, 35_000, l17L);
        a.LandWithoutAtc();
        Assert.True(a.LandsWithoutAtc);
        for (var t = 0.0; t < 3 * 3600 && a.RemainingNm > 8; t += 0.1)
            a.Step(0.1);
        Assert.True(a.AdoptOnFinal(l17L, stand: 4));
        Assert.False(a.LandsWithoutAtc);
        // Aterriza como llegada controlada: queda en Landed (el motor arma el rodaje), no Finished (se quitaba).
        a.LandingCleared = true;
        for (var t = 0.0; t < 3600 && a.Phase is not (FlightPhase.Landed or FlightPhase.Finished); t += 0.1)
            a.Step(0.1);
        Assert.Equal(FlightPhase.Landed, a.Phase);
    }

    /// <summary>
    /// ADR-187 (idea de Marco): con el piloto mirando a 5 NM de la pista, un vuelo a otro aeropuerto (no el activo) aterriza y
    /// desaparece al tomar la salida, aunque esté a la vista; ya no sube a 3000 ft ni se acumula detenido en la salida.
    /// </summary>
    [Fact]
    public void A_flight_to_another_airport_lands_and_vanishes_at_the_exit_even_in_view()
    {
        var l17L = FlightPlanner.LandingFor(Scel.Value, Graph.Value, "17L", PerformanceCategory.MediumJet)!;
        var (path, _, _) = FlightPlanner.Arrival(Scel.Value, l17L, North);
        var near = GeoMath.Destination(l17L.Threshold, 90, 5 * UnitConversions.MetersPerNauticalMile);
        var bridge = new Core.Simulation.FakeSimBridge(new Core.Simulation.UserAircraftState(near, 1500, 1500, 0, 0, 0, 0, true, 0, 2000));
        bridge.Start();
        var engine = new TrafficEngine(bridge, _ => { }) { ActiveAirportIcao = "SCIE" };
        var f = new AirborneAgent("LAN303", "LAN", "A320", "SCFA", "SCEL", null, PerformanceCategory.MediumJet, path, North,
            25_000, 180, 420, 0, 35_000, l17L);
        engine.AddFlight(f);
        var finished = false;
        engine.FlightFinished += _ => finished = true;
        var lowest = double.MaxValue;
        var climbed = 0.0;
        for (var t = 0.0; t < 3 * 3600 && !finished; t += 0.5)
        {
            engine.OnFrame(new Core.Simulation.FrameInfo(0.5, 1, false));
            lowest = Math.Min(lowest, f.AltitudeFt);
            if (f.RemainingNm < 5)
                climbed = Math.Max(climbed, f.AltitudeFt - lowest);
        }
        Assert.True(finished, $"sigue en {f.Phase} a {f.AltitudeFt:0} ft");
        Assert.True(f.LandsWithoutAtc);
        Assert.True(climbed < 50, $"subió {climbed:0} ft cerca de la pista");
        Assert.DoesNotContain(f, engine.AirborneNow());
    }

    /// <summary>
    /// ADR-190 (EGLL 27R: motores y al aire sin una línea en el log): el motor y al aire que decide el avión deja su causa con la
    /// altura de las ruedas, dónde estaba y la elevación de la pista que usó.
    /// </summary>
    [Fact]
    public void A_go_around_on_its_own_leaves_its_cause()
    {
        var l17L = FlightPlanner.LandingFor(Scel.Value, Graph.Value, "17L", PerformanceCategory.MediumJet)!;
        var start = GeoMath.Destination(l17L.Threshold, l17L.HeadingDeg + 180, 6 * UnitConversions.MetersPerNauticalMile);
        var (path, _, _) = FlightPlanner.Arrival(Scel.Value, l17L, start, l17L.HeadingDeg);
        var a = new AirborneAgent("LAN305", "LAN", "A320", "SCFA", "SCEL", null, PerformanceCategory.MediumJet, path, start,
            l17L.ElevationFt + 2000, l17L.HeadingDeg, 250, 0, 12_000, l17L) { ControlledArrival = true, LandingCleared = true };
        for (var t = 0.0; t < 900 && a.RemainingNm > 1; t += 0.1)
            a.Step(0.1);
        Assert.Equal(FlightPhase.Final, a.Phase);
        a.LearnedRunwayFt = l17L.ElevationFt - 40; // el simulador midió la pista más abajo que los datos
        a.GoAroundSelf("aterrizaje largo");
        var log = a.TakeGoAroundLog();
        Assert.True(log is not null, $"{a.Phase}, {a.AltitudeFt:0} ft, {a.RemainingNm:0.0} NM, motor y al aire {a.GoArounds} ({a.LastGoAroundReason})");
        Assert.Contains("ruedas a", log);
        Assert.Contains("17L", log);
        Assert.Contains($"simulador {l17L.ElevationFt - 40:0}", log);
        Assert.Contains("aterrizaje largo", log);
        Assert.Null(a.TakeGoAroundLog()); // una sola vez
    }

    /// <summary>
    /// ADR-191 (EGLL 27R: 15 motores y al aire por aterrizaje largo, todos con las ruedas a 1–4 ft a ~720 m del umbral): si el
    /// simulador sigue diciendo que está a pocos pies del suelo durante la enderezada, el avión igual aterriza.
    /// </summary>
    [Fact]
    public void A_flare_over_a_sloped_runway_still_touches_down()
    {
        var l17L = FlightPlanner.LandingFor(Scel.Value, Graph.Value, "17L", PerformanceCategory.MediumJet)!;
        var start = GeoMath.Destination(l17L.Threshold, l17L.HeadingDeg + 180, 6 * UnitConversions.MetersPerNauticalMile);
        var (path, _, _) = FlightPlanner.Arrival(Scel.Value, l17L, start, l17L.HeadingDeg);
        var a = new AirborneAgent("LAN306", "LAN", "A320", "SCFA", "SCEL", null, PerformanceCategory.MediumJet, path, start,
            l17L.ElevationFt + 2000, l17L.HeadingDeg, 180, 0, 12_000, l17L) { ControlledArrival = true, LandingCleared = true };
        for (var t = 0.0; t < 900 && a.Phase is not (FlightPhase.Rollout or FlightPhase.Landed or FlightPhase.GoAround); t += 0.1)
        {
            a.Step(0.1);
            // El simulador: siempre 3 ft sobre el suelo en la enderezada (pista con pendiente, la muestra persigue al avión).
            if (a.Phase == FlightPhase.Flare)
                a.OnAltitudeSample(a.AltitudeFt, 3 + 12);
        }
        Assert.True(a.Phase is FlightPhase.Rollout or FlightPhase.Landed, $"{a.Phase}: {a.LastGoAroundReason}");
    }

    /// <summary>ADR-193: un vuelo a otro aeropuerto que no puede aterrizar bien (muy alto) termina, no da vueltas.</summary>
    [Fact]
    public void A_flight_to_another_airport_that_cannot_land_finishes_instead_of_going_around()
    {
        var l17L = FlightPlanner.LandingFor(Scel.Value, Graph.Value, "17L", PerformanceCategory.MediumJet)!;
        var (path, _, _) = FlightPlanner.Arrival(Scel.Value, l17L, North);
        var a = new AirborneAgent("LAN307", "LAN", "A320", "SCFA", "SCEL", null, PerformanceCategory.MediumJet, path, North,
            25_000, 180, 420, 0, 35_000, l17L);
        a.LandWithoutAtc();
        a.GoAroundSelf("no estabilizado");
        Assert.Equal(FlightPhase.Finished, a.Phase);
        Assert.Equal(0, a.GoArounds);
    }

    /// <summary>ADR-187: la regla de retiro. A la vista, un vuelo terminado sigue (no desaparece), salvo el que aterrizó en otro aeropuerto.</summary>
    [Fact]
    public void A_landed_flight_to_another_airport_is_removed_even_in_view()
    {
        var l17L = FlightPlanner.LandingFor(Scel.Value, Graph.Value, "17L", PerformanceCategory.MediumJet)!;
        var (path, _, _) = FlightPlanner.Arrival(Scel.Value, l17L, North);
        AirborneAgent Make(bool landsThere)
        {
            var f = new AirborneAgent("LAN304", "LAN", "A320", "SCFA", "SCEL", null, PerformanceCategory.MediumJet, path, North,
                25_000, 180, 420, 0, 35_000, l17L) { ObjectId = 7 }; // inyectado
            if (landsThere)
                f.LandWithoutAtc();
            f.MarkFinished();
            return f;
        }
        var inView = 5 * UnitConversions.MetersPerNauticalMile;
        Assert.False(TrafficEngine.RemoveWhenFinished(Make(landsThere: false), inView)); // como antes: no desaparece a la vista
        Assert.True(TrafficEngine.RemoveWhenFinished(Make(landsThere: true), inView));
        Assert.True(TrafficEngine.RemoveWhenFinished(Make(landsThere: false), 30 * UnitConversions.MetersPerNauticalMile));
    }

    /// <summary>
    /// ADR-089 (pedido de Marco): con el piloto en ruta en la frecuencia del Centro, un IA en crucero cerca hace su primer
    /// contacto ahí y el Centro le responde, como en el ATC del simulador; en el descenso, el Centro lo autoriza.
    /// </summary>
    /// <summary>
    /// ADR-097: cuando la pista de llegada cambia (viento, paralelas), Approach se lo dice a la llegada IA ("expect ILS
    /// approach runway 17R") y la IA colaciona. Sin cambio de pista no se dice nada.
    /// </summary>
    [Fact]
    public void Approach_tells_an_ai_arrival_its_new_runway_and_it_reads_back()
    {
        var l17L = FlightPlanner.LandingFor(Scel.Value, Graph.Value, "17L", PerformanceCategory.MediumJet)!;
        var l17R = FlightPlanner.LandingFor(Scel.Value, Graph.Value, "17R", PerformanceCategory.MediumJet)!;
        var (path, _, _) = FlightPlanner.Arrival(Scel.Value, l17L, North);
        var bridge = new Core.Simulation.FakeSimBridge(default);
        bridge.Start();
        var engine = new TrafficEngine(bridge, _ => { });
        engine.Radio.Frequencies = new Core.Atc.RadioFrequencies(121_900, 118_100, 120_400); // TEST DATA
        var f = new AirborneAgent("LAN501", "LAN", "A320", "SCDA", "SCEL", null, PerformanceCategory.MediumJet, path, North,
            12_000, 180, 250, 0, 12_000, l17L) { ControlledArrival = true }; // en crucero: se le puede cambiar la ruta
        engine.AddFlight(f);
        var (newPath, _, _) = FlightPlanner.Arrival(Scel.Value, l17R, f.Position, f.HeadingDeg);
        engine.RequestReroute(f, newPath, l17R);
        var lines = new List<Core.Atc.RadioLine>();
        for (var t = 0.0; t < 60 && !lines.Any(l => l.Kind == Core.Atc.RadioLineKind.ReadbackExpectApproach); t += 1.0 / 10)
        {
            engine.OnFrame(new Core.Simulation.FrameInfo(0.1, 1, false));
            while (engine.Radio.Lines.TryDequeue(out var line))
                lines.Add(line);
        }

        Assert.Equal("17R", f.Landing!.Ident);
        var expect = Assert.Single(lines, l => l.Kind == Core.Atc.RadioLineKind.ExpectApproach);
        Assert.Equal("17R", expect.Runway);
        Assert.False(string.IsNullOrEmpty(expect.Detail));
        Assert.Contains(lines, l => l.Kind == Core.Atc.RadioLineKind.ReadbackExpectApproach && l.Callsign == "LAN501");
    }

    [Fact]
    public void Cruise_traffic_near_the_pilot_talks_to_his_center()
    {
        var l17L = FlightPlanner.LandingFor(Scel.Value, Graph.Value, "17L", PerformanceCategory.MediumJet)!;
        var (path, _, _) = FlightPlanner.Arrival(Scel.Value, l17L, North);
        var bridge = new Core.Simulation.FakeSimBridge(new Core.Simulation.UserAircraftState(GeoMath.Destination(North, 90, 20 * UnitConversions.MetersPerNauticalMile),
            35_000, 35_000, 180, 280, 450, 0, false, 126_300, 2000));
        bridge.Start();
        var engine = new TrafficEngine(bridge, _ => { });
        engine.Radio.Frequencies = new Core.Atc.RadioFrequencies(121_900, 118_100, 120_400); // TEST DATA
        engine.Radio.EnrouteKhz = 126_300; // TEST DATA: el Centro del piloto
        bridge.Emit();
        var f = new AirborneAgent("LAN501", "LAN", "A320", "SCDA", "SCEL", null, PerformanceCategory.MediumJet, path, North,
            34_000, 180, 450, 0, 34_000, l17L);
        engine.AddFlight(f);
        var lines = new List<Core.Atc.RadioLine>();
        for (var t = 0.0; t < 900 && !lines.Any(l => l.Kind == Core.Atc.RadioLineKind.ReadbackDescend); t += 1.0 / 10)
        {
            bridge.RaiseFrame(new Core.Simulation.FrameInfo(0.1, 1, false));
            engine.OnFrame(new Core.Simulation.FrameInfo(0.1, 1, false));
            while (engine.Radio.Lines.TryDequeue(out var line))
                lines.Add(line);
        }
        Assert.Contains(lines, l => l.Kind == Core.Atc.RadioLineKind.EnrouteCheckIn && l.Khz == 126_300 && l.Callsign == "LAN501");
        Assert.Contains(lines, l => l.Kind == Core.Atc.RadioLineKind.EnrouteIdentified && l.FromAtc);
        Assert.True(lines.FindIndex(l => l.Kind == Core.Atc.RadioLineKind.EnrouteCheckIn) < lines.FindIndex(l => l.Kind == Core.Atc.RadioLineKind.EnrouteIdentified));
    }

    /// <summary>
    /// ADR-090 (prueba de Marco: 4 motor y al aire en SCEL en 20 min): la separación en final cubre lo que el de adelante
    /// ocupa la pista. Con una salida lejos (3000 m) hacen falta más de 4 NM; con una cerca, alcanzan los 4 de siempre.
    /// </summary>
    [Fact]
    public void Final_spacing_covers_the_runway_occupancy_of_the_leader()
    {
        var l17L = FlightPlanner.LandingFor(Scel.Value, Graph.Value, "17L", PerformanceCategory.MediumJet)!;
        var (path, _, _) = FlightPlanner.Arrival(Scel.Value, l17L, North);
        AirborneAgent Make(double exitM) => new("LAN1", "LAN", "A320", "SCFA", "SCEL", null, PerformanceCategory.MediumJet, path, North,
            10_000, 180, 250, 0, 35_000, l17L with { ExitAlongM = exitM });
        var far = ArrivalSequencer.RotSpacingNm(Make(3000), ArrivalSequencer.RotS(Make(3000)));
        var near = ArrivalSequencer.RotSpacingNm(Make(1500), ArrivalSequencer.RotS(Make(1500)));
        Assert.True(far > ArrivalSequencer.BaseSpacingNm, $"{far:0.0} NM");
        Assert.InRange(far, 4.3, 6.5); // ADR-120: ocupación con la velocidad real de la salida
        Assert.True(near < far);
    }

    /// <summary>
    /// ADR-095 (pista mixta): con la autorización condicional la salida se alinea mientras la llegada frena, así que el hueco
    /// entre dos llegadas para meter una salida es de unas 7 NM (antes ~9, y en Manchester no salía nadie). Y el tiempo al
    /// umbral cuenta que lejos va más rápido: 24 NM a 230 kt no tardan lo mismo que 24 NM a la velocidad de final.
    /// </summary>
    [Fact]
    public void Departure_gap_on_a_mixed_runway_is_about_seven_miles_and_eta_counts_the_slowdown()
    {
        var l17L = FlightPlanner.LandingFor(Scel.Value, Graph.Value, "17L", PerformanceCategory.MediumJet)!;
        var (path, _, _) = FlightPlanner.Arrival(Scel.Value, l17L, North);
        var a = new AirborneAgent("LAN1", "LAN", "A320", "SCFA", "SCEL", null, PerformanceCategory.MediumJet, path, North,
            10_000, 180, 230, 0, 35_000, l17L with { ExitAlongM = 1600 });

        Assert.InRange(ArrivalSequencer.DepartureGapNm(a, ArrivalSequencer.RotS(a)), 6, 8);
        var eta = ArrivalSequencer.EtaS(a);
        var atFinalSpeed = a.RemainingNm / 140 * 3600;
        Assert.True(eta < atFinalSpeed, $"{eta:0} s contra {atFinalSpeed:0} s a 140 kt");
        Assert.True(eta > a.RemainingNm / 250 * 3600, $"{eta:0} s");
    }

    /// <summary>ADR-085: un vuelo terminado que sigue a la vista no queda congelado: sigue recto y sube.</summary>
    [Fact]
    public void A_finished_flight_keeps_moving_instead_of_freezing()
    {
        var l17L = FlightPlanner.LandingFor(Scel.Value, Graph.Value, "17L", PerformanceCategory.MediumJet)!;
        var (path, _, _) = FlightPlanner.Arrival(Scel.Value, l17L, North);
        var a = new AirborneAgent("JAT691", "JAT", "A21N", "SCSE", "SCIE", null, PerformanceCategory.MediumJet, path, North,
            1_000, 200, 150, 0, 35_000, null);
        a.MarkFinished();
        var start = a.Position;
        for (var t = 0.0; t < 60; t += 0.1)
            a.Step(0.1);
        Assert.True(GeoMath.DistanceM(start, a.Position) > 3000);
        Assert.True(a.AltitudeFt > 1_000);
    }

    // Vuelo de Marco a KEWR (2026-11-15): dos llegadas por la misma ruta a FL350 quedaron a 0,3 NM una de otra hasta la
    // secuencia de llegadas. Con la separación en ruta, el de atrás se queda atrás.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Two_flights_to_the_same_destination_on_the_same_route_get_in_trail_spacing(bool spaced)
    {
        var l = FlightPlanner.LandingFor(Scel.Value, Graph.Value, "17R", PerformanceCategory.MediumJet)!;
        var (path, _, _) = FlightPlanner.Arrival(Scel.Value, l, North);
        var heading = GeoMath.InitialBearingDeg(North, Scel.Value.Reference);
        var behind = GeoMath.Destination(North, GeoMath.NormalizeDeg(heading + 180), 0.5 * Nm);
        AirborneAgent Make(string cs, GeoPoint at) =>
            new(cs, "LAN", "A320", "SCDA", "SCEL", null, PerformanceCategory.MediumJet, path, at, 35_000, heading, 450, 0, 35_000, l);
        var lead = Make("LAN1", North);
        var follow = Make("LAN2", behind);
        var air = new List<AirborneAgent> { lead, follow };
        for (var i = 0; i < 20 * 60 * 10 && lead.Phase is FlightPhase.Cruise or FlightPhase.Descent; i++)
        {
            lead.Step(0.1);
            follow.Step(0.1);
            if (spaced && i % 20 == 0)
                EnrouteSpacing.Update(air);
        }
        var gap = follow.RemainingNm - lead.RemainingNm;
        if (spaced)
            Assert.True(gap >= EnrouteSpacing.TrailNm - 1, $"{gap:0.0} NM");
        else
            Assert.True(gap < 2, $"{gap:0.0} NM");
    }
}
