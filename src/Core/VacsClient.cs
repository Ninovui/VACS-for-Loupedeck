namespace Loupedeck.VacsPlugin.Core;

using System.Net.WebSockets;
using System.Text;
using System.Threading.Channels;

/// <summary>Keeps a websocket open to the local Vacs, retrying for as long as it is started.</summary>
public sealed class VacsClient
{
    public static readonly Uri DefaultUrl = new("ws://127.0.0.1:9600/ws");

    private static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(10);

    private readonly Uri _url;
    private readonly TimeSpan _retryDelay;
    private readonly Action<String> _logInfo;
    private readonly Action<Exception, String> _logWarning;
    private CancellationTokenSource? _cancellation;

    // Only set while connected. A queue, because messages must leave in order.
    private volatile Channel<String>? _outgoing;

    public VacsClient(
        Action<String> logInfo,
        Action<Exception, String> logWarning,
        Uri? url = null,
        TimeSpan? retryDelay = null)
    {
        this._logInfo = logInfo;
        this._logWarning = logWarning;
        this._url = url ?? DefaultUrl;
        this._retryDelay = retryDelay ?? TimeSpan.FromSeconds(5);
    }

    public event Action? Connected;

    public event Action? Disconnected;

    public event Action<String>? MessageReceived;

    public Boolean IsConnected => this._outgoing is not null;

    public void Start()
    {
        if (this._cancellation is not null)
        {
            return;
        }

        this._cancellation = new CancellationTokenSource();
        var token = this._cancellation.Token;
        _ = Task.Run(() => this.RunAsync(token), CancellationToken.None);
    }

    public void Stop()
    {
        this._cancellation?.Cancel();
        this._cancellation = null;
    }

    /// <summary>Queues a message. Dropped when not connected.</summary>
    public void Send(String message) => this._outgoing?.Writer.TryWrite(message);

    private async Task RunAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            using (var socket = new ClientWebSocket())
            {
                await this.RunConnectionAsync(socket, token).ConfigureAwait(false);
            }

            try
            {
                await Task.Delay(this._retryDelay, token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    private async Task RunConnectionAsync(ClientWebSocket socket, CancellationToken token)
    {
        var wasConnected = false;

        try
        {
            using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                timeout.CancelAfter(ConnectTimeout);
                await socket.ConnectAsync(this._url, timeout.Token).ConfigureAwait(false);
            }

            wasConnected = true;
            var outgoing = Channel.CreateUnbounded<String>();
            this._outgoing = outgoing;
            _ = this.SendAsync(socket, outgoing.Reader);
            this._logInfo("Connected to Vacs.");
            this.Notify(() => this.Connected?.Invoke());
            await this.ReceiveAsync(socket, token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested || !wasConnected)
        {
            // Stopping, or no answer in time.
        }
        catch (WebSocketException) when (!wasConnected)
        {
            // Expected whenever Vacs isn't running.
        }
        catch (WebSocketException ex)
        {
            this._logInfo($"Vacs connection lost: {ex.Message}");
        }
        catch (Exception ex)
        {
            this._logWarning(ex, "Vacs connection error.");
        }

        if (wasConnected)
        {
            this._outgoing?.Writer.TryComplete();
            this._outgoing = null;
            this._logInfo("Disconnected from Vacs.");
            this.Notify(() => this.Disconnected?.Invoke());
        }
    }

    private async Task SendAsync(ClientWebSocket socket, ChannelReader<String> messages)
    {
        try
        {
            await foreach (var message in messages.ReadAllAsync().ConfigureAwait(false))
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                await socket.SendAsync(Encoding.UTF8.GetBytes(message), WebSocketMessageType.Text, true, timeout.Token).ConfigureAwait(false);
            }
        }
        catch (Exception ex)
        {
            this._logWarning(ex, "Unable to send a message to Vacs.");

            // Nothing more can be sent, so make the receiving side notice and reconnect.
            socket.Abort();
        }
    }

    private async Task ReceiveAsync(ClientWebSocket socket, CancellationToken token)
    {
        var buffer = new Byte[16 * 1024];
        using var message = new MemoryStream();

        while (true)
        {
            var result = await socket.ReceiveAsync(buffer, token).ConfigureAwait(false);

            if (result.MessageType == WebSocketMessageType.Close)
            {
                return;
            }

            message.Write(buffer, 0, result.Count);

            if (!result.EndOfMessage)
            {
                continue;
            }

            var json = Encoding.UTF8.GetString(message.GetBuffer(), 0, (Int32)message.Length);
            message.SetLength(0);

            // One bad message must not drop the connection.
            this.Notify(() => this.MessageReceived?.Invoke(json));
        }
    }

    private void Notify(Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex)
        {
            this._logWarning(ex, "Unable to process a Vacs event.");
        }
    }
}
