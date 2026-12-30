using Xunit;

namespace OcarinaForge.Project.Tests;

/// <summary>Hiding the game's own HUD, the whole of it or a part: by a rule of Blocks, and by a screen of the mod's while it is there.</summary>
[Trait("Area", "Blocks")]
public sealed class GameHudTests : IDisposable
{
    readonly TempFolder _root = new("forge-game-hud");
    string Project => _root.Path;
    string Script => File.ReadAllText(Path.Combine(ModScripts.Path(Project), OwnScreens.Generated));

    public void Dispose() => _root.Dispose();

    static BlockRow When(string kind, string arg, params BlockAction[] then) => Blocks.NewRow(kind, arg, null) with { Then = [.. then] };
    /// <summary>A rule for a flag that a test of the fake game sets.</summary>
    static BlockRow On(string flag, params BlockAction[] then) => When("flag", flag, then) with { If = new("eq", "1") };
    static BlockAction Say(string text) => Blocks.Log(text);
    static BlockAction Hide(string part, string seconds = "") => new("hud", Name: part, Number: seconds);
    static BlockAction Show(string part) => new("hud", Name: part, Op: "show");
    static BlockCondition Hidden(string part, bool hidden = true) => new("hud", part, hidden ? "true" : "false");

    static ScreenNode Text(string name, string text) => new() { Name = name, Class = "Label", Offsets = [10, 10, 60, 33], Size = [50, 23], Needs = [50, 23], Text = new(text, 16, 23, "#ffffff") };

    void Screen(string name, string kind, List<string>? hides, bool byRule = false, List<string>? there = null, string? rootWaits = null) => OwnScreens.Put(Project, OwnScreens.SceneOf(name),
        new(OwnScreens.SceneOf(name), kind, new ScreenNode { Name = name, Anchors = [0, 0, 1, 1], Size = [1280, 720], While = rootWaits, Children = [Text("Line", name)] },
            ByRule: byRule, There: there, Over: kind == OwnScreens.Label ? "Enemy_Bubble" : "", Hides: hides));

    [Fact]
    public void RulesSayWhatTheyHideAndWhatIsMissing()
    {
        string Words(BlockRow row) { Assert.Empty(Blocks.ProblemsOf(row)); return Blocks.Describe(row); }
        string Only(BlockRow row) => Assert.Single(Blocks.ProblemsOf(row));
        Assert.Equal("When a save has loaded, hide the game's whole HUD", Words(When("loaded", "", Hide("everything"))));
        Assert.Equal("When the game is saved, if the game's minimap is hidden, show the game's minimap again", Words(When("saved", "", Show("minimap")) with { And = [Hidden("minimap")] }));
        Assert.Equal("When the game is saved, if the game's whole HUD is not hidden, hide the game's lock-on arrows for 2.5 seconds", Words(When("saved", "", Hide("lockOn", "2.5")) with { And = [Hidden("everything", false)] }));
        // (each of them reads well)
        Assert.All(GameHud.All, part => Assert.EndsWith($"hide {part.Words}", Words(When("saved", "", Hide(part.Name)))));
        Assert.Equal("everything", Assert.Single(Blocks.NewRow("saved", "", null).Then.Select(_ => Blocks.NewAction("hud", "saved"))).Name);
        Assert.Empty(Blocks.ProblemsOf(When("saved", "", Blocks.NewAction("hud", "saved")) with { And = [Blocks.NewTest("hud")] }));
        Assert.All(new[] { When("saved", "", Hide("minimap")), When("saved", "", Say("x")) with { And = [Hidden("minimap")] } }, row => Assert.Equal(RowBadge.Preview, Blocks.BadgeOf(row)));
        Assert.Contains("Choose what of the game's HUD", Only(When("saved", "", Hide(""))));
        Assert.Contains("no part called hearts that can be hidden", Only(When("saved", "", Show("hearts"))));
        Assert.Contains("no part called hearts that can be hidden", Only(When("saved", "", Say("x")) with { And = [Hidden("hearts")] }));
        Assert.Contains("the seconds", Only(When("saved", "", Hide("minimap", "soon"))), StringComparison.OrdinalIgnoreCase);
        // (how long a shown one was to be hidden is kept in the file and does nothing)
        Assert.Empty(Blocks.ProblemsOf(When("saved", "", Show("minimap") with { Number = "soon" })));
    }

