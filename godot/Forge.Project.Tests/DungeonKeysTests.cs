using OcarinaForge.Import;
using Xunit;
using static OcarinaForge.Project.LongshotPackage;

namespace OcarinaForge.Project.Tests;

/// <summary>Whose keys a map counts, a dungeon of the author's own, and whether there are keys enough for the doors.</summary>
[Trait("Area", "Maps")]
public sealed class DungeonKeysTests : IDisposable
{
    const string Well = "BottomOfTheWell", Woods = "Zz01_Woods", Cellar = "Zz02_Cellar";

    readonly TempFolder _root = new("forge-keys");
    readonly string _dump;
    readonly Dictionary<string, List<PlacementAddition>> _added = new(StringComparer.Ordinal);
    readonly Dictionary<string, BankChanges> _changes = new(StringComparer.Ordinal);

    public DungeonKeysTests()
    {
        _dump = SyntheticDump.Write(Path.Combine(_root.Path, "dump"));
        SyntheticDoors.Add(_dump);
        foreach (string map in new[] { "Plain", "Keyed" })
        {
            // (a chest with a small key, and a locked door)
            SyntheticSwitches.Put(_dump, $"Banc/{map}/{map}_Static.bcett.byml", BymlWriter.Dump(new Dictionary<string, object?>
            {
                ["Actors"] = new List<object?>
                {
                    new Dictionary<string, object?> { ["Hash"] = new BymlU64(1), ["Gyaml"] = "Obj_TBox_A_01", [PlacementParameters.Key] = new Dictionary<string, object?> { [DropContents.Actor] = DungeonKeys.SmallKey } },
                    new Dictionary<string, object?> { ["Hash"] = new BymlU64(2), ["Gyaml"] = SyntheticDoors.Gate, ["Links"] = new List<object?> { new Dictionary<string, object?> { ["Dst"] = new BymlU64(3) } } },
                    new Dictionary<string, object?> { ["Hash"] = new BymlU64(3), ["Gyaml"] = SyntheticDoors.Lock },
                },
            }));
        }
        // (the same door by its number, with no lock)
        SyntheticSwitches.Put(_dump, "Banc/Open/Open_Static.bcett.byml", BymlWriter.Dump(new Dictionary<string, object?>
            { ["Actors"] = new List<object?> { new Dictionary<string, object?> { ["Hash"] = new BymlU64(2), ["Gyaml"] = SyntheticDoors.Gate } } }));
        SyntheticSwitches.Put(_dump, "RSDB/GameBancInfo.Product.111.rstbl.byml", BymlWriter.Dump(new List<object?> { Map("Plain"), Map("Keyed"), Map("Open") }));
        SyntheticSwitches.Put(_dump, "RSDB/DungeonParam.Product.111.rstbl.byml", BymlWriter.Dump(new List<object?> { Row(Well, 5), Row(NewMaps.OwnDungeon, 6) }));
        foreach (string dungeon in new[] { Well, NewMaps.OwnDungeon })
            SyntheticSwitches.Put(_dump, $"{NewMapSource.DungeonFolder}/{dungeon}.game__scene__DungeonParam.bgyml", BymlWriter.Dump(new Dictionary<string, object?> { ["TargetGameData"] = new BymlU32(5) }));
        SyntheticSwitches.Put(_dump, "Banc/GameBancParam/Keyed.game__banc__GameBancParam.bgyml", BymlWriter.Dump(new Dictionary<string, object?> { ["DungeonParam"] = NewMapSource.DungeonParamPath(Well) }));

        static Dictionary<string, object?> Map(string name) => new() { ["__RowId"] = name, ["BancPath"] = $"Work/Banc/{name}/{name}.bcett.yml" };
        static Dictionary<string, object?> Row(string name, uint data) => new() { ["__RowId"] = name, ["TargetGameData"] = new BymlU32(data) };
    }

    public void Dispose() => _root.Dispose();

    /// <summary>The game, and two new maps made from the one without a dungeon.</summary>
    DumpFolder Game(string? first, string? second = null) => NewMaps.Open(new ProjectRequest
    {
        Dump = _dump, NewMaps = [new NewMapEntry { Name = Woods, Label = "Woods", From = "Plain", Dungeon = first }, new NewMapEntry { Name = Cellar, Label = "Cellar", From = "Plain", Dungeon = second }],
    });

    static string Bank(DumpFolder dump, string map) => dump.NewMapBanks(dump.NewMaps.Single(made => made.Name == map)).Single(bank => bank.Contains("Static"));

