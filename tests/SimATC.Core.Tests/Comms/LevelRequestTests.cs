using SimATC.Core.Airports;
using SimATC.Core.Atc;
using SimATC.Core.Comms;
using SimATC.Core.Geo;
using SimATC.Core.Plan;
using SimATC.Core.Taxi;

namespace SimATC.Core.Tests.Comms;

/// <summary>
/// ADR-231 (reporte de un usuario, 2026-12-19): bajando, pedir un nivel más bajo recibía "autorizado a ascender". Pasaba con
/// "solicito nivel X" por debajo de FL150 y cuando X estaba a menos de 300 ft.
/// </summary>
public class LevelRequestTests
{
    private static readonly string DataDir = Path.Combine(AppContext.BaseDirectory, "Data");

    private static (PilotSession Session, AtcStation Station) At(PilotPhase phase, double altitudeFt, double clearedFt, AtcLanguage language)
    {
        // TEST DATA: SCEL → SCIE a mitad de camino.
        var scel = SimAirports.Load("SCEL.json");
        var scie = SimAirports.Load("SCIE.json");
        var atc = AirportAtcData.Load(AirportAtcData.PathFor(DataDir, "SCEL"));
        var plan = new FlightPlan(PlanSource.SimBrief, "LAN205", "A20N", new PlanAirport("SCEL", Position: scel.Reference, PlannedRunway: "17R"),
            new PlanAirport("SCIE", Position: scie.Reference, PlannedRunway: "02"), 35000, "GELU5B GELUS UQ809 ARUNI", []);
        var arrival = ArrivalInfo.Create(scie, new AtcStations(scie, null), TaxiGraph.Build(scie), null, "02", null);
        var center = new AtcStation(AtcRole.Center, "Santiago Centro", 128_100); // TEST DATA
        var ctx = new DepartureContext(plan, scel, atc, new AtcStations(scel, atc), TaxiGraph.Build(scel),
            Phraseology.Load(Phraseology.PathFor(DataDir, language), new Random(3)), () => ["17R"], () => 'A',
            () => GeoMath.Intermediate(scel.Reference, scie.Reference, 0.5), () => ReadbackStrictness.Realistic,
            OnGround: () => false, HeadingDeg: () => 200, AltitudeFt: () => altitudeFt, GroundSpeedKt: () => 400,
            Arrival: () => arrival, QnhHpa: () => 1015, CenterAt: _ => center);
        var s = new PilotSession(ctx, new Random(5));
        s.Resume(new FlightSnapshot(plan, phase, null, true, center, DateTime.UtcNow)
        {
            ClearedFt = clearedFt, CruiseCleared = true, DescentGiven = true, ApproachExpected = true,
        }, atStand: false);
        // Primer contacto tras retomar, y colación de lo que le den.
        for (var i = 0; i < 4 && (s.AwaitingCheckIn || s.AwaitingReadback); i++)
            s.OnPilotMessage(s.Suggestions()[0].Text, s.ExpectedStation!.Khz, i);
        Assert.False(s.AwaitingCheckIn || s.AwaitingReadback);
        return (s, s.ExpectedStation!);
    }

    [Theory]
    [InlineData("solicito nivel 100", 20_000, "100")]
    [InlineData("solicito nivel de vuelo 120", 24_000, "120")]
    [InlineData("solicito nivel 200", 24_000, "200")]
    [InlineData("solicito nivel 200", 20_200, "200")]
    [InlineData("solicito descenso a nivel 100", 20_000, "100")]
    [InlineData("solicito descender a nivel 100", 20_000, "100")]
    [InlineData("solicitamos nivel 100", 20_000, "100")]
    [InlineData("solicito bajar a nivel 100", 20_000, "100")]
    public void A_lower_level_is_a_descent(string ask, double altitudeFt, string level)
    {
        var (s, st) = At(PilotPhase.EnRoute, altitudeFt, altitudeFt - 100, AtcLanguage.Spanish);
        var reply = s.OnPilotMessage($"{st.Callsign}, {s.Callsign}, {ask}", st.Khz, 100);
        var said = string.Join(" | ", reply.Select(x => x.Text));
        Assert.True(said.Contains("descienda", StringComparison.OrdinalIgnoreCase) && said.Contains(level, StringComparison.Ordinal), $"{ask}: {said}");
        Assert.DoesNotContain("ascienda", said.Replace("descienda", "", StringComparison.OrdinalIgnoreCase), StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("request flight level 100")]
    [InlineData("request lower flight level 100")]
    public void In_english_too(string ask)
    {
        var (s, st) = At(PilotPhase.EnRoute, 20_000, 19_900, AtcLanguage.English);
        var said = string.Join(" | ", s.OnPilotMessage($"{st.Callsign}, {s.Callsign}, {ask}", st.Khz, 100).Select(x => x.Text));
        Assert.True(said.Contains("descend", StringComparison.OrdinalIgnoreCase) && !said.Contains("climb", StringComparison.OrdinalIgnoreCase), said);
    }

    [Fact]
    public void With_approach_too()
    {
        var (s, st) = At(PilotPhase.Arrival, 14_000, 13_900, AtcLanguage.Spanish);
        var said = string.Join(" | ", s.OnPilotMessage($"{st.Callsign}, {s.Callsign}, solicito nivel 100", st.Khz, 100).Select(x => x.Text));
        Assert.True(said.Contains("descienda", StringComparison.OrdinalIgnoreCase), said);
    }

    [Fact]
    public void A_higher_level_is_still_a_climb()
    {
        var (s, st) = At(PilotPhase.EnRoute, 20_000, 19_900, AtcLanguage.Spanish);
        var said = string.Join(" | ", s.OnPilotMessage($"{st.Callsign}, {s.Callsign}, solicito nivel 240", st.Khz, 100).Select(x => x.Text));
        Assert.True(said.Contains("ascienda", StringComparison.OrdinalIgnoreCase) && said.Contains("240", StringComparison.Ordinal), said);
    }
}
