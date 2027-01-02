using OcarinaForge.Import;
using Xunit;
using static OcarinaForge.Import.Tests.CompoundFixture;

namespace OcarinaForge.Import.Tests;

public sealed class NewMapLayerTests : IDisposable
{
    const string Static = "Banc/Town/Town_Child_Static.bcett.byml.zs";
    const string Dynamic = "Banc/Town/Town_Child_Dynamic.bcett.byml.zs";
    const string Param = "Banc/GameBancParam/Town_Child.game__banc__GameBancParam.bgyml";
    const string Tile = "Phive/StaticCompoundBody/Town/Town_Child_X0_Z0.Nin_Ounce_NVN2.bphsc.zs";
    const string Volume = "Phive/VolumeStats/Town/Town_Child_X0_Z0.bpvsts.zs";
    const string Plants = "Foliage/Placement/Scene/Town/Town_Child.LowTree.flnt.zs";
    const string Box = "Game/VolumeStatsAABB/Town_Child.game__VolumeStatsAABB.bgyml";
    const string NewName = "Zz01_Square_Child";

    [Fact]
    public void KeepsWhatItUnpacksWhileAskedToAndGivesEachReaderItsOwn()
    {
        const string file = "Game/Kept.bin";
        Write(file, [1, 2, 3]);
        var dump = DumpFolder.Open(_dump).WithNewMaps([new NewMapSource(NewName, "Town_Child", Blank: false)]);
        byte[] made = dump.Read($"Banc/Town/{NewName}_Static.bcett.byml.zs");
        using (dump.KeepReads())
        {
            dump.Read(file)[0] = 9;
            Write(file, [7, 8, 9]);
            Assert.Equal([1, 2, 3], dump.Read(file));
            for (int time = 0; time < 2; time++) Assert.Equal(made, dump.Read($"Banc/Town/{NewName}_Static.bcett.byml.zs"));
            Assert.Throws<ImportException>(() => dump.Read("Game/Missing.bin"));
        }
        Assert.Equal([7, 8, 9], dump.Read(file));
    }

    readonly string _root = Path.Combine(Path.GetTempPath(), "forge-newmap-" + Guid.NewGuid().ToString("N"));
    readonly string _dump;

    public NewMapLayerTests()
    {
        _dump = SyntheticDump.Write(_root);
        Write("RSDB/GameBancInfo.Product.111.rstbl.byml.zs", ZstdFrames.Compress(BymlWriter.Dump(new List<object?>
        {
            Row("Town_Child"), Row("Town_Child_Alternative"),
        })));
        Write(Static, ZstdFrames.Compress(BymlWriter.Dump(new Dictionary<string, object?>
        {
            ["Actors"] = new List<object?>
            {
                Actor(0x11, "StartPos"),
                Actor(0x12, "Land_Wall_A_01", links: [0x11]),
                Actor(0x13, "BGM_Town", links: [0x11, 0x12]),
                Actor(0x14, "Npc_Guard"),
                Exit(0x15, links: [0x16, 0x14]),
                // What fires the exit: where the player walks to on leaving, the next map's loading, its trigger.
                Actor(0x16, "DestinationAnchor"),
                Actor(0x17, "ChangeBancBeforehandAnchor", links: [0x15]),
                Actor(0x18, "Area"),
                // An area in a group with something else: not the exit's alone, so it goes.
                Actor(0x19, "Area"),
            },
            ["AiGroups"] = new List<object?>
            {
                new Dictionary<string, object?> { ["Hash"] = new BymlU64(0x99) },
                Group(0x9a, 0x18, 0x15),
                Group(0x9b, 0x19, 0x15, 0x14),
            },
            ["Rails"] = new List<object?> { new Dictionary<string, object?> { ["Hash"] = new BymlU64(0x98) } },
            ["SimultaneousGroups"] = new List<object?>
            {
                new List<object?> { new BymlU64(0x11), new BymlU64(0x12) },
                new List<object?> { new BymlU64(0x14) },
            },
            ["FilePath"] = "Work/Banc/Scene/Town/Town_Child.bcett.json",
        })));
        Write(Dynamic, ZstdFrames.Compress(BymlWriter.Dump(new Dictionary<string, object?>
        {
            ["Actors"] = new List<object?> { Actor(0x21, "Obj_Pot") },
            ["FilePath"] = "Work/Banc/Scene/Town/Town_Child.bcett.json",
        })));
        Write(Param, BymlWriter.Dump(new Dictionary<string, object?>
        {
            ["Banc"] = new Dictionary<string, object?> { ["Main"] = "Work/Banc/Scene/Town/Town_Child.bcett.json" },
            ["Other"] = "Work/Banc/Scene/Town/Town_Child_Alternative.bcett.json",
            ["HeightMapParam"] = new Dictionary<string, object?> { ["FtxbName"] = "Town_Child" },
            ["VolumeStatsMode"] = 1277310799u,
            ["EnvSetName"] = "Master_Field",
        }));
        Write(Volume, ZstdFrames.Compress([6]));
        Write(Plants, ZstdFrames.Compress([7]));
        Write(Box, [8]);
        Write(Tile, ZstdFrames.Compress(File(new Actor(0x12, [0f, 0, 0]), new Actor(0x15, [30f, 2, -4]),
            new Actor(0x21, [5f, 0, 5]))));
        Write("PreComputedCulling/Town_Child/Boxes.bbox.zs", ZstdFrames.Compress([1, 2, 3]));
        Write("Banc/Town/Town_Child_Alternative_Static.bcett.byml.zs", ZstdFrames.Compress([4]));
        Write("Logic/Module/Town_Child_Prefab/Town_Child_Prefab_1.logic.module.ain", [5]);
    }

