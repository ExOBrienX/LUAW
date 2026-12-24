using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Reflection;
using System.Text;
using SimATC.Core.Text;

namespace SimATC.Core.Remote;

/// <summary>
/// Servidor de la segunda pantalla (RF-44b, ADR-220): sirve la página del móvil y un WebSocket con el radar y la radio en la
/// red local. Hecho con TcpListener y <see cref="WebSocket.CreateFromStream(Stream, bool, string?, TimeSpan)"/>, sin
/// HttpListener (que pide permisos de administrador para escuchar fuera de 127.0.0.1) ni ASP.NET (más peso en el zip).
/// Sin la clave no se abre el WebSocket. Cada cliente recibe lo último publicado cada <see cref="SendIntervalMs"/> ms.
/// </summary>
public sealed class RemoteScreenServer : IDisposable
{
    public const int SendIntervalMs = 500;

    private readonly Action<string> _log;
    private readonly string _key;
    private readonly IPAddress _bind;
    private readonly string? _mapFile;
    private byte[]? _map;
    private readonly CancellationTokenSource _cts = new();
    private TcpListener? _listener;
    // Canales con lo último publicado, en el orden en que se mandan (lo fijo antes que el radar, que cambia siempre).
    private const int ChannelState = 0, ChannelRadio = 1, ChannelSay = 2, ChannelAirports = 3, ChannelPlan = 4, ChannelRadar = 5,
        ChannelAlert = 6, ChannelFlightPlan = 7, ChannelPush = 8, ChannelSettings = 9;
    private readonly byte[][] _channels = [[], [], [], [], [], [], [], [], [], []];
    private readonly int[] _versions = new int[10];
    private readonly Dictionary<string, (byte[] Body, string Type)> _files = new(StringComparer.Ordinal);
    private int _clients;
    private static byte[]? _page;

    /// <param name="bind">Dónde escuchar: todas las interfaces (el móvil) o 127.0.0.1 (tests, sin aviso del firewall).</param>
    /// <param name="mapFile">El mapa base (costas y fronteras, JSON), o null si no hay.</param>
    public RemoteScreenServer(string key, Action<string> log, IPAddress? bind = null, string? mapFile = null)
    {
        _key = key;
        _log = log;
        _bind = bind ?? IPAddress.Any;
        _mapFile = mapFile;
    }

    public int Port { get; private set; }

    public bool Running => _listener is not null;

    /// <summary>Móviles conectados ahora.</summary>
    public int Clients => Volatile.Read(ref _clients);

    /// <summary>Escucha en todas las interfaces; si el puerto está ocupado prueba los siguientes.</summary>
    public bool Start(int firstPort = RemoteProtocol.DefaultPort)
    {
        for (var port = firstPort; port < firstPort + 10; port++)
        {
            try
            {
                // Exclusivo: Windows deja que otro programa escuche en 127.0.0.1 en el mismo puerto y tape al de LUAW (pasó con el Probe).
                var l = new TcpListener(_bind, port) { ExclusiveAddressUse = true };
                l.Start();
                _listener = l;
                Port = port;
                _ = Task.Run(AcceptLoopAsync);
                _log(Tr.F("Segunda pantalla: escuchando en el puerto {0}.", port));
                return true;
            }
            catch (SocketException)
            {
            }
        }
        _log(Tr.T("Segunda pantalla sin servidor: los puertos están ocupados."));
        return false;
    }

    /// <summary>El radar más reciente (se copia: puede llegar un búfer reutilizado).</summary>
    public void PublishRadar(ReadOnlyMemory<byte> json) => Publish(ChannelRadar, json);

    /// <summary>La radio más reciente (se copia).</summary>
    public void PublishRadio(ReadOnlyMemory<byte> json) => Publish(ChannelRadio, json);

    /// <summary>"Qué decir ahora" y los botones de la radio (ADR-220 parte C).</summary>
    public void PublishSay(ReadOnlyMemory<byte> json) => Publish(ChannelSay, json);

