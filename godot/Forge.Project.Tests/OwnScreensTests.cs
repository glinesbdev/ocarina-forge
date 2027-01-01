using System.Text.Json;
using System.Text.RegularExpressions;
using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

/// <summary>The mod's own screens: what is kept of their scenes, and the script that shows them.</summary>
[Trait("Area", "UI")]
public sealed class OwnScreensTests : IDisposable
{
    readonly TempFolder _root = new("forge-own-screens");
    string Project => _root.Path;
    string Script => Path.Combine(ModScripts.Path(Project), OwnScreens.Generated);

    public void Dispose() => _root.Dispose();

    static ScreenNode Label(string name, string text, float[]? offsets = null) => new()
    {
        Name = name, Class = "Label", Offsets = offsets ?? [10, 10, 60, 33], Size = [50, 23], Needs = [50, 23], Text = new(text, 16, 23, "#ffffff"),
    };

    static ScreenNode Button(string name, string text, bool closes = false) => new()
    {
        Name = name, Class = "Button", Size = [200, 40], Needs = [60, 31], Least = [200, 40], Flags = [4, 1], Text = new(text, 16, 23, "#e0e0e0", 1, 1), Closes = closes,
        Look = new("#222222", Radius: [3, 3, 3, 3], Padding: [4, 4, 4, 4]), Looks = new() { ["hover"] = new("#444444"), ["focus"] = new(null, [2, 2, 2, 2], "#ffffff") },
        Inks = new() { ["hover"] = "#ffffff" },
    };

    static ScreenNode Whole(string name, params ScreenNode[] children) => new() { Name = name, Anchors = [0, 0, 1, 1], Size = [1280, 720], Children = [.. children] };

    static OwnScreen Hud(string name, params ScreenNode[] children) => new(OwnScreens.SceneOf(name), OwnScreens.Hud, Whole(name, children));

    static OwnScreen Ask() => new(OwnScreens.SceneOf("Ask"), OwnScreens.Window, Whole("Ask", new ScreenNode
    {
        Name = "Choices", Class = "VBoxContainer", Anchors = [0.5f, 0.5f, 0.5f, 0.5f], Offsets = [-100, -60, 100, 60], Size = [200, 120], Needs = [200, 90], Gaps = [4, 4],
        Children = [Label("Question", "Fight?"), Button("Yes", "Yes!", true), Button("No", "Not now", true), Button("Wait", "Wait") with { While = "flag:Can_Wait" }],
    }));

    [Fact]
    public void AScreenIsNamedForItsFile()
    {
        Assert.Equal(("Rupee counter", "Ask", null, null), (OwnScreens.NameOf("res://ui/Rupee counter.tscn"), OwnScreens.NameOf("ui/Ask.tscn"), OwnScreens.NameOf("res://ui/deep/Ask.tscn"), OwnScreens.NameOf("res://ui/9.tscn")));
        Assert.Null(OwnScreens.NameOf("res://ui/Ask.tres"));
        Assert.Contains("is left out", Assert.Single(OwnScreens.Put(Project, "res://ui/9.tscn", Hud("Nine"))));
        Assert.False(File.Exists(Script));
    }

    [Fact]
    public void WhatASceneSaysIsKeptAndWrittenAsAScript()
    {
        Assert.Empty(OwnScreens.Put(Project, "res://ui/Purse.tscn", Hud("Purse", Label("Count", "{link:rupees} rupees"))));
        Assert.Empty(OwnScreens.Put(Project, "res://ui/Ask.tscn", Ask()));
        Assert.Equal(["Ask", "Purse"], OwnScreens.Read(Project).Select(screen => screen.Name));
        Assert.Equal(["Yes", "No", "Wait"], OwnScreens.ButtonsOf(OwnScreens.Read(Project)[0]));
        Assert.Contains("import \"./screens.generated.tsx\"", File.ReadAllText(Path.Combine(ModOverlay.Path(Project), ModScripts.Entry)));
        Assert.Subset(ModScripts.Permissions(Project).ToHashSet(), new HashSet<string> { "ui.hud", "ui.window", "state.read" });
        // It goes as its scene does. The script stays while the entry module imports it.
        OwnScreens.Put(Project, "res://ui/Ask.tscn", null);
        OwnScreens.Put(Project, "res://ui/Purse.tscn", null);
        Assert.Empty(OwnScreens.Read(Project));
        Assert.StartsWith(OwnScreens.Marker, File.ReadAllText(Script));
        Assert.DoesNotContain("Purse", File.ReadAllText(Script));
    }

    /// <summary>Longshot takes no picture of more than 4 MB as it is shown, and 16 MB of a mod's at once.</summary>
    [Theory]
    [InlineData(1920, 1080, 1280, 720, 0, 1365, 768)] // the whole screen, by the bytes
    [InlineData(4096, 64, 4096, 64, 2, 2048, 32)] // by its side
    [InlineData(1024, 1024, 64, 64, 0, 192, 192)] // no larger than it is shown, for a screen of 4K
    [InlineData(1000, 500, 100, 100, 5, 300, 150)] // all of it in the node
    [InlineData(1000, 500, 100, 100, 6, 600, 300)] // the node full of it
    [InlineData(600, 300, 100, 100, 3, 600, 300)] // as large as it is
    [InlineData(32, 32, 640, 640, 0, 32, 32)] // never made larger
    [InlineData(300, 200, 0, 0, 0, 300, 200)] // shown in no size that is known
    public void APictureIsAsLargeAsLongshotTakesItAndTheScreenShowsIt(int width, int height, float across, float down, int mode, int wide, int high)
    {
        ScreenNode Shows(string name, float x, float y) => new() { Name = name, Class = "TextureRect", Size = [x, y], Picture = new("res://a.png", width, height, mode) };
        Assert.Equal((wide, high), OwnScreens.PictureSize([Hud("One", Shows("A", across, down))], "res://a.png", width, height));
        // The largest of those that show it counts.
        if (across > 0) Assert.Equal((wide, high), OwnScreens.PictureSize([Hud("One", Shows("B", 1, 1), Shows("A", across, down))], "res://a.png", width, height));
        Assert.True((long)wide * high * 4 <= OwnScreens.PictureBytes);
    }