    /// <summary>Puts locked doors and keys in a map, and says what the export would of them.</summary>
    List<string> Check(DumpFolder dump, params (string Map, int Doors, int Keys)[] maps)
    {
        _added.Clear();
        var doors = new List<DoorTie>();
        ulong next = 0x4000000000000000;
        foreach (var (map, count, keys) in maps)
        {
            string bank = map == "Keyed" ? "Banc/Keyed/Keyed_Static.bcett.byml" : Bank(dump, map);
            var list = _added[bank] = [];
            for (int i = 0; i < count; i++)
            {
                ulong door = next++, held = next++;
                list.Add(New(door, SyntheticDoors.Gate) with { Extra = new Dictionary<string, object?> { ["Links"] = new List<object?> { new Dictionary<string, object?> { ["Dst"] = new BymlU64(held) } } } });
                list.Add(New(held, SyntheticDoors.Lock));
                doors.Add(new DoorTie($"Actors/{map}{i}", bank, door, SyntheticDoors.Gate) { Lock = DoorLock.SmallKey });
            }
            for (int i = 0; i < keys; i++) list.Add(New(next++, "Obj_TBox_A_01") with { Parameters = new Dictionary<string, object?> { [DropContents.Actor] = DungeonKeys.SmallKey } });
        }
        var said = new List<string>();
        DungeonKeys.Check(dump, doors, _added, _changes, said);
        return said;

        static PlacementAddition New(ulong hash, string actor) => new(hash, actor, [0, 0, 0], [0, 0, 0], [1, 1, 1]);
    }

    [Fact]
    public void AMapsKeysGoToItsDungeon()
    {
        var dump = Game(NewMaps.OwnDungeon);
        Assert.Equal(NewMaps.OwnDungeon, DungeonKeys.DungeonOf(dump, Bank(dump, Woods)));
        Assert.Null(DungeonKeys.DungeonOf(dump, Bank(dump, Cellar)));
        Assert.Equal(Well, DungeonKeys.DungeonOf(dump, "Banc/Keyed/Keyed_Static.bcett.byml"));
        Assert.Contains(NewMaps.OwnDungeon, NewMaps.Dungeons(dump));
        Assert.Equal(("Its own", Well), (NewMaps.DungeonWord(NewMaps.OwnDungeon), NewMaps.DungeonWord(Well)));
    }

    /// <summary>An old project has the dungeon by its name in the game, and a new one is written the same.</summary>
    [Fact]
    public void ItsOwnIsKeptInTheProjectByTheGamesName()
    {
        string project = Path.Combine(_root.Path, "project");
        Directory.CreateDirectory(project);
        ManifestStore.SaveRequest(project, new ProjectRequest { Dump = _dump, NewMaps = [new NewMapEntry { Name = Woods, Label = "Woods", From = "Plain" }, new NewMapEntry { Name = Cellar, Label = "Cellar", From = "Plain" }] });
        NewMaps.SetDungeon(project, Woods, NewMaps.OwnDungeon);
        // (two floors of one dungeon)
        NewMaps.SetDungeon(project, Cellar, NewMaps.OwnDungeon);
        Assert.Equal(["FinalBattleField", "FinalBattleField"], ManifestStore.LoadRequest(project).NewMaps.Select(map => map.Dungeon));
    }

    /// <summary>A new map can be deleted and made again from another one under the same name, in one run of the editor.</summary>
    [Fact]
    public void AMapMadeAgainFromAnotherHasTheLocksOfThat()
    {
        foreach (var (from, held) in new[] { ("Plain", DoorLock.SmallKey), ("Open", DoorLock.None) })
        {
            var dump = NewMaps.Open(new ProjectRequest { Dump = _dump, NewMaps = [new NewMapEntry { Name = Woods, Label = "Woods", From = from }] });
            Assert.Equal(held, DungeonDoors.LockOf(dump, [Bank(dump, Woods)], SyntheticDoors.Gate, 2));
        }
    }

    [Fact]
    public void AMapThatCountsNoKeysIsSaid()
    {
        Assert.Contains("1 door is locked, and this map counts no keys, so no key opens it. Give the map a dungeon", Assert.Single(Check(Game(null), (Woods, 1, 1))));
        Assert.Contains("so no key opens them", Assert.Single(Check(Game(null), (Woods, 2, 2))));
    }

    [Fact]
    public void FewerKeysThanDoorsIsSaid()
    {
        // The map it is made from brings one door and one key.
        var dump = Game(NewMaps.OwnDungeon);
        Assert.Empty(Check(dump, (Woods, 2, 2)));
        string said = Assert.Single(Check(dump, (Woods, 2, 1)));
        Assert.Contains("3 doors are locked with a small key, and there are 2 small keys", said);
        // What the author took out of the map is not counted.
        (_changes[Bank(dump, Woods)] = new BankChanges()).Removals.Add(1);
        Assert.Contains("and there is 1 small key", Assert.Single(Check(dump, (Woods, 1, 1))));
        _changes.Clear();
        // The floors of one dungeon share its keys.
        Assert.Empty(Check(Game(NewMaps.OwnDungeon, NewMaps.OwnDungeon), (Woods, 2, 1), (Cellar, 1, 2)));
        Assert.Single(Check(Game(NewMaps.OwnDungeon, NewMaps.OwnDungeon), (Woods, 2, 1), (Cellar, 1, 1)));
        // In the game's own dungeon there are keys Forge does not know of.
        Assert.Empty(Check(Game(null), ("Keyed", 3, 0)));
    }
}
