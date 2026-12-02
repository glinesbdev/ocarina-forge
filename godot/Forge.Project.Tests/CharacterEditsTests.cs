using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

public sealed class CharacterEditsTests : IDisposable
{
    const string Npc = "Npc_Test_Child", Tree = "AI/Test.event.root.ainb";

    readonly string _root = Path.Combine(Path.GetTempPath(), "forge-character-edit-" + Guid.NewGuid().ToString("N"));
    readonly string _project, _dump;

    public CharacterEditsTests()
    {
        _project = Path.Combine(_root, "project");
        Directory.CreateDirectory(_project);
        _dump = SyntheticDump.Write(Path.Combine(_root, "dump"));
        // The actor's event performer names its event tree; a module tree is named by no component.
        Pack($"Pack/Actor/{Npc}.pack", new Dictionary<string, byte[]>
        {
            [$"Actor/{Npc}.engine__actor__ActorParam.bgyml"] = BymlWriter.Dump(new Dictionary<string, object?>
            {
                ["Components"] = new Dictionary<string, object?>
                {
                    ["EventPerformerRef"] = "?Component/EventPerformerParam/Test.engine__component__EventPerformerParam.bgyml",
                },
            }),
            ["Component/EventPerformerParam/Test.engine__component__EventPerformerParam.bgyml"] =
                BymlWriter.Dump(new Dictionary<string, object?>
                {
                    ["Other"] = 1,
                    ["EventUniqueAin"] = "Work/AI/Root/Event/Test.event.root.ain",
                }),
            [Tree] = SyntheticAinb.Write(),
            ["AI/Lonely.module.ainb"] = SyntheticAinb.Write(),
        });
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    void Pack(string path, Dictionary<string, byte[]> files)
    {
        string file = Path.Combine(_dump, "romfs", path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllBytes(file, SarcArchive.Pack(files));
    }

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
        CharacterEdits.Put(_project, Npc, Tree, new TreeChange(1, "input", "AttachBoneName", "Foot"), remove: false);
        var (edits, problems) = CharacterEdits.Read(_project, Npc);
        Assert.Empty(problems);
        var edit = Assert.Single(edits);
        Assert.Equal(Tree, edit.Tree);
        Assert.Equal(["10", "Foot"], edit.Changes.Select(item => item.Value));
        Assert.Equal([Npc], CharacterEdits.Changed(_project));

        CharacterEdits.Put(_project, Npc, Tree, change, remove: true);
        CharacterEdits.Put(_project, Npc, Tree, new TreeChange(1, "input", "AttachBoneName", ""), remove: true);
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
    public void FindsTheComponentThatNamesATree()
    {
        var files = new SarcArchive(File.ReadAllBytes(Path.Combine(_dump, "romfs", "Pack", "Actor", Npc + ".pack")));
        Assert.Equal(new TreeSlot("EventPerformer", "EventUniqueAin"), CharacterEdits.FindSlot(files, Npc, Tree));
        Assert.Null(CharacterEdits.FindSlot(files, Npc, "AI/Lonely.module.ainb"));
    }

    [Fact]
    public void WritesAContentModuleThatGivesTheActorAChangedCopyOfItsTree()
    {
        CharacterEdits.Put(_project, Npc, Tree, new TreeChange(0, "param", "Count", "9"), remove: false);
        CharacterEdits.Put(_project, Npc, Tree, new TreeChange(0, "input", "Speed", "2.5"), remove: false);
        var warnings = new List<string>();
        string module = CharacterExport.Compile(DumpFolder.Open(_dump), _project, warnings)!;
        Assert.Empty(warnings);
        Assert.Contains("import { changeActor, tree } from \"longshot/content\";", module);
        Assert.Contains("from: \"AI/Test.event.root.ainb\"", module);
        Assert.Contains("{ op: \"param\", node: 0, name: \"Count\", value: 9 }", module);
        Assert.Contains("{ op: \"input\", node: 0, name: \"Speed\", value: 2.5 }", module);
        Assert.Contains("actor: \"Npc_Test_Child\"", module);
        Assert.Contains("EventPerformer: { \"EventUniqueAin\": tree0 }", module);
    }

    [Fact]
    public void LeavesOutAChangeItCannotMakeAndSaysWhy()
    {
        CharacterEdits.Put(_project, Npc, Tree, new TreeChange(0, "param", "Count", "many"), remove: false);
        CharacterEdits.Put(_project, Npc, Tree, new TreeChange(0, "param", "Nothing", "1"), remove: false);
        CharacterEdits.Put(_project, Npc, Tree, new TreeChange(1, "input", "AttachBoneName", "Foot"), remove: false);
        CharacterEdits.Put(_project, Npc, "AI/Lonely.module.ainb", new TreeChange(0, "param", "Count", "1"), remove: false);
        CharacterEdits.Put(_project, Npc, "AI/NpcCommon.action.root.ainb", new TreeChange(0, "param", "Count", "1"), remove: false);
        CharacterEdits.Put(_project, "Npc_Nobody", Tree, new TreeChange(0, "param", "Count", "1"), remove: false);
        var warnings = new List<string>();
        Assert.Null(CharacterExport.Compile(DumpFolder.Open(_dump), _project, warnings));
        Assert.Equal(6, warnings.Count);
        Assert.Contains(warnings, text => text.Contains("A whole number is needed"));
        Assert.Contains(warnings, text => text.Contains("no constant Nothing"));
        Assert.Contains(warnings, text => text.Contains("no constant AttachBoneName"));
        Assert.Contains(warnings, text => text.Contains("not named by any component"));
        Assert.Contains(warnings, text => text.Contains("not in the actor's own pack"));
        Assert.Contains(warnings, text => text.Contains("the dump has no such actor"));
    }

    [Fact]
    public void AnExportOfTheModHoldsTheModuleAndAsksForContentAdd()
    {
        CharacterEdits.Put(_project, Npc, Tree, new TreeChange(0, "param", "Count", "9"), remove: false);
        var result = ModOverlay.Collect(DumpFolder.Open(_dump), _project, LongshotManifest.Toml, "local/x");
        Assert.Equal("src/forge-content.ts", result.Manifest.Content);
        Assert.Contains("content.add", result.Manifest.Permissions);
        Assert.Contains(result.Files, file => file.Path == "src/forge-content.ts");
        // The change file itself is not copied into the mod.
        Assert.DoesNotContain(result.Files, file => file.Path.StartsWith("characters/", StringComparison.Ordinal));
        Assert.Empty(result.Warnings);

        var old = ModOverlay.Collect(DumpFolder.Open(_dump), _project, LongshotManifest.Json, "local/x");
        Assert.Null(old.Manifest.Content);
        Assert.Contains(old.Warnings, text => text.Contains("not exported"));
    }
}
