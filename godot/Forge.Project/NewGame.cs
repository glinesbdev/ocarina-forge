using System.Text.Json;
using System.Text.Json.Nodes;
using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>
/// Where a new game starts, when it is not where the game has it: a map and one of its start points (<c>mod/new-game.json</c>).
/// The game's own opening is left as it is. When it is over and Link can play, an event of the mod's own takes him there, with the
/// step the game's minigames take him to their places with, which asks for no exit there. The start-up sequence itself could only be
/// changed as whole files of the game's.
/// </summary>
/// <param name="Map">The map's name in the game: <c>HyruleField_Child</c>.</param>
/// <param name="Start">The start point's name.</param>
public sealed record NewGame(string Map, string Start)
{
    public const string FileName = "new-game.json", Generated = "new-game.generated.ts";

    /// <summary>The map every new game begins in, after its opening.</summary>
    public const string Opening = "KokiriForest_Child";

    /// <summary>What to say of a start in this map that the game has not shown yet, or null: one in the map the game begins in was seen.</summary>
    public static string? Unseen(string map) => map == Opening ? null : $"Preview: a start in another map than {Opening} was not seen in the game yet.";

    /// <summary>In the order Longshot applies them it comes after the others that add logic groups (<see cref="OwnEvents.JoinGroups"/>).</summary>
    public const string PatchFolder = "patches/forge-travel";

    public static string Path(string projectDir) => System.IO.Path.Combine(ModOverlay.Path(projectDir), FileName);

    /// <summary>The place the project has chosen, or null for the game's own.</summary>
    /// <exception cref="InvalidDataException">The file is no such file.</exception>
    public static NewGame? Read(string projectDir)
    {
        if (!File.Exists(Path(projectDir))) return null;
        try
        {
            if (JsonNode.Parse(File.ReadAllText(Path(projectDir))) is not JsonObject root) throw new JsonException("It is no object");
            return (string?)root["map"] is { Length: > 0 } map && (string?)root["start"] is { Length: > 0 } start ? new NewGame(map, start) : null;
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException)
        {
            throw new InvalidDataException($"{ModOverlay.Folder}/{FileName} cannot be read: {ex.Message}", ex);
        }
    }

    /// <summary>Sets the place, or goes back to the game's own.</summary>
    public static void Set(string projectDir, NewGame? place)
    {
        var root = new JsonObject();
        if (place is not null) (root["map"], root["start"]) = (place.Map, place.Start);
        OwnTalks.Put(Path(projectDir), root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }).Replace("\r", "") + "\n");
        NewGameScript.Refresh(projectDir);
    }

    public static string Key(string projectDir) => "ForgeStart_" + Murmur3.Hash32($"{LongshotPackage.DefaultId(projectDir)}/new game").ToString("x8");
    public static string GoFlag(string projectDir) => Key(projectDir) + "_Go";

    /// <summary>The event: it takes back the flag that asked for it, and then takes Link there. More than one actor of the map can ask, and only the first finds the flag on.</summary>
    public static Flowchart Flow(string key, string go, NewGame to)
    {
        FlowParameter flag = new("GameDataName", go), index = new("Index", -1);
        return new Flowchart(key,
        [
            CutsceneCues.ActorOf(FlowPatching.FlagActor, "", made: false, [GameFlow.SetFlag]) with { Queries = [FlowPatching.FlagQuery] },
            CutsceneCues.ActorOf(OwnEvents.TalkActor, "", made: false, [Travel]),
        ],
        [
            new SwitchEvent("Event0", 0, FlowPatching.FlagQuery, [index, flag], [new SwitchCase(0, 1), new SwitchCase(1, -1)]),
            new ActionEvent("Event1", 2, 0, GameFlow.SetFlag, [flag, new("Value", false), index]),
            // (none is named to play there: the game then opens the map as it does one from a loaded save)
            new ActionEvent("Event2", -1, 1, Travel,
            [
                new("FadePattern", 1), new("IsWaitEnd", true), new("NextPosition", new[] { 0f, 0f, 0f }), new("NextStartRot", new[] { 0f, 0f, 0f }), new("BootEventName", ""),
                new("IsStartOnEvent", false), new("NextBanc", to.Map), new("EventStarterName", ""), new("NextStartPos", to.Start), new("IsItemWarp", false),
            ]),
        ], [new FlowEntryPoint(Entry, 0, [])]);
    }

    public const string Entry = "Start", Travel = "EventReserveBancChange";
}