    [Fact]
    public void AFunctionIsGivenAPartOrSeveral()
    {
        var one = Blocks.NewFunction("clear") with { Inputs = [new BlockInput("what", "minimap"), new BlockInput("long", "2")], Then = [Hide("{what}", "{long}")] };
        var all = Blocks.InputAs(Blocks.NewFunction("back") with { Inputs = [new BlockInput("amount", "1")], Then = [Say("x")] }, 0, "hud", []);
        Assert.Equal(("parts", "hud"), (all.AllInputs[0].Name, all.AllInputs[0].List));
        Assert.Equal("amount", Blocks.InputAs(all, 0, null, []).AllInputs[0].Name);
        all = all with { Then = [Show("{parts}")], And = [Hidden("{parts}")] };
        BlockRow Runs(string what, string parts) => When("saved", "", new("run", Name: "clear", Inputs: new() { ["what"] = what }), new("run", Name: "back", Inputs: new() { ["parts"] = parts }));
        var code = Blocks.Compile([one, all, Runs("everything", "everything, navi")]);
        Assert.All(code.Problems, Assert.Empty);
        string text = code.Whole();
        Assert.Contains("hideHud(what, long);", text);
        Assert.Contains("back([\"everything\", \"navi\"]);", text);
        Assert.Matches(@"for \(const (\w+) of parts\) showHud\(\1\);", text);
        Assert.Matches(@"parts\.every\(\((\w+)\) => isHudHidden\(\1\)\)", text);
        // What it is given is what the script can hide, so nothing else is asked for.
        Assert.Contains("everything: () => hideGameHud()", text);
        Assert.DoesNotContain("setHudVisibility", text);
        Assert.Contains("no part called hearts", Assert.Single(Blocks.AllProblems([one, all, Runs("hearts", "navi")], [])[2]));
        Assert.Contains("hearts cannot be the name of a part", Assert.Single(Blocks.AllProblems([all with { Inputs = [all.AllInputs[0] with { Value = "navi, hearts" }] }], [])[0]));
        Assert.Contains("is not a part of the game's HUD", Assert.Single(Blocks.AllProblems([one, When("map", "", new BlockAction("run", Name: "clear", Inputs: new() { ["what"] = "{map:file}" }))], [])[1]));
    }

    /// <summary>To hide the whole a mod needs what moves the camera, which the player is told of: only one that does so asks for it.</summary>
    [Fact]
    public void OnlyWhatIsHiddenIsAskedFor()
    {
        List<string> Needs(params BlockRow[] rows) => [.. ModScripts.Detect(Blocks.Compile(rows).Whole()).Where(name => name is "camera.write" or "ui.hud").Order()];
        Assert.Equal(["ui.hud"], Needs(When("saved", "", Hide("minimap"), Hide("navi"))));
        Assert.Equal(["camera.write"], Needs(When("saved", "", Hide("everything"))));
        Assert.Equal(["camera.write", "ui.hud"], Needs(When("saved", "", Hide("everything"), Hide("lockOn"))));
        Assert.Empty(Needs(When("saved", "", Show("everything"), Show("lockOn")), When("saved", "", Say("x")) with { And = [Hidden("everything")] }));
        Assert.DoesNotContain("hud", Blocks.Compile([When("saved", "", Say("x"))]).Whole(), StringComparison.OrdinalIgnoreCase);

        List<string> Asks() => [.. ModScripts.Detect(Script).Where(name => name is "camera.write" or "ui.hud").Order()];
        Screen("Ask", OwnScreens.Window, null);
        Assert.Empty(Asks());
        Assert.DoesNotContain("holdHud", Script);
        Screen("Ask", OwnScreens.Window, ["minimap"]);
        Assert.Equal(["ui.hud"], Asks());
        Screen("Ask", OwnScreens.Window, ["everything"]);
        Assert.Equal(["camera.write"], Asks());
    }

