using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using QRCoder;

using SimATC.App.Radar;
using SimATC.Core;
using SimATC.Core.Airports;
using SimATC.Core.Geo;

using SimATC.Core.Remote;
using SimATC.Core.Text;

namespace SimATC.App.ViewModels;

/// <summary>
/// Segunda pantalla en el móvil o la tablet (RF-44b, ADR-220): interruptor en Configuración, QR con la dirección y la clave,
/// y lo que se manda (el mismo radar del EFB y el chat de la radio). Sin móvil conectado no se arma nada.
/// </summary>
public sealed partial class MainWindowViewModel
{
    private RemoteScreenServer? _remote;
    private readonly RemoteRadioFeed _remoteRadio = new();
    private readonly List<RemoteLine> _remoteLines = [];
    private (object? Channel, int Count, object? Last, string Station, string Freq, string? Phase) _remoteRadioSig;
    private int _remoteClientsShown = -1;
    // Lo último mandado del mapa (por referencia: las listas del radar se reemplazan enteras al cambiar).
    private (object? Airport, object? Others) _remoteAirportsSig;
    private (object? Plan, object? Procs, object? Arr, object? Dep, object? Flow, object? Route, GeoPoint? Hold, double Ta) _remotePlanSig;
    private (CommsMode Mode, string Panel)? _remoteStateSent;
    private byte[]? _remoteSaySent;
    private static readonly string[] SpriteNames = ["light", "turboprop", "bizjet", "narrow", "wide", "quad"];

    /// <summary>La dirección que abre el móvil (la del QR), o null si está apagada.</summary>
    [ObservableProperty]
    public partial string? RemoteUrl { get; private set; }

    /// <summary>El QR de <see cref="RemoteUrl"/>.</summary>
    [ObservableProperty]
    public partial Bitmap? RemoteQr { get; private set; }

    /// <summary>Estado en una línea: escuchando, móviles conectados o el error.</summary>
    [ObservableProperty]
    public partial string RemoteStatus { get; private set; } = "";

    /// <summary>Las otras direcciones del PC (si el QR no abre: hay routers que no pasan del wifi al cable), o null.</summary>
    [ObservableProperty]
    public partial string? RemoteAlternatives { get; private set; }

    public bool RemoteScreen
    {
        get => _settings.RemoteScreen;
        set
        {
            var key = _settings.RemoteKey is { Length: > 0 } k ? k : RemoteProtocol.NewKey();
            Change(_settings with { RemoteScreen = value, RemoteKey = key }, nameof(RemoteScreen));
            ApplyRemote();
        }
    }

    private void InitRemote() => ApplyRemote();

    /// <summary>Enciende o apaga el servidor según la configuración.</summary>
    private void ApplyRemote()
    {
        _remote?.Dispose();
        _remote = null;
        RemoteUrl = null;
        RemoteQr = null;
        RemoteAlternatives = null;
        _remoteClientsShown = -1;
        if (!_settings.RemoteScreen || _settings.RemoteKey is not { Length: > 0 } key)
        {
            RemoteStatus = "";
            return;
        }
        var server = new RemoteScreenServer(key, Log, mapFile: SimATC.Core.Geo.WorldMap.DefaultPath);
        AddSprites(server);
        // Órdenes del móvil (lista cerrada): se aplican en el hilo de la interfaz, como si se tocara el botón.
        server.CommandReceived += c => Avalonia.Threading.Dispatcher.UIThread.Post(() => OnRemoteCommand(c));
        if (!server.Start())
        {
            server.Dispose();
            RemoteStatus = Tr.T("No se pudo abrir: los puertos están ocupados.");
            return;
        }
        _remote = server;
        _remoteRadioSig = default;
        _remoteAirportsSig = default;
        _remotePlanSig = default;
        _remoteStateSent = null;
        _remoteSaySent = null;
        ResetRemotePanels();
        var hosts = RemoteScreenServer.LocalAddresses();
        if (hosts.Count == 0)
        {
            RemoteStatus = Tr.T("Este PC no está conectado a una red local.");
            return;
        }
        RemoteUrl = RemoteProtocol.Url(hosts[0], server.Port, key);
        RemoteQr = MakeQr(RemoteUrl);
        RemoteAlternatives = hosts.Count > 1
            ? Tr.T("Si no abre, prueba con:") + "\n" + string.Join("\n", hosts.Skip(1).Select(h => RemoteProtocol.Url(h, server.Port, key)))
            : null;
        UpdateRemoteStatus();
    }

    /// <summary>Cambia la clave: los móviles conectados se desconectan y hay que escanear el QR nuevo.</summary>
    [RelayCommand]
    private void NewRemoteKey()
    {
        Change(_settings with { RemoteKey = RemoteProtocol.NewKey() }, nameof(RemoteScreen));
        ApplyRemote();
    }

    private static Bitmap MakeQr(string text)
    {
        using var gen = new QRCodeGenerator();
        using var data = gen.CreateQrCode(text, QRCodeGenerator.ECCLevel.M);
        var png = new PngByteQRCode(data).GetGraphic(8, [0, 0, 0, 255], [255, 255, 255, 255]);
        using var ms = new MemoryStream(png);
        return new Bitmap(ms);
    }

