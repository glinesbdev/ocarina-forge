using System.Text.Json.Nodes;
using OcarinaForge.Import;
using Xunit;
using static OcarinaForge.Project.LongshotPackage;

namespace OcarinaForge.Project.Tests;

/// <summary>A character's day: what Longshot takes of it, what is said of the rest, and the lines that give it.</summary>
[Trait("Area", "Actors")]
public sealed class CharacterDayTests : IDisposable
{
    const string Mod = "local/days", Bank = "Banc/KokiriForest/KokiriForest_Child_Static.bcett.byml.zs", Folk = "Npc_Zz_Girl";

    readonly TempFolder _root = new("forge-days");

    public void Dispose() => _root.Dispose();

    static DaySpot Spot(string name, float x, float z, float face = 0) => new(name, [x, 100, z], face);
    static DayRail Ring(params (float X, float Z)[] points) => new("Round", [.. points.Select(point => new RailPoint(0, [point.X, 100, point.Z], null, null))], true);
    static readonly WalkingBody Walker = new(true, false, [], "", [], []);
    static CharacterDay Day(params DayPart[] parts) => new(parts, []);
    static DayPart Goes(int hour, string place, float x) => new(hour * 60, DayDoes.Goes, Spot(place, x, 0));

    [Fact]
    public void TheLastPartOfTheEveningHoldsUntilTheFirstHour()
    {
        DayPart[] parts = [Goes(12, "Well", 0), Goes(6, "Gate", 5), Goes(20, "Fire", 9)];
        Assert.Equal([2, 2, 1, 1, 0, 2], new[] { 0, 5 * 60 + 59, 6 * 60, 11 * 60, 12 * 60, 23 * 60 }.Select(at => CharacterDay.At(parts, at)));
        Assert.Equal(0, CharacterDay.At([new(null, DayDoes.Goes, Spot("Well", 0, 0))], 300));
        Assert.Equal(-1, CharacterDay.At([], 300));
        Assert.Equal([1, 0, 2], CharacterDay.InOrder(parts).Select(item => item.Index));
    }

    [Fact]
    public void ADayThatCanBeHasNoProblems() => Assert.Empty(new CharacterDay(
        [new(360, DayDoes.Walks, Rail: Ring((0, 0), (5, 0), (5, 5))), Goes(12, "Well", 0), new(1080, DayDoes.GoesHome, Spot("Home", 8, 8)), new(1320, DayDoes.Sleeps, Spot("Bed", 9, 9))],
        [new("Feast", false, [new(null, DayDoes.Goes, Spot("Fire", 3, 3), Animation: "Rest")]), new("Rain", true, [new(null, DayDoes.GoesHome, Spot("Home again", 8, 8))])]).Problems(Walker));

    [Theory]
    [InlineData("no part", 0)]
    [InlineData("Two parts begin at 6:00", 1)]
    [InlineData("needs one for each", 2)]
    [InlineData("Choose the rail", 3)]
    [InlineData("New place", 4)]
    [InlineData("at most 10 parts", 5)]
    [InlineData("at most 9 places in all its days together, and this one to 10", 6)]
    [InlineData("walks one rail", 7)]
    [InlineData("one home, and this one has two: Home and Hut", 8)]
    [InlineData("stop short", 9)]
    [InlineData("Choose the flag", 10)]
    [InlineData("cannot be walked by the hour: its points 1 and 2", 11)]
    public void SaysWhatStopsADay(string text, int which)
    {
        var far = Ring((0, 0), (5, 0), (5, 5));
        var day = which switch
        {
            0 => Day(),
            1 => Day(Goes(6, "Well", 0), Goes(6, "Gate", 5)),
            2 => Day(Goes(6, "Well", 0), new DayPart(null, DayDoes.Goes, Spot("Gate", 5, 0))),
            3 => Day(new DayPart(null, DayDoes.Walks)),
            4 => Day(new DayPart(null, DayDoes.Sleeps)),
            5 => Day([.. Enumerable.Range(0, 11).Select(hour => new DayPart(hour * 60, DayDoes.Walks, Rail: far))]),
            6 => new([.. Enumerable.Range(0, 9).Select(hour => Goes(hour, "Well", 0))], [new("Feast", false, [Goes(6, "Well", 0)])]),
            7 => Day(new DayPart(360, DayDoes.Walks, Rail: far), new DayPart(720, DayDoes.Walks, Rail: far with { Name = "Other" })),
            8 => Day(new DayPart(360, DayDoes.GoesHome, Spot("Home", 0, 0)), new DayPart(720, DayDoes.GoesHome, Spot("Hut", 4, 0))),
            9 => Day(Goes(6, "Well", 0) with { Runs = true }),
            10 => new([], [new("", false, [Goes(6, "Well", 0)])]),
            _ => Day(new DayPart(null, DayDoes.Walks, Rail: far with
            {
                Closed = false, Points = [Stops(0), Stops(0.3f), new(0, [5, 100, 5], null, null)],
            })),
        };
        Assert.Contains(day.Problems(Walker), problem => problem.Text.Contains(text));
    }

