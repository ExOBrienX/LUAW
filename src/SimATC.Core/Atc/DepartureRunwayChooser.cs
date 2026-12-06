using SimATC.Core.Geo;

namespace SimATC.Core.Atc;

/// <summary>Una cabecera de salida abierta, vista desde un avión que va a salir.</summary>
/// <param name="Start">Punto donde empieza el despegue (el extremo de la cabecera).</param>
/// <param name="TaxiM">Largo del rodaje desde su puesto (por el grafo); null si no tiene ruta a esa cabecera.</param>
/// <param name="Queue">Salidas que ya van a esa cabecera y todavía no despegan.</param>
public readonly record struct DepartureOption(string Ident, GeoPoint Start, double HeadingTrueDeg, double LengthM, double? TaxiM, int Queue);

/// <summary>
/// Pista de salida de cada vuelo cuando hay varias abiertas (ADR-202, rama experimental 0.9.8), como la asigna una torre:
/// la que le queda en el lado hacia donde va (para no cruzarse con las otras salidas después del despegue), la larga para
/// un pesado, el rodaje más corto y repartiendo las colas. Antes era por turno. Mandar cada una a la más cercana sin más
/// (ADR-092) cargaba una sola pista; por eso la cola pesa. Todos los pesos son APROXIMADOS.
/// </summary>
public static class DepartureRunwayChooser
{
    /// <summary>Costo (m) por cada salida que ya va a esa cabecera: reparte las colas.</summary>
    public const double QueuePenaltyM = 700;

    /// <summary>Desde este giro (°) después del despegue, el lado de la pista importa.</summary>
    public const double SideTurnMinDeg = 30;

    /// <summary>Costo por metro que la pista queda corrida hacia el lado contrario al giro.</summary>
    public const double SideCostPerM = 2;

    /// <summary>Costo (m) por grado entre el rumbo de la pista y el destino (solo distingue pistas con rumbos distintos).</summary>
    public const double HeadingCostPerDeg = 8;

    /// <summary>Un pesado prefiere las pistas de al menos esta parte del largo de la más larga abierta.</summary>
    public const double LongRunwayShare = 0.9;

    /// <summary>Costo (m) de despegar un pesado por una pista más corta que esa.</summary>
    public const double ShortRunwayPenaltyM = 1500;

    /// <summary>
    /// Índice de la cabecera elegida, o −1 si ninguna tiene ruta. <paramref name="destinationBearingDeg"/>: rumbo verdadero
    /// del aeropuerto al destino (null si no se sabe).
    /// </summary>
    public static int Pick(IReadOnlyList<DepartureOption> options, double? destinationBearingDeg, bool needsLongRunway)
    {
        double lat0 = 0, lon0 = 0, longest = 0;
        var n = 0;
        foreach (var o in options)
        {
            if (o.TaxiM is null)
                continue;
            lat0 += o.Start.LatDeg;
            lon0 += o.Start.LonDeg;
            longest = Math.Max(longest, o.LengthM);
            n++;
        }
        if (n == 0)
            return -1;
        lat0 /= n;
        lon0 /= n;
        var best = -1;
        var bestCost = double.MaxValue;
        for (var k = 0; k < options.Count; k++)
        {
            var o = options[k];
            if (o.TaxiM is not { } taxi)
                continue;
            var cost = Cost(o, taxi, lat0, lon0, longest, destinationBearingDeg, needsLongRunway);
            if (cost < bestCost)
            {
                bestCost = cost;
                best = k;
            }
        }
        return best;
    }

    /// <summary>Costo de una cabecera (m equivalentes); lo usa <see cref="Pick"/> y el log.</summary>
    public static double Cost(DepartureOption o, double taxiM, double lat0, double lon0, double longestM, double? destinationBearingDeg,
        bool needsLongRunway)
    {
        var cost = taxiM + o.Queue * QueuePenaltyM;
        if (needsLongRunway && o.LengthM < longestM * LongRunwayShare)
            cost += ShortRunwayPenaltyM;
        if (destinationBearingDeg is { } bearing)
        {
            var turn = GeoMath.AngleDiffDeg(o.HeadingTrueDeg, bearing); // + derecha, − izquierda
            cost += Math.Abs(turn) * HeadingCostPerDeg;
            if (Math.Abs(turn) >= SideTurnMinDeg)
            {
                // Cuánto está la cabecera a la derecha (+) del centro de las abiertas, mirando en su rumbo.
                var east = (o.Start.LonDeg - lon0) * Math.Cos(lat0 * Math.PI / 180) * 111_320;
                var north = (o.Start.LatDeg - lat0) * 110_540;
                var h = o.HeadingTrueDeg * Math.PI / 180;
                var right = east * Math.Cos(h) - north * Math.Sin(h);
                cost += Math.Max(0, -Math.Sign(turn) * right) * SideCostPerM;
            }
        }
        return cost;
    }
}
