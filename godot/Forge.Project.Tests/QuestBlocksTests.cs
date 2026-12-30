using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

/// <summary>The mod's own quests in blocks: hearing one get to a step, asking where it is, and moving it on.</summary>
[Trait("Area", "Blocks")]
public sealed class QuestBlocksTests : IDisposable
{
    readonly TempFolder _root = new("forge-quest-blocks");
    string Project => _root.Path;

    public void Dispose() => _root.Dispose();

    static BlockRow When(string kind, string arg, params BlockAction[] then) => Blocks.NewRow(kind, arg, null) with { Then = [.. then] };
    static BlockRow At(string quest, string? step, params BlockAction[] then) => When("quest", quest, then) with { When = new BlockTrigger("quest", quest, step) };
    static BlockAction Say(string text) => Blocks.Log(text);
    static BlockAction Move(string quest, string step) => new("quest", step, quest);
    static BlockCondition Is(string quest, string op, string step = "") => new("quest", quest, op, step);

    static OwnQuest Errand() => new()
    {
        Key = "SubEvent_FTest", Title = "The Errand", End = "It was done.",
        Steps = [new() { Id = "Seek", Text = "Wren lost her hat.", Next = "Look." }, new() { Id = "Found", Text = "It was in the tree.", Next = "Take it." }, new() { Id = "Thanks", Text = "She has it.", Next = "Listen." }],
    };

    [Fact]
    public void TheySayWhatTheyDoAndWhatIsMissing()
    {
        string Words(BlockRow row) { Assert.Empty(Blocks.ProblemsOf(row)); Assert.Equal(RowBadge.Preview, Blocks.BadgeOf(row)); return Blocks.Describe(row); }
        string Only(BlockRow row) => Assert.Single(Blocks.ProblemsOf(row));
        Assert.Equal("When Errand gets to Found, write to the log", Words(At("Errand", "Found", Say("x"))));
        Assert.Equal("When Errand is done, write to the log", Words(At("Errand", OwnQuests.Done, Say("x"))));
        Assert.Equal("When a quest gets to a step, write to the log", Words(At("", null, Say("{quest:name} {quest:step}"))));
        Assert.Equal("When Link gets an item, if the quest Errand is before Found, move the quest Errand on to Found",
            Words(When("item", "", Move("Errand", "Found")) with { And = [Is("Errand", "before", "Found")] }));
        Assert.Equal("When Link gets an item, if the quest Errand is not begun yet, end the quest Errand",
            Words(When("item", "", Move("Errand", OwnQuests.Done)) with { And = [Is("Errand", "notStarted")] }));
        Assert.Contains("choose the quest", Only(When("saved", "", Move("", ""))), StringComparison.OrdinalIgnoreCase);
        Assert.Contains("choose a step", Only(When("saved", "", Move("Errand", ""))), StringComparison.OrdinalIgnoreCase);
        Assert.Contains("choose a step", Only(When("saved", "", Say("x")) with { And = [Is("Errand", "at")] }), StringComparison.OrdinalIgnoreCase);
        Assert.Contains("choose the quest", Only(At("", "Found", Say("x"))), StringComparison.OrdinalIgnoreCase);
        // The question's words are the ones a conversation has, and every one of them is asked.
        Assert.Equal(Enum.GetNames<QuestWhen>().Order(StringComparer.OrdinalIgnoreCase), QuestBlocks.Asks.Select(ask => ask.Op).Order(StringComparer.OrdinalIgnoreCase), StringComparer.OrdinalIgnoreCase);
        // A step has to be named, and an input can be any quest.
        var function = Blocks.NewFunction("on") with { Inputs = [new BlockInput("which", "")] };
        Assert.Contains("no steps to choose from", Only(function with { Then = [Move("{which}", "Found")] }));
        Assert.Empty(Blocks.ProblemsOf(function with { Then = [Move("{which}", OwnQuests.Done)] }));
    }

