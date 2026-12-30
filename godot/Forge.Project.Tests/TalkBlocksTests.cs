using Xunit;

namespace OcarinaForge.Project.Tests;

/// <summary>The mod's own conversations in blocks: starting one, hearing one begin and end, and the one that is open.</summary>
[Trait("Area", "Blocks")]
public sealed class TalkBlocksTests : IDisposable
{
    readonly TempFolder _root = new("forge-talk-blocks");
    string Project => _root.Path;

    public void Dispose() => _root.Dispose();

    static BlockRow When(string kind, string arg, params BlockAction[] then) => Blocks.NewRow(kind, arg, null) with { Then = [.. then] };
    static BlockAction Say(string text) => Blocks.Log(text);
    static BlockAction Start(string talk) => new("talk", Name: talk);

    /// <summary>One rule of each new kind; the conversations are Lost and Other.</summary>
    internal static List<BlockRow> OneOfEach() =>
    [
        When("flag", "Ask", Say("asked"), Start("Lost"), Say("after Lost")),
        When("flag", "Chain", Start("Lost"), new BlockAction("wait", Number: "0.1"), Start("Other"), Say("after both")),
        When("talk-begins", "", Say("{talk:name} begins, {talk:open} open")),
        When("talk-ends", "Lost", Say("Lost ends, then {cutscene:name}")),
        When("talk-ends", "", Say("Other ends")) with { And = [new("talk:name", "", "eq", "Other")] },
        When("flag", "Look", Say("Lost is open")) with { And = [new("talk:open", "", "eq", "Lost")] },
        When("flag", "Look", Say("none is open")) with { And = [new("talk:open", "", "eq", "none")] },
    ];

    void Talk(string id, params string[] maps)
    {
        var talk = OwnTalk.New();
        talk.Maps = [.. maps];
        OwnTalks.Save(Project, id, talk);
    }

    [Fact]
    public void TheySayWhatTheyDoAndWhatIsMissing()
    {
        string Words(BlockRow row) { Assert.Empty(Blocks.ProblemsOf(row)); return Blocks.Describe(row); }
        string Only(BlockRow row) => Assert.Single(Blocks.ProblemsOf(row));
        Assert.Equal("When the conversation Lost ends, start the conversation Other", Words(When("talk-ends", "Lost", Start("Other"))));
        Assert.Equal("When a conversation begins, if the conversation open is not Lost, write to the log",
            Words(When("talk-begins", "", Say("x")) with { And = [new("talk:open", "", "ne", "Lost")] }));
        Assert.All(OneOfEach(), row => { Assert.Empty(Blocks.ProblemsOf(row)); Assert.Equal(RowBadge.Preview, Blocks.BadgeOf(row)); });
        Assert.Contains("Name the conversation", Only(When("saved", "", Start(""))));
        Assert.Contains("letters and digits", Only(When("saved", "", Start("lost sword"))));
        Assert.Contains("letters and digits", Only(When("talk-ends", "lost sword", Say("x"))));
        Assert.Contains("name the conversation, or none", Only(When("saved", "", Say("x")) with { And = [new("talk:open", "", "eq", "")] }));
    }

    [Fact]
    public void WhatComesAfterOneIsInsideItAndTheScriptItImportsIsThere()
    {
        Talk("Lost", "test-field");
        Blocks.Save(Project, [When("saved", "", Start("Lost"), Say("a"), Start("Lost"))]);
        Assert.Contains("""
              startTalk("Lost", () => {
                log.info(`a`);
                startTalk("Lost");
              });
            """.ReplaceLineEndings("\n"), File.ReadAllText(Blocks.GeneratedPath(Project)));
        Assert.Contains($"import {{ talks }} from \"./{OwnTalks.Generated}\";", File.ReadAllText(Blocks.HelpersPath(Project)));
        Assert.True(File.Exists(OwnTalkScript.Path(Project)));
        // (the script that starts it asks for what that needs)
        Assert.Contains("state.write", ModScripts.Permissions(Project));
        // Without one nothing of this is in the code; and one that is not made yet leaves a script to import all the same.
        Assert.DoesNotContain("talks", Blocks.Compile([When("saved", "", Say("x"))]).Whole());
        Directory.Delete(Path.Combine(ModOverlay.Path(Project), OwnTalks.Folder), true);
        File.Delete(OwnTalkScript.Path(Project));
        Blocks.Save(Project, [When("talk-begins", "", Say("x"))]);
        Assert.True(File.Exists(OwnTalkScript.Path(Project)));
    }

