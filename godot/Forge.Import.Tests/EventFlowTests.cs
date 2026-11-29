using Xunit;

namespace OcarinaForge.Import.Tests;

public sealed class EventFlowTests
{
    [Fact]
    public void ReadsEveryKindOfStepAndParameter()
    {
        var (flow, timeline) = SyntheticEventFlow.Sample();
        var readFlow = EventFlowReader.Read(SyntheticEventFlow.Write(flow));
        Assert.Equivalent(flow, readFlow, strict: true);
        Assert.Equal(flow.Flowcharts[0].Events.Select(item => item.GetType()),
            readFlow.Flowcharts[0].Events.Select(item => item.GetType()));
        var say = Assert.IsType<ActionEvent>(readFlow.Flowcharts[0].Events[1]);
        var expected = Assert.IsType<ActionEvent>(flow.Flowcharts[0].Events[1]);
        Assert.Equal(expected.Parameters.Select(item => item.Value.GetType()), say.Parameters.Select(item => item.Value.GetType()));
        Assert.Equivalent(timeline, EventFlowReader.Read(SyntheticEventFlow.Write(timeline)), strict: true);
    }

    [Fact]
    public void RejectsATruncatedFileAndAStepOutsideTheFlow()
    {
        var (flow, _) = SyntheticEventFlow.Sample();
        byte[] data = SyntheticEventFlow.Write(flow);
        Assert.Throws<ImportException>(() => EventFlowReader.Read(data[..(data.Length / 2)]));
        var chart = flow.Flowcharts[0];
        var broken = flow with { Flowcharts = [chart with { Events = [new JoinEvent("Join", 40)], EntryPoints = [] }] };
        Assert.Throws<ImportException>(() => EventFlowReader.Read(SyntheticEventFlow.Write(broken)));
    }
}