    public void Dispose() => Directory.Delete(_root, true);

    [Fact]
    public void ServesACopyUnderItsOwnName()
    {
        var dump = DumpFolder.Open(_dump).WithNewMaps([new NewMapSource(NewName, "Town_Child", Blank: false)]);
        string newStatic = Static.Replace("Town_Child", NewName);

        Assert.True(dump.Exists(newStatic));
        Assert.Equal(NewName, dump.NewMapOf(newStatic)?.Name);
        Assert.Null(dump.NewMapOf(Static));
        var root = (Dictionary<string, object?>)dump.ReadByml(newStatic)!;
        Assert.Equal($"Work/Banc/Scene/Town/{NewName}.bcett.json", root["FilePath"]);
        Assert.Equal(9, ((List<object?>)root["Actors"]!).Count);
        var param = (Dictionary<string, object?>)dump.ReadByml(Param.Replace("Town_Child", NewName))!;
        Assert.Equal($"Work/Banc/Scene/Town/{NewName}.bcett.json", ((Dictionary<string, object?>)param["Banc"]!)["Main"]);
        // A path to another map is not the map's own.
        Assert.Equal("Work/Banc/Scene/Town/Town_Child_Alternative.bcett.json", param["Other"]);
        // A file served unchanged is the game's, byte for byte, and one that is changed is packed as the game's is.
        string tile = Tile.Replace("Town_Child", NewName);
        Assert.Equal(System.IO.File.ReadAllBytes(Path.Combine(_dump, "romfs", Tile)), dump.Stored(tile));
        Assert.True(ZstdFrames.IsZstd(dump.Stored(newStatic)));
        Assert.Equal(dump.Read(newStatic), ZstdFrames.Decompress(dump.Stored(newStatic), null));
        // The game's own files are as they were.
        Assert.Equal("Work/Banc/Scene/Town/Town_Child.bcett.json",
            ((Dictionary<string, object?>)DumpFolder.Open(_dump).ReadByml(Static)!)["FilePath"]);

        Assert.Equal([tile], dump.Files("Phive/StaticCompoundBody/Town", "*.bphsc*")
            .Where(path => path.Contains(NewName)).ToArray());
        Assert.Contains(newStatic, dump.Files("Banc/Town", "*.bcett.byml*"));
        Assert.Equal(["PreComputedCulling/Zz01_Square_Child/Boxes.bbox.zs"],
            dump.Files($"PreComputedCulling/{NewName}", "*").ToArray());
        Assert.Equal(
        [
            Param.Replace("Town_Child", NewName), Dynamic.Replace("Town_Child", NewName), newStatic,
            Plants.Replace("Town_Child", NewName),
            Box.Replace("Town_Child", NewName),
            "Phive/StaticCompoundBody/Town/Zz01_Square_Child_X0_Z0.Nin_Ounce_NVN2.bphsc.zs",
            Volume.Replace("Town_Child", NewName),
            "PreComputedCulling/Zz01_Square_Child/Boxes.bbox.zs",
        ], dump.NewMapFiles(dump.NewMaps[0]).ToArray());
        // A copy keeps its source's ground height and volume stats.
        Assert.True(param.ContainsKey("HeightMapParam"));
        Assert.True(param.ContainsKey("VolumeStatsMode"));
        // Another map whose name starts with the source's, and logic modules, are not the new map's.
        Assert.False(dump.Exists("Banc/Town/Zz01_Square_Child_Alternative_Static.bcett.byml.zs"));
        Assert.False(dump.Exists("Logic/Module/Zz01_Square_Child_Prefab/Zz01_Square_Child_Prefab_1.logic.module.ain"));
    }

