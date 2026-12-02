using Xunit;

namespace OcarinaForge.Import.Tests;

public sealed class AinbTests
{
    [Fact]
    public void ReadsTheCommandsNodesConstantsAndLinksOfATree()
    {
        var tree = AinbFile.Read(SyntheticAinb.Write());
        Assert.Equal(("Test", "AI"), (tree.Name, tree.Category));
        Assert.Equal([new AinbCommand("Root", 0)], tree.Commands);
        Assert.Equal(["Seq", "Leaf"], tree.Nodes.Select(node => node.Name));

        var first = tree.Nodes[0];
        Assert.Equal([new AinbParam("int", "Count", 0, 3), new AinbParam("string", "BoneName", 0, "Head")], first.Params);
        var speed = Assert.Single(first.Inputs);
        Assert.Equal(("float", "Speed", -1, -1, 1.5f), (speed.Type, speed.Name, speed.From, speed.Output, speed.Value));
        var link = Assert.Single(first.Links);
        Assert.Equal((2, 1, "Child"), (link.Type, link.To, link.Name));
        Assert.Equal([1], first.Children);

        var leaf = tree.Nodes[1];
        var input = Assert.Single(leaf.Inputs);
        Assert.Equal(("string", "AttachBoneName", "Hand"), (input.Type, input.Name, input.Value));
        Assert.Empty(leaf.Links);

        Assert.Equal([new AinbBlackboardEntry("int", "Hp", 7), new AinbBlackboardEntry("float", "Rate", 0.5f)], tree.Blackboard);
    }

    [Fact]
    public void WalksFromACommandsRootDownItsChildren()
    {
        var tree = AinbFile.Read(SyntheticAinb.Write());
        Assert.Equal([("Seq", 0), ("Leaf", 1)], tree.Walk(0).Select(item => (item.Node.Name, item.Depth)));
        Assert.Equal([("Leaf", 0)], tree.Walk(1).Select(item => (item.Node.Name, item.Depth)));
        Assert.Empty(tree.Walk(9));
    }

    [Fact]
    public void RefusesWhatIsNotATreeOfThisVersionOrIsCut()
    {
        byte[] good = SyntheticAinb.Write();
        Assert.Throws<ImportException>(() => AinbFile.Read("not a tree at all, but long enough to pass the header check......"u8
            .ToArray().Concat(new byte[80]).ToArray()));
        byte[] old = (byte[])good.Clone();
        old[4] = 0x07;
        Assert.Throws<ImportException>(() => AinbFile.Read(old));
        // Nothing in the file is trusted: a cut file is refused or read as far as it goes, and never throws another way.
        for (int length = 0; length < good.Length; length += 7)
        {
            try { AinbFile.Read(good[..length]); }
            catch (ImportException) { }
        }
        var noEnd = good[..^1];
        Assert.Throws<ImportException>(() => AinbFile.Read(noEnd));
    }

    [Fact]
    public void ChangesAConstantInPlaceWithTheRestOfTheFileUntouched()
    {
        byte[] bytes = SyntheticAinb.Write();
        var tree = AinbFile.Read(bytes);

        // An int, a float and a text the file already holds: only the value's own four bytes differ, the length is the same.
        byte[] changed = tree.WithConstant(0, "param", "Count", 9);
        Assert.Equal(bytes.Length, changed.Length);
        Assert.Equal(1, bytes.Zip(changed).Count(pair => pair.First != pair.Second));
        Assert.Equal(new AinbParam("int", "Count", 0, 9), AinbFile.Read(changed).Nodes[0].Params[0]);

        var speed = AinbFile.Read(tree.WithConstant(0, "input", "Speed", 2.5f)).Nodes[0].Inputs[0];
        Assert.Equal(2.5f, speed.Value);
        // "Head" and "Hand" are both in the pool, so one can become the other.
        byte[] hand = tree.WithConstant(0, "param", "BoneName", "Hand");
        Assert.Equal("Hand", AinbFile.Read(hand).Nodes[0].Params[1].Value);
        Assert.Equal(bytes.Length, hand.Length);

        // Everything else reads as it did.
        var again = AinbFile.Read(changed);
        Assert.Equal(tree.Commands, again.Commands);
        Assert.Equal(tree.Blackboard, again.Blackboard);
        Assert.Equal(tree.Nodes[1].Inputs.Select(item => (item.Name, item.Value)), again.Nodes[1].Inputs.Select(item => (item.Name, item.Value)));
    }

    [Fact]
    public void RefusesAChangeItCannotMakeInPlace()
    {
        var tree = AinbFile.Read(SyntheticAinb.Write());
        // A text the file lacks would make it longer; a type that does not fit; a constant that does not exist; an input
        // another node feeds.
        Assert.Throws<ImportException>(() => tree.WithConstant(0, "param", "BoneName", "Elbow"));
        Assert.Throws<ImportException>(() => tree.WithConstant(0, "param", "Count", "nine"));
        Assert.Throws<ImportException>(() => tree.WithConstant(0, "param", "Nothing", 1));
        Assert.Throws<ImportException>(() => tree.WithConstant(1, "input", "AttachBoneName", "Head"));
    }

    [Theory]
    [InlineData(2, "Sequence (in order)")]
    [InlineData(7, "Selector by yes or no")]
    [InlineData(500, "Built-in 500")]
    public void NamesTheBuiltInKinds(int kind, string name) => Assert.Equal(name, AinbFile.BuiltIn(kind));
}
