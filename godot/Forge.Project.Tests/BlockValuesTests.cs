using OcarinaForge.Project;
using Xunit;

namespace OcarinaForge.Project.Tests;

/// <summary>The catalog of values: conditions, the one change action and the log's holes all come from it.</summary>
[Trait("Area", "Blocks")]
public sealed class BlockValuesTests
{
    static BlockRow Of(BlockTrigger when, params BlockAction[] then) => new(when, new ValueCondition("any", "0"), [], [.. then]);

    [Fact]
    public void EveryChangeIsKeptAsTheActionItAlwaysWasAndReadsBack()
    {
        foreach (var value in BlockValues.Changeable)
            foreach (string op in value.ChangeOps)
            {
                string arg = value.Arg switch
                {
                    ValueArg.Flag => "Shop_Flag", ValueArg.Item => "Item_Bomb", ValueArg.Actor => "Enemy_Octorok",
                    ValueArg.WorldState => "kakarikoGate",
                    _ when BlockValues.SlotOf(value.Id) is not null => BlockValues.WearableFor(value.Id)[0].Name, _ => "",
                };
                string number = value.NumberHint.Length > 0 && op is not ("true" or "false") ? "2" : "";
                var kept = BlockValues.Change(value.Id, arg, op, number);
                Assert.Equal(value, BlockValues.ValueOf(kept));
                Assert.Equal(arg, BlockValues.ArgOf(kept));
                Assert.Equal(op, BlockValues.OpOf(kept));
                Assert.Equal(op switch { "true" => "1", "false" => "0", _ => number }, kept.Number);
                Assert.Equal(1, Blocks.ChoiceOf(kept));
                Assert.Empty(Blocks.ProblemsOf(Of(new BlockTrigger("map", ""), kept)));
            }
        // The actions an older Forge wrote are the same actions: a project reads as it was.
        Assert.Equal(new BlockAction("give-item", Name: "Item_Bomb", Number: "2"), BlockValues.Change("item:count", "Item_Bomb", "add", "2"));
        Assert.Equal(new BlockAction("take-item", Name: "Item_Bomb", Number: "2"), BlockValues.Change("item:count", "Item_Bomb", "sub", "2"));
        // A flag is set true or false (1 or 0, as the game keeps a switch), or a counter to a number; the script writes the number.
        Assert.Equal(new BlockAction("set-flag", Name: "F", Number: "1"), BlockValues.Change("flag", "F", "true", ""));
        Assert.Equal(new BlockAction("set-flag", Name: "F", Number: "0"), BlockValues.Change("flag", "F", "false", "7"));
        Assert.Equal(new BlockAction("set-flag", Name: "F", Number: "7"), BlockValues.Change("flag", "F", "set", "7"));
        Assert.Equal("set", BlockValues.OpOf(new BlockAction("set-flag", Name: "F", Number: "7")));
        Assert.Contains("setFlag(\"F\", 0);", Blocks.Compile([Of(new BlockTrigger("map", ""), BlockValues.Change("flag", "F", "false", ""))]).Whole());
        Assert.Equal(["true", "false"], BlockValues.FlagOps("bool"));
        Assert.Equal(["set", "add", "sub"], BlockValues.FlagOps("int"));
        Assert.Equal(["set"], BlockValues.FlagOps("enum"));
        Assert.Equal(["true", "false", "set", "add", "sub"], BlockValues.FlagOps(null));
        Assert.Equal("to false", BlockValues.ChangeWords(BlockValues.Of("flag")!, "false"));
        Assert.Equal(new BlockAction("link", Name: "hearts", Number: "1", Op: "add"), BlockValues.Change("link:hearts", "", "add", "1"));
        Assert.Equal(new BlockAction("actor", "shown", "Npc_A", "", "off"), BlockValues.Change("actor:shown", "Npc_A", "off", ""));
        Assert.Equal(new BlockAction("world", Name: "openForest", Op: "on"), BlockValues.Change("world", "openForest", "on", ""));
        Assert.Null(BlockValues.ValueOf(Blocks.Log("x")));
        Assert.Equal(0, Blocks.ChoiceOf(Blocks.Log("x")));
        Assert.Equal(2, Blocks.ChoiceOf(Blocks.NewAction("spawn")));
        // A new change, and a new change of each value, start complete but for what the value is of.
        Assert.Equal(BlockValues.NewChange("link:hearts"), Blocks.NewAction("change"));
        foreach (var value in BlockValues.Changeable)
            Assert.Equal(value, BlockValues.ValueOf(BlockValues.NewChange(value.Id)));
        Assert.Equal(["Link's hearts", "Link's rupees", "Link's magic", "Link's sword", "Link's shield", "Link's tunic", "Link's mask", "Link's boots", "a flag", "how many Link holds of", "an actor's health",
            "whether an actor is shown", "a world state"], BlockValues.Changeable.Select(value => value.Words));
    }