    [Fact]
    public void AScriptChangedByHandIsLeftAlone()
    {
        OwnScreens.Put(Project, "res://ui/Ask.tscn", Ask());
        File.AppendAllText(Script, "// mine\n");
        Assert.Contains("changed by hand", Assert.Single(OwnScreens.Put(Project, "res://ui/Purse.tscn", Hud("Purse", Label("Count", "1")))));
        Assert.EndsWith("// mine\n", File.ReadAllText(Script));
        Assert.Equal(2, OwnScreens.Read(Project).Count);
        File.WriteAllText(OwnScreens.Path(Project), "{ \"format\": 99, \"screens\": [] }");
        Assert.Contains("newer Forge", Assert.Throws<InvalidOperationException>(() => OwnScreens.Read(Project)).Message);
        Assert.Empty(OwnScreens.Names(Project));
    }

    /// <summary>What a node waits for can be a number to come to, and a text shows only what its screen has a value of.</summary>
    [Fact]
    public void AValueIsComparedAndIsOfItsScreen()
    {
        Assert.Equal([("link:rupees", ">=", "100"), ("item:Item_Bomb:count", "<", "5"), ("flag:Seen", "===", "2"), ("flag:Seen", "!==", "0")],
            new[] { "link:rupees >= 100", "item:Item_Bomb:count<5", "flag:Seen = 2", "flag:Seen" }.Select(ScreenValues.Test));
        Assert.Equal([true, true, true, false, false, false], new[] { "link:rupees > 0", "state:menu", "item:taken", "state:menu > 0", "time:clock", "map:name" }.Select(wait => ScreenValues.Waits(wait)));
        Assert.Equal(["actor:health", "item:taken"], ScreenValues.UnknownIn("{link:rupees} {actor:health} {item:taken}", ScreenValues.Has.None));
        Assert.Equal(["actor:health"], ScreenValues.UnknownIn("{link:rupees} {actor:health} {item:taken} {item:left} {item:total}", ScreenValues.Has.Taken));
        Assert.Equal(["item:total"], ScreenValues.UnknownIn("{item:total} {item:Item_Bomb:total} {link:maxRupees}", ScreenValues.Has.None));
        // What a bar is full at: what limits its value, where something does.
        Assert.Equal(["link:maxRupees", "item:total", "item:Item_Bomb:total", null, null], new[] { "link:rupees", "item:left", "item:Item_Bomb:count", "item:Item_Bow:count", "item:Item_Bomb:total" }.Select(value => ScreenValues.MostOf(value, CarryLimits.Has)));
        // An item that gets another name is followed in a comparison too.
        Assert.Equal("\"item:Sun:count < 5\" \"{item:Sun:count}/{item:Sun:total} {item:Sun:name}\" \"item:MoonDust:count\"",
            GameValues.WithItem("\"item:Moon:count < 5\" \"{item:Moon:count}/{item:Moon:total} {item:Moon:name}\" \"item:MoonDust:count\"", "Moon", "Sun"));
    }

    /// <summary>
    /// The light round a button stays outside it: a line and a shadow without a middle are written without one, since what is drawn
    /// there is over the words. Longshot draws an edge of its own on the button, which is as round as its face is.
    /// </summary>
    [Fact]
    public void ALightRoundAButtonLeavesItsWordsClear()
    {
        static ScreenLayer All(ScreenLook look, float beyond = 0) => new(look, [0, 0, 1, 1], [-beyond, -beyond, beyond, beyond]);
        var face = All(new("#102030", Radius: [8, 8, 8, 8]));
        var light = All(new(null, [4, 4, 4, 4], "#ffffff", Shadow: "#6882ff8c", ShadowSize: 10), 4);
        OwnScreens.Put(Project, "res://ui/Ask.tscn", new(OwnScreens.SceneOf("Ask"), OwnScreens.Window, Whole("Ask",
            Button("Yes", "Yes!") with { Look = new(Layers: [face]), Looks = new() { ["hover"] = new(Layers: [face, light]), ["focus"] = new(Layers: [light]) } },
            Button("No", "Not now") with { Look = new(Layers: [face with { Offsets = [4, 4, -4, -4] }]), Looks = [] })));
        string script = File.ReadAllText(Script);
        string glow = script.Split('\n').First(line => line.Contains("boxShadow", StringComparison.Ordinal));
        Assert.Contains("border: 6", glow);
        Assert.DoesNotContain("background", glow);
        // (the one whose face is smaller than it is has no corners of its own)
        Assert.Equal([true, false], new[] { "yes", "no" }.Select(button => Regex.IsMatch(script, $@"^\s*{button}: \{{.*borderRadius: 12\b", RegexOptions.Multiline)));
    }

    static readonly ScreenPicture Tile = new("res://tile.png", 30, 30), Glow = new(Piece: "NextActionWinBg_00", Width: 60, Height: 60);

    /// <summary>What was seen in the game is said without a word more, and what was not is named.</summary>
    [Fact]
    public void WhatWasNotSeenInTheGameIsSaid()
    {
        List<string> Said()
        {
            var said = new List<string>();
            OwnScreens.ExportWarnings(Project, said);
            return said;
        }
        OwnScreens.Put(Project, "res://ui/Ask.tscn", Ask());
        OwnScreens.Put(Project, "res://ui/Purse.tscn", Hud("Purse", Label("Count", "{link:rupees}"), new ScreenNode { Name = "Own", Class = "TextureRect", Picture = Tile }, new ScreenNode { Name = "Bomb", Class = "TextureRect", Picture = new(Item: "Item_Bomb") }));
        Assert.Empty(Said());
        OwnScreens.Put(Project, "res://ui/Box.tscn", Hud("Box", new ScreenNode { Name = "Back", Class = "Panel", Look = new(Layers: [new(new(Frame: new(Glow, [20, 20, 20, 20])), [0, 0, 1, 1], [0, 0, 0, 0])]) }));
        OwnScreens.Put(Project, "res://ui/Keys.tscn", Hud("Keys", Label("Confirm", "A") with { Prompt = "confirm" }, Label("Words", "Talk") with { Text = new("Talk", 16, 23, "#ffffff", Weight: 600) }));
        Assert.Equal("Preview: not seen in the game yet, only in Longshot's test game: the pieces of the game's frames, the game's letters, the player's own buttons. (yours: Box, Keys)", Assert.Single(Said()));
    }

