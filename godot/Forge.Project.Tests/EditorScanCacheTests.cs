using System.Diagnostics;
using OcarinaForge.Cli;
using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

// Opens a whole editor, so it waits its turn with the other headless editor tests.
[Collection("Headless editor")]
public sealed class EditorScanCacheTests : IDisposable
{
    readonly string _root = Path.Combine(Path.GetTempPath(), "forge-scan-" + Guid.NewGuid().ToString("N"));
    string Cache => ProjectPaths.Disk(_root, EditorScanCache.Cache);

    public void Dispose()
    {
        try { Directory.Delete(_root, true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    long Put(string resPath, string text)
    {
        string file = ProjectPaths.Disk(_root, resPath);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, text);
        return new DateTimeOffset(File.GetLastWriteTimeUtc(file)).ToUnixTimeSeconds();
    }

    const string Material = "[gd_resource type=\"StandardMaterial3D\" format=3]\n\n"
        + "[ext_resource type=\"Texture2D\" path=\"res://textures/A.res\" id=\"1_a\"]\n\n[resource]\n";

    [Fact]
    public void ALineIsAddedForANewFileAndReplacedForAChangedOne()
    {
        long time = Put("res://models/A/materials/New.tres", Material);
        Put("res://models/A/materials/Changed.tres", Material);
        long kept = Put("res://models/A/materials/Kept.tres", Material);
        string own = $"Kept.tres::StandardMaterial3D::5::{kept}::0::1::::<><><>0<>0<><>::";
        const string other = "Mine.cs::CSharpScript::7::9::0::1::::Mine<>Node<><>0<>0<><>::";
        Directory.CreateDirectory(Path.GetDirectoryName(Cache)!);
        File.WriteAllText(Cache, "settings\n::res://::3\n" + other + "\n::res://models/A/materials/::4\n" + own
            + "\nChanged.tres::ShaderMaterial::-1::1::0::1::::<><><>0<>0<><>::\n");

        string[] files = ["New.tres", "Changed.tres", "Kept.tres", "Gone.tres"];
        Assert.Equal(2, EditorScanCache.Fill(_root, files.Select(name => "res://models/A/materials/" + name)));
        string[] lines = File.ReadAllLines(Cache);
        Assert.Equal("settings", lines[0]);
        Assert.Contains(other, lines);
        Assert.Contains(own, lines);
        Assert.Contains($"New.tres::StandardMaterial3D::-1::{time}::0::1::::<><><>0<>0<><>::res://textures/A.res", lines);
        Assert.Single(lines, line => line.StartsWith("Changed.tres::StandardMaterial3D::", StringComparison.Ordinal));
        Assert.DoesNotContain(lines, line => line.StartsWith("Gone", StringComparison.Ordinal) || line.Contains("ShaderMaterial"));
        // The editor made this list, so it knows the project's groups or finds them out.
        Assert.False(File.Exists(ProjectPaths.Disk(_root, EditorScanCache.SceneGroups)));
        Assert.Equal(0, EditorScanCache.Fill(_root, files.Select(name => "res://models/A/materials/" + name)));
    }

    [Theory]
    [InlineData("[gd_scene format=3 uid=\"uid://b1\"]\n\n[node name=\"A\" type=\"Node3D\"]\n")]
    [InlineData("[gd_scene format=3]\n\n[node name=\"A\" type=\"Node3D\" groups=[\"doors\"]]\n")]
    [InlineData("[gd_scene format=3]\n\n[ext_resource type=\"Script\" uid=\"uid://b2\" path=\"res://a.gd\" id=\"1\"]\n")]
    [InlineData("[gd_resource type=\"Resource\" script_class=\"Mine\" format=3]\n\n[resource]\n")]
    [InlineData("")]
    public void AFileThatIsNotAsForgeWritesItIsLeftToTheEditor(string text)
    {
        Put("res://A.tscn", text);
        Put("res://A.res", text);
        Assert.Equal(0, EditorScanCache.Fill(_root, ["res://A.tscn", "res://A.res"]));
        Assert.False(File.Exists(Cache));
    }

    [Fact]
    public async Task TheEditorFindsWhatWasNoted()
    {
        string? godot = Environment.GetEnvironmentVariable("GODOT") ?? Environment.GetEnvironmentVariable("GODOT_BIN");
        if (string.IsNullOrEmpty(godot) || !File.Exists(godot))
        {
            if (Environment.GetEnvironmentVariable("REQUIRE_GODOT") == "1") Assert.Fail("Set GODOT to Godot .NET.");
            return;
        }
        string dump = SyntheticDump.Write(Path.Combine(_root, "dump"));
        string project = Path.Combine(_root, "project");
        Assert.Equal(0, Generator.Run(["new", dump, project, "--godot", godot, "--template", ProjectScaffold.FindTemplate(null)]));
        string cache = ProjectPaths.Disk(project, EditorScanCache.Cache);
        var noted = Lines(cache);
        foreach (string kind in new[] { ".tscn", ".tres", ".res" })
            Assert.Contains(noted.Keys, path => path.EndsWith(kind, StringComparison.Ordinal));

        // With Forge's list, then with none, where the editor reads every file itself.
        await Open(godot, project);
        var used = Lines(cache);
        File.Delete(cache);
        await Open(godot, project);
        var read = Lines(cache);
        foreach (var (path, line) in noted) Assert.Equal(read[path], line);
        Assert.Equal(read, used);
    }

    async Task Open(string godot, string project)
    {
        var start = new ProcessStartInfo(godot)
            { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (string argument in new[] { "--headless", "--path", project, "--import" }) start.ArgumentList.Add(argument);
        foreach (string name in new[] { "APPDATA", "LOCALAPPDATA", "XDG_CONFIG_HOME", "XDG_DATA_HOME", "XDG_CACHE_HOME" })
            start.Environment[name] = Directory.CreateDirectory(Path.Combine(_root, name)).FullName;
        using var process = Process.Start(start)!;
        var output = Task.WhenAll(process.StandardOutput.ReadToEndAsync(), process.StandardError.ReadToEndAsync());
        using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(4));
        try { await process.WaitForExitAsync(limit.Token); }
        catch (OperationCanceledException) { process.Kill(true); }
        Assert.True(process.ExitCode == 0, string.Concat(await output));
    }

    static Dictionary<string, string> Lines(string cache)
    {
        var lines = new Dictionary<string, string>(StringComparer.Ordinal);
        string folder = "";
        foreach (string line in File.ReadLines(cache).Skip(1))
            if (line.StartsWith("::", StringComparison.Ordinal)) folder = line.Split("::")[1];
            else if (line.Length > 0) lines.Add(folder + line.Split("::")[0], line);
        return lines;
    }
}
