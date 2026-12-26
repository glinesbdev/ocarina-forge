using System.Text.RegularExpressions;
using Xunit;

namespace OcarinaForge.Project.Tests;

[Trait("Area", "Core")]
public sealed class ProjectScaffoldTests : IDisposable
{
    const string Former = "OcarinaForge.csproj";

    readonly TempFolder _root = new("forge-scaffold");

    public void Dispose() => _root.Dispose();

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
        string project = _root.Path;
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
        string project = _root.Path;
        File.WriteAllText(Path.Combine(project, Former), "<Project>OcarinaForge.Import, earlier</Project>");
        File.WriteAllText(Path.Combine(project, ProjectScaffold.ProjectFile), current);

        ProjectScaffold.RenameProjectFile(project);

        Assert.Equal(new[] { ProjectScaffold.ProjectFile }, ProjectFiles(project));
        Assert.Contains(kept, File.ReadAllText(Path.Combine(project, ProjectScaffold.ProjectFile)));
        string backup = Assert.Single(Directory.GetFiles(Path.Combine(project, Backups.Folder), "*.csproj",
            SearchOption.AllDirectories));
        Assert.Equal(backedUp, Path.GetFileName(backup));
    }

    /// <summary>
    /// A refresh after the project was built: an add-on file whose contents changed must be newer than that build, or
    /// MSBuild keeps the old assembly and Godot runs the old add-on (seen 2026-12-05: a new Blocks panel copied with its
    /// source's date of 20:11 into a project built at 22:37 was never compiled). A file that did not change keeps its
    /// date, so nothing is rebuilt for it.
    /// </summary>
    [Fact]
    public void ARefreshDatesAChangedFileAfterTheLastBuildAndLeavesTheSameFileAlone()
    {
        string template = ProjectScaffold.FindTemplate(null);
        string project = _root.Path;
        ProjectScaffold.RefreshAddon(template, project);
        string changed = Path.Combine(project, "addons", "ocarina_forge_scripts", "BlocksPanel.cs");
        string same = Path.Combine(project, "addons", "ocarina_forge", "FlagSuggest.cs");
        var longAgo = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        File.WriteAllText(changed, "// an older add-on");
        File.SetLastWriteTimeUtc(changed, longAgo);
        File.SetLastWriteTimeUtc(same, longAgo);
        // The project's last build, after both files were written and after the template's own files were.
        DateTime built = DateTime.UtcNow;

        ProjectScaffold.RefreshAddon(template, project);

        Assert.Equal(File.ReadAllText(Path.Combine(template, "addons", "ocarina_forge_scripts", "BlocksPanel.cs")),
            File.ReadAllText(changed));
        Assert.True(File.GetLastWriteTimeUtc(changed) >= built, "a changed file is newer than the last build");
        Assert.Equal(longAgo, File.GetLastWriteTimeUtc(same));
        Assert.False(ProjectScaffold.CopyIfChanged(Path.Combine(template, "addons", "ocarina_forge", "FlagSuggest.cs"), same));
    }

    [Theory]
    [InlineData("FlagSuggest.cs", "ocarina_forge")]
    [InlineData("BlocksData.cs", "ocarina_forge_scripts")]
    [InlineData("BlocksPalette.cs", "ocarina_forge_scripts")]
    [InlineData("BlocksPanel.cs", "ocarina_forge_scripts")]
    public void ARefreshTakesAwayAFileThatMovedToAnotherAddon(string file, string addon)
    {
        string project = _root.Path;
        string stale = Path.Combine(project, "addons", "ocarina_forge_characters", file);
        Directory.CreateDirectory(Path.GetDirectoryName(stale)!);
        File.WriteAllText(stale, "// the earlier place");
        File.WriteAllText(stale + ".uid", "uid://x");

        ProjectScaffold.RefreshAddon(ProjectScaffold.FindTemplate(null), project);

        Assert.False(File.Exists(stale));
        Assert.False(File.Exists(stale + ".uid"));
        Assert.True(File.Exists(Path.Combine(project, "addons", addon, file)));
    }

    [Theory]
    [InlineData("DropPicker.cs")]
    [InlineData("ConversationDock.cs")]
    public void ARefreshTakesAwayAFileForgeNoLongerHas(string file)
    {
        string stale = Path.Combine(_root.Path, "addons", "ocarina_forge", file);
        Directory.CreateDirectory(Path.GetDirectoryName(stale)!);
        File.WriteAllText(stale, "// an earlier Forge's");

        ProjectScaffold.RefreshAddon(ProjectScaffold.FindTemplate(null), _root.Path);

        Assert.False(File.Exists(stale));
    }

    /// <summary>The project file is the user's: one line is added to an earlier Forge's, once, and the rest stays.</summary>
    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    public void ARefreshAddsTheAddonsBuildRulesToAnEarlierProjectFile(string line)
    {
        string template = ProjectScaffold.FindTemplate(null);
        string project = _root.Path;
        string file = Path.Combine(project, ProjectScaffold.ProjectFile);
        string before = $"<Project Sdk=\"Godot.NET.Sdk/4.7.2\">{line}  <!-- mine -->{line}";
        File.WriteAllText(file, before + "</Project>" + line);

        ProjectScaffold.RefreshAddon(template, project);
        string after = File.ReadAllText(file);
        const string import = "<Import Project=\"addons/ocarina_forge/compile/OcarinaForge.targets\" />";
        Assert.Equal($"{before}  {import}{line}</Project>{line}", after);
        Assert.Contains(import, File.ReadAllText(Path.Combine(template, ProjectScaffold.ProjectFile)));

        ProjectScaffold.RefreshAddon(template, project);
        Assert.Equal(after, File.ReadAllText(file));
    }
}
