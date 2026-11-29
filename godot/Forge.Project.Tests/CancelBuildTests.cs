using System.Security.Cryptography;
using OcarinaForge.Cli;
using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

public sealed class CancelBuildTests
{
    static readonly string Child = FieldLoader.DefaultBanc[..^3];
    const string Kokiri = "Banc/KokiriForest/KokiriForest_Adult_Dynamic.bcett.byml";

    static string Temp() => Path.Combine(Path.GetTempPath(), "forge-cancel-" + Guid.NewGuid().ToString("N"));

    static void Put(string project, string relative, string text)
    {
        string path = Path.Combine(project, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        RunJournal.Writing(path);
        File.WriteAllText(path, text);
    }

    /// <summary>Every file and folder under a project, with each file's contents.</summary>
    static SortedDictionary<string, string> Tree(string project, Func<string, bool>? ignore = null)
    {
        var tree = new SortedDictionary<string, string>(StringComparer.Ordinal);
        var all = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0 };
        foreach (string path in Directory.EnumerateFileSystemEntries(project, "*", all))
        {
            string relative = Path.GetRelativePath(project, path).Replace('\\', '/');
            if (ignore?.Invoke(relative) == true) continue;
            tree[relative] = Directory.Exists(path) ? "folder" : Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
        }
        return tree;
    }

    [Fact]
    public void RollbackRemovesWhatARunWroteAndPutsBackWhatItReplaced()
    {
        string project = Temp();
        Put(project, "project.godot", "before");
        Put(project, "maps/child/Old.tscn", "old map");
        Put(project, "maps/child/Gone.tscn", "removed by the run");
        Put(project, ".godot/cache.cfg", "cache");
        Put(project, "scenes/mine.tscn", "hand made");
        Directory.CreateDirectory(Path.Combine(project, "empty"));
        var before = Tree(project);

        var journal = RunJournal.Start(project);
        Put(project, "project.godot", "changed");
        Put(project, "project.godot", "changed again");
        Put(project, "maps/child/New/Actors.scn", "new");
        Put(project, "models/A/A.tscn", "new");
        // Godot writes these beside files it sees, and in its cache.
        File.WriteAllText(Path.Combine(project, "models", "A", "A.tscn.uid"), "uid");
        Directory.CreateDirectory(Path.Combine(project, ".godot", "imported"));
        File.WriteAllText(Path.Combine(project, ".godot", "imported", "x"), "x");
        string gone = Path.Combine(project, "maps", "child", "Gone.tscn");
        RunJournal.Writing(gone);
        File.Delete(gone);
        // A file no build wrote stays.
        File.WriteAllText(Path.Combine(project, "scenes", "saved-meanwhile.tscn"), "mine");

        Assert.Empty(journal.Rollback());

        var after = Tree(project);
        Assert.True(after.Remove("scenes/saved-meanwhile.tscn"));
        Assert.Equal(before, after);
    }

