using OcarinaForge.Import;
using Xunit;
using static OcarinaForge.Project.Tests.SyntheticWalkers;

namespace OcarinaForge.Project.Tests;

/// <summary>What is read of a character for its day: its walk, what it can do at a place, the game's own day, and the ground it walks on.</summary>
[Trait("Area", "Actors")]
public sealed class WalkingBodyTests : IDisposable
{
    readonly TempFolder _root = new("forge-walkers");
    readonly DumpFolder _dump;

    public WalkingBodyTests()
    {
        string dump = SyntheticDump.Write(Path.Combine(_root.Path, "dump"));
        Write(dump);
        _dump = DumpFolder.Open(dump);
    }

    public void Dispose() => _root.Dispose();

    [Fact]
    public void ABodyWithEveryClipWalksAndRuns()
    {
        var boy = WalkingBody.Of(_dump, Boy);
        Assert.Equal((true, true, "", 0), (boy.Walks, boy.Runs, boy.Lender, boy.Missing.Count));
        // Only what stands for doing something, and only where the clip is there.
        Assert.Equal(["Act_Wave: Act_Point", "Rest_Sleep: Rest_Doze"], boy.Animations.Select(item => $"{item.Name}: {item.Clip}"));
        Assert.Equal((true, "asleep, sitting on the ground"), (boy.Animations[1].Sleeps, boy.Animations[1].Looks));
    }

    [Fact]
    public void ABodyWithTheStraightWalkAloneIsLentTheRestByItsOwnPeople()
    {
        var lass = WalkingBody.Of(_dump, Lass);
        Assert.Equal((true, false, "Npc_Zz_Boy_Animation", 32), (lass.Walks, lass.Runs, lass.Lender, lass.Missing.Count));
        Assert.Equal(lass.Missing.Select(clip => clip + "_Cba"), lass.Lent);
        string module = DayContent.LentModule([lass, lass]);
        Assert.Contains("{ game: \"Npc_Zz_Boy_Animation\", clip: \"Def_Move_Walk_Curve_L90_Cba\" }", module);
        Assert.Single(module.Split('\n'), line => line.StartsWith("lentClips("));
        Assert.Matches("^M[0-9a-f]{8}_Walk[0-9a-f]{8}$", DayContent.Lent("local/x", lass));
        Assert.Null(DayContent.Lent("local/x", WalkingBody.Of(_dump, Boy)));

        var still = WalkingBody.Of(_dump, Still);
        Assert.Equal((false, false, "", "Sleep"), (still.Walks, still.Runs, still.Lender, Assert.Single(still.Animations).Name));
    }

    /// <summary>The clips of a walk are of no use to a character whose walk is an empty place (the girls Npc_Kokiri_012 and others).</summary>
    [Fact]
    public void ABodyWhoseWalkIsAnEmptyPlaceDoesNotWalk()
    {
        var doll = WalkingBody.Of(_dump, Doll);
        Assert.Equal((false, false, "", 0, "Act_Wave"), (doll.Walks, doll.Runs, doll.Lender, doll.Missing.Count, Assert.Single(doll.Animations).Name));
        Assert.Contains("cannot go there", Assert.Single(new CharacterDay([Goes(6, "Well", 2, 9)], []).Problems(doll)).Text);
        Assert.Empty(new CharacterDay([Goes(6, "Well", 2, 9) with { AtOnce = true }], []).Problems(doll));
    }

    [Fact]
    public void SaysWhoseBrainDoesMoreThanKeepToADay()
    {
        Assert.Equal((ActorBehaviour.UsualBrain, "Npc_Blocker.brain.root"), (ActorBehaviour.Brain(_dump, Boy), ActorBehaviour.Brain(_dump, Doll)));
        Assert.Equal("", ActorBehaviour.Brain(_dump, "Npc_Nobody"));
        Assert.Null(CharacterDay.WaysOfItsOwn(ActorBehaviour.UsualBrain));
        Assert.Contains("stands in Link's way", CharacterDay.WaysOfItsOwn("Npc_Blocker.brain.root"));
        Assert.Contains("keeps watch for Link", CharacterDay.WaysOfItsOwn("NpcSecurityGuard.brain.root"));
        Assert.Contains("has ways of its own", CharacterDay.WaysOfItsOwn("Navi.brain.root"));
        Assert.Contains("may stay where it stands", CharacterDay.WaysOfItsOwn(""));
    }

