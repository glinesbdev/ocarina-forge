using OcarinaForge.Cli;
using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

public sealed class MapSelectionTests
{
    [Fact]
    public void DiscoversBanksByVariantAndBuildsOnlyTheSelection()
    {
        string basePath = Path.Combine(Path.GetTempPath(), "forge-builder-" + Guid.NewGuid().ToString("N"));
        string dumpPath = SyntheticDump.Write(Path.Combine(basePath, "dump"));
        string child = FieldLoader.DefaultBanc[..^3];
        string adult = child.Replace("_Child_", "_Adult_", StringComparison.Ordinal);
        const string kokiri = "Banc/KokiriForest/KokiriForest_Adult_Dynamic.bcett.byml";
        foreach (string path in new[] { adult, kokiri })
        {
            string target = Path.Combine(dumpPath, "romfs", path);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(Path.Combine(dumpPath, "romfs", child), target);
        }
        File.WriteAllBytes(Path.Combine(dumpPath, "romfs", "Tex", "Bark_Alb.bntx"),
            BntxReader.WriteLinear("Bark_Alb", 8, 8, 0x1F0A, new byte[64]));
        var dump = DumpFolder.Open(dumpPath);
        var maps = MapSelection.Discover(dump);
        Assert.Equal(new[] { child, adult, kokiri }, maps.Select(map => map.Banc));
        Assert.Equal(new[] { "Hyrule Field", "Hyrule Field", "Kokiri Forest" }, maps.Select(map => map.Name));
        Assert.Equal(new[] { child, kokiri }, MapSelection.Resolve(dump, [kokiri, child]));
        Assert.Throws<ImportException>(() => MapSelection.Resolve(dump, ["Banc/Unknown.bcett.byml"]));
        Assert.Single(MapAreas.ReadSelected(dump, [child]).Bancs);

        string? godot = Environment.GetEnvironmentVariable("GODOT") ?? Environment.GetEnvironmentVariable("GODOT_BIN");
        if (string.IsNullOrEmpty(godot) || !File.Exists(godot))
        {
            if (Environment.GetEnvironmentVariable("REQUIRE_GODOT") == "1") Assert.Fail("Set GODOT to Godot .NET.");
            return;
        }
        string output = Path.Combine(basePath, "project");
        string template = ProjectScaffold.FindTemplate(null);
        var log = new System.Collections.Concurrent.ConcurrentQueue<string>();
        Assert.Equal(0, Generator.Run(["new", dumpPath, output, "--godot", godot, "--template", template,
            "--map", kokiri, "--map", child]));
        string logPath = ProjectPaths.Disk(output, ProjectPaths.BuildLog);
        Assert.Contains("Build finished with exit code 0", File.ReadAllText(logPath));
        Assert.True(File.Exists(ProjectPaths.Disk(output, ProjectPaths.Texture("Bark_Alb"))));

        var request = ManifestStore.LoadRequest(output);
        Assert.Equal(new[] { child, kokiri }, request.SelectedBancs);
        var manifest = ManifestStore.Load(output)!;
        Assert.Contains(MapPaths.ForBanc(kokiri).Scene, manifest.Files.Keys);
        Assert.Contains(MapPaths.ForBanc(child).Scene, manifest.Files.Keys);
        Assert.DoesNotContain(MapPaths.ForBanc(adult).Scene, manifest.Files.Keys);
        Assert.False(File.Exists(ProjectPaths.Disk(output, MapPaths.ForBanc(adult).Scene)));
        string shell = Path.Combine(output, "project.godot");
        string addon = Path.Combine(output, "addons", "ocarina_forge", "plugin.cfg");
        const string marker = "FORGE-TEST-EDIT";
        File.AppendAllText(shell, $"\n; {marker}\n");
        File.AppendAllText(addon, $"\n; {marker}\n");
        Assert.True(Generator.BuildSelected(dumpPath, output, [child, kokiri], godot, template, log.Enqueue) == 0,
            string.Join(Environment.NewLine, log));
        Assert.Contains("generate map unchanged " + MapPaths.ForBanc(kokiri).Scene, log);
        Assert.Contains("Refreshing the addon", File.ReadAllText(logPath));
        Assert.Contains(marker, File.ReadAllText(shell));
        Assert.DoesNotContain(marker, File.ReadAllText(addon));
    }
}