    [Fact]
    public void OneThatCannotStartIsSaidWithTheRule()
    {
        Talk("Lost", "test-field", "second-field");
        Talk("Quiet");
        OwnTalks.Save(Project, "Half", new OwnTalk { Steps = [new() { Id = 1, Do = TalkDo.Say }], Maps = ["test-field"] });
        List<string> Notes(BlockRow row, params BlockRow[] others) => Blocks.TalkNotes(row, [row, .. others], () => BlockTalk.Of(Project));
        string Note(BlockRow row, params BlockRow[] others) => Assert.Single(Notes(row, others));
        BlockRow If(BlockRow row, params BlockCondition[] and) => row with { And = [.. and] };
        static BlockCondition Map(string op, string map) => new("map:file", "", op, map);

        Assert.Contains("no conversation called None", Note(When("saved", "", Start("None"))));
        Assert.Contains("no conversation called None, so this rule never runs", Note(When("talk-ends", "None", Say("x"))));
        Assert.Contains("no conversation called None, so it is never open", Note(If(When("saved", "", Say("x")), new BlockCondition("talk:open", "", "eq", "None"))));
        Assert.Contains("Half is not finished, so it does not start", Note(When("saved", "", Start("Half"))));
        Assert.Contains("\"Can start by itself in\" in the Forge tab", Note(When("saved", "", Start("Quiet"))));
        // One that only has to be heard needs no map.
        Assert.Empty(Notes(When("talk-ends", "Quiet", Say("x"))));
        Assert.Empty(Notes(When("talk-ends", "", Say("x"))));
        // A rule that is never where the conversation can start.
        Assert.Contains("this rule never runs there", Note(When("map", "other-field", Start("Lost"))));
        Assert.Contains("this rule never runs there", Note(If(When("saved", "", Start("Lost")), Map("eq", "other-field"))));
        Assert.Contains("this rule never runs there", Note(If(When("saved", "", Start("Lost")), Map("ne", "test-field"), Map("ne", "second-field"))));
        Assert.Contains("this rule never runs there", Note(If(When("saved", "", Start("Lost")), BlockCondition.Of("any", Map("eq", "a"), Map("eq", "b")))));
        Assert.Empty(Notes(If(When("saved", "", Start("Lost")), Map("ne", "test-field"))));
        Assert.Empty(Notes(If(When("saved", "", Start("Lost")), BlockCondition.Of("any", Map("eq", "other-field"), new BlockCondition("link:rupees", "", "gt", "1")))));
        Assert.Empty(Notes(When("map", "other-field", new BlockAction("travel", Name: "test-field"), Start("Lost"))));
        // The name a function is given is checked with the rule that gives it.
        var function = Blocks.NewFunction("tell") with { Inputs = [new BlockInput("which", "")], Then = [Start("{which}")] };
        Assert.Empty(Notes(function));
        Assert.Contains("Quiet cannot start by itself", Note(When("saved", "", new BlockAction("run", Name: "tell", Inputs: new() { ["which"] = "Quiet" })), function));
        // They are said when the blocks are saved too, a damage rule's as well, and the rule is made all the same.
        var sync = Blocks.Save(Project, [When("saved", "", Start("Quiet"))], [Blocks.NewRule() with { Then = [Start("None")] }]);
        Assert.Equal(2, sync.Code.Warnings.Count);
        Assert.Contains("startTalk(\"Quiet\")", sync.Code.Text);
    }

