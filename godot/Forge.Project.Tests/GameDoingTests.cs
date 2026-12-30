using Xunit;

namespace OcarinaForge.Project.Tests;

/// <summary>What the game is doing, in play, in a menu, in a scene and so on: when a screen and a node of one is there, and the condition, the value and the trigger of Blocks.</summary>
[Trait("Area", "Blocks")]
public sealed class GameDoingTests : IDisposable
{
    readonly TempFolder _root = new("forge-game-doing");
    string Project => _root.Path;
    string Script => File.ReadAllText(Path.Combine(ModScripts.Path(Project), OwnScreens.Generated));

    public void Dispose() => _root.Dispose();

    static BlockRow When(string kind, string arg, params BlockAction[] then) => Blocks.NewRow(kind, arg, null) with { Then = [.. then] };
    static BlockAction Say(string text) => Blocks.Log(text);
    static BlockAction Show(string screen) => new("screen", Name: screen);
    static BlockCondition Doing(string what, string op = "eq") => new("game:doing", "", op, what);

    static ScreenNode Text(string name, string text) => new() { Name = name, Class = "Label", Offsets = [10, 10, 60, 33], Size = [50, 23], Needs = [50, 23], Text = new(text, 16, 23, "#ffffff") };

    void Screen(string name, string kind, List<string>? there, params ScreenNode[] children) => OwnScreens.Put(Project, OwnScreens.SceneOf(name),
        new(OwnScreens.SceneOf(name), kind, new ScreenNode { Name = name, Anchors = [0, 0, 1, 1], Size = [1280, 720], Children = [.. children] }, There: there, Over: kind == OwnScreens.Label ? "Enemy_Bubble" : ""));

    /// <summary>A cutscene of the mod's own, which the game plays on through.</summary>
    void Cutscene() => Cutscenes.Save(Project, [new Cutscene("Look", "test-field", true, false, [new CutShot(2, new CutView(new CutPoint(0, 3, 8), new CutPoint(0, 1, 0), 40), null, "even", 0, [])])]);

    [Fact]
    public void AScreenIsThereWhileLinkIsInPlayUnlessItSaysMore()
    {
        Assert.Equal([1, 3, 31], new[] { GameDoing.From(1), GameDoing.From(3), GameDoing.From(GameDoing.Every) }.Select(names => names.Sum(name => 1 << GameDoing.All.ToList().FindIndex(item => item.Name == name))));
        Assert.Equal("play, menu, scene, loading or title", GameDoing.Names);

        Screen("Purse", OwnScreens.Hud, null, Text("Count", "{link:rupees}"));
        Assert.Contains("const there = useGame(() => doing() === \"play\");", Script);
        Assert.Contains("there ? {} : { display: \"none\" }", Script);
        Assert.Contains("withGame: true", Script);
        Assert.Contains("import { state, update } from \"longshot/game\";", Script);
        Screen("Purse", OwnScreens.Hud, [GameDoing.Play, GameDoing.Scene], Text("Count", "{link:rupees}"));
        Assert.Contains("[\"play\", \"scene\"].includes(doing())", Script);
        Assert.Contains("withGame: false", Script);
        // One that is always there asks nothing.
        Screen("Purse", OwnScreens.Hud, GameDoing.From(GameDoing.Every), Text("Count", "1"));
        Assert.DoesNotContain("doing()", Script);
        Assert.DoesNotContain("longshot/game", Script);
        Assert.Empty(OwnScreens.Problems(OwnScreens.Read(Project)[0]));
        Screen("Purse", OwnScreens.Hud, [], Text("Count", "1"));
        Assert.Contains("it is never there", Assert.Single(OwnScreens.Problems(OwnScreens.Read(Project)[0])));
        // A window is there for as long as it is open.
        Screen("Purse", OwnScreens.Window, [], Text("Count", "1"));
        Assert.DoesNotContain("doing()", Script);
        Assert.Empty(OwnScreens.Problems(OwnScreens.Read(Project)[0]));
    }

    [Fact]
    public void ANodeWaitsForWhatTheGameIsDoingAndShowsNoSuchValue()
    {
        Screen("Purse", OwnScreens.Hud, GameDoing.From(GameDoing.Every), Text("Hint", "{state:menu}") with { While = "state:menu" }, Text("Other", "x") with { Unless = " state:play " }, Text("Wrong", "x") with { While = "state:sleep" });
        Assert.Contains("useGame(() => doing() === \"menu\")", Script);
        Assert.Contains("useGame(() => doing() !== \"play\")", Script);
        Assert.DoesNotContain("sleep", Script);
        var said = OwnScreens.Problems(OwnScreens.Read(Project)[0]);
        Assert.Equal(2, said.Count);
        Assert.Contains(said, text => text.Contains("state:sleep"));
        Assert.Contains(said, text => text.Contains("{state:menu}"));
        Assert.Null(ScreenValues.Find("state:menu"));
    }