    [Fact]
    public void AScreenHidesWhatItTakesThePlaceOf()
    {
        Assert.Equal(GameHud.All.Select(part => part.Name), GameHud.From(GameHud.Every));
        Assert.Equal(["everything", "lockOn"], GameHud.From(5));
        Screen("Purse", OwnScreens.Hud, ["minimap", "everything", "hearts"], rootWaits: "flag:Marked");
        // (in the order of the list, without what is no part)
        Assert.Equal(["everything", "minimap"], OwnScreens.Read(Project)[0].InPlaceOf);
        Assert.Contains("""{ parts: ["everything", "minimap"], there: () => up.get("Purse")?.isMounted === true && doing() === "play" && marks["Marked"] !== 0 },""", Script);
        Assert.Contains("everything: () => hideGameHud(),", Script);
        Assert.Contains("minimap: () => setHudVisibility(\"minimap\", false),", Script);
        Assert.Empty(OwnScreens.Problems(OwnScreens.Read(Project)[0]));
        Assert.Contains("hiding the game's HUD", OwnScreens.Unseen(OwnScreens.Read(Project)[0]));
        // A window has it hidden for as long as it is open, and a label while there is one.
        Screen("Purse", OwnScreens.Window, ["navi"]);
        Assert.Contains("""{ parts: ["navi"], there: () => up.get("Purse")?.isMounted === true },""", Script);
        Screen("Purse", OwnScreens.Label, ["lockOn"]);
        Assert.Contains("""{ parts: ["lockOn"], there: () => [...over.keys()].some((key) => key.startsWith("Purse|")) },""", Script);
        // The + menu has none of it, so a page hides nothing.
        Screen("Purse", OwnScreens.Page, ["everything"]);
        Assert.DoesNotContain("hideGameHud", Script);
        Assert.DoesNotContain("hiding the game's HUD", OwnScreens.Unseen(OwnScreens.Read(Project)[0]));
        // The whole comes back in a scene, and a load does not begin with hiding it.
        Screen("Purse", OwnScreens.Hud, ["everything"], there: [GameDoing.Loading, GameDoing.Scene]);
        Assert.Contains("never hides the game's whole HUD", Assert.Single(OwnScreens.Problems(OwnScreens.Read(Project)[0])));
        Screen("Purse", OwnScreens.Hud, ["everything"], there: [GameDoing.Menu]);
        Assert.Empty(OwnScreens.Problems(OwnScreens.Read(Project)[0]));
        Screen("Purse", OwnScreens.Hud, ["minimap"], there: [GameDoing.Scene]);
        Assert.Empty(OwnScreens.Problems(OwnScreens.Read(Project)[0]));
    }

    /// <summary>A rule for when there is no HUD to hide would seem to do nothing.</summary>
    [Fact]
    public void ARuleThatHidesItWhenItCannotIsTold()
    {
        Assert.Contains("title screen", Assert.Single(Blocks.HudNotes(When("doing", "title", Hide("minimap")))));
        Assert.Contains("text boxes", Assert.Single(Blocks.HudNotes(When("doing", "scene", Hide("everything")))));
        Assert.All(new[] { When("doing", "scene", Hide("minimap")), When("doing", "scene", Show("everything")), When("doing", "play", Hide("everything")), When("saved", "", Hide("everything")) }, row => Assert.Empty(Blocks.HudNotes(row)));
        Assert.Contains("text boxes", Assert.Single(Blocks.Save(Project, [When("doing", "scene", Hide("everything"))]).Code.Warnings));
    }

    void Checks(string what)
    {
        // (what the last one asked for goes, as it is only ever added to)
        ModScripts.SetPermissions(Project, []);
        ModScripts.AddNeeded(Project);
        var check = ScriptCheck.Run(LongshotFactAttribute.Program(), Project, "local/test");
        Assert.True(check.Ran && check.Problems.Count == 0, what + ": " + string.Join('\n', check.Problems.Select(item => $"{item.File}:{item.Line} {item.Text}")));
    }

