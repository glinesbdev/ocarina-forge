using Xunit;

namespace OcarinaForge.Project.Tests;

[Trait("Area", "Dialogue")]
public sealed class DialogEditingTests
{
    static ConversationChange When(string flag, string say = "x") => new(say, new FlagValue(flag, false));

    static ConversationChange Always(string say = "x") => new(say);

    [Fact]
    public void MeasuresBoxesAndLines()
    {
        Assert.Equal(new DialogEditing.TextSize(0, 0, 0), DialogEditing.Measure("  \n"));
        var two = DialogEditing.Measure("One\nTwo\nThree\nFour\n\nSecond box");
        Assert.Equal(2, two.Boxes);
        Assert.Equal(4, two.MostLines);
        Assert.False(two.Fits);
        Assert.True(DialogEditing.Measure(new string('a', 73)).Fits);
        Assert.False(DialogEditing.Measure(new string('a', 74)).Fits);
        Assert.Equal(2, DialogEditing.Measure("A\r\n\r\nB").Boxes);
    }

    [Fact]
    public void AddsBeforeTheChangeThatAlwaysHappens()
    {
        var held = new[] { When("A", "first"), Always("last") };

        var added = DialogEditing.Add(held, When("B", "new"));

        Assert.Equal(["first", "new", "last"], added.Select(change => change.Say));
        Assert.Equal(["first", "last", "new"],
            DialogEditing.Add([When("A", "first"), When("B", "last")], Always("new")).Select(change => change.Say)
                .Take(2).Concat(["new"]));
    }

    [Fact]
    public void RefusesAnAlwaysChangeThatIsNotLast()
    {
        Assert.Throws<InvalidOperationException>(() => DialogEditing.Add([Always()], Always("two")));
        Assert.Throws<InvalidOperationException>(() => DialogEditing.Replace([When("A"), When("B")], 0, Always()));
        Assert.Throws<InvalidOperationException>(() => DialogEditing.Move([When("A"), Always()], 1, -1));
        // Replacing the last one, or moving the others, is fine.
        Assert.Single(DialogEditing.Replace([Always()], 0, Always("again")));
        Assert.Equal(["b", "a"], DialogEditing.Move([When("A", "a"), When("B", "b")], 0, 1).Select(change => change.Say));
    }

    [Fact]
    public void RemovesAndLeavesAMoveOffTheEndAlone()
    {
        var held = new[] { When("A", "a"), When("B", "b") };

        Assert.Equal(["b"], DialogEditing.Remove(held, 0).Select(change => change.Say));
        Assert.Equal(["a", "b"], DialogEditing.Move(held, 0, -1).Select(change => change.Say));
        Assert.Equal(["a", "b"], DialogEditing.Move(held, 1, 1).Select(change => change.Say));
    }

    [Fact]
    public void AStartingChangeWaitsForAFlagWhenOneAlwaysHappens()
    {
        var plain = DialogEditing.Starting([], []);
        Assert.Null(plain.When);
        Assert.Equal(ConversationThen.Before, plain.Then);

        var waiting = DialogEditing.Starting([Always()], ["Met"]);
        Assert.Equal(new FlagValue("Met", false), waiting.When);
        Assert.Throws<InvalidOperationException>(() => DialogEditing.Starting([Always()], []));
    }

    [Fact]
    public void SetsAFlagOnceAndTakesItAway()
    {
        var change = new ConversationChange("x");

        var one = DialogEditing.WithSet(change, new FlagValue("Met"));
        var again = DialogEditing.WithSet(one, new FlagValue("Met", false));
        var two = DialogEditing.WithSet(again, new FlagValue("Other"));

        Assert.Equal([new FlagValue("Met")], one.Set);
        Assert.Equal([new FlagValue("Met", false)], again.Set);
        Assert.Equal(["Met", "Other"], two.Set.Select(set => set.Flag));
        Assert.Equal(["Other"], DialogEditing.WithoutSet(two, "Met").Set.Select(set => set.Flag));
        Assert.Equal(two.Set, DialogEditing.WithoutSet(two, "Nope").Set);
        Assert.Empty(change.Set);
    }

    [Fact]
    public void AStartingFlagChangeOnlySetsAFlag()
    {
        var plain = DialogEditing.StartingFlag([], ["Met", "Other"]);
        Assert.Equal("", plain.Say);
        Assert.Null(plain.When);
        Assert.Equal([new FlagValue("Met")], plain.Set);
        Assert.Equal(ConversationThen.Before, plain.Then);
        Assert.True(DialogEditing.SetsOnly(plain));
        Assert.False(DialogEditing.SetsOnly(Always("line")));
        Assert.False(DialogEditing.SetsOnly(plain with { Say = "both" }));

        var waiting = DialogEditing.StartingFlag([Always()], ["Met"]);
        Assert.Equal(new FlagValue("Met", false), waiting.When);
        Assert.Throws<InvalidOperationException>(() => DialogEditing.StartingFlag([], []));
    }

    [Fact]
    public void AChangeInPlaceOfAGameFlagSetsItTheOtherWay()
    {
        var on = DialogEditing.ReplacingFlag([], "Seen", gameOn: true);
        Assert.Equal([new FlagValue("Seen", false)], on.Set);
        Assert.Equal(ConversationThen.Instead, on.Then);
        Assert.Null(on.When);
        Assert.Equal("", on.Say);
        Assert.Equal([new FlagValue("Seen")], DialogEditing.ReplacingFlag([When("A")], "Seen", gameOn: false).Set);

        // A step that already has an always-change cannot take another: the user edits that one.
        Assert.Throws<InvalidOperationException>(() => DialogEditing.ReplacingFlag([Always()], "Seen", true));
        Assert.Equal(2, DialogEditing.Add([When("A")], on).Count);
    }

    [Fact]
    public void KeepsChangesThroughText()
    {
        var changes = new List<ConversationChange>
        {
            new("Hi {{you}}\n\nagain", new FlagValue("A", false), [new("B"), new("A", false)], ConversationThen.End),
            new("Then", Then: ConversationThen.Before),
        };

        var back = DialogEditing.Deserialize(DialogEditing.Serialize(changes));

        Assert.Equal(changes[0].Say, back[0].Say);
        Assert.Equal(changes[0].When, back[0].When);
        Assert.Equal(changes[0].Set, back[0].Set);
        Assert.Equal(ConversationThen.End, back[0].Then);
        Assert.Null(back[1].When);
        Assert.Equal(ConversationThen.Before, back[1].Then);
    }
}
