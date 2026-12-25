using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>
/// The game's own event behind a cutscene with lines, so that the game's text box says them. What an export writes for each:
/// two flags, an event of the mod's own (a row of the game's event tables) with a flow that Forge writes
/// (<see cref="OwnFlow"/>), the lines' texts, and in the cutscene's map a placed
/// <c>EventRequestActor</c> with a logic module that asks for the event while the first flag is on.
/// The cutscene's script sets that flag, and reads from the second how far the event is. All of it is patches and files
/// Forge writes from nothing: no file of the game's is in the mod.
/// </summary>
public static class CutsceneEvents
{
    /// <summary>
    /// The game's event whose rows a cutscene's are copies of, and its flow. It is the one flow with the game's talk step that
    /// takes any speaker's name, and it needs no character to be there.
    /// </summary>
    public const string Flow = "Npc_Hylia_MN_0XX_Default_GoBackHome", Event = Flow + "_CheckRestrictedDoor";

    /// <summary>The message file of that flow, which gets the lines, and the one characters' names are in.</summary>
    public const string LineFile = "EventFlowMsg/RestrictedDoor", NameFile = "ActorMsg/Npc";

    /// <summary>The speaker of a line that names nobody: a character the game has no name for.</summary>
    const string Nobody = "Npc_Hylia_MN_0XX_Default";

    public const string PatchFolder = "patches/forge-cutscenes";
    /// <summary>
    /// The game's own way to begin an event with Link in it: he stands and breathes, or goes on as he was in the
    /// water or in the air. Who is not in an event stands frozen while it runs.
    /// </summary>
    public const string BeginFlow = "Common", BeginEntry = "AirStartUp";

    const string Talk = "EventTalkWithSpeakerName", TalkActor = "GameSystemActor", Requester = "EventRequestActor";

    /// <summary>The game's events count 30 frames a second (<c>docs/formats/cameras.md</c>); the script takes its time from the cues, not from this.</summary>
    const double Frames = 30;

    /// <summary>
    /// What names a cutscene's own flags, event and texts in the game. It changes with all the event is made of: Longshot takes
    /// a new script while the game runs, but not a new event, and a script must not follow an event of other lines. Then the
    /// game does not know the flags, and the script shows the lines itself. (Such flags are never in a save.)
    /// </summary>
    public static string Key(string projectDir, Cutscene scene) => "ForgeCut_" + Murmur3.Hash32(string.Join('\n',
        [LongshotPackage.DefaultId(projectDir), Made, scene.Name.Trim().ToLowerInvariant(), scene.Map.Trim(), Number(scene.Seconds),
            .. Lines(scene).SelectMany(said => new[] { said.Line.Speaker.Trim(), said.Line.Text, Number(said.From), Number(said.On), said.Line.Meanwhile ? "meanwhile" : "" }),
            .. Cues(scene).SelectMany(cue => new[] { Number(cue.Time) }.Concat(CutsceneCues.StepsOf(cue, scene.Timeline!).SelectMany(Told)))])).ToString("x8");

    /// <summary>Another word here for each change to how an event is made, so that a script does not take an older one for its own.</summary>
    const string Made = "link takes part, sounds end, angles";

    static IEnumerable<string> Told(CutsceneCues.Step step) =>
        [step.Actor, step.Instance, step.Made ? "made" : "", step.Action, .. step.Parameters.Select(parameter => parameter.Name + "=" + (parameter.Value is float[] many
            ? string.Join(' ', many.Select(value => Number(value))) : Convert.ToString(parameter.Value, System.Globalization.CultureInfo.InvariantCulture)))];

    /// <summary>What the game's event does besides the lines, by time. The camera's angle is first of what shares a time.</summary>
    static List<CutCue> Cues(Cutscene scene) => [.. Angles(scene).Concat(scene.Timeline?.Cues.Where(CutsceneCues.InEvent) ?? []).OrderBy(cue => cue.Time)];

    /// <summary>The largest difference in degrees between the angle that is keyed and the game's even way from step to step.</summary>
    const double Slack = 0.1;

