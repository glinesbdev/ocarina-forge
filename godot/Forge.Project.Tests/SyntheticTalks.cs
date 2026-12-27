using OcarinaForge.Import;

namespace OcarinaForge.Project.Tests;

/// <summary>
/// What an export of own conversations needs of the game, all made up: the tables and flows of its events, an archive of
/// texts, a map, and a character who says one thing always and another once the story's flag is on.
/// </summary>
static class SyntheticTalks
{
    public const string Map = "Banc/Field/Field_Child_Static.bcett.byml", Who = "Npc_Test";

    const string Row = OwnTalkExport.Copied;

    public static void Add(string dump)
    {
        string romfs = DumpFolder.Open(dump).Romfs;
        var list = new List<object?> { new Dictionary<string, object?> { ["Hash"] = new BymlU32(Murmur3.Hash32("Story")) } };
        Game("GameData/GameDataList.Product.110.byml", BymlWriter.Dump(new Dictionary<string, object?> { ["Data"] = new Dictionary<string, object?> { ["Bool"] = list, ["Int"] = new List<object?>() } }));
        Table("EventSetting", Line(CutsceneEvents.Event), Line(Row), Line(NewGame.Arrive), Line("Test_Free", ("FlowchartFileName", "Work/Event/EventFlow/Test.evfc"), ("EntryPointName", "Free")),
            Line("Test_Story", ("FlowchartFileName", "Work/Event/EventFlow/Test.evfc"), ("EntryPointName", "Story")));
        Table("GameAnalyzedEventInfo", Line(CutsceneEvents.Event), Line(Row), Line("Test_Free"), Line("Test_Story"), Line(NewGame.Arrive));
        Table("PouchActorInfo", Line("Obj_Rupee"), Line("Item_Soup", ("BottleItem", "Item_Bottle")));
        foreach (string table in new[] { "ActorInfo", "GameActorInfo" }) Table(table, Line("SystemTextNPC"));
        Flow(CutsceneEvents.Flow, [new FlowActor("GameSystemActor", "", "", ["EventTalkWithSpeakerName"], [], [])],
            [new ActionEvent("Event5", -1, 0, "EventTalkWithSpeakerName", [new("IsWaitEnd", true), new("ChoiceNumber", 0), new("ChoiceLabel1", 0), new("ChoiceLabel2", 0),
                new("SpeakerActor", "Somebody"), new("MessageId", CutsceneEvents.LineFile + ":Game")])], new FlowEntryPoint("CheckRestrictedDoor", 0, []));
        FlowActor[] system = [new("EventSystemActor", "", "", ["EventDoNothing"], [], [])];
        Flow(OwnTalkFlow.BeginTalk, system, [new SubFlowEvent("Event0", -1, "Helper", "Turn", [])], new FlowEntryPoint(OwnTalkFlow.BeginTalk, 0, []));
        Flow("Helper", system, [new ActionEvent("Event0", -1, 0, "EventDoNothing", [])], new FlowEntryPoint("Turn", 0, []));
        Flow(OwnTalkFlow.GiveFlow, system, [new ActionEvent("Event0", -1, 0, "EventDoNothing", [])], new FlowEntryPoint(OwnTalkFlow.GiveByCharacter, 0, []), new FlowEntryPoint(OwnTalkFlow.GiveByNobody, 0, []));
        Flow("Test", [new("GameDataActor", "", "", [GameFlow.SetFlag], [], []), new(OwnTalkFlow.Partner, "", "", ["EventTalk"], [], [])],
            [new ActionEvent("Event0", -1, 1, "EventTalk", []), new ActionEvent("Event1", 0, 0, GameFlow.SetFlag, [new("GameDataName", "Story"), new("Value", true)])],
            new FlowEntryPoint("Free", 0, []), new FlowEntryPoint("Story", 1, []));
        Game("Mals/USen.Product.110.sarc", SarcArchive.Pack(new Dictionary<string, byte[]>
        {
            [CutsceneEvents.LineFile + ".msbt"] = SyntheticMsbt.Write([("Game", "x"u8.ToArray())]),
            [OwnEvents.NameFile + ".msbt"] = SyntheticMsbt.Write([("Npc_Test_Name", "x"u8.ToArray())]),
        }));
        Game(Map, BymlWriter.Dump(new Dictionary<string, object?> { ["Actors"] = new List<object?>(), ["AiGroups"] = new List<object?>() }));
        const string schedule = $"Component/AIScheduleParam/{Who}.game__component__AIScheduleParam";
        Game($"Pack/Actor/{Who}.pack.zs", SarcArchive.Pack(new Dictionary<string, byte[]>
        {
            [$"Actor/{Who}.engine__actor__ActorParam.bgyml"] = BymlWriter.Dump(new Dictionary<string, object?> { ["Components"] = new Dictionary<string, object?> { ["AIScheduleRef"] = $"?{schedule}.gyml" } }),
        }));
        Game($"{schedule}.bgyml", BymlWriter.Dump(new Dictionary<string, object?>
        {
            ["DefaultSchedule"] = State("", "Test_Free"), ["ConditionalSchedule"] = new List<object?> { State("Story", "Test_Story") },
        }));

        void Game(string path, byte[] data)
        {
            string file = Path.Combine(romfs, path);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllBytes(file, data);
        }

        void Table(string name, params object?[] rows) => Game($"RSDB/{name}.Product.110.rstbl.byml", BymlWriter.Dump(new List<object?>(rows)));

        void Flow(string name, FlowActor[] actors, FlowEvent[] events, params FlowEntryPoint[] entries) =>
            Game($"Event/EventFlow/{name}.bfevfl", SyntheticEventFlow.Write(new EventFile(name, [new Flowchart(name, [.. actors], [.. events], [.. entries])], [])));

        static Dictionary<string, object?> Line(string row, params (string Key, object? Value)[] values)
        {
            var line = new Dictionary<string, object?> { ["__RowId"] = row };
            foreach (var (key, value) in values) line[key] = value;
            return line;
        }

        static Dictionary<string, object?> State(string flag, string row) => new()
        {
            ["ConditionFlag"] = flag,
            ["EventEntry"] = new List<object?>
            {
                new Dictionary<string, object?> { ["$type"] = "game__aischedule__OnPlayerTalk", ["EventName"] = $"Work/Event/EventSetting/{row}.engine__event__EventSettingParam.gyml" },
            },
        };
    }
}
