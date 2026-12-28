using System.Net;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using GlazeStatus.GlazeWM;

namespace GlazeStatus.Tests;

internal static partial class Tests
{
    private static async Task ConnectionTests()
    {
        // A local, temporary WebSocket peer exercises the real client with
        // interleaved events, fragmented responses and independent sessions.
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(16));
        var token = stop.Token;
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(options => options.Listen(IPAddress.Loopback, 0));
        await using var app = builder.Build();
        app.UseWebSockets();
        int sessions = 0, subscriptions = 0, mutations = 0;
        app.Run(async context =>
        {
            using var peer = await context.WebSockets.AcceptWebSocketAsync();
            int session = Interlocked.Increment(ref sessions);
            bool paused = false, sentConfig = false, vertical = false;
            byte[] buffer = new byte[2048];
            async Task Send(object value)
            {
                var data = JsonSerializer.SerializeToUtf8Bytes(value);
                int mid = data.Length / 2;
                await peer.SendAsync(data.AsMemory(0, mid), WebSocketMessageType.Text, false, token);
                await peer.SendAsync(data.AsMemory(mid), WebSocketMessageType.Text, true, token);
            }
            try
            {
                while (!token.IsCancellationRequested && peer.State == WebSocketState.Open)
                {
                    var message = await peer.ReceiveAsync(buffer, token);
                    if (message.MessageType == WebSocketMessageType.Close) break;
                    string request = Encoding.UTF8.GetString(buffer, 0, message.Count);
                    object? data = null;
                    bool success = true;
                    switch (request)
                    {
                        case "sub -e all":
                            Interlocked.Increment(ref subscriptions);
                            success = session == 1;
                            data = new { subscriptionId = Guid.NewGuid() };
                            break;
                        case "query monitors":
                            data = Tree(MonitorData([Space("1", WorkspaceId, [Window(WindowId)],
                                direction:vertical ? "vertical" : "horizontal")]));
                            if (session == 1 && !sentConfig)
                            {
                                sentConfig = true;
                                await Send(new { messageType = "event_subscription", success = true,
                                    data = new { eventType = "user_config_changed", parsedConfig = new {
                                        workspaces = new[] { new { name = "1", displayName = "网页" },
                                            new { name = "2", displayName = "开发" } } } } });
                            }
                            break;
                        case "query paused": data = paused; break;
                        case "query binding-modes": data = new { bindingModes = Array.Empty<object>() }; break;
                        case "command wm-toggle-pause":
                            Interlocked.Increment(ref mutations);
                            paused = !paused;
                            await Send(new { messageType = "event_subscription", success = true,
                                data = new { eventType = "pause_changed", isPaused = paused } });
                            break;
                        case "test disconnect":
                            await peer.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "restart", token);
                            return;
                        default: success = false; break;
                    }
                    await Send(new { messageType = "client_response", clientMessage = request, success, data });
                    if (request == "query binding-modes" && !vertical)
                    {
                        vertical = true;
                        if (session == 1)
                            await Send(new { messageType = "event_subscription", success = true,
                                data = new { eventType = "tiling_direction_changed" } });
                    }
                }
            }
            catch (Exception ex) when (ex is OperationCanceledException or WebSocketException or IOException) { }
        });
        await app.StartAsync(token);
        var uri = new UriBuilder(app.Urls.Single()) { Scheme = "ws" }.Uri;
        var connection = new Connection(uri, Config);
        var changes = Channel.CreateUnbounded<Desktop?>();
        var warnings = Channel.CreateUnbounded<string>();
        connection.Changed += state => changes.Writer.TryWrite(state);
        connection.Warning += message => warnings.Writer.TryWrite(message);
        Check(!connection.Send("offline"), "no offline command buffered");
        var listen = connection.RunAsync(token);
        async Task<Desktop?> WaitFor(Func<Desktop?, bool> predicate)
        {
            while (true)
            {
                var current = await changes.Reader.ReadAsync(token);
                if (predicate(current)) return current;
            }
        }
        try
        {
            var first = await changes.Reader.ReadAsync(token);
            Check(first?.Focused.Workspaces.Length == 2 && first.Focused.Current.Label == "网页" &&
                first.Focused.Workspaces[1].Label == "开发", "interleaved config update and fragmented UTF-8 response");
            await WaitFor(state => state?.Focused.Current.Direction == Direction.Vertical);
            Check(subscriptions == 1 && mutations == 0, "external direction event triggers an updated snapshot");
            Check(connection.Send("command wm-toggle-pause"), "pause queued");
            await WaitFor(state => state?.Paused == true);
            Check(connection.Send("command wm-toggle-pause"), "resume queued");
            await WaitFor(state => state?.Paused == false && mutations == 2);
            Check(!warnings.Reader.TryRead(out _), "pause and resume do not trigger false errors");
            Check(connection.Send("test command rejected"), "rejection request queued");
            await warnings.Reader.ReadAsync(token);
            Check(sessions == 1 && connection.Send("test disconnect"), "command failure does not drop the session");
            await WaitFor(state => state == null);
            Check(!connection.Send("command wm-toggle-pause"), "connection loss discards stale actions");
            var after = await WaitFor(state => state != null);
            Check(after!.Focused.Workspaces.Length == Config().Length && subscriptions == 2 && mutations == 2,
                "reconnect reloads config, subscribes again and does not replay actions");
            await WaitFor(state => state?.Focused.Current.Direction == Direction.Vertical);
            Check(sessions == 2, "periodic snapshot fallback if subscription is unsupported");
        }
        finally
        {
            stop.Cancel();
            await listen.WaitAsync(TimeSpan.FromSeconds(3));
            await app.StopAsync();
        }
    }
}
