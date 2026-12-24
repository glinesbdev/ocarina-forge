using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>
/// The game's own event behind a cutscene with lines, so that the game's text box says them. What an export writes for each:
/// two flags, an event of the mod's own (a row of the game's event tables that starts one of its flows), the steps that say
/// the lines, put into that flow behind the first flag, the lines' texts, and in the cutscene's map a placed
/// <c>EventRequestActor</c> with a logic module that asks for the event while the first flag is on.
/// The cutscene's script sets that flag, and reads from the second how far the event is. All of it is patches and a module
/// Forge writes from nothing: no file of the game's is in the mod.
/// </summary>
public static class CutsceneEvents
{
    /// <summary>
    /// The flow the steps go into, its first step and its event. It is the one flow with the game's talk step that takes any
    /// speaker's name, and it needs no character to be there.
    /// </summary>
    public const string Flow = "Npc_Hylia_MN_0XX_Default_GoBackHome", FirstStep = "Event5", Event = Flow + "_CheckRestrictedDoor";

    /// <summary>The message file of that flow, which gets the lines, and the one characters' names are in.</summary>
    public const string LineFile = "EventFlowMsg/RestrictedDoor", NameFile = "ActorMsg/Npc";

    /// <summary>The speaker of a line that names nobody: a character the game has no name for.</summary>
    const string Nobody = "Npc_Hylia_MN_0XX_Default";

    public const string PatchFolder = "patches/forge-cutscenes";
    const string Talk = "EventTalkWithSpeakerName", TalkActor = "GameSystemActor", Requester = "EventRequestActor";

    /// <summary>The game's events count 30 frames a second (<c>docs/formats.md</c>); the script takes its time from the cues, not from this.</summary>
    const double Frames = 30;

    /// <summary>
    /// What names a cutscene's own flags, event and texts in the game. It changes with all the event is made of: Longshot takes
    /// a new script while the game runs, but not a new event, and a script must not follow an event of other lines. Then the
    /// game does not know the flags, and the script shows the lines itself. (Such flags are never in a save.)
    /// </summary>
    public static string Key(string projectDir, Cutscene scene) => "ForgeCut_" + Murmur3.Hash32(string.Join('\n',
        [LongshotPackage.DefaultId(projectDir), scene.Name.Trim().ToLowerInvariant(), scene.Map.Trim(), Number(scene.Seconds),
            .. Lines(scene).SelectMany(said => new[] { said.Line.Speaker.Trim(), said.Line.Text, Number(said.From), Number(said.To) })])).ToString("x8");
    public static string GoFlag(string projectDir, Cutscene scene) => Key(projectDir, scene) + "_Go";
    public static string CueFlag(string projectDir, Cutscene scene) => Key(projectDir, scene) + "_Cue";
    static string Number(double value) => Math.Round(value, 3).ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>A line with when it is said in the whole cutscene, and until when at the least the picture gives it.</summary>
    public sealed record Said(CutLine Line, double From, double To);

    /// <summary>The lines in the order they begin. One box shows at a time, so a line ends as the next begins.</summary>
    public static List<Said> Lines(Cutscene scene)
    {
        var lines = scene.Shots.SelectMany((shot, at) => shot.AllLines.Select(line => (Line: line, From: Cutscenes.Begins(scene, at) + line.Start)))
            .OrderBy(item => item.From).ToList();
        return [.. lines.Select((item, i) => new Said(item.Line, item.From,
            Math.Min(item.From + item.Line.Seconds, i + 1 < lines.Count ? lines[i + 1].From : scene.Seconds)))];
    }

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
        if (flow is null || talk is null || flow.Find(FirstStep) < 0) { Without($"the dump's flow {Flow} is not the one Forge knows"); return result; }
        ProjectFlags.Game(dump, out string? flagList);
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