    [Fact]
    public void TheGamesOwnDayIsReadInTheOrderOfItsHours()
    {
        Assert.Equal("6:00 walks its rail, 12:30 goes to a place, 18:00 goes home", ActorDay.Read(_dump, Boy)!.Words);
        Assert.Equal("stays where it stands; 1 other day in the story", ActorDay.Read(_dump, Lass)!.Words);
        Assert.Null(ActorDay.Read(_dump, Still));
        Assert.Equal([Lass], StoryDays.Of(_dump));
    }

    /// <summary>Two rooms 10 m wide with a doorway between them, and a third nothing leads to.</summary>
    static MapNavigation Rooms(float door) => MapNavigation.From(
        [new(0, 0, 0), new(10, 0, 0), new(10, 0, 4), new(10, 0, 4 + door), new(10, 0, 10), new(0, 0, 10),
            new(12, 0, 4), new(12, 0, 4 + door), new(12, 0, 0), new(22, 0, 0), new(22, 0, 10), new(12, 0, 10),
            new(40, 0, 0), new(50, 0, 0), new(50, 0, 10), new(40, 0, 10)],
        [[0, 1, 2, 3, 4, 5], [2, 6, 7, 3], [8, 9, 10, 11, 7, 6], [12, 13, 14, 15]]);

    [Fact]
    public void AWayGoesThroughTheDoorAndSaysHowNarrowItIs()
    {
        var wide = Rooms(1);
        var (from, to) = (wide.At(new(2, 0.2f, 9))!, wide.At(new(20, 0, 9))!);
        var way = wide.Between(from, to)!;
        Assert.InRange(way.Room, 0.9, 1.1);
        Assert.All(way.Points.Where(point => point.X is > 9 and < 13), point => Assert.InRange(point.Z, 3.9f, 5.1f));
        Assert.Equal((2f, 20f), (way.Points[0].X, way.Points[^1].X));

        var narrow = Rooms(0.2f);
        var tight = narrow.Between(narrow.At(new(2, 0, 9))!, narrow.At(new(20, 0, 9))!)!;
        Assert.True(tight.Room < MapNavigation.Person, $"{tight.Room} m");
        Assert.InRange(tight.Narrowest.X, 9.9f, 12.1f);
        // Another part of the same map, without a way there.
        Assert.Null(narrow.Between(narrow.At(new(2, 0, 9))!, narrow.At(new(45, 0, 5))!));
    }

    [Fact]
    public void ASpotIsPutOnTheGroundAndOneFarFromItHasNone()
    {
        var rooms = Rooms(1);
        Assert.Equal((0.0, 1.5), (rooms.At(new(5, 1.5f, 5))!.Off, Math.Round(rooms.At(new(5, 1.5f, 5))!.Below, 3)));
        Assert.Equal(1, rooms.At(new(-1, 0, 5))!.Off, 3);
        Assert.Null(rooms.At(new(31, 0, 5)));
        Assert.Null(MapNavigation.Of(_dump, "Banc/KokiriForest/KokiriForest_Child_Static.bcett.byml"));
    }

    static DaySpot Spot(string name, float x, float z, float y = 0) => new(name, [x, y, z], 0);
    static DayPart Goes(int hour, string place, float x, float z, float y = 0) => new(hour * 60, DayDoes.Goes, Spot(place, x, z, y));