    /// <summary>Los aeropuertos del vuelo (calles, pistas, puestos): cambia solo al cargar otro aeropuerto o plan.</summary>
    public void PublishAirports(ReadOnlyMemory<byte> json) => PublishIfChanged(ChannelAirports, json);

    /// <summary>El plan y lo que pinta el radar encima (pistas en uso, procedimientos, rodaje): cambia poco.</summary>
    public void PublishPlan(ReadOnlyMemory<byte> json) => PublishIfChanged(ChannelPlan, json);

    /// <summary>El aviso abierto en el PC y el aviso corto (ADR-220 parte D).</summary>
    public void PublishAlert(ReadOnlyMemory<byte> json) => Publish(ChannelAlert, json);

    /// <summary>El panel Plan de vuelo (parte D).</summary>
    public void PublishFlightPlan(ReadOnlyMemory<byte> json) => Publish(ChannelFlightPlan, json);

    /// <summary>El planificador de pushback (parte D).</summary>
    public void PublishPush(ReadOnlyMemory<byte> json) => Publish(ChannelPush, json);

    /// <summary>Los ajustes rápidos (parte D).</summary>
    public void PublishSettings(ReadOnlyMemory<byte> json) => Publish(ChannelSettings, json);

    /// <summary>El estado de los controles del móvil (modo de comunicación).</summary>
    public void PublishState(ReadOnlyMemory<byte> json) => Publish(ChannelState, json);

    /// <summary>
    /// Una orden válida del móvil (solo las de <see cref="RemoteCommands"/>). Llega en un hilo del servidor: quien la
    /// atiende la pasa al hilo de la interfaz.
    /// </summary>
    public event Action<RemoteCommand>? CommandReceived;

    /// <summary>Un archivo fijo que la página pide sin clave (las siluetas de los aviones). Llamar antes de <see cref="Start"/>.</summary>
    public void AddFile(string path, byte[] body, string contentType) => _files[path] = (body, contentType);

    private void Publish(int channel, ReadOnlyMemory<byte> json)
    {
        Volatile.Write(ref _channels[channel], json.ToArray());
        Interlocked.Increment(ref _versions[channel]);
    }

    /// <summary>Lo que obliga a rehacer el mapa entero se envía solo si es distinto: el plan llegaba igual cada segundo.</summary>
    private void PublishIfChanged(int channel, ReadOnlyMemory<byte> json)
    {
        if (Volatile.Read(ref _channels[channel]) is not { } last || !json.Span.SequenceEqual(last))
            Publish(channel, json);
    }

