using OcarinaForge.Project;
using Xunit;

namespace OcarinaForge.Project.Tests;

/// <summary>Boxes of several names: rules for any or all of some actors, the condition on them, and functions whose inputs are lists.</summary>
[Trait("Area", "Blocks")]
public sealed class BlockListsTests : IDisposable
{
    readonly string _project = Path.Combine(Path.GetTempPath(), "block-lists-" + Guid.NewGuid().ToString("N"));

    public BlockListsTests() => Directory.CreateDirectory(Path.Combine(_project, "mod"));

    public void Dispose()
    {
        try { Directory.Delete(_project, true); }
        catch (IOException) { }
    }

    const string Two = "Enemy_Octorok, Enemy_Keese";
    static readonly ValueCondition Any = new("any", "0");
    static BlockRow On(string kind, string arg, params BlockAction[] then) => new(new BlockTrigger(kind, arg), Any, [], [.. then]);
    static BlockRow Fallen(string arg, string? which, params BlockAction[] then) => new(new BlockTrigger("died", arg, null, which), Any, [], [.. then]);
    static BlockRow Function(string name, BlockInput[] inputs, params BlockAction[] then) => On("function", name, then) with { Inputs = [.. inputs] };
    static BlockAction Give(string name, params (string Name, string Value)[] inputs) => new("run", Name: name) { Inputs = inputs.ToDictionary(input => input.Name, input => input.Value) };
    static BlockAction Flag(string name, string value = "1") => new("set-flag", Name: name, Number: value);
    static BlockCondition Defeated(string arg, string op = "all") => new("defeated", arg, op, "");
    static string Said(params BlockRow[] rows) => string.Join("\n", Blocks.AllProblems(rows).SelectMany(problems => problems));
    static string Code(params BlockRow[] rows)
    {
        Assert.Equal("", Said(rows));
        return Blocks.Compile(rows).Text;
    }

    // ---- what a rule waits for ----

    [Fact]
    public void ARuleRunsForAnyOrForAllOfSeveralActors()
    {
        // One name is what it always was.
        string one = Code(Fallen("Enemy_Octorok", null, Flag("A")));
        Assert.Contains("actors.died.on((e) => {", one);
        Assert.Contains("{ file: \"Enemy_Octorok\" }", one);
        Assert.Equal(one, Code(Fallen("Enemy_Octorok", "any", Flag("A"))));

        string any = Code(Fallen(Two, "any", Flag("A")));
        Assert.Contains("[\"Enemy_Octorok\", \"Enemy_Keese\"].includes(e.file)", any);
        Assert.DoesNotContain("{ file:", any);

        var rows = new[] { Fallen(Two, "all", Flag("A")) };
        Assert.Contains("allDefeated([\"Enemy_Octorok\", \"Enemy_Keese\"], (e) => {", Code(rows));
        Assert.Contains("export function allDefeated(", Blocks.Compile(rows).Helpers);
        Assert.Contains("from \"longshot/actors\"", Blocks.Compile(rows).Helpers);
        // One actor's file can be of several placed: all of them is a rule too.
        Assert.Contains("allDefeated([\"Enemy_Octorok\"], ", Code(Fallen("Enemy_Octorok", "all", Flag("A"))));
        Assert.DoesNotContain("allDefeated", Blocks.Compile([Fallen(Two, "any", Flag("A"))]).Helpers);
    }

    [Fact]
    public void AllOfNoneAndANameThatIsNoneAreSaid()
    {
        Assert.Contains("Name the actors that all have to be defeated", Said(Fallen("", "all", Flag("A"))));
        Assert.Contains("An actor's file has letters", Said(Fallen("Enemy_Octorok, no name", "any", Flag("A"))));
        Assert.Contains("At most 32 names", Said(Fallen(string.Join(", ", Enumerable.Range(0, 33).Select(n => "Enemy_" + n)), "any", Flag("A"))));
        Assert.Equal("", Said(Fallen("", null, Flag("A"))));
    }