    [Fact]
    public void SaysWhichPlacesOfADayNobodyReaches()
    {
        IReadOnlyList<DayHint> Look(double door, float[] stands, params DayPart[] parts) =>
            DayGround.Look(Rooms((float)door), new CharacterDay(parts, []), stands, [("Rowan", [5, 0, 5])]);
        float[] here = [2, 0, 9];
        Assert.Empty(Look(1, here, Goes(6, "Well", 2, 9), Goes(12, "Gate", 20, 9)));
        // One part alone is gone to from where the character is placed.
        Assert.Contains("No way leads from where it is placed to Isle", Assert.Single(Look(1, here, Goes(0, "Isle", 45, 5) with { From = null })).Text);

        var narrow = Assert.Single(Look(0.2, here, Goes(6, "Well", 2, 9), Goes(12, "Gate", 20, 9)), hint => hint.Part == 1);
        Assert.Equal((false, null), (narrow.Serious, narrow.Ground));
        Assert.Contains("is narrow at (1", narrow.Text);

        var off = Look(1, here, Goes(6, "Well", -1, 5), Goes(12, "Roof", 5, 9, 2), Goes(18, "Sea", 31, 5), Goes(20, "Rowan's seat", 5.2f, 5));
        Assert.Equal(["Well is 1.0 m beside the ground that characters walk on, so one stops short of it.", "Roof is 2.0 m above the ground.",
            "Sea is on no ground that characters walk on, so nobody gets there.",
            "Rowan's seat is 0.2 m from where Rowan stands. Two characters that close push each other."], off.Select(hint => hint.Text));
        // What "Put on the ground" takes.
        Assert.Equal([[0, 0, 5], [5, 0, 9], null], off.Take(3).Select(hint => hint.Ground));
        // One that skips the walk may lie on a bed above the ground, or stand where no way leads.
        Assert.Empty(Look(1, here, Goes(6, "Bed", 5, 9, 0.9f) with { AtOnce = true }, Goes(12, "Isle", 45, 5) with { AtOnce = true }));

        var rail = new DayRail("Round", [.. new[] { 2f, 9f, 31f }.Select(x => new RailPoint(0, [x, 0, 9], null, null))], false);
        Assert.Contains("Round leaves the ground", Assert.Single(Look(1, here, new DayPart(null, DayDoes.Walks, Rail: rail))).Text);
    }

    /// <summary>The parts of an export meet here: a girl who lacks the walk is lent it and has a day, and a copy of her has both with its own lines.</summary>
    [Fact]
    public void AnExportLendsTheWalkAndGivesTheDay()
    {
        const string bank = "Banc/KokiriForest/KokiriForest_Child_Static.bcett.byml.zs", id = "local/days";
        string project = Path.Combine(_root.Path, "project");
        Directory.CreateDirectory(project);
        ModBuild Build(params PlacedDay[] days)
        {
            var mod = new ModBuild(_dump, project, id, current: true, [], []) { Name = "test", Manifest = new(), Days = days };
            ModParts.Add(mod, ModTurn.AfterMaps);
            return mod;
        }
        Assert.Empty(Build().Files);
        var day = new CharacterDay([Goes(6, "Well", 0, 0), Goes(12, "Gate", 5, 0)], []);
        var mod = Build(new PlacedDay("The lass", Lass, Lass, bank, 0x12, day), new PlacedDay("The boy", Boy, Boy, bank, 0x34, day));
        Assert.Empty(mod.Warnings);
        string module = System.Text.Encoding.UTF8.GetString(Assert.Single(mod.Files, file => file.Path.EndsWith("content.ts", StringComparison.Ordinal)).Data);
        string lent = DayContent.Lent(id, WalkingBody.Of(_dump, Lass))!;
        Assert.Equal(2, module.Split("daySchedule({").Length - 1);
        Assert.Equal($"changeActor({{ actor: \"{Lass}\", animations: [{{ made: \"{lent}\", order: \"last\" }}] }});", Assert.Single(ActorChanges.Module(mod.Actors).Split('\n'), line => line.StartsWith("changeActor(")));
        Assert.Contains("lentClips({", module);
        Assert.Contains(DayActors.MadeAnimations, mod.Manifest.Requires!);
        var needs = LongshotNeeds.Of(mod.Files);
        Assert.Contains("content.animationFile", needs.Features);

        // One that skips the walk at every hour needs none.
        var still = Build(new PlacedDay("The lass", Lass, Lass, bank, 0x12, new CharacterDay([.. day.Parts.Select(part => part with { AtOnce = true })], [])));
        Assert.DoesNotContain("lentClips", System.Text.Encoding.UTF8.GetString(Assert.Single(still.Files, file => file.Path.EndsWith("content.ts", StringComparison.Ordinal)).Data));
        Assert.Null(still.Manifest.Requires);
    }
}
