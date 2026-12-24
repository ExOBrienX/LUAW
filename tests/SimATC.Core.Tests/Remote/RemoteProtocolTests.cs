using System.Text;
using System.Text.Json;
using SimATC.Core.Airports;
using SimATC.Core.Efb;
using SimATC.Core.Geo;
using SimATC.Core.Remote;

namespace SimATC.Core.Tests.Remote;

/// <summary>Segunda pantalla en el móvil (RF-44b, ADR-220): cabecera HTTP, clave y saludo del WebSocket.</summary>
public class RemoteProtocolTests
{
    private static RemoteRequest? Parse(string s) => RemoteProtocol.Parse(Encoding.ASCII.GetBytes(s));

    [Fact]
    public void Accept_key_matches_the_rfc_6455_example()
    {
        // RFC 6455 §1.3: la clave de ejemplo y su respuesta.
        Assert.Equal("s3pPLMBiTxaQ9kYGzzhZRbK+xOo=", RemoteProtocol.AcceptKey("dGhlIHNhbXBsZSBub25jZQ=="));
    }

    [Fact]
    public void Reads_a_websocket_request_with_its_key()
    {
        var r = Parse("GET /ws?k=AB%2BCD HTTP/1.1\r\nHost: 192.168.1.5:47111\r\nupgrade: WebSocket\r\nConnection: Upgrade\r\n" +
                      "Sec-WebSocket-Key: dGhlIHNhbXBsZSBub25jZQ==\r\nSec-WebSocket-Version: 13\r\n\r\n");
        Assert.NotNull(r);
        Assert.Equal("GET", r!.Method);
        Assert.Equal("/ws", r.Path);
        Assert.Equal("AB+CD", r.Key);
        Assert.True(r.WantsWebSocket);
        Assert.Equal("dGhlIHNhbXBsZSBub25jZQ==", r.WebSocketKey);
    }

    [Theory]
    [InlineData("127.0.0.1:47111", "Mozilla/5.0 Safari/604.1.38 CoherentGT/2.0", true, true)]
    [InlineData("127.0.0.1:47111", "Mozilla/5.0 Safari/604.1.38 CoherentGT/2.0", false, false)] // otro equipo de la red
    [InlineData("127.0.0.1:47111", "Mozilla/5.0 Chrome/140.0 Safari/537.36", true, false)] // un navegador normal
    [InlineData("example.com:47111", "Mozilla/5.0 Safari/604.1.38 CoherentGT/2.0", true, false)] // un dominio que apunta aquí
    public void Only_the_simulator_on_this_pc_gets_the_page_with_the_key(string host, string agent, bool fromThisPc, bool expected)
    {
        var r = Parse($"GET /efb?t=1 HTTP/1.1\r\nHost: {host}\r\nUser-Agent: {agent}\r\n\r\n");
        Assert.NotNull(r);
        Assert.Equal(expected, RemoteProtocol.IsSimulator(r!, fromThisPc));
    }

    [Fact]
    public void A_plain_page_request_is_not_a_websocket_and_garbage_is_rejected()
    {
        var page = Parse("GET /?k=XYZ HTTP/1.1\r\nHost: x\r\n\r\n");
        Assert.NotNull(page);
        Assert.Equal("/", page!.Path);
        Assert.False(page.WantsWebSocket);
        Assert.Null(Parse("hello\r\n\r\n"));
        Assert.Null(Parse("GET / FTP/1.0\r\n\r\n"));
    }

    [Fact]
    public void Header_end_is_found_only_when_the_blank_line_arrived()
    {
        Assert.Equal(-1, RemoteProtocol.HeaderEnd("GET / HTTP/1.1\r\nHost: x\r\n"u8));
        Assert.Equal(27, RemoteProtocol.HeaderEnd("GET / HTTP/1.1\r\nHost: x\r\n\r\nrest"u8));
    }

