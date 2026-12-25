using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

[Trait("Area", "Dialogue")]
public sealed class GameTextTests
{
    [Fact]
    public void WritesTheNewestArchiveOfEachLanguageAndSkipsUnchangedOnes()
    {
        string basePath = Path.Combine(Path.GetTempPath(), "forge-text-" + Guid.NewGuid().ToString("N"));
        try
        {
            string dumpPath = SyntheticDump.Write(Path.Combine(basePath, "dump"));
            string mals = Path.Combine(dumpPath, "romfs", "Mals");
            Write("EUfr.Product.100.sarc", "old");
            Write("EUfr.Product.110.sarc", "a\\b\t\"c\"\nd");
            Write("XXxx.Product.110.sarc", "unknown");
            var dump = DumpFolder.Open(dumpPath);
            string project = Path.Combine(basePath, "project");

            var first = GameText.Export(dump, null, project);
            Assert.Equal(new[] { "res://locale/en_US.po", "res://locale/fr_FR.po" }, first.Files.Keys.Order(StringComparer.Ordinal));
            Assert.Equal(2, first.Written);
            Assert.Contains("XXxx", Assert.Single(first.Warnings));
            string french = File.ReadAllText(ProjectPaths.Disk(project, "res://locale/fr_FR.po"));
            Assert.Contains("""
                msgstr "a\\b\t\"c\"\nd"
                """, french);
            Assert.Contains("msgid \"Folder/File:Line\"\nmsgstr ", french);
            Assert.Contains("Language: fr_FR", french);
            Assert.Equal("*\n", File.ReadAllText(ProjectPaths.Disk(project, "res://locale/.gitignore")));

            var manifest = new ManifestDocument { Files = first.Files };
            var second = GameText.Export(dump, manifest, project);
            Assert.Equal(0, second.Written);
            Assert.Equal(2, second.Skipped);

            void Write(string name, string text) => File.WriteAllBytes(Path.Combine(mals, name),
                SarcArchive.Pack(new Dictionary<string, byte[]>
                {
                    ["Folder/File.msbt"] = SyntheticMsbt.Write([("Line", System.Text.Encoding.UTF8.GetBytes(text))]),
                }));
        }
        finally
        {
            Directory.Delete(basePath, true);
        }
    }

    [Fact]
    public void AProjectListsOneLanguageAndKeepsWhatItsUserChose()
    {
        const string english = "res://locale/en_US.po", french = "res://locale/fr_FR.po", mine = "res://mine.po";
        string[] both = [french, english];
        // A new project, one that listed every language, and one whose user has a translation too.
        Assert.Equal([english], GameText.Listed([], both, before: true));
        Assert.Equal([english], GameText.Listed(both, both, before: true));
        Assert.Equal([mine, english], GameText.Listed([french, mine, english], both, before: true));
        Assert.Equal([french], GameText.Listed([], [french], before: true));
        // Chosen by the user: before the change by listing only some, after it by listing any.
        Assert.Equal([french], GameText.Listed([french], both, before: true));
        Assert.Equal(both, GameText.Listed(both, both, before: false));
        Assert.Equal([mine], GameText.Listed([mine], [], before: true));
    }
}
