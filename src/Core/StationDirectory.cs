namespace Loupedeck.VacsPlugin.Core;

using System.Text.Json;

/// <summary>Finds who to call from a name: what is online in vacs, and the French stations it knows.</summary>
public sealed class StationDirectory
{
    private readonly VacsState _state;
    private readonly Dictionary<String, String> _known;

    public StationDirectory(VacsState state)
    {
        this._state = state;
        this.Firs = LoadFirs();
        this._known = this.Firs.Values.SelectMany(list => list).DistinctBy(Normalize).ToDictionary(Normalize);
    }

    /// <summary>Stations by FIR, from the vacs dataset.</summary>
    public SortedDictionary<String, List<String>> Firs { get; }

    public static SortedDictionary<String, List<String>> LoadFirs()
    {
        using var stream = typeof(StationDirectory).Assembly.GetManifestResourceStream("stations.json")
            ?? throw new InvalidOperationException("Missing station list.");
        return JsonSerializer.Deserialize<SortedDictionary<String, List<String>>>(stream)!;
    }

    /// <summary>
    /// Understands the name of a station (LFML_TWR, or "lfml twr"), the label of a key in vacs,
    /// or the callsign of someone online. An unknown name is taken for a station.
    /// </summary>
    public Target? Resolve(String? name)
    {
        if (String.IsNullOrWhiteSpace(name))
        {
            return null;
        }

        var key = Normalize(name);

        if (this._state.OnlineStations.FirstOrDefault(station => Normalize(station) == key) is { } online)
        {
            return new Target(Target.Station, online);
        }

        if (this._state.Page.FirstOrDefault(page => Normalize(page.StationId) == key) is { } onPage)
        {
            return new Target(Target.Station, onPage.StationId);
        }

        if (this._state.Page.FirstOrDefault(page => page.Label.Length > 0 && Normalize(page.Label) == key) is { } labelled)
        {
            return new Target(Target.Station, labelled.StationId);
        }

        // A position is better than a CID: it stays right when the controller changes.
        if (this._state.Clients.FirstOrDefault(client => Normalize(client.PositionId ?? "") == key) is { PositionId: { } position })
        {
            return new Target(Target.Position, position);
        }

        if (this._state.Clients.FirstOrDefault(client => Normalize(client.DisplayName) == key) is { } client)
        {
            return new Target(Target.Client, client.Id);
        }

        return new Target(Target.Station, this._known.GetValueOrDefault(key, key));
    }

    private static String Normalize(String name) =>
        String.Join('_', name.ToUpperInvariant().Split([' ', '_', '-', '.', '/'], StringSplitOptions.RemoveEmptyEntries));
}
