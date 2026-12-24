using System.Net;
using System.Net.WebSockets;
using System.Text;
using SimATC.Core.Remote;

namespace SimATC.Core.Tests.Remote;

/// <summary>Lista cerrada de órdenes del móvil (ADR-220, parte B).</summary>
public class RemoteCommandsTests
{
    [Theory]
    [InlineData("Text")]
    [InlineData("Voice")]
    [InlineData("Copilot")]
    public void Accepts_the_three_modes(string mode)
    {
        var c = RemoteCommands.Parse(Encoding.UTF8.GetBytes($"{{\"cmd\":\"mode\",\"value\":\"{mode}\"}}"));
        Assert.Equal(new RemoteCommand("mode", mode), c);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[1,2]")]
    [InlineData("{\"cmd\":\"mode\",\"value\":\"text\"}")]
    [InlineData("{\"cmd\":\"mode\",\"value\":\"Admin\"}")]
    [InlineData("{\"cmd\":\"mode\",\"value\":1}")]
    [InlineData("{\"cmd\":\"shutdown\",\"value\":\"Text\"}")]
    [InlineData("{\"value\":\"Text\"}")]
    public void Rejects_anything_outside_the_list(string json) =>
        Assert.Null(RemoteCommands.Parse(Encoding.UTF8.GetBytes(json)));

    [Fact]
    public void Rejects_oversized_messages()
    {
        var big = "{\"cmd\":\"mode\",\"value\":\"Text\",\"pad\":\"" + new string('x', RemoteCommands.MaxBytes) + "\"}";
        Assert.Null(RemoteCommands.Parse(Encoding.UTF8.GetBytes(big)));
    }

    [Fact]
    public void State_carries_the_mode() =>
        Assert.Equal("{\"t\":\"state\",\"mode\":\"Copilot\"}", Encoding.UTF8.GetString(RemoteCommands.State(CommsMode.Copilot)));

    [Fact]
    public async Task Server_raises_only_valid_commands()
    {
        using var server = new RemoteScreenServer("TESTKEY234", _ => { }, IPAddress.Loopback);
        var got = new List<RemoteCommand>();
        var done = new TaskCompletionSource();
        server.CommandReceived += c => { lock (got) got.Add(c); done.TrySetResult(); };
        Assert.True(server.Start());
        using var ws = new ClientWebSocket();
        var ct = TestContext.Current.CancellationToken;
        await ws.ConnectAsync(new Uri($"ws://127.0.0.1:{server.Port}/ws?k=TESTKEY234"), ct);
        // Una basura grande partida en varios trozos, una orden fuera de la lista y después una válida.
        var junk = Encoding.UTF8.GetBytes(new string('x', 1000));
        await ws.SendAsync(junk.AsMemory(0, 600), WebSocketMessageType.Text, false, ct);
        await ws.SendAsync(junk.AsMemory(600), WebSocketMessageType.Text, true, ct);
        await ws.SendAsync(Encoding.UTF8.GetBytes("{\"cmd\":\"exec\",\"value\":\"Text\"}"), WebSocketMessageType.Text, true, ct);
        await ws.SendAsync(Encoding.UTF8.GetBytes("{\"cmd\":\"mode\",\"value\":\"Voice\"}"), WebSocketMessageType.Text, true, ct);
        await done.Task.WaitAsync(TimeSpan.FromSeconds(5), ct);
        lock (got)
            Assert.Equal([new RemoteCommand("mode", "Voice")], got);
        await ws.CloseAsync(WebSocketCloseStatus.NormalClosure, null, ct);
    }

    // Parte C: la radio desde el móvil.
    [Theory]
    [InlineData("{\"cmd\":\"say\",\"value\":\"  request pushback  \"}", "say", "request pushback")]
    [InlineData("{\"cmd\":\"say\",\"value\":\"Solicito rodaje, LAN205\"}", "say", "Solicito rodaje, LAN205")]
    [InlineData("{\"cmd\":\"tune\",\"value\":\"step\"}", "tune", "step")]
    [InlineData("{\"cmd\":\"tune\",\"value\":\"atis\"}", "tune", "atis")]
    [InlineData("{\"cmd\":\"tune\",\"value\":\"next\"}", "tune", "next")]
    [InlineData("{\"cmd\":\"squawk\",\"value\":\"clearance\"}", "squawk", "clearance")]
    [InlineData("{\"cmd\":\"panel\",\"value\":\"radar\"}", "panel", "radar")]
    [InlineData("{\"cmd\":\"panel\",\"value\":\"comms\"}", "panel", "comms")]
    public void Accepts_the_radio_orders(string json, string name, string value) =>
        Assert.Equal(new RemoteCommand(name, value), RemoteCommands.Parse(Encoding.UTF8.GetBytes(json)));

    [Theory]
    [InlineData("{\"cmd\":\"say\",\"value\":\"   \"}")]
    [InlineData("{\"cmd\":\"say\",\"value\":\"line\nbreak\"}")]
    [InlineData("{\"cmd\":\"tune\",\"value\":\"121.900\"}")] // nunca una frecuencia libre
    [InlineData("{\"cmd\":\"squawk\",\"value\":\"7700\"}")]
    [InlineData("{\"cmd\":\"panel\",\"value\":\"settings\"}")]
    public void Rejects_radio_orders_outside_the_list(string json) =>
        Assert.Null(RemoteCommands.Parse(Encoding.UTF8.GetBytes(json)));

    [Theory]
    [InlineData("notice", "p:12")]
    [InlineData("notice", "s:3")]
    [InlineData("pick", "deprwy|17L")]
    [InlineData("pick", "sid|DEMO1A · no empalma con tu ruta")]
    [InlineData("pick", "apprtr|DEMO1")]
    [InlineData("plan", "simbrief")]
    [InlineData("plan", "clear")]
    [InlineData("push", "open")]
    [InlineData("push", "left")]
    [InlineData("push", "len=25")]
    [InlineData("push", "deg=180")]
    [InlineData("push", "close")]
    [InlineData("push", "to=-33.392,-70.7858,175.5")]
    [InlineData("push", "to=0,0,360")]
    [InlineData("set", "voice|0")]
    [InlineData("set", "traffic|Alto")]
    public void Accepts_the_panel_orders(string name, string value) =>
        Assert.Equal(new RemoteCommand(name, value), Parse(name, value));

    [Theory]
    [InlineData("notice", "p:")]
    [InlineData("notice", "x:1")]
    [InlineData("notice", "p:1a")]
    [InlineData("pick", "route|DEMO1")]          // campo fuera de la lista
    [InlineData("pick", "sid|")]
    [InlineData("pick", "sid")]
    [InlineData("plan", "delete")]
    [InlineData("push", "len=-5")]
    [InlineData("push", "len=999")]
    [InlineData("push", "speed=5")]
    [InlineData("push", "teleport")]
    [InlineData("push", "to=-33.39,-70.78")]
    [InlineData("push", "to=NaN,0,0")]
    [InlineData("push", "to=91,0,0")]
    [InlineData("push", "to=0,181,0")]
    [InlineData("push", "to=0,0,361")]
    [InlineData("push", "to=0,0,-1")]
    [InlineData("push", "to=1e1,0,0")]
    [InlineData("push", "to= 1,2,3")]
    [InlineData("set", "simbriefuser|123")]      // lo de cuentas, rutas y teclas queda en el PC
    [InlineData("set", "remotekey|ABC")]
    [InlineData("set", "voice|line\nbreak")]
    public void Rejects_panel_orders_outside_the_list(string name, string value) => Assert.Null(Parse(name, value));

    [Fact]
    public void Pick_option_has_a_length_limit()
    {
        Assert.NotNull(Parse("pick", "sid|" + new string('A', RemoteCommands.MaxOptionChars)));
        Assert.Null(Parse("pick", "sid|" + new string('A', RemoteCommands.MaxOptionChars + 1)));
    }

    [Fact]
    public void Panel_feeds_are_typed_and_skip_what_is_missing()
    {
        var alert = Encoding.UTF8.GetString(RemotePanelFeed.Alert(new RemoteNotice(4, "T", "X", "OK", null, false), null));
        Assert.Contains("\"t\":\"alert\"", alert);
        Assert.Contains("\"id\":4", alert);
        Assert.DoesNotContain("secondary", alert);
        Assert.DoesNotContain("toast", alert);
        Assert.Equal("{\"t\":\"push\"}", Encoding.UTF8.GetString(RemotePanelFeed.Pushback(null)));
        var cfg = Encoding.UTF8.GetString(RemotePanelFeed.Settings([new RemoteSetting("voice", "Voz", "Voz activada", "bool", "1")]));
        Assert.Contains("\"t\":\"cfg\"", cfg);
        Assert.Contains("\"key\":\"voice\"", cfg);
    }

    private static RemoteCommand? Parse(string name, string value) =>
        RemoteCommands.Parse(System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(new { cmd = name, value }));

    [Fact]
    public void Say_has_a_length_limit()
    {
        var ok = "{\"cmd\":\"say\",\"value\":\"" + new string('á', RemoteCommands.MaxSayChars) + "\"}";
        var tooLong = "{\"cmd\":\"say\",\"value\":\"" + new string('a', RemoteCommands.MaxSayChars + 1) + "\"}";
        Assert.NotNull(RemoteCommands.Parse(Encoding.UTF8.GetBytes(ok)));
        Assert.Null(RemoteCommands.Parse(Encoding.UTF8.GetBytes(tooLong)));
    }

    [Fact]
    public void State_carries_only_the_two_synced_panels()
    {
        Assert.Equal("{\"t\":\"state\",\"mode\":\"Text\",\"panel\":\"comms\"}", Encoding.UTF8.GetString(RemoteCommands.State(CommsMode.Text, "comms")));
        Assert.Equal("{\"t\":\"state\",\"mode\":\"Text\"}", Encoding.UTF8.GetString(RemoteCommands.State(CommsMode.Text, "settings")));
    }

    [Fact]
    public void Say_message_has_the_buttons_suggestions_and_requests()
    {
        // TEST DATA
        var json = Encoding.UTF8.GetString(RemoteSayFeed.Build(new RemoteSayView("Pide el rodaje", "Santiago Ground 121.900", null,
            null, "4521", [new RemoteSuggestion("request taxi", "request taxi"), new RemoteSuggestion("LAN205 ready", "LAN two zero fife ready")],
            [new RemoteAsk("Siempre", "say again", "")], [("Rumbo", "270")], "COM1")));
        Assert.Equal("{\"t\":\"say\",\"step\":\"Pide el rodaje\",\"tune\":\"Santiago Ground 121.900\",\"squawk\":\"4521\",\"via\":\"COM1\","
            + "\"sug\":[{\"t\":\"request taxi\"},{\"t\":\"LAN205 ready\",\"s\":\"LAN two zero fife ready\"}],"
            + "\"req\":[{\"g\":\"Siempre\",\"t\":\"say again\"}],\"orders\":[{\"l\":\"Rumbo\",\"v\":\"270\"}]}", json);
    }
}