    private void UpdateRemoteStatus()
    {
        var n = _remote?.Clients ?? 0;
        if (n == _remoteClientsShown)
            return;
        _remoteClientsShown = n;
        RemoteStatus = n switch
        {
            0 => Tr.T("Esperando un móvil. Escanea el QR con la cámara (misma red wifi que este PC)."),
            1 => Tr.T("1 móvil conectado."),
            _ => Tr.F("{0} móviles conectados.", n),
        };
    }

    /// <summary>Cada tick del refresco (5 Hz): estado, radio si cambió y radar si el tráfico no se refrescó.</summary>
    private void TickRemote()
    {
        if (_remote is null)
            return;
        UpdateRemoteStatus();
        if (_remote.Clients == 0)
            return;
        PublishRemoteRadio();
        PublishRemoteMap();
        if (_remoteStateSent != (_settings.Mode, Panel))
        {
            _remoteStateSent = (_settings.Mode, Panel);
            _remote.PublishState(RemoteCommands.State(_settings.Mode, Panel));
        }
        PublishRemoteSay();
        PublishRemotePanels();
        // Sin aviones moviéndose el radar no se refresca: el móvil igual necesita ver el avión del piloto.
        if (_atcClock.Elapsed.TotalSeconds - _efbLastS > 1)
            PublishEfb(_parked.Snapshot(), _engine?.Snapshot() ?? []);
    }

    private void OnRemoteCommand(RemoteCommand command)
    {
        if (_remote is null)
            return;
        switch (command.Name)
        {
            case RemoteCommands.Mode:
                SetMode(command.Value);
                Log(Tr.F("Segunda pantalla: modo {0} desde el móvil.", SelectedMode.Label));
                break;
            case RemoteCommands.Say:
                // Igual que escribir en el campo de la radio y pulsar Enviar.
                Comms.InputText = command.Value;
                Comms.SendCommand.Execute(null);
                break;
            case RemoteCommands.Tune:
                // Solo lo que LUAW ofrece ahora: si ya no está (el móvil iba atrasado), no se hace nada.
                var target = command.Value switch
                {
                    RemoteCommands.TuneStep => Comms.StepTune,
                    RemoteCommands.TuneAtis => Comms.AtisTune,
                    _ => Comms.Clearance?.Next,
                };
                if (target is not null)
                    Comms.TuneCommand.Execute(target);
                break;
            case RemoteCommands.Squawk:
                Comms.SetSquawkCommand.Execute(null);
                break;
            case RemoteCommands.Panel:
                Panel = command.Value;
                break;
            case RemoteCommands.Notice:
                AnswerRemoteNotice(command.Value);
                break;
            case RemoteCommands.Pick:
                PickFromRemote(command.Value);
                break;
            case RemoteCommands.PlanAction:
                PlanFromRemote(command.Value);
                break;
            case RemoteCommands.Push:
                PushFromRemote(command.Value);
                break;
            case RemoteCommands.Set:
                SetFromRemote(command.Value);
                break;
        }
        _remoteSaySent = null; // que el móvil vea el resultado enseguida
        ResetRemotePanels();
        TickRemote();
    }

    /// <summary>"Qué decir ahora" y los botones de la radio para el móvil, solo si cambió (ADR-220 parte C).</summary>
    private void PublishRemoteSay()
    {
        if (_remote is not { } server)
            return;
        var sug = new List<RemoteSuggestion>(Comms.Suggestions.Count);
        foreach (var x in Comms.Suggestions)
            sug.Add(new RemoteSuggestion(x.Text, x.Spoken));
        var req = new List<RemoteAsk>();
        foreach (var g in Comms.RequestMenu)
        {
            foreach (var r in g.Items)
                req.Add(new RemoteAsk(g.Name, r.Text, r.Help));
        }
        var orders = new List<(string, string)>(Comms.Orders.Count);
        foreach (var o in Comms.Orders)
            orders.Add((o.Label, o.Value));
        var bytes = RemoteSayFeed.Build(new RemoteSayView(Comms.StepText, Comms.StepTune?.Label, Comms.AtisTune?.Label,
            Comms.Clearance?.Next?.Label, Comms.Clearance?.SquawkText, sug, req, orders, Comms.SendVia));
        if (_remoteSaySent is { } last && last.AsSpan().SequenceEqual(bytes))
            return;
        _remoteSaySent = bytes;
        server.PublishSay(bytes);
    }

    /// <summary>Las siluetas del radar (las mismas PNG blancas de LUAW): la página las tiñe con el color de cada avión.</summary>
    private static void AddSprites(RemoteScreenServer server)
    {
        foreach (var name in SpriteNames)
        {
            try
            {
                using var s = Avalonia.Platform.AssetLoader.Open(new Uri($"avares://LUAW/Assets/Planes/{name}.png"));
                using var ms = new MemoryStream();
                s.CopyTo(ms);
                server.AddFile($"/img/{name}.png", ms.ToArray(), "image/png");
            }
            catch (Exception ex) when (ex is FileNotFoundException or IOException or InvalidOperationException)
            {
                // Sin la silueta la página dibuja el triángulo.
            }
        }
    }