/// <summary>Puts where a new game starts into the mod: the event, its rows and its flag, and in the first map what asks for it.</summary>
public sealed class NewGameExport : IModPart
{
    // (after the maps, whose new start points are then known)
    public ModTurn Turn => ModTurn.AfterMaps;

    // (one that cannot be read is said by Add)
    public bool Any(string projectDir)
    {
        try { return NewGame.Read(projectDir) is not null; }
        catch (InvalidDataException) { return true; }
    }

    public void Add(ModBuild mod)
    {
        const string Shown = "Where a new game starts";
        void Without(string why) => mod.Warnings.Add($"{Shown} is left as the game has it: {why}.");
        NewGame to;
        try { to = NewGame.Read(mod.ProjectDir)!; }
        catch (InvalidDataException ex) { Without(ex.Message.TrimEnd('.')); return; }
        if (!mod.Current) { Without("the Longshot that reads this mods folder is too old for it"); return; }
        var dump = mod.Dump;
        // (a script that is not there as Forge wrote it never asks)
        if (NewGameScript.ChangedByHand(mod.ProjectDir)) { Without($"{ModOverlay.Folder}/{ModScripts.Folder}/{NewGame.Generated} was changed by hand. Delete it to have Forge write it again"); return; }
        if (!ModScripts.HasEntry(mod.ProjectDir) || !ScriptImports.ImportersOf(mod.ProjectDir, $"{ModScripts.Folder}/{NewGame.Generated}").Any())
        { Without($"none of your scripts imports {NewGame.Generated}. Write import \"./{NewGame.Generated}\"; at the top of {ModScripts.Entry}"); return; }
        if (OwnEvents.Banks(dump, to.Map).Count == 0) { Without($"there is no map {to.Map}"); return; }
        if (!HasStart(mod, to)) { Without($"the map {to.Map} has no start point {to.Start}. Select another in its Actors scene and tick \"A new game starts here\""); return; }
        ProjectFlags.Game(dump, out string? flagList);
        if (flagList is null) { Without("the dump has no GameData/GameDataList to add a flag to"); return; }
        if (OwnEvents.Tables(dump, CutsceneEvents.Event, out string without) is not { } tables) { Without($"the dump's {without} table has no event {CutsceneEvents.Event}"); return; }
        if (OwnTalkExport.Load(dump, CutsceneEvents.Flow, EventScripts.Discover(dump)) is not { } model) { Without($"the dump's flow {CutsceneEvents.Flow} is not the one Forge knows"); return; }
        if (OwnEvents.Bank(dump, NewGame.Opening) is not { } bank) { Without($"the dump has no map {NewGame.Opening}, where the game begins"); return; }

        string key = NewGame.Key(mod.ProjectDir), go = NewGame.GoFlag(mod.ProjectDir), module = "ForgeStart_" + key[^8..];
        mod.Files.Add(($"romfs/{model.Path.Replace(CutsceneEvents.Flow, key, StringComparison.Ordinal)}", dump.Pack(model.Path, EventFlowWriter.Write(NewGame.Flow(key, go, to)))));
        mod.Files.Add(($"romfs/Logic/{module}.logic.module.ainb", LogicModuleWriter.FlagAsksForEvent(module, OwnEvents.Instance(key), go)));
        Patch("flags", new JsonObject { ["target"] = flagList, ["flags"] = new JsonArray(OwnEvents.Flag(go, number: false)) });
        var made = new JsonObject { ["FlowchartFileName"] = $"Work/Event/EventFlow/{key}.evfc", ["EntryPointName"] = NewGame.Entry };
        var uses = new JsonObject { ["SubFlowList"] = new JsonArray() };
        foreach (var (table, set, i) in new[] { (tables[0], made, 0), (tables[1], uses, 1) })
            Patch($"events{i}", new JsonObject { ["target"] = table, ["rows"] = new JsonArray(new JsonObject { ["op"] = "add", ["key"] = key, ["from"] = CutsceneEvents.Event, ["set"] = set }) });
        JsonArray placements = [];
        var groups = new List<JsonObject>();
        foreach (var (at, i) in OwnEvents.Spots(dump, NewGame.Opening).Select((at, i) => (at, i)))
        {
            ulong hash = OwnEvents.Hash($"{key}/{i}");
            placements.Add(OwnEvents.Placement(hash, key, at.X, at.Y, at.Z));
            groups.Add(OwnEvents.Group(module, [(OwnEvents.Instance(key), hash)]));
        }
        Patch(bank, new JsonObject { ["target"] = bank, ["placements"] = placements });
        Patch(bank + OwnEvents.Groups, OwnEvents.GroupsPatch(dump, bank, groups));
        mod.Warnings.Add($"{Shown}: at {to.Start} in {to.Map}, after the game's own opening.{(NewGame.Unseen(to.Map) is { } unseen ? $" {unseen}" : "")}");

        void Patch(string name, JsonObject patch) => mod.Files.Add(($"{NewGame.PatchFolder}/{name}.json", OwnEvents.Bytes(patch)));
    }

