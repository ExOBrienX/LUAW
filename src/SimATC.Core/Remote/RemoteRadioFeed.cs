using System.Buffers;
using System.Text.Json;

namespace SimATC.Core.Remote;

/// <summary>Un mensaje de la radio para la segunda pantalla. <paramref name="Kind"/>: atc, pilot, ai o info.</summary>
public readonly record struct RemoteLine(DateTime TimeUtc, string Who, string Avatar, string Kind, string Text, bool ForMe);

/// <summary>Lo de arriba del chat: estación, frecuencia, fase del vuelo y vuelo del piloto.</summary>
public readonly record struct RemoteRadioHeader(string Station, string Frequency, string? Phase, string? Callsign);

/// <summary>
/// Arma el mensaje JSON de la radio para la segunda pantalla (RF-44b, ADR-220): la cabecera y los últimos
/// <see cref="MaxLines"/> mensajes. Se manda entero cuando algo cambia (pocas veces por minuto): el móvil reemplaza su lista.
/// </summary>
public sealed class RemoteRadioFeed
{
    /// <summary>Mensajes que se mandan como máximo (los más recientes).</summary>
    public const int MaxLines = 80;

    private readonly ArrayBufferWriter<byte> _buffer = new(8 * 1024);

    /// <summary>El mensaje en UTF-8 (válido hasta la próxima llamada).</summary>
    public ReadOnlyMemory<byte> Build(RemoteRadioHeader header, IReadOnlyList<RemoteLine> lines)
    {
        _buffer.Clear();
        using var w = new Utf8JsonWriter(_buffer);
        w.WriteStartObject();
        w.WriteString("t", "radio");
        w.WriteString("station", header.Station);
        w.WriteString("freq", header.Frequency);
        if (header.Phase is { Length: > 0 } phase)
            w.WriteString("phase", phase);
        if (header.Callsign is { Length: > 0 } cs)
            w.WriteString("cs", cs);
        w.WriteStartArray("lines");
        for (var i = Math.Max(0, lines.Count - MaxLines); i < lines.Count; i++)
        {
            var l = lines[i];
            w.WriteStartObject();
            w.WriteString("time", l.TimeUtc.ToString("HH:mm"));
            w.WriteString("who", l.Who);
            w.WriteString("av", l.Avatar);
            w.WriteString("kind", l.Kind);
            w.WriteString("text", l.Text);
            if (l.ForMe)
                w.WriteBoolean("me", true);
            w.WriteEndObject();
        }
        w.WriteEndArray();
        w.WriteEndObject();
        w.Flush();
        return _buffer.WrittenMemory;
    }
}
