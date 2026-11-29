namespace Loupedeck.VacsPlugin;

/// <summary>
/// The service requires a client application class. This plugin only talks to the local vacs
/// websocket and works whatever application has the focus, so it targets none.
/// </summary>
public class VacsApplication : ClientApplication
{
    protected override String GetProcessName() => "";

    protected override String GetBundleName() => "";
}
