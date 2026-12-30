using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

/// <summary>The mod's own screens in blocks: showing and hiding one, whether one is there, and its buttons; and what follows a screen, an item or an actor that gets another name.</summary>
[Trait("Area", "Blocks")]
public sealed class ScreenBlocksTests : IDisposable
{
    readonly TempFolder _root = new("forge-screen-blocks");
    string Project => _root.Path;

    public void Dispose() => _root.Dispose();

    static BlockRow When(string kind, string arg, params BlockAction[] then) => Blocks.NewRow(kind, arg, null) with { Then = [.. then] };
    static BlockAction Say(string text) => Blocks.Log(text);
    static BlockAction Show(string screen, string seconds = "") => new("screen", Name: screen, Number: seconds);
    static BlockAction Hide(string screen) => new("screen", Name: screen, Op: "hide");
    static BlockCondition Shown(string screen, bool shown = true) => new("screen", screen, shown ? "true" : "false");
    static BlockCondition Button(string name) => new("button:name", "", "eq", name);

    static ScreenNode Text(string name, string text) => new() { Name = name, Class = "Label", Size = [50, 23], Needs = [50, 23], Text = new(text, 16, 23, "#ffffff") };
    static ScreenNode Choice(string name, bool closes) => new() { Name = name, Class = "Button", Size = [200, 40], Needs = [60, 31], Text = new(name, 16, 23, "#e0e0e0", 1, 1), Closes = closes };

    void Screen(string name, string kind, params ScreenNode[] children)
    {
        Directory.CreateDirectory(Path.Combine(Project, OwnScreens.Folder));
        File.WriteAllText(Path.Combine(Project, OwnScreens.Folder, name + ".tscn"), "[gd_scene format=3]\n");
        OwnScreens.Put(Project, OwnScreens.SceneOf(name), new(OwnScreens.SceneOf(name), kind, new ScreenNode { Name = name, Anchors = [0, 0, 1, 1], Size = [1280, 720], Children = [new ScreenNode
        {
            Name = "All", Class = "VBoxContainer", Offsets = [10, 10, 300, 200], Size = [290, 190], Needs = [200, 90], Gaps = [4, 4], Children = [.. children],
        }] }));
    }

    void Screens()
    {
        Screen("Ask", OwnScreens.Window, Text("Question", "Fight?"), Choice("Yes", true), Choice("Wait", false));
        Screen("Purse", OwnScreens.Hud, Text("Count", "{link:rupees}"));
        Screen("Notes", OwnScreens.Page, Text("Line", "Notes of mine"), Choice("Read", false));
    }

    [Fact]
    public void TheySayWhatTheyDoAndWhatIsMissing()
    {
        string Words(BlockRow row) { Assert.Empty(Blocks.ProblemsOf(row)); return Blocks.Describe(row); }
        string Only(BlockRow row) => Assert.Single(Blocks.ProblemsOf(row));
        Assert.Equal("When a button of Ask is pressed, if which button is Yes, hide the screen Purse", Words(When("screen-button", "Ask", Hide("Purse")) with { And = [Button("Yes")] }));
        Assert.Equal("When a button of a screen is pressed, if the screen Ask is not shown, show the screen My clock for 3 seconds",
            Words(When("screen-button", "", Show("My clock", "3")) with { And = [Shown("Ask", false)] }));
        Assert.Equal("When a save has loaded, if the screen Ask is shown, show the screen Purse", Words(When("loaded", "", Show("Purse")) with { And = [Shown("Ask")] }));
        Assert.Equal("{button:name} of {screen:name}", Blocks.NewRow("screen-button", "", null).Then[0].Text);
        Assert.All(new[] { When("screen-button", "", Say("x")), When("saved", "", Show("Ask")), When("saved", "", Say("x")) with { And = [Shown("Ask")] } },
            row => Assert.Equal(RowBadge.Preview, Blocks.BadgeOf(row)));
        Assert.Contains("Name the screen", Only(When("saved", "", Show(""))));
        Assert.Contains("starts with a letter", Only(When("saved", "", Hide("9 lives"))));
        Assert.Contains("(or leave it empty for any screen)", Only(When("screen-button", "ask?", Say("x"))));
        Assert.Contains("name the screen", Only(When("saved", "", Say("x")) with { And = [Shown("")] }));
        Assert.Contains("the seconds", Only(When("saved", "", Show("Ask", "0"))), StringComparison.OrdinalIgnoreCase);
        Assert.Contains("the seconds", Only(When("saved", "", Show("Ask", "soon"))), StringComparison.OrdinalIgnoreCase);
        // (what a hidden one was to stay is kept in the file and does nothing)
        Assert.Empty(Blocks.ProblemsOf(When("saved", "", Hide("Ask") with { Number = "soon" })));
        Assert.Contains("comes with another trigger", Only(When("saved", "", Say("x")) with { And = [Button("Yes")] }));
    }

