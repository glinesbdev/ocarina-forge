using System.Text.Json;
using Xunit;

namespace OcarinaForge.Project.Tests;

/// <summary>The project's "Longshot Mod" preset as Forge reads and makes it without Godot, and where an export goes.</summary>
[Trait("Area", "Core")]
public sealed class ExportPresetTests : IDisposable
{
    /// <summary>A preset of another platform as Godot writes it, with a script over many lines that has lines like a section's.</summary>
    const string Other = """
        [preset.0]

        name="Windows \"Desktop\""
        platform="Windows Desktop"
        export_path="../game.exe"

        [preset.0.options]

        custom_template/debug=""
        ssh_remote_deploy/run_script="Expand-Archive -LiteralPath '{temp_dir}'
        [preset.1]
        platform=\"Longshot Mod\"
        mod/id=\"local/wrong\""
        list=["[preset.1]",
        "a"]

        """;

    readonly TempFolder _root = new("forge-preset");
    string Project => Path.Combine(_root.Path, "my-project");
    string Preset => ExportPreset.PathOf(Project);

    public ExportPresetTests() => ManifestStore.SaveRequest(Project, new ProjectRequest
    {
        Dump = "dump", ModsFolder = "D:/game/mods", RemoveActors = true, CopyCollision = true, MoveCollision = false, RomFsFiles = false,
    });

    public void Dispose() => _root.Dispose();

    void Own(string text)
    {
        Directory.CreateDirectory(ModOverlay.Path(Project));
        File.WriteAllText(Path.Combine(ModOverlay.Path(Project), LongshotManifest.Toml), text);
    }

    [Fact]
    public void AProjectFromBeforeGetsItsPresetOnce()
    {
        var before = ExportOptions.Of(Project);
        Assert.Equal(new ExportOptions("local/my-project", "", "0.1.0", true, false, true, false, false), before);

        Assert.True(ExportPreset.MakeOnce(Project));

        Assert.Equal(before, ExportPreset.Read(Project));
        Assert.DoesNotContain("D:/", File.ReadAllText(Preset));
        Assert.Contains("export_path=\"mod.toml\"", File.ReadAllText(Preset));
        Assert.False(ExportPreset.MakeOnce(Project));

        // One the author deletes is not made again.
        File.Delete(Preset);
        Assert.False(ExportPreset.MakeOnce(Project));
        Assert.False(File.Exists(Preset));
        Assert.Equal(before, ExportOptions.Of(Project));
    }

    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    public void OtherPresetsStayAsTheyAre(string line)
    {
        string other = Other.ReplaceLineEndings(line);
        File.WriteAllText(Preset, other);
        Assert.Null(ExportPreset.Read(Project));

        Assert.True(ExportPreset.MakeOnce(Project));

        string text = File.ReadAllText(Preset);
        Assert.StartsWith(other, text);
        Assert.Equal(line == "\r\n", text[other.Length..].Contains('\r'));
        Assert.Contains($"[preset.1]{line}{line}name=\"Longshot Mod\"{line}", text[other.Length..]);
        Assert.Equal("local/my-project", ExportPreset.Read(Project)!.Id);
    }

    [Fact]
    public void AProjectWithAPresetGetsNoSecond()
    {
        string mine = ExportPreset.With("", ExportOptions.Of(Project) with { Id = "me/mine" });
        File.WriteAllText(Preset, mine);
        Assert.False(ExportPreset.MakeOnce(Project));
        Assert.Equal(mine, File.ReadAllText(Preset));
    }

    [Fact]
    public void ThePresetHasTheSay()
    {
        var options = new ExportOptions("me/other-name", "A \"name\" \\ of mine", "1.20.3", false, true, false, true, true);
        File.WriteAllText(Preset, ExportPreset.With(Other, options));

        Assert.Equal(options, ExportOptions.Of(Project));
        Assert.Equal("me/other-name", ExportOptions.ModId(Project));
        Assert.Equal(options.Name, options.ShownName);
        Assert.Equal("other name", (options with { Name = " " }).ShownName);

        var request = ManifestStore.LoadRequest(Project);
        options.Into(request);
        Assert.Equal(options, ExportOptions.Kept(Project, request) with { Id = options.Id, Name = options.Name, Version = options.Version });
    }

    [Fact]
    public void TheAuthorsOwnIdIsTheMods()
    {
        File.WriteAllText(Preset, ExportPreset.With("", ExportOptions.Of(Project) with { Id = "me/preset" }));
        Own("id = \"me/own\"\nname = \"Own\"\nversion = \"1.0.0\"\n");
        Assert.Equal("me/own", ExportOptions.Of(Project).Id);
        Assert.Equal("me/own", ExportOptions.ModId(Project));

        // One without an id Longshot takes has none to use.
        Own("id = \"no owner\"\n");
        Assert.Equal("me/preset", ExportOptions.ModId(Project));
        File.Delete(Preset);
        Assert.Equal("local/my-project", ExportOptions.ModId(Project));
    }

