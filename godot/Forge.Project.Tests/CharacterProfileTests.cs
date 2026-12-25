using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

[Trait("Area", "Actors")]
public sealed class CharacterProfileTests : IDisposable
{
    const string Npc = "Npc_Test_Child", Enemy = "Enemy_Test", Tree = "Obj_Tree";
    const string Kokiri = "Banc/KokiriForest/KokiriForest_Child_Static.bcett.byml";
    const string Castle = "Banc/HyruleCastle/HyruleCastle_Static.bcett.byml";

    readonly string _root = Path.Combine(Path.GetTempPath(), "forge-character-" + Guid.NewGuid().ToString("N"));
    readonly string _project, _dump;

    public CharacterProfileTests()
    {
        _project = Path.Combine(_root, "project");
        Directory.CreateDirectory(_project);
        _dump = SyntheticDump.Write(Path.Combine(_root, "dump"));
        // The Kokiri map places the person twice and a tree; its dynamic file adds an enemy. The castle places the person.
        Game(Kokiri, Placements(Npc, Npc, Tree));
        Game(Kokiri.Replace("_Static", "_Dynamic"), Placements(Enemy));
        Game(Castle, Placements(Npc));
        Game($"Model/{Npc}.{Npc}.bfres", SyntheticDump.TreeBytes());
        Game($"Event/EventFlow/{Npc}.bfevfl", SyntheticEventFlow.Write(new EventFile(Npc, [Chart()], [])));
        Game("Mals/USen.Product.110.sarc", SarcArchive.Pack(new Dictionary<string, byte[]>
        {
            ["Talk/Test.msbt"] = SyntheticMsbt.Write([("Hello", "Game words"u8.ToArray()), ("Bye", "Farewell"u8.ToArray())]),
        }));
        Directory.CreateDirectory(ModScripts.Path(_project));
        File.WriteAllText(Path.Combine(ModScripts.Path(_project), "main.ts"),
            $"import \"./extra.ts\";\nactors.on(\"{Npc}\", () => 1);\nconst other = \"{Npc}_Other\";\n");
        File.WriteAllText(Path.Combine(ModScripts.Path(_project), "extra.ts"), $"// {Npc}\n");
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    void Game(string path, byte[] data)
    {
        string file = Path.Combine(_dump, "romfs", path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllBytes(file, data);
    }

    static byte[] Placements(params string[] actors) => BymlWriter.Dump(new Dictionary<string, object?>
    {
        ["Actors"] = actors.Select((gyaml, at) => (object?)new Dictionary<string, object?>
        {
            ["Gyaml"] = gyaml, ["Hash"] = new BymlU64((ulong)(0xa0 + at)), ["Translate"] = new List<object?> { 1f, 0f, 0f },
        }).ToList(),
    });

    static Flowchart Chart()
    {
        var talker = new FlowActor("Npc_EventStarter", "", "", ["EventTalk"], ["EventQueryTalkChoice2"], []);
        FlowEvent[] events =
        [
            Talk("Ask", 1, "Hello"),
            new SwitchEvent("Pick", 0, "EventQueryTalkChoice2", [], [new(0, 2), new(1, 3)]),
            Talk("Yes", 4, "Hello"),
            Talk("No", 4, "Hello"),
            Talk("Bye", -1, "Bye"),
        ];
        return new Flowchart(Npc, [talker], events, [new("Talk", 0, [])]);

        static ActionEvent Talk(string name, int next, string label) => new(name, next, 0, "EventTalk",
            [new("ChoiceNumber", 0), new("MessageId", "Talk/Test:" + label)]);
    }

    [Fact]
    public void ListsThePeopleEnemiesAndAnimalsMapsPlace()
    {
        var index = CharacterIndex.Read(DumpFolder.Open(_dump));
        // A tree is an object, so it is not a character; the enemy is placed by the map's other file.
        Assert.Equal([Enemy, Npc], index.Characters);
        Assert.True(CharacterIndex.IsCharacter("Animal_Cow"));
        Assert.False(CharacterIndex.IsCharacter("Obj_Tree"));
        // (a thing of the world is a prop only when its row names a model: this dump has no rows)
        Assert.True(CharacterIndex.IsProp("Obj_Tree"));
        Assert.False(CharacterIndex.IsProp("Land_House"));
        Assert.Empty(index.Props);
        Assert.Contains(index.MapsOf(Enemy), map => map.Banc == Kokiri && map.Count == 1);
        var maps = index.MapsOf(Npc);
        Assert.Equal(2, maps.Count);
        Assert.Equal(2, maps.Single(map => map.Banc == Kokiri).Count);
        Assert.Equal("child", maps.Single(map => map.Banc == Kokiri).Age);
        Assert.Equal(1, maps.Single(map => map.Banc == Castle).Count);
        Assert.Empty(index.MapsOf("Npc_Nobody"));
    }

    [Fact]
    public void GathersAnimationsDialogScriptsAndMapsOfACharacter()
    {
        var dump = DumpFolder.Open(_dump);
        var index = CharacterIndex.Read(dump);
        var profile = CharacterProfiles.Read(dump, _project, Npc, index);

        Assert.Equal(("npc", true), (profile.Category, profile.ModelFound));
        Assert.Equal(2, profile.Maps.Count);

        // The flow of the character's name, read from its Talk entry: each line in reading order (a branch to its end first), with the game's text.
        var talk = Assert.Single(profile.Conversations);
        Assert.Equal((Npc, false), (talk.Talk.Flow, talk.Changed));
        Assert.Equal(4, talk.LineCount);
        Assert.Equal(["Ask", "Yes", "Bye", "No"], talk.Lines.Select(line => line.Step));
        Assert.Equal(["Game words", "Game words", "Farewell", "Game words"], talk.Lines.Select(line => line.Text));

        // A script names the character as a whole word only: the line with a longer name does not count.
        Assert.Equal([("main.ts", 2), ("extra.ts", 1)], profile.Scripts.Select(item => (item.File, item.Line))
            .OrderBy(item => item.File == "main.ts" ? 0 : 1).ToArray());
        Assert.DoesNotContain(profile.Scripts, item => item.Text.Contains("_Other"));
    }

    [Fact]
    public void SaysWhichConversationsTheProjectChanges()
    {
        Conversations.Put(_project, Npc, "Ask", [new ConversationChange("Hello again")]);
        var dump = DumpFolder.Open(_dump);
        var profile = CharacterProfiles.Read(dump, _project, Npc, CharacterIndex.Read(dump));
        Assert.True(Assert.Single(profile.Conversations).Changed);
    }

    [Fact]
    public void AMapWithNoModelOrConversationStillGivesAProfile()
    {
        var dump = DumpFolder.Open(_dump);
        var profile = CharacterProfiles.Read(dump, _project, Enemy, CharacterIndex.Read(dump));
        Assert.False(profile.ModelFound);
        Assert.Empty(profile.Clips);
        Assert.Empty(profile.Conversations);
        Assert.Empty(profile.Scripts);
        Assert.Equal(RailWalking.NoSchedule, profile.Walking);
        Assert.Equal(Kokiri, Assert.Single(profile.Maps).Banc);
    }

    [Fact]
    public void FindsNoScriptsInAProjectWithoutAMod()
    {
        Assert.Empty(CharacterProfiles.Mentions(Path.Combine(_root, "empty"), [Npc]));
    }

    [Fact]
    public void StopsListingScriptLinesAtTheLimit()
    {
        File.WriteAllLines(Path.Combine(ModScripts.Path(_project), "many.ts"),
            Enumerable.Repeat($"const a = \"{Npc}\";", CharacterProfiles.MostMentions + 20));
        var found = CharacterProfiles.Mentions(_project, [Npc]);
        Assert.Equal(CharacterProfiles.MostMentions, found.Count);
    }
}