    static RailPoint Stops(float x) => new(0, [x, 100, 0], null, null, new Dictionary<string, object?> { ["Dynamic"] = new Dictionary<string, object?> { ["WaitFrame"] = 60f, ["WaitASKeyName"] = "Rest" } });

    [Fact]
    public void ACharacterWithoutAWalkCanOnlyBeThereAtOnce()
    {
        var still = Walker with { Walks = false };
        Assert.Contains("Skips the walk", Assert.Single(Day(Goes(6, "Well", 0)).Problems(still)).Text);
        Assert.Empty(Day(Goes(6, "Well", 0) with { AtOnce = true }).Problems(still));
        Assert.Contains("along a rail", Assert.Single(Day(new DayPart(null, DayDoes.Walks, Rail: Ring((0, 0), (5, 0), (5, 5)))).Problems(still)).Text);
    }

    [Fact]
    public void OtherDaysAloneCannotTakeThePlacesOfTheGamesOwnDay()
    {
        var day = new CharacterDay([], [new("Feast", false, [Goes(6, "Well", 0)])]);
        Assert.Null(day.Beside(new HashSet<string> { "AnchorAction2", "AnchorSleep" }, true));
        Assert.EndsWith("or choose \"goes home\" or \"sleeps\" for the place.", day.Beside(new HashSet<string> { "AnchorAction1" }, false));
        // (its home is taken as well, so that is no way round)
        Assert.EndsWith("or choose \"sleeps\" for the place.", day.Beside(new HashSet<string> { "AnchorAction1", "AnchorGoBackHome" }, false));
        Assert.EndsWith("Give it a usual day of yours too.", new CharacterDay([], [new("Feast", false, [Goes(6, "Well", 0), Goes(12, "Gate", 5)])]).Beside(new HashSet<string> { "AnchorAction2" }, false));
        Assert.Null((day with { Parts = [Goes(6, "Well", 0)] }).Beside(new HashSet<string> { "AnchorAction1" }, false));
    }

    [Theory]
    [InlineData("Act_LookAround", "look around")]
    [InlineData("Act_Wander_Wait", "wander")]
    [InlineData("Rest", "sits on the ground")]
    [InlineData("Act_SitChair_Sleep", "asleep, sitting on a chair")]
    public void AnAnimationIsSaidInWords(string name, string words) => Assert.Equal(words, CharacterDay.Animation(name));

