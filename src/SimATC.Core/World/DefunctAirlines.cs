namespace SimATC.Core.World;

/// <summary>
/// Códigos OACI de aerolíneas que ya no vuelan (ADR-188), de <c>data/world/defunct-airlines.csv</c>: los genera
/// <c>tools/data-gen/build_defunct_airlines.py</c> cruzando Wikidata (aerolínea disuelta o código terminado) con los
/// designadores asignados hoy por la FAA (JO 7340.2). Un código reasignado a otra aerolínea (AYN FlyArystan, JEC JetSMART
/// Colombia) nunca está en la lista. Sus rutas no se cargan: no estacionan, no salen, no llegan y no aparecen en
/// "Modelos que faltan".
/// </summary>
public static class DefunctAirlines
{
    public const string FileName = "defunct-airlines.csv";

    private static readonly Lock Gate = new();
    private static string? _loadedPath;
    private static HashSet<string>? _loaded;

    /// <summary>La lista junto a <c>routes.csv.gz</c> (en la misma carpeta).</summary>
    public static string PathNextTo(string routesPath) => Path.Combine(Path.GetDirectoryName(routesPath) ?? "", FileName);

    /// <summary>Los códigos (una vez por archivo); sin el archivo, ninguno (todas activas, como antes).</summary>
    public static HashSet<string>? Load(string path)
    {
        lock (Gate)
        {
            if (_loadedPath == path)
                return _loaded;
            _loadedPath = path;
            _loaded = File.Exists(path) ? Parse(File.ReadLines(path)) : null;
            return _loaded;
        }
    }

    /// <summary>Primera columna de cada línea (sin el encabezado): solo códigos de 3 letras.</summary>
    public static HashSet<string> Parse(IEnumerable<string> lines)
    {
        var set = new HashSet<string>(StringComparer.Ordinal);
        foreach (var line in lines)
        {
            var code = line.Length >= 3 ? line[..3] : "";
            if ((line.Length == 3 || line.Length > 3 && line[3] == ',') && code.All(char.IsAsciiLetterUpper))
                set.Add(code);
        }
        return set;
    }
}