    /// <summary>The names of Longshot's parts are all here, and a script with one of these things alone is whole.</summary>
    [LongshotFact]
    public void EachScriptIsWholeOnItsOwn()
    {
        Blocks.Save(Project, [When("saved", "", Hide("minimap"))]);
        File.WriteAllText(Path.Combine(ModScripts.Path(Project), "mine.ts"), $$"""
            import { setHudVisibility } from "longshot/ui";
            // (a part that Longshot has and Forge does not, or the other way round, is an error of the check)
            export const parts: Record<Parameters<typeof setHudVisibility>[0], true> = { {{string.Join(", ", GameHud.All.Where(part => part.Element.Length > 0).Select(part => part.Element + ": true"))}} };
            """);
        File.AppendAllText(Path.Combine(ModOverlay.Path(Project), ModScripts.Entry), "import \"./mine.ts\";\n");
        Checks("a rule that hides a part");
        File.WriteAllText(Path.Combine(ModScripts.Path(Project), "mine.ts"), "export {};\n");
        Blocks.Save(Project, [When("saved", "", Hide("everything", "3"))]);
        Checks("a rule that hides the whole");
        Blocks.Save(Project, [When("saved", "", Show("everything"))]);
        Checks("a rule that shows it");
        Blocks.Save(Project, [When("saved", "", Say("x")) with { And = [Hidden("navi")] }]);
        Checks("a rule that asks");
        Blocks.Save(Project, []);
        Screen("Purse", OwnScreens.Hud, ["minimap"], there: GameDoing.From(GameDoing.Every));
        Checks("a piece of the HUD");
        Screen("Purse", OwnScreens.Window, ["everything"]);
        Checks("a window");
        Screen("Purse", OwnScreens.Label, ["navi", "everything"]);
        Checks("a label");
    }

    [LongshotFact]
    public void RulesHideItInLongshotsFakeGame()
    {
        Blocks.Save(Project,
        [
            On("Hide", Hide("everything")), On("Show", Show("everything")), On("Short", Hide("everything", "2")), On("Arrows", Hide("lockOn"), Hide("minimap")), On("ArrowsBack", Show("lockOn")),
            On("Ask", Say("hidden")) with { And = [Hidden("everything")] }, On("Ask", Say("not hidden")) with { And = [Hidden("everything", false)] },
            Blocks.InputAs(Blocks.NewFunction("bare"), 0, "hud", []) with { Inputs = [new BlockInput("parts", "", "hud")], Then = [Hide("{parts}")] },
            On("Both", new BlockAction("run", Name: "bare", Inputs: new() { ["parts"] = "everything, lockOn" })),
        ]);
        Checks("the rules");
        FakeGame.Run(LongshotFactAttribute.Program(), Project, """
            const FLAGS = ["Hide", "Show", "Short", "Arrows", "ArrowsBack", "Ask", "Both"];
            let heard = 0;
            const said = (game) => { const lines = game.logs.slice(heard).map((line) => line.text); heard += lines.length; return lines.join("; "); };
            const start = async (game) => {
              heard = 0;
              for (const flag of FLAGS) game.setFlag(flag, 0);
              game.enterMap("test-field").setPlayer({ position: { x: 0, y: 0, z: 0 }, life: 12, maxLife: 12 });
              await game.frames(10);
              said(game);
            };
            const go = async (game, name) => { game.setFlag(name, 0); await game.frames(3); game.setFlag(name, 1); await game.frames(5); };
            const to = async (game, mode) => { game.setState({ mode }); await game.frames(5); return `${game.hudHidden} ${game.lockOnHidden}`; };
            const clean = (game, assert) => assert.equal(game.faults.length, 0, JSON.stringify(game.faults));
            export default {
              "the whole of it": { fake: true, run: async (game, assert) => {
                await start(game);
                assert.equal(game.hudHidden, false);
                await go(game, "Ask");
                assert.equal(said(game), "not hidden");
                await go(game, "Hide");
                assert.equal(game.hudHidden, true);
                await go(game, "Ask");
                assert.equal(said(game), "hidden");
                // A conversation has its text boxes, and it is hidden again after.
                assert.equal(await to(game, "movie"), "false false");
                await go(game, "Ask");
                assert.equal(said(game), "hidden", "it is still to be hidden");
                assert.equal(await to(game, "play"), "true false");
                assert.equal(await to(game, "paused"), "true false");
                assert.equal(await to(game, "loading"), "true false");
                assert.equal(await to(game, "play"), "true false");
                await go(game, "Show");
                assert.equal(game.hudHidden, false);
                await go(game, "Show");
                assert.equal(game.hudHidden, false, "shown twice");
                clean(game, assert);
              } },
              "for some seconds of play": { fake: true, run: async (game, assert) => {
                await start(game);
                await go(game, "Short");
                assert.equal(game.hudHidden, true);
                await to(game, "paused");
                await game.frames(600);
                assert.equal(game.hudHidden, true, "a menu does not count");
                await to(game, "play");
                assert.equal(game.hudHidden, true);
                await game.frames(200);
                assert.equal(game.hudHidden, false);
                await go(game, "Ask");
                assert.equal(said(game), "not hidden");
                clean(game, assert);
              } },
              "a part, and a list of them": { fake: true, run: async (game, assert) => {
                await start(game);
                await go(game, "Arrows");
                assert.equal(`${game.hudHidden} ${game.lockOnHidden}`, "false true");
                assert.equal(await to(game, "movie"), "false true");
                await to(game, "play");
                await go(game, "ArrowsBack");
                assert.equal(game.lockOnHidden, false);
                await go(game, "Both");
                assert.equal(`${game.hudHidden} ${game.lockOnHidden}`, "true true");
                // The title screen has it all back, for the next game too.
                assert.equal(await to(game, "title"), "false false");
                assert.equal(await to(game, "play"), "false false");
                clean(game, assert);
              } },
              "a Longshot that cannot": { fake: true, run: async (game, assert) => {
                game.allowHideHud(false); game.allowHideLockOn(false);
                await start(game);
                await go(game, "Both");
                await game.frames(100);
                const lines = said(game).split("; ");
                assert.equal(lines.filter((line) => line.includes("cannot be hidden")).length, 2, lines.join(" / "));
                await to(game, "movie"); await to(game, "play");
                assert.equal(said(game), "", "said once");
                clean(game, assert);
              } },
            };
            """);
    }

