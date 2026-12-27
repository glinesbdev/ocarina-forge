using OcarinaForge.Import;
using Xunit;
using static OcarinaForge.Project.LongshotPackage;

namespace OcarinaForge.Project.Tests;

/// <summary>New exits: the parts each has, how they are tied together, and where one can lead.</summary>
[Trait("Area", "Maps")]
public sealed class NewExitsTests : IDisposable
{
    const string Bare = "Banc/A/A_Static.bcett.byml", Full = "Banc/B/B_Static.bcett.byml", FullDynamic = "Banc/B/B_Dynamic.bcett.byml";

    readonly TempFolder _root = new("forge-exits");
    readonly DumpFolder _dump;
    readonly List<string> _said = [];
    readonly Dictionary<string, List<PlacementAddition>> _added = new(StringComparer.Ordinal);
    readonly Dictionary<string, BankChanges> _changes = new(StringComparer.Ordinal);

    public NewExitsTests()
    {
        string dump = SyntheticDump.Write(Path.Combine(_root.Path, "dump"));
        void Game(string path, object? value)
        {
            string file = Path.Combine(dump, "romfs", path);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllBytes(file, BymlWriter.Dump(value));
        }
        Game(Bare, new Dictionary<string, object?> { ["Actors"] = new List<object?>() });
        Game(Full, new Dictionary<string, object?>
        {
            ["Actors"] = new List<object?>
            {
                Exit("One", "Dm_Door"), Exit("Two", "Dm_Door"), Exit("Three", NewExits.PlainArrive), Exit("Four", "Dm_Boat"),
            },
            ["AiGroups"] = new List<object?>(), ["SimultaneousGroups"] = new List<object?>(), ["FarDeleteGroups"] = new List<object?>(),
        });
        Game(FullDynamic, new Dictionary<string, object?> { ["Actors"] = new List<object?>() });
        Game("RSDB/GameBancInfo.Product.111.rstbl.byml", new List<object?>
        {
            Row("Field_Adult"), Row("Field_Child"), Row("Shrine"), Row("DarkLinkStage"),
        });
        Game("Banc/BancBasedResource/StartPos.byml", new Dictionary<string, object?>
        {
            ["Field_Child"] = Starts("", "FromShrine"), ["Field_Adult"] = Starts("", "FromShrine"), ["Shrine"] = Starts("Door"),
        });
        _dump = DumpFolder.Open(dump);

        static object Row(string name) => new Dictionary<string, object?> { ["__RowId"] = name };
        static object Starts(params string[] names) => names.ToDictionary(name => name, _ => (object?)new Dictionary<string, object?>());
        static object Exit(string name, string arrive) => new Dictionary<string, object?>
        {
            ["Gyaml"] = NewExits.Actor, ["Hash"] = new BymlU64((ulong)name.Length * 7 + name[0]), ["Name"] = name,
            ["Dynamic"] = new Dictionary<string, object?> { [NewExits.ChildMap] = "Shrine", [NewExits.Arrive] = arrive },
        };
    }

    public void Dispose() => _root.Dispose();

    static ExitPose At(float x, float scale = 1) => new([x, 0, 0], [0, 0, 0], [scale, scale, scale]);

    static NewExit Exit(string name = "ToShrine") => new($"Actors/Exits/Exit_{name}", name, NewExits.Settings("Shrine", "Shrine", "Door"),
        At(1), At(2, 5), [(NewExits.Go, At(3)), (NewExits.Horse, At(4))]);

    BankChanges Of(string bank) => _changes.TryGetValue(bank, out var held) ? held : _changes[bank] = new BankChanges();

    static ulong Number(object? value) => Assert.IsType<BymlU64>(value).Value;
    static List<Dictionary<string, object?>> Entries(object? list) => [.. Assert.IsType<List<object?>>(list).Cast<Dictionary<string, object?>>()];

