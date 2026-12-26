using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>Something one of the game's characters says when Link talks to them, at one time of the game's story.</summary>
/// <param name="Row">Its row in the game's table of events.</param>
/// <param name="When">When they say it: "always", or the flag it goes by.</param>
/// <param name="Kept">Why it has to stay as the game has it, or null when a conversation of the mod's can take its place.</param>
/// <param name="Others">The other characters who say the same, so that they too would say the mod's.</param>
public sealed record GameTalk(string Row, string Flow, string Entry, string When, string? Kept, IReadOnlyList<string> Others);

/// <summary>
/// "This character says": a conversation of the mod's in place of what one of the game's characters says. The character's
/// schedule names a row of the game's events for each time of its story, and the row is made to start the mod's flow. A
/// row whose flow does more than talk (gives something, sells, moves a quest on) stays as it is, so that the story goes on.
/// </summary>
public static class OwnTalkCharacters
{
    const string Talked = "OnPlayerTalk";

    /// <summary>What is known of all the game's talks, which takes a while to read, so it is kept as long as the dump is.</summary>
    sealed class Known(DumpFolder dump)
    {
        public readonly List<EventScripts.Source> Sources = EventScripts.Discover(dump);
        public readonly Dictionary<string, (string Flow, string Entry)> Rows = CharacterTalks.EventRows(dump);
        Dictionary<string, List<ScheduleEvent>>? _talks;
        Dictionary<string, HashSet<string>>? _readers;
        SubFlows? _flows;

        public SubFlows Flows => _flows ??= new SubFlows(dump, Sources);

        /// <summary>The events of each character's schedule that begin as Link talks to them.</summary>
        public Dictionary<string, List<ScheduleEvent>> Talks => _talks ??= dump.Files("Component/AIScheduleParam", "*")
            .Select(file => Path.GetFileName(file).Split('.')[0]).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)
            .Select(actor => (actor, Events: Of(actor))).Where(item => item.Events.Count > 0).ToDictionary(item => item.actor, item => item.Events, StringComparer.Ordinal);

        public List<ScheduleEvent> Of(string actor)
        {
            try { return ActorSchedule.Events(dump, actor).Where(item => item.Kind == Talked && Rows.ContainsKey(item.Row)).ToList(); }
            catch (ImportException) { return []; }
        }