    [Fact]
    public void CommitKeepsTheRunAndForgetsIt()
    {
        string project = Temp();
        Put(project, "a.txt", "before");
        var journal = RunJournal.Start(project);
        Put(project, "a.txt", "after");

        journal.Commit();

        Assert.Equal("after", File.ReadAllText(Path.Combine(project, "a.txt")));
        Assert.False(Directory.Exists(Path.Combine(project, ".ocarina", "run")));
        Assert.Empty(journal.Rollback());
        Assert.Equal("after", File.ReadAllText(Path.Combine(project, "a.txt")));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RollbackOfANewProjectLeavesTheFolderAsItWas(bool existed)
    {
        string project = Temp();
        if (existed) Directory.CreateDirectory(project);
        var journal = RunJournal.Start(project);
        Put(project, "models/A/A.tscn", "new");
        // Nothing was there before, so the compiler's files go too.
        Directory.CreateDirectory(Path.Combine(project, ".godot", "mono"));
        File.WriteAllText(Path.Combine(project, ".godot", "mono", "built.dll"), "dll");

        Assert.Empty(journal.Rollback());

        Assert.Equal(existed, Directory.Exists(project));
        if (existed) Assert.Empty(Directory.EnumerateFileSystemEntries(project));
    }

    [Fact]
    public void AStartedJournalReplacesOneLeftBehind()
    {
        string project = Temp();
        Put(project, "a.txt", "first");
        RunJournal.Start(project);
        Put(project, "a.txt", "second");

        var journal = RunJournal.Start(project);
        Put(project, "a.txt", "third");
        journal.Rollback();

        Assert.Equal("second", File.ReadAllText(Path.Combine(project, "a.txt")));
    }

    [Fact]
    public void RollbackKeepsACopyOfAFileItCannotPutBack()
    {
        if (!OperatingSystem.IsWindows()) return; // Elsewhere an open file can be replaced.
        string project = Temp();
        Put(project, "a.txt", "before");
        var journal = RunJournal.Start(project);
        Put(project, "a.txt", "after");

        IReadOnlyList<string> failed;
        using (File.Open(Path.Combine(project, "a.txt"), FileMode.Open, FileAccess.Read, FileShare.Read))
            failed = journal.Rollback();

        Assert.Contains("a.txt", Assert.Single(failed));
        string copy = Assert.Single(Directory.GetFiles(Path.Combine(project, Backups.Folder), "a.txt",
            SearchOption.AllDirectories));
        Assert.Equal("before", File.ReadAllText(copy));
    }

    [Fact]
    public void ACancelledBuildIsUndone()
    {
        string? godot = Environment.GetEnvironmentVariable("GODOT") ?? Environment.GetEnvironmentVariable("GODOT_BIN");
        if (string.IsNullOrEmpty(godot) || !File.Exists(godot))
        {
            if (Environment.GetEnvironmentVariable("REQUIRE_GODOT") == "1") Assert.Fail("Set GODOT to Godot .NET.");
            return;
        }
        string root = Temp();
        string dump = SyntheticDump.Write(Path.Combine(root, "dump"));
        string other = Path.Combine(dump, "romfs", Kokiri);
        Directory.CreateDirectory(Path.GetDirectoryName(other)!);
        File.Copy(Path.Combine(dump, "romfs", Child), other);
        string template = ProjectScaffold.FindTemplate(null);
        string project = Path.Combine(root, "project");
        var log = new System.Collections.Concurrent.ConcurrentQueue<string>();

        int Build(string[] maps, string? cancelAt = null)
        {
            log.Clear();
            using var cancel = new CancellationTokenSource();
            return Generator.BuildSelected(dump, project, maps, godot, template, line =>
            {
                log.Enqueue(line);
                if (cancelAt is not null && line.StartsWith(cancelAt, StringComparison.Ordinal)) cancel.Cancel();
            }, cancel.Token);
        }
        void Cancelled(string[] maps, string cancelAt)
        {
            var thrown = Assert.Throws<BuildCancelledException>(() => Build(maps, cancelAt));
            Assert.True(thrown.NotUndone.Count == 0, string.Join(Environment.NewLine, log));
            Assert.Contains(log, line => line.StartsWith(cancelAt, StringComparison.Ordinal));
        }

        // A new project: stopped while compiling, and after files were generated.
        foreach (string moment in new[] { "Building the Godot project", "generate map written" })
        {
            Cancelled([Child], moment);
            Assert.False(Directory.Exists(project));
        }

        Assert.True(Build([Child]) == 0, string.Join(Environment.NewLine, log));
        // The log of the cancelled run stays, and Godot rewrites caches of its own.
        bool Ignored(string path) => path == ProjectPaths.BuildLog
            || path.StartsWith(".godot", StringComparison.Ordinal) && !path.StartsWith(".godot/mono/temp", StringComparison.Ordinal);
        var before = Tree(project, Ignored);

        foreach (string moment in new[] { "Adding ", "Building the Godot project", "generate map written" })
        {
            Cancelled([Child, Kokiri], moment);
            Assert.Equal(before, Tree(project, Ignored));
        }
        Assert.Contains("Build cancelled", File.ReadAllText(ProjectPaths.Disk(project, ProjectPaths.BuildLog)));

        // The next build runs as usual.
        Assert.True(Build([Child, Kokiri]) == 0, string.Join(Environment.NewLine, log));
        Assert.True(File.Exists(ProjectPaths.Disk(project, MapPaths.ForBanc(Kokiri).Scene)));
        Assert.False(Directory.Exists(Path.Combine(project, ".ocarina", "run")));
    }
}
