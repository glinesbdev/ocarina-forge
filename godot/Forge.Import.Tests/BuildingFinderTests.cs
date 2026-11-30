using OcarinaForge.Import;
using Xunit;
using Town = OcarinaForge.Import.Tests.PrefabFixture;

namespace OcarinaForge.Import.Tests;

public sealed class BuildingFinderTests : IDisposable
{
    readonly string _root = Path.Combine(Path.GetTempPath(), "forge-prefab-" + Guid.NewGuid().ToString("N"));
    readonly DumpFolder _dump;
    readonly PlacementMap _child;
    readonly Dictionary<string, ModelBox> _boxes;

    public BuildingFinderTests()
    {
        _dump = DumpFolder.Open(Town.Write(_root));
        _child = PlacementMap.Load(_dump, Town.Child);
        _boxes = ModelBoxes.Read(_dump);
    }

    public void Dispose() => Directory.Delete(_root, true);

    Building Find(ulong origin = Town.Shell, PlacementMap? other = null) => BuildingFinder.Find(_child,
        _child.Placements.Single(item => item.Actor.Hash == origin), _boxes, other);

    static BuildingPart Part(Building building, ulong hash) =>
        building.Parts.Single(part => part.Actor.Hash == hash);

    [Theory]
    [InlineData("Town_Child")]
    [InlineData("Banc/Town/Town_Child")]
    [InlineData("Banc/Town/Town_Child_Static.bcett.byml.zs")]
    [InlineData(@"Banc\Town\Town_Child_Dynamic.bcett.byml")]
    public void AMapIsNamedByItsFilesOrTheirSharedName(string text)
    {
        Assert.Equal(Town.Child, PlacementMap.NameOf(text));
        Assert.True(PlacementMap.Exists(_dump, text));
    }

    [Fact]
    public void AMapIsBothOfItsFiles()
    {
        Assert.Equal(21, _child.Placements.Count);
        Assert.Equal("child", _child.Age);
        Assert.Equal("Banc/Town/Town_Adult", _child.OtherAge);
        Assert.Equal(3, _child.Groups.Count);
        Assert.Equal([Town.Shell, Town.Table], _child.Baked.Order());
        Assert.Throws<ImportException>(() => PlacementMap.Load(_dump, "Cave_Child"));
    }

    [Fact]
    public void TheNewestActorTableGivesEachModelsBox()
    {
        Assert.Equal(new ModelBox(2, 0, -3, 8, 5, 3), _boxes["Land_Town_House_A_01"]);
        Assert.False(_boxes.ContainsKey("IndoorAreaBox"));
    }

    [Fact]
    public void TakesWhatStandsInsideTheTurnedBoxesOfTheMeshesAtTheOrigin()
    {
        var building = Find();

        var inside = building.Parts.Where(part => part.Inside).Select(part => part.Actor.Hash).Order();
        Assert.Equal(new[]
        {
            Town.Shell, Town.Interior, Town.Table, Town.Door, Town.Bed, Town.Villager, Town.Pot, Town.Cliff,
            Town.Square, Town.Room, Town.Anchor, Town.Request, Town.Moved, Town.Plant, Town.Track, Town.Web,
        }.Order(), inside);
        // The house's own box does not hold its origin; the other mesh there comes along because it shares it.
        Assert.Equal(PrefabLayer.Structure, Part(building, Town.Interior).Layer);
        // Looking from the other mesh at the origin finds the same building.
        Assert.Equal(building.Parts.Count, Find(Town.Interior).Parts.Count);
    }

    [Theory]
    [InlineData(Town.Shell, PrefabLayer.Structure, true)]
    [InlineData(Town.Table, PrefabLayer.Furnishing, true)]
    [InlineData(Town.Door, PrefabLayer.Fixtures, true)]
    [InlineData(Town.Bed, PrefabLayer.Fixtures, true)]
    [InlineData(Town.Villager, PrefabLayer.Occupants, false)]
    [InlineData(Town.Pot, PrefabLayer.Pickups, false)]
    [InlineData(Town.Cliff, PrefabLayer.Surroundings, false)]
    [InlineData(Town.Square, PrefabLayer.Surroundings, false)]
    [InlineData(Town.Track, PrefabLayer.Surroundings, false)]
    [InlineData(Town.Web, PrefabLayer.Occupants, false)]
    [InlineData(Town.Barrel, PrefabLayer.Nearby, false)]
    [InlineData(Town.Room, PrefabLayer.Gameplay, false)]
    [InlineData(Town.Plant, PrefabLayer.Furnishing, true)]
    // The bed's event request comes because the bed does.
    [InlineData(Town.Request, PrefabLayer.Gameplay, true)]
    public void SortsPartsIntoLayers(ulong hash, PrefabLayer layer, bool on)
    {
        var part = Part(Find(), hash);

        Assert.Equal(layer, part.Layer);
        Assert.Equal(on, part.On);
    }

