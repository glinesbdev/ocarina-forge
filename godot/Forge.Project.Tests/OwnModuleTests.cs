using System.Diagnostics;
using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

/// <summary>A mod whose author has a <c>mod.toml</c> or a content module of their own, with Forge's parts put beside them.</summary>
[Trait("Area", "Core")]
public sealed class OwnModuleTests : IDisposable
{
    const string Id = "local/mine", Mine = "src/content/mine.ts";
    const string Toml = $"""
        # My mod.
        id = "{Id}"
        name = "Mine"
        version = "1.2.3"
        api = "0.1"
        runtime = "js"
        entry = "src/start/main.ts"
        content = "{Mine}" # what I add
        permissions = [
          "content.add",
          "state.read", # hearts
        ]
        multiplayer = "host"

        [[saveFlags]]
        id = "mine"
        kind = "switch"

        """;
    const string TheirLines = """
        import { changeActor } from "longshot/content";
        import { size } from "./sizes";
        // changeActor({ actor: "Obj_Barrel" });
        changeActor({ actor: "Obj_Tree", components: { Life: { MaxLife: size } } });

        """;

    readonly TempFolder _root = new("forge-own");
    readonly string _project;
    readonly DumpFolder _dump;

    public OwnModuleTests()
    {
        _project = Path.Combine(_root.Path, "project");
        string dump = SyntheticDump.Write(Path.Combine(_root.Path, "dump"));
        string stream = Path.Combine(dump, "romfs", "Sound", "Resource", "Stream");
        Directory.CreateDirectory(stream);
        foreach (string song in new[] { "BGM_Field", "BGM_House" }) File.WriteAllBytes(Path.Combine(stream, song + ".bwav"), [1, 2, 3, 4]);
        _dump = DumpFolder.Open(dump);
    }

    public void Dispose() => _root.Dispose();

    string Own(string path) => Path.Combine(ModOverlay.Path(_project), path);