        /// <summary>The flows that look at each on/off flag.</summary>
        public Dictionary<string, HashSet<string>> Readers
        {
            get
            {
                if (_readers is not null) return _readers;
                var readers = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
                foreach (var source in Sources)
                    if (OwnTalkExport.Load(dump, source.Name, Sources) is { } flow)
                        foreach (var query in flow.Chart.Events.OfType<SwitchEvent>())
                            if (query.Parameters.FirstOrDefault(parameter => parameter.Name == "GameDataName")?.Value is string { Length: > 0 } flag)
                                (readers.TryGetValue(flag, out var set) ? set : readers[flag] = []).Add(flow.Name);
                return _readers = readers;
            }
        }
    }

    static readonly ConditionalWeakTable<DumpFolder, Known> Dumps = [];

    /// <summary>The game's characters who say something when Link talks to them.</summary>
    public static List<string> Names(DumpFolder dump)
    {
        var known = Dumps.GetValue(dump, key => new Known(key));
        lock (known) return [.. known.Talks.Keys];
    }

    /// <summary>Everything a character says when Link talks to them, in the order of their schedule. The first call for a dump takes some seconds.</summary>
    public static List<GameTalk> Of(DumpFolder dump, string actor)
    {
        var known = Dumps.GetValue(dump, key => new Known(key));
        lock (known)
        {
            var found = new List<GameTalk>();
            foreach (var row in known.Of(actor).GroupBy(item => item.Row, StringComparer.Ordinal))
            {
                var (flow, entry) = known.Rows[row.Key];
                string when = string.Join(" or ", row.Select(item => item.Flag.Length == 0 ? "usually" : $"while {item.Flag} is {(item.Reversed ? "off" : "on")}").Distinct());
                string? why = known.Flows.Flow(flow) is not { } chart ? "Forge cannot read what happens there" : WhyKept(known, chart, entry, [actor, flow], []);
                found.Add(new GameTalk(row.Key, flow, entry, when, why,
                    [.. known.Talks.Where(other => other.Key != actor && other.Value.Any(item => item.Row == row.Key)).Select(other => other.Key)]));
            }
            return found;
        }
    }

    /// <summary>The game's own helpers of a talk, by flow: they turn, look, and move the camera.</summary>
    static readonly string[] Helpers = ["InitTalk", "NpcCommon", "NaviChat", "NaviEventCommon", "Common_Camera_Pln", "Common", "ActionGuide"];

    /// <summary>The entry points of those that do more than that.</summary>
    static readonly Regex MoreThanHelp = new("Shop|ShowItem|HandOver|SellMask|Blocker", RegexOptions.Compiled);

    /// <summary>The steps that are nothing but talk and how it looks.</summary>
    static readonly Regex OnlyTalk = new(@"\AEvent(?:Talk(?:IgnoreSameTalkAS|WithInstanceNameLabel|WithSpeakerName|ReturnToLastAS)?|PlayerTalk|PlayerConversate|TriggerBalloonMessage|Navi\w+"
        + @"|NPCTurn\w*|PlayerTurn\w*|PlayerBackMoveForTalk|\w*LookAt\w*|\w*LookIKVariation\w*|Wait|DoNothing|PlayAS|PlayerPlayASForFlowchart|TriggerChangeEmotion|TriggerEmitXLink"
        + @"|\w*Camera\w*|SetDoFForFlowchart|DisableRecentTalkFlag|TriggerSetRecentTalkFlag|Trigger(?:Force)?Set(?:Amiibo)?MaskTalkFlag|TriggerSetHaveTalked|TriggerParticipateEvent"
        + @"|TriggerBecomeSpeaker|CloseMessageDialog|TriggerKokiriRequestComeCloserFairy|TriggerSendErrorToEventResource|TriggerSetModelLodManual|Sound(?:Request|Release)Ducking"
        + @"|TriggerAIScheduleSet(?:ForceCancelEventContinueArrivalAS|IsRequestSetPostTalkTimer|KeepPostWaitOnChangeActionSchedule))\z", RegexOptions.Compiled);

    /// <summary>What a talk does that the game goes by later, in words, or null when it is only a talk.</summary>
    static string? WhyKept(Known known, GameFlow flow, string entry, List<string> names, HashSet<(string, string)> seen)
    {
        if (!seen.Add((flow.Name, entry))) return null;
        foreach (int at in GameFlow.Walk(flow.Chart, entry))
        {
            var (called, to) = (flow.Chart.Events[at] switch
            {
                SubFlowEvent call => (call.Flowchart, call.Entry), SubFlowSwitchEvent call => (call.Flowchart, call.Entry), _ => ("", ""),
            });
            if (called.Length > 0 && called != flow.Name)
            {
                if (Helpers.Contains(called) && !MoreThanHelp.IsMatch(to)) continue;
                if (called.Contains("GetInEvent", StringComparison.Ordinal)) return "Link is given something there";
                if (called.Contains("Shop", StringComparison.Ordinal) || to.Contains("Shop", StringComparison.Ordinal)) return "it is a shop";
                if (Helpers.Contains(called)) return "something changes hands there, or a way is let free";
                if (called.StartsWith("SubEvent_", StringComparison.Ordinal) || called.StartsWith("Dm_", StringComparison.Ordinal) || called.StartsWith("Get_", StringComparison.Ordinal))
                    return $"a scene of the game's story plays there ({called})";
                if (known.Flows.Flow(called) is not { } other) return $"it goes on in {called}, which Forge cannot read";
                if (WhyKept(known, other, to, [.. names, called], seen) is { } inner) return inner;
                continue;
            }
            if (flow.Chart.Events[at] is not ActionEvent step || OnlyTalk.IsMatch(step.Action)) continue;
            if (step.Action == GameFlow.SetFlag)
            {
                if (step.Parameters.FirstOrDefault(parameter => parameter.Name == "GameDataName")?.Value is not string flag) return "it sets a flag of the game's that Forge does not know";
                bool own = flag.StartsWith("HaveTalked", StringComparison.Ordinal) || names.Any(name => flag.Contains(name, StringComparison.Ordinal));
                if (own && known.Readers.GetValueOrDefault(flag)?.All(names.Contains) != false) continue;
                return $"it sets the flag {flag}, which the game may go by elsewhere";
            }
            return step.Action switch
            {
                "EventExecuteProgressChallengeStep" => "it moves a quest on",
                var action when action.Contains("GameData", StringComparison.Ordinal) => "it changes a number the game counts",
                var action when action.Contains("Rupee", StringComparison.Ordinal) => "rupees change hands there",
                var action when action.Contains("Pouch", StringComparison.Ordinal) => "something changes hands there",
                var action when action.Contains("Transition", StringComparison.Ordinal) || action.Contains("Warp", StringComparison.Ordinal) || action.Contains("BancChange", StringComparison.Ordinal)
                    || action.Contains("Fade", StringComparison.Ordinal) => "it takes somebody elsewhere",
                var action => $"more than a talk happens there ({action})",
            };
        }
        return null;
    }

    /// <summary>What a character loses and keeps when a conversation of the mod's takes the place of their own, for the author.</summary>
    public static List<string> Words(IReadOnlyList<GameTalk> talks)
    {
        var words = new List<string>();
        var free = talks.Where(talk => talk.Kept is null).ToList();
        if (talks.Count == 0) return ["The game has nothing this character says when Link talks to them, so there is nothing to put it in place of."];
        if (free.Count == 0) words.Add("They cannot say it: all that they say is needed by the game's story.");
        foreach (var talk in free)
            words.Add($"In place of what they say {talk.When} ({talk.Flow}: {talk.Entry})." + (talk.Others.Count > 0 ? $" {List(talk.Others)} {(talk.Others.Count == 1 ? "says" : "say")} it too, since the game has them share it." : ""));
        foreach (var talk in talks.Where(talk => talk.Kept is not null)) words.Add($"What they say {talk.When} stays the game's: {talk.Kept}.");
        return words;
    }

    static string List(IReadOnlyList<string> names) => names.Count <= 3 ? string.Join(" and ", names) : $"{names[0]}, {names[1]} and {names.Count - 2} others";

    /// <summary>Gives the characters named in the conversations their rows.</summary>
    internal static void Add(ModBuild mod, IReadOnlyList<(string Id, OwnTalk Talk)> talks, IReadOnlyList<string> tables, IReadOnlyDictionary<string, List<string>> calls)
    {
        var rows = new JsonArray[] { [], [] };
        var taken = new Dictionary<string, string>(StringComparer.Ordinal);
        var analyzed = new Lazy<object?>(() => mod.Dump.ReadByml(tables[1]));
        foreach (var (id, talk) in talks)
            foreach (string actor in (talk.Characters ?? []).Select(name => name.Trim()).Where(name => name.Length > 0).Distinct(StringComparer.Ordinal))
            {
                string shown = $"{OwnTalks.Shown(id)}: {actor}";
                var all = Of(mod.Dump, actor);
                if (all.All(item => item.Kept is not null)) { mod.Warnings.Add($"{shown} does not say it. {string.Join(" ", Words(all))}"); continue; }
                foreach (var item in all)
                {
                    if (item.Kept is { } why) { mod.Warnings.Add($"{shown}: what they say {item.When} stays the game's: {why}."); continue; }
                    if (!taken.TryAdd(item.Row, id))
                    {
                        if (taken[item.Row] != id) mod.Warnings.Add($"{shown} says {taken[item.Row]} already {item.When}, so not this.");
                        continue;
                    }
                    if (!OwnEvents.HasRow(analyzed.Value, item.Row)) { mod.Warnings.Add($"{shown}: what they say {item.When} stays the game's: its row {item.Row} is not in all of the game's tables."); continue; }
                    if (item.Others.Count > 0) mod.Warnings.Add($"{shown}: {List(item.Others)} say{(item.Others.Count == 1 ? "s" : "")} it too {item.When}, since the game has them share it.");
                    string row = OwnTalks.Key(mod.ProjectDir, id);
                    Set(rows[0], item.Row, "FlowchartFileName", $"Work/Event/EventFlow/{OwnTalkFlow.FlowName(row, byItself: false)}.evfc");
                    Set(rows[0], item.Row, "EntryPointName", OwnTalkFlow.Entry);
                    Set(rows[1], item.Row, "SubFlowList", new JsonArray([.. calls[id].Select(name => (JsonNode?)name)]));
                }
            }
        for (int i = 0; i < rows.Length; i++)
            if (rows[i].Count > 0) mod.Files.Add(($"{OwnTalkExport.PatchFolder}/characters{i}.json", OwnEvents.Bytes(new JsonObject { ["target"] = tables[i], ["rows"] = rows[i] })));

        static void Set(JsonArray rows, string key, string path, JsonNode value) =>
            rows.Add(new JsonObject { ["op"] = "set", ["key"] = key, ["path"] = path, ["value"] = value });
    }
}