    /// <summary>A cutscene of the mod's own counts as a scene, and only a mod that has one looks for it.</summary>
    [Fact]
    public void TheModsOwnCutscenesCount()
    {
        Screen("Purse", OwnScreens.Hud, null, Text("Count", "1"));
        Assert.DoesNotContain(Cutscenes.Generated, Script);
        Blocks.Save(Project, [When("doing", "scene", Say("x"))]);
        string Rules() => string.Concat(Directory.GetFiles(ModScripts.Path(Project), "blocks*").Select(File.ReadAllText));
        Assert.DoesNotContain(Cutscenes.Generated, Rules());
        Cutscene();
        OwnScreens.Refresh(Project);
        Blocks.Refresh(Project);
        Assert.All([Script, Rules()], text =>
        {
            Assert.Contains($"import {{ cutscenes }} from \"./{Cutscenes.Generated}\";", text);
            Assert.Contains("mode === \"movie\" || cutscenes.playing()", text);
        });
        Assert.True(File.Exists(Path.Combine(ModScripts.Path(Project), Cutscenes.Generated)));
    }

    [Fact]
    public void BlocksSayWhatTheyWaitForAndWhatIsMissing()
    {
        string Words(BlockRow row) { Assert.Empty(Blocks.ProblemsOf(row)); return Blocks.Describe(row); }
        string Only(BlockRow row) => Assert.Single(Blocks.ProblemsOf(row));
        Assert.Equal("When a menu opens", Blocks.NameOf(When("doing", "menu", Say("x"))));
        Assert.Equal("When the game goes from one thing to another", Blocks.NameOf(When("doing", "", Say("x"))));
        Assert.Contains("if what the game is doing is menu", Words(When("saved", "", Say("{game:doing}")) with { And = [Doing("menu")] }));
        Assert.Contains("what the game did before is not loading", Words(When("doing", "play", Say("{game:doing} {game:before}")) with { And = [new("game:before", "", "ne", "loading")] }));
        Assert.Contains("play, menu, scene, loading or title, not talk", Only(When("doing", "talk", Say("x"))));
        Assert.Contains("play, menu, scene, loading or title", Only(When("saved", "", Say("x")) with { And = [Doing("talk")] }));
        Assert.Contains("play, menu, scene, loading, title, not talk", Only(When("doing", "", Say("x")) with { And = [new("game:before", "", "eq", "talk")] }));
        Assert.Contains("comes with another trigger", Only(When("saved", "", Say("x")) with { And = [new("game:before", "", "eq", "menu")] }));
        Assert.Equal(RowBadge.Preview, Blocks.BadgeOf(When("doing", "", Say("x"))));

        // A function is given one of them, and what the rule's event brought.
        var tell = Blocks.NewFunction("tell") with { Inputs = [new BlockInput("what", "")], Then = [Say("yes")], And = [Doing("{what}")] };
        BlockRow Gives(string what) => When("doing", "", new BlockAction("run", Name: "tell", Inputs: new() { ["what"] = what }));
        Assert.All(new[] { "menu", "{game:doing}", "{game:before}" }, what => Assert.All(Blocks.AllProblems([tell, Gives(what)], []), Assert.Empty));
        Assert.Contains("loading or title", Assert.Single(Blocks.AllProblems([tell, Gives("talk")], [])[1]));
        Assert.Contains("is not what the game is doing", Assert.Single(Blocks.AllProblems([tell, When("map", "", new BlockAction("run", Name: "tell", Inputs: new() { ["what"] = "{map:file}" }))], [])[1]));
    }

    /// <summary>A rule for when a menu opens, whose piece of the HUD is there in play alone, would seem to do nothing.</summary>
    [Fact]
    public void APieceThatIsNotThereThenIsSaidWithTheRule()
    {
        Screen("Purse", OwnScreens.Hud, null, Text("Count", "1"));
        Screen("Help", OwnScreens.Hud, [GameDoing.Menu], Text("Line", "1"));
        List<string> Notes(BlockRow row) => Blocks.ScreenNotes(row, [row], () => OwnScreens.ByName(Project));
        Assert.Contains("Purse is not there while a menu is open", Assert.Single(Notes(When("doing", "menu", Show("Purse")))));
        Assert.Contains("Purse is not there while a menu is open", Assert.Single(Notes(When("flag", "Do", Show("Purse")) with { And = [Doing("menu")] })));
        Assert.All(new[]
        {
            When("doing", "menu", Show("Help")), When("doing", "play", Show("Purse")), When("doing", "", Show("Purse")), When("flag", "Do", Show("Purse")),
            When("doing", "menu", new BlockAction("screen", Name: "Purse", Op: "hide")), When("flag", "Do", Show("Purse")) with { And = [Doing("menu", "ne")] },
        }, row => Assert.Empty(Notes(row)));
    }

