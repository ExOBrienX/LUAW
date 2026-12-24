using System.Text.Json;

namespace SimATC.Core.Remote;

/// <summary>Una sugerencia de "Qué decir ahora": el texto que se envía y cómo se dice (null si es igual).</summary>
public readonly record struct RemoteSuggestion(string Text, string? Spoken);

/// <summary>Un pedido de "Qué puedo pedir", con su grupo y la ayuda.</summary>
public readonly record struct RemoteAsk(string Group, string Text, string Help);

/// <summary>
/// "Qué decir ahora" para el móvil (RF-44b, ADR-220 parte C): el paso, las etiquetas de los botones que hay ahora
/// (sintonizar lo que toca, el ATIS, la siguiente de la autorización y el transpondedor), las sugerencias y los pedidos.
/// Los botones van con su etiqueta: el móvil solo manda cuál se tocó y LUAW decide qué hace.
/// </summary>
public sealed record RemoteSayView(
    string? Step,
    string? TuneStep,
    string? TuneAtis,
    string? TuneNext,
    string? Squawk,
    IReadOnlyList<RemoteSuggestion> Suggestions,
    IReadOnlyList<RemoteAsk> Requests,
    IReadOnlyList<(string Label, string Value)> Orders,
    string SendVia);

/// <summary>Arma el mensaje <c>"say"</c> de la segunda pantalla. Fuera del ciclo del motor: se llama desde la interfaz.</summary>
public static class RemoteSayFeed
{
    public static byte[] Build(RemoteSayView v)
    {
        using var ms = new MemoryStream(1024);
        using (var w = new Utf8JsonWriter(ms))
        {
            w.WriteStartObject();
            w.WriteString("t", "say");
            Opt(w, "step", v.Step);
            Opt(w, "tune", v.TuneStep);
            Opt(w, "atis", v.TuneAtis);
            Opt(w, "next", v.TuneNext);
            Opt(w, "squawk", v.Squawk);
            w.WriteString("via", v.SendVia);
            w.WriteStartArray("sug");
            foreach (var s in v.Suggestions)
            {
                w.WriteStartObject();
                w.WriteString("t", s.Text);
                if (s.Spoken is { Length: > 0 } sp && sp != s.Text)
                    w.WriteString("s", sp);
                w.WriteEndObject();
            }
            w.WriteEndArray();
            w.WriteStartArray("req");
            foreach (var r in v.Requests)
            {
                w.WriteStartObject();
                w.WriteString("g", r.Group);
                w.WriteString("t", r.Text);
                if (r.Help.Length > 0)
                    w.WriteString("h", r.Help);
                w.WriteEndObject();
            }
            w.WriteEndArray();
            w.WriteStartArray("orders");
            foreach (var (label, value) in v.Orders)
            {
                w.WriteStartObject();
                w.WriteString("l", label);
                w.WriteString("v", value);
                w.WriteEndObject();
            }
            w.WriteEndArray();
            w.WriteEndObject();
        }
        return ms.ToArray();
    }

    private static void Opt(Utf8JsonWriter w, string name, string? value)
    {
        if (value is { Length: > 0 })
            w.WriteString(name, value);
    }
}
