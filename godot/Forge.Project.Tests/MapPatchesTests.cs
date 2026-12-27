using System.Text.Json.Nodes;
using OcarinaForge.Import;
using Xunit;
using static OcarinaForge.Project.LongshotPackage;

namespace OcarinaForge.Project.Tests;

/// <summary>What a map mod says of the game's files: patches of them, never the files.</summary>
[Trait("Area", "Maps")]
public sealed class MapPatchesTests : IDisposable
{
    const string Tile = "Phive/StaticCompoundBody/KokiriForest/KokiriForest_Child_X1_Z1.bphsc";
    const string StartPos = "Banc/BancBasedResource/StartPos.byml.zs";
    const string Bank = "Banc/KokiriForest/KokiriForest_Child_Static.bcett.byml";
    const string Member = "Pack/Actor/Enemy_Octorok.pack.zs/AI/Octorok.root.ain";

    readonly TempFolder _root = new("forge-map-patches");
    readonly string _dumpPath;
    readonly DumpFolder _dump;
    readonly byte[] _game = [.. Enumerable.Range(0, 60000).Select(i => (byte)(i * 31 ^ i >> 7))];

    public MapPatchesTests()
    {
        _dumpPath = SyntheticDump.Write(Path.Combine(_root.Path, "dump"));
        Game(Tile, _game);
        Game(Tile + ".zs", ZstdFrames.Compress(_game));
        Game("Pack/Actor/Enemy_Octorok.pack.zs", SarcArchive.Pack(new Dictionary<string, byte[]> { ["AI/Octorok.root.ain"] = [1, 2] }));
        Game(StartPos, ZstdFrames.Compress(BymlWriter.Dump(new Dictionary<string, object?>
        {
            ["HyruleField_Child"] = new Dictionary<string, object?> { ["A"] = Spot(5) },
            ["KokiriForest_Child"] = new Dictionary<string, object?> { [""] = Spot(1), ["Forest"] = Spot(1), ["Gate"] = Spot(9) },
        })));
        _dump = DumpFolder.Open(_dumpPath);
    }

    public void Dispose() => _root.Dispose();

    /// <summary>The game's file with a byte changed and a run put in, as grown collision has.</summary>
    byte[] Changed()
    {
        var changed = _game.ToList();
        changed[100] ^= 0xff;
        changed.InsertRange(30000, Enumerable.Repeat((byte)7, 500));
        return [.. changed];
    }

    [Theory]
    [InlineData(Tile)]
    [InlineData(Tile + ".zs")]
    public void AChangedFileOfTheGameGoesInAsAPatchThatMakesTheSameBytes(string path)
    {
        byte[] changed = Changed();
        var warnings = new List<string>();
        var files = new List<(string Path, byte[] Data)>
        {
            ("patches/a.json", [1]),
            ("romfs/" + path, path.EndsWith(".zs", StringComparison.Ordinal) ? ZstdFrames.Compress(changed) : changed),
            ("romfs/Phive/Own.bphsc", [3]),
        };
        var whole = new GameFileChanges(_dump, patches: true, null, warnings);
        whole.Add(["romfs/" + path], GameFileChanges.Collision);

        whole.Finish(files, None);

        // Only what Forge made is a patch: a file of the author's own is theirs.
        Assert.Equal(["patches/a.json", $"romfs/{path}.lspatch", "romfs/Phive/Own.bphsc"], files.Select(file => file.Path));
        Assert.Equal(changed, LsPatch.Apply(_game, files[1].Data));
        Assert.InRange(LsPatch.Added(files[1].Data), 500, 600);
        string warning = Assert.Single(warnings);
        Assert.Contains($"romfs/{path}.lspatch (baked collision)", warning);
        Assert.DoesNotContain("do not share", warning);
    }

