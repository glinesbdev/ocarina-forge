using System.IO.Compression;
using System.Text;
using System.Text.Json;
using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

[Trait("Area", "Core")]
public sealed class ModOverlayTests : IDisposable
{
    const string Table = "RSDB/ActorInfo.Product.100.rstbl.byml";
    const string Param = "Component/EnemyParam/Octorok.game__component__EnemyParam.bgyml";
    const string Pack = "Pack/Actor/Enemy_Octorok.pack.zs";
    const string Bank = "Banc/HyruleField/HyruleField_Child_Static.bcett.byml";
    const string Flags = "GameData/GameDataList.Product.100.byml";
    const string Flow = "Event/EventFlow/Test.bfevfl";

    readonly string _root = Path.Combine(Path.GetTempPath(), "forge-overlay-" + Guid.NewGuid().ToString("N"));
    readonly string _project;
    readonly DumpFolder _dump;

    public ModOverlayTests()
    {
        _project = Path.Combine(_root, "project");
        string dump = SyntheticDump.Write(Path.Combine(_root, "dump"));
        Directory.CreateDirectory(_project);
        Game(dump, Table, BymlWriter.Dump(new List<object?> { Row("Enemy_Octorok", 3, 1.5f), Row("Obj_Pot", 1, 2f) }));
        Game(dump, Pack, SarcArchive.Pack(new Dictionary<string, byte[]>
        {
            [Param] = BymlWriter.Dump(new Dictionary<string, object?>
            {
                ["Life"] = 8, ["Speed"] = 1.5f, ["Seed"] = new BymlU32(7),
                ["Drops"] = new List<object?> { "Rupee", "Heart" }, ["Unused"] = true,
            }),
        }));
        Game(dump, Flags, BymlWriter.Dump(new Dictionary<string, object?>
        {
            ["Data"] = new Dictionary<string, object?>
            {
                ["Bool"] = new List<object?>
                {
                    new Dictionary<string, object?> { ["Hash"] = new BymlU32(Murmur3.Hash32("Taken")) },
                },
            },
        }));
        Game(dump, "Sound/Resource/Stream/BGM_Field.bwav", [1, 2, 3, 4]);
        Game(dump, "Tex/Grass_A_Alb.bntx.zs", [5, 6, 7, 8]);
        _dump = DumpFolder.Open(dump);
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    [Fact]
    public void TheModsFilesHaveOneOrderOnEverySystem()
    {
        string folder = ModOverlay.Path(_project);
        // (Windows' own slash comes after capital letters, the other one before them)
        foreach (string path in new[] { "data/aB.txt", "data/a/c.txt" })
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(folder, path))!);
            File.WriteAllText(Path.Combine(folder, path), "");
        }
        Assert.Equal(["data/a/c.txt", "data/aB.txt"], ModOverlay.Sorted(folder, "*").Select(file => file.Path));
    }

    [Fact]
    public void AnUneditedDataFileMakesNoPatch()
    {
        string folder = ModOverlay.Path(_project);
        foreach (string path in new[] { Table, Flags, $"{Pack}/{Param}", Bank })
            DataEdits.Create(_dump, folder, path);
        var warnings = new List<string>();
        Assert.Empty(DataEdits.Collect(_dump, folder, warnings));
        Assert.Empty(warnings);
        Assert.Equal(new[] { $"{Pack}/{Param}" }, DataEdits.ActorFiles(_dump, "Enemy_Octorok"));
        Assert.Throws<InvalidOperationException>(() => DataEdits.Create(_dump, folder, "RSDB/None.byml"));
    }

    [Fact]
    public void ExportsOnlyWhatWasChangedInAParameterFile()
    {
        string folder = ModOverlay.Path(_project);
        string file = DataEdits.Create(_dump, folder, $"{Pack}/{Param}");
        Edit(file, text => text.Replace("\"Life\": 8", "\"Life\": 12").Replace("\"Speed\": 1.5", "\"Speed\": 2")
            .Replace("\"Seed\": 7", "\"Seed\": 9, \"Added\": 4.0").Replace("\"Unused\": true", "\"Other\": \"x\""));
        Edit(file, text => System.Text.RegularExpressions.Regex.Replace(text, "\"Heart\"", "\"Heart\", \"Bomb\""));
        var warnings = new List<string>();
        var (path, data) = Assert.Single(DataEdits.Collect(_dump, folder, warnings));
        Assert.Empty(warnings);
        // A file inside a pack is patched by its path there, in every pack that has it.
        Assert.Equal($"patches/data/{Param}.json", path);
        using var patch = JsonDocument.Parse(data);
        Assert.Equal(Param, patch.RootElement.GetProperty("target").GetString());
        Assert.Equal(new[]
        {
            "add Added 4.0", "add Drops/2 \"Bomb\"", "add Other \"x\"", "remove Unused ", "set Life 12",
            "set Seed 9 uint", "set Speed 2.0",
        }, patch.RootElement.GetProperty("ops").EnumerateArray().Select(Line).Order(StringComparer.Ordinal));
        Assert.Empty(PatchCheck.Check(_dump, data).Refused);

        // A value of the wrong kind is named, not sent.
        Edit(file, text => text.Replace("\"Life\": 12", "\"Life\": 1.5"));
        var again = Assert.Single(DataEdits.Collect(_dump, folder, warnings));
        Assert.Contains("Life has another kind of value", Assert.Single(warnings));
        Assert.DoesNotContain("\"Life\"", Encoding.UTF8.GetString(again.Data));

        // A copy of another version of the file is not compared with this one.
        Edit(file, text => System.Text.RegularExpressions.Regex.Replace(text, "\"source\": \"[0-9a-f]{4}", "\"source\": \"0000"));
        warnings.Clear();
        Assert.Empty(DataEdits.Collect(_dump, folder, warnings));
        Assert.Contains("another version", Assert.Single(warnings));
    }

    [Fact]
    public void ExportsATablesChangesByRow()
    {
        string folder = ModOverlay.Path(_project);
        string file = DataEdits.Create(_dump, folder, Table);
        var document = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(file))!;
        var rows = document["data"]!.AsArray();
        rows[0]!["Count"] = 5;
        rows.RemoveAt(1);
        rows.Add(System.Text.Json.Nodes.JsonNode.Parse(
            """{ "__RowId": "Obj_New", "Count": 2, "Scale": 3, "Id": 4 }"""));
        File.WriteAllText(file, document.ToJsonString());
        var warnings = new List<string>();
        var (_, data) = Assert.Single(DataEdits.Collect(_dump, folder, warnings));
        Assert.Empty(warnings);
        using var patch = JsonDocument.Parse(data);
        var ops = patch.RootElement.GetProperty("rows").EnumerateArray().ToArray();
        Assert.Equal(new[] { "remove Obj_Pot", "set Enemy_Octorok", "add Obj_New", "set Obj_New" },
            ops.Select(op => $"{op.GetProperty("op").GetString()} {op.GetProperty("key").GetString()}"));
        Assert.Equal("Count", ops[1].GetProperty("path").GetString());
        // A new row takes the table's types: Scale a float, and Id an unsigned number, which has to be named.
        Assert.Equal("3.0", ops[2].GetProperty("value").GetProperty("Scale").GetRawText());
        Assert.Equal(("Id", "uint"), (ops[3].GetProperty("path").GetString(), ops[3].GetProperty("type").GetString()));
        Assert.Empty(PatchCheck.Check(_dump, data).Refused);
        Assert.Empty(PatchCheck.Check(_dump, data).Warnings);
    }

    [Theory]
    [InlineData("""{"target":"T","ops":[],"rows":[]}""", "exactly one of")]
    [InlineData("""{"target":"../x","ops":[{"op":"set","path":"a","value":1}]}""", "not a path")]
    [InlineData("""{"target":"T","ops":[{"op":"set","path":"a"}]}""", "needs a \"value\"")]
    [InlineData("""{"target":"T","ops":[{"op":"set","path":"a","value":1,"why":2}]}""", "the key \"why\"")]
    [InlineData("""{"target":"T","flags":[{"op":"remove","name":"a","kind":"bool"}]}""", "only added")]
    [InlineData("""{"target":"T","flow":[{"op":"action","id":"1x","actor":"a","action":"b"}]}""", "\"id\"")]
    [InlineData("""{"target":"T","placements":[{"op":"remove","hash":"12"}]}""", "\"hash\"")]
    [InlineData("""{"target":"T","ops":[{"op":"set","path":"a","value":1}],}""", "not valid JSON")]
    public void RefusesWhatLongshotWouldRefuse(string patch, string why) =>
        Assert.Contains(why, string.Join(" ", PatchCheck.Check(_dump, Encoding.UTF8.GetBytes(patch)).Refused));

    [Fact]
    public void WarnsAboutOpsTheGamesFileCannotTake()
    {
        Assert.Contains("no placement 0x00000000000000ff", Warnings(
            $$"""{"target":"{{Bank}}","placements":[{"op":"remove","hash":"0xff"}]}"""));
        Assert.Contains("no row Obj_None", Warnings(
            $$"""{"target":"{{Table}}","rows":[{"op":"set","key":"Obj_None","path":"Count","value":1}]}"""));
        Assert.Contains("has a flag named Taken", Warnings(
            $$"""{"target":"{{Flags}}","flags":[{"op":"add","name":"Taken","kind":"bool"},{"op":"add","name":"Mine","kind":"bool"}]}"""));
        Assert.Contains("is not a file of the game", Warnings(
            """{"target":"Component/None.bgyml","ops":[{"op":"set","path":"a","value":1}]}"""));
        Game(Path.GetDirectoryName(_dump.Romfs)!, Flow, SyntheticEventFlow.Write(new EventFile("Test",
            [
                new Flowchart("Test",
                    [new FlowActor("EventSystemActor", "", "", ["EventWait"], [], [])],
                    [new ActionEvent("Event0", -1, 0, "EventWait", [])],
                    [new FlowEntryPoint("Start", 0, [])]),
            ], [])));
        var chart = EventFlowReader.Read(_dump.Read(Flow)).Flowcharts[0];
        var actor = chart.Actors.First(found => found.Actions.Count > 0);
        string good = $$"""{"op":"action","id":"Mine","actor":"{{actor.Name}}","action":"{{actor.Actions[0]}}","next":"{{chart.Events[0].Name}}"}""";
        Assert.Empty(PatchCheck.Check(_dump, Encoding.UTF8.GetBytes($$"""{"target":"{{Flow}}","flow":[{{good}}]}""")).Warnings);
        string bad = Warnings(
            $$"""{"target":"{{Flow}}","flow":[{"op":"action","id":"Mine","actor":"Nobody","action":"X","next":"Nowhere"}]}""");
        Assert.Contains("the flow has no event Nowhere", bad);

        // An actor and an action the flow lacks, and its first flag check: Longshot adds them. The name may be a slip.
        string added = Warnings($$"""
            {"target":"{{Flow}}","flow":[{"op":"action","id":"A","actor":"Nobody","action":"X"},{"op":"action","id":"B","actor":"Nobody","action":"Y","next":"A"},
            {"op":"action","id":"C","actor":"{{actor.Name}}","action":"New","next":"B"},{"op":"branch","id":"D","before":"{{chart.Events[0].Name}}","flag":"Mine","then":"C"}]}
            """);
        Assert.StartsWith("op 1: the flow has no actor Nobody, so Longshot adds it.", added);
        Assert.DoesNotContain("op 2", added);

        string Warnings(string patch)
        {
            var result = PatchCheck.Check(_dump, Encoding.UTF8.GetBytes(patch));
            Assert.Empty(result.Refused);
            return string.Join(" ", result.Warnings);
        }
    }

    [Fact]
    public void PutsTheModFolderIntoTheModAndLeavesOutWhatAModMustNotHold()
    {
        ModOverlay.Create(_project);
        var empty = ModOverlay.Collect(_dump, _project, LongshotManifest.Toml, "local/mine");
        Assert.Empty(empty.Files);
        Assert.Empty(empty.Warnings);
        Mod("patches/flags.json", $$"""{"target":"{{Flags}}","flags":[{"op":"add","name":"Mine","kind":"bool"}]}""");
        Mod("patches/broken.json", "{");
        Mod("music/BGM_Field.ogg", "OggS");
        Mod("music/BGM_None.ogg", "OggS");
        Mod("romfs/UI/Mine.bin", "mine");
        File.WriteAllBytes(ModFile("romfs/Sound/Resource/Stream/BGM_Field.bwav"), [1, 2, 3, 4]);
        Mod("src/extra.ts", "export const one = 1;");

        var result = ModOverlay.Collect(_dump, _project, LongshotManifest.Toml, "local/mine");
        Assert.Equal(new[]
        {
            "music/BGM_Field.ogg", "patches/user/flags.json", "romfs/UI/Mine.bin", "src/extra.ts",
            "src/forge-content.ts",
        }, result.Files.Select(file => file.Path).Order(StringComparer.Ordinal));
        Assert.Contains(result.Warnings, warning => warning.Contains("broken.json: not exported"));
        Assert.Contains(result.Warnings, warning => warning.Contains("no stream called BGM_None"));
        Assert.Contains(result.Warnings, warning => warning.Contains("the game's own file"));
        Assert.Contains("sound({ replace: \"BGM_Field\", file: \"music/BGM_Field.ogg\" });",
            Encoding.UTF8.GetString(result.Files.Single(file => file.Path == "src/forge-content.ts").Data));
        Assert.Equal("src/forge-content.ts", result.Manifest.Content);

        // An older build has no manifest fields for these, and no flow or rail patches.
        var old = ModOverlay.Collect(_dump, _project, LongshotManifest.Json, "local/mine");
        Assert.DoesNotContain(old.Files, file => file.Path.StartsWith("music/", StringComparison.Ordinal));
        Assert.Null(old.Manifest.Content);
    }

    [Fact]
    public void WritesAManifestForTexturesAndKeepsOneTheUserEdited()
    {
        string mods = Path.Combine(_root, "mods");
        Directory.CreateDirectory(mods);
        Mod("patches/flags.json", $$"""{"target":"{{Flags}}","flags":[{"op":"add","name":"Mine","kind":"bool"}]}""");
        Export();
        string folder = LongshotPackage.ModFolder(mods, "local/mine");
        string toml = Path.Combine(folder, "mod.toml");
        Assert.DoesNotContain("permissions", System.IO.File.ReadAllText(toml));

        // The manifest Forge wrote follows what the mod needs now.
        System.IO.File.WriteAllBytes(ModFile("textures/Grass_A_Alb.png"), Png(64, 64));
        System.IO.File.WriteAllBytes(ModFile("textures/Unknown.png"), Png(64, 64));
        System.IO.File.WriteAllBytes(ModFile("textures/Huge.png"), Png(9000, 64));
        var notes = Export();
        Assert.Contains("permissions = [\"gfx.textures\"]", System.IO.File.ReadAllText(toml));
        Assert.True(System.IO.File.Exists(Path.Combine(folder, "textures", "Grass_A_Alb.png")));
        Assert.False(System.IO.File.Exists(Path.Combine(folder, "textures", "Huge.png")));
        Assert.Contains(notes, note => note.Contains("Unknown.png: Forge could not find"));

        // A removed file leaves the mod, and a file Forge did not write stays.
        string mine = Path.Combine(folder, "textures", "Hand.png");
        System.IO.File.WriteAllText(mine, "hand");
        Directory.Delete(Path.Combine(ModOverlay.Path(_project), "textures"), true);
        Export();
        Assert.False(System.IO.File.Exists(Path.Combine(folder, "textures", "Grass_A_Alb.png")));
        Assert.True(System.IO.File.Exists(mine));
        Assert.True(Directory.Exists(Path.Combine(folder, "romfs")));
        System.IO.File.Delete(mine);
        System.IO.File.WriteAllBytes(ModFile("textures/Grass_A_Alb.png"), Png(64, 64));
        Export();
        Directory.Delete(Path.Combine(ModOverlay.Path(_project), "textures"), true);
        Export();
        // A folder left empty goes with the files Forge wrote into it.
        Assert.False(Directory.Exists(Path.Combine(folder, "textures")));
        Assert.DoesNotContain("permissions", System.IO.File.ReadAllText(toml));

        System.IO.File.WriteAllText(toml, "edited");
        System.IO.File.WriteAllBytes(ModFile("textures/Grass_A_Alb.png"), Png(64, 64));
        notes = Export();
        Assert.Equal("edited", System.IO.File.ReadAllText(toml));
        Assert.Contains(notes, note => note.Contains("was edited") && note.Contains("gfx.textures"));

        // The project's own manifest is used as it is, in a package too.
        Mod("mod.toml", "id = \"local/mine\"\nname = \"Own\"\nversion = \"2.0.0\"\npermissions = [\"gfx.textures\"]\n");
        string package = Path.Combine(_root, "mine.lsmod");
        var overlay = ModOverlay.Collect(_dump, _project, LongshotManifest.Toml, "local/mine");
        Assert.Empty(overlay.Warnings);
        Assert.True(LongshotPackage.Write(package, "local/mine", "mine", NoEdits(), patches: overlay.Files,
            manifest: overlay.Manifest));
        using var archive = ZipFile.OpenRead(package);
        using var reader = new StreamReader(archive.GetEntry("mod.toml")!.Open());
        Assert.Contains("name = \"Own\"", reader.ReadToEnd());
        Assert.NotNull(archive.GetEntry("textures/Grass_A_Alb.png"));

        List<string> Export()
        {
            var found = ModOverlay.Collect(_dump, _project, LongshotManifest.Toml, "local/mine");
            var list = found.Warnings.ToList();
            LongshotPackage.WriteFolder(mods, "local/mine", "mine", NoEdits(), patches: found.Files, notes: list,
                manifest: found.Manifest);
            return list;
        }

        static Dictionary<string, List<LongshotPackage.PlacementEdit>> NoEdits() => new();
    }

    [GodotFact]
    public async Task HeadlessExportTakesTheModFolderAndEditedDataFiles()
    {
        string project = Path.Combine(_root, "generated");
        Assert.Equal(0, GodotRun.Forge("new", Path.GetDirectoryName(_dump.Romfs)!, project,
            "--template", ProjectScaffold.FindTemplate(null), "--map", Bank));
        // Nothing to put in a mod, then a look alone, which none of the counts has.
        string looks = Path.Combine(_root, "looks", "mods");
        Assert.DoesNotContain("wrote ", await Run("--export-longshot", looks, "--mod-id", "local/mine"));
        Assert.False(Directory.Exists(Path.Combine(looks, "mine")));
        string picture = Path.Combine(_root, "red.png");
        System.IO.File.WriteAllBytes(picture, PngImage.Plain(255, 0, 0));
        ActorLooks.SetSkin(project, "Obj_Pot", "Pot_Alb", picture);
        string log = await Run("--export-longshot", looks, "--mod-id", "local/mine");
        Assert.Contains("exported 0 placement changes across 0 banks", log);
        Assert.Contains("exported 0 files from the mod folder", log);
        Assert.Contains("wrote ", log);
        Assert.Contains("Pot_Alb", System.IO.File.ReadAllText(Path.Combine(looks, "mine", "src", "forge-content.ts")));
        Directory.Delete(Path.Combine(project, ActorLooks.Folder), true);

        log = await Run("--edit-data", "Enemy_Octorok");
        Assert.Contains($"{Pack}/{Param}", log);
        await Run("--edit-data", $"{Pack}/{Param}");
        Edit(Path.Combine(project, "mod", "data", Pack, Param + ".json"),
            text => text.Replace("\"Life\": 8", "\"Life\": 12"));
        System.IO.File.WriteAllBytes(Path.Combine(project, "mod", "textures", "Grass_A_Alb.png"), Png(8, 8));
        string mods = Path.Combine(_root, "headless", "mods");
        log = await Run("--export-longshot", mods, "--mod-id", "local/mine");
        string folder = Path.Combine(mods, "mine");
        Assert.Contains("exported 2 files from the mod folder", log);
        Assert.Contains("wrote ", log);
        Assert.Contains("gfx.textures", System.IO.File.ReadAllText(Path.Combine(folder, "mod.toml")));
        Assert.Contains("\"Life\"", System.IO.File.ReadAllText(
            Path.Combine(folder, "patches", "data", Param.Replace('/', Path.DirectorySeparatorChar) + ".json")));
        Assert.DoesNotContain("SCRIPT ERROR", log);

        Task<string> Run(params string[] arguments) => GodotRun.Passes(project, ["--", .. arguments]);
    }

    static string Line(JsonElement op) => $"{op.GetProperty("op").GetString()} {op.GetProperty("path").GetString()} "
        + (op.TryGetProperty("value", out var value) ? value.GetRawText() : "")
        + (op.TryGetProperty("type", out var type) ? " " + type.GetString() : "");

    static Dictionary<string, object?> Row(string key, int count, float scale) => new()
        { ["__RowId"] = key, ["Count"] = count, ["Scale"] = scale, ["Id"] = new BymlU32(1) };

    static void Game(string dump, string path, byte[] data)
    {
        string file = Path.Combine(dump, "romfs", path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        System.IO.File.WriteAllBytes(file, data);
    }

    string ModFile(string path)
    {
        string file = Path.Combine(ModOverlay.Path(_project), path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        return file;
    }

    void Mod(string path, string text) => System.IO.File.WriteAllText(ModFile(path), text);

    static void Edit(string file, Func<string, string> change)
    {
        string text = System.IO.File.ReadAllText(file), changed = change(text);
        Assert.NotEqual(text, changed);
        System.IO.File.WriteAllText(file, changed);
    }

    /// <summary>The start of a PNG: its signature and header, which are all the export reads.</summary>
    static byte[] Png(int width, int height)
    {
        var data = new byte[33];
        new byte[] { 0x89, (byte)'P', (byte)'N', (byte)'G', 13, 10, 26, 10, 0, 0, 0, 13, (byte)'I', (byte)'H',
            (byte)'D', (byte)'R' }.CopyTo(data, 0);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(data.AsSpan(16), width);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(data.AsSpan(20), height);
        data[24] = 8;
        data[25] = 6;
        return data;
    }
}
