namespace Loupedeck.VacsPlugin.Actions;

using Loupedeck.VacsPlugin.Core;

/// <summary>
/// The actions that need no setting. Each one is a parameter, shown by the Loupedeck software as
/// a separate action: unlike an action with an editor, it asks for no name.
/// </summary>
public class ReadyCommand : PluginDynamicCommand
{
    public const Int32 NumberCount = 16;

    // What the Loupedeck software makes sub-folders with.
    private const String Separator = "###";

    private readonly PressDetector _presses = new();
    private readonly Throttle _redraw;
    private readonly RedrawTracker _tracker;
    private readonly Dictionary<String, String> _names = [];

    private readonly ImageKeeper _images;

    public ReadyCommand()
    {
        this._images = new ImageKeeper(this.ActionImageChanged, (exception, message) => this.Plugin.Log.Warning(exception, message));
        // Only the image: without this, the name is written over it.
        this.IsWidget = true;
        this._redraw = new Throttle(this.Redraw, 40);

        this.Add("status", "vacs status", "Phone");
        this.Add("answer", "Décrocher / Raccrocher", "Phone");
        this.Add("sayagain", "SAY AGAIN (réécouter la dernière transmission)", "Phone");

        this.Add("change", "Changer un bouton appris", $"Direct call{Separator}Appris depuis vacs");

        for (var i = 1; i <= NumberCount; i++)
        {
            this.Add($"learned:{i}", $"Appris {i} (vide : appui long, puis appelle dans vacs)", $"Direct call{Separator}Appris depuis vacs");
        }

        for (var i = 1; i <= NumberCount; i++)
        {
            this.Add($"auto:{i}", $"Station en ligne {i}", $"Direct call{Separator}Automatique");
        }

        // FIR, platform, position: only the positions that each platform has.
        foreach (var fir in StationMenu.Firs)
        {
            foreach (var platform in StationMenu.Platforms(fir.Id))
            {
                foreach (var position in StationMenu.Positions(fir.Id, platform.Id))
                {
                    this.Add($"station:{position.Id}", position.Label, String.Join(Separator, "Direct call", fir.Label, platform.Label));
                }
            }
        }

        this._tracker = new RedrawTracker(this._names.Keys, id => this.Find(id)?.Svg(), this.ActionImageChanged);
    }

    internal static VacsButton? Create(VacsPlugin plugin, String? parameter) => parameter?.Split(':', 2) switch
    {
        ["status"] => new StatusButton(plugin),

        // The second one is no longer in the list, but may still be on keys.
        ["answer"] or ["hangup"] => new PhoneButton(plugin),
        ["sayagain"] => new SayAgainButton(plugin),
        ["change"] => new ChangeButton(plugin),
        ["learned", var number] when Int32.TryParse(number, out var n) => new DirectCallButton(plugin, CallMode.Learned, n, null),
        ["auto", var number] when Int32.TryParse(number, out var n) => new DirectCallButton(plugin, CallMode.Automatic, n, null),
        ["station", var station] => new DirectCallButton(plugin, CallMode.Named, 0, station),
        _ => null,
    };

    protected override Boolean OnLoad()
    {
        this._images.Start();
        ((VacsPlugin)this.Plugin).RedrawRequested += this._redraw.Request;
        this._tracker.Start();
        this.Plugin.Log.Info($"{this._names.Count} ready actions loaded.");
        return true;
    }

    protected override Boolean OnUnload()
    {
        this._images.Stop();
        ((VacsPlugin)this.Plugin).RedrawRequested -= this._redraw.Request;
        this._redraw.Cancel();
        return true;
    }

    protected override void RunCommand(String actionParameter) => this.Find(actionParameter)?.ShortPress();

    protected override Boolean ProcessTouchEvent(String actionParameter, DeviceTouchEvent touchEvent) =>
        this.Find(actionParameter) is { } button && PressDetector.Process(touchEvent, button);

    protected override Boolean ProcessButtonEvent2(String actionParameter, DeviceButtonEvent2 buttonEvent) =>
        this.Find(actionParameter) is { } button && this._presses.Process(buttonEvent, button);

    protected override String GetCommandDisplayName(String actionParameter, PluginImageSize imageSize) =>
        this._names.GetValueOrDefault(actionParameter ?? "", "vacs");

    protected override BitmapImage? GetCommandImage(String actionParameter, PluginImageSize imageSize) =>
        this._images.Get(actionParameter, () => this.Draw(actionParameter, imageSize));

    private BitmapImage? Draw(String? actionParameter, PluginImageSize imageSize)
    {
        using var size = new BitmapBuilder(imageSize);
        return this.Find(actionParameter)?.Draw(size.Width, size.Height);
    }

    private void Redraw() => this._tracker.Run();

    private VacsButton? Find(String? parameter) => Create((VacsPlugin)this.Plugin, parameter);

    private void Add(String id, String name, String group)
    {
        this._names[id] = name;
        this.AddParameter(id, name, group);
    }
}
