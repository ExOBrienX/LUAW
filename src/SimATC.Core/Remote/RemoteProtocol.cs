using System.Security.Cryptography;
using System.Text;

namespace SimATC.Core.Remote;

/// <summary>Una petición HTTP de la segunda pantalla (RF-44b): solo lo que el servidor necesita mirar.</summary>
public sealed record RemoteRequest(string Method, string Path, string? Key, bool WantsWebSocket, string? WebSocketKey)
{
    public string? Host { get; init; }
    public string? UserAgent { get; init; }
}

/// <summary>
/// Lo puro del servidor de la segunda pantalla (RF-44b, ADR-220): leer la cabecera HTTP, la clave de acceso y el saludo
/// del WebSocket (RFC 6455). El servidor (en la App) solo mueve bytes; aquí queda lo que se prueba sin red.
/// </summary>
public static class RemoteProtocol
{
    /// <summary>Puerto por defecto (el del EFB es 47110).</summary>
    public const int DefaultPort = 47111;

    /// <summary>Tamaño máximo de la cabecera de una petición: más es un cliente raro y se corta.</summary>
    public const int MaxHeaderBytes = 8 * 1024;

    /// <summary>Largo de la clave secreta (letras y números sin los que se confunden: 0/O, 1/I/L).</summary>
    public const int KeyLength = 10;

    private const string KeyAlphabet = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";
    private const string WebSocketGuid = "258EAFA5-E914-47DA-95CA-C5AB0DC85B11";

    /// <summary>Una clave nueva al azar (criptográfico).</summary>
    public static string NewKey()
    {
        Span<char> chars = stackalloc char[KeyLength];
        for (var i = 0; i < chars.Length; i++)
            chars[i] = KeyAlphabet[RandomNumberGenerator.GetInt32(KeyAlphabet.Length)];
        return new string(chars);
    }

    /// <summary>Compara la clave recibida con la esperada en tiempo constante (no da pistas por el tiempo de respuesta).</summary>
    public static bool KeyMatches(string? given, string expected)
    {
        if (given is null || expected.Length == 0)
            return false;
        return CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(given), Encoding.UTF8.GetBytes(expected));
    }

    /// <summary>Índice donde termina la cabecera (después de la línea vacía), o -1 si aún no llega entera.</summary>
    public static int HeaderEnd(ReadOnlySpan<byte> data)
    {
        var i = data.IndexOf("\r\n\r\n"u8);
        return i < 0 ? -1 : i + 4;
    }

    /// <summary>Lee la cabecera HTTP (ASCII). Null si no es una petición válida.</summary>
    public static RemoteRequest? Parse(ReadOnlySpan<byte> header)
    {
        var text = Encoding.ASCII.GetString(header);
        var lines = text.Split("\r\n");
        var first = lines[0].Split(' ');
        if (first.Length != 3 || !first[2].StartsWith("HTTP/1.", StringComparison.Ordinal))
            return null;
        var target = first[1];
        var q = target.IndexOf('?');
        var path = q < 0 ? target : target[..q];
        string? key = null;
        if (q >= 0)
        {
            foreach (var pair in target[(q + 1)..].Split('&'))
            {
                var eq = pair.IndexOf('=');
                if (eq > 0 && pair[..eq] == "k")
                    key = Uri.UnescapeDataString(pair[(eq + 1)..]);
            }
        }
        string? upgrade = null, wsKey = null, host = null, agent = null;
        for (var i = 1; i < lines.Length; i++)
        {
            var colon = lines[i].IndexOf(':');
            if (colon <= 0)
                continue;
            var name = lines[i][..colon].Trim();
            var value = lines[i][(colon + 1)..].Trim();
            if (name.Equals("Upgrade", StringComparison.OrdinalIgnoreCase))
                upgrade = value;
            else if (name.Equals("Sec-WebSocket-Key", StringComparison.OrdinalIgnoreCase))
                wsKey = value;
            else if (name.Equals("Host", StringComparison.OrdinalIgnoreCase))
                host = value;
            else if (name.Equals("User-Agent", StringComparison.OrdinalIgnoreCase))
                agent = value;
        }
        var ws = upgrade is not null && upgrade.Equals("websocket", StringComparison.OrdinalIgnoreCase) && wsKey is { Length: > 0 };
        return new RemoteRequest(first[0], path, key, ws, ws ? wsKey : null) { Host = host, UserAgent = agent };
    }

    /// <summary>
    /// ¿Es la EFB o la barra del simulador de este mismo PC (ADR-234)? Solo a ellas se les da la página con la clave puesta. Una
    /// web cualquiera abierta en el PC no puede: su navegador no se identifica como el del simulador ni puede leer la respuesta.
    /// </summary>
    public static bool IsSimulator(RemoteRequest request, bool fromThisPc) =>
        fromThisPc && request.UserAgent?.Contains("CoherentGT", StringComparison.Ordinal) == true
        && request.Host?.StartsWith("127.0.0.1:", StringComparison.Ordinal) == true;

    /// <summary>El valor de Sec-WebSocket-Accept para la clave del cliente (RFC 6455 §4.2.2).</summary>
    public static string AcceptKey(string webSocketKey) =>
        Convert.ToBase64String(SHA1.HashData(Encoding.ASCII.GetBytes(webSocketKey + WebSocketGuid)));

    /// <summary>La respuesta que acepta el WebSocket.</summary>
    public static byte[] SwitchingProtocols(string webSocketKey) => Encoding.ASCII.GetBytes(
        "HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\n" +
        $"Sec-WebSocket-Accept: {AcceptKey(webSocketKey)}\r\n\r\n");

    /// <summary>Una respuesta HTTP completa con cuerpo (la conexión se cierra después).</summary>
    public static byte[] Response(int status, string reason, string contentType, ReadOnlySpan<byte> body)
    {
        var head = Encoding.ASCII.GetBytes(
            $"HTTP/1.1 {status} {reason}\r\nContent-Type: {contentType}\r\nContent-Length: {body.Length}\r\n" +
            "Cache-Control: no-store\r\nX-Content-Type-Options: nosniff\r\nConnection: close\r\n\r\n");
        var all = new byte[head.Length + body.Length];
        head.CopyTo(all, 0);
        body.CopyTo(all.AsSpan(head.Length));
        return all;
    }

    /// <summary>
    /// Orden de las direcciones del PC para el QR (menor primero): wifi con puerta de enlace, cable con puerta de enlace, wifi
    /// sin salida, el resto. Hay routers que no dejan pasar del wifi al cable (visto en el de Marco, 2026-12-08).
    /// </summary>
    public static int AddressRank(bool hasGateway, bool wireless) => (hasGateway, wireless) switch
    {
        (true, true) => 0,
        (true, false) => 1,
        (false, true) => 2,
        _ => 3,
    };

    /// <summary>La dirección que se abre en el móvil (la del QR).</summary>
    public static string Url(string host, int port, string key) => $"http://{host}:{port}/?k={key}";
}
