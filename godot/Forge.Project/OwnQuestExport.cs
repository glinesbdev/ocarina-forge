using System.Text.Json.Nodes;
using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>
/// Puts the project's own quests into the mod, each as the game keeps its own (<c>docs/formats/quests.md</c>): a row in its table
/// of quests, an entry in the table of Threads of Time, a message file in every language, and flags. What moves one is a step of a
/// conversation (<see cref="TalkDo.Quest"/>) or the script (<see cref="OwnQuestScript"/>).
/// </summary>
public sealed class OwnQuestExport : IModPart
{
    public const string PatchFolder = "patches/forge-quests";

    /// <summary>The game's quests whose rows are copied: a small one of two steps, and a main one for its place in Threads of Time.</summary>
    const string CopiedSide = "SubEvent_GetMelodySun", CopiedMain = "Get_StoneOfForest";

    /// <summary>What the game's table of quests has for one of the story. Its small ones have another number, as the copied row has.</summary>
    const uint MainCategory = 460120899;

    /// <summary>The table of Threads of Time, which one of the game's packs that it opens as it starts holds.</summary>
    const string Menu = "Game/UI/ChallengeMenu/ChallengeMenuTable/ChallengeMenuTable.game__ui__ChallengeMenuTable.bgyml", MenuList = "ChallengeMenuParamArray";

    /// <summary>
    /// Places on the cloth of Threads of Time that are farthest from those of the game's quests, and that its view goes to. (The first small quest has the place of the one it
    /// is copied from, which is how one was seen in the game.)
    /// </summary>
    static readonly (double X, double Y)[] Places =
        [(-0.24, 0.41), (0.04, 0.18), (0.05, 0.53), (-0.14, -0.44), (0.14, -0.44), (-0.24, -0.56), (0.24, -0.56), (-0.14, 0.31), (-0.1, 0.46), (-0.24, 0.55)];

    public ModTurn Turn => ModTurn.AfterOwnFiles;
    public bool Any(string projectDir) => OwnQuests.Ids(projectDir).Count > 0;

    static string Row(string quest) => $"Work/Challenge/{quest}.game__challenge__Challenge.gyml";

