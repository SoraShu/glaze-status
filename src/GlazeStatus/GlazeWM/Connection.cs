using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text.Json;
using System.Threading.Channels;

namespace GlazeStatus.GlazeWM;

internal sealed class Connection
{
    public static readonly Uri Endpoint = new("ws://127.0.0.1:6123");
    private readonly Uri _endpoint;
    private readonly Func<WorkspaceConfig[]> _loadConfig;
    private volatile Session? _active;
    public event Action<Desktop?>? Changed;
    public event Action<string>? Warning;

    public Connection(Uri? endpoint = null, Func<WorkspaceConfig[]>? loadConfig = null)
    {
        _endpoint = endpoint ?? Endpoint;
        _loadConfig = loadConfig ?? WorkspaceConfig.Load;
    }

    public bool Send(string request) => _active?.Enqueue(request) == true;

    public async Task RunAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            try
            {
                await new Session(this).RunAsync(token);
            }
            catch (Exception ex) when (ex is IOException or WebSocketException or OperationCanceledException
                or InvalidDataException or InvalidOperationException or JsonException or ChannelClosedException
                or KeyNotFoundException or FormatException or System.Net.Http.HttpRequestException)
            {
                // A restart invalidates IDs, subscriptions and pending commands.
            }
            finally { _active = null; }
            if (token.IsCancellationRequested) break;
            Changed?.Invoke(null);
            try { await Task.Delay(1500, token); }
            catch (OperationCanceledException) { break; }
        }
    }

    private sealed class Session(Connection owner)
    {
        private readonly ConcurrentQueue<string> _queue = new();
        private readonly Channel<bool> _wake = Channel.CreateBounded<bool>(1);
        private WorkspaceConfig[] _config = [];

        public bool Enqueue(string command)
        {
            if (_queue.Count >= 8) return false;
            _queue.Enqueue(command);
            _wake.Writer.TryWrite(true);
            return true;
        }

        private void OnEvent(JsonElement data)
        {
            if (data.GetProperty("eventType").GetString() == "user_config_changed")
            {
                var updated = WorkspaceConfig.FromEvent(data);
                if (updated.Length > 0) Volatile.Write(ref _config, updated);
            }
            _wake.Writer.TryWrite(true);
        }

        public async Task RunAsync(CancellationToken stop)
        {
            using var socket = new GlazeSocket();
            await socket.ConnectAsync(owner._endpoint, stop);
            using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(stop, socket.Closed);
            var token = lifetime.Token;
            _config = owner._loadConfig();
            var receiving = socket.ReceiveAsync(OnEvent, token);
            try
            {
                bool subscribed = true;
                try { await socket.RequestAsync("sub -e all", token); }
                catch (CommandRejectedException) { subscribed = false; }

                while (!token.IsCancellationRequested)
                {
                    while (_queue.TryDequeue(out var command))
                    {
                        try { await socket.RequestAsync(command, token); }
                        catch (CommandRejectedException)
                        {
                            owner.Warning?.Invoke("GlazeWM 未执行该操作，窗口或工作区可能已变化。");
                        }
                    }
                    var tree = await socket.RequestAsync("query monitors", token);
                    var paused = (await socket.RequestAsync("query paused", token)).GetBoolean();
                    var modes = StateReader.ReadModes(await socket.RequestAsync("query binding-modes", token));
                    var snapshot = StateReader.Read(tree, Volatile.Read(ref _config), paused, modes);
                    owner._active = this;
                    owner.Changed?.Invoke(snapshot);

                    // Batch bursts of related focus/workspace events. A periodic
                    // read also repairs missed events or a dropped subscription.
                    using var wait = CancellationTokenSource.CreateLinkedTokenSource(token);
                    wait.CancelAfter(subscribed ? 10000 : 1000);
                    try { await _wake.Reader.ReadAsync(wait.Token); }
                    catch (OperationCanceledException) when (!token.IsCancellationRequested) { continue; }
                    if (_queue.IsEmpty) await Task.Delay(24, token);
                    _wake.Reader.TryRead(out _);
                }
            }
            finally
            {
                owner._active = null;
                lifetime.Cancel();
                await receiving;
            }
        }
    }
}
