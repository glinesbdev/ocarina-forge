using Xunit;

namespace OcarinaForge.Project.Tests;

public sealed class ExportNotesTests
{
    [Theory]
    [InlineData("StartPoints/Start_Way: this new start point is not exported: the map has a start point named Way already.")]
    [InlineData("mod/talks/Hello.json could not be read: The JSON value could not be converted.")]
    [InlineData("Exits/Exit_Mine: KokiriForest_Child has no start point named Cave.")]
    [InlineData("Exits/Exit_Mine: It leads nowhere for Link as a child.")]
    [InlineData("Exits/Exit_Mine: Spot in Zz01_Cave_Child is still where Market_Child had it, and nothing is built there unless you did.")]
    [InlineData("Blocks: Rule 1: this mod has no conversation called Hello, so it does not start, and nothing after it in the rule is done.")]
    public void WhatIsMissingIsSaidBesideTheButton(string note) =>
        Assert.Equal($"Not in the mod, or not working in it:\n- {note}", ExportNotes.Shown(["Cutscenes: start the game again after an export.", note]));

    [Fact]
    public void AnExportWithNothingMissingSaysNothing() => Assert.Equal("", ExportNotes.Shown(
    [
        "Actors/Chest: added Obj_TBox_A_01 to KokiriForest_Child as a new actor with your parameters. Whether it works in this map is not checked.",
        "Your conversations: the game reads them as it starts, so start it again after an export.",
    ]));

    [Fact]
    public void ManyAreCutShort()
    {
        string shown = ExportNotes.Shown(Enumerable.Range(1, 9).Select(n => $"Tree {n}: it is not exported."));
        Assert.Contains("- Tree 6:", shown);
        Assert.DoesNotContain("- Tree 7:", shown);
        Assert.EndsWith("- and 3 more, in the Output panel.", shown);
    }
}
