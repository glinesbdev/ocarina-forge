using System.Buffers.Binary;
using System.Text;
using System.Text.Json.Nodes;
using OcarinaForge.Import;
using Changes = System.Collections.Generic.Dictionary<(string Shot, OcarinaForge.Import.CameraChannel Channel), OcarinaForge.Project.GameChannelChange>;
using Compound = OcarinaForge.Import.Tests.CompoundFixture;

namespace OcarinaForge.Project.Tests;

/// <summary>
/// The made-up dump and project of <see cref="GoldenExportTests"/>: something for every step of an export. Nothing in
/// it is the game's. No value is worked out with a sine or the like, whose last digit differs between systems.
/// <para>
/// Not in it, so a change of these is not noticed: the rooms a new map made from a dungeon loses
/// (<c>NewMapExport.DropRooms</c>); placement groups a prefab brings, and water that moves with them; an older script
/// made again before it is copied (<c>Blocks.Refresh</c>, <c>Cutscenes.Refresh</c>); a mesh of the author's that is
/// exported (here it is only left out); an own <c>mod.json</c> for an older Longshot; a map's child and adult together;
/// and the warnings of each part that nothing here gives.
/// </para>
/// </summary>
static class GoldenExportFixture
{
    public const string Forest = "Banc/KokiriForest/KokiriForest_Child_Static.bcett.byml",
        ForestDynamic = "Banc/KokiriForest/KokiriForest_Child_Dynamic.bcett.byml", Home = "Banc/Home/Home_Child_Static.bcett.byml";
    public const string ForestCollision = "Phive/StaticCompoundBody/KokiriForest/KokiriForest_Child.Nin_Ounce_NVN2.bphsc";
    public const string ModId = "local/golden", Prefab = "Shed", Pond = "Pond", Prop = "GardenTable", Loose = "UnplacedTable";
    /// <summary>
    /// Four of the game's characters or things: one whose files another actor's pack has too, that other, one on its own,
    /// and one with no pack.
    /// </summary>
    const string Npc = "Npc_Test_Child", Twin = "Npc_Test_Twin", Solo = "Npc_Test_Solo", Tree = "Obj_Tree";
    const string Pot = "Obj_Pot_A_01", Enemy = "Enemy_Test", Lamp = "Obj_Lamp", Post = "Obj_Post", Water = "Obj_WaterPlane", AiTree = "AI/Test.event.root.ainb",
        SoloTree = "AI/Solo.event.root.ainb", Skin = "Mt_Skin_Npc_Test_Alb";
    /// <summary>Two cutscenes of the game's: the author has a camera file of their own for the first.</summary>
    const string Taken = "Dm_Test_0010", Changed = "Dm_Test_0020";
    const string Talk = "Test_Talk", FlagList = "GameData/GameDataList.Product.110.byml", Table = "RSDB/TestTable.Product.111.rstbl.byml", Settings = "RSDB/TestSettings.byml";
    const string Stream = "BGM_Field";

    // ---- the dump ----

    public static string Dump(string root)
    {
        string dump = SyntheticDump.Write(root);
        void Game(string path, byte[] data) => Put(Path.Combine(dump, "romfs", path), data);
        void Pack(string actor, params (string Path, byte[] Data)[] files) =>
            Game($"Pack/Actor/{actor}.pack.zs", SarcArchive.Pack(files.ToDictionary(file => file.Path, file => file.Data)));

        Maps(Game);
        Actors(Game, Pack);
        Tables(Game);
        Words(Game);
        float[] values = [0.1f, 1000, 16 / 9f, 0.7f, 0, 2, 8, 0, 0, 0, 0];
        foreach (string name in new[] { Taken, Changed })
            Game($"CameraAnimation/{name}.camera.bfres.zs", SyntheticCamera.Write(new SyntheticCamera.Shot("C01-0", 120, true, values,
                [new(CameraChannel.Y, 16, [.. Enumerable.Range(0, 61).Select(i => new CurveKey(2 * i, 2 + i * 37 % 61 / 64f, (i * 23 % 31 - 15) / 256f))])])));
        byte[] stream = SyntheticSounds.Stream();
        Game(StreamFile.PathOf(Stream), stream);
        Game(SyntheticMusic.Common, ZstdFrames.Compress(SyntheticSounds.Archive((Stream, stream, 0))));
        Game(ForestCollision, Compound.File(new Compound.Actor(0xa1, [1f, 0, 0]), new Compound.Actor(0xa3, [3f, 0, 0])));
        // The home's collision has its pool, which the prefab of its water plane brings along.
        Game("Phive/StaticCompoundBody/Home/Home_Child.Nin_Ounce_NVN2.bphsc", Compound.WithWater(Compound.File(new Compound.Actor(0x502, [101f, 0, 100])),
            new WaterBox(0, [4, 3, 4], [0, 0, 0], [130, 0, 130], 0x1c, 0x507, 0)));
        Game("Phive/StaticCompoundBody/Market/Market_Child.Nin_Ounce_NVN2.bphsc", Compound.WithWater(Compound.File(new Compound.Actor(0x702, [1f, 0, 1]))));
        Game("Phive/VolumeStats/Home/Home_Child.bpvsts.zs", VolumeStatsFile.Create((-250, -250, -250), (2, 2, 2), (48, 6, 7), [5, 1, 2, 44]).Write());
        return dump;
    }