    [Fact]
    public void TheCodeAsksTheScriptOfTheQuestsWhichIsThere()
    {
        OwnQuests.Save(Project, "Errand", Errand());
        Blocks.Save(Project, [At("Errand", "Found", Say("a")), At("Errand", null, Say("b")), At("", OwnQuests.Done, Say("c")),
            When("saved", "", Move("Errand", "Thanks"), Move("Errand", OwnQuests.Done)) with { And = [Is("Errand", "after", "Seek"), Is("Errand", "done")] }]);
        string code = File.ReadAllText(Blocks.GeneratedPath(Project));
        foreach (string line in new[] { "quests.onStep(\"Errand\", \"Found\", ", "quests.onStep(\"Errand\", \"\", ", "quests.onStep(\"\", \"done\", ", "quests.advance(\"Errand\", \"Thanks\");", "quests.complete(\"Errand\");",
            "quests.is(\"Errand\", \"after\", \"Seek\")", "quests.is(\"Errand\", \"done\")" })
            Assert.Contains(line, code);
        Assert.Contains($"import {{ quests }} from \"./{OwnQuests.Generated}\";", code);
        Assert.True(File.Exists(OwnQuestScript.Path(Project)));
        Assert.Contains("state.write", ModScripts.Permissions(Project));
        Assert.DoesNotContain("quests", Blocks.Compile([When("saved", "", Say("x"))]).Whole());
        // A step is kept only where there is one.
        Assert.Equal(new[] { "Found", null, "done", null }, Blocks.Read(Project).Rows.Select(row => row.When.Step));
        Assert.DoesNotContain("step", Blocks.Serialize([When("saved", "", Say("x"))]));
    }

    [Fact]
    public void ARuleWithAQuestTheProjectHasNotGotIsSaidAndLeftOut()
    {
        OwnQuests.Save(Project, "Errand", Errand());
        var half = Errand();
        (half.Key, half.Title) = ("SubEvent_FHalf", "");
        OwnQuests.Save(Project, "Half", half);
        string Problem(BlockRow row, params BlockRow[] others)
        {
            var sync = Blocks.Save(Project, [row, .. others]);
            string said = Assert.Single(sync.Code.Problems[0]);
            Assert.DoesNotContain("quests.", string.Join("\n", File.ReadAllLines(Blocks.GeneratedPath(Project)).Where(line => !line.StartsWith("import", StringComparison.Ordinal))));
            var warnings = new List<string>();
            Blocks.ExportWarnings(Project, warnings);
            Assert.Contains(warnings, line => line.Contains("is left out. " + said));
            return said;
        }
        Assert.Contains("no quest called Other", Problem(At("Other", null, Say("x"))));
        Assert.Contains("no quest called Other", Problem(When("saved", "", Say("x")) with { And = [Is("Other", "done")] }));
        Assert.Contains("Half is not finished", Problem(When("saved", "", Move("Half", "Found"))));
        Assert.Contains("has no step Lost any more", Problem(When("saved", "", Move("Errand", "Lost"))));
        Assert.Contains("has no step Lost any more", Problem(At("Errand", "Lost", Say("x"))));
        Assert.Contains("has no step Lost any more", Problem(When("saved", "", Say("x")) with { And = [Is("Errand", "at", "Lost")] }));
        // A function is given one by the rule that runs it, and a damage rule moves one too.
        var function = Blocks.NewFunction("finish") with { Inputs = [new BlockInput("which", "")], Then = [Move("{which}", OwnQuests.Done)] };
        BlockRow Run(string quest) => When("saved", "", new BlockAction("run", Name: "finish", Inputs: new() { ["which"] = quest }));
        Assert.Contains("no quest called Other", Assert.Single(Blocks.Save(Project, [Run("Other"), function]).Code.Problems[0]));
        Assert.Empty(Blocks.Save(Project, [Run("Errand"), function]).Code.Problems.SelectMany(said => said));
        Assert.Contains("no quest called Other", Assert.Single(Blocks.Save(Project, [], [Blocks.NewRule() with { Then = [Move("Other", "done")] }]).Code.Problems[0]));
        // The step a question needs no more is not asked for.
        Assert.Empty(Blocks.Save(Project, [When("saved", "", Say("x")) with { And = [Is("Errand", "done", "Lost")] }]).Code.Problems[0]);
    }