    [Fact]
    public void ANewNameIsTakenWhereverABoxHoldsAConversationAndNowhereElse()
    {
        var function = Blocks.NewFunction("tell") with { Inputs = [new BlockInput("which", "Lost"), new BlockInput("other", "Lost")], Then = [Start("{which}"), Say("{other}")] };
        var rows = new List<BlockRow>
        {
            function,
            When("talk-begins", "Lost", Say("Lost")) with { And = [BlockCondition.Of("any", new("talk:open", "", "eq", "Lost"), new("talk:name", "", "ne", "Lost"), new("map:file", "", "eq", "Lost"))] },
            When("map", "Lost", Start("Lost"), new BlockAction("cutscene", Name: "Lost"), new BlockAction("run", Name: "tell", Inputs: new() { ["which"] = "Lost", ["other"] = "Lost" })),
        };
        Blocks.Save(Project, rows, [Blocks.NewRule() with { Then = [Start("Lost")] }]);
        Assert.True(Blocks.NamesTalk(Project, "Lost"));
        Assert.NotNull(Blocks.RenameTalks(Project, new Dictionary<string, string> { ["Lost"] = "Found" }));
        var kept = Blocks.Read(Project);
        Assert.Equal(["Found", "Lost"], kept.Rows[0].AllInputs.Select(input => input.Value));
        Assert.Equal(["Found", "Found", "Lost"], Blocks.Tests(kept.Rows[1].And).Select(test => test.Value));
        Assert.Equal(("Found", "Lost"), (kept.Rows[1].When.Arg, kept.Rows[1].Then[0].Text));
        Assert.Equal(["Found", "Lost", "tell"], kept.Rows[2].Then.Select(action => action.Name));
        Assert.Equal("Lost", kept.Rows[2].When.Arg);
        Assert.Equal(["Found", "Lost"], kept.Rows[2].Then[2].Inputs!.OrderBy(input => input.Value).Select(input => input.Value));
        Assert.Equal("Found", kept.AllRules[0].AllThen[0].Name);
        Assert.Null(Blocks.RenameTalks(Project, new Dictionary<string, string> { ["Lost"] = "Other" }));
        // A conversation can be called none; the condition's none is that none is open.
        Blocks.Save(Project, [When("talk-ends", "none", Say("x")) with { And = [new("talk:open", "", "eq", "none")] }]);
        Blocks.RenameTalks(Project, new Dictionary<string, string> { ["none"] = "Some" });
        var row = Assert.Single(Blocks.Read(Project).Rows);
        Assert.Equal(("Some", "none"), (row.When.Arg, row.And[0].Value));
    }

