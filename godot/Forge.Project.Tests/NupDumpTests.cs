using System.Text;
using Xunit;

namespace OcarinaForge.Project.Tests;

[Trait("Area", "Core")]
public sealed class NupDumpTests : IDisposable
{
    readonly string _root = Path.Combine(Path.GetTempPath(), "forge-nup-" + Guid.NewGuid().ToString("N"));

    public NupDumpTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    string Nup(string name = "Zelda Game [0400].nup", int size = 100)
    {
        string path = Path.Combine(_root, name);
        File.WriteAllBytes(path, new byte[size]);
        return path;
    }

    string Touch(string relative, string text = "x")
    {
        string path = Path.Combine(_root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        return path;
    }

    // ---- finding the builder ----

    [Fact]
    public void FindsTheLauncherBuilderInItsVersionFolder()
    {
        string local = Path.Combine(_root, "local");
        Touch(@"local\LongshotLauncher\versions\nightly-1\Longshot.exe");
        Touch(@"local\LongshotLauncher\versions\nightly-1\longshot_release.json", "{}");

        var found = LongshotBuilder.Find(null, local, Path.Combine(_root, "none"), "");

        Assert.NotNull(found);
        Assert.EndsWith(@"nightly-1\Longshot.exe", found.Program);
        Assert.Contains("Launcher", found.Where);
    }

    [Fact]
    public void ReadsTheLaunchersMovedDataFolder()
    {
        string local = Path.Combine(_root, "local"), moved = Path.Combine(_root, "elsewhere");
        Touch(@"local\LongshotLauncher\launcher-settings.json", "{\"dataFolder\": " + System.Text.Json.JsonSerializer.Serialize(moved) + "}");
        Touch(@"elsewhere\versions\v3\Longshot.exe");
        Touch(@"elsewhere\versions\v3\longshot_release.json", "{}");

        var found = LongshotBuilder.Find(null, local, Path.Combine(_root, "none"), "");

        Assert.NotNull(found);
        Assert.StartsWith(moved, found.Program);
        Assert.Contains(moved, string.Join('\n', LongshotBuilder.Places(local, null)) + moved);
    }

    [Fact]
    public void PicksTheNewestVersionAndDownloadsAndTheSettingToo()
    {
        string local = Path.Combine(_root, "local");
        string old = Touch(@"local\LongshotLauncher\versions\old\Longshot.exe");
        Touch(@"local\LongshotLauncher\versions\old\longshot_release.json", "{}");
        Directory.SetLastWriteTimeUtc(Path.GetDirectoryName(old)!, DateTime.UtcNow.AddDays(-5));
        string fresh = Touch(@"local\LongshotLauncher\versions\fresh\Longshot.exe");
        Touch(@"local\LongshotLauncher\versions\fresh\longshot_release.json", "{}");

        Assert.Equal(fresh, LongshotBuilder.Find(null, local, Path.Combine(_root, "none"), "")!.Program);

        string download = Touch(@"dl\longshot-builder-3.3-windows-x64.exe");
        // With no launcher, the release file in Downloads.
        Assert.Equal(download, LongshotBuilder.Find(null, Path.Combine(_root, "empty"), Path.Combine(_root, "dl"), "")!.Program);
        // What the user set comes before the rest, when it is a builder.
        Assert.Equal(download, LongshotBuilder.Find(download, local, null, "")!.Program);
        Assert.Equal(download, LongshotBuilder.Find(null, Path.Combine(_root, "empty"), null, download)!.Program);
    }

    [Fact]
    public void FindsNothingWhereThereIsNoBuilderAndSaysWhereItLooked()
    {
        Assert.Null(LongshotBuilder.Find(null, Path.Combine(_root, "empty"), Path.Combine(_root, "none"), ""));
        // A game's own program is not a builder, in the launcher's folder or beside romfs.
        string local = Path.Combine(_root, "local");
        Touch(@"local\LongshotLauncher\versions\x\Longshot.exe");
        Assert.Null(LongshotBuilder.Find(null, local, Path.Combine(_root, "none"), ""));

        var places = LongshotBuilder.Places(local, Path.Combine(_root, "Downloads"));
        Assert.Contains(places, place => place.Contains("LONGSHOT_BUILDER_EXE"));
        Assert.Contains(places, place => place.EndsWith(@"versions\<version>\Longshot.exe"));
        Assert.Contains(places, place => place.EndsWith(@"longshot-builder-<version>-windows-x64.exe"));
    }

    [Fact]
    public void RefusesAProgramThatCouldStartTheGame()
    {
        string game = Path.Combine(_root, "game");
        Directory.CreateDirectory(Path.Combine(game, "romfs"));
        Touch(@"game\longshot-builder.exe");
        Touch(@"game\longshot.exe");
        Touch(@"tools\longshot-game.exe");
        Touch(@"tools\Longshot.exe");
        Touch(@"tools\longshot-builder.exe");
        Touch(@"tools\LongshotBuilder.exe");

        Assert.NotNull(LongshotBuilder.Refusal(Path.Combine(game, "longshot-builder.exe")));
        Assert.NotNull(LongshotBuilder.Refusal(Path.Combine(game, "longshot.exe")));
        Assert.NotNull(LongshotBuilder.Refusal(Path.Combine(_root, "tools", "longshot-game.exe")));
        // Longshot.exe is the builder only in a launcher's version folder, which has the release file.
        Assert.NotNull(LongshotBuilder.Refusal(Path.Combine(_root, "tools", "Longshot.exe")));
        Assert.NotNull(LongshotBuilder.Refusal(Path.Combine(_root, "tools", "LongshotBuilder.exe")));
        Assert.Null(LongshotBuilder.Refusal(Path.Combine(_root, "tools", "longshot-builder.exe")));
        Assert.NotNull(LongshotBuilder.Refusal(""));
        Assert.NotNull(LongshotBuilder.Refusal(Path.Combine(_root, "missing-builder.exe")));
    }

    [Fact]
    public void KnowsWhichCommandsAProgramHas()
    {
        string file = Touch("prog.bin", "usage: longshot-builder extract-romfs --game");
        Assert.True(LongshotBuilder.Has(file, "extract-romfs"));
        Assert.False(LongshotBuilder.Has(file, "mod check"));
        // A name that straddles the end of a read block is still found.
        string big = Path.Combine(_root, "big.bin");
        using (var stream = File.Create(big))
        {
            stream.Write(new byte[(1 << 20) - 5]);
            stream.Write(Encoding.ASCII.GetBytes("mod check"));
            stream.Write(new byte[100]);
        }
        Assert.True(LongshotBuilder.Has(big, "mod check"));
    }

    // ---- the .nup ----

    [Fact]
    public void GivesEachNupItsOwnFolderAndKnowsWhenItIsReady()
    {
        string nup = Nup(), root = Path.Combine(_root, "dumps");
        string folder = NupDump.Folder(nup, root);

        Assert.StartsWith(root, folder);
        Assert.Contains("ZeldaGame0400", Path.GetFileName(folder));
        Assert.Equal(folder, NupDump.Folder(nup, root));
        Assert.NotEqual(folder, NupDump.Folder(Nup("Other.nup"), root));
        Assert.True(NupDump.IsNup(nup));
        Assert.False(NupDump.IsNup(Touch("a.txt")));
        Assert.Null(NupDump.Ready(nup, root));
        Assert.Equal(100, NupDump.Needed(nup));
        Assert.Null(NupDump.SpaceProblem(root, 1));
        Assert.NotNull(NupDump.SpaceProblem(root, long.MaxValue));
    }

    [Fact]
    public void KeepsExtractedGamesInTheUsersGamesFolderUnlessToldElse()
    {
        string profile = Path.Combine(_root, "Users", "someone");
        Assert.Equal(Path.Combine(profile, "Games"), NupDump.DefaultRoot(profile));
        Assert.Equal(NupDump.DefaultRoot(), NupDump.Root(null));
        Assert.Equal(NupDump.DefaultRoot(), NupDump.Root("  "));
        string elsewhere = Path.Combine(_root, "elsewhere");
        Assert.Equal(elsewhere, NupDump.Root(elsewhere));
    }

    [Fact]
    public void AnExtractionMadeInTheEarlierPlaceStillCounts()
    {
        string nup = Nup(), earlier = Path.Combine(_root, "earlier"), chosen = Path.Combine(_root, "chosen");
        string folder = NupDump.Folder(nup, earlier);
        Directory.CreateDirectory(Path.Combine(folder, "romfs"));
        var info = new FileInfo(nup);
        File.WriteAllText(Path.Combine(folder, ".forge-nup.json"),
            $"{{\"length\": {info.Length}, \"ticks\": {info.LastWriteTimeUtc.Ticks}}}");

        Assert.Null(NupDump.Ready(nup, chosen, Path.Combine(_root, "none")));
        Assert.Equal(folder, NupDump.Ready(nup, chosen, earlier));
    }

    [Fact]
    public void ReadsTheBuildersEvents()
    {
        Assert.Equal(0.5, NupDump.ReadEvent("""{"v":1,"type":"progress","stage":"read","fraction":0.5,"overall":0.1}""").Step!.Fraction);
        Assert.Equal(0.25, NupDump.ReadEvent("""{"v":1,"type":"progress","bytes":25,"total":100}""").Step!.Fraction);
        Assert.Equal("No room", NupDump.ReadEvent("""{"v":1,"type":"error","code":"disk_full","text":"No room"}""").Error);
        Assert.True(NupDump.ReadEvent("""{"v":1,"type":"done","folder":"x"}""").Done);
        Assert.Equal("Reading", NupDump.ReadEvent("""{"v":1,"type":"stage","stage":"read","text":"Reading"}""").Step!.Text);
        Assert.Null(NupDump.ReadEvent("not json").Step);
    }

    [Fact]
    public void ExtractsWithTheBuilderAndKeepsTheResult()
    {
        if (!OperatingSystem.IsWindows()) return;
        string builder = FakeBuilder(works: true);
        string nup = Nup(), root = Path.Combine(_root, "dumps");
        var seen = new List<double>();

        string folder = NupDump.Extract(builder, nup, step => seen.Add(step.Fraction), root);

        Assert.Equal(NupDump.Folder(nup, root), folder);
        Assert.True(File.Exists(Path.Combine(folder, "romfs", "made.txt")));
        Assert.Contains(0.5, seen);
        Assert.Equal(folder, NupDump.Ready(nup, root));
        // The arguments are the documented ones, with the command first.
        Assert.StartsWith("extract-romfs --output json --game", File.ReadAllText(Path.Combine(_root, "args.txt")).Trim());
        // Another .nup file at that path (a new size) is not the one extracted.
        File.WriteAllBytes(nup, new byte[200]);
        Assert.Null(NupDump.Ready(nup, root));
    }

    [Fact]
    public void AFailedExtractionLeavesNothingBehindAndSaysWhy()
    {
        if (!OperatingSystem.IsWindows()) return;
        string builder = FakeBuilder(works: false);
        string nup = Nup(), root = Path.Combine(_root, "dumps");

        var ex = Assert.Throws<InvalidOperationException>(() => NupDump.Extract(builder, nup, null, root));

        Assert.Contains("The disk is full", ex.Message);
        Assert.False(Directory.Exists(Path.Combine(NupDump.Folder(nup, root), "romfs")));
        Assert.Null(NupDump.Ready(nup, root));
        // A program that is not a builder is never started.
        string game = Touch(@"tools\longshot-game.exe", "extract-romfs");
        Assert.Throws<InvalidOperationException>(() => NupDump.Extract(game, nup, null, root));
        // Nor one that lacks the command.
        string old = Touch(@"tools\longshot-builder-old.cmd", "@echo off");
        Assert.Contains("extract-romfs", Assert.Throws<InvalidOperationException>(() => NupDump.Extract(old, nup, null, root)).Message);
    }

    /// <summary>A batch file that stands in for the builder: it records its arguments and says what a builder would.</summary>
    string FakeBuilder(bool works)
    {
        string script = works
            ? $$"""
              @echo off
              rem extract-romfs (this word is how a program is known to have the command)
              echo %* > "{{Path.Combine(_root, "args.txt")}}"
              mkdir "%~7\romfs"
              echo made > "%~7\romfs\made.txt"
              echo {"v":1,"type":"progress","stage":"read","fraction":0.5,"overall":0.07}
              echo {"v":1,"type":"done","folder":"x","seconds":1}
              """
            : """
              @echo off
              rem extract-romfs
              echo {"v":1,"type":"error","code":"disk_full","text":"The disk is full"}
              exit /b 1
              """;
        return Touch(works ? @"tools\longshot-builder-fake.cmd" : @"tools\longshot-builder-failing.cmd", script);
    }
}