    /// <summary>
    /// The camera's angle through a cutscene as steps of its event: at once where the picture is cut, and else evenly over some
    /// frames, as many times as an uneven zoom needs. One that a line stops goes on after it.
    /// </summary>
    public static List<CutCue> Angles(Cutscene scene)
    {
        if (Cutscenes.ViewAt(scene, 0) is null) return [];
        double Fov(double time) => Cutscenes.ViewAt(scene, time)!.Fov;
        int end = Frame(scene.Seconds);
        // Where the angle jumps: two keys of one time, or a shot that does not come over from the one before.
        var times = scene.Timeline is { } timeline
            ? timeline.Camera.Zip(timeline.Camera.Skip(1)).Where(keys => keys.Second.Time - keys.First.Time < 1e-6).Select(keys => keys.Second.Time)
            : Enumerable.Range(1, Math.Max(0, scene.Shots.Count - 1)).Where(i => scene.Shots[i].Blend <= 0).Select(i => Cutscenes.Begins(scene, i));
        // (as it begins, the picture may come over from the game's own view)
        double blend = Math.Min(scene.Timeline?.Blend ?? scene.Shots[0].Blend, scene.Seconds);
        int first = Frame(blend);
        var cuts = times.Where(time => Frame(time) > first && Frame(time) < end && Math.Abs(Fov(time - 1e-4) - Fov(time)) > Slack)
            .GroupBy(Frame).ToDictionary(same => same.Key, same => same.Max());
        var lines = Lines(scene);
        var stops = lines.Where(said => !said.Line.Meanwhile).Select(said => Frame(said.From)).ToHashSet();
        var breaks = cuts.Keys.Concat(stops).Concat(lines.Where(said => said.Line.Meanwhile).Select(said => Frame(said.To)))
            .Where(frame => frame > first && frame < end).Append(first).Append(end).Distinct().Order().ToList();

        var angles = new List<CutCue> { CutsceneCues.Angle(0, Fov(blend), first) };
        for (int part = 0; part + 1 < breaks.Count; part++)
        {
            int from = breaks[part], to = breaks[part + 1];
            double opens = cuts.GetValueOrDefault(from, from / Frames), closes = cuts.TryGetValue(to, out double cut) ? cut - 1e-4 : to / Frames;
            var fov = Enumerable.Range(from, to - from + 1).Select(frame => Fov(frame == from ? opens : frame == to ? closes : Math.Clamp(frame / Frames, opens, Math.Max(opens, closes)))).ToArray();
            if (cuts.ContainsKey(from)) angles.Add(CutsceneCues.Angle(opens, fov[0], cut: true));
            for (int at = 0; at < to - from;)
            {
                int next = at + 1;
                while (next < to - from && Even(fov, at, next + 1)) next++;
                // (what has the time of a line that all stands still for is done before its box opens, so this waits a frame)
                int later = at == 0 && stops.Contains(from) ? 1 : 0;
                if (fov.Skip(at).Take(next - at + 1).Any(one => Math.Abs(one - fov[at]) > Slack / 2) || Math.Abs(angles[^1].Amount - fov[next]) > Slack)
                    angles.Add(CutsceneCues.Angle((from + at + later) / Frames, fov[next], next - at - later));
                at = next;
            }
        }
        return angles;

        static bool Even(double[] fov, int from, int to)
        {
            for (int i = from + 1; i < to; i++) if (Math.Abs(fov[from] + (fov[to] - fov[from]) * (i - from) / (to - from) - fov[i]) > Slack) return false;
            return true;
        }
    }

    /// <summary>
    /// When the angle jumps. The event does that, and the script the rest of the cut: the event counts them in a flag as it does
    /// each, and the script's time stands just before one until it has.
    /// </summary>
    public static List<double> AngleCuts(Cutscene scene) => [.. Angles(scene).Where(CutsceneCues.IsCut).Select(cue => cue.Time)];

    /// <summary>The numbers of the game's that its lines show or its flags get, each with the mod's own flag the script puts it into first.</summary>
    public static List<(string Number, string Flag)> Live(string projectDir, Cutscene scene) =>
        [.. Lines(scene).SelectMany(said => CutLive.NumbersIn(said.Line.Text)).Concat(Cues(scene).Where(cue => cue.Kind == "number").Select(cue => CutLive.NumberOf(cue.Live)).OfType<string>())
            .Distinct().Order(StringComparer.Ordinal).Select(number => (number, CutLive.Flag(Key(projectDir, scene), number)))];

    public static string GoFlag(string projectDir, Cutscene scene) => Key(projectDir, scene) + "_Go";
    public static string CueFlag(string projectDir, Cutscene scene) => Key(projectDir, scene) + "_Cue";
    public static string CutFlag(string projectDir, Cutscene scene) => Key(projectDir, scene) + CutEnd;
    const string CutEnd = "_Cut";
    static string Number(double value) => Math.Round(value, 3).ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>A line with when it is said in the whole cutscene, and until when at the least the picture gives it.</summary>
    /// <param name="On">Where the cutscene goes on once the player has: see <see cref="GoesOn"/>.</param>
    public sealed record Said(CutLine Line, double From, double To, double On);

