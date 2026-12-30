using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

/// <summary>The game's icons in a project, made of the player's own dump: the files, how one is known again, and that no mod gets one.</summary>
[Trait("Area", "UI")]
public sealed class GameIconsTests : IDisposable
{
    readonly TempFolder _root = new("forge-game-icons");
    string Project => Path.Combine(_root.Path, "project");
    string Dump => Path.Combine(_root.Path, "dump");
    string Disk(string path) => Path.Combine(Project, path["res://".Length..]);

    const string Item = "res://textures/icons/items/Item_MoonDisc.png", Well = "res://textures/icons/map/MapIconWell_00.png", Dot = "res://textures/icons/menus/DotMask_00.png",
        Frame = "res://textures/icons/frames/NextActionWinBg_00.png";

    public GameIconsTests()
    {
        Directory.CreateDirectory(Project);
        SyntheticIcons.Write(Dump);
    }

    public void Dispose() => _root.Dispose();

    int Write() => GameIcons.Write(Project, DumpFolder.Open(Dump));

    [Fact]
    public void TheyAreWrittenOnceAndAgainForAnotherDump()
    {
        Assert.Equal(5, Write());
        Assert.Equal([Frame, Item, Well, "res://textures/icons/menus/Clear_00.png", Dot], GameIcons.Files(Project).Order(StringComparer.Ordinal));
        var (rgba, width, height) = PngImage.Decode(File.ReadAllBytes(Disk(Item)));
        Assert.Equal((16, 8, 10), (width, height, rgba[0]));
        // A piece of a frame is whole, with what is clear of it.
        Assert.Equal((300, 8), PngImage.Decode(File.ReadAllBytes(Disk(Frame))) is var piece ? (piece.Width, piece.Height) : default);
        var before = File.GetLastWriteTimeUtc(Disk(Dot));
        Assert.Equal(0, Write());
        // One that was deleted comes back, and the others are not written again.
        File.Delete(Disk(Item));
        Assert.Equal(1, Write());
        Assert.Equal(before, File.GetLastWriteTimeUtc(Disk(Dot)));
        // Another dump: only what is another picture is written.
        File.WriteAllBytes(Path.Combine(Dump, "romfs", GameIconReader.ItemFolder, SyntheticIcons.Item + ".bntx"), BntxReader.WriteLinear("Whole", 4, 4, 0x0B06, [.. Enumerable.Repeat((byte)200, 64)]));
        Assert.Equal(1, Write());
        Assert.Equal(4, PngImage.Decode(File.ReadAllBytes(Disk(Item))).Width);
    }

    [Fact]
    public void ADumpWithoutIconsMakesNoFolder()
    {
        Directory.Delete(Path.Combine(Dump, "romfs", "UI"), true);
        Assert.Equal(0, Write());
        Assert.False(Directory.Exists(Path.Combine(Project, "textures")));
    }

    [Fact]
    public void OneIsKnownByItsPlaceAndACopyByItsRemark()
    {
        Write();
        Assert.Equal((GameIcons.Items, "Item_MoonDisc"), GameIcons.Of(Project, Item));
        Assert.Equal((GameIcons.Map, "MapIconWell_00"), GameIcons.Of(Project, Well));
        Assert.Equal((GameIcons.Menus, "DotMask_00"), GameIcons.Of(Project, Dot));
        Assert.Equal((GameIcons.Frames, "NextActionWinBg_00"), GameIcons.Of(Project, Frame));
        Assert.Equal((Item, Dot, null, null), (GameIcons.Find(Project, "Item_MoonDisc"), GameIcons.Find(Project, "DotMask_00"), GameIcons.Find(Project, "Nothing"), GameIcons.Find(Project, "../a")));
        File.Copy(Disk(Item), Path.Combine(Project, "mine.png"));
        Assert.Equal((GameIcons.Items, "Item_MoonDisc"), GameIcons.Of(Project, "res://mine.png"));
        File.WriteAllBytes(Path.Combine(Project, "own.png"), PngImage.Encode(new byte[4], 1, 1));
        Assert.Null(GameIcons.Of(Project, "res://own.png"));
        Assert.Null(GameIcons.Of(Project, "res://gone.png"));
    }

