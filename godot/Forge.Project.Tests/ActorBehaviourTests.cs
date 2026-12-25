using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

[Trait("Area", "Actors")]
public sealed class ActorBehaviourTests : IDisposable
{
    const string Npc = "Npc_Test_Child";

    readonly string _root = Path.Combine(Path.GetTempPath(), "forge-behaviour-" + Guid.NewGuid().ToString("N"));
    readonly string _dump;

    public ActorBehaviourTests()
    {
        _dump = SyntheticDump.Write(Path.Combine(_root, "dump"));
        // The actor builds on a base actor that names the BSA component; the BSA file names two shared trees.
        Pack($"Pack/Actor/{Npc}.pack", new Dictionary<string, byte[]>
        {
            [$"Actor/{Npc}.engine__actor__ActorParam.bgyml"] = BymlWriter.Dump(new Dictionary<string, object?>
            {
                ["$parent"] = "Work/Actor/Npc_Test_Base.engine__actor__ActorParam.gyml",
                ["Components"] = new Dictionary<string, object?>(),
            }),
            ["Actor/Npc_Test_Base.engine__actor__ActorParam.bgyml"] = BymlWriter.Dump(new Dictionary<string, object?>
            {
                ["Components"] = new Dictionary<string, object?> { ["BSARef"] = "?Component/BSAParam/Test.game__component__BSAParam.bgyml" },
            }),
            ["Component/BSAParam/Test.game__component__BSAParam.bgyml"] = BymlWriter.Dump(new Dictionary<string, object?>
            {
                ["ActionSlotMainAin"] = "Work/AI/Root/Test.action.root.ain",
                ["BrainAinPath"] = "Work/AI/Root/Missing.brain.root.ain",
                ["ActionSlotSubAin"] = "",
            }),
            ["AI/Test.event.root.ainb"] = SyntheticAinb.Write("OneShotSetNonStructGameDataBool", "GameDataName", "Talked_To_Test"),
            ["AI/Broken.module.ainb"] = [1, 2, 3],
        });
        Pack("Pack/AI.Global.Product.111.pack", new Dictionary<string, byte[]>
        {
            ["AI/Test.action.root.ainb"] = SyntheticAinb.Write(),
        });
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    void Pack(string path, Dictionary<string, byte[]> files)
    {
        string file = Path.Combine(_dump, "romfs", path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllBytes(file, SarcArchive.Pack(files));
    }

    [Fact]
    public void FindsTheTreesTheActorNamesAndTheOnesItsPackCarries()
    {
        var report = ActorBehaviour.Read(DumpFolder.Open(_dump), Npc);
        Assert.Equal(["Main action", "Brain", "Module", "Event actions"], report.Trees.Select(tree => tree.Role));

        var main = report.Trees[0];
        Assert.Equal(("AI/Test.action.root.ainb", "the shared AI pack", 2), (main.File, main.Source, main.Nodes));
        Assert.Equal(["Root"], main.Commands);
        Assert.Contains(("seq", 1), main.Actions);

        // A tree the dump lacks and a file that is not one are reported, not thrown.
        Assert.Equal("The tree is not in the dump.", report.Trees[1].Problem);
        Assert.NotEqual("", report.Trees[2].Problem);

        var events = report.Trees[3];
        Assert.Equal("the actor's pack", events.Source);
        // A node of a class that sets game data, with the name it was given as a constant.
        Assert.Equal([new BehaviourData("flag", "sets", "Talked_To_Test")], events.Data);
    }

    [Fact]
    public void AnActorWithNoPackGivesANoteAndNoTrees()
    {
        var report = ActorBehaviour.Read(DumpFolder.Open(_dump), "Npc_Nobody");
        Assert.Empty(report.Trees);
        Assert.Single(report.Notes);
        Assert.Empty(ActorBehaviour.Read(DumpFolder.Open(_dump), "../x").Trees);
    }

    [Theory]
    [InlineData("OneShotSetNonStructGameDataBool", "one shot: set non struct game data bool")]
    [InlineData("ExecuteWaitShopBuyScreenInput", "runs: wait shop buy screen input")]
    [InlineData("SelectorMathCompareInt", "choose: math compare int")]
    [InlineData("QueryIsXBox", "asks: is x box")]
    public void MakesAClassNameReadable(string name, string readable) => Assert.Equal(readable, ActorBehaviour.Humanize(name));
}