    public void Add(ModBuild mod)
    {
        var all = OwnQuests.All(mod.ProjectDir, mod.Warnings);
        if (!mod.Current)
        {
            mod.Warnings.Add($"{ModOverlay.Folder}/{OwnQuests.Folder}: your quests are not exported. The Longshot that reads this mods folder is too old for them.");
            return;
        }
        foreach (var (id, quest) in all)
            foreach (var problem in OwnQuestCheck.Problems(mod.ProjectDir, id, quest, all))
                mod.Warnings.Add($"{OwnQuests.Shown(id)}{(problem.Stops ? " is not exported" : "")}: {OwnQuestCheck.Where(quest, problem.Step)}{problem.Text}");
        if (OwnQuestScript.ChangedByHand(mod.ProjectDir))
            mod.Warnings.Add($"{ModOverlay.Folder}/{ModScripts.Folder}/{OwnQuests.Generated} was changed by hand, so Forge leaves it as it is, and it may not know your quests as they are now. "
                + "Delete it to have Forge write it again.");
        else if (!ModScripts.HasEntry(mod.ProjectDir) || !ScriptImports.ImportersOf(mod.ProjectDir, $"{ModScripts.Folder}/{OwnQuests.Generated}").Any())
            mod.Warnings.Add($"{ModOverlay.Folder}/{ModScripts.Folder}/{OwnQuests.Generated} is imported by none of your scripts, so nothing keeps your quests in the save. "
                + $"Write import \"./{OwnQuests.Generated}\"; at the top of {ModScripts.Entry}.");
        var ready = OwnQuests.Finished(mod.ProjectDir);
        if (ready.Count == 0) return;

        void Without(string why) => mod.Warnings.Add($"Your quests ({OwnQuests.Folder}) are left out: {why}.");
        var dump = mod.Dump;
        if (GameDataDefaults.Newest(dump) is not { } flagList) { Without("the dump has no GameData/GameDataList to add flags to"); return; }
        string? table = dump.Files("RSDB", "Challenge.Product.*.rstbl.byml*").Order(StringComparer.Ordinal).LastOrDefault();
        if (table is null || !OwnEvents.HasRow(dump.ReadByml(table), Row(CopiedSide))) { Without($"the dump's table of quests has no {CopiedSide}"); return; }
        var shown = MenuEntries(dump);
        int side = shown.IndexOf(CopiedSide), main = shown.IndexOf(CopiedMain);
        if (side < 0 || main < 0) { Without($"the dump's table of Threads of Time has no {(side < 0 ? CopiedSide : CopiedMain)}"); return; }
        var languages = ConversationExport.Languages(dump);
        if (languages.Count == 0) { Without("the dump has no message archives for their texts"); return; }

        JsonArray rows = [], entries = [], flags = [];
        int place = 0;
        foreach (var (id, key, quest) in ready)
        {
            bool story = quest.Kind == QuestKind.Main;
            // The copied row has the step before a quest begins, and one more.
            var first = new JsonObject
            {
                ["Steps/0/ForceProgressGameData"] = OwnQuests.LeaveFlag(key, OwnQuests.Ready),
                ["Steps/1/Name"] = quest.StepIds[0],
                ["Steps/1/ForceProgressGameData"] = OwnQuests.LeaveFlag(key, quest.StepIds[0]),
            };
            if (story) first["Category"] = MainCategory;
            rows.Add(new JsonObject { ["op"] = "add", ["key"] = Row(key), ["from"] = Row(CopiedSide), ["set"] = first });
            foreach (string step in quest.StepIds.Skip(1))
                rows.Add(new JsonObject { ["op"] = "add", ["key"] = Row(key), ["path"] = "Steps/-", ["value"] = Step(step, OwnQuests.LeaveFlag(key, step)) });

            var entry = new JsonObject { ["ChallengeShort"] = key };
            if (story || entries.Count > 0)
            {
                var (x, y) = Places[place++ % Places.Length];
                entry["ActorPos/X"] = x;
                entry["ActorPos/Y"] = y;
            }
            entries.Add(new JsonObject { ["op"] = "add", ["path"] = MenuList + "/-", ["from"] = $"{MenuList}/{(story ? main : side)}", ["set"] = entry });

            string[] left = [OwnQuests.Ready, .. quest.StepIds];
            flags.Add(new JsonObject
            {
                ["op"] = "add", ["name"] = OwnQuests.StepFlag(key), ["kind"] = "enum",
                ["values"] = new JsonArray([OwnQuests.NotReady, .. left, OwnQuests.Complete]), ["default"] = OwnQuests.NotReady,
            });
            foreach (string flag in left.Select(step => OwnQuests.LeaveFlag(key, step)).Concat(OwnQuests.Conditions(key, quest).Select(flag => flag.Flag)))
                flags.Add(OwnEvents.Flag(flag, number: false));

            string file = $"ChallengeMsg/Info_{key}";
            var lines = Texts(quest).Select(text => new ConversationLine(text.Label, file, GameTextEdits.ToPatchText(OwnQuestCheck.Plain(text.Text), out _)!)).ToList();
            foreach (var (source, code, members) in languages)
                mod.Files.Add(($"{PatchFolder}/texts/{code}/{id}.json", ConversationExport.Texts(source, file + ".msbt", !members.Contains(file + ".msbt"), lines)));
        }
        if (place > Places.Length)
            mod.Warnings.Add($"Your quests: Forge knows {Places.Length + 1} free places in Threads of Time, so some of your quests are at the same place there.");
        Patch("quests", new JsonObject { ["target"] = table, ["rows"] = rows });
        Patch("menu", new JsonObject { ["target"] = Menu, ["ops"] = entries });
        Patch("flags", new JsonObject { ["target"] = flagList, ["flags"] = flags });
        mod.Warnings.Add("Your quests: the game reads them as it starts, so start it again after an export.");

        void Patch(string name, JsonObject patch) => mod.Files.Add(($"{PatchFolder}/{name}.json", OwnEvents.Bytes(patch)));
    }

    /// <summary>A step as the game's table of quests has them, which is for no boss, no minigame, and marks no place.</summary>
    static JsonObject Step(string name, string leave) => new()
    {
        ["DestinationPoint"] = new JsonArray(), ["ForceProgressGameData"] = leave, ["IsBossBattle"] = false, ["IsMiniGame"] = false,
        ["IsNotChangeAdventureLog"] = false, ["IsStopEggHatchTimer"] = false, ["Name"] = name, ["Participants"] = new JsonArray(),
        ["ReplaceGameSafetySetting"] = "", ["SheikahCameraTarget"] = new JsonArray(),
    };

    /// <summary>A quest's texts, by the labels the game looks for in its message file.</summary>
    static IEnumerable<(string Label, string Text)> Texts(OwnQuest quest) =>
    [
        ("Name", quest.Title),
        .. quest.Steps.SelectMany(step => new[] { (step.Id, step.Text), (step.Id + "_NextAction", step.Next) }),
        (OwnQuests.Complete, quest.End),
    ];

    /// <summary>The game's quests in the table of Threads of Time, in its order.</summary>
    static List<string> MenuEntries(DumpFolder dump)
    {
        foreach (string pack in dump.Files("Pack", "Bootup.*.pack*").Where(path => path.Count(c => c == '/') == 1).Order(StringComparer.Ordinal))
            if (new SarcArchive(dump.Read(pack)).TryRead(Menu, out var data) && Byml.Load(data) is Dictionary<string, object?> table
                && table.GetValueOrDefault(MenuList) is List<object?> list)
                return [.. list.Select(entry => (entry as Dictionary<string, object?>)?.GetValueOrDefault("ChallengeShort") as string ?? "")];
        return [];
    }
}
