namespace Loupedeck.VacsPlugin;

using Loupedeck.VacsPlugin.Core;

public class VacsPlugin : Plugin
{
    private const Int32 BlinkMs = 500;

    private static readonly TimeSpan LearnDuration = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan ChangeDuration = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan FailureDuration = TimeSpan.FromSeconds(3);

    private readonly Timer _blink;

    // Reading a setting of the plugin is slow.
    private readonly System.Collections.Concurrent.ConcurrentDictionary<String, Target?> _memory = new();
    private DateTime _learnEnd;
    private DateTime _changeEnd;
    private Boolean _wasBlinking;

    /// <summary>Universal plugin: usable from any profile, not only when vacs has focus.</summary>
    public override Boolean HasNoApplication => true;

    public override Boolean UsesApplicationApiOnly => true;

    internal VacsState State { get; } = new();

    internal VacsClient Client { get; }

    internal VacsRemote Remote { get; }

    internal StationDirectory Directory { get; }

    /// <summary>Alternates while something blinks.</summary>
    internal Boolean BlinkPhase { get; private set; } = true;

    /// <summary>Memory number that waits for a call to learn, or 0.</summary>
    internal Int32 Learning { get; private set; }

    /// <summary>Raised when buttons may have to be drawn again.</summary>
    internal event Action? RedrawRequested;

    public VacsPlugin()
    {
        void LogWarning(Exception exception, String message) => this.Log.Warning(exception, message);

        this.Client = new VacsClient(message => this.Log.Info(message), LogWarning);
        this.Remote = new VacsRemote(this.Client, this.State, LogWarning);
        this.Directory = new StationDirectory(this.State);
        this._blink = new Timer(_ => this.OnBlink());

        this.Client.Connected += this.RequestRedraw;
        this.Client.Disconnected += this.RequestRedraw;
        this.State.Changed += this.RequestRedraw;
        this.State.CallPlaced += this.OnCallPlaced;
    }

    public override void Load()
    {
        this.Client.Start();
        this._blink.Change(BlinkMs, BlinkMs);
    }

    public override void Unload()
    {
        this._blink.Change(Timeout.Infinite, Timeout.Infinite);
        this.Client.Stop();
    }

    internal Boolean IsFailed(Target? target) =>
        target is not null && this.State.LastFailure is { } failure && failure.Target == target && DateTime.UtcNow - failure.Time < FailureDuration;

    /// <summary>Whether the next press on a learned button changes what it holds.</summary>
    internal Boolean IsChanging { get; private set; }

    /// <summary>Waits for a learned button to be pressed, or stops waiting.</summary>
    internal void ToggleChanging()
    {
        this.IsChanging = !this.IsChanging && this.State.IsConnected;
        this._changeEnd = DateTime.UtcNow + ChangeDuration;
        this.RequestRedraw();
    }

    /// <summary>Waits for the next call placed in vacs, or stops waiting.</summary>
    internal void ToggleLearning(Int32 number)
    {
        this.IsChanging = false;
        this.Learning = this.Learning == number ? 0 : number;
        this._learnEnd = DateTime.UtcNow + LearnDuration;
        this.RequestRedraw();
    }

    /// <summary>What a memory holds for the position, which is different for each of them.</summary>
    internal Target? Learned(Int32 number) =>
        this.MemoryName(number) is { } name ? this._memory.GetOrAdd(name, this.ReadMemory) : null;

    internal void Run(Task<String?> command, Target? target = null) => _ = Task.Run(async () =>
    {
        try
        {
            if (await command.ConfigureAwait(false) is { } error)
            {
                this.Log.Warning(error);

                if (target is not null)
                {
                    this.State.Fail(target, DateTime.UtcNow);
                }
            }
        }
        catch (Exception ex)
        {
            this.Log.Warning(ex, "Command failed.");
        }
    });

    private Target? ReadMemory(String name) =>
        this.TryGetPluginSetting(name, out var value) && value?.Split(':', 2) is [var kind, var id] ? new Target(kind, id) : null;

    /// <summary>Replays the last transmission, and tells for a while if it couldn't.</summary>
    internal void SayAgain() => _ = Task.Run(async () =>
    {
        try
        {
            this.SayAgainError = await this.Remote.SayAgainAsync().ConfigureAwait(false);

            if (this.SayAgainError is { } error)
            {
                this.Log.Warning($"Say again: {error}");
                this.RequestRedraw();
                await Task.Delay(FailureDuration).ConfigureAwait(false);
                this.SayAgainError = null;
                this.RequestRedraw();
            }
        }
        catch (Exception ex)
        {
            this.Log.Warning(ex, "Say again failed.");
        }
    });

    private String? MemoryName(Int32 number) =>
        this.State.Own is { } own ? $"memory_{own.PositionId ?? own.DisplayName}_{number}" : null;

    internal String? SayAgainError { get; private set; }

    private void RequestRedraw() => this.RedrawRequested?.Invoke();

    private void OnCallPlaced(Target target)
    {
        if (this.Learning != 0 && this.MemoryName(this.Learning) is { } name)
        {
            this.SetPluginSetting(name, $"{target.Kind}:{target.Id}");
            this._memory[name] = target;
            this.Log.Info($"Memory {this.Learning} learned {target.Id}.");
            this.Learning = 0;
        }
    }

    private void OnBlink()
    {
        if (this.Learning != 0 && DateTime.UtcNow > this._learnEnd)
        {
            this.Learning = 0;
        }

        if (this.State.SayAgainEnd is { } end && DateTime.UtcNow > end)
        {
            this.State.SetSayAgain(null);
        }

        if (this.IsChanging && DateTime.UtcNow > this._changeEnd)
        {
            this.IsChanging = false;
        }

        var isBlinking = this.Learning != 0
            || this.IsChanging
            || this.State.Incoming.Count > 0
            || this.State.Current is { IsAccepted: false }
            || (this.State.LastFailure is { } failure && DateTime.UtcNow - failure.Time < FailureDuration);

        // One more time once it is over, to draw the buttons as they were.
        if (isBlinking || this._wasBlinking)
        {
            this.BlinkPhase = !isBlinking || !this.BlinkPhase;
            this.RequestRedraw();
        }

        this._wasBlinking = isBlinking;
    }
}
