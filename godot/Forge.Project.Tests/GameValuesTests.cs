using System.Text.RegularExpressions;
using Xunit;

namespace OcarinaForge.Project.Tests;

/// <summary>The one set of names for the game's values (<c>{actor:name}</c>), which screens, rules and cutscenes share.</summary>
[Trait("Area", "Blocks")]
public sealed partial class GameValuesTests : IDisposable
{
    readonly TempFolder _root = new("forge-values");
    string Project => _root.Path;

    public void Dispose() => _root.Dispose();

    [GeneratedRegex(@"^[a-z]+(:[a-zA-Z]+){1,2}$")]
    private static partial Regex Shape();

    static BlockRow When(string kind, string arg, params BlockAction[] then) => Blocks.NewRow(kind, arg, null) with { Then = [.. then] };
    static BlockAction Say(string text) => Blocks.Log(text);
    static string Said(BlockRow row) => string.Join('\n', Blocks.ProblemsOf(row));

    /// <summary>One list, and each place that reads values reads that one.</summary>
    [Fact]
    public void ScreensRulesAndCutscenesHaveTheSameNames()
    {
        var names = GameValues.All.Select(value => value.Name).ToList();
        Assert.Equal(names, names.Distinct());
        Assert.Equal(names, BlockValues.Holes);
        Assert.Equal(names, ScreenValues.In(ScreenValues.Has.None).Select(value => value.Name));
        Assert.Subset(names.ToHashSet(), CutLive.Numbers.Select(number => number.Name).ToHashSet());
        // What a condition asks of a value that needs no name beside it goes by the value's name.
        Assert.Subset(names.ToHashSet(), Blocks.Subjects.Where(subject => subject.Arg.Length == 0 && subject.Id.Contains(':')).Select(subject => subject.Id).ToHashSet());
        Assert.All(ScreenValues.In(ScreenValues.Has.All), value =>
        {
            Assert.Matches(Shape(), value.Name);
            Assert.NotEmpty(value.Words);
            foreach (string? other in new[] { value.Most, value.Of }) Assert.True(other is null || ScreenValues.Find(other) is not null, $"{value.Name}: {other}");
            Assert.Equal(value.Shows is not null, value.Name.EndsWith(":name", StringComparison.Ordinal));
        });
        // Each can be read by the code of a rule.
        Assert.All(names, name => Assert.Empty(Blocks.ProblemsOf(When("saved", "", Say($"{{{name}}}")))));
    }

    /// <summary>A name without its thing is none: a new condition cannot be made with one, and a node that waits for one is told how a flag is written.</summary>
    [Fact]
    public void ANameWithoutItsThingIsNone()
    {
        Assert.Throws<ArgumentException>(() => Blocks.NewTest("map"));
        string Follows(string value) => Assert.Single(OwnScreens.Problems(new OwnScreen("res://ui/Purse.tscn", OwnScreens.Hud, new ScreenNode { Name = "Purse", Class = "Label", While = value })));
        Assert.EndsWith("knows. A flag is written flag:Snow_Seen.", Follows("Snow_Seen"));
        Assert.EndsWith("knows.", Follows("link:nothing"));
    }

    /// <summary>What a trigger brings has the same form, and no condition of one trigger is one of every rule.</summary>
    [Fact]
    public void WhatATriggerBringsIsNamedTheSameWay()
    {
        var anywhere = Blocks.Subjects.Select(subject => subject.Id).ToHashSet();
        foreach (var (kind, field) in BlockEvents.All.SelectMany(item => item.Fields.Select(field => (item.Kind, field))))
        {
            Assert.Matches(Shape(), field.Name);
            Assert.NotEqual(field.Name, Blocks.FieldWords(kind, field));
            Assert.False(field.Testable && anywhere.Contains(field.Name), $"{kind}: {field.Name} is a condition of any rule too");
            if (field.Shows is not null) Assert.EndsWith(":name", field.Name);
        }
        Assert.All(BlockEvents.All, item => Assert.Equal(item.Fields.Length, item.Fields.Select(field => field.Name).Distinct().Count()));
        // An actor has a name and a file wherever one is told of, and what one was hit for its health.
        Assert.All(new[] { "actor", "died", "hit", "actor-blocks", "animation", "lifted", "thrown" }.Where(kind => BlockEvents.Of(kind) is not null),
            kind => Assert.Subset(BlockEvents.For(kind).Fields.Select(field => field.Name).ToHashSet(), new HashSet<string> { "actor:name", "actor:file" }));
    }

