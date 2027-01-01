using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

/// <summary>What each file of the author's work is, and how <c>mod/</c> comes into Godot's FileSystem dock and stays out of trouble there.</summary>
[Trait("Area", "Core")]
public sealed class ModFilesTests : IDisposable
{
    const string Flow = "Event/EventFlow/Test.bfevfl";

    readonly TempFolder _root = new("forge-mod-files");
    string Project => Path.Combine(_root.Path, "project");
    string Mod => ModOverlay.Path(Project);

    public ModFilesTests() => Directory.CreateDirectory(Project);
    public void Dispose() => _root.Dispose();

    void Put(string path, string text = "")
    {
        string file = Path.Combine(Mod, path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, text);
    }

    /// <summary>Every file and folder of the project, with a hash of what is in it.</summary>
    SortedDictionary<string, string> Tree()
    {
        var tree = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (string path in Directory.EnumerateFileSystemEntries(Project, "*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0 }))
            tree[Path.GetRelativePath(Project, path).Replace('\\', '/')] =
                Directory.Exists(path) ? "folder" : Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
        return tree;
    }

    /// <summary>A <c>mod/</c> as the Forge before this one left it: one <c>.gdignore</c> over all of it.</summary>
    void Older()
    {
        ModOverlay.Create(Project);
        foreach (string file in Directory.EnumerateFiles(Mod, ".gdignore", SearchOption.AllDirectories)) File.Delete(file);
        File.Delete(Path.Combine(Mod, ".gitignore"));
        Put(".gdignore");
    }

    [Theory]
    [InlineData("mod/flows/Npc_Kokiri_Saria_Child.edit.json", ModFileKind.Conversation, "Npc_Kokiri_Saria_Child")]
    [InlineData("mod/talks/LostSword.json", ModFileKind.Talk, "LostSword")]
    [InlineData("mod/talks/lost sword.json", ModFileKind.TextFile, "talks/lost sword.json")]
    [InlineData("res://mod/characters/Npc_Mido.edit.json", ModFileKind.Character, "Npc_Mido")]
    [InlineData("looks/Npc_Mido.json", ModFileKind.Look, "Npc_Mido")]
    [InlineData("looks/Link.json", ModFileKind.LinkLook, "Link")]
    [InlineData("actors/PaleWolf/actor.json", ModFileKind.Actor, "PaleWolf")]
    [InlineData("items/MoonDisc/item.json", ModFileKind.Item, "MoonDisc")]
    [InlineData("lights/PinkForest.json", ModFileKind.Light, "PinkForest")]
    [InlineData("mod/quests/LostSword.json", ModFileKind.Quest, "LostSword")]
    [InlineData("mod/shops/Npc_Zz_Shop.json", ModFileKind.Shop, "Npc_Zz_Shop")]
    [InlineData("mod/shops/Zz01_Village.Npc_Zz_Shop.json", ModFileKind.Shop, "Zz01_Village.Npc_Zz_Shop")]
    [InlineData("mod/shops/Village.json", ModFileKind.TextFile, "shops/Village.json")]
    [InlineData("mod/shops/zz shop.json", ModFileKind.TextFile, "shops/zz shop.json")]
    [InlineData("prefabs/lonlon-house.json", ModFileKind.Prefab, "lonlon-house")]
    [InlineData("mod/flags.json", ModFileKind.Flags, "flags.json")]
    [InlineData("mod/texts.json", ModFileKind.Texts, "texts.json")]
    [InlineData("mod/src/main.ts", ModFileKind.Script, "src/main.ts")]
    [InlineData("mod/src/parts/door.js", ModFileKind.Script, "src/parts/door.js")]
    [InlineData("mod/elsewhere/door.ts", ModFileKind.Script, "elsewhere/door.ts")]
    [InlineData("mod/src/blocks-main.generated.ts", ModFileKind.Blocks, "blocks-main.generated.ts")]
    [InlineData("mod/src/blocks-helpers.generated.ts", ModFileKind.Blocks, "blocks-helpers.generated.ts")]
    [InlineData("mod/src/cutscenes.generated.ts", ModFileKind.Cutscenes, "cutscenes.generated.ts")]
    [InlineData("mod/src/cutscenes-player.generated.tsx", ModFileKind.Cutscenes, "cutscenes-player.generated.tsx")]
    [InlineData("mod/mod.toml", ModFileKind.TextFile, "mod.toml")]
    [InlineData("mod/notes/plan.md", ModFileKind.TextFile, "notes/plan.md")]
    // Not where Forge reads a conversation, so it is a text file with nothing of Forge's to open it.
    [InlineData("mod/flows/npcs/Npc_Mido.edit.json", ModFileKind.TextFile, "flows/npcs/Npc_Mido.edit.json")]
    [InlineData("mod/flows/Npc_Mido.json", ModFileKind.TextFile, "flows/Npc_Mido.json")]
    public void AFileIsWhatItsPlaceAndNameSay(string path, ModFileKind kind, string name)
    {
        var file = ModFiles.Of(path)!;
        Assert.Equal((kind, name), (file.Kind, file.Name));
        Assert.StartsWith(path.Contains("mod/") ? "mod/" : kind is ModFileKind.Look or ModFileKind.LinkLook ? "looks/" : kind == ModFileKind.Actor ? "actors/" : kind == ModFileKind.Item ? "items/" : kind == ModFileKind.Light ? "lights/" : "prefabs/", file.Path);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("mod")]
    [InlineData("main.tscn")]
    [InlineData("scripts/tool.ts")]
    [InlineData("mod/picture.png")]
    [InlineData("looks/Npc_Mido/Body_Alb.png")]
    [InlineData("actors/pale wolf/actor.json")]
    [InlineData("actors/PaleWolf/notes.json")]
    [InlineData("maps/child/KokiriForest/map.json")]
    public void AnythingElseIsLeftToGodot(string? path) => Assert.Null(ModFiles.Of(path));

    [Fact]
    public void ANewFolderIsShownWithItsRawFoldersHidden()
    {
        ModOverlay.Create(Project);

        Assert.False(File.Exists(Path.Combine(Mod, ".gdignore")));
        Assert.Equal(["data", "music", "patches", "romfs", "textures"], Directory.EnumerateDirectories(Mod)
            .Where(folder => File.Exists(Path.Combine(folder, ".gdignore"))).Select(folder => Path.GetFileName(folder)!).Order());
        var before = Tree();
        ModOverlay.Create(Project);
        Assert.Equal(before, Tree());
    }

    [Fact]
    public void AnUpdateShowsAnOlderProjectsFolderOnceAndMovesNothing()
    {
        Older();
        Put("src/main.ts", "// mine");
        Put("src/logo.png", "picture");
        Put("flows/Test.edit.json", "{}");
        Put("textures/Grass_A_Alb.png", "picture");
        // Three folders Forge does not know: one with a sound deep in it, one with nothing Godot imports, one of a tool's.
        Put("voices/child/hello.OGG", "sound");
        Put("notes/plan.md", "text");
        Put(".vscode/icon.png", "picture");
        var before = Tree();

        Assert.True(ModFiles.Show(Project));

        var after = Tree();
        string[] made = ["mod/.gitignore", "mod/data/.gdignore", "mod/music/.gdignore", "mod/patches/.gdignore",
            "mod/romfs/.gdignore", "mod/textures/.gdignore", "mod/voices/.gdignore"];
        Assert.Equal(made, after.Keys.Except(before.Keys));
        Assert.Equal(["mod/.gdignore"], before.Keys.Except(after.Keys));
        Assert.All(before.Keys.Intersect(after.Keys), path => Assert.Equal(before[path], after[path]));

        // Again, as every build does it: nothing. A folder the author makes in FileSystem now, with a picture, stays shown.
        Put("pictures/map.png", "picture");
        after = Tree();
        Assert.False(ModFiles.Show(Project));
        Assert.Equal(after, Tree());
    }

    /// <summary>The Forge before this one puts its <c>.gdignore</c> back whenever it writes to the folder.</summary>
    [Fact]
    public void AnOlderForgeInBetweenChangesNothingForGood()
    {
        Older();
        Put("flows/Test.edit.json", "{}");
        Assert.True(ModFiles.Show(Project));
        // Made in FileSystem: Godot has imported the picture.
        Put("pictures/map.png", "picture");
        Put("pictures/map.png.import", "[remap]");
        var shown = Tree();

        Put(".gdignore");
        Assert.True(ModFiles.Show(Project));

        Assert.Equal(shown, Tree());
    }

    [Fact]
    public void ACancelledBuildPutsTheHiddenFolderBack()
    {
        Older();
        Put("voices/hello.ogg", "sound");
        var before = Tree();
        var journal = RunJournal.Start(Project);
        Assert.True(ModFiles.Show(Project));

        Assert.Empty(journal.Rollback());

        var after = Tree();
        foreach (string own in after.Keys.Where(path => path.StartsWith(".ocarina", StringComparison.Ordinal)).ToList()) after.Remove(own);
        Assert.Equal(before, after);
    }

    [Fact]
    public void ARefreshOfTheAddonShowsTheFolder()
    {
        Older();

        ProjectScaffold.RefreshAddon(ProjectScaffold.FindTemplate(null), Project);

        Assert.False(File.Exists(Path.Combine(Mod, ".gdignore")));
        Assert.True(File.Exists(Path.Combine(Mod, "romfs", ".gdignore")));
    }

    [Fact]
    public void AProjectWithNoFilesOfItsOwnGetsNoFolder()
    {
        Assert.False(ModFiles.Show(Project));
        Assert.Empty(Directory.EnumerateFileSystemEntries(Project));
    }

    /// <summary>The project's root rules leave out every folder called <c>textures</c>, <c>models</c>, <c>materials</c> or <c>maps</c>, the author's too.</summary>
    [Fact]
    public void GitKeepsWhatIsInTheFolderAndStillLeavesOutTheGames()
    {
        File.Copy(Path.Combine(ProjectScaffold.FindTemplate(null), "gitignore.txt"), Path.Combine(Project, ".gitignore"));
        ModOverlay.Create(Project);
        string[] mine = ["mod/textures/Grass_A_Alb.png", "mod/romfs/models/a.bin", "mod/src/maps/forest.ts", "mod/materials/a.json", "mod/flows/Test.edit.json"],
            games = ["textures/Grass.png", "models/A/A.tscn", "maps/child/A.tscn", "materials/a.tres", "locale/en_US.po", "events/A.cs", "mod/src/tool.gd.uid",
                "mod/data/Pack/Actor/A.json", "mod/data/maps/A.json"];
        foreach (string file in mine.Concat(games))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(Project, file))!);
            File.WriteAllText(Path.Combine(Project, file), "");
        }
        if (Git("init", "-q", ".") is null) return; // (no git on this PC)

