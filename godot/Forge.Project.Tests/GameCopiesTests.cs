using System.Text.Json;
using OcarinaForge.Import;
using Xunit;
using static OcarinaForge.Project.LongshotPackage;

namespace OcarinaForge.Project.Tests;

/// <summary>What goes into a copy of a game file because no patch can say it.</summary>
[Trait("Area", "Maps")]
public sealed class GameCopiesTests : IDisposable
{
    const string Bank = "Banc/KokiriForest/KokiriForest_Child_Static.bcett.byml";
    const string Param = "Component/EnemyParam/Octorok.game__component__EnemyParam.bgyml";
    const string Pack = "Pack/Actor/Enemy_Octorok.pack.zs";
    const string Loose = "RSDB/Loose.byml";

    readonly string _root = Path.Combine(Path.GetTempPath(), "forge-copies-" + Guid.NewGuid().ToString("N"));
    readonly string _dumpPath;
    readonly DumpFolder _dump;

    public GameCopiesTests()
    {
        _dumpPath = SyntheticDump.Write(Path.Combine(_root, "dump"));
        Game(Bank, BymlWriter.Dump(new Dictionary<string, object?>
        {
            ["Actors"] = new List<object?>
            {
                Placement(0xa1, "Npc_Guard", 0, radius: 4f, rail: 0xb1),
                Placement(0xa2, "Npc_Guard", 2, link: 0xa3),
                Placement(0xa3, "Obj_Anchor", 3),
                Placement(0xa4, "Obj_Anchor", 4),
            },
            ["Rails"] = new List<object?> { GameRail(0xb1, 4) },
        }));
        Game(Pack, SarcArchive.Pack(new Dictionary<string, byte[]>
        {
            [Param] = BymlWriter.Dump(new Dictionary<string, object?>
                { ["Life"] = 8, ["Speed"] = 1.5f, ["Blob"] = new byte[] { 1, 2 } }),
        }));
        Game(Loose, BymlWriter.Dump(new Dictionary<string, object?>
        {
            ["Map"] = new BymlHash32 { [5] = new byte[] { 9 } }, ["Far"] = new BymlF64(2), ["Near"] = 1,
        }));
        _dump = DumpFolder.Open(_dumpPath);
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    [Fact]
    public void FindsTheFollowersAGrownRailOutreaches()
    {
        var bank = _dump.ReadByml(Bank);
        var rail = MapRails.Read(bank).Single().Rail;
        Assert.Equal(4, MapRails.Reach(rail, [0, 0, 0]), 3);
        Assert.Empty(MapRails.Outgrown(bank, 0xb1, rail));
        Assert.Equal(new ulong[] { 0xa1 }, MapRails.Outgrown(bank, 0xb1, Rail(0, 4, 11)));
        // A curve reaches past its points.
        var bent = MapRails.Build("Guide", false,
            [new RailPoint(1, [0, 0, 0], Out: [0, 0, 20]), new RailPoint(2, [4, 0, 0], In: [4, 0, 20])]);
        Assert.InRange(MapRails.Reach(bent, [0, 0, 0]), 14, 20);
    }

    [Fact]
    public void LeavesACurrentBuildItsPatchesAndCopiesOnlyARailTooLongForOne()
    {
        var change = new BankChanges();
        change.Links.Add(new PlacementLink(0xa1, 0xc0, true));
        change.Rails.Add(new RailEdit(0xb1, Rail(0, 4, 11), Replaces: true));
        var banks = new Dictionary<string, BankChanges> { [Bank] = change };
        var additions = new Dictionary<string, List<PlacementAddition>>();
        var edits = new Dictionary<string, List<PlacementEdit>>();

        Assert.Empty(MapCopies.Take(_dump, LongshotManifest.Toml, banks, additions, edits));
        Assert.Single(change.Rails);

        var far = Enumerable.Range(0, MapRails.MaxPoints + 1).Select(i => (float)i).ToArray();
        change.Rails.Add(new RailEdit(0xc0, Rail(most: 1000, far), Replaces: false));
        var copy = Assert.Single(MapCopies.Take(_dump, LongshotManifest.Toml, banks, additions, edits));

        Assert.Equal("romfs/" + Bank, copy.Path);
        Assert.Equal("1 rail", copy.Why);
        Assert.Equal(0xb1u, Assert.Single(change.Rails).Hash);
        // The link to it stays a patch, which Longshot applies to the copy.
        Assert.Single(change.Links);
        var rails = MapRails.Read(Byml.Load(copy.Data)).ToDictionary(item => item.Hash, item => item.Rail);
        Assert.Equal(257, MapRails.Points(rails[0xc0]).Count);
        // The game's rail is as it was: its change is a patch.
        Assert.Equal(4f, MapRails.Points(rails[0xb1])[^1].Position[0]);
        Assert.IsType<BymlU64>(((Dictionary<string, object?>)((List<object?>)rails[0xc0]["Points"]!)[0]!)["Hash"]);
    }

    [Fact]
    public void CopiesLinksAndRailsForABuildWithoutPatchesForThem()
    {
        var change = new BankChanges();
        change.Rails.Add(new RailEdit(0xb1, Rail(0, 4, 11), Replaces: true));
        change.Rails.Add(new RailEdit(0xc0, Rail(0, 6), Replaces: false));
        // A new actor follows the new rail, a moved one links elsewhere, a follower reaches the grown rail, and a
        // removed actor's link goes nowhere.
        change.Links.Add(new PlacementLink(0x99, 0xc0, true));
        change.Links.Add(new PlacementLink(0xa2, 0xa4, false));
        change.Links.Add(new PlacementLink(0xa1, 0xb1, true));
        change.Links.Add(new PlacementLink(0xa3, 0xa4, false));
        change.Removals.Add(0xa3);
        var additions = new Dictionary<string, List<PlacementAddition>>
        {
            [Bank] =
            [
                new(0x99, "Npc_Guard", [1, 0, 0], [0, 0, 0], [1, 1, 1],
                    new Dictionary<string, object?> { ["Mask"] = new BymlU32(3) }),
                new(0x98, "Obj_Tree", [0, 0, 0], [0, 0, 0], [1, 1, 1]),
            ],
        };
        var edits = new Dictionary<string, List<PlacementEdit>> { [Bank] = [new(0xa2, "Translate", [-4, 0, 0])] };
        var banks = new Dictionary<string, BankChanges> { [Bank] = change };

        var copy = Assert.Single(MapCopies.Take(_dump, LongshotManifest.Json, banks, additions, edits));

        Assert.Equal("2 rails and 4 actor links".Replace("4", "3"), copy.Why);
        Assert.Empty(change.Rails);
        Assert.Empty(change.Links);
        Assert.Equal(new ulong[] { 0xa3 }, change.Removals);
        // Only the new actor a link needs is in the copy.
        Assert.Equal(0x98u, Assert.Single(additions[Bank]).Hash);
        var bank = Byml.Load(copy.Data);
        var actors = ActorList.Read(bank, "static").ToDictionary(actor => actor.Hash, actor => actor.SourceRecord!);
        Assert.Equal(5, actors.Count);

        var added = actors[0x99];
        Assert.Equal(new BymlU32(3), ((Dictionary<string, object?>)added["Dynamic"]!)["Mask"]);
        Assert.Equal(new BymlU64(0x99), ((Dictionary<string, object?>)((Dictionary<string, object?>)
            added["Phive"]!)["Placement"]!)["ID"]);
        Assert.Equal(new BymlU64(0xc0), Reference(added, "Rails")["Dst"]);
        Assert.Equal(5f, added["MoveRadius"]);

        // The link to an actor of the same kind is replaced, and reaches it from where the actor moved to.
        var link = Reference(actors[0xa2], "Links");
        Assert.Equal(new BymlU64(0xa4), link["Dst"]);
        Assert.Equal(8f, actors[0xa2]["MoveRadius"]);

        Assert.Equal(11f, actors[0xa1]["MoveRadius"]);
        Assert.Equal(new BymlU64(0xb1), Reference(actors[0xa1], "Rails")["Dst"]);
        var rails = MapRails.Read(bank).ToDictionary(item => item.Hash, item => item.Rail);
        Assert.Equal(11f, MapRails.Points(rails[0xb1])[^1].Position[0]);
        Assert.Equal(2, rails.Count);

        static Dictionary<string, object?> Reference(IReadOnlyDictionary<string, object?> actor, string list) =>
            (Dictionary<string, object?>)Assert.Single((List<object?>)actor[list]!)!;
    }

    [Fact]
    public void CopiesAMessageFileOnlyForALineNoPatchCanSay()
    {
        string project = Path.Combine(_root, "project");
        var manifest = new ManifestDocument { Files = GameText.Export(_dump, null, project).Files };
        string po = ProjectPaths.Disk(project, "res://locale/en_US.po");
        void Words(string name) => File.WriteAllText(po, GameText.Po("en_US", new Dictionary<string, string>
        {
            ["ActorMsg/Tree:Name"] = name, ["ActorMsg/Tree:Added"] = "new line",
        }));

        Words("{0:3:0000}A loud tree");
        var current = GameTextEdits.Collect(_dump, manifest, project, gameFiles: true, tags: true);
        Assert.Empty(current.Copies);
        Assert.Single(current.Files);

        // A build that shows tags as written gets the line in the file, and the new label as a patch of it.
        var before = GameTextEdits.Collect(_dump, manifest, project, gameFiles: true, tags: false);
        var copy = Assert.Single(before.Copies);
        Assert.Equal("romfs/Mals/USen.Product.110.sarc/ActorMsg/Tree.msbt", copy.Path);
        Assert.Equal((2, 1, 0), (before.Lines, before.Languages, before.Tagged));
        Assert.Equal("{0:3:0000}A loud tree",
            MsbtReader.Read(copy.Data).Single(message => message.Label == "Name").Text);
        using (var patch = JsonDocument.Parse(Assert.Single(before.Files).Data))
            Assert.Equal("Added", Assert.Single(patch.RootElement.GetProperty("texts").EnumerateArray().ToArray())
                .GetProperty("label").GetString());

        // A tag too long for Longshot goes the same way on any build.
        string longTag = "{3:0:" + new string('0', 520) + "}Tall";
        Words(longTag);
        var large = GameTextEdits.Collect(_dump, manifest, project, gameFiles: true, tags: true);
        Assert.Equal(longTag,
            MsbtReader.Read(Assert.Single(large.Copies).Data).Single(message => message.Label == "Name").Text);
        Assert.Empty(large.Warnings);
        var patchesOnly = GameTextEdits.Collect(_dump, manifest, project);
        Assert.Empty(patchesOnly.Copies);
        Assert.Contains("more than 255 bytes", Assert.Single(patchesOnly.Warnings));
    }

    [Fact]
    public void CopiesADataFileForValuesAPatchHasNoTypeFor()
    {
        string folder = Path.Combine(_root, "mod");
        string member = DataEdits.Create(_dump, folder, $"{Pack}/{Param}");
        Edit(member, text => text.Replace("\"AQI=\"", "\"AwQF\"").Replace("\"Life\": 8", "\"Life\": 9"));
        string loose = DataEdits.Create(_dump, folder, Loose);
        Edit(loose, text => text.Replace("\"CQ==\"", "\"CA==\"").Replace("\"Far\": 2.0", "\"Far\": \"Infinity\""));

        var warnings = new List<string>();
        var copies = new List<GameCopy>();
        var patches = DataEdits.Collect(_dump, folder, warnings, copies);

        Assert.Empty(warnings);
        using (var patch = JsonDocument.Parse(Assert.Single(patches).Data))
            Assert.Equal("Life", Assert.Single(patch.RootElement.GetProperty("ops").EnumerateArray().ToArray())
                .GetProperty("path").GetString());
        var byPath = copies.ToDictionary(copy => copy.Path, copy => copy.Data);
        // A file of a pack is held on its own, with the game's values wherever a patch changes them.
        var held = (Dictionary<string, object?>)Byml.Load(byPath[$"romfs/{Pack}/{Param}"])!;
        Assert.Equal(new byte[] { 3, 4, 5 }, held["Blob"]);
        Assert.Equal(8, held["Life"]);
        var whole = (Dictionary<string, object?>)Byml.Load(byPath["romfs/" + Loose])!;
        Assert.Equal(new byte[] { 8 }, ((BymlHash32)whole["Map"]!)[5]);
        Assert.Equal(new BymlF64(double.PositiveInfinity), whole["Far"]);

        // Without copies, each is named as not exported.
        warnings.Clear();
        DataEdits.Collect(_dump, folder, warnings);
        Assert.Equal(3, warnings.Count);

        static void Edit(string file, Func<string, string> change)
        {
            string text = File.ReadAllText(file);
            string changed = change(text);
            Assert.NotEqual(text, changed);
            File.WriteAllText(file, changed);
        }
    }

    void Game(string path, byte[] data)
    {
        string file = Path.Combine(_dumpPath, "romfs", path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllBytes(file, data);
    }

    static Dictionary<string, object?> Rail(params float[] xs) => Rail(MapRails.MaxPoints, xs);

    static Dictionary<string, object?> Rail(int most, float[] xs) => MapRails.Build("Guide", false,
        xs.Select((x, i) => new RailPoint((ulong)i + 1, [x, 0, 0])).ToList(), most: most);

    static Dictionary<string, object?> GameRail(ulong hash, float end) => new()
    {
        ["Gyaml"] = "Guide", ["Name"] = "Guide", ["Hash"] = new BymlU64(hash), ["IsClosed"] = false,
        ["Points"] = new List<object?>
        {
            new Dictionary<string, object?> { ["Hash"] = new BymlU64(1),
                ["Translate"] = new List<object?> { 0f, 0f, 0f } },
            new Dictionary<string, object?> { ["Hash"] = new BymlU64(2),
                ["Translate"] = new List<object?> { end, 0f, 0f } },
        },
    };

    static Dictionary<string, object?> Placement(ulong hash, string gyaml, float x, float radius = 0, ulong rail = 0,
        ulong link = 0)
    {
        var actor = new Dictionary<string, object?>
        {
            ["Gyaml"] = gyaml, ["Hash"] = new BymlU64(hash), ["Translate"] = new List<object?> { x, 0f, 0f },
        };
        if (radius > 0) actor["MoveRadius"] = radius;
        if (rail != 0) actor["Rails"] = Names(rail);
        if (link != 0) actor["Links"] = Names(link);
        return actor;

        static List<object?> Names(ulong to) =>
        [
            new Dictionary<string, object?>
                { ["Dst"] = new BymlU64(to), ["Gyaml"] = "Reference", ["Name"] = "Reference" },
        ];
    }
}