    [Fact]
    public void ANewNameIsTakenInEveryBoxOfAQuestAndADeletedOneIsSaid()
    {
        OwnQuests.Save(Project, "Errand", Errand());
        var function = Blocks.NewFunction("finish") with { Inputs = [new BlockInput("which", "Errand")], Then = [Move("{which}", OwnQuests.Done)] };
        Blocks.Save(Project,
        [
            At("Errand", "Found", Say("Errand")), When("map", "Errand", Move("Errand", "Found"), new BlockAction("run", Name: "finish", Inputs: new() { ["which"] = "Errand" })) with
                { And = [BlockCondition.Of("any", Is("Errand", "done"), new("flag", "Errand", "true", ""))] }, function,
        ], [Blocks.NewRule() with { Then = [Move("Errand", OwnQuests.Done)] }]);
        Assert.Contains("a rule in Blocks", OwnQuestUsers.Of(Project, "Errand"));

        string was = OwnQuests.File(Project, "Errand"), now = OwnQuests.File(Project, "Hat");
        File.Move(was, now);
        var outcome = ModFileChanges.Moved(Project, [("mod/quests/Errand.json", "mod/quests/Hat.json")], null);
        Assert.Contains(outcome.Done, line => line == "Your blocks follow the new name.");
        var kept = Blocks.Read(Project);
        Assert.Equal(("Hat", "Found", "Errand"), (kept.Rows[0].When.Arg, kept.Rows[0].When.Step, kept.Rows[0].Then[0].Text));
        Assert.Equal(("Errand", "Hat", "Hat"), (kept.Rows[1].When.Arg, kept.Rows[1].Then[0].Name, kept.Rows[1].Then[1].Inputs!["which"]));
        Assert.Equal(["Hat", "Errand"], Blocks.Tests(kept.Rows[1].And).Select(test => test.Arg));
        Assert.Equal("Hat", kept.Rows[2].AllInputs[0].Value);
        Assert.Equal("Hat", kept.AllRules[0].AllThen[0].Name);
        Assert.Contains("quests.advance(\"Hat\", \"Found\")", File.ReadAllText(Blocks.GeneratedPath(Project)));

        File.Delete(now);
        outcome = ModFileChanges.Deleted(Project, ["mod/quests/Hat.json"]);
        Assert.Contains(outcome.Problems, problem => problem.Why.Contains("a rule in Blocks still asks for it"));

        // Blocks that cannot be read are left as they are, and said.
        OwnQuests.Save(Project, "New", Errand());
        File.WriteAllText(Blocks.Path(Project), "{ \"Hat\" ");
        outcome = ModFileChanges.Moved(Project, [("mod/quests/Hat.json", "mod/quests/New.json")], null);
        Assert.Contains(outcome.Problems, problem => problem.Why.Contains("still has the old name"));
        Assert.Equal("{ \"Hat\" ", File.ReadAllText(Blocks.Path(Project)));
    }

