using System.Diagnostics;
using OcarinaForge.Cli;
using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

public sealed class FoliageSceneTests
{
    /// <summary>
    /// A project is written by headless Godot, which has no renderer to keep a multimesh in, so the places of the
    /// leaves have to be read back from the saved scene.
    /// </summary>
    [Fact]
    public async Task TheSavedLeavesKeepTheirPlaces()
    {
        string? godot = Environment.GetEnvironmentVariable("GODOT") ?? Environment.GetEnvironmentVariable("GODOT_BIN");
        if (string.IsNullOrEmpty(godot) || !File.Exists(godot))
        {
            if (Environment.GetEnvironmentVariable("REQUIRE_GODOT") == "1") Assert.Fail("Set GODOT to Godot .NET.");
            return;
        }
        string root = Path.Combine(Path.GetTempPath(), "forge-foliage-" + Guid.NewGuid().ToString("N"));
        string dump = SyntheticDump.Write(Path.Combine(root, "dump"));
        string project = Path.Combine(root, "project"), map = FieldLoader.DefaultBanc[..^3];
        try
        {
            var log = new System.Collections.Concurrent.ConcurrentQueue<string>();
            Assert.True(Generator.BuildSelected(dump, project, [map], godot, ProjectScaffold.FindTemplate(null),
                log.Enqueue) == 0, string.Join(Environment.NewLine, log));
            Assert.True(ManifestStore.Load(project)!.ColoursCorrected);
            Assert.True(ManifestStore.Load(project)!.SkiesAdded);
            Assert.Contains("type=\"ProceduralSkyMaterial\"", File.ReadAllText(ProjectPaths.Disk(project, MapPaths.ForBanc(map).Scene)));
            var materials = Directory.GetFiles(Path.Combine(project, "models"), "*.tres", SearchOption.AllDirectories);
            Assert.NotEmpty(materials);
            Assert.All(materials, file => Assert.DoesNotContain("force_srgb", File.ReadAllText(file)));
            File.WriteAllText(Path.Combine(project, "read.gd"), $$"""
                extends SceneTree

                func _init():
                	var root = load("{{MapPaths.ForBanc(map).Foliage}}").instantiate()
                	for part in root.find_children("*", "MultiMeshInstance3D", true, false):
                		var b = part.multimesh.buffer
                		print("PART %s X(%.2f %.2f %.2f) Y(%.2f %.2f %.2f) Z(%.2f %.2f %.2f) at %.2f %.2f %.2f" % [part.name,
                			b[0], b[4], b[8], b[1], b[5], b[9], b[2], b[6], b[10], b[3], b[7], b[11]])
                	root.free()
                	quit()
                """);
            var start = new ProcessStartInfo(godot)
                { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (string argument in new[] { "--headless", "--path", project, "--script", "res://read.gd" })
                start.ArgumentList.Add(argument);
            using var process = Process.Start(start)!;
            var streams = await Task.WhenAll(process.StandardOutput.ReadToEndAsync(),
                process.StandardError.ReadToEndAsync());
            await process.WaitForExitAsync();
            string output = string.Concat(streams).Replace("-0.00", "0.00");

            // The map hides its occluder at first. What a person hides or shows is kept when it is written again.
            string scene = ProjectPaths.Disk(project, MapPaths.ForBanc(map).Scene), text = File.ReadAllText(scene);
            Assert.Matches("name=\"TerrainOccluder\"[^\n]*\nvisible = false", text);
            text = text.Replace("visible = false", "").Replace("instance=ExtResource(\"forge_Foliage\")]",
                "instance=ExtResource(\"forge_Foliage\")]\nvisible = false");
            File.WriteAllText(scene, text);
            var manifest = ManifestStore.Load(project)!;
            var entry = manifest.Files[MapPaths.ForBanc(map).Scene];
            (entry.Version, entry.Hash) = ("older", "");
            ManifestStore.Save(project, manifest);
            Assert.True(Generator.BuildSelected(dump, project, [map], godot, ProjectScaffold.FindTemplate(null),
                log.Enqueue) == 0, string.Join(Environment.NewLine, log));
            string again = File.ReadAllText(scene);
            Assert.NotEqual(text, again);
            Assert.Matches("name=\"Foliage\"[^\n]*\nvisible = false", again);
            Assert.Single(System.Text.RegularExpressions.Regex.Matches(again, "visible = false"));

            Assert.True(process.ExitCode == 0, output);
            Assert.Contains("PART leaves_0_-1 X(1.00 0.00 0.00) Y(0.00 1.00 0.00) Z(0.00 0.00 1.00) at 1.50 14.00 -3.00", output);
            // The second is half the size and turned a quarter: its X axis runs along the map's Z.
            Assert.Contains("PART leaves_1_0 X(0.00 0.00 0.50) Y(0.00 0.50 0.00) Z(-0.50 0.00 0.00) at 200.00 14.00 4.00", output);
        }
        finally
        {
            try { Directory.Delete(root, true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
