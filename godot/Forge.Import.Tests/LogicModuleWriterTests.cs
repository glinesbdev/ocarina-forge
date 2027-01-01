using System.Security.Cryptography;
using Xunit;

namespace OcarinaForge.Import.Tests;

/// <summary>The rules of the game's own logic modules that <see cref="LogicModuleWriter"/> keeps (docs/formats/behaviour-and-logic.md).</summary>
public sealed class LogicModuleWriterTests
{
    const int Header = 0x74, NodeSize = 0x3C;

    static LogicNode Asks(params LogicInput[] inputs) => new("Asks", [], inputs, []);

    static LogicNode Gives(params string[] outputs) => new("Gives", [], [], outputs);

    static LogicNode Both(params (int, int)[] sources) =>
        new("OperateAND", [], [new("BoolMulti", false) { Sources = sources }, new("UpdateOnce", false)], ["False", "True"]);

    static uint U32(byte[] data, int at) => BitConverter.ToUInt32(data, at);

    /// <summary>The words that name a node's yes-or-no outputs, with their mark.</summary>
    static bool[] Marks(byte[] data, int node)
    {
        int body = (int)U32(data, Header + NodeSize * node + 0x14), first = (int)U32(data, body + 0x48), count = (int)U32(data, body + 0x4C);
        int list = (int)U32(data, (int)U32(data, 0x34) + 8 + 4);
        return [.. Enumerable.Range(first, count).Select(k => (U32(data, list + 4 * k) & 0x80000000) != 0)];
    }

    [Fact]
    public void ANodeSaysHowManySourcesItsInputsOfSeveralHave()
    {
        byte[] data = LogicModuleWriter.Write("m", [Gives("A"), Gives("B"), Gives("C"), Both((0, 0), (1, 0), (2, 0)), Asks(new LogicInput("One", false, 3, 1))]);
        Assert.Equal([0, 0, 0, 3, 0], Enumerable.Range(0, 5).Select(node => (int)BitConverter.ToUInt16(data, Header + NodeSize * node + 0x1C)));

        var read = AinbFile.Read(data);
        Assert.Equal([(0, 0), (1, 0), (2, 0)], read.Nodes[3].Inputs[0].Sources);
        Assert.Equal((3, 1), (read.Nodes[4].Inputs[0].From, read.Nodes[4].Inputs[0].Output));
        Assert.Empty(read.Nodes[4].Inputs[0].Sources);
    }

    [Fact]
    public void ASecondInputOfSeveralBeginsWhereTheFirstEnds()
    {
        var read = AinbFile.Read(LogicModuleWriter.Write("m", [Gives("A", "B"), Both((0, 0), (0, 1)), Both((0, 1), (1, 1))]));
        Assert.Equal([(0, 0), (0, 1)], read.Nodes[1].Inputs[0].Sources);
        Assert.Equal([(0, 1), (1, 1)], read.Nodes[2].Inputs[0].Sources);
    }

    [Fact]
    public void OnlyAnOutputAnotherNodeTakesIsMarked()
    {
        byte[] data = LogicModuleWriter.Write("m", [Gives("int:Left", "Dead", "On", "Off"), Asks(new LogicInput("Open", false, 0, 1)), Both((0, 2), (0, 2))]);
        Assert.Equal([false, true, true], Marks(data, 0));
        Assert.Equal([false, false], Marks(data, 2));
        Assert.Equal([("int", "Left"), ("bool", "Dead"), ("bool", "On"), ("bool", "Off")], AinbFile.Read(data).Nodes[0].Outputs);
    }

    [Fact]
    public void ANodeThatFeedsTwoInputsIsAskedForTwice()
    {
        byte[] data = LogicModuleWriter.Write("m", [Gives("On"), Asks(new LogicInput("BootUp", false, 0), new LogicInput("ForceControl", false, 0))]);
        int record = Header + NodeSize;
        Assert.Equal(2, BitConverter.ToUInt16(data, record + 0x26));
        int asked = (int)U32(data, 0x50) + 4 * BitConverter.ToUInt16(data, record + 0x24);
        Assert.Equal([0, 0], [BitConverter.ToUInt16(data, asked), BitConverter.ToUInt16(data, asked + 4)]);
    }

    [Fact]
    public void AConstantThatIsSaidForTheNodeIsNotTheClasssOwn()
    {
        var read = AinbFile.Read(LogicModuleWriter.Write("m", [Asks(new LogicInput("MaxNum", 2) { Told = true }, new LogicInput("Finish", false), new LogicInput("Offset", 1.5f), new LogicInput("Name", "a"))]));
        Assert.Equal([("int", 2, 0x00800000u), ("bool", false, 0x01800000u), ("float", 1.5f, 0x01800000u), ("string", "a", 0x00800000u)],
            read.Nodes[0].Inputs.Select(input => (input.Type, input.Value!, input.Flags)));
    }

    /// <summary>What Forge has written since its first cutscene asks for its event has stayed the same, byte for byte.</summary>
    [Fact]
    public void AModuleThatAsksForAnEventIsWhatItAlwaysWas()
    {
        Assert.Equal("E9B80F3DAB422083A0A084493F2C8FBCE95AAEFF91B306882DE31FAA279B63F2", Hash("Mine", "Actor_1", "Go"));
        Assert.Equal("1D2CC7684FA59CBC79007AF9FF99A85AD549908223D141E8926422C7FD696BD8", Hash("OwnTalk_a", "EventRequestActor_9", "Talk_Go_1"));

        static string Hash(string name, string instance, string flag) =>
            Convert.ToHexString(SHA256.HashData(LogicModuleWriter.FlagAsksForEvent(name, instance, flag)));
    }
}