    /// <summary>Aeropuerto y plan: se arman solo cuando cambian (por referencia), como las capas fijas del radar.</summary>
    private void PublishRemoteMap()
    {
        var server = _remote!;
        if (!ReferenceEquals(_remoteAirportsSig.Airport, Airport) || !ReferenceEquals(_remoteAirportsSig.Others, PlanAirports))
        {
            _remoteAirportsSig = (Airport, PlanAirports);
            var list = new List<AirportData>();
            if (Airport is { } main)
                list.Add(main);
            foreach (var a in PlanAirports ?? [])
            {
                if (!list.Exists(x => x.Icao == a.Icao))
                    list.Add(a);
            }
            server.PublishAirports(RemoteMapFeed.BuildAirports(list));
        }
        var sig = (PlanRoute, ProcedureLines, RadarArrivalRunways, RadarDepartureRunways, RadarFlowArrows, UserRoute, UserHoldShort, TransitionAltitudeFt);
        if (ReferenceEquals(_remotePlanSig.Plan, sig.PlanRoute) && ReferenceEquals(_remotePlanSig.Procs, sig.ProcedureLines)
            && ReferenceEquals(_remotePlanSig.Arr, sig.RadarArrivalRunways) && ReferenceEquals(_remotePlanSig.Dep, sig.RadarDepartureRunways)
            && ReferenceEquals(_remotePlanSig.Flow, sig.RadarFlowArrows) && ReferenceEquals(_remotePlanSig.Route, sig.UserRoute)
            && _remotePlanSig.Hold == sig.UserHoldShort && _remotePlanSig.Ta == sig.TransitionAltitudeFt)
            return;
        _remotePlanSig = sig;
        var procs = new List<RemoteProcedure>();
        foreach (var line in ProcedureLines ?? [])
        {
            var rounded = RadarView.Round(line, ProcedureLines);
            var segs = new List<RemoteSegment>(rounded.Count);
            for (var i = 0; i < rounded.Count; i++)
                segs.Add(new RemoteSegment(rounded[i], line.Shape.Segments[i].Approximate));
            var kind = line.Kind switch
            {
                ProcedureKind.Star => RemoteProcedureKind.Star,
                ProcedureKind.Approach => RemoteProcedureKind.Approach,
                ProcedureKind.SidRecommended => RemoteProcedureKind.SidRecommended,
                _ => RemoteProcedureKind.Sid,
            };
            procs.Add(new RemoteProcedure(kind, line.Name, segs,
                [.. line.Shape.Waypoints.Select(w => new RemoteWaypoint(w.Ident, w.Position, w.Constraints, w.Approximate))]));
        }
        var plan = PlanRoute ?? [];
        var data = new RemotePlanData(
            RadarArrivalRunways ?? [], RadarDepartureRunways ?? [], RadarFlowArrows ?? [],
            plan.Count >= 2 ? SimATC.Core.Plan.RouteGeometry.FlyBy([.. plan.Select(p => p.Position)]) : [],
            [.. plan.Select(p => (p.Position, p.Name))],
            procs, UserRoute ?? [], UserHoldShort, TransitionAltitudeFt);
        server.PublishPlan(RemoteMapFeed.BuildPlan(data));
    }

    private void PublishRemoteRadio()
    {
        var channel = Comms.SelectedChannel ?? Comms.Channels.FirstOrDefault();
        var history = channel?.History;
        var last = history is { Count: > 0 } h ? h[^1] : null;
        var phase = _session is { } s ? PhaseText(s.Phase) : null;
        var sig = (channel as object, history?.Count ?? 0, last as object, Comms.StationName, Comms.Frequency, phase);
        if (sig == _remoteRadioSig)
            return;
        _remoteRadioSig = sig;
        _remoteLines.Clear();
        if (history is not null)
        {
            var from = Math.Max(0, history.Count - RemoteRadioFeed.MaxLines);
            for (var i = from; i < history.Count; i++)
            {
                var m = history[i];
                var kind = m.Speaker switch
                {
                    Speaker.Atc => "atc",
                    Speaker.Pilot => "pilot",
                    Speaker.OtherAircraft => "ai",
                    _ => "info",
                };
                _remoteLines.Add(new RemoteLine(m.TimeUtc, m.Who, m.Avatar, kind, m.Text, m.ForMe));
            }
        }
        var header = new RemoteRadioHeader(Comms.StationName, Comms.Frequency, phase, Plan?.Callsign);
        _remote!.PublishRadio(_remoteRadio.Build(header, _remoteLines));
    }

    /// <summary>Solo para las capturas (UiShots): muestra el QR de una dirección sin abrir el servidor.</summary>
    public void PreviewRemote(string url)
    {
        RemoteUrl = url;
        RemoteQr = MakeQr(url);
        _remoteClientsShown = -1;
        UpdateRemoteStatus();
    }

    public void DisposeRemote()
    {
        _remote?.Dispose();
        _remote = null;
    }
}