    /// <summary>The lines in the order they begin. One box shows at a time, so a line ends as the next begins.</summary>
    public static List<Said> Lines(Cutscene scene)
    {
        var lines = (scene.Timeline is { } timeline ? timeline.Lines.Select(line => (Line: line, From: line.Start))
            : scene.Shots.SelectMany((shot, at) => shot.AllLines.Select(line => (Line: line, From: Cutscenes.Begins(scene, at) + line.Start))))
            .OrderBy(item => item.From).ToList();
        return [.. lines.Select((item, i) =>
        {
            double to = Math.Min(item.From + item.Line.Seconds, i + 1 < lines.Count ? lines[i + 1].From : scene.Seconds);
            return new Said(item.Line, item.From, to, item.Line.Meanwhile ? to : GoesOn(scene, item.From, to));
        })];
    }

    /// <summary>
    /// The cutscene stands still at a line's time until the player goes on, and then goes on from there. Of the line's own
    /// time after that, what nothing happens in is left out: the player has read it already.
    /// </summary>
    static double GoesOn(Cutscene scene, double from, double to)
    {
        double first = to;
        if (scene.Timeline is { } timeline)
        {
            foreach (var cue in timeline.Cues) if (Frame(cue.Time) > Frame(from)) first = Math.Min(first, cue.Time);
            foreach (var rows in (timeline.Frames ?? []).SelectMany(frame => new[] { frame.Keys, frame.Follow?.Keys, frame.Look?.Keys }).OfType<List<double[]>>())
                if (CutFrame.Changes(rows, from) is { } changes) first = Math.Min(first, changes);
            var keys = timeline.Camera;
            for (int i = Math.Max(0, keys.FindLastIndex(key => key.Time <= from)); i + 1 < keys.Count && keys[i].Time < first; i++)
                if (keys[i].In != keys[i + 1].In || !Same(keys[i].View, keys[i + 1].View)) { first = Math.Min(first, keys[i].Time); break; }
        }
        else
        {
            int at = 0;
            while (at + 1 < scene.Shots.Count && Cutscenes.Begins(scene, at + 1) <= from + 1e-6) at++;
            double begins = Cutscenes.Begins(scene, at);
            first = scene.Shots[at].To is not null || from < begins + scene.Shots[at].Blend - 1e-6 ? from : Math.Min(first, begins + scene.Shots[at].Seconds);
        }
        return Math.Max(from, first);

        static bool Same(CutView one, CutView other) => new[]
        {
            one.At.X - other.At.X, one.At.Y - other.At.Y, one.At.Z - other.At.Z, one.Look.X - other.Look.X, one.Look.Y - other.Look.Y, one.Look.Z - other.Look.Z,
            one.Fov - other.Fov, one.Roll - other.Roll,
        }.All(far => Math.Abs(far) < 0.002);
    }

    static int Frame(double time) => (int)Math.Round(time * Frames);

    public sealed record Result(List<(string Path, byte[] Data)> Files, Dictionary<uint, string> Flags);

