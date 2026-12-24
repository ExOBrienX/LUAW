using System.Net.WebSockets;
using System.Text;
using System.Text.Json;

/// <summary>
/// Registro de LUAW dentro del simulador (ADR-235): lee la consola de la EFB y de la ventana de la barra con el depurador del SDK
/// (127.0.0.1:19999, solo con el Modo Desarrollador abierto) y guarda lo que es de LUAW en <c>artifacts/efb-lab</c>. Solo lee. Con
/// --log: el depurador admite un solo lector por ventana, así que mientras corre no se puede usar el del SDK.
/// </summary>
internal static class SimPanelLog
{
    private static readonly Lock Gate = new();

    public static async Task RunAsync()
    {
        var file = Path.Combine(Directory.CreateDirectory(Path.Combine("artifacts", "efb-lab")).FullName, $"registro-{DateTime.Now:yyyyMMdd-HHmmss}.log");
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(3) };
        var open = new HashSet<string>();
        var waiting = false;
        while (true)
        {
            try
            {
                using var doc = JsonDocument.Parse(await http.GetStringAsync("http://127.0.0.1:19999/pagelist.json"));
                if (!waiting)
                    Write(file, "Leyendo el registro del simulador.");
                waiting = true;
                var now = new HashSet<string>();
                foreach (var page in doc.RootElement.EnumerateArray())
                {
                    var url = page.GetProperty("url").GetString() ?? "";
                    var name = url.Contains("luawpanel", StringComparison.OrdinalIgnoreCase) ? "barra" : url.Contains("efb_ui.html", StringComparison.OrdinalIgnoreCase) ? "EFB" : null;
                    if (name is null)
                        continue;
                    var id = page.GetProperty("id").ToString();
                    now.Add(id);
                    if (open.Add(id))
                        _ = Task.Run(() => FollowAsync(id, name, file));
                }
                open.IntersectWith(now);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException or IOException)
            {
                if (!waiting)
                {
                    Write(file, "Sin registro: abre el Modo Desarrollador del simulador para verlo.");
                    waiting = true;
                }
                open.Clear();
            }
            await Task.Delay(1000);
        }
    }

    private static async Task FollowAsync(string id, string name, string file)
    {
        Write(file, $"[{name}] abierta.");
        try
        {
            using var ws = new ClientWebSocket();
            await ws.ConnectAsync(new Uri($"ws://127.0.0.1:19999/devtools/page/{id}"), CancellationToken.None);
            await ws.SendAsync("{\"id\":1,\"method\":\"Console.enable\",\"params\":{}}"u8.ToArray(), WebSocketMessageType.Text, true, CancellationToken.None);
            var buffer = new byte[64 * 1024];
            while (ws.State == WebSocketState.Open)
            {
                using var ms = new MemoryStream();
                WebSocketReceiveResult r;
                do
                {
                    r = await ws.ReceiveAsync(buffer, CancellationToken.None);
                    ms.Write(buffer, 0, r.Count);
                }
                while (!r.EndOfMessage);
                if (r.MessageType == WebSocketMessageType.Close)
                    break;
                using var doc = JsonDocument.Parse(ms.ToArray());
                if (!doc.RootElement.TryGetProperty("method", out var method) || method.GetString() != "Console.messageAdded")
                    continue;
                var m = doc.RootElement.GetProperty("params").GetProperty("message");
                var text = m.GetProperty("text").GetString() ?? "";
                var url = m.TryGetProperty("url", out var u) ? u.GetString() ?? "" : "";
                // En la EFB hay otras apps: solo lo de LUAW.
                if (name == "EFB" && !$"{url} {text}".Contains("luaw", StringComparison.OrdinalIgnoreCase) && !url.Contains("127.0.0.1:4711", StringComparison.Ordinal))
                    continue;
                Write(file, $"[{name}] {m.GetProperty("level").GetString()}: {(text.Length > 300 ? text[..300] : text)} ({url[(url.LastIndexOf('/') + 1)..]}:{(m.TryGetProperty("line", out var line) ? line.ToString() : "")})");
            }
        }
        catch (Exception ex) when (ex is WebSocketException or JsonException or KeyNotFoundException or IOException)
        {
        }
        Write(file, $"[{name}] cerrada.");
    }

    private static void Write(string file, string text)
    {
        lock (Gate)
        {
            var line = $"{DateTime.Now:HH:mm:ss} {text}";
            Console.WriteLine(line);
            File.AppendAllText(file, line + Environment.NewLine);
        }
    }
}