    [Fact]
    public void TheCodeCallsTheScreensScriptAndTheScriptIsThere()
    {
        Blocks.Save(Project, [When("screen-button", "Ask", Show("Purse", "2.5"), Hide("Purse")) with { And = [Button("Yes"), Shown("Purse", false)] }]);
        string code = File.ReadAllText(Blocks.GeneratedPath(Project));
        Assert.Contains("""
            screens.pressed.on((e) => {
              if (e.screen === "Ask" && e.button === "Yes" && !screens.isShown("Purse")) {
                screens.show("Purse", 2.5);
                screens.hide("Purse");
              }
            });
            """.ReplaceLineEndings("\n"), code);
        Assert.Contains($"import {{ screens }} from \"./{OwnScreens.Generated}\";", code);
        // (a script that is not there stops the whole mod, so it is made before the first screen is)
        Assert.True(File.Exists(Path.Combine(ModScripts.Path(Project), OwnScreens.Generated)));
        Assert.DoesNotContain("screens", Blocks.Compile([When("saved", "", Say("x"))]).Whole());
    }

    [Fact]
    public void AFunctionIsGivenAScreenOrSeveral()
    {
        var one = Blocks.NewFunction("tell") with { Inputs = [new BlockInput("which", "Ask")], Then = [Show("{which}")] };
        var all = Blocks.InputAs(Blocks.NewFunction("clear") with { Inputs = [new BlockInput("amount", "1")], Then = [Say("x")] }, 0, "screen", []);
        // (the list's own name, which is not the script's name for them all)
        Assert.Equal(("screens", "screen"), (all.AllInputs[0].Name, all.AllInputs[0].List));
        all = all with { Then = [Hide("{screens}")], And = [Shown("{screens}")] };
        var press = When("screen-button", "", new("run", Name: "tell", Inputs: new() { ["which"] = "{screen:name}" }), new("run", Name: "clear", Inputs: new() { ["screens"] = "Ask, Purse" }));
        var code = Blocks.Compile([one, all, press]);
        Assert.All(code.Problems, Assert.Empty);
        string text = code.Whole();
        Assert.Contains("screens.show(which);", text);
        Assert.Contains("tell(e.screen);", text);
        Assert.Contains("clear([\"Ask\", \"Purse\"]);", text);
        Assert.Matches(@"for \(const (\w+) of myScreens\) screens\.hide\(\1\);", text);
        Assert.Matches(@"myScreens\.every\(\((\w+)\) => screens\.isShown\(\1\)\)", text);
        Assert.Contains("is not a screen", Assert.Single(Blocks.AllProblems([one, When("map", "", new BlockAction("run", Name: "tell", Inputs: new() { ["which"] = "{map:file}" }))], [])[1]));
    }