    /// <summary>
    /// A text near the side of what it is in goes on past it, as in Godot, and is not cut where that ends. It is as long as the game's
    /// text needs, also when the author made it as wide as the one that stands for it in the editor. One that Godot cuts is cut.
    /// </summary>
    [LongshotFact]
    public void ATextIsNotCutByWhatItIsIn()
    {
        ScreenNode Line(string name, float anchor, int grow, float from, float to, float top, float needs = 10, bool clips = false) => new()
        {
            Name = name, Class = "Label", Anchors = [anchor, 0, anchor, 0], Offsets = [from, top, to, top + 23], Size = [to - from, 23], Needs = [needs, 23], Grow = [grow, 1],
            Text = new(name + " has a long name and {link:rupees} rupees", 16, 23, "#ffffff", Clips: clips),
        };
        OwnScreens.Put(Project, "res://ui/Near.tscn", Hud("Near", new ScreenNode
        {
            Name = "Small", Offsets = [600, 200, 700, 500], Size = [100, 300],
            Children =
            [
                Line("After", 0.5f, 1, 20, 30, 0), Line("Before", 0.5f, 0, -30, -20, 30), Line("Round", 0.5f, 2, 15, 25, 60),
                new() { Name = "Rows", Class = "VBoxContainer", Anchors = [0.5f, 0, 0.5f, 0], Offsets = [20, 90, 30, 113], Size = [10, 23], Needs = [10, 23], Children = [Line("Inside", 0, 1, 0, 10, 0)] },
                Line("Wide", 0, 1, 10, 60, 120), Line("Wide before", 0, 0, 10, 60, 150), Line("Wide round", 0, 2, 10, 60, 180), Line("Short", 0, 1, 10, 60, 210, 1, true),
            ],
        }));
        ModScripts.AddNeeded(Project);
        var check = ScriptCheck.Run(LongshotFactAttribute.Program(), Project, "local/test");
        Assert.True(check.Ran && check.Problems.Count == 0, string.Join('\n', check.Problems.Select(item => $"{item.File}:{item.Line} {item.Text}")));
        FakeGame.Run(LongshotFactAttribute.Program(), Project, """
            export default {
              "texts near a side": { fake: true, run: async (game, assert) => {
                const { ui } = game;
                game.enterMap("test-field").setPlayer({ position: { x: 0, y: 0, z: 0 }, life: 12, maxLife: 12, rupees: 25, maxRupees: 100 });
                await game.frames(10);
                assert.equal(game.faults.length, 0, JSON.stringify(game.faults));
                const all = new Map(ui.nodes().filter((node) => node.kind === "Text").map((node) => [node.text.split(" has ")[0], ui.layout(node)]));
                const there = [...all].map(([name, at]) => `${name}: ${at.x} to ${at.x + at.width}`).join("\n");
                // (what they are in is from 900 to 1050, so its middle is at 975)
                const near = (name, is, wanted) => assert.ok(Math.abs(is - wanted) <= 1, `${name} is at ${is} and not ${wanted}\n${there}`);
                const from = (name) => all.get(name).x, to = (name) => all.get(name).x + all.get(name).width;
                assert.equal(all.size, 8, there);
                for (const [name, at] of all) if (name !== "Short") assert.ok(at.width > 350, `${name} is cut\n${there}`);
                near("After", from("After"), 1005);
                near("Before", to("Before"), 945);
                near("Round", (from("Round") + to("Round")) / 2, 1005);
                near("Inside", from("Inside"), 1005);
                near("Wide", from("Wide"), 915);
                near("Wide before", to("Wide before"), 990);
                near("Wide round", (from("Wide round") + to("Wide round")) / 2, 952.5);
                near("Short", from("Short"), 915);
                near("Short", to("Short"), 990);
              } },
            };
            """);
    }

    /// <summary>
    /// A screen that moves with Link has the middle of its scene on the top of his head, as a child and grown up, wherever he goes and
    /// also after a load. It is hidden and gone as one that keeps its place is.
    /// </summary>
    [LongshotFact]
    public void AScreenMovesWithLink()
    {
        ScreenNode here = new()
        {
            Name = "Here", Class = "Label", Anchors = [0.5f, 0.5f, 0.5f, 0.5f], Offsets = [-20, -60, 20, -37], Size = [40, 23], Needs = [40, 23], Grow = [2, 1], Text = new("Here he is, and that is long", 16, 23, "#ffffff"),
        };
        OwnScreens.Put(Project, "res://ui/Still.tscn", Hud("Still", here with { Text = here.Text! with { Text = "Not with him" } }));
        OwnScreens.Put(Project, "res://ui/With.tscn", Hud("With", here) with { OverLink = true });
        OwnScreens.Put(Project, "res://ui/Now.tscn", Hud("Now", here with { Text = here.Text! with { Text = "A while" } }) with { OverLink = true, ByRule = true });
        OwnScreens.Put(Project, "res://ui/Ask.tscn", new(OwnScreens.SceneOf("Ask"), OwnScreens.Window, Whole("Ask", Label("Words", "A window"))));
        File.WriteAllText(Path.Combine(ModScripts.Path(Project), "main.ts"), """
            import { flags, update } from "longshot/game";
            import { screens } from "./screens.generated.tsx";
            let was = 0;
            update.on(() => {
              const now = flags.has("Do") ? flags.get("Do") : 0;
              if (now === was) return;
              was = now;
              if (now === 1) screens.show("Now", 1);
              if (now === 2) screens.show("Ask");
            });
            """);
        ModScripts.AddNeeded(Project);
        var check = ScriptCheck.Run(LongshotFactAttribute.Program(), Project, "local/test");
        Assert.True(check.Ran && check.Problems.Count == 0, string.Join('\n', check.Problems.Select(item => $"{item.File}:{item.Line} {item.Text}")));
        FakeGame.Run(LongshotFactAttribute.Program(), Project, """
            export default {
              "a screen that moves with Link": { fake: true, run: async (game, assert) => {
                const { ui } = game;
                game.setFlag("Do", 0);
                const link = (x, y = 0) => game.setPlayer({ position: { x, y, z: 0 }, life: 12, maxLife: 12 });
                const words = (text) => { const node = ui.nodes().find((one) => one.kind === "Text" && one.text === text); return node && ui.layout(node); };
                const near = (is, wanted, what) => assert.ok(Math.abs(is - wanted) <= 1, `${what} is ${is} and not ${wanted}`);
                // Where the text is from the point it is over, which is so high over his feet.
                const over = (tall, x, y = 0) => {
                  const roots = ui.worlds();
                  assert.equal(roots.length, 1, JSON.stringify(roots));
                  const [root] = roots, at = words("Here he is, and that is long");
                  assert.ok(root.visible && at, JSON.stringify(root));
                  near(root.point.x ?? root.point[0], x, "the point's x");
                  assert.ok(Math.abs((root.point.y ?? root.point[1]) - y - tall) < 0.01, `it is over ${JSON.stringify(root.point)}`);
                  assert.ok(at.width > 100, `it is cut: ${at.width}`);
                  near(at.x + at.width / 2 - root.x, 0, "its middle");
                  near(at.y - root.y, -90, "its upper side");
                };
                game.enterMap("test-field", { age: "child" });
                link(0);
                await game.frames(5);
                assert.equal(game.faults.length, 0, JSON.stringify(game.faults));
                const still = words("Not with him");
                over(1.2, 0);
                link(1, 0.5);
                await game.frames(5);
                over(1.2, 1, 0.5);
                assert.equal(words("Not with him").x, still.x);
                game.enterMap("test-field", { age: "adult" });
                link(-1);
                await game.frames(5);
                over(1.7, -1);
                // One that a rule shows goes by itself.
                game.setFlag("Do", 1);
                await game.frames(5);
                assert.equal(ui.worlds().length, 2);
                assert.ok(words("A while"), "it is not there");
                await game.frames(90);
                over(1.7, -1);
                assert.equal(words("A while"), undefined);
                game.setFlag("Do", 2);
                await game.frames(5);
                assert.ok(words("A window"), "no window");
                assert.equal(game.faults.length, 0, JSON.stringify(game.faults));
              } },
            };
            """);
    }

