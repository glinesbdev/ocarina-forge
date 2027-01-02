using System.Text.Json.Nodes;
using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>
/// Puts the project's own conversations into the mod. For each: an event flow of its own (<see cref="OwnTalkFlow"/>), its
/// texts in a message file of its own, its flags, and a row in the game's two tables of events, whose name a character is
/// given (<see cref="ModBuild.Talks"/>). One that can start by itself has a second flow and row for that, and in its maps
/// a placed actor that asks for it while a flag is on.
/// </summary>
public sealed class OwnTalkExport : IModPart
{
    public const string PatchFolder = "patches/forge-talks";

    /// <summary>The game's event whose rows a character's conversation copies: a plain talk, as most of the game's are.</summary>
    public const string Copied = "Npc_Kokiri_010_Child_C1_T";

    public ModTurn Turn => ModTurn.AfterTalk;
    public bool Any(string projectDir) => OwnTalks.Ids(projectDir).Count > 0;

    public void Add(ModBuild mod)
    {
        var talks = OwnTalks.All(mod.ProjectDir, mod.Warnings);
        if (!mod.Current)
        {
            mod.Warnings.Add($"{ModOverlay.Folder}/{OwnTalks.Folder}: your conversations are not exported. The Longshot that reads this mods folder is too old for them.");
            return;
        }
        var dump = mod.Dump;
        var world = TalkWorld.Of(mod.ProjectDir, dump);
        var items = OwnItemExport.Usable(dump, mod.ProjectDir, null);
        var ready = new List<(string Id, OwnTalk Talk)>();
        foreach (var (id, talk) in talks)
        {
            var problems = OwnTalkCheck.Problems(talk, world);
            foreach (var problem in problems) mod.Warnings.Add($"{OwnTalks.Shown(id)}{(problem.Stops ? " is not exported" : "")}: {Where(talk, problem.Step)}{problem.Text}");
            if (!problems.Any(problem => problem.Stops)) ready.Add((id, talk));
        }
        if (OwnTalkScript.ChangedByHand(mod.ProjectDir))
            mod.Warnings.Add($"{ModOverlay.Folder}/{ModScripts.Folder}/{OwnTalks.Generated} was changed by hand, so Forge leaves it as it is, and it may not know your conversations as they are now. "
                + "Delete it to have Forge write it again.");
        if (KeptFlags.ChangedByHand(mod.ProjectDir) && OwnTalkScript.FirstTimes(mod.ProjectDir).Count > 0)
            mod.Warnings.Add($"{ModOverlay.Folder}/{ModScripts.Folder}/{KeptFlags.Generated} was changed by hand, so Forge leaves it as it is, and it may not keep the \"first times\" of your conversations in the save. "
                + "Delete it to have Forge write it again.");
        if (ready.Count == 0) return;

        void Without(string why) => mod.Warnings.Add($"Your conversations ({OwnTalks.Folder}) are left out: {why}.");
        ProjectFlags.Game(dump, out string? flagList);
        if (flagList is null) { Without("the dump has no GameData/GameDataList to add flags to"); return; }
        if (OwnEvents.Tables(dump, Copied, out string without) is not { } tables) { Without($"the dump's {without} table has no event {Copied}"); return; }
        var sources = EventScripts.Discover(dump);
        if (Load(dump, CutsceneEvents.Flow, sources) is not { } model
            || model.Chart.Events.OfType<ActionEvent>().FirstOrDefault(step => step.Action == OwnEvents.Talk) is not { } said)
        { Without($"the dump's flow {CutsceneEvents.Flow} is not the one Forge knows"); return; }
        var languages = ConversationExport.Languages(dump);
        if (languages.Count == 0) { Without("the dump has no message archives for their lines"); return; }
        bool alone = OwnEvents.Tables(dump, CutsceneEvents.Event, out _) is not null;

        var flags = new JsonArray();
        var rows = new JsonArray[] { [], [] };
        var speakers = new OwnEvents.Speakers(dump, mod.Files);
        var used = new SubFlows(dump, sources);
        var calls = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        var placed = new Dictionary<string, (List<JsonObject> Placements, List<JsonObject> Groups)>(StringComparer.Ordinal);
        foreach (var (id, talk) in ready)
        {
            string key = OwnTalks.Key(mod.ProjectDir, id), shown = OwnTalks.Shown(id);
            var graph = new OwnTalkGraph(talk);
            var steps = talk.All().Where(step => graph.Reached.Contains(step.Id)).ToList();
            bool gives = steps.Any(step => step.Do == TalkDo.Give);
            var maps = (talk.Maps ?? []).Select(map => map.Trim()).Where(map => map.Length > 0).Distinct(StringComparer.Ordinal).ToList();

            flags.Add(OwnEvents.Flag(OwnTalkFlow.StateFlag(key), number: true));
            foreach (var step in steps.Where(step => step.Do == TalkDo.Once)) flags.Add(OwnEvents.Flag(OwnTalkFlow.OnceFlag(key, step), number: false));
            AddEvent(byItself: false);
            mod.Talks[id] = key;
            if (OwnTalkFlow.Texts(talk, key) is { Count: > 0 } lines)
                foreach (var (source, code, members) in languages)
                {
                    string member = OwnTalkFlow.MessageFile(key) + ".msbt";
                    mod.Files.Add(($"{PatchFolder}/texts/{code}/{id}.json", ConversationExport.Texts(source, member, !members.Contains(member), lines)));
                }

            if (maps.Count == 0) continue;
            if (!alone) { mod.Warnings.Add($"{shown} cannot start by itself: the dump's tables have no event {CutsceneEvents.Event}."); continue; }
            var spots = new List<(string Bank, List<(double X, double Y, double Z)> At)>();
            foreach (string map in maps)
                if (OwnEvents.Bank(dump, map) is { } bank) spots.Add((bank, OwnEvents.Spots(dump, map)));
                else mod.Warnings.Add($"{shown} cannot start by itself in {map}: the dump has no such map.");
            if (spots.Count == 0) continue;
            flags.Add(OwnEvents.Flag(OwnTalkFlow.GoFlag(key), number: false));
            AddEvent(byItself: true);
            string row = OwnTalkFlow.FlowName(key, byItself: true), module = "ForgeConversation_" + key[^8..];
            mod.Files.Add(($"romfs/Logic/{module}.logic.module.ainb", LogicModuleWriter.FlagAsksForEvent(module, OwnEvents.Instance(key), OwnTalkFlow.GoFlag(key))));
            foreach (var (bank, points) in spots)
            {
                if (!placed.TryGetValue(bank, out var there)) placed[bank] = there = ([], []);
                for (int i = 0; i < points.Count; i++)
                {
                    ulong hash = OwnEvents.Hash($"{key}/{Path.GetFileName(bank)}/{i}");
                    there.Placements.Add(OwnEvents.Placement(hash, row, points[i].X, points[i].Y, points[i].Z));
                    there.Groups.Add(OwnEvents.Group(module, [(OwnEvents.Instance(key), hash)]));
                }
            }

            void AddEvent(bool byItself)
            {
                bool begins = byItself ? used.Has(CutsceneEvents.BeginFlow, CutsceneEvents.BeginEntry) : used.Has(OwnTalkFlow.BeginTalk, OwnTalkFlow.BeginTalk);
                string give = byItself ? OwnTalkFlow.GiveByNobody : OwnTalkFlow.GiveByCharacter;
                bool can = gives && used.Has(OwnTalkFlow.GiveFlow, give);
                if (gives && !can) mod.Warnings.Add($"{shown}: Link gets nothing in it. The dump has no flow {OwnTalkFlow.GiveFlow} with {give}, which gives an item.");
                var told = new List<string>();
                var chart = OwnTalkFlow.Write(talk, new OwnTalkMake(key, byItself, begins, can, said.Parameters, who => speakers.Of(who, shown, told))
                {
                    Quests = world.Quests, ItemOf = item => GearHeld.Handed(dump, mod.ProjectDir, mod.Manifest.IdOr(mod.Id), items, item, mod.HeldUp) ?? item,
                    BagOf = item => ItemChoices.InGame(mod.Manifest.IdOr(mod.Id), items, item) ?? item,
                });
                // (once, though more than one line and flow has the speaker)
                foreach (string word in told.Distinct()) if (!mod.Warnings.Contains(word)) mod.Warnings.Add(word);
                mod.Files.Add(($"romfs/{model.Path.Replace(CutsceneEvents.Flow, chart.Name, StringComparison.Ordinal)}", dump.Pack(model.Path, EventFlowWriter.Write(chart))));
                var called = used.Of(chart);
                if (!byItself) calls[id] = called;
                string from = byItself ? CutsceneEvents.Event : Copied;
                rows[0].Add(new JsonObject
                {
                    ["op"] = "add", ["key"] = chart.Name, ["from"] = from,
                    ["set"] = new JsonObject { ["FlowchartFileName"] = $"Work/Event/EventFlow/{chart.Name}.evfc", ["EntryPointName"] = OwnTalkFlow.Entry },
                });
                // The game has every flow at hand that the row names, and one that is called and not named does not run.
                rows[1].Add(new JsonObject
                {
                    ["op"] = "add", ["key"] = chart.Name, ["from"] = from,
                    ["set"] = new JsonObject { ["SubFlowList"] = new JsonArray([.. called.Select(name => (JsonNode?)name)]) },
                });
            }
        }

        Patch("flags", new JsonObject { ["target"] = flagList, ["flags"] = flags });
        for (int i = 0; i < tables.Count; i++) Patch($"events{i}", new JsonObject { ["target"] = tables[i], ["rows"] = rows[i] });
        foreach (var language in languages)
            if (speakers.Texts(PatchFolder, language) is { } names) mod.Files.Add(names);
        mod.Files.AddRange(speakers.Rows(PatchFolder));
        foreach (var (bank, (placements, groups)) in placed)
        {
            Patch(bank, new JsonObject { ["target"] = bank, ["placements"] = new JsonArray([.. placements]) });
            Patch(bank + OwnEvents.Groups, OwnEvents.GroupsPatch(dump, bank, groups));
        }
        OwnTalkCharacters.Add(mod, ready, tables, calls);
        mod.Warnings.Add("Your conversations: the game reads them as it starts, so start it again after an export.");

        void Patch(string name, JsonObject patch) => mod.Files.Add(($"{PatchFolder}/{name}.json", OwnEvents.Bytes(patch)));
    }