    [Theory]
    [InlineData("local/mod", "", "0.1.0", null)]
    [InlineData("local/mod", "", "65535.0.10", null)]
    [InlineData("", "", "0.1.0", "mod ID")]
    [InlineData("mod", "", "0.1.0", "mod ID")]
    [InlineData("local/mod", "two\nlines", "0.1.0", "name")]
    [InlineData("local/mod", "", "1.0", "version")]
    [InlineData("local/mod", "", "1.0.01", "version")]
    [InlineData("local/mod", "", "1.0.65536", "version")]
    [InlineData("local/mod", "", "1.0.0-beta", "version")]
    public void WhatIsWrongIsSaid(string id, string name, string version, string? said)
    {
        string? problem = new ExportOptions(id, name, version, false, false, false, false, false).Problem();
        if (said is null) Assert.Null(problem);
        else Assert.Contains(said, problem);
    }

    [Fact]
    public void AMadeManifestHasTheVersion()
    {
        string mods = Path.Combine(_root.Path, "mods");
        var none = new Dictionary<string, List<LongshotPackage.PlacementEdit>>();
        Assert.True(LongshotPackage.WriteFolder(mods, "me/mine", "Mine", none, patches: [("textures/a.png", [1])], version: "2.3.4"));
        Assert.Contains("version = \"2.3.4\"", File.ReadAllText(Path.Combine(mods, "mine", "mod.toml")));
    }

    /// <summary>An export under the project's name, from before the author's own id had the say, would stay beside the new one.</summary>
    [Fact]
    public void AnEarlierExportOfTheSameModIsNamed()
    {
        string mods = Path.Combine(_root.Path, "mods");
        var none = new Dictionary<string, List<LongshotPackage.PlacementEdit>>();
        byte[] own = "id = \"me/own\"\nname = \"Own\"\nversion = \"1.0.0\"\n"u8.ToArray();
        var manifest = new ModManifest(Own: own, OwnRead: new OwnManifest(own));
        var notes = new List<string>();
        Assert.True(LongshotPackage.WriteFolder(mods, "local/my-project", "x", none, patches: [("textures/a.png", [1])], notes: notes, manifest: manifest));
        Assert.True(LongshotPackage.WriteFolder(mods, "local/my-project", "x", none, patches: [("textures/a.png", [1])], notes: notes, manifest: manifest));
        Assert.DoesNotContain(notes, note => note.Contains("earlier export"));

        Assert.True(LongshotPackage.WriteFolder(mods, "me/own", "x", none, patches: [("textures/a.png", [1])], notes: notes, manifest: manifest));
        Assert.Contains(Path.Combine(mods, "my-project"), Assert.Single(notes, note => note.Contains("earlier export")));
        Assert.True(Directory.Exists(Path.Combine(mods, "my-project")));
    }

    [Fact]
    public void APathStandsForAModsFolder()
    {
        string mods = Path.Combine(_root.Path, "profile", "mods"), mod = Path.Combine(mods, "a-mod"), deep = Path.Combine(mod, "romfs", "Banc");
        string old = Path.Combine(mods, "me", "older"), project = Path.Combine(_root.Path, "mods", "work", "project");
        foreach (string folder in new[] { deep, old, project }) Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(mod, "mod.toml"), "");
        File.WriteAllText(Path.Combine(old, "mod.json"), "{}");

        // The folder, a file chosen in it, a mod in it or something in that, and the profile it is in.
        foreach (string path in new[] { mods, mods + "/", Path.Combine(mods, "mod.toml"), mod, Path.Combine(mod, "mod.toml"),
            Path.Combine(mod, "new.toml"), deep, old, Path.Combine(mods, "not-there-yet"), Path.GetDirectoryName(mods)! })
            Assert.Equal(mods, ExportPath.Output(Project, path, ""));

        // Nothing chosen: the one of this computer.
        foreach (string path in new[] { "", "mod.toml", "res://mod.toml", Path.Combine(Project, "mod.toml") })
        {
            Assert.Equal(mods, ExportPath.Output(Project, path, mods));
            Assert.Equal(ExportPath.NoFolder, Assert.Throws<InvalidOperationException>(() => ExportPath.Output(Project, path, "")).Message);
        }

        // A folder that only lies somewhere below one named mods is not a mod's.
        foreach (string path in new[] { project, Path.Combine(_root.Path, "else", "mod.toml") })
            Assert.Contains("not named mods", Assert.Throws<InvalidOperationException>(() => ExportPath.Output(Project, path, mods)).Message);

        string package = Path.Combine(_root.Path, "a.lsmod");
        Assert.Equal(package, ExportPath.Output(Project, package, ""));
        Assert.Equal(Path.Combine(Project, "out", "a.lsmod"), ExportPath.Output(Project, "out/a.lsmod", mods));
    }

    [Theory]
    [InlineData("mod.toml", true)]
    [InlineData("res://out/a.lsmod", true)]
    [InlineData("..out/a.lsmod", true)]
    [InlineData("../a.lsmod", false)]
    [InlineData("Z:/a.lsmod", false)]
    public void APathOfThisComputerIsKnown(string path, bool inside)
    {
        if (path[0] == 'Z' && !OperatingSystem.IsWindows()) path = "/a.lsmod";
        Assert.Equal(inside, ExportPath.IsInside(Project, path));
    }
}
