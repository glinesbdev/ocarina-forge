using OcarinaForge.Import;
using Xunit;
using Town = OcarinaForge.Import.Tests.PrefabFixture;

namespace OcarinaForge.Project.Tests;

[Trait("Area", "Maps")]
public sealed class PrefabLibraryTests : IDisposable
{
    readonly string _root = Path.Combine(Path.GetTempPath(), "forge-shelf-" + Guid.NewGuid().ToString("N"));
    readonly DumpFolder _dump;
    readonly string _project;

    public PrefabLibraryTests()
    {
        _dump = DumpFolder.Open(Town.Write(Path.Combine(_root, "dump")));
        _project = Path.Combine(_root, "project");
        Directory.CreateDirectory(_project);
    }

    public void Dispose() => Directory.Delete(_root, true);

    PrefabRecipe House()
    {
        var map = PlacementMap.Load(_dump, Town.Child);
        var origin = map.Placements.Single(item => item.Actor.Hash == Town.Shell);
        return PrefabLibrary.Create(map, origin, ModelBoxes.Read(_dump), "House",
            PrefabLibrary.OtherAge(_dump, map), out _);
    }

    [Fact]
    public void ListsTheDumpsMapsOnceEach()
    {
        // The synthetic dump's own field, and the town's two ages, each once for its two files.
        Assert.Equal(["Banc/HyruleField/HyruleField_Child", "Banc/Town/Town_Adult", "Banc/Town/Town_Child"],
            PrefabLibrary.Maps(_dump));
    }

    [Theory]
    [InlineData("Banc/Town/Town_Child_Static.bcett.byml", "Town_Child")]
    [InlineData("Banc/Zz01_Mine/Zz01_Mine_Adult_Dynamic.bcett.byml", "Town_Adult")]
    [InlineData("Banc/Zz02_Empty/Zz02_Empty_Static.bcett.byml", "")]
    public void ACopyOfAMapHasTheBuildingsOfTheGamesOwn(string open, string map) => Assert.Equal(map, PrefabLibrary.MapFor(open,
    [
        new NewMapEntry { Name = "Zz01_Mine_Adult", From = "Town_Adult" }, new NewMapEntry { Name = "Zz02_Empty", From = "Town_Child", Kind = NewMaps.BlankKind },
    ]));

    [Fact]
    public void ListsAProjectsRecipesWithThoseItCannotRead()
    {
        Assert.Empty(PrefabLibrary.List(_project));
        var recipe = House();
        Assert.Equal(["child", "adult"], recipe.Variants.Select(variant => variant.Age));
        string file = PrefabRecipes.Save(_project, recipe);
        File.WriteAllText(Path.Combine(_project, PrefabRecipes.Folder, "broken.json"), "not json");

        var listed = PrefabLibrary.List(_project);

        Assert.Equal(["broken", "House"], listed.Select(entry => entry.Name));
        Assert.Null(listed[0].Recipe);
        Assert.Contains("not a recipe", listed[0].Problem);
        Assert.Equal(file, listed[1].File);
        Assert.Equal("House", listed[1].Recipe!.Name);
    }

    [Fact]
    public void ReplacesARecipeAndCopiesOneApart()
    {
        var recipe = House();
        string file = PrefabRecipes.Save(_project, recipe);
        var copy = PrefabRecipes.Copy(recipe);
        copy.Variants[0].Parts[0].On = !copy.Variants[0].Parts[0].On;
        Assert.NotEqual(recipe.Variants[0].Parts[0].On, copy.Variants[0].Parts[0].On);

        PrefabRecipes.Replace(file, copy);

        Assert.Equal(copy.Variants[0].Parts[0].On, PrefabRecipes.Load(file).Variants[0].Parts[0].On);
        Assert.Single(Directory.GetFiles(Path.GetDirectoryName(file)!));
    }

    static ulong Hash(PrefabPart part) => Convert.ToUInt64(part.Hash, 16);

    PrefabSelection Child() => new(_dump, House().Variants[0]);

    static PrefabPart Part(PrefabSelection selection, ulong hash) =>
        selection.Variant.Parts.Single(part => Hash(part) == hash);

    static GroupChoice Group(PrefabSelection selection, ulong hash) =>
        selection.Groups.Single(group => Convert.ToUInt64(group.Group.Hash, 16) == hash);

