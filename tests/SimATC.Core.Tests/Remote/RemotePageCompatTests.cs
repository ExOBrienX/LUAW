using System.Text.RegularExpressions;
using SimATC.Core.Remote;

namespace SimATC.Core.Tests.Remote;

/// <summary>
/// ADR-234: la página de la segunda pantalla también se abre en la EFB del simulador, con un navegador de 2017. Un solo
/// <c>{ ...objeto }</c> hace que rechace el código entero y quede en blanco: aquí se vigila lo que ese navegador no conoce
/// (medido con <c>Probe --efb-lab</c>).
/// </summary>
public sealed class RemotePageCompatTests
{
    private static readonly string Page = Load();

    private static string Load()
    {
        using var s = typeof(RemoteScreenServer).Assembly.GetManifestResourceStream("SimATC.Core.Remote.remote.html")!;
        using var r = new StreamReader(s);
        return r.ReadToEnd();
    }

    private static string Script => Regex.Replace(Page[Page.IndexOf("<script>", StringComparison.Ordinal)..], @"(?m)^\s*//.*$", "");

    [Theory]
    [InlineData(@"[{,]\s*\.\.\.\w+\s*[,}]", "copiar objetos con ...")]
    [InlineData(@"\?\.[A-Za-z(\[]", "?.")]
    [InlineData(@"\?\?", "??")]
    [InlineData(@"catch\s*\{", "catch sin variable")]
    [InlineData(@"(\|\||&&)=", "||= y &&=")]
    [InlineData(@"\.(replaceAll|flat|flatMap|fromEntries|at|matchAll|allSettled)\(", "funciones posteriores a 2017")]
    [InlineData(@"\bconfirm\(|\balert\(|\bprompt\(", "ventanas del navegador")]
    [InlineData(@"(?<!\? ctx)\.roundRect\((?!x \+ 9)", "roundRect sin alternativa")]
    [InlineData(@"getImageData|toDataURL", "leer los píxeles de un lienzo (la EFB lanza NotSupportedError)")]
    [InlineData(@"\p{Cs}|[\u2300-\u27BF\u25A0-\u25FF]", "símbolos que su fuente no trae (usar icon)")]
    public void Script_only_uses_what_the_efb_browser_knows(string pattern, string what)
    {
        // SWAP es la tabla que cambia justamente esos símbolos.
        var code = Regex.Replace(Script, @"const SWAP = .*", "");
        var m = Regex.Match(code, pattern);
        Assert.False(m.Success, $"{what}: …{(m.Success ? code[Math.Max(0, m.Index - 40)..Math.Min(code.Length, m.Index + 40)] : "")}…");
    }

    [Fact]
    public void In_the_efb_text_and_radar_use_the_font_with_accents()
    {
        // En un marco, el simulador solo ofrece una fuente sin acentos: salía "Autom▯tico" (Marco, 2026-12-24).
        Assert.Equal(2, Regex.Matches(Page, @"@font-face \{ font-family: LuawSim; font-weight: (400|700); src: url\(coui://").Count);
        Assert.Matches(@"html\.efb input \{ font-family: LuawSim,", Page);
        Assert.Contains("const FONT = EFB ? 'LuawSim,", Page);
    }

    [Fact]
    public void In_the_efb_the_map_is_drawn_by_a_timer()
    {
        // El simulador puede no pedir cuadros al marco: el mapa no seguía el zoom ni el arrastre (Marco, 2026-12-24).
        Assert.Matches(@"setInterval\(\(\) => \{ if \(performance\.now\(\) - frameAt > \d+\) efbTick\(\)", Page);
        // Y cada dibujo obliga a repintar el lienzo: sin eso el simulador deja la imagen vieja (medido: 66 dibujos, 0 pintados).
        Assert.Contains("draw(); showCanvas();", Page);
        Assert.DoesNotContain("requestAnimationFrame(draw)", Page);
    }

    [Fact]
    public void Style_has_a_fallback_for_what_the_efb_browser_ignores()
    {
        var css = Page[Page.IndexOf("<style>", StringComparison.Ordinal)..Page.IndexOf("</style>", StringComparison.Ordinal)];
        Assert.DoesNotMatch(@"(?<![-\w])inset\s*:", css);
        Assert.DoesNotMatch(@"place-items", css);
        foreach (Match m in Regex.Matches(css, @"([\w-]+):\s*(max|calc)\([^;]*env\("))
            Assert.Matches($@"{m.Groups[1].Value}:\s*\d+px;\s*$", css[..m.Index]);
    }
}