    /// <summary>
    /// A dungeon has its area's name, so the game's folders of that name hold the copy's files too. Renamed with them, the
    /// copy had no placements and no floor: Link fell for ever behind a black screen (seen on 2027-01-01).
    /// </summary>
    [Fact]
    public void ACopyOfAMapNamedForItsAreaStaysInTheAreasFolders()
    {
        const string cave = "Cave", own = "Zz02_Hollow";
        byte[] bank = ZstdFrames.Compress(BymlWriter.Dump(new Dictionary<string, object?>
        {
            ["Actors"] = new List<object?> { Actor(0x31, "StartPos") }, ["FilePath"] = "Work/Banc/Scene/Cave/Cave.bcett.json",
        }));
        const string param = "Banc/GameBancParam/Cave.game__banc__GameBancParam.bgyml";
        Write(param, BymlWriter.Dump(new Dictionary<string, object?>
        {
            ["Banc"] = new Dictionary<string, object?> { ["Main"] = "Work/Banc/Scene/Cave/Cave.bcett.json" },
            ["FoliageScene"] = "Work/Foliage/ResFoliageScene/Cave.game__foliage__ResFoliageScene.gyml",
            ["TerrainSceneName"] = "Cave_01",
        }));
        // Each file of the map, and its copy's.
        (string Game, string Copy)[] files =
        [
            ("Bake/Light/Cave.bklight.zs", "Bake/Light/Zz02_Hollow.bklight.zs"),
            ("Bake/Probe/Scene/Cave/X0_Y0_Z0_0.bkprb.zs", "Bake/Probe/Scene/Zz02_Hollow/X0_Y0_Z0_0.bkprb.zs"),
            ("Bake/Scene/Cave_G_0_0.bkres.zs", "Bake/Scene/Zz02_Hollow_G_0_0.bkres.zs"),
            ("Banc/Cave/Cave_Dynamic.bcett.byml.zs", "Banc/Cave/Zz02_Hollow_Dynamic.bcett.byml.zs"),
            ("Banc/Cave/Cave_Static.bcett.byml.zs", "Banc/Cave/Zz02_Hollow_Static.bcett.byml.zs"),
            (param, "Banc/GameBancParam/Zz02_Hollow.game__banc__GameBancParam.bgyml"),
            // (the second name is the plant scene the parameter file names, which the copy keeps)
            ("Foliage/Placement/Scene/Cave/Cave.Cave.Moss.flnt.zs", "Foliage/Placement/Scene/Cave/Zz02_Hollow.Cave.Moss.flnt.zs"),
            ("Phive/NavMesh/Cave.Nin_Ounce_NVN2.bphnm.zs", "Phive/NavMesh/Zz02_Hollow.Nin_Ounce_NVN2.bphnm.zs"),
            ("Phive/StaticCompoundBody/Cave/Cave_X0_Z0.Nin_Ounce_NVN2.bphsc.zs",
                "Phive/StaticCompoundBody/Cave/Zz02_Hollow_X0_Z0.Nin_Ounce_NVN2.bphsc.zs"),
            ("Phive/VolumeStats/Cave/Cave.bpvsts.zs", "Phive/VolumeStats/Cave/Zz02_Hollow.bpvsts.zs"),
            ("PreComputedCulling/Cave/Boxes.bbox.zs", "PreComputedCulling/Zz02_Hollow/Boxes.bbox.zs"),
            ("Tex/RBake_Scene_Cave_G_0_0_d0_t0.bntx.zs", "Tex/RBake_Scene_Zz02_Hollow_G_0_0_d0_t0.bntx.zs"),
        ];
        // What is called for the dungeon and found by its own name, the ground its parameter file names, and another map's.
        string[] others =
        [
            "Banc/Cave/CaveDepths_Static.bcett.byml.zs", "Event/EventFlow/Goto_Cave.bfevfl.zs", "Foliage/Placement/Scene/Dream/GhoulStage.Cave.Moss.flnt.zs",
            "Model/Obj_Cave_Door_A_01.Obj_Cave_Door_A_01.bfres.zs", "Pack/Actor/Obj_Cave_Door_A_01.pack.zs", "Phive/NavMesh/InsideCave.Nin_Ounce_NVN2.bphnm.zs",
            "Sound/Resource/Stream/BGM_Cave.bwav", "TerrainArc/Cave_01/0100000000.hght", "TerrainArc/Cave/0100000000.hght", "Tex/Land_Cave_Wall_A_Alb.bntx.zs",
        ];
        foreach (var (game, _) in files.Where(file => file.Game != param)) Write(game, game.Contains("bcett") ? bank : ZstdFrames.Compress([1]));
        foreach (string other in others) Write(other, other.Contains("bcett") ? bank : [2]);
        var dump = DumpFolder.Open(_dump).WithNewMaps([new NewMapSource(own, cave, Blank: false)]);

        Assert.Equal(files.Select(file => file.Copy).Order(StringComparer.Ordinal), dump.NewMapFiles(dump.NewMaps[0]).Order(StringComparer.Ordinal));
        Assert.Equal(["Banc/Cave/Zz02_Hollow_Dynamic.bcett.byml.zs", "Banc/Cave/Zz02_Hollow_Static.bcett.byml.zs"],
            dump.NewMapBanks(dump.NewMaps[0]).Order(StringComparer.Ordinal));
        foreach (var (game, copy) in files)
        {
            Assert.Equal(game, dump.NewMapSourceOf(copy)?.Source);
            string folder = copy[..copy.LastIndexOf('/')];
            Assert.Equal([copy], dump.Files(folder, "*").Where(path => path == copy));
        }
        // The folder its own parameter file names is where they are.
        var copied = (Dictionary<string, object?>)dump.ReadByml("Banc/GameBancParam/Zz02_Hollow.game__banc__GameBancParam.bgyml")!;
        Assert.Equal("Work/Banc/Scene/Cave/Zz02_Hollow.bcett.json", ((Dictionary<string, object?>)copied["Banc"]!)["Main"]);
        Assert.Equal("Cave_01", copied["TerrainSceneName"]);
        Assert.False(dump.Exists("Banc/Zz02_Hollow/Zz02_Hollow_Static.bcett.byml.zs"));
        Assert.Empty(dump.Files("Banc/Zz02_Hollow", "*"));
        foreach (string other in others) Assert.False(dump.Exists(other.Replace(cave, own)));
    }

