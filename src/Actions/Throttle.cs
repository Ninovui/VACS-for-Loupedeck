namespace Loupedeck.VacsPlugin.Actions;

/// <summary>Groups close calls together without ever postponing them forever.</summary>
internal sealed class Throttle
{
    private readonly Int32 _delayMs;
    private readonly Timer _timer;
    private Int32 _isPending;

    public Throttle(Action action, Int32 delayMs)
    {
        this._delayMs = delayMs;
        this._timer = new Timer(_ =>
        {
            Interlocked.Exchange(ref this._isPending, 0);
            action();
        });
    }

    public void Request()
    {
        if (Interlocked.Exchange(ref this._isPending, 1) == 0)
        {
            this._timer.Change(this._delayMs, Timeout.Infinite);
        }
    }

    public void Cancel()
    {
        this._timer.Change(Timeout.Infinite, Timeout.Infinite);
        Interlocked.Exchange(ref this._isPending, 0);
    }
}