    public static Result Collect(DumpFolder dump, string projectDir, List<string> warnings)
    {
        var result = new Result([], []);
        List<Cutscene> scenes;
        try
        {
            var all = Cutscenes.Read(projectDir).Scenes;
            scenes = [.. all.Where(scene => Cutscenes.InGameBox(scene) && Cutscenes.ProblemsOf(scene, all).Count == 0)];
        }
        catch (InvalidOperationException) { return result; } // (said with the cutscenes' own warnings)
        if (scenes.Count == 0) return result;

        void Without(string why) => warnings.Add($"Cutscenes: the lines are shown in a box of the mod's own, not the game's text box: {why}.");
        GameFlow? flow;
        try { flow = GameFlow.Load(dump, Flow); }
        catch (ImportException) { flow = null; }
        var talk = flow?.Chart.Events.OfType<ActionEvent>().FirstOrDefault(step => step.Action == Talk);
        if (flow is null || talk is null) { Without($"the dump's flow {Flow} is not the one Forge knows"); return result; }
        var gameFlags = ProjectFlags.Game(dump, out string? flagList);
        if (flagList is null) { Without("the dump has no GameData/GameDataList to add flags to"); return result; }
        var tables = new List<string>();
        foreach (string table in new[] { "EventSetting", "GameAnalyzedEventInfo" })
        {
            string? file = dump.Files("RSDB", table + ".Product.*.rstbl.byml*").Order(StringComparer.Ordinal).LastOrDefault();
            if (file is null || !HasRow(dump.ReadByml(file), Event)) { Without($"the dump's {table} table has no event {Event}"); return result; }
            tables.Add(file);
        }
        var languages = ConversationExport.Languages(dump).Where(item => item.Members.Contains(LineFile + ".msbt")).ToList();
        if (languages.Count == 0) { Without($"the dump has no texts {LineFile}"); return result; }

        var ownFlags = ProjectFlags.Read(projectDir).Flags;
        var flags = new JsonArray();
        // The first table's rows say what an event is made of, the second's what it uses: the game has that at hand as it starts.
        var rows = new JsonArray[] { [], [] };
        bool begins = GameFlow.Has(dump, BeginFlow, BeginEntry);
        var banks = new Lazy<Dictionary<string, Dictionary<string, string>>?>(() => EventSounds.Banks(dump));
        var texts = new List<ConversationLine>();
        var names = new Dictionary<string, ConversationLine>(StringComparer.Ordinal);
        var placed = new Dictionary<string, List<(ulong Hash, string Module, Cutscene Scene, string Key)>>(StringComparer.Ordinal);
        foreach (var scene in scenes)
        {
            if (Bank(dump, scene.Map.Trim()) is not { } bank)
            {
                warnings.Add($"Cutscenes: \"{scene.Name.Trim()}\" is of the map {scene.Map.Trim()}, which the dump does not have, so its lines are in a box of the mod's own.");
                continue;
            }
            foreach (var set in Cues(scene).Where(item => item.Kind is "flag" or "number" or "add").DistinctBy(item => (item.Kind == "flag", item.Name)))
            {
                bool number = set.Kind != "flag";
                string? kind = ownFlags.FirstOrDefault(item => item.Name == set.Name) is { } mine ? mine.Number ? "int" : "bool"
                    : gameFlags.TryGetValue(Murmur3.Hash32(set.Name), out string? part) ? GameFlagCatalog.KindOf(part) : null;
                if (kind is null) warnings.Add($"Cutscenes: \"{scene.Name.Trim()}\" sets the flag {set.Name}, which neither the game nor this mod has, so nothing comes of it. Add it to the mod's flags, or pick another.");
                else if (kind != (number ? "int" : "bool"))
                    warnings.Add($"Cutscenes: \"{scene.Name.Trim()}\" {(number ? $"gives the flag {set.Name} a number, and it is no number" : $"turns the flag {set.Name} on or off, and it is no on/off flag")}.");
            }
            string key = Key(projectDir, scene), go = GoFlag(projectDir, scene), cue = CueFlag(projectDir, scene);
            foreach (var (name, kind) in new[] { (go, "bool"), (cue, "int") }.Concat(AngleCuts(scene).Count > 0 ? [(key + CutEnd, "int")] : []).Concat(Live(projectDir, scene).Select(live => (live.Flag, "int"))))
            {
                flags.Add(new JsonObject { ["op"] = "add", ["name"] = name, ["kind"] = kind, ["default"] = kind == "int" ? JsonValue.Create(0) : JsonValue.Create(false) });
                result.Flags[Murmur3.Hash32(name)] = kind;
            }
            var cues = Cues(scene);
            var said = Texts(dump, scene, key, texts, names, warnings);
            string? sounds = Bank(scene, cues, banks, warnings);
            var chart = OwnFlow(scene, key, go, cue, talk.Parameters, said, cues, begins, sounds is null ? 0 : SoundsEnd(dump, cues, banks.Value![sounds]));
            result.Files.Add(($"romfs/{flow.Path.Replace(Flow, key, StringComparison.Ordinal)}", dump.Pack(flow.Path, EventFlowWriter.Write(chart))));
            var made = new JsonObject { ["FlowchartFileName"] = $"Work/Event/EventFlow/{key}.evfc", ["EntryPointName"] = Entry };
            // The setting of the copied event keeps the sound system from beginning with it. None of the game's events that have
            // sounds of their own uses it; this one is among those they do, and leaves the map's own sound as it is.
            if (cues.Any(item => item.Kind is "sound" or "music"))
                made["EventSoundSetting"] = "Work/Event/GameEventSoundSetting/IgnoreDuckingOnFlowchart.game__event__GameEventSoundSetting.gyml";
            if (sounds is not null)
            {
                made["EventXLinkSetting/IsCreateSLink"] = true;
                made["EventXLinkSetting/SLinkUserName"] = sounds;
            }
            var uses = new JsonObject();
            if (begins) uses["SubFlowList/-"] = BeginFlow;
            if (cues.Where(item => item.Kind == "music").Select(item => item.Name).Distinct().ToArray() is { Length: > 0 } music)
                uses["BgmNameList"] = new JsonArray([.. music.Select(name => (JsonNode?)name)]);
            foreach (var (table, set) in new[] { (rows[0], made), (rows[1], uses) })
            {
                var row = new JsonObject { ["op"] = "add", ["key"] = key, ["from"] = Event };
                if (set.Count > 0) row["set"] = set;
                table.Add(row);
            }
            string module = "ForgeCutscene_" + key[^8..];
            result.Files.Add(($"romfs/Logic/{module}.logic.module.ainb", LogicModuleWriter.FlagAsksForEvent(module, Instance(key), go)));
            if (!placed.TryGetValue(bank, out var there)) placed[bank] = there = [];
            // Longshot takes a new number without a type for the unsigned one a hash is only from 2^63 up.
            there.Add((0xC000000000000000 | (ulong)Murmur3.Hash32(key + "/request") << 20 | Murmur3.Hash32(key) & 0xFFFFF, module, scene, key));
        }
        if (rows[0].Count == 0) return result;

        Add("flags", new JsonObject { ["target"] = flagList, ["flags"] = flags });
        for (int i = 0; i < tables.Count; i++) Add($"events{i}", new JsonObject { ["target"] = tables[i], ["rows"] = rows[i] });
        foreach (var (source, code, members) in languages)
        {
            if (texts.Count == 0) break;
            result.Files.Add(($"{PatchFolder}/texts/{code}/lines.json", ConversationExport.Texts(source, LineFile + ".msbt", create: false, texts)));
            if (names.Count > 0 && members.Contains(NameFile + ".msbt"))
                result.Files.Add(($"{PatchFolder}/texts/{code}/names.json", ConversationExport.Texts(source, NameFile + ".msbt", create: false, names.Values)));
        }
        foreach (var (bank, requests) in placed)
        {
            Add($"{bank}", new JsonObject
            {
                ["target"] = bank,
                ["placements"] = new JsonArray([.. requests.Select(request =>
                {
                    var at = Cutscenes.ViewAt(request.Scene, 0)!.At;
                    return (JsonNode?)new JsonObject
                    {
                        ["op"] = "add", ["hash"] = Hex(request.Hash),
                        ["value"] = new JsonObject
                        {
                            ["Gyaml"] = Requester,
                            ["Translate"] = JsonSerializer.SerializeToNode(new[] { (float)at.X, (float)at.Y, (float)at.Z }),
                            ["Dynamic"] = new JsonObject { ["RequestEventName"] = request.Key },
                        },
                    };
                })]),
            });
            var groups = requests.Select(request => new JsonObject
            {
                ["Hash"] = JsonValue.Create(request.Hash ^ 0x3FFFFFFFFFFFFFFF),
                ["Logic"] = $"Logic/Module/{request.Module[..^9]}/{request.Module}.logic.module.ain",
                ["References"] = new JsonArray(new JsonObject
                {
                    ["Id"] = Instance(request.Key), ["Path"] = Instance(request.Key), ["Reference"] = JsonValue.Create(request.Hash),
                }),
            });
            bool has = (dump.ReadByml(bank) as Dictionary<string, object?>)?.ContainsKey("AiGroups") == true;
            Add($"{bank}{Groups}", new JsonObject
            {
                ["target"] = bank,
                ["ops"] = has
                    ? new JsonArray([.. groups.Select(group => (JsonNode?)new JsonObject { ["op"] = "add", ["path"] = "AiGroups/-", ["value"] = group })])
                    : new JsonArray(new JsonObject { ["op"] = "add", ["path"] = "AiGroups", ["value"] = new JsonArray([.. groups]) }),
            });
        }
        warnings.Add("Cutscenes: the game reads their events, lines and placements as it starts, so start it again after an export.");
        return result;

        void Add(string name, JsonObject patch) => result.Files.Add(($"{PatchFolder}/{name}.json", Bytes(patch)));
    }

