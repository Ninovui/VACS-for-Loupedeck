namespace Loupedeck.VacsPlugin.Core;

using System.Text.Json;

public sealed record MenuItem(String Id, String Label);

/// <summary>The stations by FIR, platform and position, as named sub-menus.</summary>
public static class StationMenu
{
    private static readonly Dictionary<String, String> FirNames = new()
    {
        ["LFBB"] = "Bordeaux", ["LFEE"] = "Reims", ["LFFF"] = "Paris", ["LFMM"] = "Marseille", ["LFRR"] = "Brest",
    };

    private static readonly Dictionary<String, String> TypeNames = new()
    {
        ["DEL"] = "Prévol", ["RMP"] = "Trafic", ["GND"] = "Sol", ["TWR"] = "Tour", ["APP"] = "Approche", ["DEP"] = "Départ", ["CTR"] = "Centre", ["FMP"] = "FMP",
    };

    // In the order of a flight.
    private static readonly List<String> TypeOrder = ["DEL", "RMP", "GND", "TWR", "DEP", "APP", "CTR"];

    private static readonly SortedDictionary<String, List<String>> Stations = StationDirectory.LoadFirs();
    private static readonly Dictionary<String, String> Names = Load("names.json");
    private static readonly Dictionary<String, String> Frequencies = Load("frequencies.json");

    public static IReadOnlyList<MenuItem> Firs { get; } =
        Stations.Keys.Select(fir => new MenuItem(fir, $"{fir} - {FirNames.GetValueOrDefault(fir, fir)}")).ToList();

    /// <summary>FIR sectors first, then the airports.</summary>
    public static IReadOnlyList<MenuItem> Platforms(String fir) => Stations.GetValueOrDefault(fir, [])
        .Select(Platform)
        .Distinct()
        .OrderBy(platform => platform == fir ? 0 : 1)
        .ThenBy(platform => platform, StringComparer.Ordinal)
        .Select(platform => new MenuItem(platform, Names.TryGetValue(platform, out var name) ? $"{platform} - {name}" : platform))
        .ToList();

    public static IReadOnlyList<MenuItem> Positions(String fir, String platform) => Stations.GetValueOrDefault(fir, [])
        .Where(station => Platform(station) == platform)
        .OrderBy(station => TypeOrder.IndexOf(station.Split('_')[^1]))
        .ThenBy(station => station, StringComparer.Ordinal)
        .Select(station => new MenuItem(station, Label(station)))
        .ToList();

    public static String Platform(String station) => station.Split('_')[0];

    // LFML_MAC_APP is "Approche MAC - 120.205 (LFML_MAC_APP)", LFMM_LS "Secteur LS (LFMM_LS)".
    private static String Label(String station) =>
        $"{Description(station)}{(Frequencies.TryGetValue(station, out var frequency) ? $" - {frequency}" : "")} ({station})";

    private static String Description(String station)
    {
        var parts = station.Split('_')[1..];

        if (parts.Length == 0)
        {
            return "Station";
        }

        if (!TypeNames.TryGetValue(parts[^1], out var type))
        {
            return $"Secteur {String.Join(' ', parts)}";
        }

        // I is how vacs marks an information position.
        var detail = String.Join(' ', parts[..^1]);
        return $"{type}{(detail.Length == 0 ? "" : detail == "I" ? " info" : $" {detail}")}";
    }

    private static Dictionary<String, String> Load(String resource)
    {
        using var stream = typeof(StationMenu).Assembly.GetManifestResourceStream(resource)
            ?? throw new InvalidOperationException($"Missing {resource}.");
        return JsonSerializer.Deserialize<Dictionary<String, String>>(stream)!;
    }
}
