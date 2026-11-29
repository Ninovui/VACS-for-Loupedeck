namespace Loupedeck.VacsPlugin.Actions;

using System.Collections.Concurrent;
using System.Diagnostics;

/// <summary>Tells the short presses from the long ones, on the physical keys.</summary>
internal sealed class PressDetector
{
    private const Int32 LongPressMs = 500;

    private readonly ConcurrentDictionary<String, Int64> _presses = new();

    // The press is claimed so that the service doesn't run the command right away: whether it
    // is a short or a long one is only known later.
    public Boolean Process(DeviceButtonEvent2 buttonEvent, VacsButton button)
    {
        var key = $"{buttonEvent.DeviceId}/{buttonEvent.ControlId}";

        switch (buttonEvent.EventType)
        {
            case DeviceButtonEventType.Press:
                this._presses[key] = Stopwatch.GetTimestamp();
                break;

            case DeviceButtonEventType.LongPress:
                if (this._presses.TryRemove(key, out _))
                {
                    button.LongPress();
                }

                break;

            case DeviceButtonEventType.Release:
                if (this._presses.TryRemove(key, out var start))
                {
                    if (Stopwatch.GetElapsedTime(start).TotalMilliseconds > LongPressMs)
                    {
                        button.LongPress();
                    }
                    else
                    {
                        button.ShortPress();
                    }
                }

                break;
        }

        return true;
    }

    public static Boolean Process(DeviceTouchEvent touchEvent, VacsButton button)
    {
        if (touchEvent.EventType != DeviceTouchEventType.LongPress)
        {
            return false;
        }

        button.LongPress();
        return true;
    }
}