    static void Maps(Action<string, byte[]> game)
    {
        var walker = Placed(Tree, 0xa1, 1, 0, 0, new() { ["Count"] = 3, ["Name"] = "x" }, 0xa3);
        walker["MoveRadius"] = 4f;
        walker["Rails"] = new List<object?> { new Dictionary<string, object?> { ["Dst"] = new BymlU64(0xb1), ["Gyaml"] = "Reference", ["Name"] = "Reference" } };
        var shy = Placed(Tree, 0xa5, 5, 0, 0);
        shy["Presence"] = new Dictionary<string, object?> { ["FlagName"] = "Story", ["IsCheckLazy"] = false, ["IsNegation"] = false };
        var start = Placed("StartPos", 0xa6, 6, 0, 0);
        start["Name"] = "Forest";
        var gate = Placed("FieldAndDungeonEntranceEventRequestActor", 0xe1, 30, 0, 30,
            new() { ["NextBancParamNameChild"] = "Home_Child", ["NextStartPosName"] = "A" }, 0xe2);
        gate["Name"] = "Gate";
        var anchor = Placed("DestinationAnchor", 0xe2, 32, 0, 30);
        anchor["Name"] = "FieldDungeonEntranceGo";
        game(Forest, BymlWriter.Dump(new Dictionary<string, object?>
        {
            ["Actors"] = new List<object?> { walker, Placed(Tree, 0xa2, 2, 0, 0), Placed(Tree, 0xa3, 3, 0, 0), Placed(Tree, 0xa4, 4, 0, 0), shy, start, gate, anchor },
            ["Rails"] = new List<object?>
            {
                new Dictionary<string, object?>
                {
                    ["Gyaml"] = "Guide", ["Name"] = "Guide", ["Hash"] = new BymlU64(0xb1), ["IsClosed"] = false,
                    ["Points"] = new List<object?>
                    {
                        new Dictionary<string, object?> { ["Hash"] = new BymlU64(0xb2), ["Translate"] = new List<object?> { 0f, 0f, 0f } },
                        new Dictionary<string, object?> { ["Hash"] = new BymlU64(0xb3), ["Translate"] = new List<object?> { 4f, 0f, 0f } },
                    },
                },
            },
        }));
        game(ForestDynamic, BymlWriter.Dump(new Dictionary<string, object?>
        {
            ["Actors"] = new List<object?>
            {
                Placed(Pot, 0xc1, 8, 0, 0, new() { [DropContents.Actor] = "TBox_Rupee_Red" }),
                Placed(Pot, 0xc2, 9, 0, 0, new() { [DropContents.Actor] = "TBox_Rupee_Red" }),
            },
        }));

        // The home of the characters, and of what the prefab is made from. A new map is a copy of it.
        var lamp = Placed(Lamp, 0x501, 100, 0, 100, null, 0x504);
        lamp["Presence"] = new Dictionary<string, object?> { ["FlagName"] = "Home_IsLit", ["IsCheckLazy"] = false, ["IsNegation"] = false };
        var sleep = Placed("AnchorSleep", 0x504, 103, 0, 100);
        sleep["Name"] = "center";
        var spot = Placed("StartPos", 0x506, 101, 0, 101);
        spot["Name"] = "A";
        game(Home, BymlWriter.Dump(new Dictionary<string, object?>
        {
            ["Actors"] = new List<object?>
            {
                lamp, Placed("EventRequestActor", 0x503, 102, 0, 100, null, 0x501, 0x504), sleep, Placed(Post, 0x502, 101, 0, 100, new() { ["Height"] = 2 }), spot,
                Placed(Npc, 0xb01, 110, 0, 100), Placed(Twin, 0xb02, 112, 0, 100), Placed(Solo, 0xb03, 114, 0, 100),
                Placed(Water, 0x507, 130, 0, 130),
            },
            ["AiGroups"] = new List<object?>
            {
                new Dictionary<string, object?>
                {
                    ["Hash"] = new BymlU64(0x600), ["Logic"] = "Logic/Module/Common_Lamp/Common_Lamp_1a.logic.module.ain",
                    ["References"] = new ulong[] { 0x501, 0x503 }.Select(member => (object?)new Dictionary<string, object?>
                        { ["Id"] = $"m{member:x}", ["Path"] = $"m{member:x}", ["Reference"] = new BymlU64(member) }).ToList(),
                },
            },
            ["SimultaneousGroups"] = new List<object?> { new List<object?> { new BymlU64(0x501), new BymlU64(0x503) } },
            ["FilePath"] = "Work/Banc/Scene/Home/Home_Child.bcett.json",
        }));
        // What a blank new map is made from.
        var square = Placed("StartPos", 0x701, 0, 0, 5);
        square["Name"] = "A";
        game("Banc/Market/Market_Child_Static.bcett.byml", BymlWriter.Dump(new Dictionary<string, object?>
        {
            ["Actors"] = new List<object?> { Placed(Post, 0x702, 1, 0, 1), square }, ["FilePath"] = "Work/Banc/Scene/Market/Market_Child.bcett.json",
        }));
        foreach (string map in new[] { "KokiriForest", "Home", "Market" })
            game($"Banc/GameBancParam/{map}_Child.game__banc__GameBancParam.bgyml", BymlWriter.Dump(new Dictionary<string, object?>
                { ["Banc"] = new Dictionary<string, object?> { ["Main"] = $"Work/Banc/Scene/{map}/{map}_Child.bcett.json" } }));
        game("Banc/BancBasedResource/StartPos.byml", BymlWriter.Dump(new Dictionary<string, object?>
        {
            ["Home_Child"] = new Dictionary<string, object?> { ["A"] = Spot(101, 0, 101) },
            ["Market_Child"] = new Dictionary<string, object?> { ["A"] = Spot(0, 0, 5) },
            ["KokiriForest_Child"] = new Dictionary<string, object?> { [""] = Spot(6, 0, 0), ["Forest"] = Spot(6, 0, 0) },
        }));

        static Dictionary<string, object?> Spot(float x, float y, float z) => new()
        {
            ["Rot"] = new List<object?> { 0f, 0f, 0f },
            ["Trans"] = new List<object?> { x, y, z },
        };
    }

