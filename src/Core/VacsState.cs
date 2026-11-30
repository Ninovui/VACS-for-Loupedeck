namespace Loupedeck.VacsPlugin.Core;

using System.Text.Json;

/// <summary>Someone who can be called: a station, a position or a client (CID).</summary>
public sealed record Target(String Kind, String Id)
{
    public const String Station = "station";
    public const String Position = "position";
    public const String Client = "client";

    public Dictionary<String, String> ToArgument() => new() { [this.Kind] = this.Id };

    public static Target? Parse(JsonElement value)
    {
        foreach (var kind in new[] { Station, Position, Client })
        {
            if (Json.Text(value, kind) is { } id)
            {
                return new Target(kind, id);
            }
        }

        return null;
    }
}

public sealed record Source(String? ClientId, String? PositionId, String? StationId)
{
    public static Source Parse(JsonElement value) =>
        new(Json.Text(value, "clientId"), Json.Text(value, "positionId"), Json.Text(value, "stationId"));

    public Boolean Is(Target target) => target.Id == target.Kind switch
    {
        // A caller that chose no station is named after its position.
        Target.Station => this.StationId ?? this.PositionId,
        Target.Position => this.PositionId,
        _ => this.ClientId,
    };
}

/// <param name="Joined">By CID.</param>
public sealed record Call(
    String Id, Source Source, IReadOnlyList<Target> Invited, IReadOnlyDictionary<String, Target> Joined, Boolean IsPriority, Boolean IsAccepted)
{
    /// <summary>Whether that target is calling, or already in the call.</summary>
    public Boolean IsFrom(Target target) => this.Source.Is(target) || this.Joined.Values.Contains(target);

    public Boolean Has(Target target) => this.Source.Is(target) || this.Invited.Contains(target) || this.Joined.Values.Contains(target);
}

public sealed record ClientInfo(String Id, String DisplayName, String? PositionId);

/// <summary>A key of the page that vacs shows for the position.</summary>
public sealed record PageKey(String StationId, String Label);

/// <summary>Mirror of the state of vacs, fed with the messages of its remote control API.</summary>
public sealed class VacsState
{
    public static readonly String[] Events =
    [
        "auth:authenticated", "auth:unauthenticated",
        "signaling:connected", "signaling:reconnecting", "signaling:disconnected",
        "signaling:station-list", "signaling:station-changes",
        "signaling:client-list", "signaling:client-connected", "signaling:client-disconnected",
        "signaling:call-invitation", "signaling:accept-incoming-call", "signaling:outgoing-call",
        "signaling:call-update", "signaling:call-end", "signaling:force-call-end", "signaling:call-reject",
        "webrtc:call-error", "store:sync", "playback:progress",
    ];

    private readonly Lock _lock = new();
    private readonly Dictionary<String, Boolean> _stations = [];
    private readonly Dictionary<String, ClientInfo> _clients = [];
    private readonly List<Call> _incoming = [];
    private List<PageKey> _page = [];
    private List<String> _defaultSources = [];
    private String? _defaultSource;
    private String? _temporarySource;
    private Boolean _isPriorityEnabled = true;

    public event Action? Changed;

    /// <summary>Raised with the target of a call that was just placed, from vacs or from here.</summary>
    public event Action<Target>? CallPlaced;

    /// <summary>"connected", "connecting", "disconnected" or "test".</summary>
    public String Connection { get; private set; } = "disconnected";

    public ClientInfo? Own { get; private set; }

    public String? ClientId { get; private set; }

    /// <summary>The call that is on, or that this client is placing.</summary>
    public Call? Current { get; private set; }

    /// <summary>Last target that refused or couldn't be reached.</summary>
    public (Target Target, DateTime Time)? LastFailure { get; private set; }

    public Boolean IsConnected => this.Connection == "connected";

    /// <summary>Whether the priority calls are on in the settings of vacs.</summary>
    public Boolean IsPriorityEnabled => this._isPriorityEnabled;

    /// <summary>Until when the last transmission is being replayed at most, null when it isn't.</summary>
    public DateTime? SayAgainEnd { get; private set; }

    /// <summary>Where vacs replays: "Output" or "Speaker".</summary>
    public String PlaybackDevice { get; private set; } = "Output";