    [LongshotFact]
    public void ARuleHearsAsksAndMovesInLongshotsFakeGame()
    {
        OwnQuests.Save(Project, "Errand", Errand());
        BlockRow On(string flag, params BlockAction[] then) => When("flag", flag, then) with { If = new ValueCondition("true", "") };
        BlockRow Asks(string op, string step = "") => On("Look", Say($"{op} {step}".Trim())) with { And = [Is("Errand", op, step)] };
        var finish = Blocks.NewFunction("finish") with { Inputs = [new BlockInput("which", "")], Then = [Move("{which}", OwnQuests.Done)] };
        var sync = Blocks.Save(Project,
        [
            At("Errand", "Found", Say("told {quest:step} from {quest:previous} of {quest:name}")), At("", null, Say("any {quest:step}")), At("Errand", OwnQuests.Done, Say("over")),
            On("Begin", Move("Errand", "Found")), On("End", new BlockAction("run", Name: "finish", Inputs: new() { ["which"] = "Errand" })), finish,
            Asks("notStarted"), Asks("before", "Thanks"), Asks("at", "Found"), Asks("after", "Seek"), Asks("done"),
        ]);
        Assert.Empty(sync.Code.Problems.SelectMany(said => said));
        var check = ScriptCheck.Run(LongshotFactAttribute.Program(), Project, "local/test");
        Assert.True(check.Ran && check.Ok, string.Join("; ", check.Problems.Select(item => $"{item.File}:{item.Line} {item.Text}")));
        FakeGame.Run(LongshotFactAttribute.Program(), Project, $$"""
            const KEY = "SubEvent_FTest", STEP = `Step_${KEY}`, NAMES = ["NotReady", "Ready", "Seek", "Found", "Thanks", "Complete"];
            const VALUES = [1471695344, 398436934, {{Murmur3.Hash32("Seek")}}, {{Murmur3.Hash32("Found")}}, {{Murmur3.Hash32("Thanks")}}, 1275749364];
            const held = (game) => NAMES[VALUES.indexOf(Number(game.flag(STEP)) >>> 0)];
            const hold = (game, step) => game.setFlag(STEP, VALUES[NAMES.indexOf(step)], { kind: "enum" });
            const leaves = (game, at) => game.flag(`${KEY}_Leave_${NAMES[at]}`) === 1;
            // What the game does with a quest: it leaves a step for the next while its flag is on.
            const run = async (game, frames) => {
              for (let i = 0; i < frames; i++) {
                let at = NAMES.indexOf(held(game));
                if (at === 0) hold(game, "Ready");
                else if (at < 5 && leaves(game, at)) { do at++; while (at < 5 && leaves(game, at)); hold(game, NAMES[at]); }
                await game.frames(1);
              }
            };
            const turn = async (game, name) => {
              const from = game.logs.length;
              game.setFlag(name, true); await run(game, 60);
              game.setFlag(name, false); await run(game, 5);
              return game.logs.slice(from).map((l) => l.text).join("; ");
            };
            export default {
              "a rule moves it, hears it and asks where it is": { fake: true, run: async (game, assert) => {
                hold(game, "NotReady");
                for (const step of NAMES.slice(1, 5)) game.setFlag(`${KEY}_Leave_${step}`, 0, { kind: "bool" });
                for (const step of NAMES.slice(2, 5)) for (const what of ["At", "From"]) game.setFlag(`${KEY}_${what}_${step}`, 0, { kind: "bool" });
                for (const flag of [`${KEY}_Done`, "UI_IsFinishChallengeMenuOpenEvent", "UI_IsOpenChallengeMenuOnce"]) game.setFlag(flag, 0, { kind: "bool" });
                for (const flag of ["Begin", "Look", "End"]) game.setFlag(flag, false);
                game.enterMap("KokiriForest_Child", { age: "child" }).setPlayer({ position: { x: -20, y: 111, z: 9 }, life: 12 });
                await run(game, 200);
                assert.equal(await turn(game, "Look"), "notStarted; before Thanks");
                assert.equal(await turn(game, "Begin"), "told Found from not begun of Errand; any Found");
                assert.equal(await turn(game, "Look"), "before Thanks; at Found; after Seek");
                assert.equal(await turn(game, "Begin"), "");
                assert.equal(await turn(game, "End"), "any done; over");
                assert.equal(held(game), "Complete");
                assert.equal(await turn(game, "Look"), "after Seek; done");
              } },
            };
            """);
    }
}