    [Fact]
    public void ItsCardSaysWhichItWaitsFor()
    {
        Assert.Equal("When Enemy_Octorok or Enemy_Keese is defeated", Blocks.NameOf(Fallen(Two, "any")));
        Assert.Equal("When Enemy_Octorok and Enemy_Keese are all defeated", Blocks.NameOf(Fallen(Two, "all")));
        Assert.Equal("When every Enemy_Octorok is defeated", Blocks.NameOf(Fallen("Enemy_Octorok", "all")));
        Assert.Equal("When Enemy_Octorok is defeated", Blocks.NameOf(Fallen("Enemy_Octorok", null)));
        Assert.Equal("When an actor is defeated", Blocks.NameOf(Fallen("", "all")));
        // Its words follow in the rule's own sentence, and a function's name is not split.
        Assert.Contains("Enemy_Octorok or Enemy_Keese", Blocks.Describe(Fallen(Two, "any", Flag("A"))));
    }

    [Fact]
    public void EveryTriggerOfAnActorAnItemAMapOrAnAreaTakesSeveral()
    {
        foreach (var when in BlockEvents.All)
            Assert.Equal(when.Arg is "actor" or "item" or "map" or "area", when.TakesList);
        foreach (var when in BlockEvents.All.Where(when => when.TakesList))
        {
            string names = when.Arg switch { "actor" => Two, "item" => when.Kind == "item-used" ? ":Bomb, :Nut" : "Item_Bomb, Item_DekuNut", "map" => "KokiriForest_Child, HyruleField_Child", _ => "Gate, Yard" };
            string code = Code(On(when.Kind, names, Flag("A")));
            foreach (string name in Blocks.NamesOf(names)) Assert.Contains($"\"{name.TrimStart(':')}\"", code);
        }
        // A trigger area has a listener of its own.
        Assert.Contains("for (const one of [\"Gate\", \"Yard\"]) areas.onEnter(one, (e) => {", Code(On("enter", "Gate, Yard", Flag("A"))));
        // A name given twice is one: its rule runs once.
        Assert.Equal(1, Code(On("enter", "Gate, Gate", Flag("A"))).Split("areas.onEnter(\"Gate\", (e)").Length - 1);
        Assert.DoesNotContain("for (const one of", Code(On("enter", "Gate, Gate", Flag("A"))));
    }

    // ---- the condition ----

    [Fact]
    public void AConditionAsksWhetherActorsAreDefeated()
    {
        BlockRow With(string arg, string op) => On("map", "", Flag("A")) with { And = [Defeated(arg, op)] };
        foreach (string op in new[] { "all", "any", "notAll", "none" })
            Assert.Contains($"defeated(\"{op}\", [\"Enemy_Octorok\", \"Enemy_Keese\"])", Code(With(Two, op)));
        Assert.Contains("name the actors", Said(With("", "all")));
        Assert.Contains("letters, digits and _ only", Said(With("no name", "all")));
        Assert.Equal("Enemy_Octorok and Enemy_Keese are all defeated", Blocks.Words(Defeated(Two)));
        Assert.Equal("every Enemy_Octorok is defeated", Blocks.Words(Defeated("Enemy_Octorok")));
        Assert.Equal("none of Enemy_Octorok and Enemy_Keese is defeated", Blocks.Words(Defeated(Two, "none")));
    }

    // ---- functions ----

    static readonly BlockInput Enemies = new("enemies", "", "actor"), Doors = new("doors", "", "flag");

    /// <summary>What the owner asked for: a function that ends any encounter, once all of its enemies are gone.</summary>
    static BlockRow Finish => Function("finish encounter", [Enemies, Doors], Flag("{doors}"), Blocks.Log("Done with {enemies}")) with { And = [Defeated("{enemies}")] };