    /// <summary>Calls waiting for an answer, the priority ones first, then the oldest first.</summary>
    public IReadOnlyList<Call> Incoming
    {
        get
        {
            lock (this._lock)
            {
                return this._incoming.OrderBy(call => call.IsPriority ? 0 : 1).ToList();
            }
        }
    }

    public IReadOnlyList<PageKey> Page
    {
        get
        {
            lock (this._lock)
            {
                return this._page;
            }
        }
    }

    public IReadOnlyList<String> OnlineStations
    {
        get
        {
            lock (this._lock)
            {
                return this._stations.Where(station => !station.Value).Select(station => station.Key).Order(StringComparer.Ordinal).ToList();
            }
        }
    }

    public IReadOnlyList<ClientInfo> Clients
    {
        get
        {
            lock (this._lock)
            {
                return this._clients.Values.Where(client => client.Id != this.ClientId).OrderBy(client => client.DisplayName, StringComparer.Ordinal).ToList();
            }
        }
    }

    /// <summary>Online stations in the order of the page, then the others, without the own ones.</summary>
    public IReadOnlyList<String> Callable()
    {
        var online = this.OnlineStations;
        return this.Page.Select(key => key.StationId).Where(online.Contains).Concat(online).Distinct().ToList();
    }

    public Boolean IsOnline(Target target)
    {
        lock (this._lock)
        {
            return target.Kind switch
            {
                Target.Station => this._stations.ContainsKey(target.Id),
                Target.Position => this._clients.Values.Any(client => client.PositionId == target.Id),
                _ => this._clients.ContainsKey(target.Id),
            };
        }
    }

    public Boolean IsOwn(Target target)
    {
        lock (this._lock)
        {
            return target.Kind switch
            {
                Target.Station => this._stations.GetValueOrDefault(target.Id),
                Target.Position => this.Own?.PositionId == target.Id,
                _ => this.ClientId == target.Id,
            };
        }
    }

    /// <summary>Who this client calls as, like vacs does: chosen there, or else the default one.</summary>
    public Dictionary<String, String>? CallSource()
    {
        lock (this._lock)
        {
            if (this.ClientId is null)
            {
                return null;
            }

            var source = new Dictionary<String, String> { ["clientId"] = this.ClientId };

            if (this.Own?.PositionId is { } position)
            {
                source["positionId"] = position;
            }

            if ((this._temporarySource ?? this._defaultSource ?? this._defaultSources.FirstOrDefault(id => this._stations.GetValueOrDefault(id))) is { } station)
            {
                source["stationId"] = station;
            }

            return source;
        }
    }

    public String Name(Target target) => target.Kind == Target.Client ? this.ClientName(target.Id) : target.Id;

    public String Name(Source source) => source.StationId ?? source.PositionId ?? this.ClientName(source.ClientId);

    /// <summary>Name of the other party of a call.</summary>
    public String Name(Call call)
    {
        var others = call.Joined.Where(pair => pair.Key != this.ClientId).Select(pair => pair.Value).Concat(call.Invited).ToList();

        if (others.Count > 1)
        {
            return "CONF";
        }

        return call.Source.ClientId != this.ClientId ? this.Name(call.Source)
            : others.Count == 1 ? this.Name(others[0])
            : "";
    }

    public void Reset()
    {
        lock (this._lock)
        {
            this.Disconnect();
            this.ClientId = null;
        }

        this.Changed?.Invoke();
    }

    public void SetSayAgain(DateTime? end)
    {
        if (this.SayAgainEnd != end)
        {
            this.SayAgainEnd = end;
            this.Changed?.Invoke();
        }
    }

    public void Fail(Target target, DateTime now)
    {
        this.LastFailure = (target, now);
        this.Changed?.Invoke();
    }