    /// <summary>
    /// Boxes and bars made of pictures in Longshot's fake game: its check takes the script, the corners of a picture are as large as
    /// they are and the rest is as long as there is room, and what fills a bar is cut off and not made shorter. The pieces are cut as
    /// the game does it, which the fake game's own picture does not: to whole pixels, where each starts and how long it is by itself.
    /// </summary>
    [LongshotFact]
    public void PicturesInPiecesWorkInLongshot()
    {
        ScreenNode At(string name, string type, float x, float y, float width, float height) => new() { Name = name, Class = type, Offsets = [x, y, x + width, y + height], Size = [width, height] };
        ScreenLook framed = new(Frame: new(Tile, [10, 10, 10, 10]), Padding: [12, 12, 12, 12]);
        OwnScreens.Put(Project, "res://ui/Boxes.tscn", Hud("Boxes",
            At("Frame", "Panel", 100, 100, 200, 100) with { Look = framed },
            At("Gauge", "TextureProgressBar", 400, 100, 100, 20) with { Bar = new(0, 100, 0, new(Frame: new(Tile, [0, 0, 0, 0])), Shows: "link:rupees", Room: [100, 20]), Needs = [100, 20] },
            At("Rich", "Label", 10, 400, 200, 23) with { Text = new("Rich", 16, 23, "#ffffff", Weight: 500), While = "link:rupees >= 100" },
            At("Poor", "Label", 10, 430, 200, 23) with { Text = new("Poor", 16, 23, "#ffffff"), Unless = "link:rupees >= 100" },
            At("Confirm", "Label", 10, 460, 24, 24) with { Text = new("A", 16, 23, "#ffffff"), Prompt = "confirm" }));
        // Boxes of many sizes at many places, some with less room than their corners need, as large as they are on screens of other sizes.
        float[] sizes = [7, 13, 21, 58.3f, 145, 301.7f], zooms = [1, 4 / 3f, 2 / 3f, 2, 10 / 9f, 40 / 27f];
        ScreenFrame[] kinds = [new(Tile, [10, 10, 10, 10]), new(Tile, [7, 0, 12, 9], Scale: 0.5f), new(Tile, [4, 11, 4, 11], [2, 1, 25, 27], 0.75f, Tiles: [true, false]), new(Tile, [10, 10, 10, 10], Hollow: true)];
        OwnScreens.Put(Project, "res://ui/Seams.tscn", Hud("Seams", [.. zooms.SelectMany((zoom, i) => sizes.Select((width, j) =>
            At($"Box {i} {j}", "Panel", 20 + j * 190 + i * 0.37f, 10 + i * 105 + j * 0.61f, width, sizes[(i + j) % sizes.Length] / 3) with { Look = new(Frame: kinds[(i + 2 * j + j / 3) % kinds.Length]), Zoom = zoom == 1 ? null : zoom }))]));
        OwnScreens.Put(Project, "res://ui/Rows.tscn", new(OwnScreens.SceneOf("Rows"), OwnScreens.Window, Whole("Rows", new ScreenNode
        {
            Name = "List", Class = "PanelContainer", Offsets = [100, 300, 500, 460], Size = [400, 160], Needs = [224, 64], Look = framed with { Layers = [new(new("#102030", Radius: [4, 4, 4, 4]), [0, 0, 1, 0], [4, 4, -4, 20])] },
            Children = [Button("Row", "A row") with { Look = framed, Looks = new() { ["hover"] = new(Frame: new(Glow, [20, 20, 20, 20], Tiles: [true, false])), ["focus"] = new("#ffffff40"), ["press"] = new("#000000") } }],
        }, List("Short", 100), List("Long", 160))));
        // (a list that has all of its picture in view, and one that has not)
        ScreenNode List(string name, float high) => new()
        {
            Name = name, Class = "ScrollContainer", Offsets = [600, 100 + high, 800, 200 + high], Size = [200, 100],
            Children = [new() { Name = name + " box", Class = "Panel", Look = framed, Size = [200, high], Least = [200, high], Needs = [200, high] }],
        };
        File.WriteAllText(Path.Combine(ModScripts.Path(Project), "mine.ts"), "import { screens } from \"./screens.generated.tsx\";\nimport { flagChanged } from \"longshot/game\";\nflagChanged.on(() => screens.show(\"Rows\"), { flag: \"Do\" });\n");
        File.AppendAllText(Path.Combine(ModOverlay.Path(Project), ModScripts.Entry), "import \"./mine.ts\";\n");
        ModScripts.AddNeeded(Project);
        var check = ScriptCheck.Run(LongshotFactAttribute.Program(), Project, "local/test");
        Assert.True(check.Ran && check.Problems.Count == 0, string.Join('\n', check.Problems.Select(item => $"{item.File}:{item.Line} {item.Text}")));
        FakeGame.Run(LongshotFactAttribute.Program(), Project, """
            export default {
              "pieces of a picture": { fake: true, run: async (game, assert) => {
                const { ui } = game;
                game.setFlag("Do", 0);
                game.enterMap("test-field").setPlayer({ position: { x: 0, y: 0, z: 0 }, life: 12, maxLife: 12, rupees: 25, maxRupees: 100 });
                await game.frames(10);
                assert.equal(game.faults.length, 0, JSON.stringify(game.faults));
                const box = (node) => { const at = ui.layout(node); return [at.x, at.y, at.width, at.height].map((side) => Math.round(side)).join(); };
                const under = (node) => ui.nodes().filter((one) => { for (let at = one; at; at = ui.nodes().find((up) => up.id === at.parent)) if (at.id === node.id) return true; return false; });
                const at = (place) => ui.nodes().find((node) => node.kind === "Box" && box(node) === place);
                // Where a node is drawn, with all that it is in moved and larger or smaller, in the numbers the game has.
                const f = Math.fround, known = new Map();
                const of = (node) => known.get(node.id) ?? known.set(node.id, { ...ui.layout(node.id), look: ui.look(node.id) }).get(node.id);
                const drawn = (node, inside) => {
                  const { x, y, width, height } = of(node);
                  let sides = [f(x), f(y), f(x + width), f(y + height)];
                  for (const one of [node, ...inside]) {
                    const its = of(one), { look } = its, about = [f(its.x + its.width / 2), f(its.y + its.height / 2)];
                    if (look.scale !== 1 || look.translate.some((by) => by !== 0)) sides = sides.map((side, i) => f(f(about[i % 2] + f(f(side - about[i % 2]) * f(look.scale))) + f(look.translate[i % 2])));
                  }
                  return sides;
                };
                // The pixels that are left of it: from the one it starts in, as many as fit in how long it is.
                const cut = (all) => { const sides = [0, 1, 2, 3].map((i) => i < 2 ? Math.max(...all.map((one) => one[i])) : Math.min(...all.map((one) => one[i])));
                  return [Math.trunc(sides[0]), Math.trunc(sides[1]), Math.trunc(f(sides[2] - sides[0])), Math.trunc(f(sides[3] - sides[1]))]; };
                const last = (node) => node.kind === "Image" ? [node] : (node.children ?? []).flatMap(last);
                const framed = [];
                const find = (node, inside) => {
                  if (node.kind === "Box" && of(node).look.scale < 0.2) framed.push({ box: inside[0], inside, pieces: node.children.map((piece) => {
                    const path = []; for (let one = piece; one.kind !== "Image"; one = one.children[0]) path.unshift(one);
                    const image = drawn(last(piece)[0], [...path, node, ...inside]);
                    return { image, cut: cut([drawn(piece, [node, ...inside]), image]) };
                  }) });
                  else for (const child of node.children ?? []) find(child, [node, ...inside]);
                };
                for (const root of ui.nodes().filter((node) => node.parent === 0)) find(root, []);
                assert.equal(framed.length, 37);
                let missed = [], twice = [];
                for (const { box: whole, inside, pieces } of framed) {
                  const there = new Map(), name = JSON.stringify([ui.layout(whole.id), pieces.map((piece) => piece.cut.join())]);
                  for (const { cut: [x, y, w, h] } of pieces) for (let i = x; i < x + w; i++) for (let j = y; j < y + h; j++) there.set(`${i} ${j}`, (there.get(`${i} ${j}`) ?? 0) + 1);
                  const [left, top, right, bottom] = drawn(whole, inside.slice(1)), wide = Math.max(Math.round(right - left), 1), high = Math.max(Math.round(bottom - top), 1);
                  const from = [0, 1].map((i) => Math.min(...pieces.map((piece) => piece.cut[i])));
                  assert.ok(Math.abs(from[0] - left) <= 1 && Math.abs(from[1] - top) <= 1, `${name} is not at ${left} ${top}`);
                  let empty = 0;
                  for (let i = 0; i < wide; i++) for (let j = 0; j < high; j++) if (!there.has(`${from[0] + i} ${from[1] + j}`)) empty++;
                  if ([...there.values()].some((times) => times > 1)) twice.push(name);
                  // (a hollow one has nothing in its middle, and all of it round that)
                  if (there.size + empty !== wide * high) missed.push(`${name} is larger than ${wide} ${high}`);
                  if (empty > 0 && pieces.length !== 8) missed.push(`${name} lacks ${empty}`);
                }
                assert.equal(twice.join("\n"), "");
                assert.equal(missed.join("\n"), "");
                const first = framed.find((one) => box(one.box.id) === "150,150,300,150"), rounded = (sides) => { const [x, y, right, bottom] = sides.map((side) => Math.round(side)); return `${x},${y},${right - x},${bottom - y}`; };
                const across = [[150, 45], [-105, 810], [405, 45]], down = [[150, 45], [45, 360], [255, 45]], crossed = (one, other) => one.flatMap(([x, w]) => other.map(([y, h]) => `${x},${y},${w},${h}`)).join(" ");
                assert.equal(first.pieces.map((piece) => rounded(piece.image)).join(" "), crossed(across, down));
                assert.equal(first.pieces.map((piece) => piece.cut.join()).join(" "), crossed([[150, 15], [165, 270], [435, 15]], [[150, 15], [165, 120], [285, 15]]));
                // A quarter of what his wallet holds, so a quarter of the bar is there, and its picture is as wide as the whole bar.
                assert.ok(at("600,150,38,30"), ui.nodes().map(box).join(" "));
                assert.equal(under(at("600,150,38,30")).filter((node) => node.kind === "Image").map(box).join(), "600,150,150,30");
                const text = () => ui.nodes().filter((node) => node.kind === "Text").map((node) => node.text).join();
                assert.ok(text().includes("Poor") && !text().includes("Rich"), text());
                game.setPlayer({ position: { x: 0, y: 0, z: 0 }, life: 12, maxLife: 12, rupees: 100, maxRupees: 100 });
                await game.frames(5);
                assert.ok(text().includes("Rich") && !text().includes("Poor"), text());
                game.setFlag("Do", 1);
                await game.frames(20);
                assert.equal(ui.nodes("window").filter((node) => node.kind === "Pressable").map((node) => node.props.label).join(), "A row");
                // A list is no longer for the pictures in it.
                const [short, long] = ui.nodes("window").filter((node) => node.kind === "Scroll"), scrolled = [];
                for (const list of [short, long]) { ui.wheel(list, 9); await game.frames(90); scrolled.push(ui.scroll(list).target); }
                assert.equal(scrolled.join(), "0,90");
                assert.equal(game.faults.length, 0, JSON.stringify(game.faults));
              } },
            };
            """, more: mod =>
        {
            Directory.CreateDirectory(Path.Combine(mod, OwnScreens.Pictures));
            File.WriteAllBytes(Path.Combine(mod, OwnScreens.PictureFile(Tile.Path)), PngImage.Encode([.. Enumerable.Range(0, 30 * 30).SelectMany(_ => new byte[] { 200, 10, 20, 255 })], 30, 30));
        });
    }

