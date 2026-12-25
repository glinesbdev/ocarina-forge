using Xunit;

namespace OcarinaForge.Project.Tests;

[Trait("Area", "Visuals")]
public sealed class MaterialColoursTests
{
    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    public void OlderMaterialsLoseTheSecondConversionAndNothingElse(string line)
    {
        string project = Path.Combine(Path.GetTempPath(), "forge-colours-" + Guid.NewGuid().ToString("N"));
        string Material(string setting) => string.Join(line, "[gd_resource type=\"StandardMaterial3D\" format=3]", "",
            "[resource]", "albedo_color = Color(1, 0, 0, 1)" + setting, "roughness = 0.2", "");
        string before = Material(line + "albedo_texture_force_srgb = true"), after = Material("");
        void Put(string name, string text)
        {
            Directory.CreateDirectory(project);
            File.WriteAllText(Path.Combine(project, name), text);
        }
        string Read(string name) => File.ReadAllText(Path.Combine(project, name));
        try
        {
            Put("old.tres", before);
            Put("last.tres", "[resource]" + line + "albedo_texture_force_srgb = true");
            Put("new.tres", after);
            Put("mine.tres", before);
            var manifest = new ManifestDocument();
            foreach (string name in new[] { "old.tres", "last.tres", "new.tres", "gone.tres" })
                manifest.Files["res://" + name] = new ManifestEntry { Kind = "material" };

            Assert.Equal(2, MaterialColours.Correct(project, manifest));
            Assert.Equal(after, Read("old.tres"));
            Assert.Equal("[resource]" + line, Read("last.tres"));
            Assert.Equal(after, Read("new.tres"));
            // Not one that Forge made.
            Assert.Equal(before, Read("mine.tres"));
            // Once for a project: a setting made by hand after that stays.
            ManifestStore.Save(project, manifest);
            Put("old.tres", before);
            Assert.Equal(0, MaterialColours.Correct(project, ManifestStore.Load(project)!));
            Assert.Equal(before, Read("old.tres"));
        }
        finally
        {
            if (Directory.Exists(project)) Directory.Delete(project, true);
        }
    }
}