    [Fact]
    public void ANewMapsFileIsAPatchOfTheFileItIsMadeFrom()
    {
        byte[] changed = Changed();
        var warnings = new List<string>();
        var whole = new GameFileChanges(_dump, patches: true, null, warnings);
        const string mine = "Phive/StaticCompoundBody/KokiriForest/Zz01_Mine_Child.bphsc.zs";
        var files = new List<(string Path, byte[] Data)> { ("romfs/" + mine, ZstdFrames.Compress(changed)) };

        whole.Finish(files, None with { Aliases = [(Tile + ".zs", mine)], Changed = new HashSet<string> { "romfs/" + mine } });

        Assert.Equal($"romfs/{mine}.lspatch", files.Single().Path);
        Assert.Equal(changed, LsPatch.Apply(_game, files.Single().Data));
        // (the map's own message says what it is made of)
        Assert.Empty(warnings);
    }

    [Fact]
    public void WhatLongshotHasNoPatchForStaysWholeAndIsNamed()
    {
        var copy = new GameCopy("romfs/" + Member, [1, 3], "1 changed tree");
        foreach (bool patches in new[] { true, false })
        {
            var warnings = new List<string>();
            var whole = new GameFileChanges(_dump, patches, null, warnings);
            var files = whole.Take([copy, new GameCopy("romfs/" + Tile, Changed(), "a value")], []);
            whole.Finish(files, None);

            // A pack's member has no patch, and a build from before profiles reads none at all.
            Assert.Contains(files, file => file.Path == copy.Path && file.Data == copy.Data);
            Assert.Contains(files, file => file.Path == "romfs/" + Tile + (patches ? ".lspatch" : ""));
            string held = Assert.Single(warnings, warning => warning.Contains("do not share this mod"));
            Assert.Contains($"{copy.Path} (1 changed tree)", held);
            Assert.Equal(!patches, held.Contains(Tile));
        }
    }

    [Fact]
    public void ADataFileWrittenInAnotherOrderIsNotCalledFitToShare()
    {
        byte[] game = _dump.Read(StartPos);
        var warnings = new List<string>();
        var whole = new GameFileChanges(_dump, patches: true, null, warnings);
        var files = whole.Take([new GameCopy("romfs/" + StartPos, ZstdFrames.Compress([.. game.Reverse()]), "a value")], []);
        whole.Finish(files, None);
        Assert.Contains(warnings, warning => warning.Contains("do not share this mod") && warning.Contains("another order"));
    }

    [Fact]
    public void ThePlayersOtherModsAndTheAuthorsOwnFilesAreMinded()
    {
        string mods = Path.Combine(_root.Path, "mods"), folder = Path.Combine(mods, "mine");
        Put("whole", Tile);
        Put("patched", Tile + ".lspatch");
        Put("tables", StartPos);
        Put("mine", "Other.bphsc");
        Game("Other.bphsc", _game);
        var warnings = new List<string>();
        var whole = new GameFileChanges(_dump, patches: true, folder, warnings);
        var files = whole.Take([new GameCopy("romfs/" + Tile, Changed(), "a value"), new GameCopy("romfs/Other.bphsc", Changed(), "a value")], []);

        whole.Finish(files, new NewMapFiles([($"{NewMapExport.Patches}/{StartPos}.json", [1])], new HashSet<string>()));

        foreach (string other in new[] { "whole", "patched" })
            Assert.Contains($"{other} also changes romfs/{Tile}. Only one of the two is used: the one lower in Longshot's list.", warnings);
        Assert.Contains(warnings, warning => warning.StartsWith($"tables has its own romfs/{StartPos}", StringComparison.Ordinal));
        // Longshot would read the author's whole file, so the patch is not put beside it, and that is said.
        Assert.Equal($"romfs/{Tile}.lspatch", Assert.Single(files).Path);
        Assert.Contains(warnings, warning => warning.Contains("Other.bphsc") && warning.Contains("is not a file Forge wrote"));

        // A patch of a file counts as the file: Forge writes nothing for one the author patches.
        warnings.Clear();
        Assert.Empty(new GameFileChanges(_dump, true, folder, warnings)
            .Take([new GameCopy("romfs/" + Tile, Changed(), "a value")], [$"romfs/{Tile}.lspatch"]));
        Assert.Contains("your mod folder has this file", Assert.Single(warnings));

        void Put(string mod, string path)
        {
            string file = Path.Combine(mods, mod, "romfs", path);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllBytes(file, [1]);
        }
    }