    [Fact]
    public void AStraightRailIsKeptAndARoundOneGetsPoints()
    {
        var straight = DayPaths.Of(Ring((0, 0), (5, 0), (5, 5)).Points, true);
        Assert.Equal((3, 0, ""), (straight.Points.Count, straight.Added, straight.Refused));
        Assert.All(straight.Points, point => Assert.True(point.Corner));

        // A half circle of two points, drawn by its handles alone.
        RailPoint[] bow = [new(0, [0, 100, 0], null, [0, 100, 6]), new(0, [8, 100, 0], [8, 100, 6], null)];
        var bent = DayPaths.Of(bow, false);
        Assert.True(bent.Added > 0 && bent.Apart < DayPaths.Noticed, $"{bent.Added} points, {bent.Apart} m");
        Assert.Contains(bent.Points, point => point.At[2] > 4);
        for (int i = 1; i < bent.Points.Count; i++)
            Assert.True(Math.Sqrt(bent.Points[i].At.Zip(bent.Points[i - 1].At).Sum(pair => Math.Pow(pair.First - pair.Second, 2))) >= DayPaths.Nearest);

        // Of two points in one place the one with the stop stays.
        var stop = DayPaths.Of([new(0, [-4, 100, 0], null, null), Stops(0), new(0, [0.2f, 100, 0], null, null), new(0, [5, 100, 0], null, null)], false);
        Assert.Equal((3, 2f, "Rest"), (stop.Points.Count, stop.Points[1].Wait, stop.Points[1].Animation));

        var many = DayPaths.Of([.. Enumerable.Range(0, 300).Select(i => new RailPoint(0, [30 * MathF.Cos(i * MathF.Tau / 300), 100, 30 * MathF.Sin(i * MathF.Tau / 300)], null, null))], true);
        Assert.Equal("", many.Refused);
        Assert.InRange(many.Points.Count, 3, DayPaths.MostPoints);
        Assert.True(many.Apart < 0.2, $"{many.Apart} m");
    }

    /// <summary>The number Longshot works out for the same parts; the ids are what the schedule finds its placement and its rail by.</summary>
    [Fact]
    public void NamesPlacementsAndPathsAsLongshotDoes()
    {
        Assert.Equal(("KokiriForest", "child"), DayContent.MapOf(Bank));
        Assert.Null(DayContent.MapOf("Banc/KokiriForest/KokiriForest_Child_Dynamic.bcett.byml.zs"));
        Assert.Null(DayContent.MapOf("Banc/FireTemple/FireTemple_Static.bcett.byml.zs"));
        Assert.Matches("^Who[0-9a-f]{8}$", DayContent.PlaceId("res://a.tscn|Static/Rowan"));
        Assert.NotEqual(DayContent.PlaceHash(Mod, Bank, "A"), DayContent.PathHash(Mod, Bank, "A"));
    }

    static PlacedDay Placed(CharacterDay day, PlacementAddition? added = null) => new("Rowan", Folk, Folk, Bank,
        added?.Hash ?? 0x0fe32be04de92356, day, added, added is null ? "" : "Who12345678");

