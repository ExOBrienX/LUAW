using System.Net;
using System.Net.WebSockets;
using System.Text;
using SimATC.Core.Remote;

namespace SimATC.Core.Tests.Remote;

/// <summary>El servidor de la segunda pantalla con sockets reales en 127.0.0.1 (RF-44b, ADR-220).</summary>
public class RemoteScreenServerTests
{
    private const string Key = "TESTKEY234";

    private static RemoteScreenServer Start()
    {
        var server = new RemoteScreenServer(Key, _ => { }, IPAddress.Loopback);
        Assert.True(server.Start());
        return server;
    }

    [Fact]
    public async Task Serves_the_page_and_streams_radio_and_radar_with_the_key()
    {
        using var server = Start();
        using var http = new HttpClient();
        var page = await http.GetStringAsync($"http://127.0.0.1:{server.Port}/?k={Key}", TestContext.Current.CancellationToken);
        Assert.Contains("<canvas id=\"radar\">", page);
        server.PublishRadio(Encoding.UTF8.GetBytes("{\"t\":\"radio\",\"lines\":[]}"));
        server.PublishRadar(Encoding.UTF8.GetBytes("{\"v\":1,\"traffic\":[]}"));

        using var ws = new ClientWebSocket();
        await ws.ConnectAsync(new Uri($"ws://127.0.0.1:{server.Port}/ws?k={Key}"), TestContext.Current.CancellationToken);
        var got = new List<string>();
        var buffer = new byte[4096];
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        cts.CancelAfter(TimeSpan.FromSeconds(5));
        while (got.Count < 2)
        {
            var r = await ws.ReceiveAsync(buffer, cts.Token);
            got.Add(Encoding.UTF8.GetString(buffer, 0, r.Count));
        }
        Assert.Contains(got, m => m.Contains("\"radio\""));
        Assert.Contains(got, m => m.Contains("\"traffic\""));
        Assert.Equal(1, server.Clients);
        await ws.CloseAsync(WebSocketCloseStatus.NormalClosure, null, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task The_same_plan_is_not_sent_again()
    {
        // Llegaba igual cada segundo y la página rehacía el mapa entero.
        using var server = Start();
        var plan = Encoding.UTF8.GetBytes("{\"t\":\"plan\",\"n\":1}");
        server.PublishPlan(plan);
        using var ws = new ClientWebSocket();
        await ws.ConnectAsync(new Uri($"ws://127.0.0.1:{server.Port}/ws?k={Key}"), TestContext.Current.CancellationToken);
        var buffer = new byte[4096];
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        cts.CancelAfter(TimeSpan.FromSeconds(5));
        async Task<string> Next()
        {
            var r = await ws.ReceiveAsync(buffer, cts.Token);
            return Encoding.UTF8.GetString(buffer, 0, r.Count);
        }
        Assert.Contains("\"n\":1", await Next());
        server.PublishPlan(plan);
        await Task.Delay(RemoteScreenServer.SendIntervalMs * 2, cts.Token);
        server.PublishRadar(Encoding.UTF8.GetBytes("{\"v\":1,\"traffic\":[]}"));
        Assert.Contains("\"traffic\"", await Next());
        server.PublishPlan(Encoding.UTF8.GetBytes("{\"t\":\"plan\",\"n\":2}"));
        Assert.Contains("\"n\":2", await Next());
    }

    [Fact]
    public void Two_servers_never_share_a_port_even_if_one_listens_only_on_this_pc()
    {
        // Con LUAW en todas las direcciones, el Probe pudo abrir el mismo puerto en 127.0.0.1 y la EFB mostraba la demostración.
        using var wide = new RemoteScreenServer(Key, _ => { }, IPAddress.Any);
        using var local = new RemoteScreenServer(Key, _ => { }, IPAddress.Loopback);
        Assert.True(wide.Start());
        Assert.True(local.Start());
        Assert.NotEqual(wide.Port, local.Port);
    }

    [Fact]
    public async Task The_simulator_gets_the_page_with_the_key_and_any_other_browser_does_not()
    {
        using var server = Start();
        using var http = new HttpClient();
        var url = $"http://127.0.0.1:{server.Port}/efb?t=1";
        using var other = await http.GetAsync(url, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Forbidden, other.StatusCode);
        Assert.DoesNotContain(Key, await other.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 6.2) Safari/604.1.38 CoherentGT/2.0");
        using var sim = await http.SendAsync(request, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, sim.StatusCode);
        Assert.False(sim.Headers.Contains("Access-Control-Allow-Origin"));
        var page = await sim.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Contains($"window.LUAW = {{ key: \"{Key}\"", page);
        Assert.True(page.IndexOf("window.LUAW", StringComparison.Ordinal) < page.IndexOf("LOCAL = window.LUAW", StringComparison.Ordinal));
        // La página normal (la del móvil) nunca lleva la clave.
        Assert.DoesNotContain(Key, await http.GetStringAsync($"http://127.0.0.1:{server.Port}/", TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Sends_airports_and_plan_to_a_new_client_and_serves_fixed_files_without_the_key()
    {
        using var server = new RemoteScreenServer(Key, _ => { }, IPAddress.Loopback);
        server.AddFile("/img/narrow.png", [1, 2, 3], "image/png");
        Assert.True(server.Start());
        server.PublishAirports(Encoding.UTF8.GetBytes("{\"t\":\"airports\",\"list\":[]}"));
        server.PublishPlan(Encoding.UTF8.GetBytes("{\"t\":\"plan\"}"));
        using var http = new HttpClient();
        var png = await http.GetByteArrayAsync($"http://127.0.0.1:{server.Port}/img/narrow.png", TestContext.Current.CancellationToken);
        Assert.Equal([1, 2, 3], png);

        using var ws = new ClientWebSocket();
        await ws.ConnectAsync(new Uri($"ws://127.0.0.1:{server.Port}/ws?k={Key}"), TestContext.Current.CancellationToken);
        var got = new List<string>();
        var buffer = new byte[4096];
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        cts.CancelAfter(TimeSpan.FromSeconds(5));
        while (got.Count < 2)
        {
            var r = await ws.ReceiveAsync(buffer, cts.Token);
            got.Add(Encoding.UTF8.GetString(buffer, 0, r.Count));
        }
        Assert.Contains("\"airports\"", got[0]);
        Assert.Contains("\"plan\"", got[1]);
        await ws.CloseAsync(WebSocketCloseStatus.NormalClosure, null, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Rejects_a_websocket_without_the_right_key_and_unknown_paths()
    {
        using var server = Start();
        using var ws = new ClientWebSocket();
        await Assert.ThrowsAnyAsync<WebSocketException>(() =>
            ws.ConnectAsync(new Uri($"ws://127.0.0.1:{server.Port}/ws?k=WRONG"), TestContext.Current.CancellationToken));
        using var http = new HttpClient();
        var r = await http.GetAsync($"http://127.0.0.1:{server.Port}/secret.txt", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.NotFound, r.StatusCode);
        Assert.Equal(0, server.Clients);
    }

    [Fact]
    public async Task Serves_the_base_map_only_with_the_key()
    {
        var file = Path.Combine(Path.GetTempPath(), $"luaw-map-{Guid.NewGuid():N}.json");
        await File.WriteAllTextAsync(file, "{\"coast\":[[1,2,3,4]],\"borders\":[]}", TestContext.Current.CancellationToken);
        try
        {
            using var server = new RemoteScreenServer(Key, _ => { }, IPAddress.Loopback, file);
            Assert.True(server.Start());
            using var http = new HttpClient();
            var ok = await http.GetStringAsync($"http://127.0.0.1:{server.Port}/map.json?k={Key}", TestContext.Current.CancellationToken);
            Assert.Contains("coast", ok);
            var no = await http.GetAsync($"http://127.0.0.1:{server.Port}/map.json?k=WRONG", TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.NotFound, no.StatusCode);
        }
        finally
        {
            File.Delete(file);
        }
    }
}
