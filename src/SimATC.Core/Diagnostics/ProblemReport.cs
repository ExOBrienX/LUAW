using System.Text.RegularExpressions;

namespace SimATC.Core.Diagnostics;

/// <summary>
/// "Reportar un problema" (ADR-189): el zip de logs sin datos personales y el enlace al formulario de Tally con los datos
/// que LUAW conoce ya escritos (campos ocultos), para que el usuario solo cuente qué pasó.
/// </summary>
public static partial class ProblemReport
{
    /// <summary>El formulario publicado en Tally (ADR-189, reemplaza al de Google Forms de ADR-156).</summary>
    public const string FormUrl = "https://tally.so/r/9NQeXE";

    /// <summary>Nombre que reemplaza al usuario de Windows en las rutas.</summary>
    public const string UserPlaceholder = "<user>";

    // C:\Users\Nombre\… (o /Users/Nombre/…): el nombre de la carpeta del usuario.
    [GeneratedRegex(@"(?i)(\b[A-Z]:[\\/]+Users[\\/]+)[^\\/\r\n""<>|]+", RegexOptions.CultureInvariant)]
    private static partial Regex UsersFolder();

    /// <summary>
    /// La línea sin el usuario de Windows: en las rutas (<c>C:\Users\Marco\…</c>) y suelto si aparece (nombre de la cuenta),
    /// por si alguien lo usa como apodo. No toca el resto (indicativos, aeropuertos, horas).
    /// </summary>
    public static string Scrub(string line, string? userName)
    {
        var result = UsersFolder().Replace(line, m => m.Groups[1].Value + UserPlaceholder);
        if (userName is { Length: >= 3 } name)
            result = Regex.Replace(result, $@"(?i)(?<![A-Za-z0-9]){Regex.Escape(name)}(?![A-Za-z0-9])", UserPlaceholder,
                RegexOptions.CultureInvariant);
        return result;
    }

    /// <summary>
    /// Qué logs van en el zip (ADR-190: antes los 12 más nuevos, con sesiones de días anteriores y la actual repetida): las
    /// dos últimas sesiones (la actual y la anterior, por si la app se cerró sola), el último vuelo y los demás logs (radio,
    /// diagnóstico) solo de las últimas <paramref name="recentHours"/> horas, como mucho dos.
    /// </summary>
    public static List<string> PickLogFiles(IEnumerable<(string Name, DateTime WrittenUtc)> files, DateTime nowUtc, double recentHours = 24)
    {
        var all = files.OrderByDescending(f => f.WrittenUtc).ToList();
        var picked = new List<string>();
        picked.AddRange(all.Where(f => f.Name.StartsWith("sesion-", StringComparison.OrdinalIgnoreCase)).Take(2).Select(f => f.Name));
        picked.AddRange(all.Where(f => f.Name.StartsWith("vuelo-", StringComparison.OrdinalIgnoreCase)).Take(1).Select(f => f.Name));
        picked.AddRange(all.Where(f => !f.Name.StartsWith("sesion-", StringComparison.OrdinalIgnoreCase)
                                       && !f.Name.StartsWith("vuelo-", StringComparison.OrdinalIgnoreCase)
                                       && nowUtc - f.WrittenUtc <= TimeSpan.FromHours(recentHours))
            .Take(2).Select(f => f.Name));
        return picked;
    }

    /// <summary>Lo que va en el formulario sin que el usuario lo escriba (ninguno es un dato personal).</summary>
    public sealed record Context(string Version, string? Airport, string? Level, string? Mode, string? AtcLanguage, string? Models,
        string? Destination);

    /// <summary>El enlace al formulario con los campos ocultos (los vacíos no van).</summary>
    public static string Url(Context c)
    {
        var parts = new List<string>();
        void Add(string key, string? value)
        {
            if (!string.IsNullOrWhiteSpace(value))
                parts.Add(key + "=" + Uri.EscapeDataString(value.Trim()));
        }
        Add("version", c.Version);
        Add("airport", c.Airport);
        Add("level", c.Level);
        Add("mode", c.Mode);
        Add("atc_language", c.AtcLanguage);
        Add("models", c.Models);
        Add("destination", c.Destination);
        return parts.Count == 0 ? FormUrl : FormUrl + "?" + string.Join("&", parts);
    }
}
