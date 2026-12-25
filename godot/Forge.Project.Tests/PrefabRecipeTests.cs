using OcarinaForge.Cli;
using OcarinaForge.Import;
using Xunit;
using Town = OcarinaForge.Import.Tests.PrefabFixture;

namespace OcarinaForge.Project.Tests;

[Trait("Area", "Maps")]
public sealed class PrefabRecipeTests : IDisposable
{
    readonly string _root = Path.Combine(Path.GetTempPath(), "forge-recipe-" + Guid.NewGuid().ToString("N"));
    readonly string _dump;
    readonly string _project;

    public PrefabRecipeTests()
    {
        _dump = Town.Write(Path.Combine(_root, "dump"));
        _project = Path.Combine(_root, "project");
        Directory.CreateDirectory(_project);
        File.WriteAllText(Path.Combine(_project, "project.godot"), "");
    }

    public void Dispose() => Directory.Delete(_root, true);

    (int Code, string Output, string Error) Run(string[] positionals, string? placement = null, string? save = null,
        string? name = null)
    {
        var output = new StringWriter();
        var error = new StringWriter();
        int code = PrefabCommand.Run([_dump, .. positionals], placement, save, name, output, error);
        return (code, output.ToString(), error.ToString());
    }

    PrefabRecipe Saved(string name = "House")
    {
        Assert.Equal(0, Run(["Town_Child", "Land_Town_House_A_01"], save: _project, name: name).Code);
        return PrefabRecipes.Load(PrefabRecipes.PathOf(_project, name));
    }

    [Fact]
    public void ListsAMapsBuildingsAndPrintsOnesParts()
    {
        var list = Run(["Town_Child"]);
        Assert.Equal(0, list.Code);
        Assert.Contains("Land_Town_House_A_01  0000000000000100  6 x 5 x 6 m, 2 meshes at its origin", list.Output);

        var house = Run(["Town_Child", "Land_Town_House_A_01"]);
        Assert.Equal(0, house.Code);
        Assert.Contains("[x]   1 Obj_Town_Door_A_01", house.Output);
        Assert.Contains("[ ]   1 Npc_Villager  (with settings, not in the other age, depends on flag Villager_IsHome)",
            house.Output);
        Assert.Contains("Group Common_BedSet: 2 of 2 members chosen, comes along", house.Output);
        Assert.Contains("Group Town_Common: 0 of 2 members chosen, 1 logic module inside, left out", house.Output);
        Assert.Contains("Group Town_ShutDoor_1a: 1 of 1 members chosen, left out: it may belong to its map",
            house.Output);
        Assert.Contains("[ ]   1 Land_Town_Barrel_A_01  (not in the other age)", house.Output);
        Assert.False(Directory.Exists(Path.Combine(_project, PrefabRecipes.Folder)));
    }