    [Fact]
    public void NoModGetsOne()
    {
        Write();
        ModOverlay.Create(Project);
        string copy = Path.Combine(Project, "mine.png");
        File.Copy(Disk(Item), copy);
        Assert.Equal(GameIcons.NotYours, ActorLooks.PngProblem(copy));
        string mod = ModOverlay.Path(Project);
        foreach (string folder in new[] { "assets", "textures" })
        {
            Directory.CreateDirectory(Path.Combine(mod, folder));
            File.Copy(copy, Path.Combine(mod, folder, "mine.png"));
        }
        var overlay = ModOverlay.Collect(DumpFolder.Open(Dump), Project, LongshotManifest.Toml, "local/test");
        Assert.DoesNotContain(overlay.Files, file => file.Path.EndsWith("mine.png", StringComparison.Ordinal));
        Assert.Equal(2, overlay.Warnings.Count(text => text.Contains("mine.png") && text.Contains("the game's own pictures")));
    }

    /// <summary>The game's letters are in the project for Godot to show, once, and in no mod.</summary>
    [Fact]
    public void TheFontsAreInTheProjectAndInNoMod()
    {
        byte[] font = [.. "OTTO"u8, 9, 8, 7, 6];
        string folder = Path.Combine(Dump, "romfs", GameFontReader.Folder);
        Directory.CreateDirectory(folder);
        foreach (string name in new[] { GameFonts.Text, GameFonts.Title }) File.WriteAllBytes(Path.Combine(folder, name + ".bfotf"), GameFontReader.Close([.. font, (byte)name.Length], 77));
        // (one the dump has not is not there, and nothing else is the worse for it)
        Assert.Equal(2, GameFonts.Write(Project, DumpFolder.Open(Dump)));
        Assert.Equal(0, GameFonts.Write(Project, DumpFolder.Open(Dump)));
        Assert.Equal([.. font, (byte)GameFonts.Text.Length], File.ReadAllBytes(Disk(GameFonts.FileOf(GameFonts.Text))));
        Assert.Equal((400, 600, 500, null), (GameFonts.WeightOf(GameFonts.FileOf(GameFonts.Text)), GameFonts.WeightOf(GameFonts.FileOf(GameFonts.Strong)), GameFonts.WeightOf(GameFonts.FileOf(GameFonts.Title)), GameFonts.WeightOf("res://mine.otf")));
        ModOverlay.Create(Project);
        string assets = Path.Combine(ModOverlay.Path(Project), "assets");
        Directory.CreateDirectory(assets);
        File.Copy(Disk(GameFonts.FileOf(GameFonts.Title)), Path.Combine(assets, "letters.otf"));
        File.WriteAllBytes(Path.Combine(assets, "mine.otf"), font);
        var overlay = ModOverlay.Collect(DumpFolder.Open(Dump), Project, LongshotManifest.Toml, "local/test");
        Assert.DoesNotContain(overlay.Files, file => file.Path.EndsWith("letters.otf", StringComparison.Ordinal));
        Assert.Contains(overlay.Files, file => file.Path.EndsWith("mine.otf", StringComparison.Ordinal));
        Assert.Contains("the game's own fonts", Assert.Single(overlay.Warnings, text => text.Contains("letters.otf")));
    }

    static ScreenNode Shows(string name, ScreenPicture picture, float across = 64, float down = 32) => new() { Name = name, Class = "TextureRect", Offsets = [0, 0, across, down], Size = [across, down], Picture = picture };

    static OwnScreen Hud(params ScreenNode[] nodes) => new(OwnScreens.SceneOf("Purse"), OwnScreens.Hud, new ScreenNode { Name = "Purse", Anchors = [0, 0, 1, 1], Size = [1280, 720], Children = [.. nodes] });

