using Xunit;

namespace OcarinaForge.Project.Tests;

[Trait("Area", "Visuals")]
public sealed class MapSkyTests
{
    static string Scene(string line, string exposure = "1.05", string more = "") => string.Join(line,
        "[gd_scene format=3]", "", "[sub_resource type=\"Environment\" id=\"Environment_a1\"]", "background_mode = 1",
        "background_color = Color(0.078, 0.106, 0.086, 1)", "ambient_light_source = 2",
        "ambient_light_color = Color(0.557, 0.627, 0.565, 1)", "ambient_light_energy = 0.55", "tonemap_mode = 3",
        "tonemap_exposure = " + exposure + more, "", "[node name=\"Market\" type=\"Node3D\"]", "");

    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    public void AMapGetsASkyAndKeepsTheRest(string line)
    {
        string before = Scene(line), after = MapSky.WithSky(before)!;
        Assert.Contains($"background_mode = 2{line}sky = SubResource(\"ForgeSky\"){line}background_color", after);
        // Resources come before what uses them.
        Assert.True(after.IndexOf("id=\"ForgeSkyMaterial\"", StringComparison.Ordinal) < after.IndexOf("id=\"ForgeSky\"", StringComparison.Ordinal));
        Assert.True(after.IndexOf("id=\"ForgeSky\"", StringComparison.Ordinal) < after.IndexOf("id=\"Environment_a1\"", StringComparison.Ordinal));
        string node = before[before.IndexOf("[node", StringComparison.Ordinal)..];
        Assert.EndsWith("tonemap_exposure = 1.05" + line + line + node, after);
        if (line == "\r\n") Assert.Equal(after.Count(c => c == '\n'), after.Split("\r\n").Length - 1);
        Assert.Null(MapSky.WithSky(after));
    }

    [Fact]
    public void AnEnvironmentChangedByHandStays()
    {
        Assert.Null(MapSky.WithSky(Scene("\n", exposure: "1.2")));
        Assert.Null(MapSky.WithSky(Scene("\n", more: "\nfog_enabled = true")));
        Assert.Null(MapSky.WithSky("[gd_scene format=3]\n"));
    }

    [Fact]
    public void ItIsDoneOnceForAProject()
    {
        string project = Path.Combine(Path.GetTempPath(), "forge-sky-" + Guid.NewGuid().ToString("N"));
        string map = Path.Combine(project, "Market.tscn"), mine = Path.Combine(project, "Mine.tscn");
        try
        {
            Directory.CreateDirectory(project);
            File.WriteAllText(map, Scene("\n"));
            File.WriteAllText(mine, Scene("\n"));
            var manifest = new ManifestDocument();
            manifest.Files["res://Market.tscn"] = new ManifestEntry { Kind = "map" };
            manifest.Files["res://Gone.tscn"] = new ManifestEntry { Kind = "map" };
            Assert.Equal(1, MapSky.Add(project, manifest));
            Assert.Equal(MapSky.WithSky(Scene("\n")), File.ReadAllText(map));
            // Not a map that Forge made.
            Assert.Equal(Scene("\n"), File.ReadAllText(mine));
            // Someone wants it black again.
            ManifestStore.Save(project, manifest);
            File.WriteAllText(map, Scene("\n"));
            Assert.Equal(0, MapSky.Add(project, ManifestStore.Load(project)!));
            Assert.Equal(Scene("\n"), File.ReadAllText(map));
        }
        finally
        {
            if (Directory.Exists(project)) Directory.Delete(project, true);
        }
    }
}