    [LongshotFact]
    public void ScreensHideItInLongshotsFakeGame()
    {
        Screen("Purse", OwnScreens.Hud, ["everything"], byRule: true);
        Screen("Ask", OwnScreens.Window, ["lockOn"], byRule: true);
        Screen("Tag", OwnScreens.Label, ["lockOn", "navi"]);
        Blocks.Save(Project,
        [
            On("Purse", new BlockAction("screen", Name: "Purse")), On("PurseGone", new BlockAction("screen", Name: "Purse", Op: "hide")),
            On("Ask", new BlockAction("screen", Name: "Ask", Number: "1")), On("Hide", Hide("everything")), On("Show", Show("everything")),
        ]);
        Checks("the screens");
        FakeGame.Run(LongshotFactAttribute.Program(), Project, """
            const go = async (game, name) => { game.setFlag(name, 0); await game.frames(3); game.setFlag(name, 1); await game.frames(5); };
            const now = (game) => `${game.hudHidden} ${game.lockOnHidden}`;
            const to = async (game, mode) => { game.setState({ mode }); await game.frames(5); return now(game); };
            export default {
              "for as long as they are there": { fake: true, run: async (game, assert) => {
                for (const flag of ["Purse", "PurseGone", "Ask", "Hide", "Show"]) game.setFlag(flag, 0);
                game.enterMap("test-field").setPlayer({ position: { x: 0, y: 0, z: 0 }, life: 12, maxLife: 12 });
                await game.frames(10);
                assert.equal(now(game), "false false");
                await go(game, "Purse");
                assert.equal(now(game), "true false");
                assert.equal(game.ui.text().includes("Purse"), true, "the mod's own screen stays");
                // (there while Link is in play alone, as it is the game's own that it takes the place of)
                assert.equal(await to(game, "movie"), "false false");
                assert.equal(await to(game, "play"), "true false");
                // A rule hides it too: each lets go of its own.
                await go(game, "Hide");
                await go(game, "PurseGone");
                assert.equal(now(game), "true false");
                await go(game, "Show");
                assert.equal(now(game), "false false");
                await go(game, "Ask");
                assert.equal(now(game), "false true");
                await game.frames(200);
                assert.equal(now(game), "false false");
                game.setActor("bubble", { file: "Enemy_Bubble", type: "Enemy_Bubble", position: { x: 3, y: 0, z: 0 }, life: 8, maxLife: 8 });
                await game.frames(10);
                assert.equal(now(game), "false true");
                game.setPlayer({ position: { x: 500, y: 0, z: 0 } });
                await game.frames(10);
                assert.equal(now(game), "false false");
                assert.equal(game.faults.length, 0, JSON.stringify(game.faults));
              } },
            };
            """);
    }
}