    [Fact]
    public void AFunctionTakesAListAndDoesItsActionsForEach()
    {
        var rule = Fallen(Two, "any", Give("finish encounter", ("enemies", Two), ("doors", "Door_A, Door_B")));
        string code = Code(rule, Finish);
        Assert.Contains("function finishEncounter(enemies: string[], doors: string[])", code);
        Assert.Contains("defeated(\"all\", enemies)", code);
        Assert.Contains("for (const one of doors) ", code);
        Assert.Contains("${enemies.join(\", \")}", code);
        Assert.Contains("finishEncounter([\"Enemy_Octorok\", \"Enemy_Keese\"], [\"Door_A\", \"Door_B\"]);", code);
    }

    [Fact]
    public void AListIsPassedOnWholeAndWithOthers()
    {
        var outer = Function("both", [Enemies, new("boss", "Enemy_Stalfos")], Give("finish encounter", ("enemies", "{enemies}, {boss}"), ("doors", "Door_A")),
            Give("finish encounter", ("enemies", "{enemies}"), ("doors", "Door_B")));
        string code = Code(On("map", "", Give("both", ("enemies", Two))), outer, Finish);
        Assert.Contains("finishEncounter([...enemies, boss], [\"Door_A\"]);", code);
        Assert.Contains("finishEncounter(enemies, [\"Door_B\"]);", code);
        // What the event brought can be one of the list.
        Assert.Contains("finishEncounter([\"Enemy_Keese\", e.file], ", Code(Fallen("", null, Give("finish encounter", ("enemies", "Enemy_Keese, {actor:file}"), ("doors", "Door_A"))), Finish));
    }

    [Fact]
    public void TwoListsInOneActionAndATestOfAList()
    {
        // Each of one with each of the other; a flag has to be so for every one, and a map is one of them.
        var function = Function("f", [Doors, new("maps", "", "map")], Flag("{doors}")) with
            { And = [new("flag", "{doors}", "true", ""), new("map:file", "", "eq", "{maps}"), new("map:file", "", "ne", "{maps}")] };
        string code = Code(On("map", "", Give("f", ("doors", "A, B"), ("maps", "KokiriForest_Child"))), function);
        Assert.Contains("doors.every((one) => ", code);
        Assert.Contains("maps.some((one) => ", code);
        Assert.Contains("!maps.some((one) => ", code);
        // An input called one leaves the name to it.
        Assert.Contains("for (const one2 of doors) ", Code(On("map", "", Give("g", ("doors", "A"), ("one", "5"))),
            Function("g", [Doors, new("one")], Flag("{doors}", "{one}"))));
    }

    [Fact]
    public void WhatAListIsGivenIsCheckedOneByOne()
    {
        string Given(string enemies, string doors) => Said(On("map", "", Give("finish encounter", ("enemies", enemies), ("doors", doors))), Finish);
        Assert.Equal("", Given(Two, "A"));
        Assert.Contains("Add actors or objects to enemies for finish encounter.", Given("", "A"));
        Assert.Contains("enemies for finish encounter: no name cannot be the name of an actor.", Given("Enemy_Keese, no name", "A"));
        Assert.Contains("at most 32 names", Given(string.Join(", ", Enumerable.Range(0, 33).Select(n => "E" + n)), "A"));
        Assert.Contains("write one name in each box", Given("Enemy_{actor:file}", "A"));
        // A list is not another kind of thing, nor a place to go to.
        Assert.Contains("enemies is a list of actors or objects, and is used as a flag", Said(Function("f", [Enemies], Flag("{enemies}"))));
        Assert.Contains("Link can be taken to only one", Said(Function("f", [new("maps", "", "map")], new BlockAction("travel", Name: "{maps}"))));
        Assert.Contains("cannot be the name of an actor", Said(Function("f", [Enemies with { Value = "no name" }], Blocks.Log("{enemies}"))));
        Assert.Contains("Choose what enemies is a list of", Said(Function("f", [Enemies with { List = "weather" }], Blocks.Log("{enemies}"))));
    }

