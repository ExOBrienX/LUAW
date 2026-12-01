using SimATC.Core.Geo;
using SimATC.Core.World;

namespace SimATC.Core.Tests.World;

/// <summary>ADR-188 (reporte del formulario): aerolíneas que ya no vuelan (Compass, Virgin America) fuera del tráfico.</summary>
public class DefunctAirlinesTests
{
    private static readonly string DataDir = Path.Combine(AppContext.BaseDirectory, "Data");

    [Fact]
    public void Routes_of_defunct_airlines_are_never_loaded()
    {
        const string text = "Callsign,AirportCodes\nVRD100,KSFO-KLAX\nAAL200,KSFO-KLAX\nCPZ300,KLAX-KSFO\n";
        var defunct = DefunctAirlines.Parse(["ICAO,Name,Ended,Wikidata,Reason", "CPZ,Compass Airlines,2020-04-01,Q1,unassigned",
            "VRD,Virgin America,2018-04-24,Q2,same-airline"]);
        var routes = WorldRoutes.ParseZone(new StringReader(text), new HashSet<string> { "KSFO", "KLAX" }, new GeoPoint(0, 0), 1, null, defunct);
        Assert.Equal(2, routes.DefunctLegs);
        Assert.All(routes.ArrivalsTo("KLAX"), l => Assert.Equal("AAL", l.Airline));
        Assert.All(routes.ArrivalsTo("KSFO"), l => Assert.Equal("AAL", l.Airline));
        Assert.Single(routes.ArrivalsTo("KLAX"));
    }

    /// <summary>
    /// La lista real: tiene las cerradas del reporte y nunca un código que hoy usa otra aerolínea activa (Wikidata los da por
    /// terminados por la aerolínea vieja, pero la FAA los tiene asignados a una nueva), ni las grandes que vuelan hoy.
    /// </summary>
    [Fact]
    public void The_real_list_has_the_reported_airlines_and_never_an_active_one()
    {
        var path = Path.Combine(DataDir, "world", DefunctAirlines.FileName);
        var set = DefunctAirlines.Parse(File.ReadLines(path));
        Assert.True(set.Count > 300, $"{set.Count} códigos");
        Assert.Contains("VRD", set); // Virgin America
        Assert.Contains("CPZ", set); // Compass Airlines
        // Reasignados (FlyArystan, Azur Air, JetSMART Colombia y Perú) y Piedmont (la de hoy, no la de 1989).
        foreach (var active in new[] { "AYN", "AZV", "JEC", "JAP", "PDT" })
            Assert.DoesNotContain(active, set);
        foreach (var big in new[] { "AAL", "DAL", "UAL", "SWA", "BAW", "VIR", "EZY", "RYR", "DLH", "AFR", "KLM", "LAN", "SKU", "JAT", "ARG",
                     "AVA", "TAM", "GLO", "AZU", "IBE", "VLG", "UAE", "QTR", "THY", "SIA", "CPA", "ANA", "JAL", "QFA", "ACA", "WJA", "FDX", "UPS" })
            Assert.DoesNotContain(big, set);
    }
}
