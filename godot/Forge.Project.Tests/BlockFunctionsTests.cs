using System.Text.RegularExpressions;
using OcarinaForge.Project;
using Xunit;

namespace OcarinaForge.Project.Tests;

/// <summary>Functions made of blocks, the user's library of them, copies, and the helpers' file apart from the blocks' code.</summary>
[Trait("Area", "Blocks")]
public sealed class BlockFunctionsTests : IDisposable
{
    readonly string _project = Path.Combine(Path.GetTempPath(), "block-functions-" + Guid.NewGuid().ToString("N"));
    string Library => Path.Combine(_project, "user", "library.json");

    public BlockFunctionsTests() => Directory.CreateDirectory(_project);

    public void Dispose()
    {
        try { Directory.Delete(_project, true); }
        catch (IOException) { }
    }

    static BlockAction Run(string name) => new("run", Name: name);
    static BlockRow Function(string name, params BlockAction[] then) => new(new BlockTrigger("function", name), new ValueCondition("any", "0"), [], [.. then]);
    static BlockRow Map(params BlockAction[] then) => new(new BlockTrigger("map", ""), new ValueCondition("any", "0"), [], [.. then]);
    static BlockAction Hearts(string op, string number) => BlockValues.Change("link:hearts", "", op, number);

    [Fact]
    public void TheGeneratedScriptHasTheBlocksAndTheHelpersAreInTheirOwnFile()
    {
        Blocks.Save(_project, [Map(Hearts("add", "1"), Blocks.Log("state().map and log. in words"))], []);
        string main = File.ReadAllText(Blocks.GeneratedPath(_project)), helpers = File.ReadAllText(Blocks.HelpersPath(_project));
        Assert.DoesNotContain("function ", main);
        Assert.Contains("import { changeLink } from \"./blocks-helpers.generated.ts\";", main);
        Assert.Contains("export function changeLink(", helpers);
        Assert.StartsWith(Blocks.HelpersMarker + "\n", helpers);
        // Each file imports only what it uses: a word in a text is not a use.
        Assert.Contains("import { mapLoaded } from \"longshot/game\";", main);
        // The entry imports the blocks' script; the helpers come with it.
        string entry = File.ReadAllText(Path.Combine(ModScripts.Path(_project), "main.ts"));
        Assert.Contains("./blocks-main.generated.ts", entry);
        Assert.DoesNotContain("helpers", entry);
        // Blocks that need no helper leave none behind.
        Blocks.Save(_project, [Map(Blocks.Log("hello"))], []);
        Assert.False(File.Exists(Blocks.HelpersPath(_project)));
        Assert.DoesNotContain("helpers", File.ReadAllText(Blocks.GeneratedPath(_project)));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void NeitherFileIsOverwrittenWhenOneWasChangedByHand(bool helpersChanged)
    {
        Blocks.Save(_project, [Map(Hearts("add", "1"))], []);
        string changed = helpersChanged ? Blocks.HelpersPath(_project) : Blocks.GeneratedPath(_project),
            other = helpersChanged ? Blocks.GeneratedPath(_project) : Blocks.HelpersPath(_project);
        File.AppendAllText(changed, "// mine\n");
        string before = File.ReadAllText(other);
        var sync = Blocks.Save(_project, [Map(Blocks.Log("x"), Hearts("set", "2"), new BlockAction("give-item", Name: "Item_Bomb", Number: "1"))], []);
        Assert.False(sync.Written);
        Assert.Contains(Path.GetFileName(changed) + " was changed by hand", sync.Message);
        Assert.EndsWith("// mine\n", File.ReadAllText(changed));
        Assert.Equal(before, File.ReadAllText(other));
        Assert.True(File.Exists(Path.Combine(_project, "mod", ".blocks", "main.new.ts")));
        Assert.True(File.Exists(Path.Combine(_project, "mod", ".blocks", "helpers.new.ts")));
        Assert.False(Blocks.Refresh(_project));
    }

    [Fact]
    public void AConvertedScriptKeepsItsOwnHelpers()
    {
        Blocks.Save(_project, [Map(Hearts("add", "1"))], []);
        Blocks.Convert(_project, "mine.ts");
        string mine = Path.Combine(ModScripts.Path(_project), "mine.ts"), helpers = Path.Combine(ModScripts.Path(_project), "mine-helpers.ts");
        Assert.Contains("from \"./mine-helpers.ts\"", File.ReadAllText(mine));
        Assert.Contains("export function changeLink(", File.ReadAllText(helpers));
        Assert.DoesNotContain("Do not edit", File.ReadAllText(helpers));
        Assert.False(File.Exists(Blocks.HelpersPath(_project)));
        // New blocks make theirs beside it.
        Blocks.Save(_project, [Map(Hearts("add", "2"))], []);
        Assert.True(File.Exists(Blocks.HelpersPath(_project)));
        Assert.True(File.Exists(helpers));
    }

    [Fact]
    public void AFunctionIsMadeOnceAndRunByItsName()
    {
        List<BlockRow> rows = [Map(Run("Heal link")), Function("heal Link", Hearts("add", "1"))];
        var code = Blocks.Compile(rows);
        Assert.All(code.Problems, Assert.Empty);
        Assert.Contains("function healLink() {\n", code.Text);
        Assert.Contains("  healLink();\n", code.Text);
        // The function stands before the rule, and each card still knows its own lines.
        string[] lines = code.Text.Split('\n');
        Assert.StartsWith("// Row 1: ", lines[code.Lines[0]!.Value.From - 1]);
        Assert.StartsWith("// Row 2: ", lines[code.Lines[1]!.Value.From - 1]);
        Assert.True(code.Lines[1]!.Value.From < code.Lines[0]!.Value.From);
        Assert.Equal("Function heal Link", Blocks.NameOf(rows[1]));
        Assert.Contains("run Heal link", Blocks.Describe(rows[0]));
        // A name the code uses itself is not taken over.
        Assert.Equal("myGiveItem", Blocks.FunctionId("give item"));
        Assert.Equal("myReturn", Blocks.FunctionId("return"));
        // It is kept in the file.
        Blocks.Save(_project, rows, []);
        Assert.Equal(Blocks.Serialize(rows), Blocks.Serialize(Blocks.Read(_project).Rows));
    }

    [Fact]
    public void WhatRunsABrokenFunctionIsLeftOutToo()
    {
        List<BlockRow> rows =
        [
            Map(Run("one")), Function("one", Run("two")), Function("two", Hearts("add", "")), Map(Run("nobody")),
            Function("round", Run("about")), Function("about", Run("round")), Function("twin", Blocks.Log("a")), Function("Twin", Blocks.Log("b")),
            Function("2 bad", Blocks.Log("a")), Map(Blocks.Log("fine")),
        ];
        var problems = Blocks.AllProblems(rows);
        Assert.Contains("The function one is not complete.", problems[0]);
        Assert.Contains("The function two is not complete.", problems[1]);
        Assert.Contains(problems[3], said => said.StartsWith("There is no function called nobody", StringComparison.Ordinal));
        Assert.Contains(problems[4], said => said.Contains("runs itself"));
        Assert.Contains(problems[5], said => said.Contains("runs itself"));
        Assert.Contains(problems[7], said => said.Contains("called Twin already"));
        Assert.NotEmpty(problems[8]);
        Assert.Empty(problems[9]);
        var code = Blocks.Compile(rows);
        Assert.Null(code.Lines[0]);
        Assert.NotNull(code.Lines[9]);
        Assert.DoesNotContain("one()", code.Text);
        // A damage rule's other actions can run one as well.
        var rule = Blocks.NewRule() with { Then = [Run("nobody")] };
        Assert.Contains(Blocks.AllProblems([], [rule])[0], said => said.Contains("nobody"));
    }

    [Fact]
    public void AnItemRuleThatGivesItsItemThroughAFunctionStillDoesNotRunItself()
    {
        var give = new BlockAction("give-item", Name: "Item_Bomb", Number: "1");
        BlockRow On(params BlockAction[] then) => new(new BlockTrigger("item", "Item_Bomb"), new ValueCondition("any", "0"), [], [.. then]);
        string direct = Blocks.Compile([On(give)]).Text, through = Blocks.Compile([On(Run("more")), Function("more", give)]).Text;
        string Guard(string text) => string.Join('\n', text.Split('\n').Where(line => line.Contains("Item_Bomb") && !line.Contains("giveItem") && !line.StartsWith("//")));
        Assert.Equal(Guard(direct), Guard(through));
        Assert.Contains("mod", Regex.Replace(Guard(through), "[^a-z]", ""));
    }

    [Fact]
    public void AFunctionGivenAnotherNameIsRunUnderIt() =>
        Assert.Equal([Run("mend"), Blocks.Log("heal link")], Blocks.Renamed([Run("Heal Link"), Blocks.Log("heal link")], "heal link", "mend"));

    [Fact]
    public void ACopyHasEverythingAndAFunctionsHasItsOwnName()
    {
        List<BlockRow> rows = [Function("heal Link", Hearts("add", "1")) with { Name = "Mend" }];
        var copy = Blocks.CopyOf(rows[0], rows);
        Assert.Equal("heal Link 2", copy.When.Arg);
        Assert.Equal("Mend (copy)", copy.Name);
        Assert.Equal(rows[0].Then, copy.Then);
        rows.Add(copy);
        Assert.Equal("heal Link 3", Blocks.CopyOf(copy, rows).When.Arg);
        Assert.Empty(Blocks.AllProblems([.. rows, Blocks.CopyOf(copy, rows)]).SelectMany(said => said));
        // The longest name still leaves room for the number.
        string longest = new('a', 48);
        var capped = Blocks.CopyOf(Function(longest, Blocks.Log("x")), [Function(longest, Blocks.Log("x"))]);
        Assert.Equal(48, capped.When.Arg.Length);
        Assert.Empty(Blocks.ProblemsOf(capped));
        Assert.Null(Blocks.CopyOf(Map(Blocks.Log("x")), rows).Name);

        // A condition's copy stands after it; a group's has all the group holds.
        var age = new BlockCondition("link:age", "", "eq", "child");
        var any = BlockCondition.Of("any", age, new BlockCondition("link:rupees", "", "gt", "1"));
        Assert.Equal(["link:age", "link:age", "any"], Blocks.CopyAt([age, any], [0]).Select(item => item.IsGroup ? item.Group! : item.Subject));
        var inside = Blocks.CopyAt([age, any], [1, 0]);
        Assert.Equal(["link:age", "link:age", "link:rupees"], inside[1].Children.Select(item => item.Subject));
        Assert.Equal(2, any.Children.Count);
        Assert.Equal(6, Blocks.Tests(Blocks.CopyAt([any, any], [1])).Count());
    }

    [Fact]
    public void TheLibraryKeepsAFunctionWithThoseItRunsAndAddsThemToAnotherMod()
    {
        Assert.Empty(BlockLibrary.Read(Library));
        List<BlockRow> rows = [Function("greet", Run("heal Link"), Blocks.Log("hi")), Function("heal Link", Hearts("add", "1")), Function("half")];
        Assert.Equal(["greet", "heal Link"], BlockLibrary.Keep(rows, "greet", Library));
        Assert.Equal(["greet", "heal Link"], BlockLibrary.Read(Library).Select(row => row.When.Arg));
        Assert.Throws<InvalidOperationException>(() => BlockLibrary.Keep(rows, "half", Library));

        Assert.Equal(["greet", "heal Link"], BlockLibrary.ToAdd([], "greet", Library).Select(row => row.When.Arg));
        // What the mod has already is not added again; another function of the name is not written over.
        Assert.Equal(["greet"], BlockLibrary.ToAdd([rows[1]], "greet", Library).Select(row => row.When.Arg));
        Assert.Contains("already", Assert.Throws<InvalidOperationException>(() => BlockLibrary.ToAdd(rows, "greet", Library)).Message);
        Assert.Contains("another function", Assert.Throws<InvalidOperationException>(() => BlockLibrary.ToAdd([Function("heal link", Blocks.Log("no"))], "greet", Library)).Message);

        // Kept again, it takes the old one's place; one that another needs stays.
        rows[1] = Function("heal Link", Hearts("add", "3"));
        BlockLibrary.Keep(rows, "heal Link", Library);
        Assert.Equal(rows[1].Then, BlockLibrary.Read(Library)[1].Then);
        Assert.Throws<InvalidOperationException>(() => BlockLibrary.Remove("heal Link", Library));
        BlockLibrary.Remove("greet", Library);
        BlockLibrary.Remove("heal Link", Library);
        Assert.Empty(BlockLibrary.Read(Library));

        // A library a newer Forge made is refused, not written over.
        File.WriteAllText(Library, "{ \"format\": 99, \"rows\": [] }");
        Assert.Contains("Your library of functions", Assert.Throws<InvalidOperationException>(() => BlockLibrary.Keep(rows, "heal Link", Library)).Message);
        Assert.Contains("99", File.ReadAllText(Library));
    }

    static BlockAction Give(string name, params (string Input, string Value)[] values) =>
        new("run", Name: name, Inputs: values.ToDictionary(item => item.Input, item => item.Value));
    static BlockRow Taking(BlockRow function, params BlockInput[] inputs) => function with { Inputs = [.. inputs] };

    [Fact]
    public void AnInputIsAParameterAndEachRuleGivesItsValue()
    {
        var heal = Taking(Function("heal Link", Hearts("add", "{amount}"), new BlockAction("give-item", Name: "{gift}", Number: "{many}"), Blocks.Log("{amount} hearts and {gift}, {why}")),
            new BlockInput("amount", "1"), new BlockInput("gift"), new BlockInput("many", "2"), new BlockInput("why", "no reason"));
        List<BlockRow> rows = [Map(Give("heal Link", ("amount", "2.5"), ("gift", "Item_Bomb"))), heal];
        var code = Blocks.Compile(rows);
        Assert.All(code.Problems, Assert.Empty);
        Assert.Contains("function healLink(amount: number, gift: string, many: number, why: string | number) {\n", code.Text);
        Assert.Contains("  changeLink(\"life\", \"add\", amount * 4);\n", code.Text);
        Assert.Contains("  giveItem(gift, many);\n", code.Text);
        Assert.Contains("  log.info(`${amount} hearts and ${gift}, ${why}`);\n", code.Text);
        // What a rule leaves out is what the function has for it.
        Assert.Contains("  healLink(2.5, \"Item_Bomb\", 2, \"no reason\");\n", code.Text);
        Assert.Contains("run heal Link with amount 2.5, gift Item_Bomb", Blocks.Describe(rows[0]));
        // The bag check a gift of ammunition needs is there, though only the rule names the bombs.
        Assert.Contains("function hasRoom(", code.Helpers);
        Blocks.Save(_project, rows, []);
        Assert.Equal(Blocks.Serialize(rows), Blocks.Serialize(Blocks.Read(_project).Rows));
        // A function with none is as it was in the file.
        Assert.DoesNotContain("inputs", Blocks.Serialize([Map(Run("x")), Function("x", Blocks.Log("a"))]));
    }

    [Fact]
    public void WhatARuleGivesIsCheckedWhereTheFunctionUsesIt()
    {
        var heal = Taking(Function("heal", Hearts("add", "{amount}")), new BlockInput("amount"));
        // Two functions deep: the rule's value is checked in the last one.
        var both = Taking(Function("both", Give("heal", ("amount", "{much}"))), new BlockInput("much", "1"));
        string Said(BlockAction run) => string.Join("\n", Blocks.AllProblems([Map(run), heal, both])[0]);
        Assert.Equal("", Said(Give("heal", ("amount", "3"))));
        Assert.Equal("Say what amount is for heal.", Said(Run("heal")));
        Assert.Contains("amount for heal is a number, not lots", Said(Give("heal", ("amount", "lots"))));
        Assert.Contains("heal with amount 0.3: ", Said(Give("heal", ("amount", "0.3"))));
        Assert.Contains("quarters", Said(Give("heal", ("amount", "0.3"))));
        Assert.Equal("", Said(Run("both")));
        Assert.Contains("heal with amount 5000", Said(Give("both", ("much", "5000"))));
        Assert.Contains("write one value", Said(Give("heal", ("amount", "{a} b"))));
        // In a rule's box a hole is no value, and in a function's only its own inputs are.
        Assert.Contains("a rule has none", Assert.Single(Blocks.ProblemsOf(Map(Hearts("add", "{amount}")))));
        Assert.Contains("{other} is no input of this function", Assert.Single(Blocks.ProblemsOf(Function("f", Hearts("add", "{other}")))));
        Assert.Contains("{much} is not known here", Said(Give("heal", ("amount", "{much}"))));
        // A damage rule's actions give values too.
        var rule = Blocks.NewRule() with { Then = [Run("heal")] };
        Assert.Contains("Say what amount is for heal.", Blocks.AllProblems([heal], [rule])[1]);
        // What an input is when left empty is checked on the function's own card.
        Assert.NotEmpty(Blocks.AllProblems([heal with { Inputs = [new("amount", "0.3")] }])[0]);
        Assert.Contains("much is a number, not lots.", Blocks.AllProblems([heal, both with { Inputs = [new("much", "lots")] }])[1]);
    }

    [Theory]
    [InlineData("", "Name the input")]
    [InlineData("two words", "letters, digits")]
    public void AnInputsNameIsOneTheCodeCanHave(string name, string said) =>
        Assert.Contains(Blocks.ProblemsOf(Taking(Function("f", Blocks.Log("x")), new BlockInput(name, "1"))), problem => problem.Contains(said));

    [Fact]
    public void InputsKeepOutOfEachOthersAndTheCodesWay()
    {
        Assert.Contains(Blocks.ProblemsOf(Taking(Function("f", Blocks.Log("x")), new("a"), new("A"))), said => said.Contains("Two inputs"));
        // A word the script uses itself is changed in the code only.
        var code = Blocks.Compile([Map(Give("f", ("at", "2"))), Taking(Function("f", Hearts("add", "{at}"), Blocks.Log("{at}")), new BlockInput("at"))]);
        Assert.Contains("function f(myAt: number) {\n  changeLink(\"life\", \"add\", myAt * 4);\n  log.info(`${myAt}`);\n}", code.Text);
        // One input cannot be a number and a name, also when it is so only through another function.
        var name = Taking(Function("give", new BlockAction("give-item", Name: "{x}", Number: "1")), new BlockInput("x", "Item_Bomb"));
        var mixed = Taking(Function("mix", Hearts("add", "{y}"), Give("give", ("x", "{y}"))), new BlockInput("y", "1"));
        Assert.Contains(Blocks.AllProblems([name, mixed])[1], said => said.Contains("both as a number and as a name"));
        Assert.Equal("item", Assert.Single(Blocks.UsesOf(name, "x", [name])).Kind);
        // An input named as a function this one runs would hide it.
        Assert.Contains(Blocks.ProblemsOf(Taking(Function("f", Run("give")), new BlockInput("give"))), said => said.Contains("name of a function"));
        // A set to 0 a rule gives still defeats Link by the game's own hit, and a rule's item given through an input stops at itself.
        Assert.Contains("kill", Blocks.Compile([Map(Give("s", ("to", "0"))), Taking(Function("s", Hearts("set", "{to}")), new BlockInput("to"))]).Helpers);
        Assert.DoesNotContain("kill", Blocks.Compile([Map(Give("s", ("to", "2"))), Taking(Function("s", Hearts("set", "{to}")), new BlockInput("to"))]).Helpers);
        var bomb = new BlockRow(new BlockTrigger("item", "Item_Bomb"), new ValueCondition("any", "0"), [], [Give("give", ("x", "Item_Bomb"))]);
        var nut = bomb with { Then = [Give("give", ("x", "Item_DekuNut"))] };
        Assert.Contains("e.mod", Blocks.Compile([bomb, name]).Text);
        Assert.DoesNotContain("e.mod", Blocks.Compile([nut, name]).Text);
    }

    [Fact]
    public void EveryBoxThatCanHoldAnInputHasItInTheCode()
    {
        var row = Taking(Function("f",
                BlockValues.Change("flag", "{flag}", "set", "{n}"), new BlockAction("take-item", Name: "{item}", Number: "{n}"),
                BlockValues.Change("link:shield", "{shieldName}", "wear", ""),
                new BlockAction("spawn", Name: "{who}", Number: "{n}", Op: "alive", At: new BlockPlace(Distance: "{n}")),
                BlockValues.Change("actor:health", "{who}", "sub", "{n}") with { Which = "near", Within = "{n}" },
                BlockValues.Change("actor:shown", "{who}", "off", "")),
            new("flag", "F"), new("n", "1"), new("item", "Item_Bomb"), new("shieldName", "Weapon_Shield_Deku"), new("who", "Enemy_Octorok"), new("place", "KokiriForest_Child"))
            with { And = [new("map:file", "", "eq", "{place}"), BlockCondition.Of("any", new BlockCondition("link:hearts", "", "ge", "{n}"), new BlockCondition("item:count", "{item}", "ge", "{n}")), new("flag", "{flag}", "eq", "{n}")] };
        var code = Blocks.Compile([Map(Run("f")), row]);
        Assert.All(code.Problems, Assert.Empty);
        foreach (string line in new[]
        {
            "state().map === place", "stat(\"life\") >= n * 4", "held(item) >= n", "read(flag) === n", "setFlag(flag, n);", "takeItem(item, n);", "putOn(\"shield\", shieldName);",
            "spawnAt(who, () => near(\"front\", n, \"none\"), \"2.4\", n, true);",
            "changeActors(`each ${who} within ${n} metres of Link`, () => actorsNear(who, n, false), \"sub\", n);",
            "showActors(`every ${who} here`, () => actors.list({ file: who, limit: 1024 }), false);",
        })
            Assert.Contains(line, code.Text);
        Assert.Contains("f(\"F\", 1, \"Item_Bomb\", \"Weapon_Shield_Deku\", \"Enemy_Octorok\", \"KokiriForest_Child\");", code.Text);
        Assert.Contains("import actors from \"longshot/actors\";", code.Text);
    }

    [Fact]
    public void AnInputGivenAnotherNameOrTakenAwayIsSoEverywhere()
    {
        List<BlockRow> rows =
        [
            Taking(Function("heal", Hearts("add", "{amount}"), Blocks.Log("{amount} of {link:hearts}")), new BlockInput("much")),
            Map(Give("Heal", ("amount", "3"))), Map(Give("other", ("amount", "4"))),
        ];
        var rule = Blocks.NewRule() with { Then = [Give("heal", ("amount", "5"))] };
        var (after, rules) = Blocks.RenameInput(rows, [rule], 0, "amount", "much");
        Assert.Equal("{much}", after[0].Then[0].Number);
        Assert.Equal("{much} of {link:hearts}", after[0].Then[1].Text);
        Assert.Equal("3", after[1].Then[0].Inputs!["much"]);
        Assert.Equal("4", after[2].Then[0].Inputs!["amount"]);
        Assert.Equal("5", rules[0].AllThen[0].Inputs!["much"]);
        Assert.Null(Blocks.WithoutInput(after[1].Then, after[0], "much")[0].Inputs);
        Assert.Equal("amount3", Blocks.FreeInputName([new("amount"), new("amount2")], "amount2"));
        // A function made something else has no inputs.
        Assert.Null(Blocks.WithTrigger(after[0], "map").Inputs);
        // The library keeps them.
        BlockLibrary.Keep(after, "heal", Library);
        Assert.Equal("much", Assert.Single(BlockLibrary.Read(Library)[0].AllInputs).Name);
    }

    static BlockRow On(string kind, string arg, params BlockAction[] then) => new(new BlockTrigger(kind, arg), new ValueCondition("any", "0"), [], [.. then]);
    static BlockRow Heal => Taking(Function("heal", Hearts("add", "{much}")), new BlockInput("much"));

    [Fact]
    public void ARuleGivesAFunctionWhatItsEventBrought()
    {
        // A hit's size counts quarter hearts: given for hearts it is made hearts, for another number it is as it is.
        var hurt = Taking(Function("hurt", new BlockAction("actor", "health", "{who}", "{much}", "sub")), new("who"), new("much"));
        var code = Blocks.Compile([On("hit", "", Give("heal", ("much", "{hit:amount}")), Give("hurt", ("who", "{actor:file}"), ("much", "{hit:amount}"))), Heal, hurt]);
        Assert.All(code.Problems, Assert.Empty);
        Assert.Contains("  heal(e.amount / 4);\n  hurt(e.file, e.amount);\n", code.Text);
        Assert.Contains("amount = Math.max(0, Math.round(amount));", code.Helpers);
        // With fixed values only, the helpers are as they were.
        Assert.DoesNotContain("Math.max(0, Math.round(amount))", Blocks.Compile([Map(Give("heal", ("much", "1"))), Heal]).Helpers);
        // A name the event may lack, the flag's own name, and values any rule or function can read.
        var say = Taking(Function("say", Blocks.Log("{what}")), new BlockInput("what"));
        string Call(BlockRow row) => Blocks.Compile([row, say, Heal]).Text;
        Assert.Contains("say(e.sourceType ?? \"none\");", Call(On("link-hit", "", Give("say", ("what", "{hit:source}")))));
        Assert.Contains("say(\"Shop_Flag\");", Call(On("flag", "Shop_Flag", Give("say", ("what", "{flag:name}")))));
        Assert.Contains("say(e.value);", Call(On("flag", "Shop_Flag", Give("say", ("what", "{flag:value}")))));
        Assert.Contains("import { changeLink, stat } from", Call(Map(Give("heal", ("much", "{link:hearts}")))));
        Assert.Contains("heal(stat(\"life\") / 4);", Call(Map(Give("heal", ("much", "{link:hearts}")))));
        Assert.Contains("heal(stat(\"rupees\"));", Call(Function("f", Give("heal", ("much", "{link:rupees}")))));
        Assert.Contains("import { changeLink, worn } from", Call(On("link-blocks", "", Give("say", ("what", "{hit:blocker}")))));
        // Through two functions, and from a damage rule's other actions.
        var both = Taking(Function("both", Give("heal", ("much", "{x}"))), new BlockInput("x"));
        Assert.Contains("both(e.amount / 4);", Blocks.Compile([On("link-hit", "", Give("both", ("x", "{hit:amount}"))), both, Heal]).Text);
        Assert.Contains("heal(e.amount / 4);", Blocks.Compile([Heal], [Blocks.NewRule() with { Then = [Give("heal", ("much", "{hit:amount}"))] }]).Text);
        // A hit's size, what the game has then, and a fixed value were run in a game; the rest an event brings is said to be not.
        Assert.Empty(Blocks.Unconfirmed(On("hit", "", Give("heal", ("much", "{hit:amount}")))));
        Assert.Contains(Blocks.Unconfirmed(On("hit", "", Give("say", ("what", "{actor:file}")))), said => said.StartsWith("{actor:file} given to a function", StringComparison.Ordinal));
        Assert.Empty(Blocks.Unconfirmed(On("link-blocks", "", Give("say", ("what", "{link:hearts}")), Give("say", ("what", "{link:magic}")))));
        Assert.Empty(Blocks.Unconfirmed(Map(Give("heal", ("much", "1")))));
        Assert.Equal(RowBadge.Proven, Blocks.BadgeOf(Heal));
    }

    [Fact]
    public void ALiveValueHasToBeWhatTheFunctionNeeds()
    {
        var gift = Taking(Function("gift", new BlockAction("give-item", Name: "{what}", Number: "{many}")), new("what"), new("many", "1"));
        var mixed = Taking(Function("mixed", Hearts("add", "{n}"), new BlockAction("link", Name: "rupees", Number: "{n}", Op: "add")), new BlockInput("n"));
        string Said(BlockRow row) => string.Join("\n", Blocks.AllProblems([row, gift, mixed, Heal])[0]);
        Assert.Equal("", Said(On("item", "", Give("gift", ("what", "{item:file}"), ("many", "{item:got}")))));
        Assert.Equal("what for gift: {item:got} is a number, and what is used as an item.", Said(On("item", "", Give("gift", ("what", "{item:got}")))));
        Assert.Equal("many for gift: {item:file} is a name, and many is a number.", Said(On("item", "", Give("gift", ("what", "{item:file}"), ("many", "{item:file}")))));
        Assert.Equal("what for gift: {hit:with} is not an item.", Said(On("hit", "", Give("gift", ("what", "{hit:with}")))));
        Assert.Contains("make it two inputs", Said(On("hit", "", Give("mixed", ("n", "{hit:amount}")))));
        Assert.Equal("", Said(On("hit", "", Give("mixed", ("n", "{link:rupees}")))));
        // What another trigger brings is not known here, and a hole in a rule's own box is still no value.
        Assert.StartsWith("{hit:amount} is not known here: give {map:name}, {map:file}, {map:from:name}, {map:from}, or one of the game's values", Said(Map(Give("heal", ("much", "{hit:amount}")))));
        Assert.Contains("a rule has none", Said(On("hit", "", Hearts("add", "{hit:amount}"))));
        // The fixed values beside a live one are checked as ever.
        Assert.Contains("gift with what {item:file}, many 5000: ", Said(On("item", "", Give("gift", ("what", "{item:file}"), ("many", "5000")))));
        // What the box offers is what fits.
        Assert.Equal(["hit:amount", "actor:health", "actor:maxHealth", "link:hearts", "link:maxHearts", "link:health", "link:maxHealth", "link:rupees", "link:maxRupees", "link:magic", "link:maxMagic", "time:hour"], Blocks.LiveFor("hit", Blocks.UsesOf(Heal, "much", [Heal])).Select(item => item.Hole));
        Assert.Equal("the hit's size, in hearts", Blocks.LiveFor("hit", Blocks.UsesOf(Heal, "much", [Heal]))[0].Words);
        Assert.Contains("item:file", Blocks.LiveFor("item", Blocks.UsesOf(gift, "what", [gift])).Select(item => item.Hole));
    }

    [Fact]
    public void ALiveValueCannotRunAwayWithTheHelpers()
    {
        var gift = Taking(Function("gift", new BlockAction("give-item", Name: "{what}", Number: "1")), new BlockInput("what"));
        // An item given again as it comes would never end: the rule does not run for what a mod gave.
        var code = Blocks.Compile([On("item", "Item_Arrow_Normal", Give("gift", ("what", "{item:file}"))), gift]);
        Assert.Contains("!e.mod", code.Text);
        // Any ammunition may come, so the bags are all known.
        Assert.Contains("Item_DekuNut: [", code.Helpers);
        Assert.Contains("  if (!(count >= 1)) return;", code.Helpers);
        // At most none makes none, where 0 is "as many as asked" for a spawn without a limit; hearts set to 0 is the game's own defeat.
        var made = Taking(Function("make", new BlockAction("spawn", Name: "Enemy_Octorok", Number: "{n}", Op: "alive", At: new BlockPlace())), new BlockInput("n"));
        Assert.Contains("    if (!(most >= 1)) return;", Blocks.Compile([On("flag", "F", Give("make", ("n", "{flag:value}"))), made]).Helpers);
        var set = Taking(Function("set", Hearts("set", "{n}")), new BlockInput("n"));
        Assert.Contains("kill", Blocks.Compile([On("flag", "F", Give("set", ("n", "{flag:value}"))), set]).Helpers);
    }

    [LongshotFact]
    public void ALiveValuePassesLongshotsCheck()
    {
        string program = LongshotFactAttribute.Program();
        var all = Taking(Function("all", new BlockAction("give-item", Name: "{item}", Number: "{n}"), new BlockAction("take-item", Name: "{item}", Number: "{n}"),
                BlockValues.Change("flag", "Shop_Flag", "set", "{n}"), new BlockAction("link", Name: "rupees", Number: "{n}", Op: "add"),
                BlockValues.Change("actor:health", "Enemy_Octorok", "sub", "{n}") with { Which = "near", Within = "{n}" },
                new BlockAction("spawn", Name: "Enemy_Octorok", Number: "{n}", Op: "total", At: new BlockPlace(Distance: "{n}")), Blocks.Log("{word}")),
            new("item"), new("n"), new("word", "x"));
        var actor = Taking(Function("actor", BlockValues.Change("actor:shown", "{who}", "off", "")), new BlockInput("who"));
        Blocks.Save(_project,
        [
            On("item", "", Give("all", ("item", "{item:file}"), ("n", "{item:got}"), ("word", "{link:age}"))), On("flag", "Shop_Flag", Give("all", ("item", "{link:shield}"), ("n", "{flag:value}"), ("word", "{flag:name}"))),
            On("hit", "", Give("actor", ("who", "{hit:owner}")), Give("heal", ("much", "{hit:amount}"))), On("link-blocks", "", Give("all", ("item", "{hit:blocker}"), ("n", "{link:magic}"), ("word", "{hit:reaction}"))),
            Map(Give("all", ("item", "Item_Bomb"), ("n", "{link:rupees}"), ("word", "{map:from}"))), all, actor, Heal,
        ], []);
        var result = ScriptCheck.Run(program, _project, "local/test");
        Assert.True(result.Ok, string.Join("\n", result));
        Assert.All(Blocks.Compile(Blocks.Read(_project).Rows).Problems, Assert.Empty);
    }

    [LongshotFact]
    public void AFunctionRunsInLongshotsFakeGame()
    {
        Blocks.Save(_project, [Map(Give("hurt", ("amount", "0.25")), Give("hurt twice", ("much", "0.5"))),
            On("flag", "Test_Flag", Give("pay", ("coins", "{flag:value}"))), Taking(Function("pay", new BlockAction("link", Name: "rupees", Number: "{coins}", Op: "sub")), new BlockInput("coins")),
            Taking(Function("hurt", Hearts("sub", "{amount}")), new BlockInput("amount")),
            Taking(Function("hurt twice", Give("hurt", ("amount", "{much}")), Give("hurt", ("amount", "{much}"))), new BlockInput("much"))], []);
        string mod = Path.Combine(_project, "fake");
        Directory.CreateDirectory(Path.Combine(mod, "src"));
        Directory.CreateDirectory(Path.Combine(mod, "test"));
        foreach (string file in Directory.EnumerateFiles(ModScripts.Path(_project)))
            File.Copy(file, Path.Combine(mod, "src", Path.GetFileName(file)));
        File.WriteAllBytes(Path.Combine(mod, LongshotManifest.Toml), LongshotManifest.New(LongshotManifest.Toml, "local/test", "Test",
            new ModManifest(Entry: ModScripts.Entry, ScriptPermissions: ModScripts.Permissions(_project))));
        File.WriteAllText(Path.Combine(mod, "test", "functions.test.ts"), """
            import player from "longshot/player";
            export default {
              "a function runs each time": { fake: true, run: async (game, assert) => {
                game.setPlayer({ life: 12, maxLife: 12, rupees: 50, maxRupees: 99 });
                game.setFlag("Test_Flag", 0, { kind: "int" });
                await game.frames(1);
                game.enterMap("test-field");
                await game.frames(5);
                assert.equal(player.state()?.life, 7); // 1 quarter, then 2 twice
                // What the flag is now is what is paid; less than nothing takes nothing.
                game.setFlag("Test_Flag", 12, { kind: "int" });
                await game.frames(5);
                assert.equal(player.state()?.rupees, 38);
                game.setFlag("Test_Flag", -5, { kind: "int" });
                await game.frames(5);
                assert.equal(player.state()?.rupees, 38);
              } },
            };
            """);
        var start = new System.Diagnostics.ProcessStartInfo(LongshotFactAttribute.Program()) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (string argument in new[] { "mod", "test", mod }) start.ArgumentList.Add(argument);
        start.Environment["LONGSHOT_CACHE"] = Path.Combine(_project, "cache");
        using var process = System.Diagnostics.Process.Start(start)!;
        var errors = process.StandardError.ReadToEndAsync();
        string output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        Assert.True(process.ExitCode == 0, output + errors.Result);
        Assert.Contains("a function runs each time", output + errors.Result);
    }
}
