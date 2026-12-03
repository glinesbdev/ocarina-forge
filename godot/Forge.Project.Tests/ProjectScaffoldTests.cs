using System.Text.RegularExpressions;
using Xunit;

namespace OcarinaForge.Project.Tests;

public sealed class ProjectScaffoldTests
{
    const string Former = "OcarinaForge.csproj";

    static string Temp()
    {
        string folder = Path.Combine(Path.GetTempPath(), "forge-scaffold-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        return folder;
    }

    static string[] ProjectFiles(string folder) =>
        Directory.GetFiles(folder, "*.csproj").Select(path => Path.GetFileName(path)).ToArray();

    [Fact]
    public void TheTemplateProjectFileIsTheOneGodotBuilds()
    {
        string template = ProjectScaffold.FindTemplate(null);
        string settings = File.ReadAllText(Path.Combine(template, "project.godot"));
        string assembly = Regex.Match(settings, "project/assembly_name=\"([^\"]+)\"").Groups[1].Value;
        Assert.Equal(new[] { assembly + ".csproj" }, ProjectFiles(template));
        Assert.Equal(ProjectScaffold.ProjectFile, assembly + ".csproj");
    }

    [Fact]
    public void RenamesAnEarlierProjectFileAndKeepsItsContents()
    {
        string project = Temp();
        File.WriteAllText(Path.Combine(project, Former), "<Project>OcarinaForge.Import, my package</Project>");

        ProjectScaffold.RefreshAddon(ProjectScaffold.FindTemplate(null), project);

        Assert.Equal(new[] { ProjectScaffold.ProjectFile }, ProjectFiles(project));
        Assert.Contains("my package", File.ReadAllText(Path.Combine(project, ProjectScaffold.ProjectFile)));
    }

    [Theory]
    [InlineData("<Project>OcarinaForge.Import, newer</Project>", "newer", Former)]
    [InlineData("<Project>made by Godot</Project>", "earlier", "OcarinaForge.Generated.csproj")]
    public void LeavesOneProjectFileThatCanBuildTheAddon(string current, string kept, string backedUp)
    {
        string project = Temp();
        File.WriteAllText(Path.Combine(project, Former), "<Project>OcarinaForge.Import, earlier</Project>");
        File.WriteAllText(Path.Combine(project, ProjectScaffold.ProjectFile), current);

        ProjectScaffold.RenameProjectFile(project);

        Assert.Equal(new[] { ProjectScaffold.ProjectFile }, ProjectFiles(project));
        Assert.Contains(kept, File.ReadAllText(Path.Combine(project, ProjectScaffold.ProjectFile)));
        string backup = Assert.Single(Directory.GetFiles(Path.Combine(project, Backups.Folder), "*.csproj",
            SearchOption.AllDirectories));
        Assert.Equal(backedUp, Path.GetFileName(backup));
    }

    [Fact]
    public void ARefreshTakesAwayAFileThatMovedToAnotherAddon()
    {
        string project = Temp();
        string stale = Path.Combine(project, "addons", "ocarina_forge_characters", "FlagSuggest.cs");
        Directory.CreateDirectory(Path.GetDirectoryName(stale)!);
        File.WriteAllText(stale, "// the earlier place");
        File.WriteAllText(stale + ".uid", "uid://x");

        ProjectScaffold.RefreshAddon(ProjectScaffold.FindTemplate(null), project);

        Assert.False(File.Exists(stale));
        Assert.False(File.Exists(stale + ".uid"));
        Assert.True(File.Exists(Path.Combine(project, "addons", "ocarina_forge", "FlagSuggest.cs")));
    }
}
