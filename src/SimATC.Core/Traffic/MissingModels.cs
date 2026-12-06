using SimATC.Core.Fleet;

namespace SimATC.Core.Traffic;

/// <summary>Qué pasó con una aerolínea sin modelos propios (ADR-181).</summary>
public enum MissingKind
{
    /// <summary>Sin libreas instaladas y no se estacionó ninguno: sus puestos fueron para otras.</summary>
    NotParked,

    /// <summary>Sin libreas instaladas: se estacionaron con un modelo genérico.</summary>
    Generic,

    /// <summary>Tiene libreas, pero de otros tipos: alguno se estacionó con un modelo genérico o de un tipo parecido.</summary>
    SomeGeneric,

    /// <summary>Su única librea es una pintura antigua ("Historical"): se usa igual (ADR-201).</summary>
    OldLivery,

    /// <summary>Solo tiene aviones blancos de relleno ("STUB"), sin su librea (ADR-201).</summary>
    Placeholder,
}

/// <param name="SharePct">Su parte de los vuelos del aeropuerto (%).</param>
/// <param name="Parked">Cuántos se estacionaron.</param>
public sealed record MissingAirline(string Icao, double SharePct, MissingKind Kind, int Parked);

/// <summary>
/// Aerolíneas que operan en el aeropuerto (según la lista de rutas) y no tienen modelos instalados con su librea, para avisar
/// al terminar la carga (ADR-181, idea de Marco: con solo FSLTL en SCEL, que diga qué falta instalar). Solo informa.
/// </summary>
public static class MissingModels
{
    /// <summary>Por debajo de esta parte de los vuelos (%), no se avisa (vuelos sueltos).</summary>
    public const double MinSharePct = 1;

    public static List<MissingAirline> Report(RouteList routes, ModelMatcher matcher, IReadOnlyList<ParkedAircraft> parked, int max = 10)
    {
        var total = routes.Airlines.Sum(a => a.Weight);
        var result = new List<MissingAirline>();
        if (total <= 0)
            return result;
        foreach (var a in routes.Airlines.OrderByDescending(x => x.Weight))
        {
            var share = 100 * a.Weight / total;
            if (share < MinSharePct)
                break;
            var mine = 0;
            var generic = 0;
            foreach (var p in parked)
            {
                if (!string.Equals(p.Airline, a.Icao, StringComparison.OrdinalIgnoreCase))
                    continue;
                mine++;
                if (p.Match.Kind != MatchKind.AirlineLivery)
                    generic++;
            }
            // Que diga qué encontró (ADR-201, PANC: "no liveries installed" con la de Ravn instalada como "Historical").
            if (matcher.OnlyPlaceholders(a.Icao))
                result.Add(new MissingAirline(a.Icao, share, MissingKind.Placeholder, mine));
            else if (!matcher.HasLivery(a.Icao))
                result.Add(new MissingAirline(a.Icao, share, mine > 0 ? MissingKind.Generic : MissingKind.NotParked, mine));
            else if (matcher.OnlyOldLivery(a.Icao))
                result.Add(new MissingAirline(a.Icao, share, MissingKind.OldLivery, mine));
            else if (generic > 0)
                result.Add(new MissingAirline(a.Icao, share, MissingKind.SomeGeneric, mine));
            if (result.Count >= max)
                break;
        }
        return result;
    }
}
