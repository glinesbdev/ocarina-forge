using System.Text;
using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

[Trait("Area", "Core")]
public sealed class ModScriptsTests : IDisposable
{
    readonly string _root = Path.Combine(Path.GetTempPath(), "forge-scripts-" + Guid.NewGuid().ToString("N"));
    readonly string _project;

    public ModScriptsTests()
    {
        _project = Path.Combine(_root, "project");
        Directory.CreateDirectory(_project);
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    static ScriptTemplate Template(string id) => ModScripts.Templates.First(item => item.Id == id);

    [Fact]
    public void EveryTemplateNamesAFileAndOnlyKnownPermissions()
    {
        var known = ModScripts.Catalog.Select(item => item.Name).ToHashSet();
        foreach (var template in ModScripts.Templates)
        {
            Assert.True(ModScripts.ValidName(template.File), template.Id);
            Assert.All(template.Permissions, name => Assert.Contains(name, known));
            // What a template asks for is what its own code needs (the guess agrees with it).
            Assert.Equal(template.Permissions.Order(), ModScripts.Detect(template.Text), StringComparer.Ordinal);
        }
    }

    [Theory]
    [InlineData("main.ts", true)]
    [InlineData("on-map.tsx", true)]
    [InlineData("a_b-1.js", true)]
    [InlineData("../x.ts", false)]
    [InlineData("sub/x.ts", false)]
    [InlineData("x.txt", false)]
    [InlineData(".hidden.ts", false)]
    [InlineData("main", false)]
    public void ChecksNames(string name, bool valid) => Assert.Equal(valid, ModScripts.ValidName(name));

    [Fact]
    public void CreatesAScriptAndTicksItsPermissions()
    {
        string file = ModScripts.Create(_project, Template("flag-set"), "main.ts");

        Assert.Equal(Template("flag-set").Text, File.ReadAllText(file));
        Assert.Equal(["main.ts"], ModScripts.Files(_project));
        Assert.True(ModScripts.HasEntry(_project));
        Assert.Equal(["state.read", "state.write"], ModScripts.Permissions(_project));
        Assert.Throws<InvalidOperationException>(() => ModScripts.Create(_project, Template("map"), "main.ts"));
        Assert.Throws<InvalidOperationException>(() => ModScripts.Create(_project, Template("map"), "bad name.ts"));

        ModScripts.Create(_project, Template("behaviour"), "behaviour.ts");
        Assert.Equal(["main.ts", "behaviour.ts"], ModScripts.Files(_project));
        Assert.Contains("actors.write", ModScripts.Permissions(_project));
        // The settings file is the project's, not the mod's: an export leaves it out.
        Assert.True(File.Exists(Path.Combine(ModOverlay.Path(_project), ModScripts.SettingsFile)));
    }

    [Fact]
    public void SeesWhatCodeNeeds()
    {
        Assert.Empty(ModScripts.Detect("const x = 1;"));
        Assert.Equal(["state.read"], ModScripts.Detect("import { flags } from \"longshot/game\";\nflags.get(\"A\");"));
        Assert.Equal(["state.read", "state.write"],
            ModScripts.Detect("import { flags } from 'longshot/game';\nflags.set(\"A\", 1);"));
        Assert.Equal(["actors.read", "actors.spawn"],
            ModScripts.Detect("import { spawn } from \"longshot/actors\";\nspawn({});"));
        Assert.Contains("actors.read", ModScripts.Detect("import player from \"longshot/player\";\nplayer.actor()?.key;"));
        Assert.DoesNotContain("actors.read", ModScripts.Detect("import player from \"longshot/player\";\nplayer.state();"));
        Assert.Equal(["state.write"], ModScripts.Detect("import { damageTaken } from \"longshot/rules\";"));

        // The camera's setPosition is not an actor's, by whatever name the camera is held.
        const string both = "import actors from \"longshot/actors\";\nimport camera from \"longshot/camera\";\n";
        const string shot = "let view: CameraOverride | null = null;\nview = camera.override({ fov: 45 });\nconst mine = view;\nmine.setPosition(at);\nview?.setPosition(at);\n";
        Assert.Equal(["actors.read", "camera.write"], ModScripts.Detect(both + shot));
        Assert.Equal(["actors.read", "camera.write"], ModScripts.Detect(both + "camera.override().setPosition(at);"));
        Assert.Equal(["actors.read", "actors.write", "camera.write"], ModScripts.Detect(both + shot + "wolf.setPosition(at);"));
    }

    [Fact]
    public void AnExportNamesTheEntryAndPermissions()
    {
        string dump = SyntheticDump.Write(Path.Combine(_root, "dump"));
        ModScripts.Create(_project, Template("map"), "main.ts");

        var result = ModOverlay.Collect(DumpFolder.Open(dump), _project, LongshotManifest.Toml, "local/test");

        Assert.Equal(ModScripts.Entry, result.Manifest.Entry);
        Assert.Equal(["state.read"], result.Manifest.Permissions);
        // The script itself is copied by the mod folder's own rule, and the settings file is not.
        Assert.Contains(result.Files, file => file.Path == "src/main.ts");
        Assert.DoesNotContain(result.Files, file => file.Path.Contains(ModScripts.SettingsFile));
        string manifest = Encoding.UTF8.GetString(LongshotManifest.New(LongshotManifest.Toml, "local/test", "Test", result.Manifest));
        Assert.Contains("entry = \"src/main.ts\"", manifest);
        Assert.Contains("runtime = \"js\"", manifest);
        Assert.Contains("permissions = [\"state.read\"]", manifest);
    }

    [Fact]
    public void AnOwnManifestOrNoEntryLeavesTheManifestAlone()
    {
        string dump = SyntheticDump.Write(Path.Combine(_root, "dump"));
        ModScripts.Create(_project, Template("blank"), "other.ts");
        Assert.Null(ModOverlay.Collect(DumpFolder.Open(dump), _project, LongshotManifest.Toml, "local/test").Manifest.Entry);

        ModScripts.Create(_project, Template("map"), "main.ts");
        File.WriteAllText(Path.Combine(ModOverlay.Path(_project), "mod.toml"), "id = \"local/test\"\nname = \"x\"\nversion = \"0.1.0\"\n");
        var own = ModOverlay.Collect(DumpFolder.Open(dump), _project, LongshotManifest.Toml, "local/test");
        Assert.Null(own.Manifest.Entry);
        Assert.NotNull(own.Manifest.Own);
    }

    [Fact]
    public void ReadsLongshotsAnswer()
    {
        var bad = ScriptCheck.Parse("""
            {"ok":false,"command":"check","error":{"code":"failed","text":"1 problem (above)"},"result":{"problems":[
              {"file":"mod.toml","severity":"hint","code":"manifest.local","text":"owner local"},
              {"file":"mod.toml","severity":"warning","code":"manifest.license","text":"no license"},
              {"file":"src/main.ts","line":5,"col":2,"severity":"error","code":"compile","text":"Expected }"}],"errors":1}}
            """);
        Assert.True(bad.Ran);
        Assert.False(bad.Ok);
        var problem = Assert.Single(bad.Problems);
        Assert.Equal(new ScriptProblem("src/main.ts", 5, 2, "error", "Expected }"), problem);

        Assert.True(ScriptCheck.Parse("{\"ok\":true,\"result\":{\"problems\":[]}}").Ok);
        Assert.False(ScriptCheck.Parse("not json").Ran);
        Assert.False(ScriptCheck.Run("", _project, "local/test").Ran);
    }

    [Fact]
    public void NeverRunsTheGameForACheck()
    {
        string game = Path.Combine(_root, "game");
        Directory.CreateDirectory(Path.Combine(game, "romfs"));
        foreach (string name in new[] { "longshot.exe", "Longshot.exe", "longshot-game.exe", "longshot-builder.exe" })
            File.WriteAllText(Path.Combine(game, name), "x");
        // Beside a romfs folder it is the game's own folder, whatever it is called.
        Assert.NotNull(ScriptCheck.Refusal(Path.Combine(game, "longshot-builder.exe")));
        string tools = Path.Combine(_root, "tools");
        Directory.CreateDirectory(tools);
        foreach (string name in new[] { "longshot.exe", "Longshot.exe", "longshot-game.exe", "LongshotBuilder.exe", "longshot-builder.exe" })
            File.WriteAllText(Path.Combine(tools, name), "x");
        foreach (string name in new[] { "longshot.exe", "Longshot.exe", "longshot-game.exe" })
        {
            Assert.NotNull(ScriptCheck.Refusal(Path.Combine(tools, name)));
            Assert.False(ScriptCheck.Run(Path.Combine(tools, name), _project, "local/test").Ran);
        }
        // The setup tool that builds the game is not the mod tool.
        Assert.NotNull(ScriptCheck.Refusal(Path.Combine(tools, "LongshotBuilder.exe")));
        // A builder with no mod tools in it cannot check, and one that has them can.
        Assert.NotNull(ScriptCheck.Refusal(Path.Combine(tools, "longshot-builder.exe")));
        File.WriteAllText(Path.Combine(tools, "longshot-builder.exe"), "mod check");
        Assert.Null(ScriptCheck.Refusal(Path.Combine(tools, "longshot-builder.exe")));
        Assert.NotNull(ScriptCheck.Refusal(""));
        Assert.NotNull(ScriptCheck.Refusal(Path.Combine(tools, "missing-builder.exe")));
    }

    /// <summary>The real program, where this PC has it (Longshot's builder, built for the game).</summary>
    [LongshotFact]
    public void LongshotsCheckFindsAMistakeInAScript()
    {
        string program = LongshotFactAttribute.Program();

        // Every template is clean on its own: it compiles, links, and asks for what its code uses.
        foreach (var template in ModScripts.Templates)
        {
            string alone = Path.Combine(_root, "t-" + template.Id);
            Directory.CreateDirectory(alone);
            ModScripts.Create(alone, template, "main.ts");
            var result = ScriptCheck.Run(program, alone, "local/test");
            Assert.True(result.Ran && !result.Problems.Any(item => item.Severity == "error"),
                $"{template.Id}: " + string.Join("; ", result.Problems.Select(item => $"{item.File}:{item.Line} {item.Severity} {item.Text}")));
        }

        string file = ModScripts.Create(_project, Template("map"), "main.ts");
        var good = ScriptCheck.Run(program, _project, "local/test");
        Assert.True(good.Ran, string.Join("; ", good.Problems.Select(item => item.Text)));
        Assert.True(good.Ok, string.Join("; ", good.Problems.Select(item => $"{item.File}:{item.Line} {item.Text}")));

        File.WriteAllText(file, File.ReadAllText(file) + "\nmapLoaded.on((e) => {\n");
        var bad = ScriptCheck.Run(program, _project, "local/test");
        Assert.False(bad.Ok);
        Assert.Contains(bad.Problems, item => item.File == "src/main.ts" && item.Line > 0 && item.Severity == "error");
    }
}
