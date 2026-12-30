using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

/// <summary>What Forge does and says when files of the mod are renamed, moved or deleted in Godot's FileSystem dock.</summary>
[Trait("Area", "Core")]
public sealed class ModFileChangesTests : IDisposable
{
    readonly TempFolder _root = new("forge-changes");
    readonly DumpFolder _dump;
    string Project => Path.Combine(_root.Path, "project");

    public ModFileChangesTests()
    {
        string dump = SyntheticDump.Write(Path.Combine(_root.Path, "dump"));
        foreach (string file in new[] { "Event/EventFlow/Npc_Mido.110.bfevfl.zs", "Event/EventFlow/Npc_Saria.bfevfl", "Pack/Actor/Npc_Mido.pack.zs", "Pack/Actor/Npc_Saria.pack.zs" })
        {
            string path = Path.Combine(dump, "romfs", file);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, [0]);
        }
        _dump = DumpFolder.Open(dump);
    }

    public void Dispose() => _root.Dispose();

    string Text(string path) => File.ReadAllText(Path.Combine(Project, path));
    bool There(string path) => File.Exists(Path.Combine(Project, path));

    void Put(string path, string text = "")
    {
        string file = Path.Combine(Project, path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, text);
    }

    /// <summary>Moves files as the dock does, then does what follows.</summary>
    ModFileOutcome Move(params (string From, string To)[] files)
    {
        foreach (var (from, to) in files)
        {
            string target = Path.Combine(Project, to);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Move(Path.Combine(Project, from), target);
        }
        return ModFileChanges.Moved(Project, files, _dump);
    }

    ModFileOutcome Delete(params string[] files)
    {
        foreach (string file in files)
            if (file.EndsWith('/')) Directory.Delete(Path.Combine(Project, file), true);
            else File.Delete(Path.Combine(Project, file));
        return ModFileChanges.Deleted(Project, files);
    }

    [Theory]
    [InlineData("mod/flows/Npc_Mido.edit.json", "mod/flows/Npc_Saria.edit.json", null)]
    [InlineData("mod/flows/Npc_Mido.edit.json", "mod/flows/Npc_Maria.edit.json", "no conversation called Npc_Maria")]
    [InlineData("mod/flows/Npc_Mido.edit.json", "mod/flows/npcs/Npc_Mido.edit.json", "only from mod/flows/")]
    [InlineData("mod/flows/Npc_Mido.edit.json", "mod/flows/Npc_Mido.json", "only from mod/flows/")]
    [InlineData("mod/flows/Npc_Mido.edit.json", "elsewhere/Npc_Mido.edit.json", "only from mod/flows/")]
    [InlineData("mod/characters/Npc_Mido.edit.json", "mod/characters/Npc_Saria.edit.json", null)]
    [InlineData("mod/characters/Npc_Mido.edit.json", "mod/characters/Mido.edit.json", "no actor called Mido")]
    [InlineData("mod/characters/Npc_Mido.edit.json", "mod/flows/Npc_Mido.edit.json", "only from mod/characters/")]
    [InlineData("mod/talks/Lost.json", "mod/talks/lost sword.json", "only from mod/talks/")]
    [InlineData("mod/talks/Lost.json", "mod/talks/Found.json", null)]
    [InlineData("mod/shops/Npc_Zz_Shop.json", "mod/shops/Npc_Zz_Store.json", "the shop Npc_Zz_Shop is as in the game now")]
    [InlineData("looks/Npc_Mido.json", "looks/Npc_Saria.json", null)]
    [InlineData("looks/Npc_Mido.json", "looks/Mido.json", "no actor called Mido")]
    [InlineData("looks/Npc_Mido.json", "looks/old/Npc_Mido.json", "only from looks/")]
    [InlineData("mod/flags.json", "mod/my-flags.json", "only from mod/flags.json")]
    [InlineData("mod/texts.json", "mod/notes/texts.json", "only from mod/texts.json")]
    [InlineData("mod/mod.toml", "mod/old.toml", "uses only mod/mod.toml")]
    [InlineData("mod/.scripts.json", "mod/scripts.json", "none are ticked now")]
    [InlineData("prefabs/shed.json", "prefabs/barn.json", null)]
    [InlineData("prefabs/shed.json", "buildings/shed.json", "only the buildings of prefabs/")]
    [InlineData("mod/notes/plan.md", "mod/plan.md", null)]
    [InlineData("scenes/a.tscn", "scenes/b.tscn", null)]
    public void ANameThatNoLongerWorksIsSaidAndCanBePutBack(string from, string to, string? why)
    {
        Put(from, "{}");

        var outcome = Move((from, to));

        if (why is null)
        {
            Assert.Empty(outcome.Problems);
            Assert.Empty(outcome.Back);
            return;
        }
        var (said, files) = Assert.Single(outcome.Problems);
        Assert.Contains(why, said);
        Assert.Equal([to], files);
        Assert.Contains(to, outcome.Said);
        var (back, problems) = ModFileChanges.PutBack(Project, outcome.Back);
        Assert.Equal([to], back);
        Assert.Empty(problems);
        Assert.Equal("{}", Text(from));
        Assert.False(There(to));
    }

    [Fact]
    public void ManyFilesOfOneReasonAreSaidOnce()
    {
        var files = Enumerable.Range(0, 9).Select(i => ($"mod/flows/Npc_{i}.edit.json", $"mod/flows/old/Npc_{i}.edit.json")).ToArray();
        foreach (var (from, _) in files) Put(from);

        var outcome = Move(files);

        Assert.Equal(9, Assert.Single(outcome.Problems).Files.Count);
        Assert.Contains("and 3 more", outcome.Said);
        // One whose place was taken meanwhile stays.
        Put("mod/flows/Npc_4.edit.json", "new");
        var (back, problems) = ModFileChanges.PutBack(Project, outcome.Back);
        Assert.Equal(8, back.Count);
        Assert.Contains("Npc_4.edit.json is there again", Assert.Single(problems));
        Assert.Equal("new", Text("mod/flows/Npc_4.edit.json"));
        Assert.True(There("mod/flows/old/Npc_4.edit.json"));
    }

    [Fact]
    public void ARenamedFileOfAnOwnActorIsSaidAndItsRenamedFolderIsNot()
    {
        Put("actors/Wolf/actor.json");
        Assert.Contains("reads your own actors only from actors/<name>/actor.json", Assert.Single(Move(("actors/Wolf/actor.json", "actors/Wolf/wolf.json")).Problems).Why);
        Assert.Empty(ModFileChanges.PutBack(Project, new Dictionary<string, string> { ["actors/Wolf/wolf.json"] = "actors/Wolf/actor.json" }).Problems);
        Assert.True(There("actors/Wolf/actor.json"));
        Assert.Empty(Move(("actors/Wolf/actor.json", "actors/Fang/actor.json")).Problems);
        // (a name that is no id is asked about with its folder)
        Assert.Empty(Move(("actors/Fang/actor.json", "actors/pale wolf/actor.json")).Problems);
    }

    [Fact]
    public void ImportsFollowARenamedScriptAndTheEntryIsMissed()
    {
        Put("mod/src/main.ts", "import \"./door.ts\";\n");
        Put("mod/src/door.ts");

        var outcome = Move(("mod/src/door.ts", "mod/src/gate.ts"));
        Assert.Empty(outcome.Problems);
        Assert.Contains("src/main.ts", Assert.Single(outcome.Done));
        Assert.Equal("import \"./gate.ts\";\n", Text("mod/src/main.ts"));

        // Into a folder: it runs, and the Forge tab does not list it.
        outcome = Move(("mod/src/gate.ts", "mod/src/parts/gate.ts"));
        Assert.Contains("runs it as before", Assert.Single(outcome.Problems).Why);
        Assert.Equal("import \"./parts/gate.ts\";\n", Text("mod/src/main.ts"));
        ModFileChanges.PutBack(Project, outcome.Back);
        Assert.Equal("import \"./gate.ts\";\n", Text("mod/src/main.ts"));

        outcome = Move(("mod/src/main.ts", "mod/src/start.ts"));
        Assert.Contains("starts your mod's scripts at src/main.ts", Assert.Single(outcome.Problems).Why);
        // Unless the author's own manifest starts it there.
        Put("mod/mod.toml", "id = \"a/b\"\nentry = \"src/start.ts\"\ncontent = \"src/items.ts\"\n");
        Assert.Contains("starts your mod's scripts at src/start.ts", Assert.Single(Move(("mod/src/start.ts", "mod/src/main.ts")).Problems).Why);
        Put("mod/src/items.ts");
        Assert.Contains("content module", Assert.Single(Move(("mod/src/items.ts", "mod/src/things.ts")).Problems).Why);
    }

    [Fact]
    public void AScriptThatIsNoLongerOneIsMissedByThoseThatImportIt()
    {
        Put("mod/src/main.ts", "import { open } from \"./door.ts\";\n");
        Put("mod/src/door.ts", "export const open = 1;\n");

        var outcome = Move(("mod/src/door.ts", "mod/src/door.txt"));

        Assert.Equal(["mod/src/main.ts"], outcome.Problems[0].Files);
        Assert.Contains("stops the whole mod", outcome.Problems[0].Why);
        Assert.Contains("no longer a script", outcome.Problems[1].Why);
        Assert.Equal("import { open } from \"./door.ts\";\n", Text("mod/src/main.ts"));
        Assert.Equal(["mod/src/door.txt"], outcome.Back.Keys);
        ModFileChanges.PutBack(Project, outcome.Back);
        Assert.True(There("mod/src/door.ts"));
    }

    [Fact]
    public void ALooksPicturesAreNotLeftBehindInSilence()
    {
        Put("looks/Npc_Mido.json", "{}");
        Put("looks/Npc_Mido/Body_Alb.png");

        Assert.Contains("still in looks/Npc_Mido/", Assert.Single(Move(("looks/Npc_Mido.json", "looks/Npc_Saria.json")).Problems).Why);
    }

    [Fact]
    public void AScriptForgeMakesIsWrittenAgainAtItsPlace()
    {
        Blocks.Save(Project, [Blocks.NewRow("flag", "My_Flag")]);
        Cutscenes.Save(Project, [Cutscenes.New([])]);
        string blocks = $"mod/src/{Blocks.Generated}", scenes = $"mod/src/{Cutscenes.Generated}", player = $"mod/src/{Cutscenes.GeneratedPlayer}";
        var made = new[] { blocks, scenes, player, "mod/src/main.ts" }.ToDictionary(path => path, Text);

        var outcome = Move((blocks, "mod/src/mine.ts"));
        Assert.Empty(outcome.Problems);
        Assert.Contains("wrote it again", Assert.Single(outcome.Done));
        Assert.Equal(made[blocks], Text(blocks));
        Assert.Equal(made[blocks], Text("mod/src/mine.ts"));

        outcome = Delete(blocks, scenes, player);
        Assert.Empty(outcome.Problems);
        Assert.Equal(2, outcome.Done.Count);
        foreach (var (path, text) in made) Assert.Equal(text, Text(path));

        // With no blocks left nothing needs it: only the import goes.
        Blocks.Save(Project, []);
        outcome = Delete(blocks);
        Assert.False(There(blocks));
        Assert.DoesNotContain(Blocks.Generated, Text("mod/src/main.ts"));
    }

    [Fact]
    public void ADeletedScriptOrFolderIsNoLongerImported()
    {
        Put("mod/src/main.ts", "import \"./door.ts\";\nimport \"./parts/key.ts\";\nimport \"./parts/lock\";\n");
        Put("mod/src/door.ts");
        Put("mod/src/parts/key.ts");
        Put("mod/src/parts/lock.ts");
        Put("mod/src/user.ts", "import { key } from \"./parts/key.ts\";\n");

        var outcome = Delete("mod/src/door.ts", "mod/src/parts/");
        Assert.Equal("", Text("mod/src/main.ts"));
        Assert.Contains("src/main.ts no longer imports", Assert.Single(outcome.Done));
        Assert.Equal(["mod/src/user.ts"], Assert.Single(outcome.Problems).Files);

        outcome = Delete("mod/src/main.ts");
        Assert.Contains("none of them run", Assert.Single(outcome.Problems).Why);
        Assert.Empty(Delete("mod/src/user.ts").Problems);
    }
}
