namespace Loupedeck.VacsPlugin.Actions;

using Loupedeck.VacsPlugin.Core;

/// <summary>What a button shows and does, whatever the kind of action it belongs to.</summary>
internal abstract class VacsButton(VacsPlugin plugin)
{
    protected VacsPlugin Vacs { get; } = plugin;

    public virtual void ShortPress()
    {
    }

    public virtual void LongPress() => this.ShortPress();

    /// <summary>What the button looks like: the same text is the same image.</summary>
    public abstract String Svg();

    public virtual BitmapImage Draw(Int32 width, Int32 height) => Art.Render(this.Svg(), width, height);
}

/// <summary>Green when connected, yellow on the phone, red when disconnected, with the own callsign.</summary>
internal sealed class StatusButton(VacsPlugin plugin) : VacsButton(plugin)
{
    public override String Svg()
    {
        var state = this.Vacs.State;

        if (!this.Vacs.Client.IsConnected)
        {
            return Art.Draw(Art.Alert, Art.HeadsetOff, "OFF");
        }

        if (!state.IsConnected)
        {
            return Art.Draw(Art.Alert, Art.HeadsetOff, state.Connection == "connecting" ? "..." : "DISC");
        }

        var name = Art.Split(state.Own?.DisplayName ?? "vacs");
        return state.Current is null ? Art.Draw(Art.On, Art.Headset, name) : Art.Draw(Art.Phone, Art.Talking, name);
    }
}

/// <summary>
/// Answers and hangs up. Gray without a call, blinks with the name of the caller, red with the
/// other party during a call, cut in two when someone else calls during it. A short press ends the
/// call if there is one, or else answers. A long press takes the next call.
/// </summary>
internal sealed class PhoneButton(VacsPlugin plugin) : VacsButton(plugin)
{
    public override void ShortPress()
    {
        if (this.Vacs.State.Current is { } current)
        {
            this.Vacs.Run(this.Vacs.Remote.EndAsync(current));
        }
        else if (this.Vacs.State.Incoming.FirstOrDefault() is { } call)
        {
            this.Vacs.Run(this.Vacs.Remote.AcceptAsync(call));
        }
    }

    public override void LongPress()
    {
        if (this.Vacs.State.Current is { } current && this.Vacs.State.Incoming.FirstOrDefault() is { } next)
        {
            this.Vacs.Run(this.Vacs.Remote.SwitchAsync(current, next));
        }
        else
        {
            this.ShortPress();
        }
    }

    public override String Svg()
    {
        var state = this.Vacs.State;
        var incoming = state.Incoming;
        var current = state.Current;

        if (incoming.Count == 0)
        {
            return current is null ? Art.Draw(Art.Off, Art.Handset) : Art.Draw(Art.Alert, Art.HangUp, Art.Split(state.Name(current)));
        }

        // The one that a press answers.
        var call = incoming[0];
        var caller = state.Name(call.Source);
        var others = incoming.Count > 1 ? $"+{incoming.Count - 1}" : "";

        // The red of the call is just below: black instead of the one of the priority.
        var background = call.IsPriority
            ? this.Vacs.BlinkPhase ? current is null ? Art.Alert : Art.Dark : Art.Phone
            : this.Vacs.BlinkPhase ? Art.Phone : Art.Off;

        return current is null
            ? Art.Draw(background, Art.Ringing, others, Art.Split(caller))
            : Art.DrawWaiting(background, caller, others, state.Name(current));
    }
}

/// <summary>Replays the last radio transmission that vacs recorded. Another press stops it.</summary>
internal sealed class SayAgainButton(VacsPlugin plugin) : VacsButton(plugin)
{
    public override void ShortPress() => this.Vacs.SayAgain();

    public override String Svg() =>
        this.Vacs.SayAgainError is { } error ? Art.Draw(Art.Alert, Art.Replay, error.StartsWith("Nothing", StringComparison.Ordinal) ? "RIEN" : "ERREUR", "SAY AGAIN")
        : this.Vacs.State.SayAgainEnd is not null ? Art.Draw(Art.Phone, Art.Stop, "SAY", "AGAIN")
        : Art.Draw(this.Vacs.Client.IsConnected ? Art.Ready : Art.Dark, Art.Replay, "SAY", "AGAIN");
}

internal enum CallMode
{
    /// <summary>A station by its name.</summary>
    Named,

    /// <summary>Learned from vacs after a long press.</summary>
    Learned,

    /// <summary>The n-th station online.</summary>
    Automatic,
}

/// <summary>Calls a station. Also answers it, and ends the call with it.</summary>
internal sealed class DirectCallButton(VacsPlugin plugin, CallMode mode, Int32 number, String? name)
    : VacsButton(plugin)
{
    public override void ShortPress()
    {
        var state = this.Vacs.State;

        if (this.Find() is not { } target)
        {
            return;
        }

        if (state.Incoming.FirstOrDefault(call => call.IsFrom(target)) is { } incoming)
        {
            this.Vacs.Run(this.Vacs.Remote.AcceptAsync(incoming), target);
        }
        else if (state.Current is { } current)
        {
            // Calling someone else would add them to the call.
            if (current.Has(target))
            {
                this.Vacs.Run(this.Vacs.Remote.EndAsync(current), target);
            }
        }
        else if (state.IsConnected && state.IsOnline(target) && !state.IsOwn(target))
        {
            this.Vacs.Run(this.Vacs.Remote.CallAsync(target, false), target);
        }
        else
        {
            state.Fail(target, DateTime.UtcNow);
        }
    }

    public override void LongPress()
    {
        if (mode == CallMode.Learned && this.Vacs.State.IsConnected)
        {
            this.Vacs.ToggleLearning(number);
        }
        else
        {
            this.ShortPress();
        }
    }

    public override String Svg()
    {
        var state = this.Vacs.State;
        var phase = this.Vacs.BlinkPhase;

        if (mode == CallMode.Learned && this.Vacs.Learning == number)
        {
            return Art.Draw(phase ? Art.Learning : Art.Off, Art.Ringing, "Appelle", "dans vacs");
        }

        if (this.Find() is not { } target)
        {
            return Art.Draw(Art.Dark, Art.Empty, mode == CallMode.Automatic ? $"AUTO {number}" : $"VIDE {number}");
        }

        var lines = Art.Split(state.Name(target));

        if (state.Incoming.FirstOrDefault(call => call.IsFrom(target)) is { } incoming)
        {
            var on = incoming.IsPriority ? Art.Alert : Art.Phone;
            return Art.Draw(phase ? on : incoming.IsPriority ? Art.Phone : Art.Off, Art.Ringing, lines);
        }

        if (state.Current is { } current && current.Has(target))
        {
            return Art.Draw(current.IsAccepted || phase ? Art.Phone : Art.Ready, current.IsAccepted ? Art.Talking : Art.Ringing, lines);
        }

        if (this.Vacs.IsFailed(target))
        {
            return Art.Draw(phase ? Art.Alert : Art.Dark, Art.HangUp, lines);
        }

        return state.IsConnected && state.IsOnline(target) && !state.IsOwn(target)
            ? Art.Draw(Art.Ready, Art.Handset, lines)
            : Art.Draw(Art.Dark, Art.Handset, lines);
    }

    private Target? Find() => mode switch
    {
        CallMode.Learned => this.Vacs.Learned(number),
        CallMode.Automatic => this.Vacs.State.Callable().ElementAtOrDefault(number - 1) is { } station ? new Target(Target.Station, station) : null,
        _ => this.Vacs.Directory.Resolve(name),
    };
}