    [Fact]
    public void AnInputBecomesAListAndOneValueAgain()
    {
        var made = Function("f", [new("amount", "1")], Blocks.Log("x"));
        var list = Blocks.InputAs(made, 0, "actor", [made]);
        // A name nobody chose says what it holds now, and a number is no actor.
        Assert.Equal(new BlockInput("actors", "", "actor"), Assert.Single(list.AllInputs));
        Assert.Equal(new BlockInput("amount", "", null), Assert.Single(Blocks.InputAs(list, 0, null, [list]).AllInputs));
        var named = Function("f", [new("foes", Two, "actor")], Blocks.Log("x"));
        Assert.Equal(new BlockInput("foes", "Enemy_Octorok", null), Assert.Single(Blocks.InputAs(named, 0, null, [named]).AllInputs));
        // One that is used keeps its name.
        var used = Function("f", [new("amount", "1")], Blocks.Log("{amount}"));
        Assert.Equal("amount", Blocks.InputAs(used, 0, "item", [used]).AllInputs[0].Name);
    }

    [Fact]
    public void RenamingAnInputOrAnOwnActorFollowsIntoLists()
    {
        var outer = Function("both", [Enemies], Give("finish encounter", ("enemies", "Enemy_Keese, {enemies}"), ("doors", "A")));
        var (rows, _) = Blocks.RenameInput([outer, Finish], [], 0, "enemies", "foes");
        Assert.Equal("Enemy_Keese, {foes}", rows[0].Then[0].Inputs!["enemies"]);
        Assert.Equal("{enemies}", rows[1].And[0].Arg);
        var (own, _) = Blocks.RenameInput([outer, Finish], [], 1, "enemies", "foes");
        Assert.Equal("{foes}", own[1].And[0].Arg);
        Assert.Equal("actor", own[1].AllInputs[0].List);
        Assert.Equal("Enemy_Keese, {enemies}", own[0].Then[0].Inputs!["foes"]);

        Blocks.Save(_project, [Fallen(":Bubble1, :Bubble2", "all", Flag("A")) with { And = [Defeated(":Bubble2, Enemy_Keese")] }], []);
        Assert.True(Blocks.NamesOwn(_project, "Bubble2"));
        Assert.False(Blocks.NamesOwn(_project, "Bubble"));
    }

    [Fact]
    public void ListsAreKeptInTheFileAndAnOlderFileReadsUnchanged()
    {
        BlockRow[] rows = [Fallen(Two, "all", Give("finish encounter", ("enemies", Two), ("doors", "A"))), Finish];
        Blocks.Save(_project, rows, []);
        var read = Blocks.Read(_project).Rows;
        Assert.Equal(rows[0].When, read[0].When);
        Assert.Equal(rows[1].AllInputs, read[1].AllInputs);
        string file = Path.Combine(ModOverlay.Path(_project), Blocks.Folder, Blocks.FileName);
        File.WriteAllText(file, """
            { "format": 10, "rows": [ { "when": { "kind": "died", "arg": "Enemy_Octorok" }, "if": { "op": "any", "value": "0" }, "and": [], "then": [ { "kind": "log", "text": "{actor:file}" } ] },
              { "when": { "kind": "function", "arg": "f" }, "if": { "op": "any", "value": "0" }, "and": [], "then": [ { "kind": "log", "text": "{n}" } ], "inputs": [ { "name": "n", "value": "1" } ] } ], "written": null, "rules": [], "tunings": [] }
            """);
        read = Blocks.Read(_project).Rows;
        Assert.Equal(new BlockTrigger("died", "Enemy_Octorok"), read[0].When);
        Assert.Equal(new BlockInput("n", "1"), Assert.Single(read[1].AllInputs));
    }

    // ---- in Longshot ----

