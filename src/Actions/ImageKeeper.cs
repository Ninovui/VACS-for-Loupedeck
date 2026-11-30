namespace Loupedeck.VacsPlugin.Actions;

/// <summary>
/// Keeps the images there. The service asks for an image once, and keeps what it got, even nothing
/// if the plugin wasn't ready: the buttons that were asked lately are drawn again now and then.
/// </summary>
internal sealed class ImageKeeper
{
    private const Int32 FirstMs = 3000;
    private const Int32 PeriodMs = 20000;
    private const Int32 RetryMs = 500;
    private const Int32 Maximum = 60;

    private readonly Lock _lock = new();
    private readonly Dictionary<String, Int64> _asked = [];
    private readonly Action<String> _redraw;
    private readonly Action<Exception, String> _logWarning;
    private readonly Timer _timer;
    private Int64 _count;

    public ImageKeeper(Action<String> redraw, Action<Exception, String> logWarning)
    {
        this._redraw = redraw;
        this._logWarning = logWarning;
        this._timer = new Timer(_ => this.RedrawAll());
    }

    public void Start() => this._timer.Change(FirstMs, PeriodMs);

    public void Stop() => this._timer.Change(Timeout.Infinite, Timeout.Infinite);

    public BitmapImage? Get(String? id, Func<BitmapImage?> draw)
    {
        if (id is not null)
        {
            lock (this._lock)
            {
                this._asked[id] = ++this._count;

                if (this._asked.Count > 2 * Maximum)
                {
                    foreach (var old in this._asked.OrderBy(pair => pair.Value).Take(Maximum).Select(pair => pair.Key).ToList())
                    {
                        this._asked.Remove(old);
                    }
                }
            }
        }

        try
        {
            return draw();
        }
        catch (Exception ex)
        {
            this._logWarning(ex, $"Unable to draw {id}.");
            this._timer.Change(RetryMs, PeriodMs);
            return null;
        }
    }

    internal IReadOnlyList<String> Lately()
    {
        lock (this._lock)
        {
            return this._asked.OrderByDescending(pair => pair.Value).Take(Maximum).Select(pair => pair.Key).ToList();
        }
    }

    private void RedrawAll()
    {
        foreach (var id in this.Lately())
        {
            try
            {
                this._redraw(id);
            }
            catch (Exception ex)
            {
                this._logWarning(ex, $"Unable to redraw {id}.");
            }
        }
    }
}