    [Fact]
    public void ANewMapInADungeonHasAFieldEntryOfItsOwnAndNoRooms()
    {
        const string Well = "BottomOfTheWell";
        Write(NewMapSource.DungeonFile(Well), BymlWriter.Dump(new Dictionary<string, object?>
        {
            ["TargetGameData"] = new BymlU32(996379930),
            ["RoomParam"] = new List<object?>
            {
                new Dictionary<string, object?> { ["Label"] = "Room00", ["IsBossRoom"] = false },
                new Dictionary<string, object?> { ["Label"] = "Room01", ["EnvParamFile"] = "Work/Dark.gyml" },
            },
        }));
        // A piece of a dungeon room, whose room the game would wait for the player to enter.
        var pot = Actor(0x21, "Obj_Pot");
        pot["Dynamic"] = new Dictionary<string, object?> { ["DefaultDungeonRoomIndex"] = 4 };
        var pit = Actor(0x22, "Obj_Pit");
        pit["Dynamic"] = new Dictionary<string, object?> { ["DefaultDungeonRoomIndex"] = 1, ["Depth"] = 3 };
        Write(Dynamic, ZstdFrames.Compress(BymlWriter.Dump(new Dictionary<string, object?>
        {
            ["Actors"] = new List<object?> { pot, pit },
            ["FilePath"] = "Work/Banc/Scene/Town/Town_Child.bcett.json",
        })));
        string param = Param.Replace("Town_Child", NewName), entry = NewMapSource.DungeonFile(NewName);
        foreach (bool blank in new[] { false, true })
        {
            var dump = DumpFolder.Open(_dump).WithNewMaps([new NewMapSource(NewName, "Town_Child", blank, Well)]);

            var root = (Dictionary<string, object?>)dump.ReadByml(param)!;
            Assert.Equal($"Work/Scene/Component/DungeonParam/{NewName}.game__scene__DungeonParam.gyml", root["DungeonParam"]);
            Assert.Equal("Master_Field", root["EnvSetName"]);
            Assert.Equal(blank, !root.ContainsKey("HeightMapParam"));
            Assert.False(((Dictionary<string, object?>)dump.ReadByml(Static.Replace("Town_Child", NewName))!)
                .ContainsKey("DungeonParam"));
            // Its own entry: the dungeon's keys, as a field map's, with one plain room.
            Assert.Equal((NewName, Well), (dump.NewMapOf(entry)?.Name, dump.NewMapOf(entry)?.Dungeon));
            Assert.Equal(NewMapSource.DungeonFile(Well), dump.NewMapSourceOf(entry)?.Source);
            Assert.Contains(entry, dump.NewMapFiles(dump.NewMaps[0]));
            Assert.Equal([entry], dump.Files(NewMapSource.DungeonFolder, "*").Where(path => path.Contains(NewName)));
            var own = (Dictionary<string, object?>)dump.ReadByml(entry)!;
            Assert.Equal(new BymlU32(996379930), own["TargetGameData"]);
            Assert.Equal(true, own["IsFieldData"]);
            var room = (Dictionary<string, object?>)Assert.Single((List<object?>)own["RoomParam"]!)!;
            Assert.Equal(("", true), (room["EnvParamFile"], room["IsHintEmpty"]));
            // The game's own entry is as it was.
            Assert.False(((Dictionary<string, object?>)dump.ReadByml(NewMapSource.DungeonFile(Well))!).ContainsKey("IsFieldData"));
            if (blank) continue;
            // Its pieces have no rooms.
            var actors = ((List<object?>)((Dictionary<string, object?>)dump.ReadByml(Dynamic.Replace("Town_Child", NewName))!)
                ["Actors"]!).Cast<Dictionary<string, object?>>().ToList();
            Assert.False(actors[0].ContainsKey("Dynamic"));
            Assert.Equal(new Dictionary<string, object?> { ["Depth"] = 3 }, actors[1]["Dynamic"]);
        }
        // Without one, the map has its source's, here none, and no entry of its own; the source's pieces keep their rooms.
        var plain = DumpFolder.Open(_dump).WithNewMaps([new NewMapSource(NewName, "Town_Child", Blank: false)]);
        Assert.False(((Dictionary<string, object?>)plain.ReadByml(param)!).ContainsKey("DungeonParam"));
        Assert.False(plain.Exists(entry));
        Assert.True(((Dictionary<string, object?>)((List<object?>)((Dictionary<string, object?>)plain.ReadByml(
            Dynamic.Replace("Town_Child", NewName))!)["Actors"]!)[0]!).ContainsKey("Dynamic"));
    }

