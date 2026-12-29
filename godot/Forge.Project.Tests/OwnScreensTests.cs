using System.Text.Json;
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
        Children = [Label("Question", "Fight?"), Button("Yes", "Yes!", true), Button("No", "Not now", true), Button("Wait", "Wait") with { While = "Can_Wait" }],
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
        Assert.Empty(OwnScreens.Put(Project, "res://ui/Purse.tscn", Hud("Purse", Label("Count", "{rupees} rupees"))));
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
        Assert.Equal([("rupees", ">=", "100"), ("item:Item_Bomb", "<", "5"), ("flag:Seen", "===", "2"), ("flag:Seen", "!==", "0")],
            new[] { "rupees >= 100", "item:Item_Bomb<5", "Seen = 2", "Seen" }.Select(ScreenValues.Test));
        Assert.Equal([true, true, false, false, true], new[] { "rupees > 0", "state:menu", "state:menu > 0", "clock", "taken" }.Select(wait => ScreenValues.Waits(wait)));
        Assert.Equal(["actorHearts", "taken"], ScreenValues.UnknownIn("{rupees} {actorHearts} {taken}", ScreenValues.Has.None));
        Assert.Equal(["actorHearts"], ScreenValues.UnknownIn("{rupees} {actorHearts} {taken} {left}", ScreenValues.Has.Taken));
        // An item that gets another name is followed in a comparison too.
        Assert.Equal("\"item:Sun < 5\" \"{item:Sun}\" \"item:MoonDust\"", ScreenValues.WithItem("\"item:Moon < 5\" \"{item:Moon}\" \"item:MoonDust\"", "Moon", "Sun"));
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
        OwnScreens.Put(Project, "res://ui/Purse.tscn", Hud("Purse", Label("Count", "{rupees}"), new ScreenNode { Name = "Own", Class = "TextureRect", Picture = Tile }, new ScreenNode { Name = "Bomb", Class = "TextureRect", Picture = new(Item: "Item_Bomb") }));
        Assert.Empty(Said());
        OwnScreens.Put(Project, "res://ui/Box.tscn", Hud("Box", new ScreenNode { Name = "Back", Class = "Panel", Look = new(Layers: [new(new(Frame: new(Glow, [20, 20, 20, 20])), [0, 0, 1, 1], [0, 0, 0, 0])]) }));
        OwnScreens.Put(Project, "res://ui/Keys.tscn", Hud("Keys", Label("Confirm", "A") with { Prompt = "confirm" }, Label("Words", "Talk") with { Text = new("Talk", 16, 23, "#ffffff", Weight: 600) }));
        Assert.Equal("Preview: not seen in the game yet, only in Longshot's test game: a box made of pictures, the pictures of the game's map and menus, the game's letters, the player's own buttons. (yours: Box, Keys)", Assert.Single(Said()));
    }

    /// <summary>
    /// Boxes and bars made of pictures in Longshot's fake game: its check takes the script, the corners of a picture are as large as
    /// they are and the rest is as long as there is room, and what fills a bar is cut off and not made shorter.
    /// </summary>
    [LongshotFact]
    public void PicturesInPiecesWorkInLongshot()
    {
        ScreenNode At(string name, string type, float x, float y, float width, float height) => new() { Name = name, Class = type, Offsets = [x, y, x + width, y + height], Size = [width, height] };
        ScreenLook framed = new(Frame: new(Tile, [10, 10, 10, 10]), Padding: [12, 12, 12, 12]);
        OwnScreens.Put(Project, "res://ui/Boxes.tscn", Hud("Boxes",
            At("Frame", "Panel", 100, 100, 200, 100) with { Look = framed },
            At("Gauge", "TextureProgressBar", 400, 100, 100, 20) with { Bar = new(0, 100, 0, new(Frame: new(Tile, [0, 0, 0, 0])), Shows: "rupees", Room: [100, 20]), Needs = [100, 20] },
            At("Rich", "Label", 10, 400, 200, 23) with { Text = new("Rich", 16, 23, "#ffffff", Weight: 500), While = "rupees >= 100" },
            At("Poor", "Label", 10, 430, 200, 23) with { Text = new("Poor", 16, 23, "#ffffff"), Unless = "rupees >= 100" },
            At("Confirm", "Label", 10, 460, 24, 24) with { Text = new("A", 16, 23, "#ffffff"), Prompt = "confirm" }));
        OwnScreens.Put(Project, "res://ui/Rows.tscn", new(OwnScreens.SceneOf("Rows"), OwnScreens.Window, Whole("Rows", new ScreenNode
        {
            Name = "List", Class = "PanelContainer", Offsets = [100, 300, 500, 460], Size = [400, 160], Needs = [224, 64], Look = framed with { Layers = [new(new("#102030", Radius: [4, 4, 4, 4]), [0, 0, 1, 0], [4, 4, -4, 20])] },
            Children = [Button("Row", "A row") with { Look = framed, Looks = new() { ["hover"] = new(Frame: new(Glow, [20, 20, 20, 20], Tiles: [true, false])), ["focus"] = new("#ffffff40"), ["press"] = new("#000000") } }],
        })));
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
                game.enterMap("test-field").setPlayer({ position: { x: 0, y: 0, z: 0 }, life: 12, maxLife: 12, rupees: 25, maxRupees: 500 });
                await game.frames(10);
                assert.equal(game.faults.length, 0, JSON.stringify(game.faults));
                const box = (node) => { const at = ui.layout(node); return [at.x, at.y, at.width, at.height].map((side) => Math.round(side)).join(); };
                const under = (node) => ui.nodes().filter((one) => { for (let at = one; at; at = ui.nodes().find((up) => up.id === at.parent)) if (at.id === node.id) return true; return false; });
                const at = (place) => ui.nodes().find((node) => node.kind === "Box" && box(node) === place);
                const images = under(at("150,150,300,150")).filter((node) => node.kind === "Image").map(box);
                const across = [[150, 45], [-105, 810], [405, 45]], down = [[150, 45], [45, 360], [255, 45]];
                assert.equal(images.join(" "), down.flatMap(([y, h]) => across.map(([x, w]) => `${x},${y},${w},${h}`)).join(" "));
                // A quarter of the bar is there, and its picture is as wide as the whole bar.
                assert.ok(at("600,150,38,30"), ui.nodes().map(box).join(" "));
                assert.equal(under(at("600,150,38,30")).filter((node) => node.kind === "Image").map(box).join(), "600,150,150,30");
                const text = () => ui.nodes().filter((node) => node.kind === "Text").map((node) => node.text).join();
                assert.ok(text().includes("Poor") && !text().includes("Rich"), text());
                game.setPlayer({ position: { x: 0, y: 0, z: 0 }, life: 12, maxLife: 12, rupees: 100, maxRupees: 500 });
                await game.frames(5);
                assert.ok(text().includes("Rich") && !text().includes("Poor"), text());
                game.setFlag("Do", 1);
                await game.frames(20);
                assert.equal(ui.nodes("window").filter((node) => node.kind === "Pressable").map((node) => node.props.label).join(), "A row");
                assert.equal(game.faults.length, 0, JSON.stringify(game.faults));
              } },
            };
            """, more: mod =>
        {
            Directory.CreateDirectory(Path.Combine(mod, OwnScreens.Pictures));
            File.WriteAllBytes(Path.Combine(mod, OwnScreens.PictureFile(Tile.Path)), PngImage.Encode([.. Enumerable.Range(0, 30 * 30).SelectMany(_ => new byte[] { 200, 10, 20, 255 })], 30, 30));
        });
    }

    /// <summary>The screens in Longshot's fake game: its own check takes the script, and what is in them is where the scene has it.</summary>
    [LongshotFact]
    public void TheScreensWorkInLongshot()
    {
        ProjectFlags.Put(Project, new("Can_Wait"));
        OwnScreens.Put(Project, "res://ui/Purse.tscn", Hud("Purse", Label("Count", "{rupees} rupees, {hearts}/{maxHearts}, {clock}", [100, 200, 400, 223]) with { Needs = [50, 23], Grow = [1, 1] },
            new ScreenNode { Name = "Middle", Class = "ColorRect", Look = new("#ff0000"), Anchors = [0.5f, 1, 0.5f, 1], Offsets = [-20, -60, 20, -50], Size = [40, 10] }));
        OwnScreens.Put(Project, "res://ui/Ask.tscn", Ask());
        OwnScreens.Put(Project, "res://ui/Notes.tscn", new(OwnScreens.SceneOf("Notes"), OwnScreens.Page, Whole("Notes", Label("Line", "Notes of mine")), Tab: "My notes"));
        OwnScreens.Put(Project, "res://ui/Tag.tscn", new(OwnScreens.SceneOf("Tag"), OwnScreens.Label, Label("Name", "Bubble {actorHearts}/{actorMaxHearts}"), Over: "Enemy_Bubble"));
        // (and over one of the mod's own, whose name in the game is made of the mod's id)
        OwnActors.Set(Project, "PaleWolf", OwnActors.From, "Enemy_Wolf");
        OwnScreens.Put(Project, "res://ui/Pale.tscn", new(OwnScreens.SceneOf("Pale"), OwnScreens.Label, Label("Name", "The pale one"), Over: ":PaleWolf"));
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
                game.setActor("bubble", { file: "Enemy_Bubble", type: "Enemy_Bubble", position: { x: 3, y: 0, z: 0 }, life: 8, maxLife: 8 });
                await game.frames(5);
                assert.equal(ui.worlds().length, 1);
                assert.ok(ui.text().includes("Bubble 2/2"), ui.text());
                game.setActor("wolf", { file: wolf, type: wolf, position: { x: -3, y: 0, z: 0 }, life: 8, maxLife: 8 });
                await game.frames(5);
                assert.equal(ui.worlds().length, 2);
                assert.ok(ui.text().includes("The pale one"), ui.text());
                clean(game, assert);
              } },
            };
            """);
    }
}