    [Fact]
    public void WhatTheOwnersRunsShowedIsProvenAndTheRestIsNot()
    {
        var hit = new BlockTrigger("hit", "Enemy_Octorok");
        BlockRow Row(BlockAction action, params BlockCondition[] and) => new(hit, new ValueCondition("any", "0"), [.. and], [action]);
        // Run in a game (2026-12-04): Link's hearts tested, increased and decreased; his rupees set.
        Assert.Equal(RowBadge.Proven, Blocks.BadgeOf(Row(BlockValues.Change("link:hearts", "", "add", "1"), new BlockCondition("link:hearts", "", "ge", "3"))));
        Assert.Equal(RowBadge.Proven, Blocks.BadgeOf(Row(BlockValues.Change("link:rupees", "", "set", "10"))));
        Assert.Equal(RowBadge.Proven, Blocks.BadgeOf(Row(Blocks.Log("{link:hearts}"))));
        // (2026-12-23) His rupees increased, given as one he picks up. Not run: his most hearts tested.
        Assert.Equal(RowBadge.Proven, Blocks.BadgeOf(Row(BlockValues.Change("link:rupees", "", "add", "10"))));
        Assert.Equal(RowBadge.Preview, Blocks.BadgeOf(Row(Blocks.Log("x"), new BlockCondition("link:maxHearts", "", "ge", "3"))));
        Assert.Equal(RowBadge.Preview, Blocks.BadgeOf(Row(Blocks.Log("x"), new BlockCondition("link:rupees", "", "ge", "3"))));
        // Link's age was tested in a run; the map was not.
        Assert.Equal(RowBadge.Proven, Blocks.BadgeOf(Row(Blocks.Log("x"), new BlockCondition("link:age", "", "eq", "child"))));
        Assert.Equal(RowBadge.Preview, Blocks.BadgeOf(Row(Blocks.Log("x"), new BlockCondition("map:file", "", "eq", "HyruleField_Child"))));
    }

    [Fact]
    public void ConditionsComeFromTheCatalog()
    {
        Assert.Equal(BlockValues.Readable.Select(value => value.Id), Blocks.Subjects.Select(subject => subject.Id));
        // (in the order the condition's choice has always shown them)
        Assert.Equal(["flag", "map:file", "link:age", "game:doing", "link:hearts", "link:maxHearts", "link:rupees", "link:maxRupees", "link:magic", "link:maxMagic", "link:sword", "link:shield", "link:tunic", "link:mask", "link:boots", "item:count", "item:total", "cutscene:playing", "talk:open", "quest", "screen", "hud", "map-sound", "defeated", "area", "time:hour", "world"], Blocks.Subjects.Select(subject => subject.Id));
        Assert.Equal(BlockValues.All.Where(value => value.Readable).Select(value => value.Id).Order(StringComparer.Ordinal),
            BlockValues.Readable.Select(value => value.Id).Order(StringComparer.Ordinal));
        Assert.Equal(["eq", "ne"], Blocks.OpsFor("map:file"));
        Assert.Contains("true", Blocks.OpsFor("flag"));
        Assert.Empty(Blocks.OpsFor("actor:shown"));
        Assert.Equal("flag", Blocks.Subjects.First(subject => subject.Id == "flag").Arg);
        Assert.Equal(Blocks.LinkIs, Blocks.Subjects.First(subject => subject.Id == "link:maxHearts").Block);
        Assert.Equal(Blocks.HeartsIs, Blocks.Subjects.First(subject => subject.Id == "link:hearts").Block);
    }

