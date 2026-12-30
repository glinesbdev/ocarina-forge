using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

/// <summary>Pictures that are turned: how their turns are drawn in one, and that Longshot shows one after the other.</summary>
[Trait("Area", "UI")]
public sealed class TurnedPicturesTests : IDisposable
{
    readonly TempFolder _root = new("forge-turned");
    string Project => _root.Path;

    public void Dispose() => _root.Dispose();

    static ScreenNode Shows(float width, float height, ScreenTurn? turn, int mode = 0, int across = 40, int down = 20) => new()
    {
        Name = "Turns", Class = "TextureRect", Offsets = [100, 100, 100 + width, 100 + height], Size = [width, height], Picture = new("res://a.png", across, down, mode), Turn = turn,
    };

    static OwnScreen Hud(params ScreenNode[] nodes) => new(OwnScreens.SceneOf("One"), OwnScreens.Hud, new() { Name = "One", Anchors = [0, 0, 1, 1], Size = [1280, 720], Children = [.. nodes] });

    /// <summary>40 by 20: its left half is red, and its right half is blue.</summary>
    static byte[] Halves() => [.. Enumerable.Range(0, 40 * 20).SelectMany(at => at % 40 < 20 ? new byte[] { 255, 0, 0, 255 } : [0, 0, 255, 255])];

    [Fact]
    public void APictureIsDrawnTurnedAndClearRoundIt()
    {
        float reach = TurnedPicture.ReachOf(Halves(), 40, 20, [40, 20], 0);
        Assert.Equal(MathF.Sqrt(20 * 20 + 10 * 10), reach, 2);
        var node = Shows(40, 20, new([90], reach));
        var turned = TurnedPicture.Of(node)!;
        Assert.Equal((1, 1, 90d), (turned.Turns, turned.Across, turned.First));
        var (rgba, width, height) = PngImage.Decode(turned.Draw(Halves(), 40, 20, node));
        Assert.Equal((turned.Side, turned.Side), (width, height));
        // To the right: what was to the left is above.
        (byte, byte, byte, byte) At(double x, double y)
        {
            int at = ((int)((y * ScreenScript.Scale / turned.Shows + 0.5) * height) * width + (int)((x * ScreenScript.Scale / turned.Shows + 0.5) * width)) * 4;
            return (rgba[at], rgba[at + 1], rgba[at + 2], rgba[at + 3]);
        }
        Assert.Equal(((byte)255, (byte)0, (byte)0, (byte)255), At(0, -15));
        Assert.Equal(((byte)0, (byte)0, (byte)255, (byte)255), At(0, 15));
        Assert.Equal([0, 0], new[] { At(-15, 0).Item4, At(15, 0).Item4 }.Select(alpha => (int)alpha));
        // (one beside another has nothing of it)
        Assert.All(Enumerable.Range(0, width), at => Assert.Equal(0, rgba[at * 4 + 3] + rgba[(at * width + width - 1) * 4 + 3]));
    }

    /// <summary>What is clear does not count, nor what a picture that covers its node hangs over by.</summary>
    [Theory]
    [InlineData(0, 40, 40, 28.28)]
    [InlineData(2, 100, 100, 70.71)] // as large as it is, at the corner
    [InlineData(3, 100, 100, 22.36)] // in the middle
    [InlineData(5, 80, 80, 44.72)]
    [InlineData(6, 40, 40, 28.28)]
    public void HowFarAPictureGoesHangsOnHowItIsShown(int mode, float width, float height, double far)
    {
        Assert.Equal(far, TurnedPicture.ReachOf(Halves(), 40, 20, [width, height], mode), 2);
        byte[] middle = Halves();
        for (int at = 0; at < 40 * 20; at++)
            if (at % 40 is < 18 or > 21 || at / 40 is < 8 or > 11) middle[at * 4 + 3] = 0;
        if (mode != 2) Assert.InRange(TurnedPicture.ReachOf(middle, 40, 20, [width, height], mode), 2, far / 3);
        Assert.Equal(0, TurnedPicture.ReachOf(new byte[40 * 20 * 4], 40, 20, [width, height], mode));
    }