    [Fact]
    public void ABlankMapKeepsOnlyItsStartAndWholeMapActors()
    {
        var dump = DumpFolder.Open(_dump).WithNewMaps([new NewMapSource(NewName, "Town_Child", Blank: true)]);

        var root = (Dictionary<string, object?>)dump.ReadByml(Static.Replace("Town_Child", NewName))!;
        var actors = ((List<object?>)root["Actors"]!).Cast<Dictionary<string, object?>>().ToList();
        Assert.Equal(["StartPos", "BGM_Town", "FieldAndDungeonEntranceEventRequestActor", "DestinationAnchor",
            "ChangeBancBeforehandAnchor", "Area"], actors.Select(actor => actor["Gyaml"]));
        // A link to an actor that is gone is gone with it.
        var links = ((List<object?>)actors[1]["Links"]!).Cast<Dictionary<string, object?>>();
        Assert.Equal([0x11ul], links.Select(link => ((BymlU64)link["Dst"]!).Value));
        var exitLinks = ((List<object?>)actors[2]["Links"]!).Cast<Dictionary<string, object?>>();
        Assert.Equal([0x16ul], exitLinks.Select(link => ((BymlU64)link["Dst"]!).Value));
        // Of the logic groups, only the one that fires the exit through its trigger stays: without it, walking into
        // the exit does nothing (seen on 2026-12-15).
        var kept = Assert.Single((List<object?>)root["AiGroups"]!);
        Assert.Equal(0x9aul, ((BymlU64)((Dictionary<string, object?>)kept!)["Hash"]!).Value);
        Assert.False(root.ContainsKey("Rails"));
        var groups = (List<object?>)root["SimultaneousGroups"]!;
        Assert.Equal([0x11ul], ((List<object?>)Assert.Single(groups)!).Select(member => ((BymlU64)member!).Value));
        Assert.Equal($"Work/Banc/Scene/Town/{NewName}.bcett.json", root["FilePath"]);
        Assert.Empty((List<object?>)((Dictionary<string, object?>)dump.ReadByml(
            Dynamic.Replace("Town_Child", NewName))!)["Actors"]!);

        // None of the source's volume stats or plant placements, and no ground height or volume stats mode in its
        // parameters: the game took the player standing where a building of the source was for stuck in it.
        string volume = Volume.Replace("Town_Child", NewName), plants = Plants.Replace("Town_Child", NewName);
        Assert.False(dump.Exists(volume));
        Assert.False(dump.Exists(plants));
        Assert.DoesNotContain(dump.Files("Phive/VolumeStats/Town", "*"), path => path.Contains(NewName));
        Assert.DoesNotContain(volume, dump.NewMapFiles(dump.NewMaps[0]));
        Assert.DoesNotContain(plants, dump.NewMapFiles(dump.NewMaps[0]));
        // Nor the box of its volume stats: outside it, the game took the player for fallen out of the world.
        string box = Box.Replace("Town_Child", NewName);
        Assert.False(dump.Exists(box));
        Assert.DoesNotContain(box, dump.NewMapFiles(dump.NewMaps[0]));
        var param = (Dictionary<string, object?>)dump.ReadByml(Param.Replace("Town_Child", NewName))!;
        Assert.False(param.ContainsKey("HeightMapParam"));
        Assert.False(param.ContainsKey("VolumeStatsMode"));
        Assert.Equal("Master_Field", param["EnvSetName"]);
        Assert.Equal($"Work/Banc/Scene/Town/{NewName}.bcett.json", ((Dictionary<string, object?>)param["Banc"]!)["Main"]);

        // Every body is far below where it was, but the exit's, its trigger; the file still reads as a whole.
        var before = Read(ZstdFrames.Decompress(System.IO.File.ReadAllBytes(Path.Combine(_dump, "romfs", Tile)), null));
        var after = Read(dump.Read(Tile.Replace("Town_Child", NewName)));
        Assert.Equal(before.Bodies[0x15].Select(body => body.Position), after.Bodies[0x15].Select(body => body.Position));
        Assert.Equal(before.Bodies[0x15].Select(body => body.Max), after.Bodies[0x15].Select(body => body.Max));
        foreach (var (hash, bodies) in before.Bodies.Where(pair => pair.Key != 0x15))
        {
            Assert.Equal(bodies.Select(body => body.Position[1] - NewMapSource.Depth),
                after.Bodies[hash].Select(body => body.Position[1]));
            Assert.Equal(bodies.Select(body => body.Min[1] - NewMapSource.Depth),
                after.Bodies[hash].Select(body => body.Min[1]));
            Assert.Equal(bodies.Select(body => body.Position[0]), after.Bodies[hash].Select(body => body.Position[0]));
        }
    }

