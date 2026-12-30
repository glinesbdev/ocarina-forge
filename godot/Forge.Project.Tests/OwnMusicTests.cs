using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

/// <summary>The author's sounds in place of the game's music: the project's list, what an export makes of it, and what it says.</summary>
[Collection("Headless editor")]
[Trait("Area", "Audio")]
public sealed class OwnMusicTests : IDisposable
{
    const string Id = "local/mine";

    readonly TempFolder _root = new("forge-music");
    readonly string _project;
    readonly DumpFolder _dump;

    public OwnMusicTests()
    {
        _project = Path.Combine(_root.Path, "project");
        Directory.CreateDirectory(_project);
        string dump = SyntheticDump.Write(Path.Combine(_root.Path, "dump"));
        SyntheticMusic.Add(dump);
        _dump = DumpFolder.Open(dump);
    }

    public void Dispose() => _root.Dispose();

    void Write(string path, byte[] data)
    {
        string file = Path.Combine(_project, path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllBytes(file, data);
    }

    void Write(string path, string text) => Write(path, System.Text.Encoding.UTF8.GetBytes(text));

    /// <summary>A sound as Godot leaves one: the author's file, what is said of it, and what was made of it.</summary>
    void Import(string path, string made = "made")
    {
        Write(path, "the author's");
        Write(path + ".import", $"[remap]\n\nimporter=\"wav\"\npath=\"res://.godot/imported/{Path.GetFileName(path)}.sample\"\n");
        Write($".godot/imported/{Path.GetFileName(path)}.sample", made);
    }

    static OwnSound Tone(double hertz, int? loop) => new([[.. Enumerable.Range(0, 30000).Select(i => (float)SyntheticSounds.Wave(i, hertz))]], 48000, loop);

    /// <summary>What the add-on does before an export.</summary>
    string Make(string stream, OwnSound sound)
    {
        var piece = OwnMusic.All(_project).Single(piece => piece.Stream == stream);
        var header = GameStreams.Header(_dump, stream)!;
        string path = OwnMusic.Made(_project, piece, header.Channels, header.LoopStart is not null)!;
        OwnMusic.Make(path, sound, header.Channels);
        return path;
    }

    ModOverlay.Result Export(bool gameFiles = true) => ModOverlay.Collect(_dump, _project, LongshotManifest.Toml, Id, gameFiles);

    [Fact]
    public void TheListIsTheProjectsAndSaysWhatIsWrongWithIt()
    {
        Assert.Empty(OwnMusic.Choices(_project));
        OwnMusic.Put(_project, "BGM_Shop", "res://music/b.wav");
        OwnMusic.Put(_project, "BGM_Field", "res://music/a.ogg");
        Assert.Equal("""
            {
              "format": 1,
              "music": {
                "BGM_Field": "res://music/a.ogg",
                "BGM_Shop": "res://music/b.wav"
              }
            }

            """.ReplaceLineEndings("\n"), File.ReadAllText(Path.Combine(_project, "mod", ".music", "main.json")).ReplaceLineEndings("\n"));
        OwnMusic.Put(_project, "BGM_Shop", null);
        Assert.Equal(["BGM_Field"], OwnMusic.Choices(_project).Keys);
        OwnMusic.Put(_project, "BGM_Field", null);
        Assert.False(File.Exists(OwnMusic.Path(_project)));

        Write(OwnMusic.Shown, "{\"format\": 2, \"music\": {}}");
        Assert.Contains("written by a newer Forge", Assert.Throws<InvalidOperationException>(() => OwnMusic.Choices(_project)).Message);
        Assert.Contains(Export().Warnings, line => line.Contains("The game's music is not replaced by what was chosen there"));
        Write(OwnMusic.Shown, "{\"format\": 1, \"music\": {\"A\": null}}");
        Assert.Throws<InvalidOperationException>(() => OwnMusic.Put(_project, "BGM_Field", "res://a.ogg"));
        Write(OwnMusic.Shown, "{\"format\": 1, \"music\": {\"A\": \"a.ogg\"}}");
        Assert.Throws<InvalidOperationException>(() => OwnMusic.Choices(_project));
    }

    [Fact]
    public void AnExportHasTheSoundAndTellsEveryArchiveOfIt()
    {
        Import("music/a.wav");
        Write("mod/music/BGM_Shop.mp3", "the author's");
        OwnMusic.Put(_project, "BGM_Field", "res://music/a.wav");
        OwnMusic.Put(_project, "BGM_Fanfare", "res://music/a.wav");
        Make("BGM_Field", Tone(500, 2800));
        Make("BGM_Shop", Tone(700, 0));

        var result = Export();
        Assert.Empty(result.Warnings);
        Assert.Null(result.Manifest.Content);
        Assert.Equal(["romfs/Sound/Resource/Stream/BGM_Fanfare.bwav", "romfs/Sound/Resource/Stream/BGM_Field.bwav", "romfs/Sound/Resource/Stream/BGM_Shop.bwav"],
            result.Files.Select(file => file.Path).Order(StringComparer.Ordinal));
        Assert.Equal([$"romfs/{SyntheticMusic.Common}", $"romfs/{SyntheticMusic.Shop}"], result.Copies.Select(copy => copy.Path));
        foreach (var (archive, stream) in new[] { (0, "BGM_Field"), (0, "BGM_Fanfare"), (0, "BGM_Shop"), (1, "BGM_Shop") })
        {
            byte[] made = result.Files.Single(file => file.Path.EndsWith($"/{stream}.bwav", StringComparison.Ordinal)).Data;
            var played = SyntheticSounds.Played(SyntheticSounds.ByArchive(made, ZstdFrames.Decompress(result.Copies[archive].Data, _dump.Dictionaries), stream));
            Assert.Equal(stream == "BGM_Shop" ? 1 : 2, played.Length);
            Assert.All(played, channel => Assert.InRange(SyntheticSounds.Decibels(SyntheticSounds.Tone(30000, stream == "BGM_Shop" ? 700 : 500), channel), 35, double.PositiveInfinity));
        }
        // What was not replaced is as it was.
        byte[] before = _dump.Read(SyntheticMusic.Common), after = ZstdFrames.Decompress(result.Copies[0].Data, _dump.Dictionaries);
        var wide = new SoundArchive(before).Entries.Single(entry => entry.Name == "BGM_Wide");
        Assert.Equal(before[wide.At..], after[wide.At..]);
        // Only a current Longshot takes patches of whole files.
        Assert.DoesNotContain(ModOverlay.Collect(_dump, _project, LongshotManifest.Json, Id).Files, file => file.Path.EndsWith(".bwav", StringComparison.Ordinal));
    }

    [Fact]
    public void WhatCannotBeReplacedSaysWhy()
    {
        Import("music/a.wav");
        foreach (string stream in new[] { "BGM_Wide", "BGM_Lost", "SE_Bell", "BGM_None", "../x", "BGM_Field" }) OwnMusic.Put(_project, stream, "res://music/a.wav");
        OwnMusic.Put(_project, "BGM_Shop", "res://music/gone.wav");
        var warnings = Export().Warnings;
        foreach (string line in new[]
        {
            "in place of BGM_Wide: it has 4 channels", "in place of BGM_Lost: Forge does not find where", "in place of SE_Bell: the game plays it from another file",
            "in place of BGM_None: the game has no long sound of that name", "in place of ../x: the game has no long sound", "in place of BGM_Shop: the file is not there",
            "in place of BGM_Field: it was not read",
        }) Assert.Contains(warnings, said => said.Contains(line, StringComparison.Ordinal));
        Assert.Equal(7, warnings.Count);
        Assert.Empty(Export().Copies);

        // What Godot could not do is kept for the export to say, until the file is another.
        var piece = OwnMusic.All(_project).Single(piece => piece.Stream == "BGM_Field");
        OwnMusic.Failed(OwnMusic.Made(_project, piece, 2)!, "it loops backward");
        Assert.Contains(Export().Warnings, said => said == "res://music/a.wav: not exported in place of BGM_Field: it loops backward.");
        File.Delete(Path.Combine(_project, "music/a.wav.import"));
        Assert.Contains(Export().Warnings, said => said.Contains("Open the project in Godot once", StringComparison.Ordinal));
    }

    [Fact]
    public void ASoundIsMadeOnceAndAgainWhenItsImportChanges()
    {
        Import("music/a.wav");
        OwnMusic.Put(_project, "BGM_Field", "res://music/a.wav");
        string first = Make("BGM_Field", Tone(500, null));
        Assert.StartsWith(Path.Combine(_project, ".ocarina", "music"), first);
        var piece = OwnMusic.All(_project).Single();
        Assert.Equal(first, OwnMusic.Made(_project, piece, 2));
        Assert.NotEqual(first, OwnMusic.Made(_project, piece, 1));
        // (the game's goes round, and this one does not)
        Assert.Contains("Turn its loop on in Godot's Import tab", Assert.Single(Export().Warnings));
        Import("music/a.wav", "with a loop");
        string second = OwnMusic.Made(_project, piece, 2)!;
        Assert.NotEqual(first, second);
        OwnMusic.Tidy(_project, [second]);
        Assert.False(File.Exists(first));
    }

    [Fact]
    public void AChoiceWinsOverAFileAndTheAuthorsOwnModuleOverBoth()
    {
        Import("music/a.wav");
        Write("mod/music/BGM_Field.ogg", "the author's");
        OwnMusic.Put(_project, "BGM_Field", "res://music/a.wav");
        Make("BGM_Field", Tone(500, 0));
        Assert.Equal("mod/music/BGM_Field.ogg: not used, because res://music/a.wav is played in place of BGM_Field.", Assert.Single(Export().Warnings));

        Write("mod/" + ModOverlay.ContentModule, "import { sound } from \"longshot/content\";\nsound({ replace: \"BGM_Field\", file: \"music/BGM_Field.ogg\" });\n");
        OwnMusic.Put(_project, "BGM_Field", null);
        var result = Export();
        Assert.Contains(result.Warnings, line => line.Contains("It is likely to crackle", StringComparison.Ordinal));
        Assert.Contains(result.Files, file => file.Path == "music/BGM_Field.ogg");
        Assert.DoesNotContain(result.Files, file => file.Path.EndsWith(".bwav", StringComparison.Ordinal));
        Assert.Empty(result.Copies);
    }

    [Fact]
    public void AFileOfTheModsOwnIsNotWrittenOver()
    {
        Import("music/a.wav");
        OwnMusic.Put(_project, "BGM_Field", "res://music/a.wav");
        Make("BGM_Field", Tone(500, 0));
        Write("mod/romfs/" + StreamFile.PathOf("BGM_Field"), "mine");
        var result = Export();
        Assert.Contains(result.Warnings, line => line.Contains("your mod/ folder has romfs/Sound/Resource/Stream/BGM_Field.bwav", StringComparison.Ordinal));
        Assert.Empty(result.Copies);
    }

    [Fact]
    public void ARenamedSoundIsFollowedAndADeletedOneIsSaid()
    {
        OwnMusic.Put(_project, "BGM_Field", "res://music/a.wav");
        OwnMusic.Put(_project, "BGM_Shop", "res://tunes/b.wav");
        Assert.True(OwnMusic.Uses(_project, "res://music/"));
        Assert.False(OwnMusic.Uses(_project, "res://sounds/"));
        var moved = ModFileChanges.Moved(_project, [("music/a.wav", "songs/a.wav")], null);
        Assert.Contains(moved.Done, line => line == "What is played in place of BGM_Field follows the new name.");
        Assert.Equal("res://songs/a.wav", OwnMusic.Choices(_project)["BGM_Field"]);
        var gone = ModFileChanges.Deleted(_project, ["tunes/"]);
        Assert.Contains("It was played in place of the game's BGM_Shop", Assert.Single(gone.Problems).ToString());
    }

    [GodotFact]
    public async Task GodotsSoundsAreInTheModAsTheyAre()
    {
        string dump = Path.Combine(_root.Path, "dump"), made = Path.Combine(_root.Path, "made"), mods = Path.Combine(_root.Path, "mods");
        Assert.Equal(0, GodotRun.Forge("new", dump, made, "--template", ProjectScaffold.FindTemplate(null), "--map", "Banc/HyruleField/HyruleField_Child_Static.bcett.byml"));
        string Import(int compress, int loop) => $"[remap]\n\nimporter=\"wav\"\ntype=\"AudioStreamWAV\"\n\n[deps]\n\n[params]\n\nforce/8_bit=false\nforce/mono=false\nforce/max_rate=false\n"
            + $"force/max_rate_hz=44100\nedit/trim=false\nedit/normalize=false\nedit/loop_mode={loop}\nedit/loop_begin=9000\nedit/loop_end=-1\ncompress/mode={compress}\n";
        foreach (var (name, compress, loop) in new[] { ("plain", 0, 2), ("small", 2, 1), ("back", 0, 3) })
        {
            Directory.CreateDirectory(Path.Combine(made, "music"));
            File.WriteAllBytes(Path.Combine(made, "music", name + ".wav"), SyntheticMusic.Wav(44100, 44100, 440, 660));
            File.WriteAllText(Path.Combine(made, "music", name + ".wav.import"), Import(compress, loop));
        }
        Directory.CreateDirectory(Path.Combine(made, "mod", "music"));
        File.WriteAllBytes(Path.Combine(made, "mod", "music", "BGM_Shop.wav"), SyntheticMusic.Wav(48000, 30000, 550));
        OwnMusic.Put(made, "BGM_Field", "res://music/plain.wav");
        OwnMusic.Put(made, "BGM_Fanfare", "res://music/small.wav");
        await GodotRun.Passes(made, "--import");

        string log = await GodotRun.Passes(made, "--", "--export-longshot", mods, "--mod-id", Id);
        string mod = LongshotPackage.ModFolder(mods, Id);
        byte[] archive = LsPatch.Apply(_dump.Read(SyntheticMusic.Common), File.ReadAllBytes(Path.Combine(mod, "romfs", SyntheticMusic.Common + ".lspatch")));
        foreach (var (stream, close) in new[] { ("BGM_Field", 40), ("BGM_Fanfare", 30) })
        {
            byte[] file = File.ReadAllBytes(Path.Combine(mod, "romfs", StreamFile.PathOf(stream)));
            int? loop = StreamFile.Read(file).LoopStart;
            var played = SyntheticSounds.Played(SyntheticSounds.ByArchive(file, archive, stream));
            Assert.Equal(SyntheticSounds.Played(file)[0], played[0]);
            int before = 0;
            if (stream == "BGM_Field") Assert.InRange(before = loop!.Value - 9796, 0, 13);
            else Assert.Null(loop);
            Assert.Equal(48000 + before, played[0].Length);
            // The same tones at the same time: one sample off would be 25 dB.
            for (int c = 0; c < 2; c++)
                Assert.InRange(SyntheticSounds.Decibels(SyntheticSounds.Tone(47000, 440 + 220 * c)[500..], played[c][(before + 500)..(before + 47000)]), close, double.PositiveInfinity);
        }
        // A file of mod/music goes round whole, as the game's does.
        byte[] shop = File.ReadAllBytes(Path.Combine(mod, "romfs", StreamFile.PathOf("BGM_Shop")));
        Assert.InRange(SyntheticSounds.Decibels(SyntheticSounds.Tone(30000, 550), SyntheticSounds.Played(shop)[0]), 35, double.PositiveInfinity);
        Assert.Equal(0, StreamFile.Read(shop).LoopStart);
        Assert.DoesNotContain("played once", log);

        // A second export makes nothing again, and one that goes backward is refused.
        var kept = Directory.GetFiles(Path.Combine(made, ".ocarina", "music")).ToDictionary(path => path, File.GetLastWriteTimeUtc);
        Assert.Equal(3, kept.Count);
        OwnMusic.Put(made, "BGM_Fanfare", "res://music/back.wav");
        log = await GodotRun.Passes(made, "--", "--export-longshot", mods, "--mod-id", Id);
        Assert.Contains("res://music/back.wav: not exported in place of BGM_Fanfare: it loops backward", log);
        Assert.Equal(2, kept.Count(file => File.Exists(file.Key) && File.GetLastWriteTimeUtc(file.Key) == file.Value));
        Assert.False(File.Exists(Path.Combine(mod, "romfs", StreamFile.PathOf("BGM_Fanfare"))));
    }
}