    static IEnumerable<ulong> Hashes(IEnumerable<PrefabPart> parts) => parts.Select(Hash).Order();

    [Fact]
    public void UntickingAPartTakesAlongWhatWasThereForIt()
    {
        var selection = Child();
        var bed = Part(selection, Town.Bed);
        Assert.True(Group(selection, Town.BedGroup).Group.On);

        var along = selection.Set([bed], false);

        // The event request came with the bed's group, and what the request links to with it.
        Assert.Equal([Town.Request, Town.Bedside], Hashes(along));
        Assert.False(Part(selection, Town.Request).On);
        Assert.False(Group(selection, Town.BedGroup).Group.On);

        along = selection.Set([bed], true);
        Assert.Equal([Town.Request, Town.Bedside], Hashes(along));
        Assert.True(Group(selection, Town.BedGroup).Group.On);
    }

    [Fact]
    public void ATickedCharacterBringsItsHiddenPlacesAndWhatWasTickedByHandStays()
    {
        var selection = Child();
        // Nothing needs the room, so ticking it is the user's own choice.
        Assert.Empty(selection.Set([Part(selection, Town.Room)], true));

        var along = selection.Set([Part(selection, Town.Villager)], true);

        // The villager's place far outside the house is listed for this.
        Assert.Equal([Town.Anchor, Town.Sleep], Hashes(along));
        along = selection.Set([Part(selection, Town.Villager), Part(selection, Town.Bed)], false);
        Assert.Equal([Town.Anchor, Town.Sleep, Town.Request, Town.Bedside], Hashes(along));
        Assert.True(Part(selection, Town.Room).On);
        Assert.True(Part(selection, Town.Table).On);
    }

    [Fact]
    public void AMapsOwnGroupIsTickedByHandAndNeedsEveryMember()
    {
        var selection = Child();
        var door = Group(selection, Town.DoorGroup);
        Assert.True(door.Whole);
        Assert.False(door.Group.On);

        selection.SetGroup(door, true);
        Assert.True(door.Group.On);
        selection.Set([Part(selection, Town.Door)], false);
        Assert.False(door.Group.On);
        selection.Set([Part(selection, Town.Door)], true);
        Assert.False(door.Group.On);

        selection.Set([Part(selection, Town.Door)], false);
        Assert.Equal([Town.Door], Hashes(selection.SetGroup(door, true)));
        Assert.True(door.Group.On);

        // The town's group reaches a character far off and holds a module of its own: it can be had all the same.
        var town = Group(selection, Town.TownGroup);
        Assert.Equal((0, false), (town.Missing, town.Root));
        Assert.Equal(["Town_Warp_1a"], town.Modules);
        Assert.Equal([Town.Room, Town.Stranger], Hashes(selection.SetGroup(town, true)));
        Assert.True(town.Group.On);
    }

    [Fact]
    public void ARecipeThatLacksAMemberCannotAddItsGroup()
    {
        // As one saved before every member was listed.
        var recipe = House();
        recipe.Variants[0].Parts.RemoveAll(part => Hash(part) == Town.Stranger);
        var selection = new PrefabSelection(_dump, recipe.Variants[0]);

        var town = Group(selection, Town.TownGroup);
        Assert.Equal(1, town.Missing);
        Assert.Empty(selection.SetGroup(town, true));
        Assert.False(town.Group.On);
        Assert.False(Part(selection, Town.Room).On);
    }

    [Fact]
    public void WithEverythingUntickedOnePartCanBeChosenAlone()
    {
        var selection = Child();

        selection.Set(selection.Variant.Parts.ToList(), false);

        Assert.DoesNotContain(selection.Variant.Parts, part => part.On);
        Assert.DoesNotContain(selection.Variant.Groups, group => group.On);
        Assert.Empty(selection.Set([Part(selection, Town.Table)], true));
        var plan = PrefabStamps.Plan(_dump, selection.Variant, ModelBoxes.Read(_dump));
        var alone = Assert.Single(plan.Parts);
        // Alone, it is its own middle.
        Assert.Equal(0, alone.Local[3], 3);
        Assert.Equal(0, alone.Local[11], 3);
        Assert.Empty(plan.Groups);
    }
}