    /// <summary>However far, long and large: there is a turn for each moment, and Longshot takes the picture.</summary>
    [Theory]
    [InlineData(45, 43, 1, 52, 60)] // as many as its edge goes px
    [InlineData(360, 43, 1, 57, 60)] // no more than there are moments, and as sharp as one of 1080p asks for
    [InlineData(5, 300, 1, 3, 60)] // a large one has fewer
    [InlineData(720, 20, 20, 190, 600)]
    [InlineData(90, 700, 0.5, 2, 30)] // larger than the screen: coarse
    [InlineData(1, 5, 0.01, 2, 2)]
    public void ThereIsRoomForAllTheTurns(float angle, float reach, double seconds, int least, int moments)
    {
        var turned = TurnedPicture.Of(Shows(90, 90, new([0, angle], reach, Duration: seconds)))!;
        var (width, height) = turned.Size;
        Assert.True(width <= OwnScreens.LongestPicture && height <= OwnScreens.LongestPicture && width * height * 4 <= OwnScreens.PictureBytes, $"{width} x {height}");
        Assert.True(turned.Turns >= least, $"{turned.Turns} turns");
        Assert.Equal(moments, turned.Shown.Length);
        Assert.All(turned.Shown, turn => Assert.InRange(turn, 0, turned.Turns - 1));
        Assert.True(turned.Shows >= reach * 2 * ScreenScript.Scale, $"{turned.Shows}");
        // It ends where it is to, which all the way round is where it began.
        Assert.Equal(angle % 360, (turned.First + turned.Shown[^1] * turned.Step) % 360, 2);
    }

    [Fact]
    public void ATurnGoesBackAndForthAndOneThatStaysIsDrawnOnce()
    {
        var there = TurnedPicture.Of(Shows(90, 90, new([10, 40, 10], 43, Duration: 1)))!;
        Assert.Equal((0, 0, 10d), (there.Shown[0], there.Shown[^1], there.First));
        Assert.InRange(there.Shown.Max(), there.Turns - 2, there.Turns - 1); // (the furthest is between two moments)
        Assert.Equal(1, TurnedPicture.Of(Shows(90, 90, new([30], 43)))!.Turns);
        Assert.Null(TurnedPicture.Of(Shows(90, 90, null)));
        // Only a picture of the author's.
        Assert.Null(TurnedPicture.Of(Shows(90, 90, new([30], 43)) with { Picture = new(Item: "Item_Bomb") }));
        // It takes room, and the picture as it was made is not in the mod for it.
        var screen = Hud(Shows(90, 90, new([10, 40], 43, Duration: 1)), Shows(90, 90, new([10, 40], 43, Duration: 1)));
        Assert.Empty(OwnScreens.PicturesOf([screen]));
        var one = Assert.Single(OwnScreens.Turned([screen]));
        Assert.Equal((1, (long)one.Drawn.Size.Width * one.Drawn.Size.Height * 4), OwnScreens.PictureRoom([screen]));
        // One that turns was seen in the game, one that stays turned was not.
        Assert.Empty(OwnScreens.Unseen(screen));
        Assert.Contains("a picture that is turned and stays so", OwnScreens.Unseen(Hud(Shows(90, 90, new([30], 43)))));
        Assert.Equal(["res://a.png"], OwnScreens.PicturesOf([Hud(Shows(90, 90, null), Shows(90, 90, new([10], 43)))]));
    }

    [LongshotFact]
    public void AScriptWithATurnThatStaysIsWhole() => OneAlone(false);

    [LongshotFact]
    public void AScriptWithATurnThatMovesIsWhole() => OneAlone(true);

    /// <summary>Longshot leaves out whatever is more than it has room for, so many that turn are each drawn with less.</summary>
    [Fact]
    public void ManyThatTurnShareTheRoom()
    {
        ScreenNode Ring(int angle) => Shows(90, 90, new([0, angle], 43, Duration: 1)) with { Name = $"Ring {angle}" };
        long Taken(params ScreenNode[] nodes) => OwnScreens.PictureRoom([Hud(nodes)]).Bytes;
        Assert.InRange(Taken(Ring(45)), 3 << 20, OwnScreens.PictureBytes);
        Assert.InRange(Taken(Ring(45), Ring(50), Ring(55)), 9 << 20, 12 << 20);
        ScreenNode[] many = [.. Enumerable.Range(0, 9).Select(i => Ring(45 + i * 5))];
        Assert.InRange(Taken(many), 10 << 20, 15 << 20);
        // The others come first: a photo that fills the screen.
        var photo = Shows(1280, 720, null, 0, 1280, 720) with { Name = "Photo" };
        Assert.InRange(Taken([.. many, photo]), 10 << 20, 15 << 20);
        Assert.True(OwnScreens.RoomToTurn([Hud([.. many, photo])]) < OwnScreens.RoomToTurn([Hud(many)]));
        // The script names them as they are drawn.
        var screens = new[] { Hud(many) };
        string script = ScreenScript.Compile(screens, BlockProject.None);
        var files = OwnScreens.Turned(screens);
        Assert.Equal(9, files.Count);
        Assert.All(files, item => Assert.Contains($"\"{item.File}\"", script));
        Assert.All(files, item => Assert.True(item.Drawn.Turns >= 20 && item.Drawn.Side >= item.Drawn.Shows * 0.5, $"{item.Drawn.Turns} turns, {item.Drawn.Side} for {item.Drawn.Shows}"));
        // However many there are, they are not made less than they can be seen as.
        Assert.Equal(OwnScreens.PictureBytes / 8, OwnScreens.RoomToTurn([Hud([.. Enumerable.Range(0, 60).Select(i => Ring(20 + i))])]));
    }