    /// <summary>The game's fonts for numbers are read from the player's game, so only a mod that shows one asks for that.</summary>
    [Fact]
    public void OnlyNumbersInTheGamesOwnLettersReadTheGame()
    {
        ScreenNode Number(string text, string? font) => Label("Count", text) with { Text = new(text, 30, 30, "#fffcc6", Numbers: font) };
        string Of(params ScreenNode[] nodes) { OwnScreens.Put(Project, "res://ui/Purse.tscn", Hud("Purse", nodes)); return File.ReadAllText(Script); }
        Assert.DoesNotContain("romfs", Of(Number("{link:rupees}", null)));
        string script = Of(Number("{link:rupees}/{link:maxRupees}", GameFonts.Number), Number("12", GameFonts.NumberDeco), Number("7", GameFonts.Number));
        Assert.Contains("for (const name of [\"NinDev-Number\", \"NinDev-NumberDeco\"])", script);
        Assert.Equal(3, Regex.Count(script, "<GameNumber font="));
        Assert.Contains("romfs.read", ModScripts.Detect(script));
        // What the script knows of the game's files is a path: none of a font is in it.
        Assert.DoesNotContain("OTTO", script);
        Assert.Equal([true, true, false, false, true], new[] { "12/20", "{link:rupees}", "{map:file}: 1", "x{link:rupees}", "+1,200.5" }.Select(text => GameNumbers.Write(text, ScreenValues.Has.None)));
        Assert.Equal((true, false), (GameFonts.Numbers.Contains(GameFonts.NumbersOf(GameFonts.FileOf(GameFonts.Number))), GameFonts.Numbers.Contains(GameFonts.NumbersOf(GameFonts.FileOf(GameFonts.Text)))));
    }

