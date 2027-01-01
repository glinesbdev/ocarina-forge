using System.Text;
using OcarinaForge.Import;
using Xunit;
using static OcarinaForge.Project.LongshotPackage;

namespace OcarinaForge.Project.Tests;

/// <summary>New chests, items and gold Skulltulas that the game remembers as it does its own.</summary>
[Trait("Area", "Maps")]
public sealed class KeptPlacementsTests : IDisposable
{
    const string List = "GameData/GameDataList.Product.110.byml";

    readonly TempFolder _root = new("forge-kept");
    readonly DumpFolder _dump;
    readonly List<(string Path, byte[] Data)> _files = [];
    readonly List<string> _said = [];

    public KeptPlacementsTests()
    {
        string dump = SyntheticDump.Write(Path.Combine(_root.Path, "dump"));
        string file = Path.Combine(dump, "romfs", List);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllBytes(file, BymlWriter.Dump(new Dictionary<string, object?>()));
        _dump = DumpFolder.Open(dump);
    }

    public void Dispose() => _root.Dispose();

    ModManifest Add(ModManifest manifest, string? noContent, HashSet<ulong> back, params (string Actor, ulong Hash)[] placed) =>
        KeptPlacements.Add(_files, manifest, _dump, new Dictionary<string, List<PlacementAddition>>
        {
            ["Banc/A.byml"] = [.. placed.Select(item => new PlacementAddition(item.Hash, item.Actor, [0, 0, 0], [0, 0, 0], [1, 1, 1], null))],
        }, new Dictionary<string, string> { ["Obj_Mtest_Coffer"] = "Obj_TBox_A_01" }, back, noContent, _said);

    string Module => Encoding.UTF8.GetString(Assert.Single(_files).Data);

    [Fact]
    public void EachKindGetsTheSwitchesTheGamesOwnHave()
    {
        var manifest = Add(new ModManifest(), null, [], ("Obj_TBox_A_01", 11), ("Obj_Heart_Piece", 0x4000000000000abc),
            ("Enemy_Skulltula_Gold", 13), ("Obj_Pot_A_01", 14), ("Obj_Fairy", 15), ("Obj_Mtest_Coffer", 16));
        Assert.Equal(["content.patch", "save.flags"], manifest.ForgePermissions!);
        string module = Module;
        Assert.Contains("name: \"0x4000000000000abc\", kind: \"bool64\", reset: 24, saved: true", module);
        Assert.Contains("name: \"0x000000000000000d\", kind: \"bool64\"", module);
        Assert.Contains("[\"11\", \"4349272251343787229\"]", module);
        // One's own chest is a chest.
        Assert.Contains("[\"16\", \"4349272251343787229\"]", module);
        Assert.Contains("[\"IsGoldSkullDead_13\", \"IsGoldSkullDead_16933078188088206331\"]", module);
        Assert.Contains($"target: \"{List}\"", module);
        // An older Longshot refuses a whole patch with an op it does not know, so those stand apart and are asked for.
        Assert.Contains("keepHas(\"content.patch.flagItem\") ? kept : []", module);
        Assert.Equal(2, module.Split("bool64").Length - 1);
        string said = Assert.Single(_said);
        Assert.StartsWith("2 chests, 1 item and 1 gold Skulltula that the maps add stay", said);
        Assert.Contains("in a folder of their own", said);
    }