    const string Groups = ".groups"; // (the end of the patch that adds logic groups)

    /// <summary>
    /// A map whose file has no logic groups gets its list from the first patch that adds one. When the project's own changes
    /// do that too, the cutscenes' groups go to the end of their list, not in its place.
    /// </summary>
    public static void JoinGroups(List<(string Path, byte[] Data)> files)
    {
        for (int i = 0; i < files.Count; i++)
        {
            if (!files[i].Path.StartsWith(PatchFolder + "/", StringComparison.Ordinal) || !files[i].Path.EndsWith(Groups + ".json", StringComparison.Ordinal)
                || Made(files[i].Data) is not { } mine) continue;
            string target = (string)mine["target"]!;
            if (!files.Where((_, at) => at != i).Any(file => file.Path == $"patches/{target}{Groups}.json" && Made(file.Data) is not null)) continue;
            var list = (JsonArray)mine["ops"]![0]!["value"]!;
            mine["ops"] = new JsonArray([.. list.Select(group => (JsonNode?)new JsonObject { ["op"] = "add", ["path"] = "AiGroups/-", ["value"] = group!.DeepClone() })]);
            files[i] = (files[i].Path, Bytes(mine));
        }

        // The patch, when it makes the list.
        static JsonObject? Made(byte[] data) => JsonNode.Parse(data) is JsonObject patch && patch["ops"] is JsonArray ops
            && ops.Any(op => (string?)op?["path"] == "AiGroups" && (string?)op["op"] == "add") ? patch : null;
    }