    [Fact]
    public void WhatAScreenCannotDoIsSaidWithTheRule()
    {
        Screens();
        List<string> Notes(BlockRow row, params BlockRow[] others) => Blocks.ScreenNotes(row, [row, .. others], () => OwnScreens.ByName(Project));
        string Note(BlockRow row, params BlockRow[] others) => Assert.Single(Notes(row, others));
        Assert.Contains("no screen called Shop, so nothing is shown", Note(When("saved", "", Show("Shop"))));
        Assert.Contains("no screen called Shop, so nothing is hidden", Note(When("saved", "", Hide("Shop"))));
        Assert.Contains("no screen called Shop, so it is never shown", Note(When("saved", "", Say("x")) with { And = [Shown("Shop")] }));
        Assert.Contains("no screen called Shop, so this rule never runs", Note(When("screen-button", "Shop", Say("x"))));
        Assert.Contains("a page of the + menu", Note(When("saved", "", Show("Notes"))));
        Assert.Contains("a page of the + menu", Note(When("saved", "", Say("x")) with { And = [Shown("Notes")] }));
        Assert.Contains("no window and no page", Note(When("screen-button", "Purse", Say("x"))));
        Assert.Contains("the screen Ask has no button called Read", Note(When("screen-button", "Ask", Say("x")) with { And = [Button("Read")] }));
        Assert.Contains("no screen of this mod has a button called No", Note(When("screen-button", "", Say("x")) with { And = [Button("No")] }));
        Assert.Empty(Notes(When("screen-button", "Ask", Show("Purse"), Hide("Ask")) with { And = [Button("Wait"), Shown("Purse", false)] }));
        Assert.Empty(Notes(When("screen-button", "", Say("x")) with { And = [Button("Read")] }));
        Assert.Empty(Notes(When("screen-button", "Notes", Say("x"))));
        // The name a function is given is checked with the rule that gives it.
        var function = Blocks.NewFunction("tell") with { Inputs = [new BlockInput("which", "")], Then = [Show("{which}")] };
        Assert.Empty(Notes(function));
        Assert.Contains("no screen called Shop", Note(When("saved", "", new BlockAction("run", Name: "tell", Inputs: new() { ["which"] = "Shop" })), function));
        // They are said when the blocks are saved too, a damage rule's as well, and the rule is made all the same.
        var sync = Blocks.Save(Project, [When("saved", "", Show("Shop"))], [Blocks.NewRule() with { Then = [Show("Notes")] }]);
        Assert.Equal(2, sync.Code.Warnings.Count);
        Assert.Contains("screens.show(\"Shop\")", sync.Code.Text);
        // A list that cannot be read says so itself.
        File.WriteAllText(OwnScreens.Path(Project), "{");
        Assert.Empty(Notes(When("saved", "", Show("Shop"))));
    }

    [Fact]
    public void ARenamedSceneGivesItsScreenAnotherNameEverywhere()
    {
        Screens();
        var function = Blocks.NewFunction("tell") with { Inputs = [new BlockInput("which", "Ask"), new BlockInput("many", "Purse, Ask", "screen"), new BlockInput("other", "Ask")], Then = [Show("{which}"), Hide("{many}"), Say("{other}")] };
        Blocks.Save(Project,
        [
            function,
            When("screen-button", "Ask", Show("Ask"), new("cutscene", Name: "Ask"), new("run", Name: "tell", Inputs: new() { ["which"] = "Ask", ["many"] = "Ask, Purse", ["other"] = "Ask" })) with
            {
                And = [BlockCondition.Of("any", Shown("Ask"), new("screen:name", "", "ne", "Ask"), Button("Ask"))],
            },
        ], [Blocks.NewRule() with { Then = [Hide("Ask")] }]);

        void Move(string from, string to) => File.Move(Path.Combine(Project, OwnScreens.Folder, from + ".tscn"), Path.Combine(Project, OwnScreens.Folder, to + ".tscn"));
        Move("Ask", "Duel");
        Assert.Contains("say the screen's new name", Assert.Single(OwnScreens.Moved(Project, [(OwnScreens.SceneOf("Ask"), OwnScreens.SceneOf("Duel"))], out bool wrong)));
        Assert.False(wrong);
        Assert.Equal(["Duel", "Notes", "Purse"], OwnScreens.Read(Project).Select(screen => screen.Name));
        Assert.Contains("\"Duel\"", File.ReadAllText(Path.Combine(ModScripts.Path(Project), OwnScreens.Generated)));
        var kept = Blocks.Read(Project);
        Assert.Equal(["Duel", "Purse, Duel", "Ask"], kept.Rows[0].AllInputs.Select(input => input.Value));
        Assert.Equal("Duel", kept.Rows[1].When.Arg);
        Assert.Equal(["Duel", "Duel", "Ask"], Blocks.Tests(kept.Rows[1].And).Select(test => test.Subject == "screen" ? test.Arg : test.Value));
        Assert.Equal(["Duel", "Ask", "tell"], kept.Rows[1].Then.Select(action => action.Name));
        Assert.Equal(("Duel", "Duel, Purse", "Ask"), (kept.Rows[1].Then[2].Inputs!["which"], kept.Rows[1].Then[2].Inputs!["many"], kept.Rows[1].Then[2].Inputs!["other"]));
        Assert.Equal("Duel", kept.AllRules[0].AllThen[0].Name);

        // A name no screen can have, and a scene that is no longer one's file, are said; nothing of the blocks changes.
        Move("Purse", "9");
        Assert.Contains("is no screen of your mod", Assert.Single(OwnScreens.Moved(Project, [(OwnScreens.SceneOf("Purse"), "res://ui/9.tscn")], out wrong)));
        Assert.True(wrong);
        Assert.Equal(["Duel", "Notes"], OwnScreens.Read(Project).Select(screen => screen.Name));
        // One that is deleted is said while a rule names it, and one whose file is still there is not deleted.
        Assert.Empty(OwnScreens.Deleted(Project, [OwnScreens.SceneOf("Duel")]));
        Directory.Delete(Path.Combine(Project, OwnScreens.Folder), true);
        Assert.Contains("still names the screen Duel", Assert.Single(OwnScreens.Deleted(Project, [$"res://{OwnScreens.Folder}/"])));
        Assert.Empty(OwnScreens.Read(Project));
    }