    static Dictionary<string, object?> Placed(string actor, ulong hash, float x, float y, float z, Dictionary<string, object?>? parameters = null,
        params ulong[] links)
    {
        var placement = new Dictionary<string, object?>
            { ["Gyaml"] = actor, ["Hash"] = new BymlU64(hash), ["Translate"] = new List<object?> { x, y, z } };
        if (parameters is not null) placement["Dynamic"] = parameters;
        if (links.Length > 0)
            placement["Links"] = links.Select(to => (object?)new Dictionary<string, object?>
                { ["Dst"] = new BymlU64(to), ["Gyaml"] = "Reference", ["Name"] = "Reference", ["Src"] = new BymlU64(hash) }).ToList();
        return placement;
    }

    static void Actors(Action<string, byte[]> game, Action<string, (string, byte[])[]> pack)
    {
        static string Component(string kind, string actor, string of = "engine") => $"Component/{kind}/{actor}.{of}__component__{kind}.bgyml";
        static byte[] Byml(Dictionary<string, object?> root) => BymlWriter.Dump(root);
        static (string, byte[]) Param(string actor, string? parent, params (string Key, string File)[] components)
        {
            var root = new Dictionary<string, object?>();
            if (parent is not null) root["$parent"] = $"Work/Actor/{parent}.engine__actor__ActorParam.gyml";
            root["Components"] = components.ToDictionary(item => item.Key, item => (object?)("?" + item.File));
            return ($"Actor/{actor}.engine__actor__ActorParam.bgyml", Byml(root));
        }

        // The characters: their models have a skeleton, and the game's own clips are beside them.
        const string talk = "Attention/ClientParam/" + Npc + "_Talk.game__attention__ClientParam", standard = "Attention/ClientParam/Std_Talk.game__attention__ClientParam";
        static Dictionary<string, object?> Check(uint type, string path = "") => new()
        {
            ["CheckType"] = new BymlU32(type),
            ["CheckGameData"] = new Dictionary<string, object?> { ["GameDataPath"] = path, ["IsReverseCondition"] = false },
        };
        (string, byte[])[] Character(string actor) =>
        [
            Param(actor, null, ("ModelInfoRef", Component("ModelInfo", actor)), ("AnimationRef", Component("AnimationParam", actor)),
                ("AttentionSenderRef", Component("AttentionSenderParam", actor, "game"))),
            (Component("ModelInfo", actor), Byml(new() { ["ModelProjectName"] = actor, ["FmdbName"] = actor })),
            (Component("AnimationParam", actor), Byml(new()
                { ["AnimationResources"] = new List<object?> { new Dictionary<string, object?> { ["ModelProjectName"] = actor + "_Animation", ["IsRetarget"] = false } } })),
        ];
        (string, byte[])[] npc =
        [
            .. Character(Npc),
            (Component("AttentionSenderParam", Npc, "game"), Byml(new() { ["ClientList"] = new List<object?> { $"Work/{talk}.gyml", $"Work/{standard}.gyml" } })),
            (talk + ".bgyml", Byml(new()
            {
                ["$parent"] = $"Work/{standard}.gyml", ["CheckList"] = new List<object?> { Check(1), Check(AttentionFlags.GameDataCheck, "Home_Npc_Test_AttentionFlag") },
            })),
            (AiTree, SyntheticAinb.Write()),
        ];
        pack(Npc, npc);
        pack(Twin, [Param(Twin, Npc), .. npc]);
        pack(Solo, [.. Character(Solo), (SoloTree, SyntheticAinb.Write())]);
        game("Pack/ResidentCommon.pack", SarcArchive.Pack(new Dictionary<string, byte[]>
            { [standard + ".bgyml"] = Byml(new() { ["CheckList"] = new List<object?> { Check(1) } }) }));
        foreach (string actor in new[] { Npc, Solo })
        {
            game($"Model/{actor}.{actor}.bfres", Rigged(actor, "Root", "Arm L"));
            game($"Model/{actor}.anim.bfres", Clip("Walk", "Root"));
            game($"Model/{actor}_Animation.anim.bfres", Clip("Idle", "Root"));
        }
        game($"Tex/{Skin}.bntx", BntxReader.WriteLinear(Skin, 8, 8, 0x2006, new byte[64]));

        // An enemy whose life a block changes.
        const string life = "Life/LifeParameters/" + Enemy + ".game__life__LifeParameters";
        pack(Enemy,
        [
            Param(Enemy, null, ("LifeRef", Component("LifeParam", Enemy, "game"))),
            (Component("LifeParam", Enemy, "game"), Byml(new() { ["LifeParameters"] = $"Work/{life}.gyml", ["InitInvincibilityType"] = new BymlU32(3069107721u) })),
            (life + ".bgyml", Byml(new() { ["MaxLife"] = 6 })),
        ]);

        // What only chests hold, and the pickup a copy of it is made from.
        const string bow = "Item_Range_Bow", arrow = "Obj_Arrow_Fire";
        static string Contents(string actor) => $"GameParameter/GameParameterTable/{actor}.engine__actor__GameParameterTable.bgyml";
        pack(arrow, [Param(arrow, null, (GroundPickups.TableRef, Contents("Item_Arrow_Fire"))), (Contents("Item_Arrow_Fire"), Byml([]))]);
        pack(bow, [Param(bow, null, (GroundPickups.TableRef, Contents(bow))), (Contents(bow), Byml([]))]);
        foreach (string actor in new[] { "Weapon_Range_Bow", "TBox_Rupee_Red", "Obj_Rupee_Red" }) pack(actor, [Param(actor, null)]);

        foreach (string actor in new[] { Lamp, Post, Pot, Water })
        {
            pack(actor, [Param(actor, null)]);
            game($"Model/{actor}.{actor}.bfres", SyntheticDump.TreeBytes());
        }
    }

