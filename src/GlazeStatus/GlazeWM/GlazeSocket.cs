using System.Buffers;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;

namespace GlazeStatus.GlazeWM;

// One reader per socket. GlazeWM may interleave any number of subscription
// events with a response and identifies that response by its exact request.
internal sealed class GlazeSocket : IDisposable
{
    private readonly ClientWebSocket _socket = new();
    private readonly Channel<JsonElement> _responses = Channel.CreateBounded<JsonElement>(1);
    private readonly CancellationTokenSource _closed = new();

    public CancellationToken Closed => _closed.Token;

    public async Task ConnectAsync(Uri uri, CancellationToken token)
    {
        _socket.Options.Proxy = null;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(3));
        await _socket.ConnectAsync(uri, timeout.Token);
    }

    public async Task ReceiveAsync(Action<JsonElement> onEvent, CancellationToken token)
    {
        var frame = new ArrayBufferWriter<byte>(16384);
        try
        {
            while (!token.IsCancellationRequested)
            {
                frame.Clear();
                ValueWebSocketReceiveResult part;
                do
                {
                    part = await _socket.ReceiveAsync(frame.GetMemory(4096), token);
                    if (part.MessageType == WebSocketMessageType.Close) return;
                    frame.Advance(part.Count);
                    if (frame.WrittenCount > 16 * 1024 * 1024)
                        throw new InvalidDataException("GlazeWM message too large.");
                } while (!part.EndOfMessage);

                using var json = JsonDocument.Parse(frame.WrittenMemory, new JsonDocumentOptions { MaxDepth = 256 });
                var message = json.RootElement;
                switch (message.GetProperty("messageType").GetString())
                {
                    case "event_subscription":
                        if (message.GetProperty("success").GetBoolean())
                            onEvent(message.GetProperty("data"));
                        break;
                    case "client_response":
                        if (!_responses.Writer.TryWrite(message.Clone()))
                            throw new InvalidDataException("Unexpected extra GlazeWM response.");
                        break;
                }
            }
        }
        finally
        {
            _responses.Writer.TryComplete();
            _closed.Cancel();
        }
    }

    // Only the session loop writes. Abandon the entire session on a timeout
    // so a late response cannot be matched to a new command.
    public async Task<JsonElement> RequestAsync(string request, CancellationToken token)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token, Closed);
        timeout.CancelAfter(TimeSpan.FromSeconds(3));
        await _socket.SendAsync(Encoding.UTF8.GetBytes(request), WebSocketMessageType.Text, true, timeout.Token);
        var response = await _responses.Reader.ReadAsync(timeout.Token);
        if (response.GetProperty("clientMessage").GetString() != request)
            throw new InvalidDataException("Unexpected GlazeWM response.");
        if (!response.GetProperty("success").GetBoolean()) throw new CommandRejectedException();
        return response.GetProperty("data");
    }

    public void Dispose()
    {
        _socket.Dispose();
        _closed.Dispose();
    }
}

internal sealed class CommandRejectedException : IOException;