    [Fact]
    public void ABlankMapGivesANewPieceItsCollisionWhereItStands()
    {
        var dump = DumpFolder.Open(_dump).WithNewMaps([new NewMapSource(NewName, "Town_Child", Blank: true)]);
        string bank = Static.Replace("Town_Child", NewName);

        // A wall placed anew takes its shape from where the game places it, the game's own Town.
        var result = BakedCollisionCopy.Build(dump, [],
            [new CollisionCopy(bank, 0x4000000000000001, "Land_Wall_A_01", 1, new CollisionPose([20, 0, 0], [0, 0, 0], [1, 1, 1]), null)]);

        Assert.Empty(result.CopyFailed);
        var file = Assert.Single(result.Files);
        Assert.Equal(Tile.Replace("Town_Child", NewName), file.Path);
        var read = Read(ZstdFrames.Decompress(file.Data, null));
        Assert.Equal([[20f, 0, 0]], read.Bodies[0x4000000000000001].Select(body => body.Position));
        Assert.All(read.Bodies[0x12], body => Assert.True(body.Position[1] < -9000));
    }

    [Fact]
    public void APieceOfTheSourceMapPlacedInItsBlankMapTakesTheBodiesSunkThere()
    {
        var dump = DumpFolder.Open(_dump).WithNewMaps([new NewMapSource(NewName, "Town_Child", Blank: true)]);
        string bank = Static.Replace("Town_Child", NewName);

        // The wall the blank map took out, placed again from a prefab of the source map: its own bodies, sunk below the
        // map, are copied to where it stands, not brought from the game's file (which fails for shared shapes).
        var result = BakedCollisionCopy.Build(dump, [],
            [new CollisionCopy(bank, 0x4000000000000002, "Land_Wall_A_01", 1,
                new CollisionPose([20, 0, 0], [0, 0, 0], [1, 1, 1]), new CollisionSource(Static, 0x12))]);

        Assert.Empty(result.CopyFailed);
        Assert.Empty(result.Brought);
        var read = Read(ZstdFrames.Decompress(Assert.Single(result.Files).Data, null));
        Assert.Equal([[20f, 0, 0]], read.Bodies[0x4000000000000002].Select(body => body.Position));
        Assert.All(read.Bodies[0x12], body => Assert.True(body.Position[1] < -9000));
    }

