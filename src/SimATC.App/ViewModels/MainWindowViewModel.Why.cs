using SimATC.Core.Airports;
using SimATC.Core.Fleet;
using SimATC.Core.Text;
using SimATC.Core.Traffic;

namespace SimATC.App.ViewModels;

/// <summary>
/// "Por qué este avión" en la ficha de Tráfico y en la tarjeta del radar (ADR-180, pedido de Marco tras los reportes de
/// aerolíneas que no corresponden): de dónde salió la aerolínea, el vuelo, el tipo y la librea, con los mismos datos que
/// usó la elección (lista de aerolíneas del aeropuerto, base de rutas por ADS-B, planes de VATSIM, modelos instalados).
/// </summary>
public partial class MainWindowViewModel
{
    private void AddWhyRows(List<InspectorRow> rows, string airline, string type, ModelMatch? match, string? from, string? to,
        string? callsign, Parking? stand, bool decor, AircraftModel? model = null)
    {
        var group = Tr.T("Por qué este avión");
        var first = true;
        void Add(string label, string value)
        {
            rows.Add(new(label, value, first ? group : null));
            first = false;
        }

        // Aerolínea: de la lista del aeropuerto que se llena (solo si el vuelo sale o llega aquí).
        var here = Airport?.Icao;
        if (airline.Length == 0)
        {
            Add(Tr.T("Aerolínea"), Tr.T("aviación general: decoración con un avión del simulador"));
        }
        else if (_routes is { } list && here is not null && (from == here || to == here || stand is not null))
        {
            var total = list.Airlines.Sum(a => a.Weight);
            var ra = list.Airlines.FirstOrDefault(a => string.Equals(a.Icao, airline, StringComparison.OrdinalIgnoreCase));
            if (ra is null || total <= 0)
            {
                Add(Tr.T("Aerolínea"), Tr.F("{0}: no figura entre las aerolíneas de {1} en la base de rutas", airline, here));
            }
            else
            {
                var share = 100 * ra.Weight / total;
                var text = share >= ParkedFleetPlanner.HubShare * 100
                    ? Tr.F("{0}: aerolínea base de {1} ({2:0} % de sus vuelos)", airline, here, share)
                    : Tr.F("{0}: una de las {1} que operan en {2} ({3:0.#} % de sus vuelos), sorteada según sus vuelos", airline, list.Airlines.Count, here, share);
                if (ra.Foreign && share < ParkedFleetPlanner.MinorForeignShare * 100)
                    text += Tr.T(" · extranjera con pocos vuelos aquí: estaciona un solo avión");
                if (stand is { Airlines.Count: > 0 } s && s.Airlines.Contains(airline, StringComparer.OrdinalIgnoreCase))
                    text += Tr.T(" · el escenario reserva este puesto para ciertas aerolíneas");
                Add(Tr.T("Aerolínea"), text);
            }
        }

        // El vuelo: alcance y de dónde salió el indicativo.
        if (from is { Length: > 0 } o && to is { Length: > 0 } d && _director?.ScopeOf(o, d) is { } scope)
        {
            var kind = scope.Scope switch
            {
                FlightScope.Domestic => Tr.T("nacional"),
                FlightScope.International => Tr.T("internacional"),
                _ => Tr.T("intercontinental"),
            };
            Add(Tr.T("Vuelo"), Tr.F("{0}: {1} → {2} · {3:0} NM", kind, o, d, scope.Nm));
        }
        else if (decor)
        {
            Add(Tr.T("Vuelo"), Tr.T("ninguno: decoración, no sale"));
        }
        if (callsign is { Length: > 0 } cs && !decor && _director is { } director)
        {
            Add(Tr.T("Indicativo"), director.CallsignKnown(cs)
                ? Tr.T("vuelo real: visto por ADS-B (base de rutas)")
                : Tr.T("generado: la aerolínea ya usó sus vuelos de la base"));
        }

        // El tipo: visto en VATSIM, o por alcance entre los instalados.
        if (type.Length > 0 && airline.Length > 0 && _matcher is { } matcher)
        {
            var installed = matcher.TypesFor(airline);
            var destinations = _routes?.Airlines.FirstOrDefault(a => string.Equals(a.Icao, airline, StringComparison.OrdinalIgnoreCase))?.Destinations ?? [];
            var seen = from is not null && _director?.Vatsim is { } v ? v.Seen(airline, from, to, destinations, type) : (0, false);
            var text = seen.Item1 > 0 ? Tr.F("{0}: visto {1} veces en VATSIM con esta aerolínea en esta ruta", type, seen.Item1)
                : installed.Count == 1 ? Tr.F("{0}: único tipo instalado de la aerolínea", type)
                : seen.Item2 ? Tr.F("{0}: lo usa la aerolínea en VATSIM; elegido entre sus {1} tipos instalados que alcanzan", type, installed.Count)
                : Tr.F("{0}: elegido al azar entre sus {1} tipos instalados que alcanzan", type, installed.Count);
            if ((match?.Model ?? model) is { } wm && TypeReach.Wide(wm) && from is not null && to is not null && _director?.ScopeOf(from, to) is { Nm: > TypeReach.NarrowLongNm })
                text += Tr.T(" · vuelo largo: fuselaje ancho");
            Add(Tr.T("Tipo"), text);
        }

        // La librea.
        if (match is { } mm)
        {
            Add(Tr.T("Librea"), mm.Kind switch
            {
                MatchKind.AirlineLivery => Tr.T("propia de la aerolínea"),
                MatchKind.GenericSameType => Tr.T("genérica: no hay librea instalada de esta aerolínea para este tipo"),
                MatchKind.SimilarType => Tr.T("de un tipo parecido: no hay modelo instalado de este tipo"),
                _ => Tr.T("modelo de reemplazo de la misma estela"),
            });
        }
    }
}