    /// <summary>Whether a map has a start point: the game's own, or one this mod adds to the game's table of them, which has every one by its name.</summary>
    static bool HasStart(ModBuild mod, NewGame to)
    {
        if (StartTable.Names(mod.Dump, mod.Dump.NewMaps.FirstOrDefault(made => made.Name == to.Map)?.From ?? to.Map).Contains(to.Start)) return true;
        return mod.Files.Any(file => file.Path.Contains("StartPos.byml", StringComparison.Ordinal) && Names(file.Path, file.Data));

        // The table is in the mod whole, or as a patch of it.
        bool Names(string path, byte[] data) => path.EndsWith(".json", StringComparison.Ordinal)
            ? data.AsSpan().IndexOf(JsonEncodedText.Encode(to.Start).EncodedUtf8Bytes) >= 0
            : (path.EndsWith(".zs", StringComparison.Ordinal) ? ZstdFrames.Decompress(data, mod.Dump.Dictionaries) : data).AsSpan()
                .IndexOf(System.Text.Encoding.UTF8.GetBytes(to.Start)) >= 0;
    }
}

/// <summary><see cref="NewGame.Generated"/>: finds that a game is a new one, and asks once for the event that takes Link to its start.</summary>
public static class NewGameScript
{
    public const string Marker = "// Written by Ocarina Forge from mod/new-game.json. Do not edit: tick \"A new game starts here\" on a start point.";
    const string Mark = "// Forge knows this file by ";

    public static string Path(string projectDir) => System.IO.Path.Combine(ModScripts.Path(projectDir), NewGame.Generated);

    public static bool ChangedByHand(string projectDir)
    {
        if (!File.Exists(Path(projectDir))) return false;
        string[] parts = File.ReadAllText(Path(projectDir)).Split('\n', 3);
        return parts.Length < 3 || parts[0] != Marker || parts[1] != Mark + Blocks.Hash(parts[2]);
    }

    /// <summary>Writes the script when a place is chosen, and keeps one that is there in line: a script that is imported and not there stops the whole mod.</summary>
    public static bool Refresh(string projectDir)
    {
        NewGame? to;
        try { to = NewGame.Read(projectDir); }
        catch (InvalidDataException) { return false; } // (said by the export)
        string script = Path(projectDir);
        bool there = File.Exists(script);
        if (!there && to is null || ChangedByHand(projectDir)) return false;
        string code = Compile(projectDir, to);
        if (there && File.ReadAllText(script) == code) return false;
        OwnTalks.Put(script, code);
        if (!there) ModScripts.AddImported(projectDir, NewGame.Generated);
        else if (ModScripts.HasEntry(projectDir)) ModScripts.AddNeeded(projectDir);
        return true;
    }

