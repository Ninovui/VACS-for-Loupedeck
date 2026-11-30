namespace VacsTests;

using System.Collections.Concurrent;
using System.Net;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using Loupedeck;
using Loupedeck.VacsPlugin.Actions;
using Loupedeck.VacsPlugin.Core;

public static class Checks
{
    private const string Session = """
        {"client":{"id":"1","displayName":"LFML_TWR","frequency":"133.1","positionId":"LFML_TWR"},
         "profile":{"type":"changed","activeProfile":{"type":"specific","profile":{"id":"LFML","view":"page","tabbed":[{"label":["1"],"page":{"rows":6,"keys":[
            {"label":["LFMM","LS"],"stationId":"LFMM_LS"},{"label":[]},{"label":["DEL"],"stationId":"LFML_DEL"},
            {"label":["APP"],"page":{"rows":2,"keys":[{"label":["LFML","MAC"],"stationId":"LFML_MAC_APP"}]}}]}}]}}},
         "defaultCallSources":["LFML_GND","LFML_TWR"]}
        """;

    private const string Snapshot = """
        {"connectionState":"connected","clientId":"1","defaultCallSources":["LFML_GND","LFML_TWR"],"sessionInfo":$S,
         "stations":[{"id":"LFML_TWR","own":true},{"id":"LFML_MAC_APP","own":false},{"id":"LFMN_TWR","own":false}],
         "clients":[{"id":"1","displayName":"LFML_TWR","frequency":"","positionId":"LFML_TWR"},{"id":"2","displayName":"LFML_APP","frequency":"","positionId":"LFML_APP"},{"id":"3","displayName":"LFXX_OBS","frequency":""}],
         "callConfig":{"enablePriorityCalls":true}}
        """;

