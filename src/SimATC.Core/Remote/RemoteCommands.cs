using System.Globalization;
using System.Text.Json;
using SimATC.Core.Geo;

namespace SimATC.Core.Remote;

/// <summary>Una orden del móvil ya validada (RF-44b, ADR-220).</summary>
public sealed record RemoteCommand(string Name, string Value);

/// <summary>
/// Lista cerrada de lo que el móvil puede hacer en LUAW (ADR-220, partes B y C). Todo lo demás se descarta: el móvil solo
/// mira, salvo estas órdenes, que LUAW ejecuta como si se hubieran hecho en el PC.
/// </summary>
public static class RemoteCommands
{
    /// <summary>Más grande que esto no es una orden válida (se descarta sin leerla). Cabe un mensaje de 200 letras con acentos.</summary>
    public const int MaxBytes = 1024;

    /// <summary>Largo máximo del mensaje escrito en el móvil.</summary>
    public const int MaxSayChars = 200;

    /// <summary>Modo de comunicación: Text, Voice o Copilot.</summary>
    public const string Mode = "mode";

    /// <summary>Enviar un mensaje escrito, como el campo de la radio del PC.</summary>
    public const string Say = "say";

    /// <summary>Sintonizar lo que LUAW ofrece ahora: <see cref="TuneStep"/>, <see cref="TuneAtis"/> o <see cref="TuneNext"/>.</summary>
    public const string Tune = "tune";

    /// <summary>Poner el código de la autorización en el transpondedor (valor <see cref="SquawkClearance"/>).</summary>
    public const string Squawk = "squawk";

    /// <summary>Panel del PC: <see cref="PanelRadar"/> o <see cref="PanelComms"/>.</summary>
    public const string Panel = "panel";

    /// <summary>Contestar el aviso abierto (parte D): <c>p:&lt;id&gt;</c> (botón principal) o <c>s:&lt;id&gt;</c> (secundario).</summary>
    public const string Notice = "notice";

    /// <summary>Elegir en el panel del plan: <c>campo|opción</c>, con el campo de <see cref="PickFields"/> y una opción que LUAW ofreció.</summary>
    public const string Pick = "pick";

    /// <summary>Acciones del panel del plan: <see cref="PlanSimBrief"/>, <see cref="PlanReload"/> o <see cref="PlanClear"/>.</summary>
    public const string PlanAction = "plan";

    /// <summary>Pushback manual: abrir, iniciar, detener, restablecer, la cola (left/straight/right) o un valor (<c>len=20</c>).</summary>
    public const string Push = "push";

    /// <summary>Un ajuste rápido: <c>clave|valor</c>, con la clave de <see cref="SettingKeys"/>.</summary>
    public const string Set = "set";

    public const string PlanSimBrief = "simbrief", PlanReload = "reload", PlanClear = "clear";

    /// <summary>Lo que se puede elegir en el panel del plan: pistas, SID, STAR, aproximación y sus transiciones.</summary>
    public static readonly string[] PickFields = ["deprwy", "sid", "sidtr", "arrrwy", "star", "startr", "appr", "apprtr"];

    /// <summary>Los ajustes que el móvil puede cambiar (lo de instalar, rutas, teclas e idioma queda en el PC).</summary>
    public static readonly string[] SettingKeys =
    [
        "voice", "volume", "sound", "traffic", "autotraffic", "strict", "approach", "planrwy", "tuneradio", "standby",
        "readbacks", "routine", "rescue", "tunecom", "askclr", "askpush", "asktaxi", "askready",
    ];

    /// <summary>Acciones del pushback sin valor.</summary>
    public static readonly string[] PushActions = ["open", "start", "stop", "reset", "left", "straight", "right", "close"];

    /// <summary>Pushback manual arrastrado en el móvil: <c>to=lat,lon,rumbo</c> (dónde queda el avión y hacia dónde mira).</summary>
    public const string PushTo = "to";

    /// <summary>Valores del pushback (en metros o grados, enteros): tramo recto, giro, radio y tramo final.</summary>
    public static readonly string[] PushValues = ["len", "deg", "rad", "end"];

    /// <summary>Largo máximo de una opción o un valor elegido en el móvil.</summary>
    public const int MaxOptionChars = 80;

    public const string TuneStep = "step", TuneAtis = "atis", TuneNext = "next", SquawkClearance = "clearance";
    public const string PanelRadar = "radar", PanelComms = "comms";

    private static readonly string[] Modes = [nameof(CommsMode.Text), nameof(CommsMode.Voice), nameof(CommsMode.Copilot)];
    private static readonly string[] Tunes = [TuneStep, TuneAtis, TuneNext];
    private static readonly string[] Panels = [PanelRadar, PanelComms];

