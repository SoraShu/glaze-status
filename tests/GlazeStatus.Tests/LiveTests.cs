using System.Threading.Channels;
using GlazeStatus.GlazeWM;

namespace GlazeStatus.Tests;

internal static partial class Tests
{
    private static async Task CheckLiveAsync()
    {
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        var token = stop.Token;
        var configured = WorkspaceConfig.Load();
        Console.WriteLine($"Configured workspaces = {configured.Length}");
        var states = Channel.CreateUnbounded<Desktop?>();
        var connection = new Connection();
        connection.Changed += state => states.Writer.TryWrite(state);
        var run = connection.RunAsync(token);
        try
        {
            var state = await states.Reader.ReadAsync(token) ?? throw new Exception("No GlazeWM state received");
            var screen = state.Focused;
            Console.WriteLine($"Active monitor {screen.X},{screen.Y} · workspaces {screen.Workspaces.Length}" +
                $" · current #{screen.Current.Number} · {screen.Current.Kind} · {screen.Current.Direction}");
            Check(state.Monitors.Length > 0 && state.Monitors.All(m => m.Current.Subject != Guid.Empty),
                "real monitor and command targets");
            Check(configured.All(c => state.Monitors.SelectMany(m => m.Workspaces).Count(w => w.Name == c.Name) == 1),
                "live and dormant workspaces each appear once");
            using var socket = new GlazeSocket();
            await socket.ConnectAsync(Connection.Endpoint, token);
            var receiving = socket.ReceiveAsync(_ => { }, token);
            try
            {
                var result = await socket.RequestAsync("query tiling-direction", token);
                var direction = result.GetProperty("tilingDirection").GetString();
                Check(direction == screen.Current.Direction.ToString().ToLowerInvariant(),
                    "nearest split direction agrees with query tiling-direction");
                var focused = await socket.RequestAsync("query focused", token);
                Check(focused.GetProperty("focused").GetProperty("id").GetGuid() == screen.Current.Subject,
                    "live subject agrees with query focused");
                Check((await socket.RequestAsync("query paused", token)).GetBoolean() == state.Paused,
                    "paused state agrees with GlazeWM");
            }
            finally
            {
                stop.Cancel();
                try { await receiving; } catch (OperationCanceledException) { }
            }
        }
        finally
        {
            stop.Cancel();
            await run;
        }
    }
}
