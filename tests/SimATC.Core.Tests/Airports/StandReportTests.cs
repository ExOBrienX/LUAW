using SimATC.Core.Airports;

namespace SimATC.Core.Tests.Airports;

/// <summary>ADR-190: el log dice qué datos de los puestos dio el simulador y cuáles faltan.</summary>
public class StandReportTests
{
    [Fact]
    public void The_log_says_what_the_simulator_gave_for_the_stands()
    {
        var scel = SimAirports.Load("SCEL.json");
        var lines = StandReport.Lines(scel);
        Assert.Contains(lines, l => l.Contains($"{scel.Parkings.Count} puestos del simulador") && l.Contains("Tipos:") && l.Contains("Nombres:"));
        Assert.Contains(lines, l => l.Contains("radio de los puestos") && l.Contains("con aerolíneas asignadas"));
        // SCEL tiene plataformas de carga: no avisa que falten.
        Assert.DoesNotContain(lines, l => l.Contains("sin plataformas de carga"));
    }

    [Fact]
    public void Stands_named_parking_that_are_gates_by_type_are_explained()
    {
        // TEST DATA: dos puertas llamadas "Parking" (como en EGLL), sin aerolíneas ni plataformas de carga.
        var gate = new Parking(ParkingType.GateHeavy, ParkingName.Parking, ParkingName.None, 547, new(51.47, -0.45), 90, 36, ["BAW"]);
        var ramp = gate with { Type = ParkingType.RampGaLarge, Number = 12, RadiusM = 20, Airlines = [] };
        var airport = SimAirports.Load("SCEL.json") with { Icao = "TEST", Parkings = [gate, ramp] };
        var lines = StandReport.Lines(airport);
        Assert.Contains(lines, l => l.Contains("ningún puesto se llama \"Gate\"") && l.Contains("1 son puertas"));
        Assert.Contains(lines, l => l.Contains("sin plataformas de carga"));
        Assert.Equal("GateHeavy, radio 36 m, aerolíneas BAW", StandReport.Of(gate));
    }
}
