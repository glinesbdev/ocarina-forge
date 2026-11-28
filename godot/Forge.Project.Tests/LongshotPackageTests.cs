using System.IO.Compression;
using System.Text.Json;
using Xunit;

namespace OcarinaForge.Project.Tests;

public sealed class LongshotPackageTests
{
    [Fact]
    public void WritesOnlyChangedBanksAndKeepsExistingPackageOnAnEmptyExport()
    {
        string path = Path.Combine(Path.GetTempPath(), $"forge-{Guid.NewGuid():N}.lsmod");
        const string bank = "Banc/HyruleField/HyruleField_Child_Static.bcett.byml.zs";
        try
        {
            var edits = new Dictionary<string, List<LongshotPackage.PlacementEdit>>
            {
                [bank] = [new(0xfcd602cf82539d10UL, "Translate", [10, 20, -30]),
                    new(0xfcd602cf82539d10UL, "Scale", [2, 2, 2], AddsField: true)],
                ["Banc/HyruleField/HyruleField_Adult_Static.bcett.byml.zs"] = [],
            };
            Assert.True(LongshotPackage.Write(path, "local/field-edits", "Field edits", edits));
            Assert.False(LongshotPackage.Write(path, "local/field-edits", "Field edits", new Dictionary<string, List<LongshotPackage.PlacementEdit>>()));
            using var archive = ZipFile.OpenRead(path);
            Assert.Equal(new[] { "mod.json", $"patches/{bank}.json", "romfs/" }, archive.Entries.Select(entry => entry.FullName));
            using var manifest = JsonDocument.Parse(archive.GetEntry("mod.json")!.Open());
            Assert.Equal("local/field-edits", manifest.RootElement.GetProperty("id").GetString());
            Assert.False(manifest.RootElement.TryGetProperty("runtime", out _));
            using var patch = JsonDocument.Parse(archive.GetEntry($"patches/{bank}.json")!.Open());
            Assert.Equal(bank, patch.RootElement.GetProperty("target").GetString());
            var changes = patch.RootElement.GetProperty("placements");
            Assert.Equal("0xfcd602cf82539d10", changes[0].GetProperty("hash").GetString());
            Assert.Equal("add", changes[0].GetProperty("op").GetString());
            Assert.Equal("Scale", changes[0].GetProperty("path").GetString());
            Assert.Equal("set", changes[1].GetProperty("op").GetString());
            Assert.Equal(-30, changes[1].GetProperty("value")[2].GetInt32());
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Theory]
    [InlineData("local/my-field", true)]
    [InlineData("owner.name/m1_mod", true)]
    [InlineData("local/a..b", false)]
    [InlineData("local/-map", false)]
    [InlineData("system/map", false)]
    [InlineData("Local/map", false)]
    public void ValidatesLongshotIds(string id, bool valid) => Assert.Equal(valid, LongshotPackage.ValidId(id));
}