    /// <summary>Each alone has all that it needs, and what stays has nothing of the other.</summary>
    void OneAlone(bool turns)
    {
        ModOverlay.Create(Project);
        OwnScreens.Put(Project, "res://ui/One.tscn", Hud(Shows(90, 90, new(turns ? [0, 45] : [45], 43, Duration: turns ? 1 : 0))));
        string script = File.ReadAllText(Path.Combine(ModScripts.Path(Project), OwnScreens.Generated));
        Assert.Contains("function Turned(", script);
        Assert.Equal(turns, script.Contains("function Turning(", StringComparison.Ordinal));
        Assert.Equal(turns, script.Contains("longshot/time", StringComparison.Ordinal));
        ModScripts.AddNeeded(Project);
        var check = ScriptCheck.Run(LongshotFactAttribute.Program(), Project, "local/test");
        Assert.True(check.Ran && check.Problems.Count == 0, string.Join('\n', check.Problems.Select(item => $"{item.File}:{item.Line} {item.Text}")));
    }

    [LongshotFact]
    public void OneTurnComesAfterTheOtherInLongshot()
    {
        ModOverlay.Create(Project);
        var still = Shows(40, 20, new([90], 23, [-30, 10])) with { Name = "Still", OwnTint = "#ff000080" };
        var turns = Shows(90, 90, new([0, 90], 43, Duration: 1, Delay: 0.5)) with { Offsets = [400, 100, 490, 190] };
        OwnScreens.Put(Project, "res://ui/One.tscn", Hud(still, turns));
        string script = File.ReadAllText(Path.Combine(ModScripts.Path(Project), OwnScreens.Generated));
        Assert.Contains("seconds={1} delay={0.5}", script);
        Assert.DoesNotContain("useFrame", script); // (Longshot's check says so to the author, and a clock that ends is enough)
        ModScripts.AddNeeded(Project);
        var check = ScriptCheck.Run(LongshotFactAttribute.Program(), Project, "local/test");
        Assert.True(check.Ran && check.Problems.Count == 0, string.Join('\n', check.Problems.Select(item => $"{item.File}:{item.Line} {item.Text}")));
        var drawn = TurnedPicture.Of(turns)!;
        FakeGame.Run(LongshotFactAttribute.Program(), Project, $$"""
            export default {
              "a picture turns": { fake: true, run: async (game, assert) => {
                const { ui } = game;
                game.enterMap("test-field").setPlayer({ position: { x: 0, y: 0, z: 0 }, life: 12, maxLife: 12, rupees: 25, maxRupees: 100 });
                let began = 0;
                const pictures = () => ui.nodes().filter((node) => node.kind === "Image" && node.surface === "hud");
                while (pictures().length < 2 && began++ < 60) await game.frames(1);
                assert.equal(pictures().length, 2);
                // Which is there, by how far the picture of all is moved in the box that shows a part of it.
                const boxOf = (picture) => ui.nodes().find((node) => node.id === picture.parent);
                const turn = () => {
                  const picture = pictures()[1], [x, y] = ui.look(picture).translate;
                  assert.equal(Math.round(ui.layout(boxOf(picture)).width), {{drawn.Shows}});
                  return Math.round(-x / {{drawn.Shows}}) + Math.round(-y / {{drawn.Shows}}) * {{drawn.Across}};
                };
                const seen = [];
                for (let i = 0; i < 120; i++) { seen.push(turn()); await game.frames(1); }
                assert.ok(seen.slice(0, 25).every((one) => one === 0), seen.join());
                assert.ok(seen.every((one, i) => i === 0 || one >= seen[i - 1]), seen.join());
                assert.ok(new Set(seen).size > {{drawn.Turns}} * 0.8, seen.join());
                assert.ok(seen.slice(100).every((one) => one === {{drawn.Turns - 1}}), seen.join());
                // The one that stays is away from its node's middle, which is at 120, 110.
                const box = boxOf(pictures()[0]), at = ui.layout(box), move = ui.look(box).translate;
                assert.equal([at.x + at.width / 2 + move[0], at.y + at.height / 2 + move[1]].map(Math.round).join(), "{{(120 - 30) * 1.5}},{{(110 + 10) * 1.5}}");
                assert.equal(game.faults.length, 0, JSON.stringify(game.faults));
              } },
            };
            """);
    }
}