    /// <summary>Applies the answer to remote_get_session_state.</summary>
    public void Apply(JsonElement snapshot)
    {
        lock (this._lock)
        {
            this.Disconnect();
            this.Connection = Json.Text(snapshot, "connectionState") ?? "disconnected";
            this.ClientId = Json.Text(snapshot, "clientId");
            this._defaultSources = Json.Texts(snapshot, "defaultCallSources");

            if (Json.Object(snapshot, "sessionInfo") is { } session)
            {
                this.ApplySession(session);
            }

            if (Json.Object(snapshot, "callConfig") is { } config)
            {
                this._isPriorityEnabled = Json.Flag(config, "enablePriorityCalls") ?? true;
            }

            this.SetStations(Json.Items(snapshot, "stations"));
            this.SetClients(Json.Items(snapshot, "clients"));
        }

        this.Changed?.Invoke();
    }

    public void Process(String name, JsonElement payload, DateTime now)
    {
        Target? placed = null;

        lock (this._lock)
        {
            switch (name)
            {
                case "auth:authenticated":
                    this.ClientId = payload.GetString();
                    break;

                case "auth:unauthenticated":
                    this.Disconnect();
                    this.ClientId = null;
                    break;

                case "signaling:connected":
                    this.Connection = "connected";
                    this.ApplySession(payload);
                    break;

                case "signaling:reconnecting":
                    this.Connection = "connecting";
                    break;

                case "signaling:disconnected":
                    this.Disconnect();
                    break;

                case "signaling:station-list":
                    this.SetStations(Json.Items(payload));
                    break;

                case "signaling:station-changes":
                    foreach (var change in Json.Items(payload))
                    {
                        this.ChangeStation(change);
                    }

                    break;

                case "signaling:client-list":
                    this.SetClients(Json.Items(payload));
                    break;

                case "signaling:client-connected":
                    this.AddClient(payload);
                    break;

                case "signaling:client-disconnected":
                    this._clients.Remove(payload.GetString() ?? "");
                    break;

                case "signaling:call-invitation":
                    this.AddIncoming(payload);
                    break;

                case "signaling:accept-incoming-call":
                    this.Accept(payload.GetString());
                    break;

                case "signaling:outgoing-call":
                    placed = this.PlaceCall(payload);
                    break;

                case "signaling:call-update":
                    this.UpdateCall(payload);
                    break;

                case "signaling:call-end":
                case "signaling:force-call-end":
                    this.EndCall(payload.GetString());
                    break;

                case "signaling:call-reject":
                    this.FailTargets(Json.Text(payload, "callId"), Json.Items(payload, "targets"), now);
                    break;

                case "webrtc:call-error":
                    this.ApplyError(payload, now);
                    break;

                // Many of them: only the last one matters.
                case "playback:progress":
                    if (this.SayAgainEnd is null || payload.ValueKind != JsonValueKind.Number || payload.GetDouble() < 1)
                    {
                        return;
                    }

                    this.SayAgainEnd = null;
                    break;

                case "store:sync":
                    this.Sync(payload, now);
                    break;

                default:
                    return;
            }
        }

        if (placed is not null)
        {
            this.CallPlaced?.Invoke(placed);
        }

        this.Changed?.Invoke();
    }

    private static Dictionary<String, Target> Participants(JsonElement value)
    {
        var participants = new Dictionary<String, Target>();

        if (Json.Object(value, "joinedParticipants") is { } joined)
        {
            foreach (var property in joined.EnumerateObject())
            {
                // The state shared by the desktop wraps the target with its connection.
                if (Target.Parse(Json.Object(property.Value, "target") ?? property.Value) is { } target)
                {
                    participants[property.Name] = target;
                }
            }
        }

        return participants;
    }

    private static List<Target> Targets(IEnumerable<JsonElement> values) => values.Select(Target.Parse).OfType<Target>().ToList();