    /// <summary>What Link can carry at most: the game's own numbers, one list for the rules and the screens.</summary>
    [Fact]
    public void WhatLinkCanCarryIsRead()
    {
        BlockRow Row(params BlockCondition[] and) => Of(new BlockTrigger("map", ""), Blocks.Log("{link:rupees}/{link:maxRupees} {link:magic}/{link:maxMagic}")) with { And = [.. and] };
        var row = Row(new("item:total", "Item_Bomb", "ge", "30"), new("link:maxRupees", "", "gt", "200"), new("link:maxMagic", "", "eq", "0"));
        Assert.Empty(Blocks.ProblemsOf(row));
        string code = Blocks.Compile([row]).Whole();
        Assert.Contains("mostOf(\"Item_Bomb\") >= 30 && stat(\"maxRupees\") > 200 && magic(true) === 0", code);
        Assert.Contains("${stat(\"rupees\")}/${stat(\"maxRupees\")} ${magic()}/${magic(true)}", code);
        Assert.Contains("  Item_Bombchu: \"Bomb\",", code);
        Assert.Contains("how many Link can carry of Item_Bomb is at least 30", Blocks.Describe(row));
        Assert.Equal(RowBadge.Preview, Blocks.BadgeOf(row));
        Assert.DoesNotContain("mostOf", Blocks.Compile([Row(new BlockCondition("item:count", "Item_Bomb", "ge", "1"))]).Whole());
        Assert.EndsWith("the number is a whole number.", Assert.Single(Blocks.ProblemsOf(Row(new BlockCondition("item:total", "Item_Bomb", "ge", "1.5")))));
        // Of what nothing limits it would always be 0. What one of the mod's own is made from says whether something does.
        IReadOnlyList<string> Said(string item, string from = "") => Assert.Single(Blocks.Compile([Row(new BlockCondition("item:total", item, "ge", "1"))], null,
            new([], new Dictionary<string, string> { ["Moon"] = "Item" }) { Items = new HashSet<string> { "Moon" }, ItemFaces = new(() => new() { ["Moon"] = (from, false) }) }).Problems);
        Assert.Contains("nothing limits how many Item_Bow Link can carry: it is always 0.", Said("Item_Bow"));
        Assert.Contains("nothing limits how many Moon Link can carry: it is always 0.", Said(":Moon", "Item_Bow"));
        Assert.Empty(Said(":Moon", "Item_DekuNut"));
        Assert.Empty(Said("Obj_Rupee_Red"));
        // Every ammunition Longshot keeps waiting has its limit in the list.
        Assert.All(Blocks.Ammunition, entry => Assert.Contains(entry.Item, CarryLimits.Bags.Select(bag => bag.Item)));
    }

    [Fact]
    public void ALogLineReadsAnyValueAsItIsWhenItIsWritten()
    {
        // The map's own {map:file} is the event's; {link:hearts}, {link:maxHearts}, {link:rupees} and {link:magic} are read when the line is written.
        var row = Of(new BlockTrigger("map", ""), Blocks.Log("{map:file}: {link:hearts} of {link:maxHearts} hearts, {link:rupees} rupees, {link:magic} magic, {link:age}"));
        Assert.Empty(Blocks.ProblemsOf(row));
        Assert.Equal(["link:hearts", "link:maxHearts", "link:rupees", "link:magic", "link:age"], Blocks.ValueHolesOf(row));
        string code = Blocks.Compile([row]).Whole();
        Assert.Contains("log.info(`${e.map}: ${stat(\"life\") / 4} of ${stat(\"maxLife\") / 4} hearts, ${stat(\"rupees\")} rupees, ${magic()} magic, ${state().age}`);", code);
        Assert.Contains("function stat(", code);
        Assert.Contains("function magic(", code);
        Assert.Contains("import player from \"longshot/player\";", code);
        Assert.Contains("import { mapLoaded, state } from \"longshot/game\";", code);
        // Reading them is not confirmed in a game: the rule says so.
        Assert.Equal(RowBadge.Preview, Blocks.BadgeOf(row));
        Assert.Contains(Blocks.Unconfirmed(row), said => said.StartsWith("the log's {link:maxHearts}", StringComparison.Ordinal));
        // On a flag's rule, {map:file} is the map now; an unknown hole lists every one the rule can use.
        var flag = Of(new BlockTrigger("flag", "F"), Blocks.Log("{flag:value} in {map:file}"));
        Assert.Contains("${state().map}", Blocks.Compile([flag]).Whole());
        var unknown = Blocks.ProblemsOf(Of(new BlockTrigger("flag", "F"), Blocks.Log("{nope}")));
        Assert.Contains(unknown, problem => problem.Contains("{nope} is not known here") && problem.Contains("{link:hearts}") && problem.Contains("{flag:value}"));
        // A rule with no value holes reads nothing it does not need.
        string plain = Blocks.Compile([Of(new BlockTrigger("map", ""), Blocks.Log("{map:file}"))]).Whole();
        Assert.DoesNotContain("function stat(", plain);
        Assert.DoesNotContain("longshot/player", plain);
    }
}