    private static readonly DateTime Now = new(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
    private static int failures;

    public static int Run(string[] args)
    {
        SessionChecks();
        IncomingChecks();
        OutgoingChecks();
        SyncChecks();
        DirectoryChecks();
        MenuChecks();
        RemoteChecks().GetAwaiter().GetResult();
        ReadyChecks();
        LongPressChecks();
        TrackerChecks();
        Draw(args.FirstOrDefault());
        Console.WriteLine(failures == 0 ? "ALL OK" : $"{failures} FAILED");
        return failures;
    }

    private static void Check(string name, bool ok)
    {
        failures += ok ? 0 : 1;
        Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {name}");
    }

    private static void Equal(string name, object? expected, object? actual) =>
        Check(Equals(expected, actual) ? name : $"{name}: expected [{expected}] got [{actual}]", Equals(expected, actual));

    private static JsonElement Parse(string json) => JsonDocument.Parse(json).RootElement;

    private static void Feed(this VacsState state, string name, string payload) => state.Process(name, Parse(payload), Now);

    private static VacsState Connected()
    {
        var state = new VacsState();
        state.Apply(Parse(Snapshot.Replace("$S", Session)));
        return state;
    }

    private static string Invitation(string id, string source, bool prio = false, string joined = "{}", string invited = "[]") =>
        "{\"callId\":\"" + id + "\",\"source\":" + source + ",\"target\":{\"station\":\"LFML_TWR\"},\"invitedTargets\":" + invited
        + ",\"joinedParticipants\":" + joined + ",\"prio\":" + (prio ? "true" : "false") + "}";

    private static void SessionChecks()
    {
        var state = Connected();
        Check("connected as", state.IsConnected && state.Own is { DisplayName: "LFML_TWR", PositionId: "LFML_TWR" });
        Equal("page, nested keys included", "LFMM_LS=LFMM LS LFML_DEL=DEL LFML_MAC_APP=LFML MAC", string.Join(" ", state.Page.Select(k => $"{k.StationId}={k.Label}")));
        Equal("callable, page order first", "LFML_MAC_APP LFMN_TWR", string.Join(" ", state.Callable()));
        Equal("source is the first own default", "LFML_TWR", state.CallSource()!["stationId"]);
        state.Feed("store:sync", """{"store":"stations","state":{"defaultSource":"LFML_GND"},"sourceId":"x"}""");
        Equal("source chosen in vacs", "LFML_GND", state.CallSource()!["stationId"]);
        state.Feed("signaling:station-changes", """[{"online":{"stationId":"LFMM_LS","positionId":"LFMM_CTR"}},{"Offline":{"stationId":"LFMN_TWR"}},{"handoff":{"stationId":"LFML_MAC_APP","fromPositionId":"a","toPositionId":"LFML_TWR"}}]""");
        Equal("station changes", "LFMM_LS", string.Join(" ", state.Callable()));
        Check("own by handoff", state.IsOwn(new Target(Target.Station, "LFML_MAC_APP")));
        state.Feed("signaling:reconnecting", "null");
        Check("reconnecting", state.Connection == "connecting" && !state.IsConnected);
        state.Feed("signaling:disconnected", "null");
        Check("disconnected", !state.IsConnected && state.Own is null && state.Callable().Count == 0);
        state.Feed("signaling:connected", Session);
        Check("connected again", state is { IsConnected: true, Own.DisplayName: "LFML_TWR", Page.Count: 3 });
        state.Feed("signaling:connected", "[1]");
        state.Feed("signaling:call-update", "null");
        state.Feed("signaling:station-changes", "[3,{\"online\":4}]");
        Check("unexpected payloads are ignored", state.IsConnected);
        state.Reset();
        Check("vacs closed", !state.IsConnected && state.CallSource() is null);
    }

    private static void IncomingChecks()
    {
        var state = Connected();
        state.Feed("signaling:call-invitation", Invitation("a", """{"clientId":"2","positionId":"LFML_APP","stationId":"LFML_MAC_APP"}"""));
        Check("incoming", state.Incoming is [{ Id: "a", IsPriority: false }] && state.Current is null);
        Equal("caller is the station", "LFML_MAC_APP", state.Name(state.Incoming[0].Source));
        state.Feed("signaling:call-invitation", Invitation("b", """{"clientId":"9","positionId":"LFMN_TWR"}""", true));
        Equal("priority first", "b a", string.Join(" ", state.Incoming.Select(c => c.Id)));
        Check("caller without a station", state.Incoming[0].IsFrom(new Target(Target.Station, "LFMN_TWR")));
        state.Feed("signaling:accept-incoming-call", "\"a\"");
        Check("accepted", state.Current is { Id: "a", IsAccepted: true } && state.Incoming is [{ Id: "b" }]);
        Equal("on the phone with", "LFML_MAC_APP", state.Name(state.Current!));
        state.Feed("signaling:call-update", """{"callId":"a","invitedTargets":[{"station":"X"}],"joinedParticipants":{"1":{"station":"LFML_TWR"},"2":{"station":"LFML_MAC_APP"}},"conferenceLeader":"2"}""");
        Equal("conference", "CONF", state.Name(state.Current!));
        state.Feed("signaling:call-end", "\"b\"");
        Check("caller gave up", state.Incoming.Count == 0 && state.Current is not null);
        state.Feed("signaling:force-call-end", "\"a\"");
        Check("call over", state.Current is null);
        state.Feed("signaling:call-invitation", Invitation("c", """{"clientId":"3"}"""));
        Equal("caller without a position", "LFXX_OBS", state.Name(state.Incoming[0].Source));
        state.Feed("signaling:call-invitation", Invitation("d", """{"clientId":"2","positionId":"P"}""", false, "{}", """[{"station":"LFMN_TWR"}]"""));
        Check("invited others aren't calling", !state.Incoming[1].IsFrom(new Target(Target.Station, "LFMN_TWR")));
        var off = new VacsState();
        off.Apply(Parse(Snapshot.Replace("$S", Session).Replace("Calls\":true", "Calls\":false")));
        off.Feed("signaling:call-invitation", Invitation("p", """{"clientId":"2"}""", true));
        Check("priority calls turned off in vacs", !off.Incoming[0].IsPriority);
    }

    private static void OutgoingChecks()
    {
        var state = Connected();
        Target? placed = null;
        state.CallPlaced += target => placed = target;
        const string outgoing = """{"callId":"a","source":{"clientId":"1","positionId":"LFML_TWR","stationId":"LFML_TWR"},"targets":[{"station":"LFMN_TWR"}],"prio":false}""";
        var lfmn = new Target(Target.Station, "LFMN_TWR");
        state.Feed("signaling:outgoing-call", outgoing);
        Check("placing", state.Current is { IsAccepted: false } && state.Current.Has(lfmn) && placed == lfmn);
        Equal("calling", "LFMN_TWR", state.Name(state.Current!));
        state.Feed("signaling:call-update", """{"callId":"a","invitedTargets":[],"joinedParticipants":{"1":{"station":"LFML_TWR"},"5":{"station":"LFMN_TWR"}}}""");
        Check("answered", state.Current is { IsAccepted: true } && state.Current.Has(lfmn));
        state.Feed("signaling:force-call-end", "\"a\"");
        Check("hung up", state.Current is null && state.LastFailure is null);
        state.Feed("signaling:outgoing-call", outgoing);
        state.Feed("signaling:call-reject", """{"callId":"a","targets":[{"station":"LFMN_TWR"}]}""");
        Check("rejected", state.Current is null && state.LastFailure?.Target == lfmn);
        state.Feed("signaling:outgoing-call", outgoing);
        Check("a new call clears the failure", state.LastFailure is null);
        state.Feed("webrtc:call-error", """{"callId":"a","origin":{"type":"targets","value":[{"station":"LFMN_TWR"}]},"reason":"Remote x","callEnded":true}""");
        Check("error", state.Current is null && state.LastFailure is not null);
        state.Feed("signaling:outgoing-call", outgoing);
        state.Feed("webrtc:call-error", """{"callId":"other","origin":{"type":"call"},"reason":"x","callEnded":true}""");
        Check("error of another call", state.Current is not null);
        state.Feed("signaling:call-update", """{"callId":"a","invitedTargets":[],"joinedParticipants":{}}""");
        Check("nobody left", state.Current is null);
    }

    private static void SyncChecks()
    {
        var state = Connected();
        state.Feed("store:sync", "{\"store\":\"call\",\"sourceId\":\"x\",\"state\":{\"prio\":false,\"conferenceState\":\"inactive\",\"incomingCalls\":["
            + Invitation("i", """{"clientId":"2","positionId":"LFML_APP"}""") + "],\"callDisplay\":{\"type\":\"accepted\",\"call\":"
            + Invitation("c", """{"clientId":"9","stationId":"LFMN_TWR"}""", false, """{"9":{"target":{"station":"LFMN_TWR"},"state":"connected"}}""") + "}}}");
        Check("calls already on", state.Incoming is [{ Id: "i" }] && state.Current is { Id: "c", IsAccepted: true });
        Check("participants of the desktop", state.Current!.Has(new Target(Target.Station, "LFMN_TWR")));
        state.Feed("store:sync", """{"store":"call","sourceId":"x","state":{"prio":true,"incomingCalls":null,"conferenceState":"inactive"}}""");
        Check("live sync changes nothing", state.Incoming.Count == 1 && state.Current is not null);
    }

    private static void DirectoryChecks()
    {
        var state = Connected();
        var directory = new StationDirectory(state);
        string? R(string? name) => directory.Resolve(name) is { } t ? $"{t.Kind}:{t.Id}" : null;
        Check("French stations", directory.Firs.Count == 5 && directory.Firs["LFMM"].Contains("LFML_MAC_APP"));
        Equal("name online", "station:LFMN_TWR", R(" lfmn twr "));
        Equal("label of a key", "station:LFMM_LS", R("LFMM LS"));
        Equal("short label", "station:LFML_DEL", R("del"));
        Equal("position", "position:LFML_APP", R("LFML-APP"));
        Equal("client", "client:3", R("LFXX_OBS"));
        Equal("offline station", "station:LFBO_TWR", R("lfbo_twr"));
        Equal("unknown", "station:EGLL_TWR", R("EGLL TWR"));
        Equal("empty", null, R("  "));
        Check("online or not", state.IsOnline(directory.Resolve("LFML_APP")!) && !state.IsOnline(directory.Resolve("LFBO_TWR")!));
    }

    // The plugin is never loaded: it connects to nothing.
    private static void ReadyChecks()
    {
        var plugin = new Loupedeck.VacsPlugin.VacsPlugin();
        var ready = new ReadyCommand();
        Check("actions are created", ready.IsWidget && ready.HasParameter);
        var ids = new[] { "status", "answer", "hangup", "sayagain", "change", "learned:16", "auto:1", "station:LFML_TWR" };
        Check("every ready action draws", ids.All(id => ReadyCommand.Create(plugin, id)!.Draw(90, 90) is { Width: 90 }));
        Check("one phone button, the old one still works", ReadyCommand.Create(plugin, "answer")!.GetType() == ReadyCommand.Create(plugin, "hangup")!.GetType());
        Check("unknown actions", new[] { null, "", "auto", "auto:x", "name" }.All(id => ReadyCommand.Create(plugin, id) is null));
        plugin.State.Apply(Parse(Snapshot.Replace("$S", Session)));
        plugin.State.Feed("signaling:call-invitation", Invitation("a", """{"clientId":"2","stationId":"LFML_MAC_APP"}"""));
        var ringing = ReadyCommand.Create(plugin, "answer")!.Svg();
        Check("the caller is shown", ringing.Contains("MAC APP"));
        plugin.State.Feed("signaling:accept-incoming-call", "\"a\"");
        var talking = ReadyCommand.Create(plugin, "answer")!.Svg();
        Check("then the call to hang up", talking != ringing && talking.Contains("MAC APP") && talking.Contains("#c01c28"));
        plugin.State.Feed("signaling:call-invitation", Invitation("b", """{"clientId":"9","stationId":"LFMN_TWR"}"""));
        var waiting = ReadyCommand.Create(plugin, "answer")!.Svg();
        Check("another caller during the call, above it", waiting.IndexOf("LFMN TWR") is > 0 and var top && waiting.IndexOf("LFML MAC APP") > top && waiting.Contains("LONG"));
        Check("and still draws connected, with a call", ids.All(id => ReadyCommand.Create(plugin, id)!.Draw(90, 90) is { Width: 90 }));
    }

    // Not connected: a press only tells what it would do.
    private static void LongPressChecks()
    {
        var plugin = new Loupedeck.VacsPlugin.VacsPlugin();
        plugin.State.Apply(Parse(Snapshot.Replace("$S", Session)));
        VacsButton B(string id) => ReadyCommand.Create(plugin, id)!;
        B("learned:2").ShortPress();
        Check("a short press on an empty memory does nothing", plugin.Learning == 0);
        B("learned:2").LongPress();
        Check("a long press on an empty memory learns", plugin.Learning == 2);
        B("learned:2").ShortPress();
        Check("another press stops learning", plugin.Learning == 0);
        B("change").ShortPress();
        Check("waits for the button to change", plugin.IsChanging && B("learned:3").Svg().Contains(Art.Learning));
        B("learned:3").ShortPress();
        Check("the chosen button learns", plugin.Learning == 3 && !plugin.IsChanging);
        B("learned:3").ShortPress();
        B("change").ShortPress();
        B("change").ShortPress();
        Check("changing can be given up", !plugin.IsChanging && plugin.Learning == 0);
        B("station:LFBO_TWR").LongPress();
        Check("a long press on an offline station fails", plugin.State.LastFailure?.Target.Id == "LFBO_TWR" && plugin.Learning == 0);
        plugin.State.Feed("signaling:outgoing-call", Invitation("p", """{"clientId":"1","positionId":"LFML_TWR"}""", true).Replace("\"invitedTargets\":[]", "\"invitedTargets\":[{\"station\":\"LFML_MAC_APP\"}]"));
        Check("a priority call rings in red", plugin.State.Current is { IsPriority: true, IsAccepted: false });
    }

    private static void MenuChecks()
    {
        var directory = new StationDirectory(Connected());
        string Ids(IEnumerable<MenuItem> items) => string.Join(" ", items.Select(i => i.Id));
        string Labels(IEnumerable<MenuItem> items) => string.Join("|", items.Select(i => i.Label));
        Equal("FIRs", "LFBB LFEE LFFF LFMM LFRR", Ids(StationMenu.Firs));
        var platforms = StationMenu.Platforms("LFMM");
        Check("platforms of a FIR, its sectors first", platforms[0].Id == "LFMM" && platforms.Any(p => p.Id == "LFML") && platforms.All(p => p.Id != "LFPG"));
        Console.WriteLine("     " + Labels(platforms.Take(6)));
        Equal("positions of an airport", "LFML_DEL LFML_GND LFML_TWR LFML_MAC_APP LFML_MB_APP LFML_ME_APP LFML_MZ_APP", Ids(StationMenu.Positions("LFMM", "LFML")));
        Equal("another airport has others", "LFSB_DEL LFSB_GND LFSB_TWR LFSB_APP LFSB_C_APP", Ids(StationMenu.Positions("LFEE", "LFSB")));
        Console.WriteLine("     " + Labels(StationMenu.Positions("LFMM", "LFML")));
        Console.WriteLine("     " + Labels(StationMenu.Positions("LFMM", "LFMM").Take(3)) + "|" + Labels(StationMenu.Positions("LFMM", "LFCC")));
        Equal("frequencies", "Approche AE - 129.305 (LFBO_AE_APP)|Approche AW - 125.180 (LFBO_AW_APP)|Approche EB - 123.850 (LFBO_EB_APP)|Approche F - 121.105 (LFBO_F_APP)|Approche info - 123.930 (LFBO_I_APP)|Approche WB - 120.355 (LFBO_WB_APP)",
            Labels(StationMenu.Positions("LFBB", "LFBO").Where(p => p.Id.EndsWith("_APP"))));
        Check("without a frequency", StationMenu.Positions("LFMM", "LFMM").Any(p => p.Label == "Secteur LS (LFMM_LS)"));
        Check("a platform of another FIR has nothing", StationMenu.Positions("LFEE", "LFML").Count == 0 && StationMenu.Platforms("").Count == 0);
        Check("every station can be reached", directory.Firs.All(fir => StationMenu.Platforms(fir.Key).SelectMany(p => StationMenu.Positions(fir.Key, p.Id)).Select(p => p.Id).Order(StringComparer.Ordinal).SequenceEqual(fir.Value.Order(StringComparer.Ordinal))));
        Check("every platform is named", directory.Firs.Keys.SelectMany(StationMenu.Platforms).All(p => p.Label.Contains(" - ")));
    }

    // Runs the whole exchange against a fake vacs.
    private static async Task RemoteChecks()
    {
        var received = new BlockingCollection<JsonElement>();
        using var server = new HttpListener();
        server.Prefixes.Add("http://127.0.0.1:49097/");
        server.Start();

        var state = new VacsState();
        var client = new VacsClient(_ => { }, (e, m) => Console.WriteLine($"     (logged) {m} {e.Message}"), new Uri("ws://127.0.0.1:49097/ws"), TimeSpan.FromMilliseconds(200));
        var remote = new VacsRemote(client, state, (e, m) => Console.WriteLine($"     (logged) {m} {e.Message}"));
        Check("not connected", (await remote.InvokeAsync("x")).Error is not null);
        client.Start();

        var socket = (await (await server.GetContextAsync()).AcceptWebSocketAsync(null)).WebSocket;
        _ = Task.Run(async () =>
        {
            var buffer = new byte[8192];

            try
            {
                while (true)
                {
                    var result = await socket.ReceiveAsync(buffer, default);
                    received.Add(Parse(Encoding.UTF8.GetString(buffer, 0, result.Count)));
                }
            }
            catch (Exception)
            {
                // Closed by the test.
            }
        });

        Task Send(string json) => socket.SendAsync(Encoding.UTF8.GetBytes(json), WebSocketMessageType.Text, true, default);
        JsonElement Next() => received.TryTake(out var m, 8000) ? m : Parse("{\"type\":\"none\"}");
        string Field(JsonElement e, string name) => e.TryGetProperty(name, out var v) ? v.ToString() : "";
        async Task<JsonElement> Answer(string cmd, string result)
        {
            var message = Next();
            Check($"sends {cmd}", Field(message, "cmd") == cmd);
            await Send("{\"type\":\"response\",\"id\":\"" + Field(message, "id") + "\"," + result + "}");
            return message;
        }

        static async Task<bool> Until(Func<bool> f)
        {
            for (var i = 0; i < 100 && !f(); i++)
            {
                await Task.Delay(50);
            }

            return f();
        }

        var subscribed = VacsState.Events.Select(_ => Field(Next(), "event")).ToList();
        Check("subscribes", subscribed.SequenceEqual(VacsState.Events));
        await Answer("remote_get_session_state", "\"ok\":true,\"data\":" + Snapshot.Replace("$S", Session));
        await Answer("remote_request_store_sync", "\"ok\":true,\"data\":null");
        Check("state loaded", await Until(() => state.IsConnected));

        await Send("{\"type\":\"event\",\"name\":\"signaling:call-invitation\",\"payload\":" + Invitation("a", """{"clientId":"2","stationId":"LFML_MAC_APP"}""") + "}");
        Check("event", await Until(() => state.Incoming.Count == 1));
        var accept = remote.AcceptAsync(state.Incoming[0]);
        var sent = await Answer("signaling_accept_call", "\"ok\":true,\"data\":null");
        Check("accept", await accept is null && Field(sent, "args") == """{"callId":"a"}""");

        state.Feed("signaling:accept-incoming-call", "\"a\"");
        state.Feed("signaling:call-invitation", Invitation("b", """{"clientId":"9","stationId":"LFMN_TWR"}"""));
        var switching = remote.SwitchAsync(state.Current!, state.Incoming[0]);
        sent = await Answer("signaling_end_call", "\"ok\":true,\"data\":true");
        Check("ends the call first", Field(sent, "args") == """{"callId":"a"}""");
        sent = await Answer("signaling_accept_call", "\"ok\":true,\"data\":true");
        Check("then takes the next", await switching is null && Field(sent, "args") == """{"callId":"b"}""");

        var call = remote.CallAsync(new Target(Target.Station, "LFMN_TWR"), true);
        sent = await Answer("signaling_invite_to_call", "\"ok\":false,\"error\":{\"title\":\"Nope\",\"detail\":\"busy\"}");
        Equal("call", """{"targets":[{"station":"LFMN_TWR"}],"source":{"clientId":"1","positionId":"LFML_TWR","stationId":"LFML_TWR"},"prio":true}""", Field(sent, "args"));
        Equal("error of a command", "Nope: busy", await call);

        var again = remote.SayAgainAsync();
        sent = await Answer("playback_say_again", "\"ok\":true,\"data\":null");
        Check("say again, nothing recorded", await again is not null && state.SayAgainEnd is null && Field(sent, "args") == """{"deviceType":"Output"}""");
        again = remote.SayAgainAsync();
        await Answer("playback_say_again", "\"ok\":true,\"data\":{\"id\":1,\"durationMs\":4000}");
        Check("say again", await again is null && state.SayAgainEnd is not null);
        state.Feed("playback:progress", "0.5");
        Check("still playing", state.SayAgainEnd is not null);
        state.Feed("playback:progress", "1");
        Check("played", state.SayAgainEnd is null);
        again = remote.SayAgainAsync();
        await Answer("playback_say_again", "\"ok\":true,\"data\":{\"id\":1,\"durationMs\":4000}");
        await again;
        again = remote.SayAgainAsync();
        await Answer("playback_stop", "\"ok\":true,\"data\":null");
        Check("stopped by another press", await again is null && state.SayAgainEnd is null);
        state.Feed("store:sync", """{"store":"playback","sourceId":"x","state":{"playbackDevice":"Speaker","status":{"sayAgain":true}}}""");
        Check("started in vacs, on the speaker", state.SayAgainEnd is not null && state.PlaybackDevice == "Speaker");
        state.Feed("store:sync", """{"store":"playback","sourceId":"x","state":{"playbackDevice":"Output"}}""");
        Check("stopped in vacs", state.SayAgainEnd is null);

        // Priority by a long press, which the plugin itself does.
        state.Feed("signaling:call-end", "\"a\"");
        state.Feed("signaling:call-end", "\"b\"");
        var urgent = remote.CallAsync(new Target(Target.Station, "LFML_MAC_APP"), true);
        sent = await Answer("signaling_invite_to_call", "\"ok\":true,\"data\":\"c\"");
        Check("priority call", await urgent is null && Field(sent, "args").Contains("\"prio\":true"));
        Check("priority calls are on", state.IsPriorityEnabled);

        var lost = remote.InvokeAsync("x");
        Next();
        socket.Abort();
        Check("connection lost", (await lost).Error is not null && await Until(() => !state.IsConnected));
        client.Stop();
    }

    private static void TrackerChecks()
    {
        var keeper = new ImageKeeper(_ => { }, (_, _) => { });
        Check("a failed drawing is nothing", keeper.Get("a", () => throw new InvalidOperationException()) is null);

        for (var i = 0; i < 500; i++)
        {
            keeper.Get($"{i}", () => null);
        }

        Check("the ones asked lately", keeper.Lately() is { Count: 60 } lately && lately[0] == "499");
        keeper.Stop();
        var states = new Dictionary<string, string> { ["a"] = "1", ["b"] = "1" };
        var drawn = new List<string>();
        var tracker = new RedrawTracker(["a", "b"], id => states[id], drawn.Add);
        tracker.Start();
        tracker.Run();
        Equal("nothing is drawn again without a change", "", string.Join(" ", drawn));
        states["b"] = "2";
        tracker.Run();
        tracker.Run();
        Equal("only what changes is drawn again", "b", string.Join(" ", drawn));
    }

    private static void Draw(string? folder)
    {
        var plugin = new Loupedeck.VacsPlugin.VacsPlugin();
        var images = new List<(string Label, BitmapImage Image)>();
        BitmapImage D(string id) => ReadyCommand.Create(plugin, id)!.Draw(144, 144);
        void Add(string label, string id) => images.Add((label, D(id)));
        void Direct(string label, string background, string icon, params string[] lines) => images.Add((label, Art.Render(Art.Draw(background, icon, lines), 144, 144)));

        Direct("Statut : vacs fermé", Art.Alert, Art.HeadsetOff, "OFF");
        plugin.State.Feed("signaling:disconnected", "null");
        Direct("Statut : déconnecté", Art.Alert, Art.HeadsetOff, "DISC");
        plugin.State.Apply(Parse(Snapshot.Replace("$S", Session)));
        Direct("Statut : connecté", Art.On, Art.Headset, "LFML", "TWR");
        Direct("Statut : au téléphone", Art.Phone, Art.Talking, "LFML", "TWR");
        Add("Téléphone : rien", "answer");
        Direct("SAY AGAIN : prêt", Art.Ready, Art.Replay, "SAY", "AGAIN");
        Direct("Le même : en lecture", Art.Phone, Art.Stop, "SAY", "AGAIN");
        Direct("Le même : rien à lire", Art.Alert, Art.Replay, "RIEN", "SAY AGAIN");
        Add("Direct : en ligne", "station:LFML_MAC_APP");
        Add("Direct : hors ligne", "station:LFBO_TWR");
        Add("Appris : vide", "learned:3");
        Direct("Changer un appris", Art.Off, Art.Empty, "CHANGER", "APPRIS");
        Direct("Changer : choisis", Art.Learning, Art.Empty, "CHOISIS", "LE BOUTON");
        Direct("Appris : apprentissage", Art.Learning, Art.Ringing, "Appelle", "dans vacs");
        Add("Automatique : vide", "auto:9");
        plugin.State.Feed("signaling:call-invitation", Invitation("a", """{"clientId":"2","positionId":"LFML_APP","stationId":"LFML_MAC_APP"}"""));
        Add("Téléphone : appel (clignote)", "answer");
        Add("Direct : il t'appelle (clignote)", "station:LFML_MAC_APP");
        plugin.State.Feed("signaling:call-invitation", Invitation("b", """{"clientId":"9","stationId":"LFMN_TWR"}""", true));
        Add("Téléphone : prioritaire, +1", "answer");
        Direct("Téléphone : priorité, 2e couleur", Art.Phone, Art.Ringing, "LFMN", "TWR");
        plugin.State.Feed("signaling:accept-incoming-call", "\"a\"");
        Add("Direct : en appel", "station:LFML_MAC_APP");
        images.Add(("Téléphone : un autre appelle", Art.Render(Art.DrawWaiting(Art.Phone, "LFMN_TWR", "", "LFML_MAC_APP"), 144, 144)));
        images.Add(("... 2e couleur, et +1", Art.Render(Art.DrawWaiting(Art.Off, "LFMN_TWR", "+1", "LFML_MAC_APP"), 144, 144)));
        Direct("Téléphone : en appel", Art.Alert, Art.HangUp, "LFML", "MAC APP");
        Direct("Direct : ça sonne chez l'autre", Art.Phone, Art.Ringing, "LFMN", "TWR");
        Direct("Direct : prioritaire, ça sonne", Art.Alert, Art.Ringing, "LFMN", "TWR");
        Direct("Direct : refusé (3 s)", Art.Alert, Art.HangUp, "LFMN", "TWR");
        Check("every state draws", images.All(i => i.Image.Width == 144));
        Equal("names on two lines", "LFML|MAC APP", string.Join("|", Art.Split("LFML_MAC_APP")));

        if (folder is null)
        {
            return;
        }

        const int columns = 5, cell = 200, rowHeight = 190;
        using var sheet = new BitmapBuilder(columns * cell, rowHeight * ((images.Count + columns - 1) / columns));
        sheet.Clear(new BitmapColor(28, 30, 33));

        for (var n = 0; n < images.Count; n++)
        {
            var (x, y) = (n % columns * cell, n / columns * rowHeight);
            sheet.DrawImage(images[n].Image, x + 28, y + 10);
            sheet.DrawText(images[n].Label, x, y + 156, cell, 26, BitmapColor.White, 13);
        }

        File.WriteAllBytes(Path.Combine(folder, "vacs-buttons.png"), sheet.ToArray(BitmapImageFormat.Png));
    }
}
