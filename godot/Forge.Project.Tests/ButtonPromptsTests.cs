using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

/// <summary>The prompts that rules show at a button: what the cards say, the code, the words the mod adds, and what they do in Longshot's fake game.</summary>
[Trait("Area", "Blocks")]
public sealed class ButtonPromptsTests : IDisposable
{
    readonly TempFolder _root = new("forge-prompts");
    string Project => Path.Combine(_root.Path, "project");

    public ButtonPromptsTests() => Directory.CreateDirectory(Project);
    public void Dispose() => _root.Dispose();

    static BlockRow When(string kind, string arg, params BlockAction[] then) => Blocks.NewRow(kind, arg, null) with { Then = [.. then] };
    static BlockAction Show(string word, string button = "Y") => new("prompt", Name: word, Which: button);
    static BlockAction Hide(string word) => new("prompt", Name: word, Op: "hide", Which: "Y");
    static string Only(BlockRow row) => Assert.Single(Blocks.ProblemsOf(row));

    [Fact]
    public void WhatACardSaysAndWhatItLacks()
    {
        Assert.Contains("rite the word", Only(When("saved", "", Blocks.NewAction("prompt"))));
        Assert.Contains("at most 20", Only(When("saved", "", Show("A word that is far too long"))));
        Assert.Contains("no braces", Only(When("saved", "", Show("{flag:x}"))));
        Assert.Contains("Choose the button", Only(When("saved", "", Show("Read", "ZL"))), StringComparison.OrdinalIgnoreCase);
        Assert.Contains("at most 20", Only(When("prompt-pressed", "A word that is far too long", Blocks.Log("x"))));
        Assert.Empty(Blocks.ProblemsOf(When("prompt-pressed", "", Show("Lire l'été"), Hide("読む"))));
        Assert.Equal("show the prompt Read at Y", Blocks.PhrasesOf(When("saved", "", Show("Read"))).First());
        Assert.Equal("hide the prompt Read", Blocks.PhrasesOf(When("saved", "", Hide("Read"))).First());
        string code = Blocks.Compile([When("prompt-pressed", "Read", Hide("Read"), Blocks.Log("{prompt:word}")), When("saved", "", Show("Read", "X"))]).Whole();
        Assert.Contains("e.prompt === \"Read\"", code);
        Assert.Contains($"showPrompt(\"Read\", \"X\", \"{ButtonPrompts.LabelOf("Read")}\");", code);
        Assert.Equal(["input.write", "ui.hud"], ModScripts.Detect(code).Where(name => name is "input.write" or "ui.hud").Order());
    }

    [Fact]
    public void TheirWordsAreAddedToTheGames()
    {
        Blocks.Save(Project, [When("saved", "", Show("Read"), Show("Say \"hi\"", "A"), Hide("Gone")), When("map", "", Show("Read", "X"))]);
        Assert.Equal(["Read", "Say \"hi\""], Blocks.PromptWords(Project));
        var part = ModParts.All([]).Single(one => one.GetType().Name == "PromptWordsPart");
        Assert.True(part.Any(Project));
        var mod = new ModBuild(null!, Project, "local/my-mod", true, [], []) { Name = "test", Manifest = new() };
        part.Add(mod);
        string content = System.Text.Encoding.UTF8.GetString(Assert.Single(mod.Files).Data);
        string label = ButtonPrompts.LabelOf("Read", "local/my-mod");
        Assert.EndsWith("_local_my_mod", label);
        Assert.Contains($"promptText({{ file: \"LayoutMsg/DoCommand_00.msbt\", label: \"{label}\", text: \"Read\" }});", content);
        Assert.Equal(63, ButtonPrompts.LabelOf("Read", "local/" + new string('m', 80)).Length);
        Blocks.Save(Project, [When("saved", "", Hide("Read"))]);
        Assert.False(part.Any(Project));
    }