    static void Tables(Action<string, byte[]> game)
    {
        static Dictionary<string, object?> Corner(float value) => new() { ["X"] = value, ["Y"] = value, ["Z"] = value };
        static Dictionary<string, object?> Row(string id, params (string Key, object? Value)[] fields) =>
            new(fields.Select(field => KeyValuePair.Create(field.Key, field.Value))) { ["__RowId"] = id };
        void Rows(string path, params Dictionary<string, object?>[] rows) => game(path, BymlWriter.Dump(rows.Cast<object?>().ToList()));
        static Dictionary<string, object?> Model(string actor) => Row(actor, ("ModelProjectName", actor), ("FmdbName", actor),
            ("AnimationResources", new List<object?> { new Dictionary<string, object?> { ["ModelProjectName"] = actor + "_Animation", ["IsRetarget"] = false } }));

        Rows("RSDB/ActorInfo.Product.111.rstbl.byml", Row(Lamp, ("ModelAabbMin", Corner(-2)), ("ModelAabbMax", Corner(2))),
            Row("Item_Range_Bow", ("ActorName", "Weapon_Range_Bow")), Model(Npc), Model(Solo));
        Rows("RSDB/PouchActorInfo.Product.111.rstbl.byml", Row("Obj_Arrow_Fire", ("ExpansionAvility", "MPMaxUP"), ("MPMax", 24), ("PouchTabCategory", "Item"), ("WeaponType", "Bow")),
            Row("Weapon_Range_Bow", ("PouchTabCategory", "Equipment"), ("WeaponType", "Bow")));
        Rows("RSDB/GameActorInfo.Product.111.rstbl.byml", Row(Enemy, ("MaxLife", 6)));
        Rows(Table, Row("One", ("Count", 3), ("Scale", 1.5f)), Row("Two", ("Count", 1), ("Scale", 2f)));
        game(Settings, BymlWriter.Dump(new Dictionary<string, object?> { ["Far"] = new BymlF64(2), ["Near"] = 1 }));
        Rows("RSDB/GameBancInfo.Product.111.rstbl.byml", new[] { "Home", "KokiriForest", "Market" }.Select(map => Row(map + "_Child",
            ("BancMain", $"Work/Banc/Scene/{map}/{map}_Child.bcett.json"))).ToArray());
        foreach (string table in new[] { "EventSetting", "GameAnalyzedEventInfo" })
            Rows($"RSDB/{table}.Product.110.rstbl.byml", Row(CutsceneEvents.Event));
        static object? Flag(string name) => new Dictionary<string, object?> { ["Hash"] = new BymlU32(Murmur3.Hash32(name)) };
        game(FlagList, BymlWriter.Dump(new Dictionary<string, object?>
        {
            ["Data"] = new Dictionary<string, object?> { ["Bool"] = new List<object?> { Flag("Story"), Flag("Home_IsLit") }, ["Int"] = new List<object?> { Flag("Count") } },
        }));
    }

    static void Words(Action<string, byte[]> game)
    {
        game("Mals/USen.Product.110.sarc", SarcArchive.Pack(new Dictionary<string, byte[]>
        {
            ["ActorMsg/Tree.msbt"] = SyntheticMsbt.Write([("Name", "A \"quiet\" tree"u8.ToArray()), ("Other", "Another tree"u8.ToArray())]),
            ["ActorMsg/Rock.msbt"] = SyntheticMsbt.Write([("Name", "A tall rock"u8.ToArray())]),
            ["LocationMsg/Location.msbt"] = SyntheticMsbt.Write([("KokiriForest", "Forest"u8.ToArray()), ("Home", "Home"u8.ToArray())]),
            ["Talk/Test.msbt"] = SyntheticMsbt.Write([("Hello", "Hello there"u8.ToArray())]),
            [CutsceneEvents.LineFile + ".msbt"] = SyntheticMsbt.Write([("Game", "x"u8.ToArray())]),
            [CutsceneEvents.NameFile + ".msbt"] = SyntheticMsbt.Write([(Npc + "_Name", "Somebody"u8.ToArray())]),
        }));
        game("Mals/EUde.Product.110.sarc", SarcArchive.Pack(new Dictionary<string, byte[]>
            { ["LocationMsg/Location.msbt"] = SyntheticMsbt.Write([("KokiriForest", "Wald"u8.ToArray())]) }));

        static ActionEvent Say(string name, int next) => new(name, next, 1, "EventTalk",
            [new("ASName", "Wave"), new("ChoiceNumber", 0), new("IsCloseDialog", false), new("IsWaitEnd", false), new("MessageId", "Talk/Test:Hello")]);
        game($"Event/EventFlow/{Talk}.bfevfl", SyntheticEventFlow.Write(new EventFile(Talk, [new Flowchart(Talk,
            [new FlowActor("GameDataActor", "", "", [GameFlow.SetFlag], [FlowPatching.FlagQuery], []), new FlowActor("Npc_EventStarter", "", "", ["EventTalk", GameFlow.TextBalloon], [], [])],
            [Say("Hi", 1), Say("Bye", -1)], [new("Talk", 0, [])])], [])));
        // The flow of the game's that a cutscene with lines is made from.
        game($"Event/EventFlow/{CutsceneEvents.Flow}.bfevfl", SyntheticEventFlow.Write(new EventFile(CutsceneEvents.Flow, [new Flowchart(CutsceneEvents.Flow,
            [new FlowActor("GameSystemActor", "", "", ["EventTalkWithSpeakerName"], [], [])],
            [new ActionEvent("Event5", -1, 0, "EventTalkWithSpeakerName", [new("IsWaitEnd", true), new("SpeakerActor", "Somebody"), new("MessageId", CutsceneEvents.LineFile + ":Game")])],
            [new("CheckRestrictedDoor", 0, [])])], [])));
    }