    [Fact]
    public void AnExitHasTheGamesPartsTiedAsTheGameTiesThem()
    {
        var exits = new NewExits(_dump, "local/test", _said);
        ulong hash = exits.Add(Full, Exit(), [], _added);
        exits.Finish(Of);
        Assert.Empty(_said);

        var parts = _added[Full];
        Assert.Equal([NewExits.Anchor, NewExits.Anchor, NewExits.Actor, "Area"], parts.Select(part => part.Gyaml));
        Assert.Equal(parts.Select(part => part.Hash).Order(), exits.Hashes.Order());
        var exit = parts[2];
        Assert.Equal((hash, "ToShrine"), (exit.Hash, exit.Extra!["Name"]));
        Assert.Equal("Shrine", exit.Parameters![NewExits.ChildMap]);
        Assert.Equal(NewExits.PlainArrive, exit.Parameters[NewExits.Arrive]);
        // Both anchors carry the names the game's events find them by, and the exit links to each.
        Assert.Equal([NewExits.Go, NewExits.Horse], parts.Take(2).Select(part => part.Extra!["Name"]));
        Assert.Equal(parts.Take(2).Select(part => (part.Hash, hash)),
            Entries(exit.Extra["Links"]).Select(link => (Number(link["Dst"]), Number(link["Src"]))));

        var group = Assert.Single(Of(Full).Groups);
        Assert.False(group.Creates);
        // The logic file finds the two by these names, so they are the same for every exit and are not made from its hashes.
        Assert.Equal([("Area_6674", "Area_6674", parts[3].Hash),
            ("FieldAndDungeonEntranceEventRequestActor_57cf", "FieldAndDungeonEntranceEventRequestActor_57cf", hash)],
            Entries(group.Group["References"]).Select(member => (member["Id"], member["Path"], Number(member["Reference"]))));
        Assert.Equal(["SimultaneousGroups", "FarDeleteGroups"], Of(Full).Lists.Select(list => list.Key));
        Assert.All(Of(Full).Lists, list =>
        {
            Assert.Equal([parts[3].Hash, hash], list.Members);
            Assert.False(list.Creates);
        });
    }

    [Fact]
    public void AMapWithoutTheListsGetsEachOfThemOnce()
    {
        var exits = new NewExits(_dump, "local/test", _said);
        var used = new HashSet<ulong>();
        exits.Add(Bare, Exit(), used, _added);
        exits.Add(Bare, Exit("Second"), used, _added);
        // A prefab placed in the map has made one of the lists already.
        Of(Bare).Lists.Add(new ListAddition("FarDeleteGroups", [1, 2], Creates: true));
        exits.Finish(Of);
        Assert.Equal([true, false], Of(Bare).Groups.Select(group => group.Creates));
        Assert.Equal([("FarDeleteGroups", true), ("SimultaneousGroups", true), ("FarDeleteGroups", false),
            ("SimultaneousGroups", false), ("FarDeleteGroups", false)], Of(Bare).Lists.Select(list => (list.Key, list.Creates)));
        Assert.Equal(8, used.Count);
        Assert.Equal(8, _added[Bare].Select(part => part.Hash).Distinct().Count());
    }

    [Fact]
    public void ItsIdsAreTheSameAtEveryExportAndAnotherModsAreNot()
    {
        ulong Hash(string mod) => new NewExits(_dump, mod, _said).Add(Full, Exit(), [], new(StringComparer.Ordinal));
        Assert.Equal(Hash("local/test"), Hash("local/test"));
        Assert.NotEqual(Hash("local/test"), Hash("local/other"));
    }

    [Fact]
    public void AnExitThatCannotWorkIsLeftOutAndSaysWhy()
    {
        var exits = new NewExits(_dump, "local/test", _said);
        var used = new HashSet<ulong>();
        foreach (var exit in new[]
        {
            Exit("2nd"), Exit() with { Box = null }, Exit() with { Anchors = [(NewExits.Go, At(3))] },
            Exit() with { Settings = NewExits.Settings() },
        }) Assert.Equal(0ul, exits.Add(Full, exit, used, _added));
        exits.Finish(Of);
        Assert.Empty(_added);
        Assert.Empty(_changes);
        Assert.Collection(_said,
            said => Assert.Contains("name its node Exit_<name>", said), said => Assert.Contains("no box for Link to walk into", said),
            said => Assert.Contains("no HorsePos", said), said => Assert.Contains("leads nowhere yet", said));
    }

