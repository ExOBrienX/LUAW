using SimATC.Core.Diagnostics;

namespace SimATC.Core.Tests.Diagnostics;

/// <summary>ADR-189: "Reportar un problema" con el formulario de Tally.</summary>
public class ProblemReportTests
{
    [Fact]
    public void The_windows_user_name_never_leaves_in_the_logs()
    {
        // TEST DATA: un usuario inventado.
        var line = @"10:00:01 Catálogo en C:\Users\Juanito\AppData\Local\Packages\Community y D:/Users/Juanito/Docs; hola Juanito.";
        var clean = ProblemReport.Scrub(line, "Juanito");
        Assert.DoesNotContain("Juanito", clean);
        Assert.Contains(@"C:\Users\<user>\AppData\Local\Packages\Community", clean);
        Assert.Contains("D:/Users/<user>/Docs", clean);
        // Lo demás queda igual.
        Assert.Equal("10:00:01 EGLL: DLH903 aterrizó por la 27R.", ProblemReport.Scrub("10:00:01 EGLL: DLH903 aterrizó por la 27R.", "Juanito"));
        // Un nombre de usuario corto no borra palabras sueltas.
        Assert.Equal("10:00 EGLL ok", ProblemReport.Scrub("10:00 EGLL ok", "ok"));
    }

    /// <summary>ADR-190: el zip lleva las dos últimas sesiones, el último vuelo y lo reciente, no los 12 más nuevos de varios días.</summary>
    [Fact]
    public void The_zip_takes_the_last_sessions_and_flight_only()
    {
        var now = new DateTime(2026, 11, 30, 15, 0, 0, DateTimeKind.Utc);
        (string, DateTime) F(string name, double hoursAgo) => (name, now.AddHours(-hoursAgo));
        var picked = ProblemReport.PickLogFiles(
        [
            F("sesion-20261130-143243.txt", 0.1), F("sesion-20261128-202539.txt", 40), F("sesion-20261128-185709.txt", 42),
            F("vuelo-DLH903-20261128-211828.txt", 41), F("vuelo-LAN310-20261115-183412.txt", 360),
            F("com1-20261130-144000.txt", 0.3), F("com1-20261127-165740.txt", 70), F("simatc-20261127-165737.txt", 70),
        ], now);
        Assert.Equal(["sesion-20261130-143243.txt", "sesion-20261128-202539.txt", "vuelo-DLH903-20261128-211828.txt", "com1-20261130-144000.txt"],
            picked);
    }

    [Fact]
    public void The_form_link_carries_what_luaw_knows()
    {
        var url = ProblemReport.Url(new ProblemReport.Context("0.9.7-beta.1", "EGLL", "High", "Copilot", "English", "FSLTL 4000 · AIG 182",
            "EGKK"));
        Assert.StartsWith(ProblemReport.FormUrl + "?", url);
        Assert.Contains("version=0.9.7-beta.1", url);
        Assert.Contains("airport=EGLL", url);
        Assert.Contains("level=High", url);
        Assert.Contains("models=FSLTL%204000%20%C2%B7%20AIG%20182", url);
        Assert.Contains("destination=EGKK", url);
        Assert.Equal(ProblemReport.FormUrl + "?version=1", ProblemReport.Url(new ProblemReport.Context("1", null, "", null, null, null, null)));
    }
}