    [Fact]
    public void WhatAScreenShowsFollowsAnItemAndAnActorOfTheProjects()
    {
        string scene = Path.Combine(Project, OwnScreens.Folder, "Purse.tscn"), label = Path.Combine(Project, OwnScreens.Folder, "Tag.tscn");
        Screens();
        Screen("Tag", OwnScreens.Label, Text("Name", "The pale one"));
        File.WriteAllText(scene, "[node name=\"Count\" type=\"Label\"]\ntext = \"{item:MoonDisc:count} of {item:MoonDiscs:count}\"\nmetadata/_screen_while = \"item:MoonDisc:count\"\n");
        File.WriteAllText(label, "[node name=\"Tag\" type=\"Control\"]\nmetadata/_screen_over = \":PaleWolf\"\n");
        var purse = OwnScreens.Read(Project).Single(screen => screen.Name == "Purse");
        OwnScreens.Put(Project, purse.Scene, purse with { Root = Text("Count", "{item:MoonDisc:count} of {item:MoonDiscs:count}") with { While = "item:MoonDisc:count" } });
        var tag = OwnScreens.Read(Project).Single(screen => screen.Name == "Tag");
        OwnScreens.Put(Project, tag.Scene, tag with { Over = ":PaleWolf" });

        // What the project has not got is said.
        Assert.Contains("no actor of its own", Assert.Single(OwnScreens.Missing(Project, OwnScreens.Read(Project).Single(screen => screen.Name == "Tag"))));
        Assert.Equal(2, OwnScreens.Missing(Project, OwnScreens.Read(Project).Single(screen => screen.Name == "Purse")).Count);
        Assert.Empty(OwnScreens.Missing(Project, purse with { Root = Text("Count", "{item:Item_Bomb:count} {item:NormalArrow:count} {link:rupees}") }));

        Assert.Contains("ui/Purse.tscn", OwnItemUsers.TextScenes(Project, "MoonDisc"));
        // (as a renamed folder of an item does; the scene goes along with the list)
        var (changed, problems) = OwnItemUsers.Follow(Project, "MoonDisc", "SunDisc");
        Assert.Contains("ui/Purse.tscn", changed);
        Assert.Empty(problems);
        Assert.Equal("[node name=\"Count\" type=\"Label\"]\ntext = \"{item:SunDisc:count} of {item:MoonDiscs:count}\"\nmetadata/_screen_while = \"item:SunDisc:count\"\n", File.ReadAllText(scene));
        var shown = OwnScreens.Read(Project).Single(screen => screen.Name == "Purse").Root;
        Assert.Equal(("{item:SunDisc:count} of {item:MoonDiscs:count}", "item:SunDisc:count"), (shown.Text!.Text, shown.While));

        Assert.Equal(["ui/Tag.tscn"], OwnScreens.LabelsOver(Project, "PaleWolf"));
        Assert.Contains("ui/Tag.tscn", OwnActorPlaces.Names(Project, "PaleWolf"));
        Assert.Empty(OwnScreens.FollowActor(Project, "Pale", "Dark"));
        // (a scene the editor has open is its own to write)
        Assert.Empty(OwnScreens.FollowActor(Project, "PaleWolf", "DarkWolf", new HashSet<string> { "res://ui/Tag.tscn" }));
        Assert.Equal(["ui/Tag.tscn"], OwnScreens.FollowActor(Project, "PaleWolf", "DarkWolf"));
        Assert.Contains("_screen_over = \":DarkWolf\"", File.ReadAllText(label));
        Assert.Equal(":DarkWolf", OwnScreens.Read(Project).Single(screen => screen.Name == "Tag").Over);
    }

