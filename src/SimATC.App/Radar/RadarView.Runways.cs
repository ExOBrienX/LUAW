using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace SimATC.App.Radar;

/// <summary>
/// Marcas de pista en el radar (ADR-182, pedido de Marco): bordes, línea central discontinua, barras del umbral y zonas de
/// toma de contacto, en metros, como en el suelo. Solo de cerca (antes no se distinguen). Medidas del Anexo 14 redondeadas:
/// es un dibujo, no datos del escenario.
/// </summary>
public sealed partial class RadarView
{
    /// <summary>Desde este zoom (px por metro) se dibujan las marcas.</summary>
    private const double RunwayMarkingsMinScale = 0.35;

    private static readonly IImmutableSolidColorBrush RunwayMarkingBrush = new ImmutableSolidColorBrush(0xD8E8EDF2);

    private StreamGeometry? _runwayMarkings;

    /// <summary>
    /// Agrega las marcas de una pista: <paramref name="start"/> es el extremo primario, <paramref name="along"/> y
    /// <paramref name="across"/> los vectores unitarios a lo largo y a lo ancho, en metros.
    /// </summary>
    private static void AddRunwayMarkings(StreamGeometryContext g, Point start, Vector along, Vector across, double lengthM, double widthM)
    {
        void Rect(double fromM, double toM, double leftM, double rightM)
        {
            g.BeginFigure(start + along * fromM + across * leftM, true);
            g.LineTo(start + along * toM + across * leftM);
            g.LineTo(start + along * toM + across * rightM);
            g.LineTo(start + along * fromM + across * rightM);
            g.EndFigure(true);
        }

        var half = widthM / 2;
        // Bordes: una línea fina a cada lado.
        Rect(0, lengthM, half - 1.5, half - 0.6);
        Rect(0, lengthM, -half + 0.6, -half + 1.5);

        // En cada extremo: barras del umbral (30 m de largo) y dos zonas de toma de contacto a ~400 m.
        var stripes = Math.Clamp((int)((widthM - 6) / 3.6), 4, 16);
        var stripeW = 1.8;
        var span = stripes * stripeW * 2 - stripeW;
        foreach (var (from, dir) in new[] { (6.0, 1.0), (lengthM - 6, -1.0) })
        {
            for (var i = 0; i < stripes; i++)
            {
                var left = -span / 2 + i * stripeW * 2;
                // El centro queda libre para la línea central.
                if (Math.Abs(left + stripeW / 2) < 2.5)
                    continue;
                Rect(from, from + dir * 30, left, left + stripeW);
            }
            if (lengthM > 1500)
            {
                var aim = from + dir * 400;
                Rect(aim, aim + dir * 45, 6, 6 + Math.Min(9, widthM / 5));
                Rect(aim, aim + dir * 45, -6 - Math.Min(9, widthM / 5), -6);
            }
        }

        // Línea central: trazos de 30 m con 20 m de espacio, entre las zonas de las barras.
        for (var s = 60.0; s + 30 < lengthM - 60; s += 50)
            Rect(s, s + 30, -0.6, 0.6);
    }

    /// <summary>Las marcas, encima del color de la pista (dentro de la transformación a pantalla).</summary>
    private void DrawRunwayMarkings(DrawingContext ctx)
    {
        if (_runwayMarkings is { } m && _scale >= RunwayMarkingsMinScale)
            ctx.DrawGeometry(RunwayMarkingBrush, null, m);
    }
}