    /// <summary>La orden si es <c>{"cmd": "...", "value": "..."}</c> y está en la lista; si no, null.</summary>
    public static RemoteCommand? Parse(ReadOnlySpan<byte> json)
    {
        if (json.Length == 0 || json.Length > MaxBytes)
            return null;
        try
        {
            var reader = new Utf8JsonReader(json);
            using var doc = JsonDocument.ParseValue(ref reader);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("cmd", out var cmd) || cmd.ValueKind != JsonValueKind.String
                || !root.TryGetProperty("value", out var value) || value.ValueKind != JsonValueKind.String)
                return null;
            var name = cmd.GetString();
            var v = value.GetString() ?? "";
            return name switch
            {
                Mode when Array.IndexOf(Modes, v) >= 0 => new RemoteCommand(Mode, v),
                Say when CleanSay(v) is { } text => new RemoteCommand(Say, text),
                Tune when Array.IndexOf(Tunes, v) >= 0 => new RemoteCommand(Tune, v),
                Squawk when v == SquawkClearance => new RemoteCommand(Squawk, v),
                Panel when Array.IndexOf(Panels, v) >= 0 => new RemoteCommand(Panel, v),
                Notice when IsNoticeAnswer(v) => new RemoteCommand(Notice, v),
                Pick when IsKeyed(v, PickFields) => new RemoteCommand(Pick, v),
                PlanAction when v is PlanSimBrief or PlanReload or PlanClear => new RemoteCommand(PlanAction, v),
                Push when IsPush(v) => new RemoteCommand(Push, v),
                Set when IsKeyed(v, SettingKeys) => new RemoteCommand(Set, v),
                _ => null,
            };
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary><c>p:123</c> o <c>s:123</c>: qué botón y de qué aviso (un aviso ya cerrado no se contesta).</summary>
    private static bool IsNoticeAnswer(string v)
    {
        if (v.Length is < 3 or > 11 || v[1] != ':' || v[0] is not ('p' or 's'))
            return false;
        for (var i = 2; i < v.Length; i++)
        {
            if (!char.IsAsciiDigit(v[i]))
                return false;
        }
        return true;
    }

    /// <summary><c>clave|valor</c> con una clave de la lista y un valor corto sin caracteres de control.</summary>
    private static bool IsKeyed(string v, string[] keys)
    {
        var bar = v.IndexOf('|');
        if (bar <= 0 || Array.IndexOf(keys, v[..bar]) < 0)
            return false;
        var value = v[(bar + 1)..];
        if (value.Length is 0 or > MaxOptionChars)
            return false;
        foreach (var c in value)
        {
            if (char.IsControl(c))
                return false;
        }
        return true;
    }

    /// <summary>Una acción del pushback o <c>valor=entero</c> (0 a 360).</summary>
    private static bool IsPush(string v)
    {
        if (Array.IndexOf(PushActions, v) >= 0)
            return true;
        if (v.StartsWith(PushTo + "=", StringComparison.Ordinal))
            return TryParsePushTo(v[(PushTo.Length + 1)..], out _, out _);
        var eq = v.IndexOf('=');
        return eq > 0 && Array.IndexOf(PushValues, v[..eq]) >= 0
               && int.TryParse(v.AsSpan(eq + 1), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var n)
               && n <= 360;
    }

    /// <summary>
    /// <c>lat,lon,rumbo</c> en grados con punto decimal: latitud ±90, longitud ±180, rumbo 0 a 360. Nada más (ni espacios ni
    /// exponentes ni NaN), para que el móvil solo pueda mover el avión final del planificador.
    /// </summary>
    public static bool TryParsePushTo(string raw, out GeoPoint at, out double headingDeg)
    {
        at = default;
        headingDeg = 0;
        var parts = raw.Split(',');
        if (raw.Length > 40 || parts.Length != 3)
            return false;
        const NumberStyles style = NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint;
        if (!double.TryParse(parts[0], style, CultureInfo.InvariantCulture, out var lat) || !double.TryParse(parts[1], style, CultureInfo.InvariantCulture, out var lon)
            || !double.TryParse(parts[2], style, CultureInfo.InvariantCulture, out var hdg))
            return false;
        if (!double.IsFinite(lat) || !double.IsFinite(lon) || !double.IsFinite(hdg) || Math.Abs(lat) > 90 || Math.Abs(lon) > 180 || hdg is < 0 or > 360)
            return false;
        at = new GeoPoint(lat, lon);
        headingDeg = hdg;
        return true;
    }

    /// <summary>Separa <c>clave|valor</c> (o <c>clave=valor</c>) de una orden ya validada.</summary>
    public static (string Key, string Value) Split(string value, char separator = '|')
    {
        var i = value.IndexOf(separator);
        return i < 0 ? (value, "") : (value[..i], value[(i + 1)..]);
    }

    /// <summary>El mensaje sin espacios de más, o null si está vacío, es muy largo o trae caracteres de control.</summary>
    private static string? CleanSay(string v)
    {
        var text = v.Trim();
        if (text.Length == 0 || text.Length > MaxSayChars)
            return null;
        foreach (var c in text)
        {
            if (char.IsControl(c))
                return null;
        }
        return text;
    }

    /// <summary>El estado que muestra el móvil: el modo de comunicación y el panel del PC (radar o comms; otro, null).</summary>
    public static byte[] State(CommsMode mode, string? panel = null)
    {
        var d = new Dictionary<string, string> { ["t"] = "state", ["mode"] = mode.ToString() };
        if (panel is PanelRadar or PanelComms)
            d["panel"] = panel;
        return JsonSerializer.SerializeToUtf8Bytes(d);
    }
}
