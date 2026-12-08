namespace SimATC.Core.Fleet;

public sealed partial class ModelMatcher
{
    // Aerolínea sin libreas → aerolínea de la misma marca cuyas libreas usa (ADR-222).
    private readonly Dictionary<string, string> _brand = new(StringComparer.Ordinal);

    /// <summary>Código normalizado de la aerolínea, o el de su marca si no tiene libreas propias (ADR-222).</summary>
    private string Canon(string airline)
    {
        var a = airline.Trim().ToUpperInvariant();
        return _brand.TryGetValue(a, out var parent) ? parent : a;
    }

    /// <summary>
    /// Une las aerolíneas sin libreas instaladas con la de su marca que sí tiene: el nombre de la marca es el comienzo del suyo,
    /// palabra por palabra ("Wizz Air" → "Wizz Air Malta"). Gana el nombre más largo. Los indicativos no cambian: solo los aviones.
    /// Reporte de 2026-12-07: el gestor de AIG solo ofrece Wizz Air y Wizz Air UK, y los vuelos de Wizz Air Malta salían como
    /// modelos que faltan.
    /// </summary>
    /// <returns>Las uniones hechas (aerolínea, marca), ordenadas, para el log.</returns>
    public IReadOnlyList<(string Airline, string Brand)> LinkBrands(IEnumerable<(string Icao, string Name)> airlines)
    {
        _brand.Clear();
        _hasWide.Clear();
        var all = new List<(string Icao, string Name)>();
        var withLiveryByName = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (icao, name) in airlines)
        {
            var code = icao.Trim().ToUpperInvariant();
            var n = NormalizeName(name);
            if (code.Length == 0 || n.Length == 0)
                continue;
            all.Add((code, n));
            // Con el mismo nombre gana el código menor, para que el resultado no dependa del orden de la base.
            if (_withLivery.Contains(code) && n.Length >= 5
                && (!withLiveryByName.TryGetValue(n, out var prev) || string.CompareOrdinal(code, prev) < 0))
                withLiveryByName[n] = code;
        }
        var links = new List<(string, string)>();
        foreach (var (code, n) in all)
        {
            if (_withLivery.Contains(code))
                continue;
            string? parent = null;
            for (var i = n.LastIndexOf(' '); i > 0; i = n.LastIndexOf(' ', i - 1))
            {
                if (withLiveryByName.TryGetValue(n[..i], out var p))
                {
                    parent = p;
                    break;
                }
            }
            if (parent is not null && parent != code)
            {
                _brand[code] = parent;
                links.Add((code, parent));
            }
        }
        links.Sort((x, y) => string.CompareOrdinal(x.Item1, y.Item1));
        return links;
    }

    /// <summary>Nombre en minúsculas, solo letras y dígitos, palabras separadas por un espacio.</summary>
    private static string NormalizeName(string name)
    {
        var sb = new System.Text.StringBuilder(name.Length);
        foreach (var c in name)
        {
            if (char.IsLetterOrDigit(c))
                sb.Append(char.ToLowerInvariant(c));
            else if (sb.Length > 0 && sb[^1] != ' ')
                sb.Append(' ');
        }
        return sb.ToString().TrimEnd();
    }
}