    /// <summary>
    /// Las direcciones IPv4 de este PC en la red local, la más probable primero: wifi con puerta de enlace (el móvil
    /// siempre está en wifi y hay routers que no dejan pasar del wifi al cable), después cable con puerta de enlace y al
    /// final las sin salida (adaptadores virtuales, VPN).
    /// </summary>
    public static IReadOnlyList<string> LocalAddresses()
    {
        var found = new List<(string Ip, int Rank)>();
        foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (nic.OperationalStatus != OperationalStatus.Up || nic.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel)
                continue;
            var props = nic.GetIPProperties();
            var gateway = props.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any));
            foreach (var a in props.UnicastAddresses)
            {
                if (a.Address.AddressFamily != AddressFamily.InterNetwork || IPAddress.IsLoopback(a.Address))
                    continue;
                var ip = a.Address.ToString();
                if (ip.StartsWith("169.254.", StringComparison.Ordinal))
                    continue;
                found.Add((ip, RemoteProtocol.AddressRank(gateway, nic.NetworkInterfaceType == NetworkInterfaceType.Wireless80211)));
            }
        }
        return found.OrderBy(f => f.Rank).Select(f => f.Ip).Distinct().ToList();
    }

    private async Task AcceptLoopAsync()
    {
        while (!_cts.IsCancellationRequested && _listener is { } listener)
        {
            TcpClient client;
            try
            {
                client = await listener.AcceptTcpClientAsync(_cts.Token).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is SocketException or ObjectDisposedException or OperationCanceledException or InvalidOperationException)
            {
                return;
            }
            _ = Task.Run(() => HandleAsync(client));
        }
    }

    private async Task HandleAsync(TcpClient client)
    {
        using (client)
        {
            client.NoDelay = true;
            var stream = client.GetStream();
            try
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token);
                timeout.CancelAfter(TimeSpan.FromSeconds(10));
                var buffer = new byte[RemoteProtocol.MaxHeaderBytes];
                var read = 0;
                var end = -1;
                while (end < 0 && read < buffer.Length)
                {
                    var n = await stream.ReadAsync(buffer.AsMemory(read), timeout.Token).ConfigureAwait(false);
                    if (n == 0)
                        return;
                    read += n;
                    end = RemoteProtocol.HeaderEnd(buffer.AsSpan(0, read));
                }
                if (end < 0 || RemoteProtocol.Parse(buffer.AsSpan(0, end)) is not { Method: "GET" } req)
                {
                    await WriteAsync(stream, RemoteProtocol.Response(400, "Bad Request", "text/plain", "Bad request"u8)).ConfigureAwait(false);
                    return;
                }
                if (req.Path == "/ws" && req.WantsWebSocket)
                {
                    if (!RemoteProtocol.KeyMatches(req.Key, _key))
                    {
                        await WriteAsync(stream, RemoteProtocol.Response(403, "Forbidden", "text/plain", "Wrong key"u8)).ConfigureAwait(false);
                        return;
                    }
                    await WriteAsync(stream, RemoteProtocol.SwitchingProtocols(req.WebSocketKey!)).ConfigureAwait(false);
                    using var ws = WebSocket.CreateFromStream(stream, isServer: true, subProtocol: null, keepAliveInterval: TimeSpan.FromSeconds(20));
                    await ServeAsync(ws).ConfigureAwait(false);
                    return;
                }
                if (req.Path == "/map.json" && RemoteProtocol.KeyMatches(req.Key, _key) && Map() is { } map)
                {
                    await WriteAsync(stream, RemoteProtocol.Response(200, "OK", "application/json", map)).ConfigureAwait(false);
                    return;
                }
                if (_files.TryGetValue(req.Path, out var file))
                {
                    await WriteAsync(stream, RemoteProtocol.Response(200, "OK", file.Type, file.Body)).ConfigureAwait(false);
                    return;
                }
                if (req.Path == "/efb")
                {
                    var here = client.Client.RemoteEndPoint is IPEndPoint { Address: var from } && IPAddress.IsLoopback(from);
                    await WriteAsync(stream, RemoteProtocol.IsSimulator(req, here)
                        ? RemoteProtocol.Response(200, "OK", "text/html; charset=utf-8", SimulatorPage())
                        : RemoteProtocol.Response(403, "Forbidden", "text/plain", "Simulator only"u8)).ConfigureAwait(false);
                    return;
                }
                if (req.Path is "/" or "/index.html")
                {
                    await WriteAsync(stream, RemoteProtocol.Response(200, "OK", "text/html; charset=utf-8", Page())).ConfigureAwait(false);
                    return;
                }
                await WriteAsync(stream, RemoteProtocol.Response(404, "Not Found", "text/plain", "Not found"u8)).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is IOException or SocketException or WebSocketException or OperationCanceledException or ObjectDisposedException)
            {
                // El móvil se fue (pantalla apagada, cambió de red): normal.
            }
        }
    }

    private Task WriteAsync(NetworkStream stream, byte[] bytes) => stream.WriteAsync(bytes, _cts.Token).AsTask();

    private async Task ServeAsync(WebSocket ws)
    {
        Interlocked.Increment(ref _clients);
        _log(Tr.T("Segunda pantalla: móvil conectado."));
        // Lo que manda el móvil: solo órdenes de la lista cerrada (RemoteCommands); lo demás se descarta. También avisa el cierre.
        var receive = Task.Run(async () =>
        {
            var tmp = new byte[RemoteCommands.MaxBytes];
            var length = 0;
            var tooBig = false;
            while (ws.State == WebSocketState.Open)
            {
                var r = await ws.ReceiveAsync(tmp.AsMemory(length), _cts.Token).ConfigureAwait(false);
                if (r.MessageType == WebSocketMessageType.Close)
                    break;
                length += r.Count;
                if (length >= tmp.Length && !r.EndOfMessage)
                {
                    tooBig = true;
                    length = 0;
                }
                if (!r.EndOfMessage)
                    continue;
                if (!tooBig && r.MessageType == WebSocketMessageType.Text && RemoteCommands.Parse(tmp.AsSpan(0, length)) is { } command)
                {
                    try
                    {
                        CommandReceived?.Invoke(command);
                    }
                    catch (Exception ex)
                    {
                        _log(Tr.F("Segunda pantalla: la orden {0} falló ({1}).", command.Name, ex.Message));
                    }
                }
                length = 0;
                tooBig = false;
            }
        });
        try
        {
            var sent = new int[_versions.Length];
            Array.Fill(sent, -1);
            while (ws.State == WebSocketState.Open && !_cts.IsCancellationRequested && !receive.IsCompleted)
            {
                for (var c = 0; c < sent.Length; c++)
                {
                    var v = Volatile.Read(ref _versions[c]);
                    if (v != sent[c] && Volatile.Read(ref _channels[c]) is { Length: > 0 } msg)
                    {
                        await ws.SendAsync(msg, WebSocketMessageType.Text, true, _cts.Token).ConfigureAwait(false);
                        sent[c] = v;
                    }
                }
                await Task.Delay(SendIntervalMs, _cts.Token).ConfigureAwait(false);
            }
        }
        catch (Exception ex) when (ex is WebSocketException or OperationCanceledException or IOException or ObjectDisposedException)
        {
        }
        finally
        {
            // El móvil cerró bien (cambió de página): se le contesta el cierre para que no vea un corte.
            if (ws.State == WebSocketState.CloseReceived)
            {
                try
                {
                    await ws.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, CancellationToken.None).ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is WebSocketException or IOException or ObjectDisposedException)
                {
                }
            }
            Interlocked.Decrement(ref _clients);
            _log(Tr.T("Segunda pantalla: móvil desconectado."));
        }
    }

    /// <summary>El mapa base, leído una vez (null si no hay archivo).</summary>
    private byte[]? Map()
    {
        if (_map is not null || _mapFile is null)
            return _map;
        try
        {
            return _map = File.ReadAllBytes(_mapFile);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>La página del móvil (recurso incrustado, se lee una vez).</summary>
    private static byte[] Page()
    {
        if (_page is { } p)
            return p;
        using var s = typeof(RemoteScreenServer).Assembly.GetManifestResourceStream("SimATC.Core.Remote.remote.html")
            ?? throw new InvalidOperationException("Falta la página de la segunda pantalla.");
        using var ms = new MemoryStream();
        s.CopyTo(ms);
        return _page = ms.ToArray();
    }

    /// <summary>La misma página con la clave y el idioma de LUAW puestos: en la EFB no hay QR que escanear (ADR-234).</summary>
    private byte[] SimulatorPage()
    {
        var html = Encoding.UTF8.GetString(Page());
        var at = html.IndexOf("<script>", StringComparison.Ordinal);
        return Encoding.UTF8.GetBytes(html.Insert(at, $"<script>window.LUAW = {{ key: \"{_key}\", lang: \"{(Tr.IsSpanish ? "es" : "en")}\" }};</script>\n"));
    }

    public void Dispose()
    {
        _cts.Cancel();
        _listener?.Stop();
        _listener = null;
        _cts.Dispose();
    }
}