    /// <summary>Rules that show, hide, ask and hear, in Longshot's fake game.</summary>
    [LongshotFact]
    public void TheyWorkInLongshot()
    {
        Screens();
        Blocks.Save(Project,
        [
            When("flag", "Do", Show("Ask")) with { If = new("eq", "1") },
            When("flag", "Do", Hide("Purse")) with { If = new("eq", "2") },
            When("flag", "Do", Show("Purse", "1")) with { If = new("eq", "3") },
            When("flag", "Do", Say("both are here")) with { If = new("gt", "0"), And = [Shown("Ask"), Shown("Purse")] },
            When("flag", "Do", Say("no purse")) with { If = new("gt", "0"), And = [Shown("Purse", false)] },
            When("screen-button", "Ask", new("set-flag", Name: "Agreed", Number: "1"), Show("Purse")) with { And = [Button("Yes")] },
            When("screen-button", "", Say("heard {button:name} of {screen:name}")),
        ]);
        ProjectFlags.Put(Project, new("Agreed"));
        ModScripts.AddNeeded(Project);
        var check = ScriptCheck.Run(LongshotFactAttribute.Program(), Project, "local/test");
        Assert.True(check.Ran && check.Problems.Count == 0, string.Join('\n', check.Problems.Select(item => $"{item.File}:{item.Line} {item.Text}")));
        FakeGame.Run(LongshotFactAttribute.Program(), Project, """
            const go = async (game, value) => { game.setFlag("Do", 0); await game.frames(3); game.setFlag("Do", value); await game.frames(10); };
            const said = (game, start) => game.logs.map((line) => line.text).filter((text) => text.startsWith(start)).join();
            const hud = (game) => game.ui.nodes().filter((node) => node.surface === "hud").length;
            export default {
              "rules and screens": { fake: true, run: async (game, assert) => {
                const { ui } = game;
                game.setFlag("Do", 0);
                game.setFlag("Agreed", 0);
                game.enterMap("test-field");
                await game.frames(10);
                assert.ok(hud(game) > 0);
                assert.equal(said(game, "no purse"), "");
                await go(game, 1);
                assert.equal(ui.windows().length, 1);
                await go(game, 2);
                assert.equal(hud(game), 0);
                assert.equal(said(game, "both are here"), "both are here");
                await go(game, 4);
                assert.ok(said(game, "no purse").length > 0);
                for (const nav of ["down", "confirm"]) { ui.nav(nav); await game.frames(5); }
                assert.equal(said(game, "heard"), "heard Wait of Ask");
                assert.equal(hud(game), 0);
                for (const nav of ["up", "confirm"]) { ui.nav(nav); await game.frames(10); }
                assert.equal(said(game, "heard"), "heard Wait of Ask,heard Yes of Ask");
                assert.equal(ui.windows().length, 0);
                assert.equal(game.flag("Agreed"), 1);
                assert.ok(hud(game) > 0);
                await go(game, 3);
                assert.ok(hud(game) > 0);
                await game.frames(90);
                assert.equal(hud(game), 0);
                assert.equal(game.faults.length, 0, JSON.stringify(game.faults));
              } },
            };
            """);
    }

    static BlockAction Take(string item, string count, bool show = true) => new("take-item", Name: item, Number: count, Show: show ? true : null);
    static BlockAction Pay(string rupees, string op = "sub", bool show = true) => new("link", Name: "rupees", Number: rupees, Op: op, Show: show ? true : null);

    /// <summary>A screen that opens by itself for what is taken: its picture, how many went and how many are left.</summary>
    void Taken(double stays = 1) => OwnScreens.Put(Project, OwnScreens.SceneOf("Taken"), new(OwnScreens.SceneOf("Taken"), OwnScreens.Hud, new ScreenNode
    {
        Name = "Taken", Anchors = [0, 0, 1, 1], Size = [1280, 720],
        Children = [new ScreenNode { Name = "Item", Class = "TextureRect", Offsets = [10, 10, 60, 60], Size = [50, 50], Picture = new(Taken: true) }, Text("Went", "-{item:taken}"), Text("Left", "{item:left} left"), Text("Most", "of {item:total}") with { While = "item:total > 0" }],
    }, ByRule: true, ByTaking: true, Stays: stays));