    [Fact]
    public void AnOlderExportsWholeFileGoesWhenThePatchComes()
    {
        string mods = Path.Combine(_root.Path, "profile", "mods");
        Directory.CreateDirectory(mods);
        File.WriteAllText(Path.Combine(mods, "..", "profile.json"), "{}");
        var none = new Dictionary<string, List<PlacementEdit>>();
        byte[] changed = Changed();
        WriteFolder(mods, "local/mine", "Mine", none, patches: [("romfs/" + Tile, changed)]);
        string folder = Path.Combine(mods, "mine");
        Assert.True(File.Exists(Path.Combine(folder, "romfs", Tile)));

        var warnings = new List<string>();
        var whole = new GameFileChanges(_dump, patches: true, folder, warnings);
        var files = whole.Take([new GameCopy("romfs/" + Tile, changed, "a value")], []);
        whole.Finish(files, None);
        WriteFolder(mods, "local/mine", "Mine", none, patches: files);

        Assert.False(File.Exists(Path.Combine(folder, "romfs", Tile)));
        Assert.True(File.Exists(Path.Combine(folder, "romfs", Tile + ".lspatch")));
    }

    [Fact]
    public void StartPointsArePatchesAndNeedNoGameFiles()
    {
        var starts = new StartTable();
        starts.Added("KokiriForest_Child", "Mine", At(3));
        starts.Added("Zz01_Left_Child", "Mine", At(4));
        starts.Moved("KokiriForest_Child", [9, 0, 0], At(10), "Gate");
        var request = new ProjectRequest
        {
            Dump = _dumpPath,
            NewMaps = [new NewMapEntry { Name = "Zz01_Left_Child", Label = "Left", From = "KokiriForest_Child" }],
        };
        var warnings = new List<string>();

        // A package, or the tick off: the new map is left out, and its start points with it.
        var result = NewMapExport.Collect(_dump, request, allowed: false, [], warnings, starts);
        var json = JsonNode.Parse(Assert.Single(result.Files).Data)!;
        Assert.Equal(StartPos, (string?)json["target"]);
        Assert.Equal(["/KokiriForest_Child/Gate/Trans/0", "/KokiriForest_Child/Mine"], json["ops"]!.AsArray().Select(op => (string?)op!["path"]));
        Assert.Contains("are not exported", Assert.Single(warnings));

        // A build from before profiles has no patch of the table.
        warnings.Clear();
        Assert.Empty(NewMapExport.Collect(_dump, request, false, [], warnings, starts, patches: false).Files);
        Assert.Contains(warnings, warning => warning.Contains("exported only as placements"));
    }

    [Fact]
    public void TwoModsStartPointsAreBothThere()
    {
        var first = new StartTable();
        first.Added("KokiriForest_Child", "First", At(20));
        var second = new StartTable();
        second.Added("KokiriForest_Child", "Second", At(21));
        second.Added("HyruleField_Child", "Second", At(22));
        foreach (var order in new[] { new[] { first, second }, [second, first] })
        {
            object? table = _dump.ReadByml(StartPos);
            foreach (var starts in order) table = NewMapsTests.Apply(table, Ops(starts));
            var kokiri = (Dictionary<string, object?>)((Dictionary<string, object?>)table!)["KokiriForest_Child"]!;
            Assert.Equal(["", "First", "Forest", "Gate", "Second"], kokiri.Keys.Order(StringComparer.Ordinal));
        }
    }

    /// <summary>A map's default start point has no name, and Longshot refuses a whole patch file for a path with an empty part.</summary>
    [Fact]
    public void TheStartPointWithNoNameMovesByAPatchThatHoldsNoOtherOfTheGames()
    {
        var starts = new StartTable();
        starts.Moved("KokiriForest_Child", [1, 0, 0], At(2));
        var ops = Ops(starts);

        object? made = NewMapsTests.Apply(_dump.ReadByml(StartPos), ops);
        var wanted = (Dictionary<string, object?>)_dump.ReadByml(StartPos)!;
        starts.Apply(wanted);
        Assert.True(PatchValues.Same(wanted, made));
        Assert.DoesNotContain("9.0", ops.ToJsonString());
        Assert.Contains(ops, op => (string?)op!["from"] == "/KokiriForest_Child.forge/Gate");

        var warnings = new List<string>();
        NewMapExport.Collect(_dump, new ProjectRequest { Dump = _dumpPath }, true, [], warnings, starts);
        string warning = Assert.Single(warnings);
        Assert.Contains("moved in KokiriForest_Child", warning);
        Assert.Contains("needs Longshot v4.3.0", warning);
    }

