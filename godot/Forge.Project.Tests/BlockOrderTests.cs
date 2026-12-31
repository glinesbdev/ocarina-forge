using Xunit;

namespace OcarinaForge.Project.Tests;

/// <summary>What a rule is told about a rule above it that changes what it asks for, at the same event.</summary>
public sealed class BlockOrderTests
{
    static BlockRow When(string kind, string arg, IEnumerable<BlockCondition>? and = null, params BlockAction[] then) =>
        new(new(kind, arg), new("any", "0"), [.. and ?? []], then.Length > 0 ? [.. then] : [new("log", "x")]);
    static BlockAction Set(string flag, string value = "1") => new("set-flag", Name: flag, Number: value);
    static BlockCondition On(string flag) => BlockCondition.Flag(flag, "true", "");
    static BlockCondition Off(string flag) => BlockCondition.Flag(flag, "false", "");

    /// <summary>The adventure's first snag: the same enemy placed twice, and one defeat turned on both flags.</summary>
    [Fact]
    public void ARuleBelowOneThatSetsItsFlagIsTold()
    {
        BlockRow first = When("died", "Enemy_Bubble", [Off("First")], Set("First")), second = When("died", "Enemy_Bubble", [On("First")], Set("Second"));
        string note = Assert.Single(Blocks.OrderNotes([first, second], 1));
        Assert.Contains("sets First first, so this rule sees what it was set to", note);
        Assert.Contains("move this rule above that one", note);
        // The first is not told, and neither is the second once it is above.
        Assert.Empty(Blocks.OrderNotes([first, second], 0));
        Assert.Empty(Blocks.OrderNotes([second, first], 0));
        Assert.Empty(Blocks.OrderNotes([second, first], 1));
        // The export says it too.
        Assert.Contains(Blocks.Compile([first, second], []).Warnings, warning => warning.EndsWith(note, StringComparison.Ordinal));
    }

    [Fact]
    public void AnyOfSeveralNamesIsTheSameEventAndAnotherIsNot()
    {
        var set = When("died", "Enemy_Bubble, Enemy_Wolfos", null, Set("First"));
        Assert.Single(Blocks.OrderNotes([set, When("died", "Enemy_Wolfos", [On("First")])], 1));
        Assert.Single(Blocks.OrderNotes([set, When("died", "", [On("First")])], 1));
        Assert.Empty(Blocks.OrderNotes([set, When("died", "Enemy_Octorok", [On("First")])], 1));
        Assert.Empty(Blocks.OrderNotes([set, When("hit", "Enemy_Wolfos", [On("First")])], 1));
        Assert.Empty(Blocks.OrderNotes([set, When("died", "Enemy_Wolfos", [On("Other")])], 1));
        // In a group too.
        Assert.Single(Blocks.OrderNotes([set, When("died", "Enemy_Wolfos", [BlockCondition.Of("any", On("Other"), On("First"))])], 1));
    }

    /// <summary>Two rules that never run at one event have no order: the two buttons of a window, or a flag that is on and off.</summary>
    [Fact]
    public void RulesThatNeverRunTogetherAreNotTold()
    {
        BlockCondition yes = new("button:name", "", "eq", "Yes"), no = new("button:name", "", "eq", "No");
        Assert.Empty(Blocks.OrderNotes([When("screen-button", "Ask", [yes], Set("First")), When("screen-button", "Ask", [no, On("First")])], 1));
        Assert.Single(Blocks.OrderNotes([When("screen-button", "Ask", [yes], Set("First")), When("screen-button", "Ask", [yes, On("First")])], 1));
        Assert.Empty(Blocks.OrderNotes([When("died", "A", [On("Hard")], Set("First")), When("died", "A", [Off("Hard"), On("First")])], 1));
        // (what one of a group that needs any says is not always so)
        Assert.Single(Blocks.OrderNotes([When("died", "A", [On("Hard")], Set("First")), When("died", "A", [BlockCondition.Of("any", Off("Hard"), On("First"))])], 1));
        BlockRow one = new(new("flag", "Count"), new("eq", "1"), [], [Set("First")]), two = new(new("flag", "Count"), new("eq", "2"), [On("First")], [new("log", "x")]);
        Assert.Empty(Blocks.OrderNotes([one, two], 1));
        Assert.Single(Blocks.OrderNotes([one, two with { If = new("gt", "0") }], 1));
    }

    /// <summary>What comes after a wait is not done yet when the next rule asks.</summary>
    [Fact]
    public void AFlagSetAfterAWaitIsNotSetYet()
    {
        var asks = When("map", "", [On("First")]);
        Assert.Empty(Blocks.OrderNotes([When("map", "", null, new("wait", Number: "2"), Set("First")), asks], 1));
        Assert.Single(Blocks.OrderNotes([When("map", "", null, Set("First"), new("wait", Number: "2"), new("log", "x")), asks], 1));
    }

    /// <summary>A function's flag is the one a rule gives it.</summary>
    [Fact]
    public void AFunctionSetsTheFlagItIsGiven()
    {
        var function = new BlockRow(new("function", "finish"), new("any", "0"), [], [Set("{flag}")], null, [new("flag", "Usual")]);
        BlockRow Runs(Dictionary<string, string>? inputs) => When("died", "A", null, new BlockAction("run", Name: "finish", Inputs: inputs));
        Assert.Single(Blocks.OrderNotes([function, Runs(new() { ["flag"] = "First" }), When("died", "A", [On("First")])], 2));
        Assert.Empty(Blocks.OrderNotes([function, Runs(new() { ["flag"] = "Second" }), When("died", "A", [On("First")])], 2));
        Assert.Single(Blocks.OrderNotes([function, Runs(null), When("died", "A", [On("Usual")])], 2));
        // And what a function asks for is asked by the rule that runs it. A function itself waits for nothing.
        var asks = new BlockRow(new("function", "ask"), new("any", "0"), [On("{flag}")], [new("log", "x")], null, [new("flag", "")]);
        BlockRow[] rows = [asks, When("died", "A", null, Set("First")), When("died", "A", null, new BlockAction("run", Name: "ask", Inputs: new() { ["flag"] = "First" }))];
        Assert.Single(Blocks.OrderNotes(rows, 2));
        Assert.Empty(Blocks.OrderNotes(rows, 0));
    }
}