    [Fact]
    public void Keys_are_random_readable_and_checked_exactly()
    {
        var a = RemoteProtocol.NewKey();
        var b = RemoteProtocol.NewKey();
        Assert.Equal(RemoteProtocol.KeyLength, a.Length);
        Assert.NotEqual(a, b);
        Assert.DoesNotContain(a, c => c is '0' or 'O' or '1' or 'I' or 'L');
        Assert.True(RemoteProtocol.KeyMatches(a, a));
        Assert.False(RemoteProtocol.KeyMatches(a.ToLowerInvariant(), a));
        Assert.False(RemoteProtocol.KeyMatches(null, a));
        Assert.False(RemoteProtocol.KeyMatches("", a));
        Assert.False(RemoteProtocol.KeyMatches("x", ""));
    }

    [Fact]
    public void Responses_carry_length_and_no_cache()
    {
        var text = Encoding.ASCII.GetString(RemoteProtocol.Response(404, "Not Found", "text/plain", "nope"u8));
        Assert.StartsWith("HTTP/1.1 404 Not Found\r\n", text);
        Assert.Contains("Content-Length: 4\r\n", text);
        Assert.Contains("Cache-Control: no-store", text);
        Assert.EndsWith("\r\n\r\nnope", text);
        Assert.Equal("http://192.168.1.5:47111/?k=ABC", RemoteProtocol.Url("192.168.1.5", 47111, "ABC"));
    }

    [Fact]
    public void The_qr_prefers_the_wifi_address_then_the_cable_then_the_ones_without_gateway()
    {
        // Hay routers que no dejan pasar del wifi al cable: el móvil siempre está en wifi.
        Assert.True(RemoteProtocol.AddressRank(true, true) < RemoteProtocol.AddressRank(true, false));
        Assert.True(RemoteProtocol.AddressRank(true, false) < RemoteProtocol.AddressRank(false, true));
        Assert.True(RemoteProtocol.AddressRank(false, true) < RemoteProtocol.AddressRank(false, false));
    }

    [Fact]
    public void Radio_message_has_header_and_only_the_latest_lines()
    {
        var feed = new RemoteRadioFeed();
        var lines = Enumerable.Range(0, RemoteRadioFeed.MaxLines + 5)
            .Select(i => new RemoteLine(new DateTime(2026, 12, 8, 14, 5, 0, DateTimeKind.Utc), "Santiago Ground", "GND", "atc", $"msg {i}", i == 3))
            .ToList();
        var root = JsonDocument.Parse(feed.Build(new RemoteRadioHeader("Santiago Ground", "121.900", "Rodaje", "LAN800"), lines)).RootElement;
        Assert.Equal("radio", root.GetProperty("t").GetString());
        Assert.Equal("121.900", root.GetProperty("freq").GetString());
        Assert.Equal("LAN800", root.GetProperty("cs").GetString());
        var arr = root.GetProperty("lines");
        Assert.Equal(RemoteRadioFeed.MaxLines, arr.GetArrayLength());
        Assert.Equal("msg 5", arr[0].GetProperty("text").GetString());
        Assert.Equal("14:05", arr[0].GetProperty("time").GetString());
        Assert.False(arr[0].TryGetProperty("me", out _));
    }

    [Fact]
    public void Radar_message_can_carry_the_runways()
    {
        // TEST DATA: una pista cualquiera.
        var rwy = Runway.FromCenter(new GeoPoint(-33.39, -70.79), 175, 3800, 45, 1600, 17, RunwayDesignator.Left, 35, RunwayDesignator.Right);
        var root = JsonDocument.Parse(new EfbRadarFeed().Build(null, [], 0, null, [rwy])).RootElement;
        var r = root.GetProperty("rwy")[0];
        Assert.Equal(45, r[4].GetDouble());
        Assert.Equal("17L", r[5].GetString());
        Assert.Equal("35R", r[6].GetString());
        Assert.False(JsonDocument.Parse(new EfbRadarFeed().Build(null, [], 0)).RootElement.TryGetProperty("rwy", out _));
    }
}