    static Dictionary<string, object?> Row(string name) => new()
    {
        ["__RowId"] = name,
        ["BancMain"] = $"Work/Banc/Scene/Town/{name}.bcett.json",
    };

    static Dictionary<string, object?> Group(ulong hash, params ulong[] members) => new()
    {
        ["Hash"] = new BymlU64(hash),
        ["Logic"] = "Logic/Module/Common_FieldDungeonEntranceSet/Common_FieldDungeonEntranceSet_1.logic.module.ain",
        ["References"] = members.Select(member => (object?)new Dictionary<string, object?>
        {
            ["Id"] = $"Member_{member:x}", ["Path"] = $"Member_{member:x}", ["Reference"] = new BymlU64(member),
        }).ToList(),
    };

    static Dictionary<string, object?> Exit(ulong hash, ulong[]? links = null)
    {
        var exit = Actor(hash, "FieldAndDungeonEntranceEventRequestActor", links);
        exit["Dynamic"] = new Dictionary<string, object?> { ["NextBancParamNameChild"] = "Field_Child" };
        return exit;
    }

    static Dictionary<string, object?> Actor(ulong hash, string name, ulong[]? links = null)
    {
        var actor = new Dictionary<string, object?>
        {
            ["Gyaml"] = name,
            ["Hash"] = new BymlU64(hash),
            ["Translate"] = new List<object?> { 0f, 0f, 0f },
        };
        if (links is not null)
            actor["Links"] = links.Select(to => (object?)new Dictionary<string, object?>
            {
                ["Dst"] = new BymlU64(to),
                ["Gyaml"] = "Reference",
                ["Src"] = new BymlU64(hash),
            }).ToList();
        return actor;
    }

    void Write(string path, byte[] data)
    {
        string file = Path.Combine(_dump, "romfs", path.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        System.IO.File.WriteAllBytes(file, data);
    }
}