        var flags = new JsonArray();
        var rows = new JsonArray();
        var steps = new List<FlowOp>();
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
            string key = Key(projectDir, scene), go = GoFlag(projectDir, scene), cue = CueFlag(projectDir, scene);
            foreach (var (name, kind) in new[] { (go, "bool"), (cue, "int") })
            {
                flags.Add(new JsonObject { ["op"] = "add", ["name"] = name, ["kind"] = kind, ["default"] = kind == "int" ? JsonValue.Create(0) : JsonValue.Create(false) });
                result.Flags[Murmur3.Hash32(name)] = kind;
            }
            rows.Add(new JsonObject { ["op"] = "add", ["key"] = key, ["from"] = Event });
            steps.AddRange(Steps(dump, scene, key, go, cue, talk.Parameters, texts, names, warnings));
            string module = "ForgeCutscene_" + key[^8..];
            result.Files.Add(($"romfs/Logic/{module}.logic.module.ainb", LogicModuleWriter.FlagAsksForEvent(module, Instance(key), go)));
            if (!placed.TryGetValue(bank, out var there)) placed[bank] = there = [];
            // Longshot takes a new number without a type for the unsigned one a hash is only from 2^63 up.
            there.Add((0xC000000000000000 | (ulong)Murmur3.Hash32(key + "/request") << 20 | Murmur3.Hash32(key) & 0xFFFFF, module, scene, key));
        }
        if (rows.Count == 0) return result;

        Add("flags", new JsonObject { ["target"] = flagList, ["flags"] = flags });
        for (int i = 0; i < tables.Count; i++) Add($"events{i}", new JsonObject { ["target"] = tables[i], ["rows"] = rows.DeepClone() });
        result.Files.Add(($"{PatchFolder}/steps.json", FlowPatching.Json(flow.Path, steps)));
        foreach (var (source, code, members) in languages)
        {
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
                    var at = request.Scene.Shots[0].From!.At;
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

    /// <summary>
    /// The steps of a cutscene's event, the last first: a step can only name one that is there already. The cue goes up by
    /// one as each line's box opens and as it closes, and once more at the end.
    /// </summary>
    static List<FlowOp> Steps(DumpFolder dump, Cutscene scene, string key, string go, string cue, IReadOnlyList<FlowParameter> talk,
        List<ConversationLine> texts, Dictionary<string, ConversationLine> names, List<string> warnings)
    {
        var ops = new List<FlowOp>();
        string id = "C" + key[^8..] + "S", shown = $"Cutscenes: \"{scene.Name.Trim()}\"";
        string? next = null;
        void Put(string actor, string action, params FlowParameter[] parameters)
        {
            ops.Add(new AddAction($"{id}{ops.Count}", actor, action, parameters, next));
            next = ops[^1].Id;
        }
        void Cue(int value) => Put(FlowPatching.FlagActor, "EventTriggerSetGameDataInt", new("Index", -1), new("GameDataName", cue), new("Value", value));
        void Wait(double seconds)
        {
            if ((int)Math.Round(seconds * Frames) is > 0 and var frames) Put(TalkActor, "EventWait", new("IsWaitEnd", true), new("Frames", frames));
        }

        var lines = Lines(scene);
        Cue(2 * lines.Count + 1);
        Wait(scene.Seconds - lines[^1].To);
        for (int i = lines.Count - 1; i >= 0; i--)
        {
            string label = $"{key}_{i:00}";
            string? text = ConversationExport.Line(Wrapped(lines[i].Line.Text), out string problem, out _);
            if (text is null) warnings.Add($"{shown}: a line cannot be written, because of {problem}.");
            texts.Add(new ConversationLine(label, LineFile, text ?? "..."));
            string who = Speaker(dump, lines[i].Line.Speaker.Trim(), names, shown, warnings);
            Cue(2 * i + 2);
            Put(TalkActor, Talk, [.. talk.Select(parameter => parameter.Name switch
            {
                "MessageId" => new FlowParameter(parameter.Name, $"{LineFile}:{label}"),
                "SpeakerActor" => new FlowParameter(parameter.Name, who),
                _ => parameter,
            })]);
            Cue(2 * i + 1);
            Wait(lines[i].From - (i > 0 ? lines[i - 1].To : 0));
        }
        // The request is taken back first, or the event would be asked for again as it ends.
        Put(FlowPatching.FlagActor, GameFlow.SetFlag, new("GameDataName", go), new("Value", false), new("Index", -1));
        ops.Add(new AddCheck(id + "Go", FirstStep, go, next!));
        return ops;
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