    [Fact]
    public void AnExitsPartsStayTogetherInTheStaticFileWithoutAWarning()
    {
        var exits = new NewExits(_dump, "local/test", _said);
        exits.Add(Full, Exit(), [], _added);
        exits.Finish(Of);
        // A pot beside it has nothing that ties it to the file.
        _added[Full].Add(new PlacementAddition(77, "Obj_Pot", [0, 0, 0], [0, 0, 0], [1, 1, 1], null));
        NewPlacements.ToDynamicLayer(_dump, _added, _changes, _said, exits.Hashes);
        Assert.Equal((4, 77ul), (_added[Full].Count, Assert.Single(_added[FullDynamic]).Hash));
        Assert.Empty(_said);
        NewPlacements.ToDynamicLayer(_dump, _added, _changes, _said);
        Assert.Contains("4 new placements stay", Assert.Single(_said));
    }

    [Fact]
    public void ItsChoicesAreTheGamesMapsAndTheProjectsOwn()
    {
        var choices = new NewExitChoices(_dump, [new NewMapEntry { Name = "Zz01_Cave_Child", From = "Shrine" }]);
        Assert.Equal([("Your maps", "Zz01_Cave_Child"), ("The game's maps", "Field_Child, Shrine")],
            choices.Maps("child").Select(group => (group.Heading, string.Join(", ", group.Values))));
        Assert.Equal([("Your maps", ""), ("The game's maps", "Field_Adult, Shrine")],
            choices.Maps("adult").Select(group => (group.Heading, string.Join(", ", group.Values))));
        Assert.Equal(["FromShrine"], choices.StartPoints("Field_Child"));
        // A new map has the start points of the map it was made from, and those the project adds.
        Assert.Equal(["Door", "Mine"], choices.StartPoints("Zz01_Cave_Child", map => map == "Zz01_Cave_Child" ? ["Mine"] : []).Order());
        Assert.Equal([NewExits.PlainArrive, "Dm_Door", "Dm_Boat"], choices.Arrivals());
        Assert.Equal(("Field_Adult", "Shrine", null), (choices.OtherAge("Field_Child"), choices.OtherAge("Shrine"), choices.OtherAge("Zz01_Cave_Child")));
    }

    [Fact]
    public void WhatIsWrongWithADestinationIsSaid()
    {
        var choices = new NewExitChoices(_dump, []);
        Assert.Empty(choices.Problems(NewExits.Settings("Field_Child", "Field_Adult", "FromShrine"), "Shrine"));
        Assert.Empty(choices.Problems(NewExits.Settings("Field_Child", "Field_Adult", "Mine"), "Shrine", _ => ["Mine"]));
        Assert.Equal(["Field_Child has no start point named Door."],
            choices.Problems(NewExits.Settings("Field_Child", "Shrine", "Door"), "Shrine"));
        Assert.Equal(["There is no map named Feild_Child, in the game or in this project.", "It leads nowhere for Link as an adult."],
            choices.Problems(NewExits.Settings("Feild_Child", "", "Door"), "Shrine"));
        Assert.Contains("No start point is chosen in Shrine", Assert.Single(choices.Problems(NewExits.Settings("Shrine", "Shrine"), "Shrine")));
    }

    [Fact]
    public void AMapOfOneAgeLeadsNowhereForTheOther()
    {
        var choices = new NewExitChoices(_dump, []);
        Assert.Empty(choices.Problems(NewExits.Settings("Field_Child", "", "FromShrine"), "Field_Child"));
        // (nor is what stands there for the other looked at)
        Assert.Empty(choices.Problems(NewExits.Settings("Field_Child", "Feild_Adult", "FromShrine"), "Field_Child"));
        Assert.Equal(["It leads nowhere for Link as an adult."], choices.Problems(NewExits.Settings("Field_Child", "", "FromShrine"), "Field_Adult"));
    }

    [Fact]
    public void AStartPointOfABlankMapThatNobodyPlacedIsSaid()
    {
        var choices = new NewExitChoices(_dump, [new NewMapEntry { Name = "Zz01_Cave_Child", From = "Shrine", Kind = NewMaps.BlankKind },
            new NewMapEntry { Name = "Zz02_Copy_Child", From = "Shrine" }]);
        IReadOnlyList<string> Said(string map, params string[] placed) => choices.Problems(NewExits.Settings(map, "", "Door"), "Field_Child", _ => placed);

        Assert.StartsWith("Door in Zz01_Cave_Child is still where Shrine had it, and nothing is built there", Assert.Single(Said("Zz01_Cave_Child", "Mine")));
        Assert.Empty(Said("Zz01_Cave_Child", "Door"));
        Assert.Empty(Said("Zz02_Copy_Child"));
    }
}