    void Mod(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Own(path))!);
        File.WriteAllText(Own(path), text);
    }

    void All()
    {
        Mod("mod.toml", Toml);
        Mod(Mine, TheirLines);
        Mod("src/content/sizes.ts", "export const size = 3;\n");
        Mod("src/start/main.ts", "import log from \"longshot/log\";\nlog.info(\"mine\");\n");
        Mod("music/BGM_Field.ogg", "OggS");
    }

    const string Script = "import { save } from \"longshot/storage\";\nif (!save.flags.get(\"forge.a\")) save.flags.set(\"forge.a\", 1);\n";

    /// <summary>What an export does with the mod's files, with a line, a script and an actor of Forge's in the mod.</summary>
    (string Folder, List<string> Warnings) Export(bool forges = true)
    {
        var overlay = ModOverlay.Collect(_dump, _project, LongshotManifest.Toml, Id);
        var (files, warnings, manifest) = (overlay.Files, overlay.Warnings, overlay.Manifest);
        if (forges && ModOverlay.WhyNoAliases(overlay) is null)
        {
            manifest = ModOverlay.AddAliases(files, manifest, [("Banc/Home/Home_Child_Static.bcett.byml", "Banc/Home/Zz01_Test_Static.bcett.byml")]);
            // (the first is one the author's module changes too, and not seen to: the line itself has to give way)
            manifest = ModOverlay.AddContent(files, manifest, ActorChanges.Module([Life("Obj_Tree", 9), Life("Obj_Barrel", 5)]));
        }
        if (forges && ModOverlay.WhyNoScript(overlay, ["storage"]) is null)
            manifest = ModOverlay.AddScript(files, manifest, "src/forge-test.ts", Script, ["storage"], ["forge.a"]);
        manifest = ModOverlay.Finish(manifest, warnings);
        string mods = Path.Combine(_root.Path, "profile", "mods");
        LongshotPackage.WriteFolder(mods, Id, "Mine", new Dictionary<string, List<LongshotPackage.PlacementEdit>>(), patches: files, notes: warnings, manifest: manifest);
        return (LongshotPackage.ModFolder(mods, Id), warnings);
    }

    static ActorChange Life(string actor, int most) => new(actor, Components: new Dictionary<string, IReadOnlyDictionary<string, object>>
        { ["Life"] = new Dictionary<string, object> { ["MaxLife"] = most } });

    static SortedDictionary<string, string> Read(string folder) => new(Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
        .ToDictionary(file => Path.GetRelativePath(folder, file).Replace('\\', '/'), File.ReadAllText), StringComparer.Ordinal);

    [Fact]
    public void ForgesPartsRunBesideTheAuthorsOwn()
    {
        All();
        var before = Read(ModOverlay.Path(_project));
        var (folder, warnings) = Export();
        var files = Read(folder);
        // (alias copies a file of the game's, and a patch then changes the copy)
        Assert.Equal("# Added by Ocarina Forge.\ndependencies = [\"longshot >= 4.2.0\"]\nminNightly = 1668\n\n" + Toml.Replace("content = ", "# Ocarina Forge's module, which imports yours: src/content/mine.ts\ncontent = ").Replace($"\"{Mine}\"", "\"src/forge-content.ts\"")
            .Replace("[\n  \"content.add\"", "[\"storage\",\n  \"content.add\"") + "\n# Added by Ocarina Forge.\n[[saveFlags]]\nid = \"forge.a\"\nkind = \"switch\"\n", files["mod.toml"]);
        string module = files["src/forge-content.ts"];
        Assert.StartsWith("// Written by Ocarina Forge from the files of mod/music.\n", module);
        Assert.Contains("\nimport \"./content/mine.ts\";\n", module);
        Assert.Contains("\nadd(() => sound({ replace: \"BGM_Field\", file: \"music/BGM_Field.ogg\" }));\n", module);
        Assert.Contains("\nfor (const [from, to] of newMapFiles) add(() => alias({ from, to }));\n", module);
        Assert.Contains("\nadd(() => changeActor({ actor: \"Obj_Tree\", components: { Life: { \"MaxLife\": 9 } } }));\n", module);
        Assert.Equal("import \"../forge-test.ts\";\n" + before["src/start/main.ts"], files["src/start/main.ts"]);
        Assert.Equal(before[Mine], files[Mine]);
        Assert.Equal(["mod/mod.toml: the mod's copy also has what Forge's parts need: content = \"src/forge-content.ts\", which runs your src/content/mine.ts first; "
            + "the permission storage; 1 save flag. Your own file is not changed.",
            "mod/mod.toml: the mod's copy also says which Longshot it needs: longshot >= 4.2.0 in dependencies; minNightly = 1668. Your own file is not changed."], warnings);

        // A second export writes the same, and the project's own files are as they were.
        Assert.Equal(warnings, Export().Warnings);
        Assert.Equal(files, Read(folder));
        Assert.Equal(before, Read(ModOverlay.Path(_project)));
    }

    [Fact]
    public void WithNothingOfForgesTheManifestIsCopiedAsItIs()
    {
        All();
        File.Delete(Own("music/BGM_Field.ogg"));
        var (folder, warnings) = Export(forges: false);
        Assert.Equal(Toml, Read(folder)["mod.toml"]);
        Assert.DoesNotContain("src/forge-content.ts", Read(folder).Keys);
        Assert.Empty(warnings);
    }

    [Fact]
    public void AContentModuleWithNoManifestRuns()
    {
        Mod(ModOverlay.ContentModule, "import { sound } from \"longshot/content\";\nsound({ replace: \"BGM_Field\", file: \"music/BGM_Field.ogg\" });\n");
        Mod("music/BGM_Field.ogg", "OggS");
        var (folder, warnings) = Export(forges: false);
        Assert.Contains("\ncontent = \"src/forge-content.ts\"\n", Read(folder)["mod.toml"]);
        Assert.Contains("permissions = [\"content.add\"]", Read(folder)["mod.toml"]);
        Assert.Equal(["mod/music: BGM_Field: your own src/forge-content.ts has a sound() of that name, so Forge writes none.",
            "mod/src/forge-content.ts: your own content module runs in the mod (an earlier Forge only copied it)."], warnings);

        // With lines of Forge's, which go in another file. A song the author's module says nothing of is one.
        Mod("music/BGM_House.ogg", "OggS");
        (folder, warnings) = Export(forges: false);
        Assert.Contains($"content = \"{ModOverlay.OtherContentModule}\"", Read(folder)["mod.toml"]);
        Assert.Contains("import \"./forge-content.ts\";", Read(folder)[ModOverlay.OtherContentModule]);
        Assert.DoesNotContain("BGM_Field", Read(folder)[ModOverlay.OtherContentModule]);
        Assert.Contains("add(() => sound({ replace: \"BGM_House\"", Read(folder)[ModOverlay.OtherContentModule]);
        Assert.Contains($"Forge's own lines are in {ModOverlay.OtherContentModule}, which runs yours first.", warnings[^1]);

        // The author's manifest names another module: this file is one of theirs that nothing names, and stays so.
        Mod("mod.toml", Toml);
        Mod(Mine, "");
        Assert.Contains("import \"./content/mine.ts\";", Read(Export(forges: false).Folder)[ModOverlay.OtherContentModule]);
    }

    [Theory]
    [InlineData("multiplayer = \"host\"", "multiplayer = \"local\"", "multiplayer = \"local\", which a mod that adds content cannot be")]
    [InlineData("multiplayer = \"host\"", "name = \"Twice\"", "Forge cannot read your own mod/mod.toml (line 13: name is there twice)")]
    [InlineData("  \"content.add\",", "]\noptionalPermissions = [\"content.add\",", "has content.add in optionalPermissions")]
    public void AManifestForgeCannotAddToIsCopiedAsItIs(string part, string instead, string why)
    {
        All();
        Mod("mod.toml", Toml.Replace(part, instead));
        var (folder, warnings) = Export();
        Assert.Equal(Toml.Replace(part, instead), Read(folder)["mod.toml"]);
        Assert.Contains(warnings, line => line.StartsWith("mod/music: the files are copied, but your content module has to declare them", StringComparison.Ordinal)
            && line.Contains(why, StringComparison.Ordinal));
        Assert.DoesNotContain(warnings, line => line.Contains("the mod's copy also has", StringComparison.Ordinal));
        Assert.DoesNotContain("src/forge-content.ts", Read(folder).Keys);
    }

    [Fact]
    public void ForgesOwnScriptsGetTheirPermissionsAndTheAuthorsAreOnlyNamed()
    {
        const string needs = "import { flags } from \"longshot/game\";\nimport { spawn } from \"longshot/actors\";\nflags.set(\"A\", 1);\nspawn({});\n";
        string blocks = $"src/{Blocks.Generated}";
        Mod("mod.toml", $"id = \"{Id}\"\nentry = \"src/main.ts\"\napi = \"0.1\"\nruntime = \"js\"\npermissions = [\"state.read\"]\n");
        Mod("src/main.ts", $"import \"./{Blocks.Generated}\";\nimport {{ damageTaken }} from \"longshot/rules\";\nimport \"longshot/audio\";\n");
        Mod(blocks, needs);
        Mod($"src/{Cutscenes.Generated}", "import { x } from \"longshot/camera\";\n"); // (nothing imports it)
        var (folder, warnings) = Export(forges: false);
        Assert.Contains("permissions = [\"actors.read\", \"actors.spawn\", \"state.write\", \"state.read\"]", Read(folder)["mod.toml"]);
        Assert.Contains("multiplayer = \"all\"", Read(folder)["mod.toml"]);
        Assert.Equal(["mod/mod.toml: src/main.ts seems to need state.write, which the permissions there do not have.",
            "mod/mod.toml: the mod's copy also has what Forge's parts need: the permissions actors.read, actors.spawn, state.write; multiplayer = \"all\". Your own file is not changed.",
            "mod/mod.toml: the mod's copy also says which Longshot it needs: longshot >= 4.3.0 in dependencies; minNightly = 1759. Your own file is not changed."], warnings);

        // What the author took back, may ask for later, or has ruled out is not added.
        ModScripts.SetTicked(_project, ["actors.read", "state.read", "state.write"]);
        Assert.Equal(["actors.spawn", "camera.write"], ModScripts.Declined(_project));
        (_, warnings) = Export(forges: false);
        Assert.Contains(warnings, line => line == $"mod/mod.toml: {blocks} seems to need actors.spawn, which the permissions there do not have. Forge does not add what you took back in the Forge tab.");
        Mod("mod.toml", File.ReadAllText(Own("mod.toml")) + "multiplayer = \"local\"\noptionalPermissions = [\"actors.read\"]\n");
        (folder, warnings) = Export(forges: false);
        // (only which Longshot it needs)
        Assert.Equal("# Added by Ocarina Forge.\ndependencies = [\"longshot >= 4.3.0\"]\nminNightly = 1759\n\n" + File.ReadAllText(Own("mod.toml")), Read(folder)["mod.toml"]);
        Assert.Contains(warnings, line => line.Contains($"{blocks} needs actors.read, which is in optionalPermissions", StringComparison.Ordinal));
        Assert.Contains(warnings, line => line.Contains($"{blocks} seems to need actors.spawn, state.write", StringComparison.Ordinal) && line.Contains("(write \"all\" or \"host\")", StringComparison.Ordinal));
    }

    [Fact]
    public void AManifestWithNoEntryNamesTheScriptThatDoesNotRun()
    {
        Mod("mod.toml", $"id = \"{Id}\"\n");
        Assert.Empty(Export(forges: false).Warnings);
        Mod("src/main.ts", "import \"longshot/log\";\n");
        Assert.Equal("mod/mod.toml: it has no entry, so src/main.ts does not run, nor the blocks and cutscenes it imports. Add entry = \"src/main.ts\".",
            Assert.Single(Export(forges: false).Warnings));
    }

    [Fact]
    public void AScriptOfForgesNeedsRoomBesideTheAuthors()
    {
        All();
        string? Why() => ModOverlay.WhyNoScript(ModOverlay.Collect(_dump, _project, LongshotManifest.Toml, Id), ["storage"]);
        Assert.Null(Why());
        Mod("mod.toml", Toml.Replace("multiplayer = \"host\"", "optionalPermissions = [\"storage\"]"));
        Assert.Contains("has storage in optionalPermissions", Why());
        Mod("mod.toml", Toml.Replace("start/main.ts", "gone.ts"));
        Assert.Contains("names the entry src/gone.ts, which mod/ does not have", Why());
        // With no entry of the author's, the script is the mod's.
        Mod("mod.toml", Toml.Replace("entry = \"src/start/main.ts\"\n", ""));
        Assert.Contains("# Added by Ocarina Forge.\nentry = \"src/forge-test.ts\"\n", Read(Export().Folder)["mod.toml"]);
    }

    [Fact]
    public void AnEditedManifestOfTheModSaysWhatItLacks()
    {
        All();
        var (folder, _) = Export();
        File.AppendAllText(Path.Combine(folder, "mod.toml"), "# mine\n");
        Assert.Contains(Export().Warnings, line => line.Contains("was edited, so Forge left it. Your mod.toml in the project's mod folder is not copied over it, "
            + "and Forge's parts need it to have content = \"src/forge-content.ts\"", StringComparison.Ordinal));
    }

    [Fact]
    public void WhatTheAuthorsModuleDeclaresIsRead()
    {
        All();
        Mod("src/content/sizes.ts", "/* 'Obj_Pot' */ export const size = 3; // it's\nexport const more = ['Obj_Rock', `Obj_Crate`];\nmodelOf(\"Obj_Bush\"); const url = \"http://x\"; add({ from: \"Obj_Sign\" });\n");
        var overlay = ModOverlay.Collect(_dump, _project, LongshotManifest.Toml, Id);
        var own = OwnContent.Of(overlay.Files, overlay.Manifest)!;
        Assert.Equal(["Obj_Crate", "Obj_Rock", "Obj_Tree"], new[] { "Obj_Barrel", "Obj_Bush", "Obj_Crate", "Obj_Pot", "Obj_Rock", "Obj_Sign", "Obj_Tree", "Tree" }.Where(own.Changes));
        Assert.False(own.Says("sound", "BGM_Field"));
        Assert.Null(OwnContent.Of(overlay.Files, new ModManifest()));
    }

    [Theory]
    [InlineData("src/a.ts", "src/b.ts", "./b.ts")]
    [InlineData("a.ts", "src/b.ts", "./src/b.ts")]
    [InlineData("src/x/y/a.ts", "src/b.ts", "../../b.ts")]
    [InlineData("scripts/a.ts", "src/x/b.ts", "../src/x/b.ts")]
    public void OneFileReachesAnother(string from, string to, string path) => Assert.Equal($"import \"{path}\";", OwnContent.Import(from, to));

    [LongshotFact]
    public void LongshotTakesTheTwoTogether()
    {
        All();
        var (folder, _) = Export();
        var check = ScriptCheck.Parse(Run("mod", "--output", "json", "check", folder).Output);
        Assert.True(check.Ran && check.Ok, string.Join("; ", check.Problems));

        // Both modules run, the author's first. Where both change one actor theirs stays, and the rest of Forge's is there.
        Directory.CreateDirectory(Path.Combine(folder, "test"));
        File.WriteAllText(Path.Combine(folder, "test", "two.test.ts"), """
            export default {
              "two content modules": async (game, assert) => {
                await game.start();
                assert.equal(game.content.error, null);
                const made = JSON.stringify([game.content.plan, game.content.outputs]);
                assert.equal(made.includes("Zz01_Test_Static"), true);
                assert.equal(made.includes("BGM_Field"), true);
                assert.equal(made.includes("Obj_Tree") && made.includes("Obj_Barrel"), true);
                assert.equal(/MaxLife\W+(set |value\W+)?3\b/.test(made) || made, true);
                assert.equal(/MaxLife\W+(set |value\W+)?9\b/.test(made), false);
              },
            };
            """);
        var test = Run("mod", "test", folder);
        Assert.True(test.Code == 0, test.Output);
        Assert.Contains("two content modules", test.Output);
    }

    [LongshotFact]
    public void LongshotTakesAContentModuleWithNoManifestAndOneWithTablesOfFlags()
    {
        Mod(ModOverlay.ContentModule, TheirLines.Replace("import { size } from \"./sizes\";", "const size = 4;"));
        var (folder, _) = Export();
        var check = ScriptCheck.Parse(Run("mod", "--output", "json", "check", folder).Output);
        Assert.True(check.Ran && check.Ok, string.Join("; ", check.Problems));
        // A manifest with next to nothing in it gets all that code needs.
        Mod("mod.toml", $"\uFEFF#:schema https://longshot.magicbean.dev/schemas/mod.schema.json\r\nid = \"{Id}\"\r\nname = \"Mine\"\r\nversion = \"1.0.0\"\r\n\r\n[game]\r\nbuilds = [\"*\"]\r\n");
        Directory.Delete(folder, true);
        check = ScriptCheck.Parse(Run("mod", "--output", "json", "check", Export().Folder).Output);
        Assert.True(check.Ran && check.Ok, string.Join("; ", check.Problems));
        // And the Forge tab's own check reads the merged one.
        Mod("src/main.ts", $"import \"./{Blocks.Generated}\";\n");
        Mod($"src/{Blocks.Generated}", "import { flags } from \"longshot/game\";\nflags.set(\"A\", 1);\n");
        Mod("mod.toml", $"id = \"{Id}\"\nname = \"Mine\"\nversion = \"1.0.0\"\napi = \"0.1\"\nruntime = \"js\"\nentry = \"src/main.ts\"\n");
        File.Delete(Own(ModOverlay.ContentModule));
        check = ScriptCheck.Run(LongshotFactAttribute.Program(), _project, Id);
        Assert.True(check.Ran && check.Ok, string.Join("; ", check.Problems));
    }

    (int Code, string Output) Run(params string[] arguments)
    {
        var start = new ProcessStartInfo(LongshotFactAttribute.Program()) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (string argument in arguments) start.ArgumentList.Add(argument);
        start.Environment["LONGSHOT_CACHE"] = Path.Combine(_root.Path, "cache");
        using var process = Process.Start(start)!;
        var errors = process.StandardError.ReadToEndAsync();
        string output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return (process.ExitCode, arguments.Contains("json") ? output : output + errors.Result);
    }
}