    [Fact]
    public void WhatAChosenPartNeedsIsTakenAlongAndTheRestIsOnlyReported()
    {
        var building = Find();

        // The villager is not chosen, so neither are the places it is linked to. The hidden one outside is listed all
        // the same, to be had with the villager.
        Assert.False(Part(building, Town.Anchor).On);
        Assert.Equal((false, false), (Part(building, Town.Sleep).Inside, Part(building, Town.Sleep).On));
        Assert.Contains(new BuildingLink(Town.Request, Town.Bed, "Reference"), building.Links);
        Assert.Contains(new BuildingLink(Town.Villager, Town.Sleep, "Reference"), building.Links);
        // The one placement outside that links to the door is listed for its group, so none is left to report.
        Assert.Equal(0, building.Incoming);
        Assert.Contains(new BuildingLink(Town.Stranger, Town.Door, "Reference"), building.Links);
        var bed = building.Groups.Single(group => group.Group.Hash == Town.BedGroup);
        Assert.True(bed.Whole);
        // The bed's group brought its event request, and that brought what it links to.
        Assert.Equal((false, true), (Part(building, Town.Bedside).Inside, Part(building, Town.Bedside).On));
        // A room is not needed by any chosen part.
        Assert.False(Part(building, Town.Room).On);
        // The town's group has a member in the room and one far off, which is listed so that the group can be had.
        var town = building.Groups.Single(group => group.Group.Hash == Town.TownGroup);
        Assert.Equal((2, true, false), (town.Held, town.Whole, town.On));
        Assert.Equal((false, false), (Part(building, Town.Stranger).Inside, Part(building, Town.Stranger).On));
        // The module inside it is not a placement.
        Assert.Equal(["Logic/Module/Town_Warp/Town_Warp_1a.logic.module.ain"], town.Group.Modules);
        Assert.Equal([Town.Room, Town.Stranger], town.Group.Members.Order());
    }

    [Fact]
    public void OffersWhatStandsJustOutsideAndOnlyShortOfThat()
    {
        var building = Find();

        Assert.False(Part(building, Town.Barrel).Inside);
        // This one is 2 m outside two sides of the box, which is as near as the barrel.
        Assert.Equal(PrefabLayer.Nearby, Part(building, Town.Beside).Layer);
        // The villager far off is listed only for its group.
        Assert.NotEqual(PrefabLayer.Nearby, Part(building, Town.Stranger).Layer);
    }

    [Fact]
    public void AMapsOwnLogicDoesNotComeThoughEveryMemberDoes()
    {
        var door = Find().Groups.Single(group => group.Group.Hash == Town.DoorGroup);

        Assert.Equal("Town_ShutDoor_1a", door.Module);
        Assert.Equal((true, false, false), (door.Whole, door.Shared, door.On));
        Assert.True(Find().Groups.Single(group => group.Group.Hash == Town.BedGroup).On);
    }

    [Fact]
    public void AChosenPartBringsTheHiddenPlacementsItLinksToAndOffersTheDrawnOnes()
    {
        // The door now links to the places the villager did.
        var door = _child.Placements.Single(item => item.Actor.Hash == Town.Door);
        var linked = (Dictionary<string, object?>)door.Actor.SourceRecord!;
        linked["Links"] = _child.Placements.Single(item => item.Actor.Hash == Town.Villager)
            .Actor.SourceRecord!["Links"];

        var building = Find();

        Assert.Equal((true, true), (Part(building, Town.Anchor).Inside, Part(building, Town.Anchor).On));
        Assert.Equal((false, true), (Part(building, Town.Sleep).Inside, Part(building, Town.Sleep).On));
        Assert.Equal((false, false), (Part(building, Town.Stranger).Inside, Part(building, Town.Stranger).On));
    }

    [Fact]
    public void KeepsWhatAPlacementSaysOfItself()
    {
        var building = Find();

        var villager = Part(building, Town.Villager);
        Assert.Equal("Villager_IsHome", villager.Flag);
        Assert.True(villager.HasSettings);
        Assert.True(Part(building, Town.Table).Baked);
        Assert.False(Part(building, Town.Door).Baked);
        Assert.Null(Part(building, Town.Table).InOtherAge);
    }

    [Fact]
    public void MarksWhatTheOtherAgeHasInTheSamePlace()
    {
        var building = Find(other: PlacementMap.Load(_dump, _child.OtherAge!));

        Assert.True(Part(building, Town.Shell).InOtherAge);
        // 10 cm off is the same place; 2 m is not.
        Assert.True(Part(building, Town.Table).InOtherAge);
        Assert.False(Part(building, Town.Moved).InOtherAge);
        Assert.False(Part(building, Town.Door).InOtherAge);
    }

    [Fact]
    public void ReadsATurnWrittenWithAllThreeAngles()
    {
        // The game writes some turns about Y as half turns about X and Z with a Y angle that is not the turn's own.
        const double yaw = 0.3, turn = Math.PI - yaw;
        var house = At("Land_Town_House_A_01", 1, 0, 0, 0, Math.PI, yaw);
        // Five metres along the house's own X, and where it would be if only the Y angle were read.
        var inside = At("Land_Town_Interior_A_02", 2, 5 * Math.Cos(turn), 1, -5 * Math.Sin(turn), 0, 0);
        var outside = At("Land_Town_Interior_A_02", 3, 5 * Math.Cos(yaw), 1, -5 * Math.Sin(yaw), 0, 0);
        var map = new PlacementMap("Banc/Town/Town", [house, inside, outside], [], new HashSet<ulong>());

        var building = BuildingFinder.Find(map, house, _boxes);

        Assert.Equal(new ulong[] { 1, 2 }, building.Parts.Select(part => part.Actor.Hash).Order());

        static MapPlacement At(string actor, ulong hash, double x, double y, double z, double halfTurn, double ry) =>
            new("bank", new ActorPlacement
            {
                Gyaml = actor, Hash = hash, X = x, Y = y, Z = z, Rx = halfTurn, Ry = ry, Rz = halfTurn,
            });
    }

    [Fact]
    public void AnActorWithoutAModelHasNothingToLookIn()
    {
        Assert.Throws<ImportException>(() => Find(Town.Room));
    }

    [Fact]
    public void ListsTheLargeMeshesOncePerOrigin()
    {
        var found = BuildingFinder.Candidates(_child, _boxes);

        // The square is wide and low, and the table small.
        var house = Assert.Single(found);
        Assert.Equal(("Land_Town_House_A_01", 2, true), (house.Placement.Actor.Gyaml, house.Shells, house.Named));
    }
}