    /// <summary>The names of Longshot's own are all here, and it all follows its fake game.</summary>
    [LongshotFact]
    public void ItFollowsLongshot()
    {
        Cutscene();
        Screen("Purse", OwnScreens.Hud, null, Text("Count", "in play"), Text("Hint", "also marked") with { While = "flag:Marked" });
        Screen("Help", OwnScreens.Hud, [GameDoing.Menu, GameDoing.Scene, GameDoing.Loading], Text("Line", "not in play"), Text("Menu", "in a menu") with { While = "state:menu" }, Text("Rest", "in no menu") with { Unless = "state:menu" });
        Screen("Always", OwnScreens.Hud, GameDoing.From(GameDoing.Every), Text("Line", "always"));
        Screen("Tag", OwnScreens.Label, null, Text("Line", "a bubble"));
        Screen("Talks", OwnScreens.Label, [GameDoing.Play, GameDoing.Scene], Text("Line", "a bubble too"));
        ProjectFlags.Put(Project, new("Marked"));
        Blocks.Save(Project,
        [
            When("doing", "menu", Say("opened")),
            When("doing", "", Say("goes to {game:doing} from {game:before}")),
            When("doing", "play", Say("closed")) with { And = [new("game:before", "", "eq", "menu")] },
            When("flag", "Do", Say("now {game:doing}")) with { If = new("eq", "1") },
            When("flag", "Do", Say("in a scene")) with { If = new("eq", "1"), And = [Doing("scene")] },
            When("flag", "Play", new BlockAction("cutscene", Name: "Look")) with { If = new("eq", "1") },
        ]);
        File.WriteAllText(Path.Combine(ModScripts.Path(Project), "mine.ts"), $$"""
            import { state } from "longshot/game";
            // (a mode that Longshot has and Forge does not, or the other way round, is an error of the check)
            const modes: Record<ReturnType<typeof state>["mode"], true> = { {{string.Join(", ", GameDoing.All.Select(item => item.Mode + ": true"))}} };
            if (!modes[state().mode]) throw new Error("no such mode");
            """);
        File.AppendAllText(Path.Combine(ModOverlay.Path(Project), ModScripts.Entry), "import \"./mine.ts\";\n");
        ModScripts.AddNeeded(Project);
        var check = ScriptCheck.Run(LongshotFactAttribute.Program(), Project, "local/test");
        Assert.True(check.Ran && check.Problems.Count == 0, string.Join('\n', check.Problems.Select(item => $"{item.File}:{item.Line} {item.Text}")));
        FakeGame.Run(LongshotFactAttribute.Program(), Project, """
            let heard = 0;
            const said = (game) => { const lines = game.logs.slice(heard).map((line) => line.text); heard += lines.length; return lines.join("; "); };
            const go = async (game, name) => { game.setFlag(name, 0); await game.frames(3); game.setFlag(name, 1); await game.frames(5); };
            export default {
              "screens and rules": { fake: true, run: async (game, assert) => {
                const { ui } = game;
                // What is painted: a node in one that is not displayed has no place, and a label is not made.
                const shows = (node) => { try { return node.surface !== "hud" || ui.layout(node).width > 0; } catch { return false; } };
                const seen = () => ui.nodes().filter((node) => node.kind === "Text" && shows(node)).map((node) => node.text).sort().join();
                const to = async (mode) => { game.setState({ mode }); await game.frames(5); return seen(); };
                game.setFlag("Do", 0); game.setFlag("Play", 0); game.setFlag("Marked", 1);
                const enter = async () => {
                  game.enterMap("test-field").setPlayer({ position: { x: 0, y: 0, z: 0 }, life: 12, maxLife: 12 });
                  game.setActor("bubble", { file: "Enemy_Bubble", type: "Enemy_Bubble", position: { x: 3, y: 0, z: 0 }, life: 8, maxLife: 8 });
                  await game.frames(10);
                };
                await enter();
                assert.equal(seen(), "a bubble,a bubble too,also marked,always,in play");
                said(game);
                assert.equal(await to("paused"), "always,in a menu,not in play");
                assert.equal(said(game), "opened; goes to menu from play");
                await to("play");
                assert.equal(seen(), "a bubble,a bubble too,also marked,always,in play");
                assert.equal(said(game), "goes to play from menu; closed");
                assert.equal(await to("movie"), "a bubble too,always,in no menu,not in play");
                await go(game, "Do");
                assert.equal(said(game), "goes to scene from play; now scene; in a scene");
                assert.equal(await to("loading"), "always,in no menu,not in play");
                assert.equal(await to("title"), "always");
                assert.equal(said(game), "goes to loading from scene; goes to title from loading");
                await enter();
                assert.equal(said(game), "goes to play from title");
                // One of the mod's own cutscenes, during which the game's own mode is play.
                await go(game, "Play");
                assert.equal(game.state().mode, "play");
                assert.equal(seen(), "a bubble too,always,in no menu,not in play");
                await game.frames(600);
                assert.equal(seen(), "a bubble,a bubble too,also marked,always,in play");
                assert.equal(said(game), "goes to scene from play; The cutscene Look finished.; goes to play from scene");
                assert.equal(game.faults.length, 0, JSON.stringify(game.faults));
              } },
            };
            """);
    }
}