        string[] ignored = Git(["check-ignore", "--", .. mine, .. games])!.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(games.Order(StringComparer.Ordinal), ignored.Order(StringComparer.Ordinal));
        // Without the file the pictures are left out and nothing says so.
        File.Delete(Path.Combine(Mod, ".gitignore"));
        Assert.Contains(mine[0], Git(["check-ignore", "--", .. mine])!);

        // The author's own rules stay as they are.
        Put(".gitignore", "drafts/\n");
        ModOverlay.Create(Project);
        ModFiles.Show(Project);
        Assert.Equal("drafts/\n", File.ReadAllText(Path.Combine(Mod, ".gitignore")));
    }

    /// <summary>What git says in the project's folder, by the rules there alone. Null when this PC has no git.</summary>
    string? Git(params string[] arguments)
    {
        var start = new ProcessStartInfo("git") { WorkingDirectory = Project, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (string argument in (string[])["-c", "core.excludesFile=", .. arguments]) start.ArgumentList.Add(argument);
        // (a hook that runs the tests names its own repository in these)
        foreach (string name in new[] { "GIT_DIR", "GIT_WORK_TREE", "GIT_INDEX_FILE", "GIT_PREFIX" }) start.Environment.Remove(name);
        try
        {
            using var git = Process.Start(start)!;
            var errors = git.StandardError.ReadToEndAsync();
            string said = git.StandardOutput.ReadToEnd();
            git.WaitForExit();
            Assert.True(git.ExitCode is 0 or 1, errors.Result);
            return said;
        }
        catch (System.ComponentModel.Win32Exception) { return null; }
    }

    DumpFolder Dump()
    {
        string dump = SyntheticDump.Write(Path.Combine(_root.Path, "dump"));
        void Game(string path, byte[] data)
        {
            string file = Path.Combine(dump, "romfs", path);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllBytes(file, data);
        }
        Game("Sound/Resource/Stream/BGM_Field.bwav", [1, 2, 3, 4]);
        Game("Tex/Grass_A_Alb.bntx.zs", [5, 6, 7, 8]);
        Game("GameData/GameDataList.Product.100.byml", BymlWriter.Dump(new Dictionary<string, object?>
        {
            ["Data"] = new Dictionary<string, object?>
            {
                ["Bool"] = new List<object?> { new Dictionary<string, object?> { ["Hash"] = new BymlU32(Murmur3.Hash32("Taken")) } },
            },
        }));
        var data = new FlowActor("GameDataActor", "", "", [GameFlow.SetFlag], [FlowPatching.FlagQuery], []);
        var talker = new FlowActor("Npc_EventStarter", "", "", ["EventTalk"], [], []);
        Game(Flow, SyntheticEventFlow.Write(new EventFile("Test", [new Flowchart("Test", [data, talker],
            [new ActionEvent("Hi", -1, 1, "EventTalk", [new("MessageId", "Talk/Test:Hello")])], [new("Talk", 0, [])])], [])));
        return DumpFolder.Open(dump);
    }

    ModFileSummary Said(string path, DumpFolder dump) => ModFileSummary.Of(Project, ModFiles.Of(path)!, dump);

    [Fact]
    public void TheInspectorSaysWhatAFileHoldsAndWhatKeepsItOutOfTheMod()
    {
        var dump = Dump();
        Work();
        var talk = Said("res://mod/flows/Test.edit.json", dump);
        Assert.Equal("Your changes to the game's conversation Test: 1 changed step.", Assert.Single(talk.Lines));
        Assert.Empty(talk.Problems);
        Assert.Equal("The game starts your mod's scripts here.", Assert.Single(Said("mod/src/main.ts", dump).Lines));
        Assert.Equal("Imported by src/main.ts.", Assert.Single(Said("mod/src/door.ts", dump).Lines));
        Assert.Empty(Said("mod/src/door.ts", dump).Problems);
        Assert.Contains("(1 rule)", Assert.Single(Said($"mod/src/{Blocks.Generated}", dump).Lines));
        Assert.Contains("My_Flag", Assert.Single(Said("mod/flags.json", dump).Lines));

        Put("src/loose.ts", "");
        Assert.Contains("The game does not run it: it runs src/main.ts", Assert.Single(Said("mod/src/loose.ts", dump).Problems));
        // Names no conversation and no actor has, and one whose case only Windows takes for the other.
        Put("flows/Tset.edit.json", "{ \"steps\": [] }");
        Assert.Contains("no conversation called Tset", Assert.Single(Said("mod/flows/Tset.edit.json", dump).Problems));
        Assert.Contains("no conversation called test", Said("mod/flows/test.edit.json", dump).Problems[0]);
        Assert.Contains("no actor called Npc_Nobody", Assert.Single(Said("mod/characters/Npc_Nobody.edit.json", dump).Problems));
        Assert.Contains("no actor called Npc_Nobody", Assert.Single(Said("looks/Npc_Nobody.json", dump).Problems));
        // Where Forge does not read it, broken, and gone.
        Assert.Contains("directly in that folder", Assert.Single(Said("mod/flows/npcs/Test.edit.json", dump).Problems));
        Put("flows/Test.edit.json", "{");
        Assert.Contains("could not be read", Assert.Single(Said("mod/flows/Test.edit.json", dump).Problems));
        Assert.NotEmpty(Said("prefabs/none.json", dump).Problems);
        Put(".blocks/main.json", "[]");
        Assert.Contains("not a file of blocks", Assert.Single(Said($"mod/src/{Blocks.Generated}", dump).Problems));
    }

    string Exported(DumpFolder dump)
    {
        var made = ModOverlay.Collect(dump, Project, LongshotManifest.Toml, "local/test");
        var text = new StringBuilder(string.Join('\n', made.Warnings)).Append('\n');
        foreach (var (path, data) in made.Files.OrderBy(file => file.Path, StringComparer.Ordinal))
            text.Append(path).Append(' ').Append(Convert.ToHexString(SHA256.HashData(data))).Append('\n');
        return text.Append(string.Join(' ', made.Manifest.Permissions)).ToString();
    }

    void Work()
    {
        Put("patches/broken.json", "{");
        Put("src/main.ts", "import log from \"longshot/log\";\nimport \"./door.ts\";\nlog.info(\"hi\");\n");
        Put("src/door.ts", "export {};\n");
        Put("notes/credits.txt", "Made up for a test.\n");
        Put("music/BGM_Field.ogg", "OggS made up");
        Put("romfs/System/Mine.bin", "mine");
        ProjectFlags.Put(Project, new ProjectFlag("My_Flag"));
        Conversations.Put(Project, "Test", "Hi", [new ConversationChange("So long.", new FlagValue("My_Flag", false), [], ConversationThen.Instead)]);
        Blocks.Save(Project, [new BlockRow(new BlockTrigger("flag", "My_Flag"), new ValueCondition("gt", "0"), [], [Blocks.Log("The flag is set.")])]);
    }

    [Fact]
    public void AnExportIsTheSameBeforeAndAfterTheUpdate()
    {
        var dump = Dump();
        Older();
        Work();
        Put(".gdignore");
        string before = Exported(dump);
        Assert.Contains("src/blocks-main.generated.ts", before);
        Assert.Contains("patches/forge-talk", before);

        Assert.True(ModFiles.Show(Project));

        Assert.Equal(before, Exported(dump));
    }

    /// <summary>Godot writes a file beside each it has seen or imported, and those and git's are never the mod's.</summary>
    [Fact]
    public void NoFileOfGodotsOrGitsIsExported()
    {
        var dump = Dump();
        ModOverlay.Create(Project);
        Work();
        Put("pictures/map.png", "picture");
        string before = Exported(dump);
        Assert.Contains("pictures/map.png", before);

        foreach (string folder in new[] { "", "patches/", "data/", "romfs/", "romfs/System/", "textures/", "music/", "src/", "flows/", "characters/", "pictures/" })
            foreach (string file in new[] { ".gdignore", ".gitignore", "map.png.import", "BGM_Field.ogg.IMPORT", "main.ts.uid", "words.csv.en.translation" })
                Put(folder + file, "[remap]");

        Assert.Equal(before, Exported(dump));
    }
}
