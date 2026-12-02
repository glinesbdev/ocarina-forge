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

    [Theory]
    [InlineData(2, "Sequence (in order)")]
    [InlineData(7, "Selector by yes or no")]
    [InlineData(500, "Built-in 500")]
    public void NamesTheBuiltInKinds(int kind, string name) => Assert.Equal(name, AinbFile.BuiltIn(kind));
}