    [Fact]
    public void AScreenNamesTheIconAndLongshotShowsWhatTheGameHas()
    {
        string Of(ScreenPicture picture) => ScreenScript.Compile([Hud(Shows("Icon", picture))], BlockProject.None);
        ScreenPicture Bow(int mode) => new(Width: 16, Height: 16, Mode: mode, Item: "Item_Bow");
        Assert.All(new[] { 0, 1, 4, 5 }, mode => Assert.Contains("<Icon item={\"Item_Bow\"} style={s1.iconIcon} />", Of(Bow(mode))));
        Assert.Contains("inset: 0, size: { width: \"100%\", height: \"100%\" }", Of(Bow(5)));
        // As large as it is, at the corner and in the middle: 16 of Godot's pixels are 24 of Longshot's.
        Assert.Contains("inset: { left: 0, top: 0 }, size: { width: 24, height: 24 }", Of(Bow(2)));
        Assert.Contains("margin: { left: -12, top: -12 }, size: { width: 24, height: 24 }", Of(Bow(3)));
        // The node full of it: 64 by 64 in the middle of 64 by 32, and what is outside is cut.
        string cover = Of(Bow(6));
        Assert.Contains("overflow: \"hidden\"", cover);
        Assert.Contains("margin: { left: -48, top: -48 }, size: { width: 96, height: 96 }", cover);
        Assert.Contains("<Icon mapIcon={\"MapIconWell_00\"}", Of(new(MapIcon: "MapIconWell_00")));
        Assert.DoesNotContain("<Image", Of(Bow(0)));
    }

    /// <summary>Longshot counts the icons with the mod's own pictures.</summary>
    [Fact]
    public void TheyTakeOfTheRoomForPictures()
    {
        var icon = new ScreenPicture(Width: 100, Height: 50, Item: "Item_Bow");
        Assert.Equal((1, 100 * 50 * 4), OwnScreens.PictureRoom([Hud(Shows("A", icon), Shows("B", icon with { Mode = 5 }))]));
        Assert.Equal((2, 100 * 50 * 4 + 32 * 32 * 4), OwnScreens.PictureRoom([Hud(Shows("A", icon), Shows("B", new("res://a.png", 32, 32), 640, 640))]));
        var warnings = new List<string>();
        OwnScreens.Put(Project, "res://ui/Purse.tscn", Hud([.. Enumerable.Range(0, 65).Select(i => Shows($"N{i}", new(Width: 8, Height: 8, MapIcon: $"MapIcon{i}")))]));
        OwnScreens.ExportWarnings(Project, warnings);
        Assert.Contains(warnings, text => text.Contains("The 65 pictures and icons"));
    }

    /// <summary>Longshot's own check takes both kinds, in every way a TextureRect can show a picture.</summary>
    [LongshotFact]
    public void LongshotTakesThem()
    {
        var nodes = Enumerable.Range(0, 7).SelectMany(mode => new[]
        {
            Shows($"Item {mode}", new(Width: 16, Height: 16, Mode: mode, Item: "Item_Bow")), Shows($"Map {mode}", new(Width: 16, Height: 16, Mode: mode, MapIcon: "MapIconTreasure_01")),
        });
        OwnScreens.Put(Project, "res://ui/Purse.tscn", Hud([.. nodes]));
        ModScripts.AddNeeded(Project);
        var check = ScriptCheck.Run(LongshotFactAttribute.Program(), Project, "local/test");
        Assert.True(check.Ran && check.Problems.Count == 0, string.Join('\n', check.Problems.Select(item => $"{item.File}:{item.Line} {item.Text}")));
        FakeGame.Run(LongshotFactAttribute.Program(), Project, """
            export default {
              "each is there": { fake: true, run: async (game, assert) => {
                game.enterMap("test-field").setPlayer({ position: { x: 0, y: 0, z: 0 }, life: 12, maxLife: 12 });
                await game.frames(10);
                assert.equal(game.ui.nodes().filter((node) => node.kind === "Icon").length, 14);
                assert.equal(game.faults.length, 0, JSON.stringify(game.faults));
              } },
            };
            """);
    }
}