    /// <summary>The names from before are gone: a rule says so with the ones there are, and a screen shows them as they are written.</summary>
    [Theory]
    [InlineData("hearts")]
    [InlineData("rupees")]
    [InlineData("map")]
    [InlineData("timeOfDay")]
    [InlineData("item:Item_Bomb")]
    [InlineData("total:Item_Bomb")]
    [InlineData("actorHearts")]
    [InlineData("taken")]
    [InlineData("link:nothing")]
    public void ANameThatIsNoneIsSaid(string name)
    {
        Assert.Contains($"{{{name}}} is not known here: use one of the game's values from the list, such as {{link:hearts}}", Said(When("saved", "", Say($"x{{{name}}}"))));
        Assert.Equal([name], ScreenValues.UnknownIn($"x{{{name}}}", ScreenValues.Has.All));
        Assert.False(ScreenValues.Counts(name));
        Assert.Contains("choose what to test", Said(When("saved", "", Say("x")) with { And = [new(name, "", "ge", "1")] }));
    }

    [Fact]
    public void AFlagAndAnItemAreNamedInTheValue()
    {
        Assert.Equal(("PlayerStatus.Life", null, null), (GameValues.FlagOf("flag:PlayerStatus.Life"), GameValues.FlagOf("flag:value"), GameValues.FlagOf("Seen")));
        Assert.Equal(("Item_Bomb", "total"), GameValues.ItemOf("item:Item_Bomb:total"));
        Assert.Null(GameValues.ItemOf("item:Item_Bomb:colour"));
        Assert.Null(GameValues.ItemOf("item:count"));
        Assert.Equal((true, false, "item:Item_Bomb:total"), (GameValues.Find("item:Item_Bomb:count")!.Number, GameValues.Find("item:Item_Bomb:name")!.Number, GameValues.Find("item:Item_Bomb:count")!.Most));
        Assert.Equal(["link:rupees", "amount", "flag:A.b"], GameValues.NamesIn("{link:rupees} {amount} {flag:A.b} {link:rupees} {a b} { } {a:b:c:d}"));
        // In a rule: what the game shows of an item, and a flag that is not the trigger's.
        string code = Blocks.Compile([When("flag", "Seen", Say("{item:Item_Bomb:count} of {item:Item_Bomb:total} {item:Item_Bomb:name}, {flag:Other} after {flag:value}"))]).Whole();
        foreach (string part in new[] { "held(\"Item_Bomb\")", "mostOf(\"Item_Bomb\")", "nameOf(\"item\", \"Item_Bomb\")", "read(\"Other\")", "e.value", "withNames([" }) Assert.Contains(part, code);
    }

    /// <summary>Only a mod that shows a name asks for the right to read them, and a rule without one is as short as before.</summary>
    [Fact]
    public void OnlyWhatShowsANameReadsThem()
    {
        string plain = Blocks.Compile([When("actor", "Enemy_Bubble", Say("{actor:file} {actor:health}"))]).Whole();
        Assert.DoesNotContain("longshot/content", plain);
        Assert.DoesNotContain("withNames", plain);
        Assert.Equal(["actors.read"], ModScripts.Detect(plain).Order());
        string named = Blocks.Compile([When("actor", "Enemy_Bubble", Say("{actor:name}"))]).Whole();
        Assert.Contains(GameValues.NamesImport, named);
        Assert.Equal(["actors.read", "content.read"], ModScripts.Detect(named).Order());
        // (adding to the game's content asks for more than reading it)
        Assert.Equal(["content.add"], ModScripts.Detect("import { items } from \"longshot/content\";\nitems.define({});\n"));
        Assert.Equal(["content.add", "content.read"], ModScripts.Detect("import { items, read } from \"longshot/content\";\nread.text(\"a\", \"b\");\n").Order());
    }

    [Fact]
    public void AnOwnItemsNewNameIsFollowedInAText()
    {
        OwnItems.Set(Project, "MoonDisc", OwnItems.From, "Item_Boomerang");
        OwnItems.Set(Project, "MoonDiscs", OwnItems.From, "Item_Boomerang");
        Blocks.Save(Project, [When("saved", "", Say("{item:MoonDisc:count} {item:MoonDisc:name} of {item:MoonDiscs:count}, MoonDisc"), new BlockAction("message", "{item:MoonDisc:name}", Number: "2"))]);
        Assert.True(Blocks.NamesOwn(Project, "MoonDisc"));
        Assert.Contains("nameOf(\"item\", own(\"MoonDisc\"))", File.ReadAllText(Blocks.GeneratedPath(Project)));
        OwnItems.Set(Project, "SunDisc", OwnItems.From, "Item_Boomerang");
        Assert.NotNull(Blocks.RenameOwn(Project, "MoonDisc", "SunDisc"));
        Assert.Equal(["{item:SunDisc:count} {item:SunDisc:name} of {item:MoonDiscs:count}, MoonDisc", "{item:SunDisc:name}"], Blocks.Read(Project).Rows[0].Then.Select(action => action.Text));
        Assert.False(Blocks.NamesOwn(Project, "MoonDisc"));
    }