    /// <summary>A node that is moved and larger is so with all that is in it, and one that has a most is no larger.</summary>
    [Fact]
    public void WhatIsMovedAndHasAMostIsWrittenSo()
    {
        ScreenNode icon = new() { Name = "Bomb", Class = "Panel", Look = new("#ff0000"), Offsets = [10, 10, 60, 60], Size = [50, 50] };
        string Of(ScreenNode node) { OwnScreens.Put(Project, "res://ui/Purse.tscn", Hud("Purse", node)); return File.ReadAllText(Script).Split('\n').First(line => line.TrimStart().StartsWith("bomb: {", StringComparison.Ordinal)); }
        Assert.DoesNotContain("translate", Of(icon));
        string moved = Of(icon with { Moved = [20, -10], Zoom = 1.5f });
        Assert.Contains("translate: { x: 30, y: -15 }", moved);
        Assert.Contains("scale: 1.5", moved);
        // (its place among the others is as it was)
        Assert.Contains("left: 15", moved);
        string row = Of(new() { Name = "Row", Class = "HBoxContainer", Size = [400, 60], Needs = [50, 50], Children = [icon with { Flags = [3, 1], Most = [80, -1] }] });
        Assert.Contains("maxSize: { width: 120 }", row);
        Assert.Contains("a node with a scale, a maximum size", string.Join('\n', OwnScreens.Unseen(new(OwnScreens.SceneOf("Purse"), OwnScreens.Hud, Whole("Purse", icon with { Zoom = 2, Most = [80, -1] })))
            is var said && said.Count > 0 ? string.Join(", ", said) : ""));
    }

