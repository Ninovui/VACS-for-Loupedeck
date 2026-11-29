namespace Loupedeck.VacsPlugin.Actions;

/// <summary>
/// Tells which buttons look different since the last time. Without it, every button of the plugin
/// would be drawn again at each change, even the ones that aren't on the device.
/// </summary>
internal sealed class RedrawTracker(IEnumerable<String> ids, Func<String, String?> describe, Action<String> redraw)
{
    private readonly Lock _lock = new();
    private readonly Dictionary<String, String?> _last = ids.ToDictionary(id => id, _ => (String?)null);

    /// <summary>Takes the present state as already drawn.</summary>
    public void Start() => this.Update(_ => { });

    public void Run() => this.Update(redraw);

    private void Update(Action<String> changed)
    {
        lock (this._lock)
        {
            foreach (var id in this._last.Keys.ToList())
            {
                var description = describe(id);

                if (description != this._last[id])
                {
                    this._last[id] = description;
                    changed(id);
                }
            }
        }
    }
}