    [LongshotFact]
    public void ListsPassLongshotsCheck()
    {
        // (only the mod's own items are waited for as Link uses them, and only those that do something then)
        foreach (string id in new[] { "StarBomb", "MoonDisc" })
        {
            OwnItems.Set(_project, id, OwnItems.From, "Item_Boomerang");
            OwnItems.Set(_project, id, OwnItemUse.Key, OwnItemUse.Yours);
        }
        BlockRow Each(BlockEvent when) => On(when.Kind, when.Kind == "item-used" ? ":StarBomb, :MoonDisc" : when.Arg switch { "actor" => Two, "item" => "Item_Bomb, Item_DekuNut", "map" => "KokiriForest_Child, HyruleField_Child", _ => "Gate, Yard" },
            Blocks.Log(string.Join(" ", when.Holes.Select(hole => "{" + hole + "}"))));
        var died = BlockEvents.For("died");
        var every = Function("every", [Enemies, Doors, new("items", "", "item"), new("maps", "", "map"), new("areas", "", "area")],
            Flag("{doors}"), BlockValues.Change("actor:health", "{enemies}", "sub", "1"), new BlockAction("spawn", Name: "{enemies}", Number: "2", Op: "alive", At: new BlockPlace()),
            new BlockAction("give-item", Name: "{items}", Number: "1"), new BlockAction("take-item", Name: "{items}", Number: "1"), Blocks.Log("{enemies} {doors} {maps}")) with
            { And = [new("flag", "{doors}", "true", ""), new("item:count", "{items}", "ge", "1"), new("map:file", "", "eq", "{maps}"), new("area", "", "ne", "{areas}"), Defeated("{enemies}, Enemy_Stalfos", "notAll")] };
        BlockRow[] rows =
        [
            .. BlockEvents.All.Where(when => when.TakesList).Select(Each),
            Fallen(Two, "all", Blocks.Log(string.Join(" ", died.Holes.Select(hole => "{" + hole + "}"))), Give("finish encounter", ("enemies", "{actor:file}, Enemy_Keese"), ("doors", "A, B"))),
            On("map", "", Give("every", ("enemies", Two), ("doors", "A"), ("items", "Item_Bomb, Item_DekuNut"), ("maps", "KokiriForest_Child"), ("areas", "Gate"))), every, Finish,
        ];
        Assert.Equal("", Said(rows));
        Blocks.Save(_project, rows, []);
        var result = ScriptCheck.Run(LongshotFactAttribute.Program(), _project, "local/test");
        Assert.True(result.Ok, string.Join("\n", result));
    }

