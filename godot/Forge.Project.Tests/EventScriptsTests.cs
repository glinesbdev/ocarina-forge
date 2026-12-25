using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

[Trait("Area", "Dialogue")]
public sealed class EventScriptsTests
{
    [Fact]
    public void WritesAScriptPerFlowWithItsResourcesAndKeepsEdits()
    {
        string basePath = Path.Combine(Path.GetTempPath(), "forge-events-" + Guid.NewGuid().ToString("N"));
        try
        {
            string dumpPath = SyntheticDump.Write(Path.Combine(basePath, "dump"));
            var newer = SyntheticEventFlow.Sample().Timeline;
            File.WriteAllBytes(Path.Combine(dumpPath, "romfs", "Event", "EventFlow", "Sample_Demo.110.bfevfl"),
                SyntheticEventFlow.Write(newer));
            var dump = DumpFolder.Open(dumpPath);
            string project = Path.Combine(basePath, "project");

            var sources = EventScripts.Discover(dump);
            Assert.Equal(new[] { "Sample_Demo", "Sample_Talk" }, sources.Select(source => source.ClassName));
            Assert.EndsWith("Sample_Demo.110.bfevfl", sources[0].Path);

            var first = EventScripts.Export(dump, null, project);
            Assert.Empty(first.Warnings);
            Assert.Equal(2, first.Written);
            string scriptPath = ProjectPaths.Disk(project, "res://events/Sample_Talk.cs");
            string script = File.ReadAllText(scriptPath);
            Assert.Contains("public partial class Sample_Talk : EventFlow", script);
            Assert.Contains("[\"Speed\"] = run.Argument(\"Speed\")", script);
            Assert.Contains("await run.Fork(3, 1, 2);", script);
            Assert.Contains("\"EventTalk\", Parameters_1(run));", script);
            Assert.Contains("return run.Return(0xbdbf5bf0u);", script);
            Assert.Equal(new[] { "ActorMsg/Tree:Name" }, first.Scripts["Sample_Talk"].Text);
            Assert.Equal(new[] { "Wait" }, first.Scripts["Sample_Talk"].Animations);
            Assert.True(File.Exists(ProjectPaths.Disk(project, EventScripts.Resources)));
            Assert.Equal("*\n", File.ReadAllText(ProjectPaths.Disk(project, "res://events/.gitignore")));

            File.AppendAllText(scriptPath, "// edited\n");
            var second = EventScripts.Export(dump, new ManifestDocument { Files = first.Files }, project);
            Assert.Equal(2, second.Skipped);
            Assert.EndsWith("// edited\n", File.ReadAllText(scriptPath));
        }
        finally
        {
            Directory.Delete(basePath, true);
        }
    }

    [Theory]
    [InlineData("Npc_Name", "Npc_Name")]
    [InlineData("3Doors", "Event_3Doors")]
    [InlineData("class", "Class")]
    [InlineData("a.b c", "A_b_c")]
    [InlineData("Godot", "Godot_Script")]
    public void MakesAClassName(string flow, string expected) => Assert.Equal(expected, EventScripts.Identifier(flow));
}
