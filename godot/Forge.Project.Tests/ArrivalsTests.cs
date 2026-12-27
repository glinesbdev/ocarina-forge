using OcarinaForge.Import;
using Xunit;
using static OcarinaForge.Project.LongshotPackage;

namespace OcarinaForge.Project.Tests;

/// <summary>The exits that receive Link where he arrives: which start points get one, where it stands, and what is said.</summary>
[Trait("Area", "Maps")]
public sealed class ArrivalsTests : IDisposable
{
    const string Cave = "Banc/Cave/Cave_Static.bcett.byml", CaveDynamic = "Banc/Cave/Cave_Dynamic.bcett.byml",
        RoomStatic = "Banc/Room/Room_Static.bcett.byml";
    const ulong Door = 0xe1, DoorStart = 0xa1, BareStart = 0xa2;

    readonly TempFolder _root = new("forge-arrivals");
    readonly DumpFolder _dump;
    readonly List<string> _said = [];
    readonly Dictionary<string, List<PlacementEdit>> _edits = new(StringComparer.Ordinal);
    readonly Dictionary<string, List<PlacementAddition>> _added = new(StringComparer.Ordinal);
    readonly Dictionary<string, BankChanges> _changes = new(StringComparer.Ordinal);
    readonly HashSet<ulong> _used = [];

    public ArrivalsTests()
    {
        string dump = SyntheticDump.Write(Path.Combine(_root.Path, "dump"));
        // A map with an exit and its start point, and one that only an event of its own takes Link to.
        Game(Cave, Place(NewExits.Actor, Door, "Door", 10));
        Game(CaveDynamic, Place("StartPos", DoorStart, "Door", 20), Place("StartPos", BareStart, "Bare", 30));
        Game(RoomStatic);
        _dump = DumpFolder.Open(dump);

        void Game(string path, params object?[] actors)
        {
            string file = Path.Combine(dump, "romfs", path);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllBytes(file, BymlWriter.Dump(new Dictionary<string, object?> { ["Actors"] = actors.ToList() }));
        }

        static object Place(string actor, ulong hash, string name, float x) => new Dictionary<string, object?>
        {
            ["Gyaml"] = actor, ["Hash"] = new BymlU64(hash), ["Name"] = name, ["Translate"] = new List<object?> { x, 1f, 2f },
        };
    }

    public void Dispose() => _root.Dispose();

    void Start(string bank, string name, float x) => Put(bank, "StartPos", name, x);

    void Put(string bank, string actor, string name, float x)
    {
        if (!_added.TryGetValue(bank, out var list)) _added.Add(bank, list = []);
        list.Add(new PlacementAddition((ulong)(0xf0 + list.Count), actor, [x, 1, 2], [0, 1, 0], [1, 1, 1],
            Extra: new Dictionary<string, object?> { ["Name"] = name }));
    }

    IReadOnlySet<ulong> Add((string, string)[]? leads = null, string[]? touched = null, (string, string, ExitPose)[]? boxes = null) =>
        Arrivals.Add(_dump, "local/test", leads ?? [], touched ?? [], boxes ?? [], _edits, _added, _changes, _used, _said);

    List<PlacementAddition> Exits(string bank) => [.. _added.GetValueOrDefault(bank, []).Where(added => added.Gyaml == NewExits.Actor)];

    [Fact]
    public void ANewStartPointGetsAnExitOfItsNameAsTheGameMakesOne()
    {
        Start(CaveDynamic, "FromForest", 40);
        var made = Add();
        var exit = Assert.Single(Exits(CaveDynamic));
        Assert.Equal([exit.Hash], made);
        Assert.Equal("FromForest", exit.Extra!["Name"]);
        Assert.Equal([40f, 6, 2], exit.Translate);
        // Nothing but its name and that it has no mark on the map: it leads nowhere and nothing is tied to it.
        Assert.Equal([new("IsNoDisplayMapIcon", true)], exit.Parameters!);
        Assert.Single(exit.Extra);
        Assert.Empty(_changes);
        Assert.Empty(_said);
        // It has the same id at every export, and a second look adds no second one.
        Assert.Empty(Add());
        _added.Clear();
        _used.Clear();
        Start(CaveDynamic, "FromForest", 40);
        Assert.Equal(made, Add());
    }

    [Fact]
    public void ANewStartPointWithAnExitOfItsNameNeedsNoOther()
    {
        Start(CaveDynamic, "Gate", 40);
        Put(Cave, NewExits.Actor, "Gate", 45);
        Assert.Empty(Add());
        Assert.Empty(_said);
    }

    [Fact]
    public void AMapOfOneFileHasItThere()
    {
        Start(RoomStatic, "Middle", 0);
        ulong made = Assert.Single(Add());
        Assert.Equal(made, Assert.Single(Exits(RoomStatic)).Hash);
    }

    [Fact]
    public void AStartPointOfTheGamesGetsOneOnlyWhenAnExitLeadsThere()
    {
        Assert.Empty(Add([("Cave", "Door"), ("Nowhere", "Door"), ("Cave", ""), ("", "Bare")], touched: ["Cave"]));
        Assert.Equal(Assert.Single(Add([("Cave", "Bare")])), Assert.Single(Exits(CaveDynamic)).Hash);
        Assert.Equal([30f, 6, 2], Exits(CaveDynamic)[0].Translate);
        Assert.Empty(_said);
    }

    [Theory, InlineData(false), InlineData(true)]
    public void AnExitTakenOutLeavesOneForItsStartPoint(bool hidden)
    {
        var change = _changes[Cave] = new BankChanges();
        if (hidden) change.Hidden.Add(new HiddenPlacement(Door, 0, false, ""));
        else change.Removals.Add(Door);
        Add();
        Assert.Equal("Door", Assert.Single(Exits(CaveDynamic)).Extra!["Name"]);
        // With its start point taken out too there is nothing to arrive at.
        _added.Clear();
        (_changes[CaveDynamic] = new BankChanges()).Removals.Add(DoorStart);
        Assert.Empty(Add());
    }

    [Fact]
    public void AStartPointMovedFarFromItsExitIsSaid()
    {
        _edits[CaveDynamic] = [new PlacementEdit(DoorStart, "Translate", [30, 1, 2])];
        Assert.Empty(Add(touched: ["Cave"]));
        Assert.Empty(_said);
        _edits[CaveDynamic] = [new PlacementEdit(DoorStart, "Translate", [100, 1, 2])];
        Assert.Empty(Add(touched: ["Cave"]));
        Assert.Contains("start point Door is 90 m from the exit of the same name", Assert.Single(_said));
        // Moved together they are as they were.
        _said.Clear();
        _edits[Cave] = [new PlacementEdit(Door, "Translate", [95, 1, 2])];
        Assert.Empty(Add(touched: ["Cave"]));
        Assert.Empty(_said);
    }

    [Fact]
    public void AStartPointInsideAnExitsBoxIsSaid()
    {
        // 6 m long and 2 m wide, turned a quarter: it reaches along z.
        var box = new ExitPose([30, 1, 7], [0, (float)(Math.PI / 2), 0], [6, 2, 1]);
        Add(boxes: [(Cave, "Exits/Exit_Out", box)]);
        Assert.Contains("start point Bare stands in the box of Exits/Exit_Out", Assert.Single(_said));
        _said.Clear();
        Add(boxes: [(Cave, "Exits/Exit_Out", box with { Rotate = [0, 0, 0] })]);
        Assert.Empty(_said);
    }
}