    /// <summary>
    /// The synthetic tree as a character's model: with its file's name in it, a texture whose name is as long as the
    /// game's are, and a skeleton, each bone under the one before it and a metre up.
    /// </summary>
    static byte[] Rigged(string actor, params string[] bones) => Rigged(actor, [Skin], bones);

    /// <param name="textures">The names of its colours and, where a second is given, of what it has for its bumps.</param>
    internal static byte[] Rigged(string actor, string[] textures, string[] bones)
    {
        byte[] tree = SyntheticDump.TreeBytes();
        var file = tree.Concat(new byte[(16 - tree.Length % 16) % 16]).ToList();
        int model = tree.AsSpan().IndexOf("FMDL"u8), texture = tree.AsSpan().IndexOf("Bark_Alb"u8) - 2, bumps = tree.AsSpan().IndexOf("Bark_Nrm"u8) - 2;
        int skeleton = file.Count, names = skeleton + 0x48, list = names + 8 + 16 * (bones.Length + 1);
        const int size = 88;
        file.AddRange(new byte[list + size * bones.Length - skeleton]);
        int Text(string text)
        {
            int at = file.Count;
            file.AddRange(BitConverter.GetBytes((ushort)text.Length));
            file.AddRange(Encoding.ASCII.GetBytes(text + (text.Length % 2 == 0 ? "\0\0" : "\0")));
            return at;
        }
        int own = Text($"{actor}.{actor}"), skin = Text(textures[0]), other = textures.Length > 1 ? Text(textures[1]) : bumps;
        int[] texts = [.. bones.Select(Text)];
        var data = file.ToArray();
        void U64(int at, int value) => BinaryPrimitives.WriteUInt64LittleEndian(data.AsSpan(at), (ulong)value);
        void F32(int at, float value) => BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(at), value);
        U64(0x20, own);
        for (int at = 0x28; at + 8 <= tree.Length; at += 4)
            if (BinaryPrimitives.ReadUInt64LittleEndian(data.AsSpan(at)) == (ulong)texture) U64(at, skin);
            else if (other != bumps && BinaryPrimitives.ReadUInt64LittleEndian(data.AsSpan(at)) == (ulong)bumps) U64(at, other);
        U64(model + 24, skeleton);
        "FSKL"u8.CopyTo(data.AsSpan(skeleton));
        U64(skeleton + 8, names);
        U64(skeleton + 16, list);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(names + 4), bones.Length);
        for (int i = 0; i < bones.Length; i++)
        {
            U64(names + 8 + (i + 1) * 16 + 8, texts[i]);
            int bone = list + size * i;
            BinaryPrimitives.WriteInt16LittleEndian(data.AsSpan(bone + 34), (short)(i - 1));
            BinaryPrimitives.WriteInt16LittleEndian(data.AsSpan(bone + 36), -1);
            BinaryPrimitives.WriteInt16LittleEndian(data.AsSpan(bone + 38), -1);
            for (int axis = 0; axis < 3; axis++) F32(bone + 48 + 4 * axis, 1);
            F32(bone + 72, 1);
            F32(bone + 80, i);
        }
        return data;
    }

    /// <summary>An animation file of one clip that moves one bone (ActorAnimationsTests' WalkOfRoot, under any name).</summary>
    static byte[] Clip(string name, string bone)
    {
        var data = new byte[0x400];
        void U64(int at, ulong value) => BinaryPrimitives.WriteUInt64LittleEndian(data.AsSpan(at), value);
        void U32(int at, uint value) => BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(at), value);
        void U16(int at, ushort value) => BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(at), value);
        void F32(int at, float value) => BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(at), value);
        ulong Text(int at, string text)
        {
            U16(at, (ushort)text.Length);
            Encoding.ASCII.GetBytes(text).CopyTo(data.AsSpan(at + 2));
            return (ulong)at;
        }
        "FRES    "u8.CopyTo(data);
        U16(0x0A, 10);
        U16(0x0C, 0xFEFF);
        ulong clip = Text(0x360, name);
        U64(0x58, 0x100);
        U64(0x60, 0x180);
        U32(0x184, 1);
        U64(0x1A0, clip);
        "FSKA"u8.CopyTo(data.AsSpan(0x100));
        U64(0x108, clip);
        U64(0x120, 0x340);
        U64(0x128, 0x200);
        U32(0x140, 10);
        U32(0x144, 1);
        U16(0x14C, 1);
        U64(0x200, Text(0x370, bone));
        U64(0x208, 0x280);
        data[0x200 + 46] = 1;
        U16(0x340, 0);
        U64(0x280, 0x300);
        U64(0x288, 0x320);
        U16(0x290, 1 << 4);
        U16(0x292, 2);
        U32(0x294, 0x10);
        F32(0x2A0, 1);
        F32(0x2A8, 10);
        F32(0x300, 0);
        F32(0x304, 10);
        F32(0x320, 0);
        F32(0x324, 10);
        F32(0x328, 10);
        return data;
    }

    // ---- the project ----

    /// <summary>A box, for the author's own prop.</summary>
    public const string Box = "v -1 0 -0.5\nv 1 0 -0.5\nv 1 1 -0.5\nv -1 1 -0.5\nv -1 0 0.5\nv 1 0 0.5\nv 1 1 0.5\nv -1 1 0.5\n"
        + "f 5 6 7 8\nf 2 1 4 3\nf 1 5 8 4\nf 6 2 3 7\nf 8 7 3 4\nf 1 2 6 5\n";

    /// <summary>A lamp with its post and its logic, and a pond.</summary>
    public static PrefabRecipe[] Recipes()
    {
        static PrefabPart Part(string actor, ulong hash, string layer) => new() { Actor = actor, Hash = PrefabRecipes.Text(hash), Bank = Home, Layer = layer, On = true };
        static PrefabRecipe Of(string name, List<PrefabPart> parts, List<PrefabGroup> groups) => new()
        {
            Name = name,
            Variants =
            [
                new PrefabVariant
                {
                    Age = "child", Map = "Banc/Home/Home_Child", Origin = new PrefabSource { Bank = Home, Hash = parts[0].Hash, Actor = parts[0].Actor },
                    Parts = parts, Groups = groups,
                },
            ],
        };
        return
        [
            Of(Prefab, [Part(Lamp, 0x501, "structure"), Part(Post, 0x502, "fixtures"), Part("EventRequestActor", 0x503, "gameplay"), Part("AnchorSleep", 0x504, "gameplay")],
                [new PrefabGroup { Bank = Home, Hash = PrefabRecipes.Text(0x600), Logic = "Common_Lamp", On = true }]),
            Of(Pond, [Part(Water, 0x507, "structure")], []),
        ];
    }

    /// <summary>
    /// The edits of the maps, as the editor makes them. In the forest: a tree moved, two deleted, one copied, one with a
    /// link, a rail and a condition, one whose condition is taken off, a pot given something else to drop, a character
    /// copied from its home, two props, and a few things no mod can hold. In the new map: a post moved, and its start point.
    /// </summary>
    public static string Edits(string newMap, string newName) => $$"""
        extends SceneTree

        func _init():
        	var path = "{{MapPaths.ForBanc(Forest).Actors}}"
        	var root = load(path).instantiate(PackedScene.GEN_EDIT_STATE_MAIN)
        	var first = find(root, "00000000000000a1")
        	var second = find(root, "00000000000000a2")
        	find(root, "00000000000000a3").free()
        	find(root, "00000000000000a4").free()
        	first.set_meta("ocarina_params", {"Count": 5, "Extra": 2.5})
        	var copy = first.duplicate()
        	copy.name = "TheCopy"
        	copy.set_meta("ocarina_presence", {"FlagName": "No_Such_Flag", "IsNegation": false})
        	put(root, first.get_parent(), copy)
        	copy.position = Vector3(1, 0, 12)
        	first.position = Vector3(1, 0, 9)
        	second.scale = Vector3(1, 2, 1)
        	second.set_meta("ocarina_params", {"On": true})
        	second.set_meta("ocarina_link", second.get_path_to(first))
        	second.set_meta("ocarina_presence", {"FlagName": "My_Flag", "IsNegation": true})
        	find(root, "00000000000000a5").set_meta("ocarina_presence", {})
        	find(root, "00000000000000c1").set_meta("ocarina_params", {"{{DropContents.Actor}}": "Item_Range_Bow"})
        	var home = load("{{MapPaths.ForBanc(Home).Actors}}").instantiate(PackedScene.GEN_EDIT_STATE_MAIN)
        	var visitor = load(find(home, "0000000000000b01").scene_file_path).instantiate(PackedScene.GEN_EDIT_STATE_INSTANCE)
        	visitor.name = "Visitor"
        	visitor.set_meta("ocarina_hash", "0000000000000b01")
        	put(root, first.get_parent(), visitor)
        	visitor.position = Vector3(3, 0, 5)
        	for uneven in [false, true]:
        		var table = load("res://props/{{Prop}}/{{Prop}}.tscn").instantiate(PackedScene.GEN_EDIT_STATE_INSTANCE)
        		table.name = "LongTable" if uneven else "Table"
        		table.set_meta("ocarina_new_hash", "40000000000000f2" if uneven else "40000000000000f1")
        		put(root, first.get_parent(), table)
        		table.position = Vector3(7, 0, 7)
        		table.scale = Vector3(2, 1, 1) if uneven else Vector3(1, 1, 1)
        	var rails = Node3D.new()
        	rails.name = "Rails"
        	put(root, root, rails)
        	var added = rail(root, rails, "Walk", [Vector3(1, 0, 0), Vector3(1, 0, 6)])
        	second.set_meta("ocarina_rail", second.get_path_to(added))
        	var moved = rail(root, rails, "Guide_b1", [Vector3(0, 0, 0), Vector3(8, 0, 0)])
        	moved.set_meta("ocarina_rail_hash", "00000000000000b1")
        	moved.set_meta("ocarina_rail_bank", "{{Forest}}")
        	var inside = Node3D.new()
        	inside.name = "Nest"
        	put(root, first, inside)
        	var loose = MeshInstance3D.new()
        	loose.name = "LooseMesh"
        	loose.mesh = BoxMesh.new()
        	put(root, first.get_parent(), loose)
        	named(root, "Start_Forest").position = Vector3(6, 0, 2)
        	var gate = named(root, "Exit_Gate")
        	var settings = gate.get_meta("ocarina_params")
        	settings["NextBancParamNameChild"] = "{{newName}}"
        	gate.set_meta("ocarina_params", settings)
        	save(root, path)

        	path = "{{MapPaths.ForBanc(newMap).Actors}}"
        	root = load(path).instantiate(PackedScene.GEN_EDIT_STATE_MAIN)
        	named(root, "{{Post}}_502").position = Vector3(120, 0, 100)
        	var start = named(root, "Start_A")
        	var arrive = start.duplicate()
        	arrive.name = "Start_Arrive"
        	put(root, start.get_parent(), arrive)
        	arrive.position = Vector3(105, 0, 105)
        	save(root, path)
        	print("edits done")
        	quit()

        func put(root, parent, node):
        	parent.add_child(node)
        	node.owner = root

        func save(root, path):
        	var scene = PackedScene.new()
        	scene.pack(root)
        	ResourceSaver.save(scene, path)

        func rail(root, parent, name, points):
        	var node = Path3D.new()
        	node.name = name
        	node.curve = Curve3D.new()
        	for point in points:
        		node.curve.add_point(point)
        	put(root, parent, node)
        	return node

        func find(node, hash):
        	if node.get_meta("ocarina_hash", "") == hash:
        		return node
        	for child in node.get_children():
        		var found = find(child, hash)
        		if found != null:
        			return found
        	return null

        func named(node, name):
        	if String(node.name) == name:
        		return node
        	for child in node.get_children():
        		var found = named(child, name)
        		if found != null:
        			return found
        	return null
        """;

    /// <summary>Everything a project holds besides its maps.</summary>
    /// <param name="newMap">The new map's name.</param>
    public static void Project(string project, DumpFolder dump, string newMap, string builder)
    {
        string mod = ModOverlay.Path(project);
        void Mod(string path, byte[] data) => Put(Path.Combine(mod, path), data);
        void Text(string path, string text) => Mod(path, Encoding.UTF8.GetBytes(text));
        ModOverlay.Create(project);

        // Files of the author's own: patches, one Longshot refuses among them, scripts, music, a file for the mod as it is.
        Text("patches/count.json", $$"""{"target":"{{Table}}","rows":[{"op":"set","key":"Two","path":"Count","value":7}]}""" + "\n");
        Text("patches/broken.json", "{");
        Text("notes/credits.txt", "Made up for a test.\n");
        Text("src/main.ts", "import log from \"longshot/log\";\n\nlog.info(\"golden\");\n");
        Mod($"music/{Stream}.wav", SyntheticMusic.Wav(StreamFile.Rate, 24000, 330, 550));
        Text("music/BGM_None.ogg", "OggS made up");
        // Two the export would write too: theirs stay, and what the export would have put there is left out.
        Text($"romfs/{GameCutscenes.CameraPath(Taken)}", "a camera file of the author's");
        Text($"romfs/Pack/Actor/{Solo}.pack.zs/{SoloTree}", "a behaviour tree of the author's");

        // Game files edited: values, a new row, and a value no patch can say.
        string table = DataEdits.Create(dump, mod, Table);
        var edited = JsonNode.Parse(File.ReadAllText(table))!;
        edited["data"]!.AsArray()[0]!["Count"] = 5;
        edited["data"]!.AsArray().Add(JsonNode.Parse("""{ "__RowId": "Three", "Count": 2, "Scale": 3 }"""));
        File.WriteAllText(table, edited.ToJsonString());
        string settings = DataEdits.Create(dump, mod, Settings);
        Edit(settings, "\"Far\": 2.0", "\"Far\": \"Infinity\"");
        Edit(settings, "\"Near\": 1", "\"Near\": 4");

        ProjectFlags.Put(project, new ProjectFlag("My_Flag"));
        ProjectFlags.Put(project, new ProjectFlag("My_Count", Number: true));
        ProjectFlags.Put(project, new ProjectFlag("Story"));
        TextEdits.Put(project, new OwnText("LocationMsg/Location", "KokiriForest", "Golden Woods", new Dictionary<string, string> { ["de_DE"] = "Goldwald" }));
        TextEdits.Put(project, new OwnText("LocationMsg/Location", "Nowhere", "Lost"));
        Conversations.Put(project, Talk, "Bye", [new ConversationChange("So long.", new FlagValue("My_Flag", false), [new("My_Flag")], ConversationThen.Instead)]);
        foreach (var (actor, tree) in new[] { (Npc, AiTree), (Solo, SoloTree) })
            CharacterEdits.Put(project, actor, tree, new TreeChange(0, "param", "Count", "9"), remove: false);

        Cutscenes.Save(project,
        [
            new Cutscene("The visitor waits", "KokiriForest_Child", true, true,
            [
                new CutShot(1, new(new CutPoint(0, 3, 8), new CutPoint(0, 1, 0), 40), null, "even", 0, [new CutLine(Npc, "One", 0.25, 0.5)]),
                new CutShot(1, new(new CutPoint(-5, 3, 8), new CutPoint(0, 1, 0), 40), null, "even", 0, [new CutLine("The King", "Two", 0.5, 0.25)]),
            ]),
        ]);
        Blocks.Save(project, [new BlockRow(new BlockTrigger("flag", "My_Flag"), new ValueCondition("gt", "0"), [], [Blocks.Log("The flag is set.")]),
            new BlockRow(new BlockTrigger("map", ""), new ValueCondition("any", "0"), [], [new BlockAction("actor", "shown", Enemy, "", "off")])],
            [], [new ActorTuning(Enemy, "max-health", "set", "12"), new ActorTuning("Enemy_Nobody", "max-health", "set", "12")]);
        foreach (string name in new[] { Taken, Changed })
            GameCutscenes.WriteChanges(project, name, new Changes { [("C01-0", CameraChannel.Y)] = new([new(80, 7, 0, 0)], [40]) });

        // The looks: pictures on a thing with no pack, one of them for a texture it lacks, and on the character whose
        // files the other's pack has; another model of the game's; a mesh of the author's. The clips: one that plays once, one that loops, and one the game never plays.
        string picture = Path.Combine(project, "picture.png");
        File.WriteAllBytes(picture, PngImage.Plain(40, 80, 120));
        string bark = ActorLooks.Textures(ModelLocator.Find(dump, Tree, [])!.Model)[0];
        ActorLooks.SetSkin(project, Tree, bark, picture);
        ActorLooks.SetSkin(project, Tree, "No_Such_Alb", picture);
        ActorLooks.SetSkin(project, Npc, Skin, picture);
        ActorLooks.SetModel(project, Post, Lamp);
        string mesh = Path.Combine(project, "mesh.obj");
        File.WriteAllText(mesh, Box);
        ActorMeshes.Set(project, Pot, mesh);
        foreach (string actor in new[] { Npc, Solo })
            Put(Path.Combine(project, "animations", actor + ".tres"), Encoding.UTF8.GetBytes(Clips));
        ModScripts.SetProgram(project, builder);

        // Changed lines of the game's in the project's text file, one with a tag and one with a tag too long for a patch,
        // and a model changed in its own scene.
        string lines = ProjectPaths.Disk(project, "res://locale/en_US.po");
        Edit(lines, "msgstr \"Another tree\"", "msgstr \"{0:3:0000}Another golden tree\"");
        Edit(lines, "msgstr \"A tall rock\"", "msgstr \"{3:0:" + new string('0', 520) + "}Tall\"");
        File.AppendAllText(ProjectPaths.Disk(project, ProjectPaths.ModelScene(Pot)), "\n[node name=\"Lid\" type=\"Node3D\" parent=\".\"]\n");
        // The new map is a place of its own, and is to be shared.
        var request = ManifestStore.LoadRequest(project);
        request.ShareNewMaps = true;
        ManifestStore.SaveRequest(project, request);
    }

    /// <summary>Manifests of the author's own, for a current Longshot and for an older one.</summary>
    public static readonly (string File, string Text)[] OwnManifests =
    [
        (LongshotManifest.Toml, $"id = \"{ModId}\"\nname = \"Mine\"\nversion = \"1.0.0\"\napi = \"0.1\"\nruntime = \"js\"\nentry = \"src/main.ts\"\npermissions = [\"state.read\"]\n"),
        (LongshotManifest.Json, $$"""{ "id": "{{ModId}}", "name": "Mine", "version": "1.0.0" }""" + "\n"),
    ];
    public const string OwnContent = "import { sound } from \"longshot/content\";\n\nsound({ replace: \"BGM_Field\", file: \"music/BGM_Field.wav\" });\n";

    const string Clips = """
        [gd_resource type="AnimationLibrary" format=3]

        [sub_resource type="Animation" id="walk"]
        length = 0.5
        tracks/0/type = "position_3d"
        tracks/0/imported = false
        tracks/0/enabled = true
        tracks/0/path = NodePath("Skeleton:Root")
        tracks/0/interp = 1
        tracks/0/loop_wrap = true
        tracks/0/keys = PackedFloat32Array(0, 1, 0, 0, 0, 0.5, 1, 0, 0, 1)
        tracks/1/type = "value"
        tracks/1/imported = false
        tracks/1/enabled = true
        tracks/1/path = NodePath(".:visible")
        tracks/1/interp = 1
        tracks/1/loop_wrap = true
        tracks/1/keys = {
        "times": PackedFloat32Array(0),
        "transitions": PackedFloat32Array(1),
        "update": 1,
        "values": [true]
        }

        [sub_resource type="Animation" id="idle"]
        length = 1.0
        loop_mode = 1
        tracks/0/type = "position_3d"
        tracks/0/imported = false
        tracks/0/enabled = true
        tracks/0/path = NodePath("Skeleton:Root")
        tracks/0/interp = 1
        tracks/0/loop_wrap = true
        tracks/0/keys = PackedFloat32Array(0, 1, 0, 0, 0, 1, 1, 0, 1, 0)

        [sub_resource type="Animation" id="dance"]
        length = 1.0

        [resource]
        _data = {
        &"Dance": SubResource("dance"),
        &"Idle": SubResource("idle"),
        &"Walk": SubResource("walk")
        }

        """;

    /// <summary>
    /// A stand-in for Longshot's builder, whose <c>mod anim</c> makes the game's animation file of a glTF: it keeps the
    /// glTF beside itself as <c>given-*.glb</c> and hands out a made-up file with a clip of the name asked for.
    /// </summary>
    public static string Builder(string folder)
    {
        Directory.CreateDirectory(folder);
        File.WriteAllBytes(Path.Combine(folder, "clips.bin"), Clip("Walk", "Root"));
        File.WriteAllBytes(Path.Combine(folder, "loop.bin"), Clip("Idle", "Root"));
        string program = Path.Combine(folder, OperatingSystem.IsWindows() ? "longshot-builder.cmd" : "longshot-builder");
        // (mod anim <name>.glb --out <file> --fps 60 [--loop]; Forge looks for the words "mod anim" in the program)
        File.WriteAllText(program, OperatingSystem.IsWindows()
            ? "@echo off\r\nrem mod anim\r\necho %~1 %~2 %~nx3 %~4 %~nx5 %~6 %~7 %~8>>\"%~dp0given.txt\"\r\n"
                + "copy /y /b \"%~3\" \"%~dp0given-%~nx3\" >nul\r\ncopy /y /b \"%~dp0%~n3.bin\" \"%~5\" >nul\r\n"
            : "#!/bin/sh\n# mod anim\nhere=$(dirname \"$0\")\nname=$(basename \"$3\" .glb)\n"
                + "echo \"$1 $2 $name.glb $4 $(basename \"$5\") $6 $7 $8\" >>\"$here/given.txt\"\ncp \"$3\" \"$here/given-$name.glb\"\ncp \"$here/$name.bin\" \"$5\"\n");
        if (!OperatingSystem.IsWindows())
            File.SetUnixFileMode(program, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        return program;
    }

    static void Edit(string file, string was, string now)
    {
        string text = File.ReadAllText(file);
        if (!text.Contains(was, StringComparison.Ordinal)) throw new InvalidOperationException($"{file} has no \"{was}\".");
        File.WriteAllText(file, text.Replace(was, now));
    }

    static void Put(string file, byte[] data)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllBytes(file, data);
    }
}
