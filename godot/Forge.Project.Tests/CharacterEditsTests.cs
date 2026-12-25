using System.Text;
using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

[Trait("Area", "Actors")]
public sealed class CharacterEditsTests : IDisposable
{
    const string Npc = "Npc_Test_Child", Other = "Npc_Test_Adult", Odd = "Npc_Test_Odd", Tree = "AI/Test.event.root.ainb";

    readonly string _root = Path.Combine(Path.GetTempPath(), "forge-character-edit-" + Guid.NewGuid().ToString("N"));
    readonly string _project, _dump;

    public CharacterEditsTests()
    {
        _project = Path.Combine(_root, "project");
        Directory.CreateDirectory(_project);
        _dump = SyntheticDump.Write(Path.Combine(_root, "dump"));
        // Two actors carry the same event tree (as the Kokiri NPCs do); the module tree is the first one's alone.
        Pack(Npc, SyntheticAinb.Write(), "AI/Lonely.module.ainb");
        Pack(Other, SyntheticAinb.Write());
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    void Pack(string actor, byte[] tree, string? extra = null)
    {
        string file = Path.Combine(_dump, "romfs", "Pack", "Actor", actor + ".pack");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        var members = new Dictionary<string, byte[]> { [Tree] = tree, ["Other/File.bin"] = [1, 2, 3] };
        if (extra is not null) members[extra] = SyntheticAinb.Write();
        File.WriteAllBytes(file, SarcArchive.Pack(members));
    }

    string Member(string path) => path;

    ModOverlay.Result Collect(bool gameFiles = true, string format = LongshotManifest.Toml) =>
        ModOverlay.Collect(DumpFolder.Open(_dump), _project, format, "local/x", gameFiles);

    [Fact]
    public void ListsTheConstantsAChangeCanName()
    {
        // The leaf's input is fed by another node, so it is not a constant and is not listed.
        var constants = CharacterEdits.Constants(AinbFile.Read(SyntheticAinb.Write()));
        Assert.Equal(
        [
            ("Seq", "param", "Count", "int", "3"), ("Seq", "param", "BoneName", "string", "Head"),
            ("Seq", "input", "Speed", "float", "1.5"),
        ], constants.Select(item => (item.NodeTitle, item.Kind, item.Name, item.Type, CharacterEdits.Show(item.Value))));
    }

    [Theory]
    [InlineData("int", " 12 ", "12")]
    [InlineData("float", "2.5", "2.5")]
    [InlineData("bool", "Yes", "true")]
    [InlineData("string", "Hi there", "Hi there")]
    [InlineData("vec3", "0, 1 2", "0 1 2")]
    public void ReadsAValueOfItsType(string type, string text, string shown)
    {
        var (value, problem) = CharacterEdits.Parse(type, text);
        Assert.Null(problem);
        Assert.Equal(shown, CharacterEdits.Show(value));
    }

    [Theory]
    [InlineData("int", "2.5")]
    [InlineData("float", "NaN")]
    [InlineData("bool", "maybe")]
    [InlineData("string", "say \"no\"")]
    [InlineData("vec3", "1 2")]
    [InlineData("userdefined", "1")]
    public void RefusesAValueThatIsNotOfItsType(string type, string text)
    {
        var (value, problem) = CharacterEdits.Parse(type, text);
        Assert.Null(value);
        Assert.NotNull(problem);
    }

    [Fact]
    public void KeepsChangesInTheProjectAndTakesThemBack()
    {
        var change = new TreeChange(0, "param", "Count", "9");
        CharacterEdits.Put(_project, Npc, Tree, change, remove: false);
        CharacterEdits.Put(_project, Npc, Tree, change with { Value = "10" }, remove: false);
        CharacterEdits.Put(_project, Npc, Tree, new TreeChange(0, "input", "Speed", "2"), remove: false);
        var (edits, problems) = CharacterEdits.Read(_project, Npc);
        Assert.Empty(problems);
        var edit = Assert.Single(edits);
        Assert.Equal(Tree, edit.Tree);
        Assert.Equal(["10", "2"], edit.Changes.Select(item => item.Value));
        Assert.Equal([Npc], CharacterEdits.Changed(_project));

        CharacterEdits.Put(_project, Npc, Tree, change, remove: true);
        CharacterEdits.Put(_project, Npc, Tree, new TreeChange(0, "input", "Speed", ""), remove: true);
        Assert.False(File.Exists(CharacterEdits.File(_project, Npc)));
        Assert.Empty(CharacterEdits.Changed(_project));
        Assert.Throws<InvalidOperationException>(() =>
            CharacterEdits.Put(_project, "../x", Tree, change, remove: false));
    }

    [Fact]
    public void LeavesAFileItCannotReadAsItIs()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(CharacterEdits.File(_project, Npc))!);
        File.WriteAllText(CharacterEdits.File(_project, Npc), "{ not json");
        Assert.NotEmpty(CharacterEdits.Read(_project, Npc).Problems);
        Assert.Throws<InvalidOperationException>(() =>
            CharacterEdits.Put(_project, Npc, Tree, new TreeChange(0, "param", "Count", "1"), remove: false));
        Assert.Equal("{ not json", File.ReadAllText(CharacterEdits.File(_project, Npc)));
    }

    [Fact]
    public void FindsTheActorsThatHaveATreeFile()
    {
        var carriers = CharacterExport.Carriers(DumpFolder.Open(_dump), Tree);
        Assert.Equal([Other, Npc], carriers.Actors);
        Assert.True(carriers.Identical);
        Assert.Equal([Npc], CharacterExport.Carriers(DumpFolder.Open(_dump), "AI/Lonely.module.ainb").Actors);

        // An actor whose copy differs is named.
        Pack(Odd, AinbFile.Read(SyntheticAinb.Write()).WithConstant(0, "param", "Count", 5));
        var odd = CharacterExport.Carriers(DumpFolder.Open(_dump + "/"), Tree);
        Assert.False(odd.Identical);
        Assert.Equal([Odd], odd.Different);
    }

    [Fact]
    public void WritesTheTreeFileForTheActorsPackWithOnlyTheConstantsBytesChanged()
    {
        CharacterEdits.Put(_project, Npc, Tree, new TreeChange(0, "param", "Count", "9"), remove: false);
        CharacterEdits.Put(_project, Npc, Tree, new TreeChange(0, "input", "Speed", "2.5"), remove: false);
        var warnings = new List<string>();
        var copy = Assert.Single(CharacterExport.Collect(DumpFolder.Open(_dump), _project, warnings));
        Assert.Empty(warnings);

        // The file is the game's tree in the actor's pack, by its place in that pack, with two values different.
        Assert.Equal($"romfs/Pack/Actor/{Npc}.pack/{Tree}", copy.Path);
        byte[] game = SyntheticAinb.Write();
        Assert.Equal(game.Length, copy.Data.Length);
        // 3 bytes: the int 3 -> 9 is one, the float 1.5 -> 2.5 two.
        Assert.Equal(3, game.Zip(copy.Data).Count(pair => pair.First != pair.Second));
        var tree = AinbFile.Read(copy.Data);
        Assert.Equal(9, tree.Nodes[0].Params[0].Value);
        Assert.Equal(2.5f, tree.Nodes[0].Inputs[0].Value);
        Assert.Contains("2 changed constants", copy.Why);
        Assert.Contains(Other, copy.Why);
    }

    [Fact]
    public void PutsTheChangedFileBackThroughThePackReader()
    {
        CharacterEdits.Put(_project, Npc, Tree, new TreeChange(0, "param", "Count", "9"), remove: false);
        var copy = Assert.Single(CharacterExport.Collect(DumpFolder.Open(_dump), _project, []));
        // As Longshot puts it into a pack: the member replaced, the others as they were.
        var original = new SarcArchive(File.ReadAllBytes(Path.Combine(_dump, "romfs", "Pack", "Actor", Npc + ".pack")));
        var members = original.Names.ToDictionary(name => name, name => original.Read(name));
        members[Tree] = copy.Data;
        var packed = new SarcArchive(SarcArchive.Pack(members));
        Assert.Equal(original.Names.Order(), packed.Names.Order());
        Assert.Equal(copy.Data, packed.Read(Tree));
        Assert.Equal(original.Read("Other/File.bin"), packed.Read("Other/File.bin"));
    }

    [Fact]
    public void ChangesOfOneTreeThroughSeveralActorsAreOneFile()
    {
        CharacterEdits.Put(_project, Npc, Tree, new TreeChange(0, "param", "Count", "9"), remove: false);
        CharacterEdits.Put(_project, Other, Tree, new TreeChange(0, "input", "Speed", "4"), remove: false);
        CharacterEdits.Put(_project, Other, Tree, new TreeChange(0, "param", "Count", "7"), remove: false);
        var warnings = new List<string>();
        var copy = Assert.Single(CharacterExport.Collect(DumpFolder.Open(_dump), _project, warnings));
        var tree = AinbFile.Read(copy.Data);
        // Both actors' constants are in it; where they disagree, the first actor's (in name order) is used and said.
        Assert.Equal(4f, tree.Nodes[0].Inputs[0].Value);
        Assert.Equal(7, tree.Nodes[0].Params[0].Value);
        Assert.Contains(warnings, text => text.Contains("They are one file"));
    }

    [Fact]
    public void LeavesOutAChangeItCannotMakeAndSaysWhy()
    {
        CharacterEdits.Put(_project, Npc, Tree, new TreeChange(0, "param", "Count", "many"), remove: false);
        CharacterEdits.Put(_project, Npc, Tree, new TreeChange(0, "param", "Nothing", "1"), remove: false);
        CharacterEdits.Put(_project, Npc, Tree, new TreeChange(0, "param", "BoneName", "Elbow"), remove: false);
        CharacterEdits.Put(_project, Npc, Tree, new TreeChange(1, "input", "AttachBoneName", "Hand"), remove: false);
        CharacterEdits.Put(_project, Npc, "AI/NpcCommon.action.root.ainb", new TreeChange(0, "param", "Count", "1"), remove: false);
        CharacterEdits.Put(_project, "Npc_Nobody", Tree, new TreeChange(0, "param", "Count", "1"), remove: false);
        var warnings = new List<string>();
        Assert.Empty(CharacterExport.Collect(DumpFolder.Open(_dump), _project, warnings));
        string all = string.Join(" | ", warnings);
        Assert.Contains("A whole number is needed", all);
        Assert.Contains(warnings, text => text.Contains("no constant Nothing"));
        Assert.Contains(warnings, text => text.Contains("no constant AttachBoneName"));
        Assert.Contains(warnings, text => text.Contains("would make it longer"));
        Assert.Contains(warnings, text => text.Contains("not in the actor's own pack"));
        Assert.Contains(warnings, text => text.Contains("the dump has no pack for Npc_Nobody"));
    }

    [Fact]
    public void LeavesOutATreeWhoseCopiesDiffer()
    {
        Pack(Odd, AinbFile.Read(SyntheticAinb.Write()).WithConstant(0, "param", "Count", 5));
        CharacterEdits.Put(_project, Npc, Tree, new TreeChange(0, "param", "Count", "9"), remove: false);
        var warnings = new List<string>();
        Assert.Empty(CharacterExport.Collect(DumpFolder.Open(_dump), _project, warnings));
        Assert.Contains(warnings, text => text.Contains(Odd) && text.Contains("differ"));
    }

    [Fact]
    public void AnExportHoldsTheChangedFileAndNoContentModule()
    {
        CharacterEdits.Put(_project, Npc, Tree, new TreeChange(0, "param", "Count", "9"), remove: false);
        var result = Collect();
        var copy = Assert.Single(result.Copies);
        Assert.Equal($"romfs/Pack/Actor/{Npc}.pack/{Tree}", copy.Path);
        // Nothing that asks for a content module, and the project's change file is not copied into the mod.
        Assert.Null(result.Manifest.Content);
        Assert.DoesNotContain("content.add", result.Manifest.Permissions);
        Assert.DoesNotContain(result.Files, file => file.Path.StartsWith("src/", StringComparison.Ordinal)
            || file.Path.StartsWith("characters/", StringComparison.Ordinal));

        // With game files off, or for a Longshot that takes no file by its place in a pack, nothing is written and why is said.
        var off = Collect(gameFiles: false);
        Assert.Empty(off.Copies);
        Assert.Contains(off.Warnings, text => text.Contains("Use game files where patches cannot is off"));
        var old = Collect(format: LongshotManifest.Json);
        Assert.Empty(old.Copies);
        Assert.Contains(old.Warnings, text => text.Contains("not exported"));
    }

    [Fact]
    public void PuttingAChangeBackMakesTheNextExportHoldNothing()
    {
        var change = new TreeChange(0, "param", "Count", "9");
        CharacterEdits.Put(_project, Npc, Tree, change, remove: false);
        Assert.Single(Collect().Copies);
        CharacterEdits.Put(_project, Npc, Tree, change, remove: true);
        Assert.Empty(Collect().Copies);
    }

    [Fact]
    public void AnExportWritesTheFileAndPutBackRemovesItAndAnEarlierContentModuleGoes()
    {
        string mods = Path.Combine(_root, "game", "profile", "mods");
        Directory.CreateDirectory(mods);
        File.WriteAllText(Path.Combine(mods, "..", "profile.json"), "{}");
        string folder = Path.Combine(mods, "x");
        string member = $"romfs/Pack/Actor/{Npc}.pack/{Tree}";

        // What an earlier export of this slice left: Forge's content module, listed, and a manifest that was edited since.
        Directory.CreateDirectory(Path.Combine(folder, "src"));
        Directory.CreateDirectory(Path.Combine(folder, "romfs"));
        File.WriteAllText(Path.Combine(folder, "src", "forge-content.ts"),
            "// Written by Ocarina Forge from the files of mod/characters.\nimport { changeActor, tree } from \"longshot/content\";\n");
        File.WriteAllText(Path.Combine(folder, "src", "main.ts"), "export {};\n");
        File.WriteAllText(Path.Combine(folder, "mod.toml"),
            "id = \"local/x\"\nname = \"x\"\nversion = \"0.1.0\"\napi = \"0.1\"\nruntime = \"js\"\ncontent = \"src/forge-content.ts\"\n"
            + "entry = \"src/main.ts\"\npermissions = [\"content.add\", \"state.write\"]\nmultiplayer = \"all\"\n");
        File.WriteAllText(Path.Combine(folder, LongshotPackage.Marker), "[\"src/forge-content.ts\"]");

        CharacterEdits.Put(_project, Npc, Tree, new TreeChange(0, "param", "Count", "9"), remove: false);
        var copy = Assert.Single(Collect().Copies);
        var notes = new List<string>();
        Assert.True(LongshotPackage.WriteFolder(mods, "local/x", "x", new Dictionary<string, List<LongshotPackage.PlacementEdit>>(),
            patches: [(copy.Path, copy.Data)], notes: notes, manifest: new ModManifest()));

        // The tree file is in the mod, by its place in the pack; the old module is gone and the manifest no longer names it.
        Assert.Equal(copy.Data, File.ReadAllBytes(Path.Combine(folder, member)));
        Assert.False(File.Exists(Path.Combine(folder, "src", "forge-content.ts")));
        string manifest = File.ReadAllText(Path.Combine(folder, "mod.toml"));
        Assert.DoesNotContain("content =", manifest);
        Assert.DoesNotContain("content.add", manifest);
        Assert.Contains("state.write", manifest);
        Assert.Contains("entry = \"src/main.ts\"", manifest);

        // Putting the change back: the next export has nothing for the file, and it is removed from the mod.
        CharacterEdits.Put(_project, Npc, Tree, new TreeChange(0, "param", "Count", "9"), remove: true);
        Assert.Empty(Collect().Copies);
        LongshotPackage.WriteFolder(mods, "local/x", "x", new Dictionary<string, List<LongshotPackage.PlacementEdit>>(),
            patches: [("patches/other.json", Encoding.UTF8.GetBytes("{}"))], notes: [], manifest: new ModManifest());
        Assert.False(File.Exists(Path.Combine(folder, member)));
    }

    [Fact]
    public void AnOldContentModuleNotListedByTheMarkerIsStillRecognisedAndRemoved()
    {
        string mods = Path.Combine(_root, "game2", "profile", "mods");
        Directory.CreateDirectory(mods);
        File.WriteAllText(Path.Combine(mods, "..", "profile.json"), "{}");
        string folder = Path.Combine(mods, "x");
        Directory.CreateDirectory(Path.Combine(folder, "src"));
        File.WriteAllText(Path.Combine(folder, "src", "forge-content.ts"),
            "// Written by Ocarina Forge from the files of mod/characters.\n");
        File.WriteAllText(Path.Combine(folder, LongshotPackage.Marker), "[\"src/other.ts\"]");
        Assert.True(LongshotPackage.WriteFolder(mods, "local/x", "x", new Dictionary<string, List<LongshotPackage.PlacementEdit>>(),
            patches: [("patches/other.json", Encoding.UTF8.GetBytes("{}"))], notes: [], manifest: new ModManifest()));
        Assert.False(File.Exists(Path.Combine(folder, "src", "forge-content.ts")));
        // A module of the user's own is not touched.
        File.WriteAllText(Path.Combine(folder, "src", "forge-content.ts"), "// mine\n");
        LongshotPackage.WriteFolder(mods, "local/x", "x", new Dictionary<string, List<LongshotPackage.PlacementEdit>>(),
            patches: [("patches/other.json", Encoding.UTF8.GetBytes("{}"))], notes: [], manifest: new ModManifest());
        Assert.True(File.Exists(Path.Combine(folder, "src", "forge-content.ts")));
    }
}
