using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

[Trait("Area", "Maps")]
public sealed class MapSelectionTests
{
    const string Kokiri = "Banc/KokiriForest/KokiriForest_Adult_Dynamic.bcett.byml";
    static readonly string Child = FieldLoader.DefaultBanc[..^3];
    static readonly string Adult = Child.Replace("_Child_", "_Adult_", StringComparison.Ordinal);

    /// <summary>A dump with three maps: one field for each age, and a second place.</summary>
    static string Dump(string basePath)
    {
        string dumpPath = SyntheticDump.Write(Path.Combine(basePath, "dump"));
        foreach (string path in new[] { Adult, Kokiri })
        {
            string target = Path.Combine(dumpPath, "romfs", path);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(Path.Combine(dumpPath, "romfs", Child), target);
        }
        File.WriteAllBytes(Path.Combine(dumpPath, "romfs", "Tex", "Bark_Alb.bntx"),
            BntxReader.WriteLinear("Bark_Alb", 8, 8, 0x1F0A, new byte[64]));
        return dumpPath;
    }

    [Fact]
    public void DiscoversBanksByVariant()
    {
        using var root = new TempFolder("forge-builder");
        var dump = DumpFolder.Open(Dump(root.Path));
        var maps = MapSelection.Discover(dump);
        Assert.Equal(new[] { Child, Adult, Kokiri }, maps.Select(map => map.Banc));
        Assert.Equal(new[] { "Hyrule Field", "Hyrule Field", "Kokiri Forest" }, maps.Select(map => map.Name));
        Assert.Equal(new[] { Child, Kokiri }, MapSelection.Resolve(dump, [Kokiri, Child]));
        Assert.Throws<ImportException>(() => MapSelection.Resolve(dump, ["Banc/Unknown.bcett.byml"]));
        Assert.Single(MapAreas.ReadSelected(dump, [Child]).Bancs);
    }

    [GodotFact]
    public void BuildsOnlyTheSelection()
    {
        using var root = new TempFolder("forge-builder");
        string basePath = root.Path;
        string dumpPath = Dump(basePath);
        string output = Path.Combine(basePath, "project");
        string template = ProjectScaffold.FindTemplate(null);
        var log = new System.Collections.Concurrent.ConcurrentQueue<string>();
        Assert.Equal(0, GodotRun.Forge("new", dumpPath, output, "--template", template,
            "--map", Kokiri, "--map", Child));
        string logPath = ProjectPaths.Disk(output, ProjectPaths.BuildLog);
        Assert.Contains("Build finished with exit code 0", File.ReadAllText(logPath));
        Assert.True(File.Exists(ProjectPaths.Disk(output, ProjectPaths.Texture("Bark_Alb"))));

        var request = ManifestStore.LoadRequest(output);
        Assert.Equal(new[] { Child, Kokiri }, request.SelectedBancs);
        var manifest = ManifestStore.Load(output)!;
        Assert.Contains(MapPaths.ForBanc(Kokiri).Scene, manifest.Files.Keys);
        Assert.Contains(MapPaths.ForBanc(Child).Scene, manifest.Files.Keys);
        Assert.DoesNotContain(MapPaths.ForBanc(Adult).Scene, manifest.Files.Keys);
        Assert.False(File.Exists(ProjectPaths.Disk(output, MapPaths.ForBanc(Adult).Scene)));
        string shell = Path.Combine(output, "project.godot");
        string addon = Path.Combine(output, "addons", "ocarina_forge", "plugin.cfg");
        const string marker = "FORGE-TEST-EDIT";
        File.AppendAllText(shell, $"\n; {marker}\n");
        File.AppendAllText(addon, $"\n; {marker}\n");
        Assert.True(GodotRun.Build(dumpPath, output, [Child, Kokiri], log.Enqueue) == 0,
            string.Join(Environment.NewLine, log));
        Assert.Contains("generate map unchanged " + MapPaths.ForBanc(Kokiri).Scene, log);
        Assert.Contains("Refreshing the addon", File.ReadAllText(logPath));
        Assert.Contains(marker, File.ReadAllText(shell));
        Assert.DoesNotContain(marker, File.ReadAllText(addon));
    }
}