    [Fact]
    public void WhatIsTakenIsShownOnlyWhenTheRuleSaysSo()
    {
        Assert.Equal("When a save has loaded, decrease Link's rupees by 5 and show it", Blocks.Describe(When("loaded", "", Pay("5"))));
        // The tick counts for what takes, and is as if it were not there for what gives.
        Assert.Equal([true, true, true, false, false, false], new[] { Pay("5"), Pay("5", "set"), Take("Item_Bomb", "1"), Pay("5", "add"), Pay("5", show: false), new("give-item", Name: "Item_Bomb", Number: "1", Show: true) }.Select(Blocks.ShowsTaken));
        Assert.Equal(BlockStatus.Preview, Blocks.StatusOf(Pay("5"))!.Value.Status);
        // Without it the code and the file are what they were before there was a tick.
        var plain = Blocks.Compile([When("loaded", "", Pay("5", show: false), Take("Item_Bomb", "1", show: false))]);
        Assert.DoesNotContain("show", plain.Text + plain.Helpers, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("screens", plain.Text + plain.Helpers);
        Blocks.Save(Project, [When("loaded", "", Pay("5", show: false))]);
        Assert.DoesNotContain("\"show\"", File.ReadAllText(Blocks.Path(Project)));
        // With it each says so, one that has no tick beside it does not, and the screens' script is imported by what calls it.
        var shown = Blocks.Compile([When("loaded", "", Pay("5"), Pay("6", show: false), Take("Item_Bomb", "1"), Take("Item_Bomb", "2", show: false))]);
        Assert.Contains("changeLink(\"rupees\", \"sub\", 5, true);", shown.Text);
        Assert.Contains("changeLink(\"rupees\", \"sub\", 6);", shown.Text);
        Assert.Contains("takeItem(\"Item_Bomb\", 1, true);", shown.Text);
        Assert.Contains("takeItem(\"Item_Bomb\", 2);", shown.Text);
        Assert.Contains("import { screens } from \"./screens.generated.tsx\";", shown.Text + shown.Helpers);
        Blocks.Save(Project, [When("loaded", "", Pay("5"))]);
        Assert.True(Assert.Single(Blocks.Read(Project).Rows).Then[0].Show);
        Assert.Contains("took(", File.ReadAllText(Path.Combine(ModScripts.Path(Project), OwnScreens.Generated)));
    }

    [Fact]
    public void AScreenHasToShowWhatIsTaken()
    {
        List<string> Notes(BlockRow row) => Blocks.ScreenNotes(row, [row], () => OwnScreens.ByName(Project));
        Screens();
        Assert.Contains("no screen of this mod shows what is taken", Assert.Single(Notes(When("loaded", "", Pay("5")))));
        Assert.Empty(Notes(When("loaded", "", Pay("5", show: false))));
        Taken();
        Assert.Empty(Notes(When("loaded", "", Take("Item_Bomb", "1"))));
        // A rule that shows it itself has nothing for it to say.
        Assert.Contains("Taken opens by itself for what a rule takes", Assert.Single(Notes(When("loaded", "", new BlockAction("screen", Name: "Taken")))));
        Assert.Empty(Notes(When("loaded", "", new BlockAction("screen", Name: "Taken", Op: "hide"))));
        // What was taken is known to that screen alone.
        var taken = OwnScreens.Read(Project).Single(screen => screen.Name == "Taken");
        Assert.Empty(OwnScreens.Problems(taken));
        Assert.Contains("{item:taken}", string.Join('\n', OwnScreens.Problems(taken with { ByTaking = false })));
    }

    /// <summary>What rules take from Link, on a screen of the mod's own in Longshot's fake game.</summary>
    [LongshotFact]
    public void WhatIsTakenIsShownInLongshot()
    {
        OwnItems.Set(Project, "MoonDisc", OwnItems.From, "Item_Boomerang");
        OwnItems.Set(Project, "StarDisc", OwnItems.From, "Item_Boomerang");
        File.WriteAllBytes(OwnItems.Disk(Project, "MoonDisc", "moon.png"), PngImage.Encode([.. Enumerable.Range(0, 300 * 300).SelectMany(_ => new byte[] { 200, 10, 20, 255 })], 300, 300));
        OwnItems.Set(Project, "MoonDisc", OwnItemEdits.IconKey, "moon.png");
        Taken();
        // (its icon goes in the mod no larger than a screen needs it)
        var (path, icon) = Assert.Single(OwnScreens.ItemPictures(Project, OwnScreens.Read(Project)));
        Assert.Equal(("screens/item-MoonDisc.png", 256, 256), (path, PngImage.Decode(icon).Width, PngImage.Decode(icon).Height));
        Assert.Empty(OwnScreens.ItemPictures(Project, []));
        Blocks.Save(Project,
        [
            When("flag", "Do", Pay("5")) with { If = new("eq", "1") },
            When("flag", "Do", Take("Item_Bomb", "2"), Take("Item_Bomb", "2")) with { If = new("eq", "2") },
            When("flag", "Do", Pay("5", show: false), Take("Item_Bomb", "1", show: false)) with { If = new("eq", "3") },
            When("flag", "Do", Pay("20", "set"), Take(":MoonDisc", "3"), Take(":StarDisc", "1")) with { If = new("eq", "4") },
            When("flag", "Do", Pay("500", "set"), Take("Item_DekuNut", "1")) with { If = new("eq", "5") },
        ]);
        ModScripts.AddNeeded(Project);
        var check = ScriptCheck.Run(LongshotFactAttribute.Program(), Project, "local/test");
        Assert.True(check.Ran && check.Problems.Count == 0, string.Join('\n', check.Problems.Select(item => $"{item.File}:{item.Line} {item.Text}")));
        FakeGame.Run(LongshotFactAttribute.Program(), Project, $$"""
            import player from "longshot/player";
            const discs = ["{{OwnItems.GameName("local/test", OwnItems.Read(Project, "MoonDisc"))}}", "{{OwnItems.GameName("local/test", OwnItems.Read(Project, "StarDisc"))}}"];
            const go = async (game, value) => { game.setFlag("Do", 0); await game.frames(3); game.setFlag("Do", value); await game.frames(8); };
            const seen = (game) => {
              const nodes = game.ui.nodes().filter((node) => node.surface === "hud");
              return nodes.filter((node) => node.kind !== "Box").map((node) => node.text ?? node.kind).join(" ");
            };
            export default {
              "what was taken": { fake: true, run: async (game, assert) => {
                game.setFlag("Do", 0);
                // (the game counts what the wallet and each bag hold in flags of its own)
                game.setFlag("PouchContentMaxNum.Rupee", 200).setFlag("PouchContentMaxNum.Bomb", 20);
                game.enterMap("test-field").setPlayer({ position: { x: 0, y: 0, z: 0 }, life: 12, maxLife: 12, rupees: 50, maxRupees: 200 });
                await game.frames(10);
                await game.give("Item_Bomb", 5);
                for (const disc of discs) await game.give(disc, 1);
                await game.frames(10);
                assert.equal(seen(game), "");
                await go(game, 1);
                assert.equal(seen(game), "Icon -5 45 left of 200");
                await game.frames(90);
                assert.equal(seen(game), "");
                // Two of one thing in one rule are one notice, with what is left after both.
                await go(game, 2);
                assert.equal(seen(game), "Icon -4 1 left of 20");
                await game.frames(90);
                await go(game, 3);
                assert.equal(seen(game), "");
                // One after another; more than he had is what he had; the mod's own item has its own picture, or that of the one it is made of.
                await go(game, 4);
                assert.equal(seen(game), "Icon -20 20 left of 200");
                await game.frames(75);
                assert.equal(seen(game), "Image -1 0 left");
                await game.frames(80);
                assert.equal(seen(game), "Icon -1 0 left");
                await game.frames(90);
                // What he gets this way, and what he never had, is nothing taken.
                await go(game, 5);
                assert.equal(seen(game), "");
                assert.equal(player.state().rupees, 200);
                assert.equal(game.faults.length, 0, JSON.stringify(game.faults));
              } },
            };
            """, """
            import { item } from "longshot/content";
            item({ id: "MoonDisc", from: "Item_Boomerang", name: "Moon Disc", slot: { with: "Item_Boomerang" } });
            item({ id: "StarDisc", from: "Item_Boomerang", name: "Star Disc", slot: { with: "Item_Boomerang" } });

            """, mod =>
        {
            Directory.CreateDirectory(Path.Combine(mod, OwnScreens.Pictures));
            File.WriteAllBytes(Path.Combine(mod, path), icon);
        });
    }
}