    [Fact]
    public void WritesADayAsLongshotTakesIt()
    {
        var warnings = new List<string>();
        var day = new CharacterDay([Goes(12, "Well", 4) with { Animation = "Rest" }, new(360, DayDoes.Walks, Rail: Ring((0, 0), (5, 0), (5, 5))), new(1320, DayDoes.Sleeps, Spot("Bed", 9, 9, 270), InBed: true)],
            [new("Feast", true, [new(600, DayDoes.GoesHome, Spot("Home", 8, 8), AtOnce: true)])]);
        string module = DayContent.Module(Mod, [Placed(day)], warnings);
        Assert.Empty(warnings);
        string path = $"0x{DayContent.PathHash(Mod, Bank, System.Text.RegularExpressions.Regex.Match(module, "id: \"(Rail[0-9a-f]+)\"").Groups[1].Value):x16}";
        Assert.Contains("import { schedule as daySchedule, path as dayPath } from \"longshot/content\";", module);
        Assert.Contains($"placement: \"0fe32be04de92356\", map: \"KokiriForest\", age: \"child\"", module);
        Assert.Contains("bed: { at: [9, 100, 9], face: -90, inBed: true }", module);
        // In the order of the hours, whatever the author's is.
        Assert.Contains($"    {{ at: \"6:00\", walk: \"{path}\" }},\n    {{ at: \"12:00\", go: [4, 100, 0], face: 0, animation: \"Rest\" }},\n    {{ at: \"22:00\", sleep: true }},\n", module);
        // One part holds all day, and says no hour.
        Assert.Contains("{ flag: \"Feast\", not: true, actions: [\n      { home: true, warp: true },\n", module);
        Assert.Equal("", DayContent.Module(Mod, [], warnings));
    }

    [Fact]
    public void ANewCharacterIsPlacedWithItsSettings()
    {
        var added = new PlacementAddition(DayContent.PlaceHash(Mod, Bank, "Who12345678"), Folk, [1, 100, 2], [0, MathF.PI / 2, 0], [1, 1, 1],
            new Dictionary<string, object?> { ["Speed"] = 5f, ["Many"] = 3, ["Name"] = "x" });
        var placed = Placed(Day(new DayPart(null, DayDoes.Goes, Spot("Well", 4, 0))), added);
        string module = DayContent.Module(Mod, [placed], []);
        Assert.Contains($"dayPlace({{ id: \"Who12345678\", map: \"KokiriForest\", age: \"child\", layer: \"static\", actor: \"{Folk}\", position: [1, 100, 2], rotation: [0, 90, 0]", module);
        var (path, data) = Assert.Single(DayContent.Patches([placed]));
        Assert.Equal("patches/days/KokiriForest_Child_Static.json", path);
        var ops = JsonNode.Parse(data)!["placements"]!.AsArray();
        Assert.Contains(ops, op => (string?)op!["path"] == "Dynamic/Speed" && (string?)op["type"] == "float" && (string?)op["hash"] == $"0x{added.Hash:x16}");
        Assert.Empty(DayContent.Patches([Placed(placed.Day)]));
    }

    /// <summary>Longshot's own check of the module: every function, field and kind of value of it.</summary>
    [LongshotFact]
    public void LongshotTakesTheDays()
    {
        string project = Path.Combine(_root.Path, "project"), source = ModScripts.Path(project);
        Directory.CreateDirectory(source);
        File.WriteAllText(Path.Combine(source, "main.ts"), "import \"./content.ts\";\n");
        File.WriteAllBytes(Path.Combine(ModOverlay.Path(project), LongshotManifest.Toml), LongshotManifest.New(LongshotManifest.Toml, Mod, "Test",
            new ModManifest(Entry: ModScripts.Entry, ScriptPermissions: ["content.add"])));
        var added = new PlacementAddition(DayContent.PlaceHash(Mod, Bank, "Who12345678"), "Npc_Kokiri_009_Child", [1, 100, 2], [0, 1, 0], [1, 1, 1], new Dictionary<string, object?>());
        var lent = new WalkingBody(true, false, ["Def_Move_Walk_U45"], "Npc_Kokiri_MC_Animation", ["Def_Move_Walk_U45_Cba"], []);
        var day = new CharacterDay([new(360, DayDoes.Walks, Rail: Ring((0, 0), (5, 0), (5, 5)) with { Points = [Stops(0), .. Ring((5, 0), (5, 5)).Points] }), Goes(12, "Well", 4) with { Runs = true, Animation = "Rest" },
            new(1320, DayDoes.Sleeps, Spot("Bed", 9, 9), InBed: true)], [new("Feast", true, [new(600, DayDoes.GoesHome, Spot("Home", 8, 8), AtOnce: true)])]);
        File.WriteAllText(Path.Combine(source, "content.ts"), DayContent.LentModule([lent]) + DayContent.Module(Mod,
            [Placed(day) with { Actor = "Npc_Kokiri_008_Child" }, Placed(day, added) with { Actor = "Npc_Kokiri_009_Child" }], []));
        var check = ScriptCheck.Run(LongshotFactAttribute.Program(), project, Mod);
        Assert.True(check.Ran && check.Ok, string.Join("; ", check.Problems.Select(item => $"{item.File}:{item.Line} {item.Text}")));
    }
}