    /// <summary>
    /// How many Link can carry of a thing, of the game's and of the mod's own, and numbers in letters read from the game's file, in
    /// Longshot's fake game. The font is made up here: a frame for every digit, half as wide as a line is high.
    /// </summary>
    [LongshotFact]
    public void HowManyHeCanCarryIsShownInTheGamesLetters()
    {
        OwnItems.Set(Project, "MoonBomb", OwnItems.From, "Item_Bomb");
        ScreenNode At(string name, string text, float y, string? font = null) => Label(name, text, [10, y, 60, y + 23]) with { Text = new(text, 30, 30, "#ffffff", Numbers: font) };
        OwnScreens.Put(Project, "res://ui/Bag.tscn", Hud("Bag", At("Bombs", "{item:Item_Bomb:count}/{item:Item_Bomb:total}", 10), At("Purse", "{link:rupees}/{link:maxRupees}", 40), At("Moon", "{item:MoonBomb:total} {item:Item_MagicBean:total} {item:Item_Arrow_Normal:total}", 70),
            At("Deco", "{item:Item_Bomb:total}", 100, GameFonts.Number), At("Full", "Full", 130) with { While = "item:Item_Bomb:count >= 3" }));
        ModScripts.AddNeeded(Project);
        var check = ScriptCheck.Run(LongshotFactAttribute.Program(), Project, "local/test");
        Assert.True(check.Ran && check.Problems.Count == 0, string.Join('\n', check.Problems.Select(item => $"{item.File}:{item.Line} {item.Text}")));
        FakeGame.Run(LongshotFactAttribute.Program(), Project, $$"""
            const font = "{{Convert.ToHexString(GameFontReader.Close(SyntheticFonts.Digits(500), 0x1234567))}}";
            const hud = (game) => game.ui.nodes().filter((node) => node.surface === "hud");
            const text = (game) => hud(game).filter((node) => node.kind === "Text").map((node) => node.text).join(", ");
            const start = async (game) => {
              game.setFlag("PouchContentMaxNum.Bomb", 30);
              game.enterMap("test-field").setPlayer({ position: { x: 0, y: 0, z: 0 }, life: 12, maxLife: 12, rupees: 25, maxRupees: 500 }).setHeld("Item_Bomb", 3);
              await game.frames(20);
            };
            export default {
              "with the game's font": { fake: true, run: async (game, assert) => {
                game.romfs.add("Font2/Scalable/NinDev-Number.Nin_Ounce_NVN2.bfotf.zs", font.match(/../g).map((byte) => Number.parseInt(byte, 16)));
                await game.turnOff();
                await game.turnOn();
                await start(game);
                // (the font is read beside the game, so a busy computer has the plain letters for longer)
                const digits = () => hud(game).filter((node) => node.kind === "Canvas");
                for (let i = 0; i < 1000 && digits().length === 0; i++) await game.frames(1);
                assert.equal(text(game), "3/30, 25/500, 30 10 0, Full");
                const drawn = digits();
                assert.equal(drawn.length, 1);
                // Two digits of half of 45, and 6 of room on either side for what hangs over.
                assert.equal(Math.round(game.ui.layout(drawn[0]).width), 57);
                // A larger bag, and the number goes with it.
                game.setFlag("PouchContentMaxNum.Bomb", 40);
                await game.frames(5);
                assert.ok(text(game).startsWith("3/40, "), text(game));
                assert.equal(game.faults.length, 0, JSON.stringify(game.faults));
              } },
              "without it": { fake: true, run: async (game, assert) => {
                await start(game);
                assert.equal(text(game), "3/30, 25/500, 30 10 0, 30, Full");
                assert.equal(hud(game).filter((node) => node.kind === "Canvas").length, 0);
                assert.ok(game.logs.some((line) => line.text.startsWith("The numbers have the plain letters")));
                assert.equal(game.faults.length, 0, JSON.stringify(game.faults));
              } },
            };
            """, "import { item } from \"longshot/content\";\nitem({ id: \"MoonBomb\", from: \"Item_Bomb\", name: \"Moon Bomb\", slot: { with: \"Item_Bomb\" } });\n");
    }

