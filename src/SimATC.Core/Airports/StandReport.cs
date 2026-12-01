using System.Globalization;
using SimATC.Core.Text;

namespace SimATC.Core.Airports;

/// <summary>
/// Lo que el simulador dio de los puestos de un aeropuerto (ADR-190, pedido de Marco: que el log diga qué datos trae y cuáles
/// faltan, para saber la causa cuando un avión queda en un puesto raro). Son los campos de TAXI_PARKING del SDK que LUAW pide
/// todos: tipo, nombre, sufijo, número, rumbo, radio, desplazamiento y aerolíneas asignadas. Nada se estima aquí.
/// </summary>
public static class StandReport
{
    /// <summary>Las líneas para el log al cargar el aeropuerto.</summary>
    public static List<string> Lines(AirportData airport)
    {
        var p = airport.Parkings;
        var lines = new List<string>();
        if (p.Count == 0)
        {
            lines.Add(Tr.F("{0}: el simulador no dio puestos de estacionamiento.", airport.Icao));
            return lines;
        }
        string Counts<T>(IEnumerable<T> items) where T : notnull =>
            string.Join(", ", items.GroupBy(x => x).OrderByDescending(g => g.Count()).Select(g => $"{g.Key} {g.Count()}"));
        var radii = p.Select(x => x.RadiusM).Order().ToList();
        var withAirlines = p.Count(x => x.Airlines.Count > 0);
        var noNumber = p.Count(x => x.Number <= 0);
        lines.Add(Tr.F("{0}: {1} puestos del simulador. Nombres: {2}. Tipos: {3}.", airport.Icao, p.Count, Counts(p.Select(x => x.Name)),
            Counts(p.Select(x => x.Type))));
        lines.Add(Tr.F("{0}: radio de los puestos {1}–{2} m (mediana {3}); {4} con aerolíneas asignadas{5}; {6} sin número.", airport.Icao,
            radii[0].ToString("0", CultureInfo.InvariantCulture), radii[^1].ToString("0", CultureInfo.InvariantCulture),
            radii[radii.Count / 2].ToString("0", CultureInfo.InvariantCulture), withAirlines,
            withAirlines > 0 ? " (" + Counts(p.SelectMany(x => x.Airlines)).Split(", ").Take(8).Aggregate((a, b) => a + ", " + b) + ")" : "",
            noNumber));
        // Lo que falta y qué hace LUAW entonces.
        var gates = p.Count(x => x.Type is ParkingType.GateSmall or ParkingType.GateMedium or ParkingType.GateHeavy or ParkingType.GateExtra);
        if (gates > 0 && !p.Any(x => x.Name is ParkingName.Gate or >= ParkingName.GateA))
            lines.Add(Tr.F("{0}: ningún puesto se llama \"Gate\" en el escenario, pero {1} son puertas por su tipo: LUAW usa el tipo y el radio, no el nombre.", airport.Icao, gates));
        if (!p.Any(x => x.Type == ParkingType.RampCargo))
            lines.Add(Tr.F("{0}: sin plataformas de carga en el escenario: los cargueros van a puestos remotos.", airport.Icao));
        if (withAirlines == 0)
            lines.Add(Tr.F("{0}: ningún puesto trae aerolíneas asignadas: se reparten por tamaño y tipo.", airport.Icao));
        if (p.Any(x => x.Type == ParkingType.None))
            lines.Add(Tr.F("{0}: {1} puestos sin tipo en el escenario.", airport.Icao, p.Count(x => x.Type == ParkingType.None)));
        return lines;
    }

    /// <summary>Los datos de un puesto para la línea de cada estacionado: "GateHeavy, radio 36 m, aerolíneas BAW".</summary>
    public static string Of(Parking p) =>
        Tr.F("{0}, radio {1} m{2}", p.Type, p.RadiusM.ToString("0", CultureInfo.InvariantCulture),
            p.Airlines.Count > 0 ? Tr.F(", aerolíneas {0}", string.Join(" ", p.Airlines)) : "");
}