    private static List<PageKey> ReadPage(JsonElement profile)
    {
        var keys = new List<PageKey>();
        Visit(profile);
        return keys;

        // Tabs, pages inside of keys, and the containers of geographic profiles.
        void Visit(JsonElement value)
        {
            if (value.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in value.EnumerateArray())
                {
                    Visit(item);
                }
            }
            else if (value.ValueKind == JsonValueKind.Object)
            {
                if (Json.Text(value, "stationId") is { } station && keys.All(key => key.StationId != station))
                {
                    keys.Add(new PageKey(station, String.Join(' ', Json.Texts(value, "label").Where(line => line.Length > 0))));
                }

                foreach (var property in value.EnumerateObject())
                {
                    Visit(property.Value);
                }
            }
        }
    }

    private String ClientName(String? id)
    {
        lock (this._lock)
        {
            return id is null ? "" : this._clients.GetValueOrDefault(id)?.DisplayName ?? id;
        }
    }

    private Call Parse(JsonElement value, Boolean isAccepted) => new(
        Json.Text(value, "callId") ?? "",
        Json.Object(value, "source") is { } source ? Source.Parse(source) : new Source(null, null, null),
        Targets(Json.Items(value, "invitedTargets")),
        Participants(value),
        (Json.Flag(value, "prio") ?? false) && this._isPriorityEnabled,
        isAccepted);

    private void Disconnect()
    {
        this.Connection = "disconnected";
        this.Own = null;
        this.Current = null;
        this.LastFailure = null;
        this._incoming.Clear();
        this._stations.Clear();
        this._clients.Clear();
        this._page = [];
        this._defaultSources = [];
        this._defaultSource = null;
        this._temporarySource = null;
    }

    private void ApplySession(JsonElement session)
    {
        if (Json.Object(session, "client") is { } client && Json.Text(client, "id") is { } id)
        {
            this.ClientId = id;
            this.Own = new ClientInfo(id, Json.Text(client, "displayName") ?? id, Json.Text(client, "positionId"));
        }

        this._defaultSources = Json.Texts(session, "defaultCallSources");

        // Kept as is when the profile is "unchanged".
        if (Json.Object(session, "profile") is { } profile && Json.Object(profile, "activeProfile") is { } active)
        {
            this._page = Json.Object(active, "profile") is { } page ? ReadPage(page) : [];
        }
    }

    private void SetStations(IEnumerable<JsonElement> stations)
    {
        this._stations.Clear();

        foreach (var station in stations)
        {
            if (Json.Text(station, "id") is { } id)
            {
                this._stations[id] = Json.Flag(station, "own") ?? false;
            }
        }
    }

    private void ChangeStation(JsonElement change)
    {
        if (change.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        foreach (var property in change.EnumerateObject())
        {
            if (Json.Text(property.Value, "stationId") is not { } station)
            {
                continue;
            }

            // Capitalized in the documentation, not in the code.
            switch (property.Name.ToLowerInvariant())
            {
                case "online":
                    this._stations[station] = this.IsOwnPosition(Json.Text(property.Value, "positionId"));
                    break;

                case "handoff":
                    this._stations[station] = this.IsOwnPosition(Json.Text(property.Value, "toPositionId"));
                    break;

                case "offline":
                    this._stations.Remove(station);
                    break;
            }
        }
    }

    private Boolean IsOwnPosition(String? position) => position is not null && position == this.Own?.PositionId;

    private void SetClients(IEnumerable<JsonElement> clients)
    {
        this._clients.Clear();

        foreach (var client in clients)
        {
            this.AddClient(client);
        }
    }

    private void AddClient(JsonElement client)
    {
        if (Json.Text(client, "id") is { } id)
        {
            this._clients[id] = new ClientInfo(id, Json.Text(client, "displayName") ?? id, Json.Text(client, "positionId"));
        }
    }

    private void AddIncoming(JsonElement value)
    {
        var call = this.Parse(value, false);
        this._incoming.RemoveAll(other => other.Id == call.Id);
        this._incoming.Add(call);
    }

    private void Accept(String? id)
    {
        if (this._incoming.Find(call => call.Id == id) is { } call)
        {
            this._incoming.Remove(call);
            this.Current = call with { IsAccepted = true };
        }
    }

    private Target? PlaceCall(JsonElement value)
    {
        var targets = Targets(Json.Items(value, "targets"));
        var call = this.Parse(value, false) with { Invited = targets };

        this.Current = this.Current?.Id == call.Id
            ? this.Current with { Invited = this.Current.Invited.Union(targets).ToList() }
            : call;
        this.LastFailure = null;
        return targets.FirstOrDefault();
    }

    private void UpdateCall(JsonElement value)
    {
        var update = this.Parse(value, false);
        var index = this._incoming.FindIndex(call => call.Id == update.Id);

        if (index >= 0)
        {
            this._incoming[index] = this._incoming[index] with { Invited = update.Invited, Joined = update.Joined };
        }
        else if (this.Current is { } current && current.Id == update.Id)
        {
            // Both empty for a caller that nobody joined: the call is over.
            this.Current = update.Joined.Count == 0 && update.Invited.Count == 0
                ? null
                : current with { Invited = update.Invited, Joined = update.Joined, IsAccepted = current.IsAccepted || update.Joined.Count > 0 };
        }
    }

    private void EndCall(String? id)
    {
        this._incoming.RemoveAll(call => call.Id == id);

        if (this.Current?.Id == id)
        {
            this.Current = null;
        }
    }

    private void FailTargets(String? id, IEnumerable<JsonElement> values, DateTime now)
    {
        var targets = Targets(values);

        if (this.Current is not { } current || current.Id != id)
        {
            return;
        }

        if (targets.Count > 0)
        {
            this.LastFailure = (targets[0], now);
        }

        var invited = current.Invited.Except(targets).ToList();
        this.Current = invited.Count == 0 && current.Joined.Keys.All(client => client == this.ClientId)
            ? null
            : current with { Invited = invited };
    }

    private void ApplyError(JsonElement error, DateTime now)
    {
        var id = Json.Text(error, "callId");

        if (Json.Object(error, "origin") is { } origin && Json.Text(origin, "type") == "targets")
        {
            this.FailTargets(id, Json.Items(origin, "value"), now);
        }

        if (Json.Flag(error, "callEnded") == true)
        {
            this.EndCall(id);
        }
    }

    // State shared by the windows of vacs. Only what the events don't carry is taken from it.
    private void Sync(JsonElement payload, DateTime now)
    {
        if (Json.Object(payload, "state") is not { } state)
        {
            return;
        }

        switch (Json.Text(payload, "store"))
        {
            case "stations":
                this._defaultSource = Json.Text(state, "defaultSource");
                this._temporarySource = Json.Text(state, "temporarySource");
                break;

            case "playback":
                this.PlaybackDevice = Json.Text(state, "playbackDevice") ?? this.PlaybackDevice;

                // Started or stopped in vacs itself. It ends with its progress.
                this.SayAgainEnd = Json.Object(state, "status") is { } status && Json.Flag(status, "sayAgain") == true
                    ? this.SayAgainEnd ?? now.AddMinutes(5)
                    : null;
                break;

            // The incoming calls are only there in the answer to a request, which is complete.
            case "call" when state.TryGetProperty("incomingCalls", out var incoming) && incoming.ValueKind == JsonValueKind.Array:
                this._incoming.Clear();
                this._incoming.AddRange(incoming.EnumerateArray().Select(call => this.Parse(call, false)));

                if (Json.Object(state, "callDisplay") is { } display && Json.Object(display, "call") is { } current)
                {
                    var type = Json.Text(display, "type");
                    this.Current = type is "accepted" or "outgoing" ? this.Parse(current, type == "accepted") : null;
                }
                else
                {
                    this.Current = null;
                }

                break;
        }
    }
}

/// <summary>Reads JSON without ever throwing on a missing or unexpected property.</summary>
internal static class Json
{
    public static String? Text(JsonElement value, String name) =>
        Find(value, name) is { ValueKind: JsonValueKind.String } text ? text.GetString() : null;

    public static Boolean? Flag(JsonElement value, String name) =>
        Find(value, name)?.ValueKind switch { JsonValueKind.True => true, JsonValueKind.False => false, _ => null };

    public static JsonElement? Object(JsonElement value, String name) =>
        Find(value, name) is { ValueKind: JsonValueKind.Object } found ? found : null;

    public static IEnumerable<JsonElement> Items(JsonElement value) =>
        value.ValueKind == JsonValueKind.Array ? value.EnumerateArray() : [];

    public static IEnumerable<JsonElement> Items(JsonElement value, String name) =>
        Find(value, name) is { } found ? Items(found) : [];

    public static List<String> Texts(JsonElement value, String name) =>
        Items(value, name).Where(item => item.ValueKind == JsonValueKind.String).Select(item => item.GetString()!).ToList();

    private static JsonElement? Find(JsonElement value, String name) =>
        value.ValueKind == JsonValueKind.Object && value.TryGetProperty(name, out var found) ? found : null;
}