    [LongshotFact]
    public void AnyAndAllAreToldApartInLongshotsFakeGame()
    {
        Blocks.Save(_project,
        [
            Fallen("Enemy_A, Enemy_B", "any", Blocks.Log("any {actor:file}")), Fallen("Enemy_A, Enemy_B", "all", Blocks.Log("all {actor:file}")),
            Fallen("Enemy_A, Enemy_B", null, Blocks.Log("asked: all")) with { And = [Defeated("Enemy_A, Enemy_B")] },
            Fallen("Enemy_A, Enemy_B", null, Blocks.Log("asked: not all")) with { And = [Defeated("Enemy_A, Enemy_B", "notAll"), Defeated("Enemy_A, Enemy_B", "any")] },
            Fallen("Enemy_C", null, Blocks.Log("asked: none")) with { And = [Defeated("Enemy_A, Enemy_B", "none")] },
        ], []);
        FakeGame.Run(LongshotFactAttribute.Program(), _project, """
            const put = (game, ...keys) => { for (const k of keys) game.setActor(k, { type: "Enemy_" + k[0].toUpperCase(), file: "Enemy_" + k[0].toUpperCase(), life: 4, maxLife: 4 }); };
            const said = async (game, what) => {
              const from = game.logs.length;
              what();
              await game.frames(3);
              return game.logs.slice(from).map((l) => l.text).sort();
            };
            const beat = (game, ...keys) => { for (const k of keys) game.damage({ target: k, hit: 9 }); };
            const start = async (game, ...keys) => { game.enterMap("test-field"); await game.frames(3); put(game, ...keys); await game.frames(3); };
            export default {
              "one after the other, in either order": { fake: true, run: async (game, assert) => {
                await start(game, "a1", "b1");
                assert.deepEqual(await said(game, () => beat(game, "a1")), ["any Enemy_A", "asked: not all"]);
                assert.deepEqual(await said(game, () => beat(game, "b1")), ["all Enemy_B", "any Enemy_B", "asked: all"]);
                // New ones: all have to fall again.
                put(game, "a2", "b2");
                await game.frames(3);
                assert.deepEqual(await said(game, () => beat(game, "b2")), ["any Enemy_B", "asked: not all"]);
                assert.deepEqual(await said(game, () => beat(game, "a2")), ["all Enemy_A", "any Enemy_A", "asked: all"]);
              } },
              "both in one frame": { fake: true, run: async (game, assert) => {
                await start(game, "a1", "b1");
                const all = await said(game, () => beat(game, "a1", "b1"));
                assert.equal(all.filter((line) => line.startsWith("all ")).length, 1);
                assert.equal(all.filter((line) => line.startsWith("any ")).length, 2);
              } },
              "two of one file have both to fall": { fake: true, run: async (game, assert) => {
                await start(game, "a1", "a2", "b1");
                assert.deepEqual(await said(game, () => beat(game, "b1", "a1")).then((lines) => lines.filter((line) => line.startsWith("all"))), []);
                assert.deepEqual(await said(game, () => beat(game, "a2")), ["all Enemy_A", "any Enemy_A", "asked: all"]);
              } },
              "a map begins again": { fake: true, run: async (game, assert) => {
                await start(game, "a1", "b1", "c1");
                assert.deepEqual(await said(game, () => beat(game, "c1")), ["asked: none"]);
                await said(game, () => beat(game, "a1"));
                for (const k of ["a1", "b1", "c1"]) game.removeActor(k);
                game.enterMap("test-field");
                await game.frames(3);
                put(game, "a3", "b3");
                await game.frames(3);
                assert.deepEqual(await said(game, () => beat(game, "b3")), ["any Enemy_B", "asked: not all"]);
              } },
            };
            """);
    }

    [LongshotFact]
    public void OneFunctionEndsTwoEncountersInLongshotsFakeGame()
    {
        Blocks.Save(_project,
        [
            Fallen("Enemy_A, Enemy_B", "any", Give("finish encounter", ("enemies", "Enemy_A, Enemy_B"), ("doors", "Door_1, Door_2"))),
            Fallen("Enemy_C", null, Give("finish encounter", ("enemies", "Enemy_C"), ("doors", "Door_3"))), Finish,
        ], []);
        FakeGame.Run(LongshotFactAttribute.Program(), _project, """
            import { flags } from "longshot/game";
            export default {
              "each opens its own doors": { fake: true, run: async (game, assert) => {
                for (const f of ["Door_1", "Door_2", "Door_3"]) game.setFlag(f, false, { kind: "bool" });
                game.enterMap("test-field");
                await game.frames(3);
                for (const k of ["A", "B", "C"]) game.setActor(k, { type: "Enemy_" + k, file: "Enemy_" + k, life: 4, maxLife: 4 });
                await game.frames(3);
                const doors = () => ["Door_1", "Door_2", "Door_3"].map((f) => Number(flags.get(f)));
                game.damage({ target: "A", hit: 9 });
                await game.frames(3);
                assert.deepEqual(doors(), [0, 0, 0]);
                game.damage({ target: "C", hit: 9 });
                await game.frames(3);
                assert.deepEqual(doors(), [0, 0, 1]);
                game.damage({ target: "B", hit: 9 });
                await game.frames(3);
                assert.deepEqual(doors(), [1, 1, 1]);
                assert.ok(game.logs.some((l) => l.text === "Done with Enemy_A, Enemy_B"));
              } },
            };
            """);
    }
}