    static string Instance(string key) => $"{Requester}_{key[^8..]}";
    static string Hex(ulong hash) => "0x" + hash.ToString("x16");
    static byte[] Bytes(JsonObject patch) => JsonSerializer.SerializeToUtf8Bytes(patch,
        new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping });

    static bool HasRow(object? table, string key) => (table switch
    {
        List<object?> rows => rows,
        Dictionary<string, object?> root => root.Values.OfType<List<object?>>().SelectMany(rows => rows),
        _ => [],
    }).OfType<Dictionary<string, object?>>().Any(row => row.GetValueOrDefault("__RowId") as string == key);

    /// <summary>The placement file of a map that takes the request: one that has logic groups, else its static one.</summary>
    static string? Bank(DumpFolder dump, string map)
    {
        var banks = dump.NewMaps.FirstOrDefault(made => made.Name == map) is { } made
            ? dump.NewMapBanks(made).ToList()
            : Directory.EnumerateDirectories(Path.Combine(dump.Romfs, "Banc")).Order(StringComparer.Ordinal)
                .SelectMany(folder => new[] { "Static", "Dynamic" }.SelectMany(kind => new[] { ".zs", "" }
                    .Select(end => $"Banc/{Path.GetFileName(folder)}/{map}_{kind}.bcett.byml{end}"))).Where(dump.Exists).ToList();
        return banks.FirstOrDefault(bank => (dump.ReadByml(bank) as Dictionary<string, object?>)?.ContainsKey("AiGroups") == true)
            ?? banks.FirstOrDefault(bank => bank.Contains("_Static.", StringComparison.Ordinal)) ?? banks.FirstOrDefault();
    }

    const string Entry = "Cutscene";

    /// <summary>The event of the game's whose sounds a cutscene borrows. An event has one bank, so what that one lacks is said.</summary>
    static string? Bank(Cutscene scene, List<CutCue> cues, Lazy<Dictionary<string, Dictionary<string, string>>?> banks, List<string> warnings)
    {
        var sounds = cues.Where(cue => cue.Kind == "sound").Select(cue => cue.Name).Distinct().ToList();
        if (sounds.Count == 0) return null;
        string shown = $"Cutscenes: \"{scene.Name.Trim()}\"";
        if (banks.Value is not { } known)
        {
            warnings.Add($"{shown}: the dump does not say which event's sounds {string.Join(", ", sounds)} is among, so the game does not play it.");
            return null;
        }
        var (bank, lacks) = EventSounds.BankOf(known, sounds);
        foreach (string name in lacks)
            warnings.Add($"{shown}: the sound {name} is not played, because " + (known.Values.Any(has => has.ContainsKey(name))
                ? $"the game keeps it with other events than {string.Join(", ", sounds.Except(lacks))}, and a cutscene has the sounds of one event. Put it into a cutscene of its own."
                : "none of the game's events has a sound of that name. Pick one from the list."));
        return bank;
    }

    /// <summary>The name of each line's text and speaker for the talk step; the texts are added to those the export writes.</summary>
    static List<(string Message, string Who)> Texts(DumpFolder dump, Cutscene scene, string key, List<ConversationLine> texts,
        Dictionary<string, ConversationLine> names, List<string> warnings)
    {
        string shown = $"Cutscenes: \"{scene.Name.Trim()}\"";
        return [.. Lines(scene).Select((said, i) =>
        {
            string label = $"{key}_{i:00}";
            string? text = ConversationExport.Line(Regex.Replace(Wrapped(said.Line.Text), @"\{\{(\w+)\}\}",
                hole => CutLive.NumberOf(hole.Value[1..^1]) is { } number ? CutLive.Tag(CutLive.Flag(key, number)) : hole.Value), out string problem, out _);
            if (text is null) warnings.Add($"{shown}: a line cannot be written, because of {problem}.");
            texts.Add(new ConversationLine(label, LineFile, text ?? "..."));
            string who = said.Line.Speaker.Trim();
            // A performer's line is its actor's.
            if (scene.Timeline?.Performers.FirstOrDefault(item => item.Id == who && item.Actor != CutsceneCues.Link) is { } performer) who = performer.Actor;
            return ($"{LineFile}:{label}", Speaker(dump, who, names, shown, warnings));
        })];
    }

    /// <summary>The most seconds a cutscene goes on for a sound that is not over yet.</summary>
    public const double LongestRest = 5;

    /// <summary>When the last of the sounds is over that end by themselves: an event's sounds stop with it.</summary>
    static double SoundsEnd(DumpFolder dump, List<CutCue> cues, Dictionary<string, string> files) => cues.Where(cue => cue.Kind == "sound")
        .Select(cue => files.GetValueOrDefault(cue.Name) is { Length: > 0 } file && EventSounds.Wave(dump, file) is { Loops: false } wave ? cue.Time + wave.Seconds : 0)
        .DefaultIfEmpty().Max();

    static FlowParameter[] TalkOf(IReadOnlyList<FlowParameter> talk, (string Message, string Who) said) => [.. talk.Select(parameter => parameter.Name switch
    {
        "MessageId" => new FlowParameter(parameter.Name, said.Message),
        "SpeakerActor" => new FlowParameter(parameter.Name, said.Who),
        _ => parameter,
    })];

    /// <summary>
    /// The flow of a cutscene: a file of the mod's own. It goes through the cutscene in the order of its times, and counts
    /// <paramref name="cue"/> up as each line's box opens and as it closes, and once more at the end. It stands still while a line's text box
    /// is open. For a line that the rest goes on beside, what happens in the line's time is a branch beside the text box, and
    /// the cutscene goes on once the player has gone on and that branch is through.
    /// </summary>
    public static Flowchart OwnFlow(Cutscene scene, string key, string go, string cue, IReadOnlyList<FlowParameter> talk,
        IReadOnlyList<(string Message, string Who)> said, IReadOnlyList<CutCue> cues, bool begins, double rest = 0)
    {
        var events = new List<FlowEvent>();
        var actors = new List<(string Name, string Instance, bool Made, List<string> Actions)>();
        int ActorOf(string name, string instance, bool made, string action)
        {
            int at = actors.FindIndex(item => item.Name == name && item.Instance == instance);
            if (at < 0) { actors.Add((name, instance, made, [])); at = actors.Count - 1; }
            if (action.Length > 0 && !actors[at].Actions.Contains(action)) actors[at].Actions.Add(action);
            return at;
        }
        // A chain grows at its end: each step is told its next as that is added.
        int Add(ref int last, FlowEvent step)
        {
            int me = events.Count;
            events.Add(step);
            if (last >= 0) events[last] = events[last] switch { ActionEvent one => one with { Next = me }, JoinEvent one => one with { Next = me }, SubFlowEvent one => one with { Next = me }, var other => other };
            return last = me;
        }
        string Name() => $"Event{events.Count}";
        void Do(ref int last, string actor, string instance, bool made, string action, params FlowParameter[] parameters) =>
            Add(ref last, new ActionEvent(Name(), -1, ActorOf(actor, instance, made, action), action, parameters));
        void Set(ref int last, string flag, int value) => Do(ref last, FlowPatching.FlagActor, "", false, "EventTriggerSetGameDataInt",
            new("GameDataName", flag), new("Value", value), new("Index", -1));
        void Count(ref int last, int value) => Set(ref last, cue, value);
        // The waits beside a text box are another actor's: one actor does one thing at a time.
        void Wait(ref int last, ref int now, int until, bool beside)
        {
            if (until <= now) return;
            var frames = new FlowParameter[] { new("IsWaitEnd", true), new("Frames", until - now) };
            if (beside) Do(ref last, "EventSystemActor", "ForgeBeside", true, "EventWait", frames);
            else Do(ref last, TalkActor, "", false, "EventWait", frames);
            now = until;
        }
        void Take(ref int last, CutsceneCues.Step step)
        {
            // (an actor a step only names is one of the event's too, as in the game's own)
            if (step.Of is { } of) ActorOf(of.Actor, of.Instance, of.Made, "");
            Do(ref last, step.Actor, step.Instance, step.Made, step.Action, [.. step.Parameters.Select(parameter =>
                parameter is { Name: "SrcGameDataName", Value: string text } && CutLive.NumberOf(text) is { } number ? new FlowParameter(parameter.Name, CutLive.Flag(key, number)) : parameter)]);
        }
        var left = new Queue<CutCue>(cues);
        int cuts = 0;
        void Happen(ref int last, ref int now, int before, bool beside)
        {
            while (left.Count > 0 && Frame(left.Peek().Time) < before)
            {
                var next = left.Dequeue();
                Wait(ref last, ref now, Frame(next.Time), beside);
                if (CutsceneCues.IsCut(next)) Set(ref last, key + CutEnd, ++cuts);
                foreach (var step in CutsceneCues.StepsOf(next, scene.Timeline!)) Take(ref last, step);
            }
        }

        int main = -1, at = 0;
        // The request is taken back first, or the event would be asked for again as it ends.
        Do(ref main, FlowPatching.FlagActor, "", false, GameFlow.SetFlag, new("GameDataName", go), new("Value", false), new("Index", -1));
        // The camera's angle is next: until then the picture has the game's.
        if (left.Count > 0 && left.Peek() is { Kind: "angle", Time: 0 }) Take(ref main, CutsceneCues.StepsOf(left.Dequeue(), scene.Timeline!)[0]);
        if (begins)
        {
            ActorOf(CutsceneCues.LinkActor, "", false, "");
            Add(ref main, new SubFlowEvent(Name(), -1, BeginFlow, BeginEntry, []));
        }
        if (cues.Any(item => CutsceneCues.StepsOf(item, scene.Timeline!).Any(CutsceneCues.NeedsStart))) Take(ref main, CutsceneCues.KeepStart());
        var lines = Lines(scene);
        for (int i = 0; i < lines.Count; i++)
        {
            bool meanwhile = lines[i].Line.Meanwhile;
            int from = Frame(lines[i].From), to = Math.Max(meanwhile ? from + 1 : from, Frame(lines[i].On));
            // (what has the same time as a line that all stands still for is done as its box opens)
            Happen(ref main, ref at, meanwhile ? from : from + 1, beside: false);
            Wait(ref main, ref at, from, beside: false);
            Count(ref main, 2 * i + 1);
            if (meanwhile && left.Count > 0 && Frame(left.Peek().Time) < to)
            {
                int fork = events.Count;
                Add(ref main, new ForkEvent(Name(), fork + 1, []));
                events.Add(new JoinEvent(Name(), -1));
                int talks = -1, beside = -1, first = events.Count, then = from;
                Do(ref talks, TalkActor, "", false, Talk, TalkOf(talk, said[i]));
                Happen(ref beside, ref then, to, beside: true);
                events[fork] = new ForkEvent($"Event{fork}", fork + 1, [first, first + 1]);
                main = fork + 1;
            }
            else Do(ref main, TalkActor, "", false, Talk, TalkOf(talk, said[i]));
            Count(ref main, 2 * i + 2);
            at = to;
        }
        int end = Frame(Math.Max(scene.Seconds, Math.Min(rest, scene.Seconds + LongestRest)));
        Happen(ref main, ref at, int.MaxValue, beside: false);
        Wait(ref main, ref at, end, beside: false);
        Count(ref main, 2 * lines.Count + 1);
        return new Flowchart(key, [.. actors.Select(item => CutsceneCues.ActorOf(item.Name, item.Instance, item.Made, item.Actions))], events,
            [new FlowEntryPoint(Entry, 0, [])]);
    }

    /// <summary>
    /// The speaker the talk step is given: a character of the game, or for any other name an actor name of the mod's own with
    /// a label for it. The game's box showed no name for such a one (seen on 2026-12-24); why is not known.
    /// </summary>
    static string Speaker(DumpFolder dump, string who, Dictionary<string, ConversationLine> names, string shown, List<string> warnings)
    {
        if (who.Length == 0) return Nobody;
        if (Regex.IsMatch(who, @"\A[A-Za-z0-9_]+\z") && dump.Exists($"Pack/Actor/{who}.pack.zs")) return who;
        if (Regex.IsMatch(who, @"\A(Npc|Animal|Enemy|Obj)_\w+\z"))
            warnings.Add($"{shown}: the game has no character {who}, so no name of the game's goes with the line. "
                + "The name in the Scene list, without the number at its end, is the character's.");
        string own = "ForgeSpeaker_" + Murmur3.Hash32(who).ToString("x8");
        names.TryAdd(own, new ConversationLine(own + "_Name", NameFile, ConversationExport.Line(Literal(who), out _, out _) ?? who));
        return own;
    }

    static string Literal(string text) => text.Replace("{", "{{").Replace("}", "}}");

    /// <summary>A line as the game's box takes it: at most as wide as the game's own, three to a box, the rest in the next.</summary>
    public static string Wrapped(string text)
    {
        var rows = new List<string>();
        foreach (string row in text.Replace("\r\n", "\n").Split('\n').Select(row => row.Trim()).Where(row => row.Length > 0))
        {
            string made = "";
            foreach (string word in row.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                if (made.Length > 0 && made.Length + 1 + word.Length > ConversationExport.LineLength - 13) { rows.Add(made); made = ""; }
                made += (made.Length > 0 ? " " : "") + word;
            }
            rows.Add(made);
        }
        return string.Join("\n\n", rows.Select(Literal).Chunk(ConversationExport.BoxLines).Select(box => string.Join('\n', box)));
    }
}