    /// <summary>The names the game shows, in Longshot's fake game: it gives them a moment later, so a rule waits and a screen is drawn again.</summary>
    [LongshotFact]
    public void NamesAreShownInLongshotsFakeGame()
    {
        ScreenNode Text(string name, string text, float top) => new() { Name = name, Class = "Label", Offsets = [10, top, 200, top + 23], Size = [190, 23], Needs = [50, 23], Text = new(text, 16, 23, "#ffffff") };
        void Put(string name, string kind, string? over, params ScreenNode[] nodes)
        {
            Directory.CreateDirectory(Path.Combine(Project, OwnScreens.Folder));
            File.WriteAllText(Path.Combine(Project, OwnScreens.Folder, name + ".tscn"), "[gd_scene format=3]\n");
            OwnScreens.Put(Project, OwnScreens.SceneOf(name), new(OwnScreens.SceneOf(name), kind, new ScreenNode { Name = name, Anchors = [0, 0, 1, 1], Size = [1280, 720], Children = [.. nodes] }, Over: over));
        }
        Put("Where", OwnScreens.Hud, null, Text("Map", "at {map:name} ({map:file})", 10), Text("Item", "a {item:Item_Bomb:name}", 40), Text("Shield", "with {link:shield:name}", 70));
        Put("Tag", OwnScreens.Label, "Enemy_Bubble", Text("Name", "{actor:name} {actor:health} of {actor:maxHealth}", 0));
        Blocks.Save(Project,
        [
            When("hit", "Enemy_Bubble", Say("hit {actor:name}: {actor:health} left of {actor:maxHealth}, by {hit:source:name}"), Say("after it")),
            When("item", "", Say("got {item:got} {item:name}")),
            When("flag", "Say", Say("{map:name} {item:Item_Bomb:name} {link:shield:name} {link:sword:name} {time:clock} {link:health}/{link:maxHealth}")),
            When("flag", "Say", new BlockAction("message", "Welcome to {map:name}", Number: "2")),
        ]);
        ModScripts.AddNeeded(Project);
        Assert.Contains("content.read", ModScripts.Permissions(Project));
        var check = ScriptCheck.Run(LongshotFactAttribute.Program(), Project, "local/test");
        Assert.True(check.Ran && check.Problems.Count == 0, string.Join('\n', check.Problems.Select(item => $"{item.File}:{item.Line} {item.Text}")));
        FakeGame.Run(LongshotFactAttribute.Program(), Project, """
            const since = async (game, doing) => { const from = game.logs.length; await doing(); await game.frames(30); return game.logs.slice(from).map((line) => line.text).join("; "); };
            export default {
              "names": { fake: true, run: async (game, assert) => {
                game.contentData({
                  language: "en-US", tables: { ActorInfo: [{ __RowId: "Enemy_Bubble" }] },
                  texts: { USen: { "ActorMsg/Enemy.msbt": { Enemy_Bubble_Name: "Bubble" }, "LocationMsg/Location.msbt": { TestField: "Test Field" }, "ActorMsg/PouchContent.msbt": { Item_Bomb_Name: "Bomb", Weapon_Shield_Hylian_Name: "Hylian Shield" } } },
                  items: { Item_Bomb: {}, Weapon_Shield_Hylian: {} },
                });
                game.setFlag("Say", 0);
                game.enterMap("TestField_Child").setPlayer({ position: { x: 0, y: 0, z: 0 }, life: 10, maxLife: 12 });
                game.setEquipment("shield", "Weapon_Shield_Hylian").setState({ timeOfDay: 13.51 });
                game.setActor("bubble", { file: "Enemy_Bubble", type: "Enemy_Bubble", position: { x: 3, y: 0, z: 0 }, life: 8, maxLife: 8 });
                await game.frames(30);
                const shown = game.ui.text();
                for (const words of ["at Test Field (TestField_Child)", "a Bomb", "with Hylian Shield", "Bubble 8 of 8"]) assert.ok(shown.includes(words), `${words}: ${shown}`);
                assert.equal(await since(game, () => game.damage({ target: "bubble", hit: 2, sourceKind: "player", source: "Player", owner: "Player" })), "hit Bubble: 6 left of 8, by Link; after it");
                assert.equal(await since(game, () => game.setFlag("Say", 1)), "Test Field Bomb Hylian Shield none 13:30 10/12");
                assert.ok(game.ui.text().includes("Welcome to Test Field"), game.ui.text());
                assert.equal(game.faults.length, 0, JSON.stringify(game.faults));
              } },
            };
            """);
    }
}
