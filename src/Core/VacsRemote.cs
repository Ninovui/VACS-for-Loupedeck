namespace Loupedeck.VacsPlugin.Core;

using System.Collections.Concurrent;
using System.Text.Json;

/// <summary>Speaks the remote control API of vacs: subscribes, loads the state, runs commands.</summary>
public sealed class VacsRemote
{
    private static readonly TimeSpan CommandTimeout = TimeSpan.FromSeconds(11);

    private readonly VacsClient _client;
    private readonly VacsState _state;
    private readonly Action<Exception, String> _logWarning;
    private readonly ConcurrentDictionary<String, TaskCompletionSource<(JsonElement? Data, String? Error)>> _pending = new();
    private Int64 _lastId;

    public VacsRemote(VacsClient client, VacsState state, Action<Exception, String> logWarning)
    {
        this._client = client;
        this._state = state;
        this._logWarning = logWarning;
        client.Connected += this.OnConnected;
        client.Disconnected += this.OnDisconnected;
        client.MessageReceived += this.OnMessage;
    }

    /// <summary>Runs a command. The error is null if it succeeded.</summary>
    public async Task<(JsonElement? Data, String? Error)> InvokeAsync(String command, Object? arguments = null)
    {
        if (!this._client.IsConnected)
        {
            return (null, "vacs can't be reached.");
        }

        var id = Interlocked.Increment(ref this._lastId).ToString();
        var answer = new TaskCompletionSource<(JsonElement?, String?)>(TaskCreationOptions.RunContinuationsAsynchronously);
        this._pending[id] = answer;

        try
        {
            this._client.Send(JsonSerializer.Serialize(new { type = "invoke", id, cmd = command, args = arguments ?? new { } }));
            return await answer.Task.WaitAsync(CommandTimeout).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            return (null, "vacs didn't answer.");
        }
        finally
        {
            this._pending.TryRemove(id, out _);
        }
    }

    public async Task<String?> AcceptAsync(Call call) =>
        (await this.InvokeAsync("signaling_accept_call", new { callId = call.Id }).ConfigureAwait(false)).Error;

    public async Task<String?> EndAsync(Call call) =>
        (await this.InvokeAsync("signaling_end_call", new { callId = call.Id }).ConfigureAwait(false)).Error;

    /// <summary>Takes another call: vacs refuses to answer while one is on, unless set otherwise.</summary>
    public async Task<String?> SwitchAsync(Call current, Call next) =>
        await this.EndAsync(current).ConfigureAwait(false) ?? await this.AcceptAsync(next).ConfigureAwait(false);

    public async Task<String?> CallAsync(Target target, Boolean isPriority)
    {
        if (this._state.CallSource() is not { } source)
        {
            return "Not logged in to vacs.";
        }

        var arguments = new { targets = new[] { target.ToArgument() }, source, prio = isPriority };
        return (await this.InvokeAsync("signaling_invite_to_call", arguments).ConfigureAwait(false)).Error;
    }

    /// <summary>
    /// Replays the last radio transmission that vacs recorded, or stops. The data is the recording,
    /// null when there is none.
    /// </summary>
    public async Task<String?> SayAgainAsync()
    {
        if (this._state.SayAgainEnd is not null)
        {
            var stopped = await this.InvokeAsync("playback_stop").ConfigureAwait(false);
            this._state.SetSayAgain(null);
            return stopped.Error;
        }

        var (data, error) = await this.InvokeAsync("playback_say_again", new { deviceType = this._state.PlaybackDevice }).ConfigureAwait(false);

        if (error is not null)
        {
            return error;
        }

        if (data is not { ValueKind: JsonValueKind.Object } clip)
        {
            return "Nothing recorded yet.";
        }

        // The end is told by vacs: this is only in case it isn't.
        var duration = clip.TryGetProperty("durationMs", out var ms) && ms.ValueKind == JsonValueKind.Number ? ms.GetDouble() : 60000;
        this._state.SetSayAgain(DateTime.UtcNow.AddMilliseconds(duration + 1500));
        return null;
    }

    private void OnConnected()
    {
        foreach (var name in VacsState.Events)
        {
            this._client.Send(JsonSerializer.Serialize(new { type = "subscribe", @event = name }));
        }

        _ = Task.Run(this.LoadAsync);
    }

    private async Task LoadAsync()
    {
        try
        {
            var (data, error) = await this.InvokeAsync("remote_get_session_state").ConfigureAwait(false);

            if (data is { } snapshot)
            {
                this._state.Apply(snapshot);

                // Calls aren't part of the snapshot: vacs sends them as store:sync events.
                await this.InvokeAsync("remote_request_store_sync").ConfigureAwait(false);
            }
            else if (error is not null)
            {
                this._logWarning(new InvalidOperationException(error), "Unable to load the state of vacs.");
            }
        }
        catch (Exception ex)
        {
            this._logWarning(ex, "Unable to load the state of vacs.");
        }
    }

    private void OnDisconnected()
    {
        foreach (var answer in this._pending.Values)
        {
            answer.TrySetResult((null, "Connection to vacs lost."));
        }

        this._state.Reset();
    }

    private void OnMessage(String json)
    {
        using var document = JsonDocument.Parse(json);
        var message = document.RootElement;

        switch (Json.Text(message, "type"))
        {
            case "event" when Json.Text(message, "name") is { } name:
                message.TryGetProperty("payload", out var payload);
                this._state.Process(name, payload, DateTime.UtcNow);
                break;

            case "response" when Json.Text(message, "id") is { } id && this._pending.TryGetValue(id, out var answer):
                answer.TrySetResult(Json.Flag(message, "ok") == true
                    ? (message.TryGetProperty("data", out var data) ? data.Clone() : default, null)
                    : (null, Describe(message)));
                break;
        }
    }

    private static String Describe(JsonElement message) => Json.Object(message, "error") is { } error
        ? $"{Json.Text(error, "title")}: {Json.Text(error, "detail")}"
        : "Unknown error.";
}