    JsonArray Ops(StartTable starts) => JsonNode.Parse(Assert.Single(NewMapExport.Collect(_dump,
        new ProjectRequest { Dump = _dumpPath }, true, [], [], starts).Files).Data)!["ops"]!.AsArray();

    [Fact]
    public void ALongRailIsAddedShortAndThenGivenAllItsPoints()
    {
        var far = Enumerable.Range(0, 300).Select(i => new RailPoint((ulong)i + 1, [i, 0, 0])).ToList();
        var change = new BankChanges();
        change.Rails.Add(new RailEdit(0xc0, MapRails.Build("Guide", false, far, most: 1000), Replaces: false));
        change.Rails.Add(new RailEdit(0xb1, MapRails.Build("Guide", false, far, most: 1000), Replaces: true));
        change.Rails.Add(new RailEdit(0xb2, MapRails.Build("Guide", false, far.Take(2).ToList()), Replaces: false));
        var warnings = new List<string>();

        var files = LongRails.Take(new Dictionary<string, BankChanges> { [Bank] = change }, copies: false, warnings);

        Assert.Equal(0xb2u, Assert.Single(change.Rails).Hash);
        Assert.Empty(warnings);
        Assert.Equal([$"{LongRails.Patches}/{Bank}.00000000000000b1.json", $"{LongRails.Patches}/{Bank}.00000000000000c0.json"],
            files.Select(file => file.Path));
        // (after the patches that make a new map's file, before the map's own, whose actors follow the rail)
        Assert.True(string.CompareOrdinal(NewMapExport.Patches, LongRails.Patches) < 0
            && string.CompareOrdinal(LongRails.Patches, "patches/Banc") < 0);
        var json = JsonNode.Parse(files[0].Data)!;
        Assert.Equal(Bank, (string?)json["target"]);
        var ops = json["rails"]!.AsArray();
        Assert.Equal(["remove", "add", "set"], ops.Select(op => (string?)op!["op"]));
        Assert.All(ops, op => Assert.Equal("0x00000000000000b1", (string?)op!["hash"]));
        Assert.Equal(MapRails.MaxPoints, ops[1]!["value"]!["Points"]!.AsArray().Count);
        Assert.Equal("Points", (string?)ops[2]!["path"]);
        Assert.Equal(300, ops[2]!["value"]!.AsArray().Count);
    }

    [Fact]
    public void ARailTooLongForAPatchIsLeftForACopyOrNamed()
    {
        var far = Enumerable.Range(0, 20000).Select(i => new RailPoint((ulong)i + 1, [i, 0, 0])).ToList();
        var change = new BankChanges();
        change.Rails.Add(new RailEdit(0xc0, MapRails.Build("Guide", false, far, most: 20000), Replaces: false));
        var changes = new Dictionary<string, BankChanges> { [Bank] = change };
        var warnings = new List<string>();
        Assert.Empty(LongRails.Take(changes, copies: true, warnings));
        Assert.Single(change.Rails);
        Assert.Empty(warnings);
        Assert.Empty(LongRails.Take(changes, copies: false, warnings));
        Assert.Empty(change.Rails);
        Assert.Contains("20000 points is too long for a patch", Assert.Single(warnings));
    }

    static readonly NewMapFiles None = new([], new HashSet<string>());

    static StartTable.Entry At(float x) => new([0, 0, 0], [x, 0, 0]);

    static Dictionary<string, object?> Spot(float x) => new()
    {
        ["Rot"] = new List<object?> { 0f, 0f, 0f }, ["Trans"] = new List<object?> { x, 0f, 0f },
    };

    void Game(string path, byte[] data)
    {
        string file = Path.Combine(_dumpPath, "romfs", path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllBytes(file, data);
    }
}