    [Fact]
    public void SavesARecipeWithBothAgesThatNamesPlacementsAndHoldsNoPositions()
    {
        var recipe = Saved();

        Assert.Equal("House", recipe.Name);
        Assert.Equal(["child", "adult"], recipe.Variants.Select(variant => variant.Age));
        var child = recipe.Variants[0];
        Assert.Equal((Town.ChildDynamic, "0000000000000100", "Land_Town_House_A_01"),
            (child.Origin.Bank, child.Origin.Hash, child.Origin.Actor));
        var door = child.Parts.Single(part => part.Actor == "Obj_Town_Door_A_01");
        Assert.Equal(("fixtures", true), (door.Layer, door.On));
        Assert.Equal(2, child.Parts.Count(part => part.Actor == "Npc_Villager" && !part.On));
        Assert.Equal("0000000000000200", recipe.Variants[1].Origin.Hash);

        string text = File.ReadAllText(PrefabRecipes.PathOf(_project, "House"));
        foreach (string held in new[] { "translate", "rotate", "local", "Mood", "Villager_IsHome" })
            Assert.DoesNotContain(held, text, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void AGroupComesAlongOnlyWithEveryMemberChosen()
    {
        var groups = Saved().Variants[0].Groups;

        // The town's group has a member far outside the house, and the door's is the town's own.
        Assert.Equal([(Town.BedGroup, true), (Town.TownGroup, false), (Town.DoorGroup, false)],
            groups.Select(group => (Convert.ToUInt64(group.Hash, 16), group.On)).OrderBy(group => group.Item1));
    }

    [Fact]
    public void ReadsTheChosenPartsBackBesideThePrefabsOrigin()
    {
        var variant = Saved().Variants[0];
        var dump = DumpFolder.Open(_dump);

        var resolved = PrefabRecipes.Resolve(dump, variant);

        Assert.Empty(resolved.Problems);
        Assert.Equal(variant.Parts.Count(part => part.On), resolved.Parts.Count);
        Assert.Equal(variant.Parts.Count, PrefabRecipes.Resolve(dump, variant, all: true).Parts.Count);
        // The table is 5 m along the house's own X and 1 m up, however the house is turned.
        var table = resolved.Parts.Single(part => part.Actor.Hash == Town.Table);
        Assert.Equal(5, table.Local[3], 3);
        Assert.Equal(1, table.Local[7], 3);
        Assert.Equal(0, table.Local[11], 3);
        // It was not turned in the map, so beside the turned house it is turned back.
        Assert.Equal(0, table.Local[0], 3);
        Assert.Equal(-1, table.Local[2], 3);
    }

    [Fact]
    public void SaysWhatTheDumpNoLongerHasAsTheRecipeNamesIt()
    {
        var variant = Saved().Variants[0];
        variant.Parts.Single(part => part.Actor == "Obj_Town_Door_A_01").Actor = "Obj_Other_Door";
        variant.Parts.Single(part => part.Actor == "Obj_Common_Bed_A_01").Hash = "00000000000fffff";
        // A recipe reads nothing outside the dump's placement files, though this one is there to be read.
        File.Copy(Path.Combine(_dump, "romfs", Town.ChildDynamic), Path.Combine(_root, "outside.bcett.byml"));
        variant.Parts.Single(part => part.Actor == "Land_Town_Interior_A_01").Bank =
            "Banc/../../../outside.bcett.byml";

        var resolved = PrefabRecipes.Resolve(DumpFolder.Open(_dump), variant);

        Assert.Equal(3, resolved.Problems.Count);
        Assert.Contains(resolved.Problems, problem => problem.Contains("is Obj_Town_Door_A_01"));
        Assert.Equal(variant.Parts.Count(part => part.On) - 3, resolved.Parts.Count);

        variant.Origin.Hash = "00000000000fffff";
        Assert.Throws<ImportException>(() => PrefabRecipes.Resolve(DumpFolder.Open(_dump), variant));
    }

    [Fact]
    public void KeepsARecipeThatIsThereAndRefusesWhatItCannotRead()
    {
        var recipe = Saved();
        Assert.Throws<InvalidOperationException>(() => PrefabRecipes.Save(_project, recipe));

        string path = PrefabRecipes.PathOf(_project, "House");
        File.WriteAllText(path, "{\"format\": 2}");
        Assert.Contains("format 2", Assert.Throws<InvalidOperationException>(() => PrefabRecipes.Load(path)).Message);
        File.WriteAllText(path, "not json");
        Assert.Throws<InvalidOperationException>(() => PrefabRecipes.Load(path));
        // A name cannot lead out of the folder.
        Assert.Equal(Path.Combine(_project, PrefabRecipes.Folder),
            Path.GetDirectoryName(PrefabRecipes.PathOf(_project, @"..\..\House")));
    }

    [Fact]
    public void AsksWhichPlacementIsMeantAndSavesOnlyIntoAProject()
    {
        var several = Run(["Town_Child", "Land_Town_Interior_A_02"]);
        Assert.Equal(2, several.Code);
        Assert.Contains("--placement", several.Error);
        Assert.Contains("000000000000010f", several.Error);
        Assert.Equal(0, Run(["Town_Child", "Land_Town_Interior_A_02"], placement: "0x10F").Code);

        Assert.Equal(2, Run(["Town_Child"], save: _project).Code);
        Assert.Throws<InvalidOperationException>(() =>
            Run(["Town_Child", "Land_Town_House_A_01"], save: Path.Combine(_root, "nowhere")));
        Assert.Throws<ImportException>(() => Run(["Cave_Child"]));
        Assert.Equal(1, Generator.Run(["prefab", _dump, "Cave_Child"]));
    }
}