    [LongshotFact]
    public void TheyDoWhatTheySayInLongshotsFakeGame()
    {
        BlockRow Go(string number, params BlockAction[] then) => When("flag", "Go", then) with { If = new("eq", number) };
        Blocks.Save(Project,
        [
            Go("1", Show("Read")), Go("2", Show("Take", "A")), Go("3", Hide("Take")), Go("4", Hide("Read")),
            // Two rules in one frame: Link leaves one area for another, say.
            Go("5", Hide("Read")), Go("5", Show("Read")), Go("6", Hide("Read")), Go("6", Show("Read", "X")), Go("7", Show("Read")), Go("7", Hide("Read")),
            When("prompt-pressed", "Read", Blocks.Log("read it")), When("prompt-pressed", "", Blocks.Log("any {prompt:word}")),
        ]);
        Assert.Empty(Blocks.Read(Project).Rows.SelectMany(Blocks.ProblemsOf));
        var check = ScriptCheck.Run(LongshotFactAttribute.Program(), Project, "local/test");
        Assert.True(check.Ran && check.Ok, string.Join("; ", check.Problems.Select(item => $"{item.File}:{item.Line} {item.Text}")));
        FakeGame.Run(LongshotFactAttribute.Program(), Project, $$"""
            const READ = "{{ButtonPrompts.LabelOf("Read", "local/test")}}", TAKE = "{{ButtonPrompts.LabelOf("Take", "local/test")}}";
            const begin = async (game) => {
              game.setFlag("Go", 0, { kind: "int" });
              game.enterMap("test-field").setPlayer({ position: { x: 1, y: 2, z: 3 }, life: 12, maxLife: 12 });
              await game.frames(5);
            };
            const go = async (game, value, frames = 4) => { game.setFlag("Go", value); await game.frames(frames); };
            const texts = (game) => game.logs.map((l) => l.text);
            const count = (game, text) => texts(game).filter((one) => one === text).length;
            const press = async (game, button) => {
              game.input.setPad({ buttons: { [button]: true } });
              await game.frames(3);
              const got = game.input.gameReads.buttons[button];
              game.input.setPad({ buttons: { [button]: false } });
              await game.frames(3);
              return got;
            };
            export default {
              "its button is the rule's while it shows": { fake: true, run: async (game, assert) => {
                await begin(game);
                assert.equal(game.actionPrompt, null);
                assert.ok(await press(game, "y"), "the game's own");
                await go(game, 1);
                assert.deepEqual({ ...game.actionPrompt }, { button: "Y", command: READ }, texts(game).join("\n"));
                assert.equal(await press(game, "y"), false, "the prompt's");
                assert.ok(await press(game, "x"), "another button is the game's");
                assert.equal(count(game, "read it"), 1, texts(game).join("\n"));
                assert.equal(count(game, "any Read"), 1);
                await press(game, "y");
                assert.equal(count(game, "read it"), 2);
                await go(game, 4);
                assert.equal(game.actionPrompt, null);
                assert.ok(await press(game, "y"));
                assert.equal(count(game, "read it"), 2);
              } },
              "the newest shows, and the one before it again after": { fake: true, run: async (game, assert) => {
                await begin(game);
                await go(game, 1);
                await go(game, 2);
                assert.equal(game.actionPrompt.command, TAKE);
                await press(game, "a");
                assert.equal(count(game, "any Take"), 1);
                assert.equal(count(game, "read it"), 0);
                await go(game, 3);
                assert.equal(game.actionPrompt.command, READ);
              } },
              "hidden and shown in one frame it shows": { fake: true, run: async (game, assert) => {
                await begin(game);
                await go(game, 1);
                await go(game, 5);
                assert.equal(game.actionPrompt?.command, READ, texts(game).join("\n"));
                await press(game, "y");
                assert.equal(count(game, "read it"), 1);
                await go(game, 2);
                await go(game, 5);
                assert.equal(game.actionPrompt.command, READ, "the newest again");
                await go(game, 3);
                await go(game, 6);
                assert.deepEqual({ ...game.actionPrompt }, { button: "X", command: READ });
                await go(game, 7);
                assert.equal(game.actionPrompt, null, "shown and hidden");
                await go(game, 7);
                await go(game, 5);
                assert.equal(game.actionPrompt.command, READ);
                await go(game, 4);
                assert.equal(game.actionPrompt, null, "it is there once");
              } },
              "only in play, and not in another map": { fake: true, run: async (game, assert) => {
                await begin(game);
                await go(game, 1);
                game.setState({ mode: "paused" });
                await game.frames(3);
                assert.equal(game.actionPrompt, null);
                assert.ok(await press(game, "y"), "the menu has its button");
                game.setState({ mode: "play" });
                await game.frames(3);
                assert.equal(game.actionPrompt.command, READ);
                game.enterMap("test-other");
                await game.frames(5);
                assert.equal(game.actionPrompt, null);
                assert.equal(count(game, "read it"), 0);
              } },
              "a button that is held was not pressed for it": { fake: true, run: async (game, assert) => {
                await begin(game);
                game.input.setPad({ buttons: { y: true } });
                await game.frames(2);
                await go(game, 1);
                assert.equal(count(game, "read it"), 0);
                game.input.setPad({ buttons: { y: false } });
                await game.frames(2);
                await press(game, "y");
                assert.equal(count(game, "read it"), 1);
              } },
              "a game that cannot show one keeps its button": { fake: true, run: async (game, assert) => {
                game.allowActionPrompt(false);
                await begin(game);
                await go(game, 1);
                assert.ok(await press(game, "y"));
                assert.equal(texts(game).filter((one) => one.startsWith("The prompt Read cannot be shown")).length, 1, texts(game).join("\n"));
                assert.equal(game.faults.length, 0);
              } },
            };
            """);
    }
}