    /// <summary>The game remembers that a door was unlocked by the door's own number. One with no lock has nothing to remember.</summary>
    [Fact]
    public void ALockedDoorStaysUnlocked()
    {
        Dictionary<string, List<PlacementAddition>> doors = new()
        {
            ["Banc/A.byml"] =
            [
                Door(21, 22), Door(23, 24), Door(25, 26), new(22, "Obj_DoorChainLock_A_01", [0, 0, 0], [0, 0, 0], [1, 1, 1]), new(24, "PushAirWall_DoorFront", [0, 0, 0], [0, 0, 0], [1, 1, 1]),
                new(26, "Obj_SpiritTemple_DoorChainLock_A_01", [0, 0, 0], [0, 0, 0], [1, 1, 1]),
            ],
        };
        // (one of them is to come back locked)
        KeptPlacements.Add(_files, new ModManifest(), _dump, doors, new Dictionary<string, string>(), new HashSet<ulong> { 25 }, null, _said);
        Assert.Contains("[\"21\", \"3180753716225647997\"]", Module);
        Assert.DoesNotContain("\"23\"", Module);
        Assert.DoesNotContain("\"25\"", Module);
        string said = Assert.Single(_said);
        Assert.StartsWith("1 locked door that the maps add stay", said);
        Assert.DoesNotContain("Preview", said);

        static PlacementAddition Door(ulong hash, ulong to) => new(hash, "Obj_Well_SwitchShutter_A_01", [0, 0, 0], [0, 0, 0], [1, 1, 1],
            Extra: new Dictionary<string, object?> { ["Links"] = new List<object?> { new Dictionary<string, object?> { ["Dst"] = new BymlU64(to), ["Src"] = new BymlU64(hash) } } });
    }

    [LongshotFact]
    public void LongshotTakesTheSwitches()
    {
        var manifest = Add(new ModManifest(), null, [], ("Obj_TBox_A_01", 0x4000000000000abd), ("Obj_Heart_Piece", 0x4000000000000abc),
            ("Enemy_Skulltula_Gold", 0x4000000000000abe));
        string mod = Path.Combine(_root.Path, "mod");
        // A line that Longshot refuses ends the module before its last one.
        foreach (var (path, data) in _files)
            Write(path, [.. "import log from \"longshot/log\";\n"u8, .. data, .. "\nlog.info(`all taken ${keepHas(\"content.patch.flagItem\")}`);\n"u8]);
        Write(LongshotManifest.Toml, LongshotManifest.New(LongshotManifest.Toml, "local/test", "Test", manifest));
        Write("test/kept.test.ts", """
            export default {
              "its switches are taken": { fake: true, run: async (game, assert) => {
                await game.frames(5);
                assert.ok(game.logs.some((l) => l.text === "all taken true"), JSON.stringify(game.logs));
              }},
            };
            """u8.ToArray());
        FakeGame.Test(LongshotFactAttribute.Program(), mod, Path.Combine(_root.Path, "cache"));

        void Write(string path, byte[] data)
        {
            string file = Path.Combine(mod, path);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllBytes(file, data);
        }
    }

    [Fact]
    public void AMapThatAddsNoneChangesNothing()
    {
        var manifest = new ModManifest();
        Assert.Same(manifest, Add(manifest, null, [], ("Obj_Pot_A_01", 14)));
        // Nor does one whose chest is to come back.
        Assert.Same(manifest, Add(manifest, null, [11], ("Obj_TBox_A_01", 11)));
        Assert.Empty(_files);
        Assert.Empty(_said);
    }

    [Fact]
    public void WhereTheModCannotHaveThemItSaysWhy()
    {
        var manifest = new ModManifest();
        Assert.Same(manifest, Add(manifest, "the mod is a texture pack", [], ("Obj_TBox_A_01", 11)));
        Assert.Equal("1 chest that the maps add will be there again after a load: the mod is a texture pack.", Assert.Single(_said));
        _said.Clear();
        byte[] own = Encoding.UTF8.GetBytes("id = \"a/b\"\noptionalPermissions = [\"save.flags\"]\n");
        var theirs = new ModManifest(Own: own, OwnRead: new OwnManifest(own));
        Assert.Same(theirs, Add(theirs, null, [], ("Obj_Rupee_Red", 11)));
        Assert.Contains("has save.flags in optionalPermissions, and this needs it in permissions", Assert.Single(_said));
        Assert.Empty(_files);
    }
}