    public static string Compile(string projectDir, NewGame? to)
    {
        string body = Code.Replace("\r", "").Replace("GO_FLAG", to is null ? "" : NewGame.GoFlag(projectDir)).Replace("START_MAP", to?.Map ?? "")
            .Replace("KEPT", NewGame.Key(projectDir)).Replace("VISITED\n", string.Join("\n", VisitMarks.Code) + "\n");
        return $"{Marker}\n{Mark}{Blocks.Hash(body)}\n{body}";
    }

    const string Code = """
        import { flags, mapLoaded, state, update } from "longshot/game";
        import log from "longshot/log";
        import { save } from "longshot/storage";

        /** The flag that asks for the event, "" when a new game starts where the game has it. The event turns it off as it takes Link away. */
        const GO: string = "GO_FLAG";
        /** What the save says: "go" for a new game whose start is to come, "done" for one that had it, "old" for one from before the mod. */
        const KEPT_NAME = "KEPT";
        /** A game with more seconds of play than this is not a new one: the mod came to it later. */
        const NEW = 600;

        /** Where every new game begins, and where this one starts. */
        const FOREST = "KokiriForest_Child", START: string = "START_MAP";
        /**
         * The game's first quest, and its steps from before the opening. The opening is two events, with a moment of play between
         * them, and the second sets the next step while its screen is black. A trip before it is over cuts it off: the screen stays black.
         */
        const QUEST = "Step_Meet_DekuTree", BEFORE = ["NotReady", "Ready"];
        /** The seconds of play in a row after which the opening is over: with the quest begun (the game saves as it ends), and without (another opening). */
        const CALM = 1, CALM_WITHOUT = 10;
        /** The seconds of play a flag that is asked for may take to be on. Then it is asked for again. */
        const PATIENCE = 5;

        /** The flag was asked for, that many seconds ago, and has been on. Less than 0: it was not. And the seconds of play in a row. */
        let asked = -1, lit = false, calm = 0;
        /** The map Link is in, once its place was looked at. */
        let looked = "";
        function forget(): void { asked = -1; lit = false; calm = 0; looked = ""; }
        function over(): boolean {
          const step = flags.has(QUEST) ? flags.enumValue(QUEST) : null;
          return calm >= (step !== null && !BEFORE.includes(step) ? CALM : CALM_WITHOUT);
        }
        function done(): void {
          forget();
          save.set(KEPT_NAME, "done");
          log.info("A new game: Link is taken to where it starts.");
        }
        VISITED
        save.loaded.on(forget);
        // (the event turned the flag off as it took him away)
        mapLoaded.on(() => { if (asked >= 0 && flags.get(GO) !== 1) done(); });
        update.on((f) => {
          const now = state();
          if (now.mode === "title") forget();
          calm = now.mode === "play" ? calm + f.dt : 0;
          if (GO === "" || now.mode !== "play") return;
          let kept = save.get(KEPT_NAME);
          if (kept === undefined || kept === null) {
            const played = flags.has("PlayReport_PlaySecond") ? flags.get("PlayReport_PlaySecond") : 0;
            kept = now.map === FOREST && played < NEW ? "go" : "old";
            save.set(KEPT_NAME, kept);
          }
          // (the trip leaves out what plays on Link's first morning in the forest and as he first comes to where he starts)
          if (kept === "done" && now.map !== looked) {
            looked = now.map;
            visited(FOREST);
            if (now.map === START) visited(START);
          }
          if (kept !== "go" || !flags.has(GO)) return;
          if (flags.get(GO) === 1) { lit = true; asked = Math.max(asked, 0); }
          else if (lit) done();
          else if (asked >= 0 && asked <= PATIENCE) asked += f.dt;
          else if (now.map === FOREST && over()) asked = flags.set(GO, 1) ? 0 : -1;
        });

        """;
}