    /// <summary>The screens in Longshot's fake game: its own check takes the script, and what is in them is where the scene has it.</summary>
    [LongshotFact]
    public void TheScreensWorkInLongshot()
    {
        ProjectFlags.Put(Project, new("Can_Wait"));
        OwnScreens.Put(Project, "res://ui/Purse.tscn", Hud("Purse", Label("Count", "{link:rupees} rupees, {link:hearts}/{link:maxHearts}, {time:clock}", [100, 200, 400, 223]) with { Needs = [50, 23], Grow = [1, 1] },
            new ScreenNode { Name = "Middle", Class = "ColorRect", Look = new("#ff0000"), Anchors = [0.5f, 1, 0.5f, 1], Offsets = [-20, -60, 20, -50], Size = [40, 10] }));
        OwnScreens.Put(Project, "res://ui/Ask.tscn", Ask());
        OwnScreens.Put(Project, "res://ui/Notes.tscn", new(OwnScreens.SceneOf("Notes"), OwnScreens.Page, Whole("Notes", Label("Line", "Notes of mine")), Tab: "My notes"));
        OwnScreens.Put(Project, "res://ui/Tag.tscn", new(OwnScreens.SceneOf("Tag"), OwnScreens.Label, Label("Name", "{actor:name} {actor:health}/{actor:maxHealth}"), Over: "Enemy_Bubble"));
        // (and over one of the mod's own, whose name in the game is made of the mod's id)
        OwnActors.Set(Project, "PaleWolf", OwnActors.From, "Enemy_Wolf");
        OwnScreens.Put(Project, "res://ui/Pale.tscn", new(OwnScreens.SceneOf("Pale"), OwnScreens.Label, Label("Name", "The pale one"), Over: ":PaleWolf"));
        // Labels that have their middle or an end over someone: one with a size, and one as large as its words.
        foreach (string? end in new[] { null, OwnScreens.LeftEnd, OwnScreens.RightEnd })
        {
            OwnScreens.Put(Project, $"res://ui/Plate{end}.tscn", new(OwnScreens.SceneOf($"Plate{end}"), OwnScreens.Label,
                new ScreenNode { Name = "Plate", Class = "ColorRect", Look = new("#ff0000"), Size = [120, 40], Offsets = [0, 0, 120, 40], Children = [Label("Line", "Here")] }, Over: "Npc_Plate", Stands: end));
            OwnScreens.Put(Project, $"res://ui/Words{end}.tscn", new(OwnScreens.SceneOf($"Words{end}"), OwnScreens.Label, Label("Line", "Where did it go?"), Over: "Npc_Words", Stands: end));
        }
        string wolf = OwnActors.GameName("local/test", new OwnActor("PaleWolf", "Enemy_Wolf"));
        File.WriteAllText(Path.Combine(ModScripts.Path(Project), "mine.ts"), """
            import { screens } from "./screens.generated.tsx";
            import { flagChanged } from "longshot/game";
            import log from "longshot/log";
            screens.pressed.on((e) => log.info(`pressed ${e.screen} ${e.button} ${screens.isShown(e.screen)}`));
            const doing = [() => { }, () => screens.show("Ask"), () => screens.hide("Purse"), () => screens.show("Purse", 1), () => screens.show("Nobody")];
            flagChanged.on((e) => { doing[e.value](); log.info(`shown ${screens.isShown("Ask")} ${screens.isShown("Purse")}`); }, { flag: "Do" });
            """);
        File.AppendAllText(Path.Combine(ModOverlay.Path(Project), ModScripts.Entry), "import \"./mine.ts\";\n");
        ModScripts.AddNeeded(Project);
        var check = ScriptCheck.Run(LongshotFactAttribute.Program(), Project, "local/test");
        Assert.True(check.Ran && check.Problems.Count == 0, string.Join('\n', check.Problems.Select(item => $"{item.File}:{item.Line} {item.Text}")));
        FakeGame.Run(LongshotFactAttribute.Program(), Project, $$"""
            const wolf = "{{wolf}}";
            const go = async (game, value) => { game.setFlag("Do", 0); await game.frames(3); game.setFlag("Do", value); await game.frames(10); };
            const said = (game, start) => game.logs.map((line) => line.text).filter((text) => text.startsWith(start)).join();
            const clean = (game, assert) => assert.equal(game.faults.length, 0, JSON.stringify(game.faults));
            export default {
              "a piece of the HUD": { fake: true, run: async (game, assert) => {
                const { ui } = game;
                game.setFlag("Do", 0);
                game.enterMap("test-field").setPlayer({ position: { x: 0, y: 0, z: 0 }, life: 10, maxLife: 12 });
                await game.frames(10);
                clean(game, assert);
                const hud = () => ui.nodes().filter((node) => node.surface === "hud");
                const text = hud().find((node) => node.kind === "Text"), at = ui.layout(text);
                assert.ok(/^\d+ rupees, 2.5\/3, \d+:\d\d$/.test(text.text), JSON.stringify(text));
                assert.equal([at.x, at.y, at.width].join(), "150,300,450");
                const places = () => hud().filter((node) => node.kind === "Box").map((node) => { const at = ui.layout(node); return [at.x, at.y, at.width, at.height].join(); });
                assert.ok(places().includes("930,990,60,15"), places().join(" "));
                await go(game, 2);
                assert.equal(hud().length, 0);
                await go(game, 3);
                assert.ok(ui.text().includes("rupees"));
                await game.frames(90);
                assert.equal(hud().length, 0);
                await go(game, 4);
                assert.ok(said(game, "No screen called").includes("Nobody"));
                clean(game, assert);
              } },
              "a window": { fake: true, run: async (game, assert) => {
                const { ui } = game;
                game.setFlag("Do", 0);
                game.enterMap("test-field");
                game.setFlag("Can_Wait", 0);
                await go(game, 1);
                const labels = () => ui.nodes().filter((node) => node.kind === "Pressable").map((node) => node.props.label).join();
                assert.equal(labels(), "Yes!,Not now");
                assert.equal(ui.windows().length, 1);
                game.setFlag("Can_Wait", 1);
                await game.frames(10);
                assert.equal(labels(), "Yes!,Not now,Wait");
                for (const nav of ["down", "down", "confirm"]) { ui.nav(nav); await game.frames(5); }
                assert.equal(said(game, "pressed"), "pressed Ask Wait true");
                for (const nav of ["up", "confirm"]) { ui.nav(nav); await game.frames(10); }
                assert.equal(said(game, "pressed"), "pressed Ask Wait true,pressed Ask No false");
                assert.equal(ui.windows().length, 0);
                await go(game, 1);
                assert.equal(ui.windows().length, 1);
                ui.nav("back");
                await game.frames(10);
                assert.equal(ui.windows().length, 0);
                await go(game, 4);
                assert.ok(said(game, "shown").endsWith("shown false true"), said(game, "shown"));
                clean(game, assert);
              } },
              "a page": { fake: true, run: async (game, assert) => {
                const { ui, menu } = game;
                game.setFlag("Do", 0);
                game.enterMap("test-field");
                await game.frames(10);
                assert.equal(menu.pausePages[menu.pausePages.indexOf("items") + 1].label, "My notes");
                menu.openPause({ id: "screen-notes-8a75" });
                await game.frames(10);
                assert.equal(menu.activePage.label, "My notes");
                assert.ok(ui.text().endsWith("Notes of mine"), ui.text());
                clean(game, assert);
              } },
              "a label": { fake: true, run: async (game, assert) => {
                const { ui } = game;
                game.setFlag("Do", 0);
                game.enterMap("test-field").setPlayer({ position: { x: 0, y: 0, z: 0 }, life: 12, maxLife: 12 });
                await game.frames(5);
                assert.equal(ui.worlds().length, 0);
                game.contentData({ tables: { ActorInfo: [{ __RowId: "Enemy_Bubble" }] }, texts: { USen: { "ActorMsg/Enemy.msbt": { Enemy_Bubble_Name: "Bubble" } } }, language: "en-US" });
                game.setActor("bubble", { file: "Enemy_Bubble", type: "Enemy_Bubble", position: { x: 3, y: 0, z: 0 }, life: 8, maxLife: 8 });
                await game.frames(5);
                assert.equal(ui.worlds().length, 1);
                assert.ok(ui.text().includes("Bubble 8/8"), ui.text());
                game.setActor("wolf", { file: wolf, type: wolf, position: { x: -3, y: 0, z: 0 }, life: 8, maxLife: 8 });
                await game.frames(5);
                assert.equal(ui.worlds().length, 2);
                assert.ok(ui.text().includes("The pale one"), ui.text());
                clean(game, assert);
              } },
              "the end of a label that is over someone": { fake: true, run: async (game, assert) => {
                const { ui } = game;
                game.setFlag("Do", 0);
                game.enterMap("test-field").setPlayer({ position: { x: 0, y: 0, z: 0 }, life: 12, maxLife: 12 });
                for (const name of ["Npc_Plate", "Npc_Words"]) {
                  game.setActor("someone", { file: name, type: name, position: { x: 1, y: 0, z: 0 }, life: 8, maxLife: 8 });
                  await game.frames(5);
                  const roots = ui.worlds();
                  assert.equal(roots.length, 3);
                  // (what has an end over them is in a room of two halves, and the other half is empty)
                  const label = ({ children: [all] }) => all.children?.length === 2 ? all.children.find((half) => half.kind === "Text" || half.children?.length) : all;
                  const [middle, left, right] = roots.map(({ root, x, y }) => {
                    const it = ui.layout(label(root).id);
                    return { from: it.x - x, to: it.x + it.width - x, below: it.y + it.height - y, wide: it.width };
                  });
                  const near = (is, wanted, what) => assert.ok(Math.abs(is - wanted) < 1, `${name}: ${what} is at ${is} and not ${wanted}`);
                  if (name === "Npc_Plate") near(middle.wide, 180, "its width");
                  assert.ok(middle.wide > 40, `${name}: it is ${middle.wide} wide`);
                  for (const one of [middle, left, right]) { near(one.wide, middle.wide, "a width"); near(one.below, 0, "its lower side"); }
                  near(middle.from, -middle.wide / 2, "the left end of one by its middle");
                  near(left.from, 0, "the left end of one by its left end");
                  near(right.to, 0, "the right end of one by its right end");
                  game.removeActor("someone");
                  await game.frames(5);
                }
                clean(game, assert);
              } },
            };
            """);
    }
}
