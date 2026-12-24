using System.Text.Json;
using System.Text.Json.Serialization;

using SimATC.Core.Atc;
using SimATC.Core.Geo;
using SimATC.Core.Plan;

namespace SimATC.Core.Remote;

/// <summary>El aviso abierto en el PC, para contestarlo desde el móvil (ADR-220 parte D). El id cambia con cada aviso.</summary>
public sealed record RemoteNotice(long Id, string Title, string Text, string Primary, string? Secondary, bool Danger);

/// <summary>Un aviso corto sobre el radar (cambio de pista, motor y al aire, clima).</summary>
public sealed record RemoteToast(long Id, string Text);

/// <summary>Fila de texto con nombre y valor (resumen del plan).</summary>
public sealed record RemoteRow(string Name, string Value);

/// <summary>Las pistas que se pueden elegir, la elegida y si se puede cambiar ahora.</summary>
public sealed record RemoteRunwayPick(IReadOnlyList<RunwayOption> Options, string? Selected, bool CanPick, string Hint);

/// <summary>Un procedimiento del plan: las opciones (por su etiqueta), la elegida, transiciones, el porqué y los tramos.</summary>
public sealed record RemoteProcedurePick(
    IReadOnlyList<string> Choices,
    string? Selected,
    IReadOnlyList<string> Transitions,
    string? Transition,
    IReadOnlyList<string> Why,
    IReadOnlyList<string> Others,
    IReadOnlyList<LegRow> Legs);

/// <summary>Un punto de la ruta del plan.</summary>
public sealed record RemoteFix(string Ident, string Airway, string Altitude, bool SidStar);

/// <summary>El panel Plan de vuelo del PC, para el móvil: resumen, salida, llegada y ruta.</summary>
public sealed record RemoteFlightPlanView(
    bool HasPlan,
    string Title,
    string Status,
    bool Loading,
    bool CanLoad,
    IReadOnlyList<string> Warnings,
    IReadOnlyList<RemoteRow> Summary,
    string RunwayNote,
    string ProcedureStatus,
    RemoteRunwayPick Departure,
    RemoteProcedurePick Sid,
    RemoteRunwayPick Arrival,
    RemoteProcedurePick Star,
    RemoteProcedurePick Approach,
    IReadOnlyList<RemoteFix> Fixes);

/// <summary>
/// El planificador de pushback para el móvil: si se ofrece, el automático, los valores, el resultado y la línea que se
/// dibuja en el radar. <paramref name="Level"/> es <c>ok</c>, <c>warn</c> o <c>bad</c>.
/// <paramref name="Hdg"/> es el rumbo del avión al final de <paramref name="Path"/> (el móvil lo dibuja ahí para arrastrarlo).
/// </summary>
public sealed record RemotePushView(
    bool Can,
    string? Auto,
    bool Open,
    string Turn,
    int Len,
    int Deg,
    int Rad,
    int End,
    string Length,
    string Heading,
    string Cardinal,
    string Status,
    string Level,
    bool CanStart,
    bool CanEdit,
    bool Pushing,
    bool Done,
    double Progress,
    string Crew,
    IReadOnlyList<GeoPoint> Path,
    double Hdg = 0);

/// <summary>Un ajuste rápido: <paramref name="Kind"/> es <c>bool</c>, <c>choice</c> (con opciones) o <c>num</c> (con rango).</summary>
public sealed record RemoteSetting(
    string Key,
    string Group,
    string Label,
    string Kind,
    string Value,
    IReadOnlyList<string>? Options = null,
    int Min = 0,
    int Max = 0,
    int Step = 1);

/// <summary>
/// Los mensajes de la parte D de la segunda pantalla: <c>{"t": tipo, "d": datos}</c>. Fuera del ciclo del motor: se
/// arman en la interfaz y se mandan solo si cambiaron.
/// </summary>
public static class RemotePanelFeed
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private sealed record Envelope<TData>(string T, TData? D);

    /// <summary>El aviso abierto y el aviso corto (cualquiera puede faltar).</summary>
    public static byte[] Alert(RemoteNotice? notice, RemoteToast? toast) =>
        JsonSerializer.SerializeToUtf8Bytes(new Envelope<object>("alert", new { notice, toast }), Options);

    public static byte[] FlightPlan(RemoteFlightPlanView view) => Wrap("fplan", view);

    /// <summary>El pushback, o null si no hay nada que ofrecer.</summary>
    public static byte[] Pushback(RemotePushView? view) => Wrap("push", view);

    public static byte[] Settings(IReadOnlyList<RemoteSetting> settings) => Wrap("cfg", settings);

    private static byte[] Wrap<T>(string type, T? data) => JsonSerializer.SerializeToUtf8Bytes(new Envelope<T>(type, data), Options);
}