    [LongshotFact]
    public void ARuleStartsOneAndGoesOnAfterItInLongshotsFakeGame()
    {
        Talk("Lost", "test-field");
        Talk("Other", "test-field");
        var function = Blocks.NewFunction("tell") with { Inputs = [new BlockInput("which", "")], Then = [Start("{which}"), Say("told {which}")] };
        var next = When("talk-ends", "Lost", Start("Other")) with { And = [new("flag", "Next", "true", "")] };
        Blocks.Save(Project, [.. OneOfEach(), function, next, When("flag", "Last", Start("Other")), When("flag", "Run", new BlockAction("run", Name: "tell", Inputs: new() { ["which"] = "Other" }))]);
        var check = ScriptCheck.Run(LongshotFactAttribute.Program(), Project, "local/test");
        Assert.True(check.Ran && check.Ok, string.Join("; ", check.Problems.Select(item => $"{item.File}:{item.Line} {item.Text}")));
        FakeGame.Run(LongshotFactAttribute.Program(), Project, $$"""
            const lost = "{{OwnTalks.Key(Project, "Lost")}}", other = "{{OwnTalks.Key(Project, "Other")}}";
            const begin = async (game, map = "test-field") => {
              game.enterMap(map).setPlayer({ position: { x: 0, y: 0, z: 0 }, life: 12, maxLife: 12 });
              for (const flag of ["Ask", "Chain", "Look", "Run", "Last"]) game.setFlag(flag, 0, { kind: "int" });
              game.setFlag("Next", false);
              for (const key of [lost, other]) { game.setFlag(`${key}_Go`, false); game.setFlag(`${key}_At`, 0, { kind: "int" }); }
              await game.frames(5);
            };
            let n = 0;
            const flag = async (game, name) => { game.setFlag(name, ++n); await game.frames(6); };
            // What the game does with one: its first step takes the flag back, its last says that it is over.
            const opens = async (game, key) => { game.setState({ mode: "movie" }); game.setFlag(`${key}_Go`, false); game.setFlag(`${key}_At`, 1); await game.frames(5); };
            const closes = async (game, key) => { game.setFlag(`${key}_At`, 2); game.setState({ mode: "play" }); await game.frames(5); };
            const said = (game) => game.logs.map((l) => l.text).filter((t) => t !== "my script started").join("; ");
            export default {
              "what is after it waits for its end": { fake: true, run: async (game, assert) => {
                await begin(game);
                await flag(game, "Look");
                await flag(game, "Ask");
                assert.equal(!!game.flag(`${lost}_Go`), true, said(game));
                await opens(game, lost);
                await flag(game, "Look");
                assert.equal(said(game), "none is open; asked; Lost begins, Lost open; Lost is open");
                await closes(game, lost);
                assert.equal(said(game), "none is open; asked; Lost begins, Lost open; Lost is open; Lost ends, then none; after Lost");
              } },
              "one after the other": { fake: true, run: async (game, assert) => {
                await begin(game);
                await flag(game, "Chain");
                await opens(game, lost);
                await closes(game, lost);
                await game.frames(10, { dt: 0.1 });
                assert.equal(!!game.flag(`${other}_Go`), true, said(game));
                await opens(game, other);
                await closes(game, other);
                assert.equal(said(game), "Lost begins, Lost open; Lost ends, then none; Other begins, Other open; Other ends; after both");
              } },
              "the end of one starts the next": { fake: true, run: async (game, assert) => {
                await begin(game);
                game.setFlag("Next", true);
                await flag(game, "Ask");
                await opens(game, lost);
                await closes(game, lost);
                assert.equal(!!game.flag(`${other}_Go`), true, said(game));
              } },
              "a flag of its last step starts the next": { fake: true, run: async (game, assert) => {
                await begin(game);
                await opens(game, lost);
                game.setFlag("Last", 1); await game.frames(1);
                await closes(game, lost);
                assert.equal(!!game.flag(`${other}_Go`), true, said(game));
              } },
              "one that a person says is heard too": { fake: true, run: async (game, assert) => {
                await begin(game, "other-field");
                await opens(game, other);
                await closes(game, other);
                assert.equal(said(game), "Other begins, Other open; Other ends");
              } },
              "a refused one ends the rule": { fake: true, run: async (game, assert) => {
                await begin(game, "other-field");
                await flag(game, "Ask");
                assert.equal(said(game), 'asked; The conversation "Lost" does not start: it can start in test-field, and this is other-field.');
              } },
              "the title screen ends the rule": { fake: true, run: async (game, assert) => {
                await begin(game);
                await flag(game, "Ask");
                await opens(game, lost);
                game.toTitle();
                await game.frames(5);
                game.enterMap("test-field");
                await game.frames(10);
                assert.ok(said(game).includes("Lost begins") && !said(game).includes("after Lost"), said(game));
              } },
              "a function is given which": { fake: true, run: async (game, assert) => {
                await begin(game);
                await flag(game, "Run");
                await opens(game, other);
                await closes(game, other);
                assert.equal(said(game), "Other begins, Other open; Other ends; told Other");
              } },
            };
            """);
    }
}