    internal static GameFlow? Load(DumpFolder dump, string name, IReadOnlyList<EventScripts.Source> sources)
    {
        try { return GameFlow.Load(dump, name, sources); }
        catch (ImportException) { return null; }
    }

    /// <summary>The step a problem is about, by its place and first words, for a message that is read away from the editor.</summary>
    public static string Where(OwnTalk talk, int id) => Where(talk.Steps, id);

    public static string Where(List<TalkStep> steps, int id)
    {
        var all = OwnTalk.Every(steps).ToList();
        if (all.Find(one => one.Id == id) is not { } step) return "";
        int number = all.IndexOf(step) + 1;
        string text = (step.Text ?? "").Replace('\n', ' ').Trim();
        return $"step {number}{(text.Length == 0 ? "" : $" (\"{(text.Length > 30 ? text[..30].TrimEnd() + "..." : text)}\")")}: ";
    }
}

/// <summary>Which of the game's flows a flow calls, and those call in turn.</summary>
sealed class SubFlows(DumpFolder dump, IReadOnlyList<EventScripts.Source> sources)
{
    readonly Dictionary<string, GameFlow?> _flows = new(StringComparer.Ordinal);

    public GameFlow? Flow(string name)
    {
        if (!_flows.TryGetValue(name, out var flow)) _flows[name] = flow = OwnTalkExport.Load(dump, name, sources);
        return flow;
    }

    public bool Has(string flow, string entry) => Flow(flow)?.Chart.EntryPoints.Any(point => point.Name == entry) == true;

    /// <summary>The names, in order, of all the flows that a flow leads to by the entry points it calls.</summary>
    public List<string> Of(Flowchart chart, string? entry = null)
    {
        var names = new SortedSet<string>(StringComparer.Ordinal);
        var seen = new HashSet<(string, string)>();
        var open = new Stack<(Flowchart, string)>(entry is null ? chart.EntryPoints.Select(point => (chart, point.Name)) : [(chart, entry)]);
        while (open.TryPop(out var next))
        {
            var (from, start) = next;
            if (!seen.Add((from.Name, start))) continue;
            foreach (int at in GameFlow.Walk(from, start))
            {
                var (name, called) = from.Events[at] switch
                {
                    SubFlowEvent call => (call.Flowchart, call.Entry), SubFlowSwitchEvent call => (call.Flowchart, call.Entry), _ => ("", ""),
                };
                if (name.Length == 0 || name == from.Name) continue;
                names.Add(name);
                if (Flow(name) is { } flow) open.Push((flow.Chart, called));
            }
        }
        names.Remove(chart.Name);
        return [.. names];
    }
}
