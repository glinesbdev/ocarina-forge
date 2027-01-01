using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

/// <summary>What a rule gives to Link: whether the game shows it, and the screen of the mod's own that does where it does not.</summary>
[Trait("Area", "Blocks")]
public sealed class GameGiftsTests : IDisposable
{
    const string Sword = "Weapon_Sword_Kokiri", Shield = "Weapon_Shield_Deku", Arrow = "Item_Arrow", Bundle = "Item_Arrow_10", Heart = "Obj_HeartPiece", Rupee = "Obj_Rupee_Blue";

    readonly TempFolder _root = new("forge-gifts");
    string Project => Path.Combine(_root.Path, "project");

    public void Dispose() => _root.Dispose();

    static BlockRow When(string kind, string arg, params BlockAction[] then) => Blocks.NewRow(kind, arg, null) with { Then = [.. then] };
    static BlockAction Give(string item, string count = "1", bool? show = null) => new("give-item", "", item, count, Show: show);
    static BlockAction Wear(string item, bool? show = null) => BlockValues.Change("link:shield", item, "give", "") with { Show = show };

    static Dictionary<string, object?> Of(params (string Key, object? Value)[] says) => says.ToDictionary(say => say.Key, say => say.Value);

    /// <summary>A game whose bag knows these few, as the real one has them.</summary>
    DumpFolder Dump()
    {
        string dump = SyntheticDump.Write(Path.Combine(_root.Path, "dump"));
        SyntheticActors.Write(dump);
        SyntheticItems.Write(dump);
        (string Actor, Dictionary<string, object?> Row)[] rows =
        [
            (Sword, Of(("PouchSpecialDeal", "None"))), (Shield, Of(("PouchStockable", false))), (Arrow, Of(("PouchStockable", true), ("PouchSpecialDeal", "None"))),
            (Bundle, Of(("BundleActor", $"Work/Actor/{Arrow}.engine__actor__ActorParam.gyml"))), (Rupee, Of(("PouchStockable", true))),
            (Heart, Of(("PouchStockable", true), ("PouchSpecialDeal", "HeartPiece"))), ("Item_Dungeon_SmallKey", Of(("PouchStockable", true), ("PouchSpecialDeal", "SmallKey"))),
        ];
        AddToBag(dump, rows);
        ManifestStore.SaveRequest(Project, new ProjectRequest { Dump = dump });
        return DumpFolder.Open(dump);
    }

    /// <summary>Puts items in the table of the bag of a synthetic game that has one.</summary>
    internal static void AddToBag(string dump, params (string Actor, Dictionary<string, object?> Row)[] rows)
    {
        const string table = "RSDB/PouchActorInfo.Product.110.rstbl.byml.zs";
        var all = (List<object?>)DumpFolder.Open(dump).ReadByml(table)!;
        all.AddRange(rows.Select(row => (object?)new Dictionary<string, object?>(row.Row) { ["__RowId"] = row.Actor }));
        File.WriteAllBytes(Path.Combine(dump, "romfs", table), ZstdFrames.Compress(BymlWriter.Dump(all)));
    }

    void Screen(string name, string picture, bool giving = true, double stays = 1)
    {
        Directory.CreateDirectory(Path.Combine(Project, OwnScreens.Folder));
        ScreenNode Text(string node, string text) => new() { Name = node, Class = "Label", Size = [50, 23], Needs = [50, 23], Text = new(text, 16, 23, "#ffffff") };
        OwnScreens.Put(Project, OwnScreens.SceneOf(name), new(OwnScreens.SceneOf(name), OwnScreens.Hud, new ScreenNode
        {
            Name = name, Anchors = [0, 0, 1, 1], Size = [1280, 720],
            Children = giving
                ? [new ScreenNode { Name = picture, Class = "TextureRect", Offsets = [10, 10, 60, 60], Size = [50, 50], Picture = new(Taken: true) }, Text("Given", "+{item:given}") with { While = "item:given > 1" }, Text("Has", "{item:has} now") with { While = "item:has > 1" }, Text("Most", "of {item:total}") with { While = "item:total > 0" }]
                : [Text("Taken", "-{item:taken}")],
        }, ByRule: true, ByTaking: !giving, Stays: stays, ByGiving: giving));
    }

    string Screens => File.ReadAllText(Path.Combine(ModScripts.Path(Project), OwnScreens.Generated));

    [Fact]
    public void WhatTheGameShowsIsReadFromItsOwnTable()
    {
        var gifts = new GameGifts(Dump(), Project);
        Assert.Equal([true, true, true], new[] { Arrow, Bundle, Rupee }.Select(gifts.Shows));
        // Gear has no number; the game counts a piece of heart and a key in ways of its own, and a key is named with its dungeon.
        Assert.Equal([false, false, false, false], new[] { Sword, Shield, Heart, "Item_Dungeon_SmallKey_FireTemple" }.Select(gifts.Shows));
        // Of what is not known nothing is said.
        Assert.Equal([null, null, null, null], new[] { "", "{which}", "Item_Nothing", ":Gone" }.Select(gifts.Shows));
        string[] games = [Arrow, Bundle, SyntheticItems.Seeds, SyntheticItems.Stone, Rupee];
        Assert.Equal(games, gifts.All());
        // One of the mod's own is as the export writes its row: that of what it is made from, and a number once it is used up.
        OwnItems.Set(Project, "Twin", OwnItems.From, Sword);
        OwnItems.Set(Project, "Dart", OwnItems.From, SyntheticItems.Stone);
        Assert.Equal([false, true], new[] { ":Twin", ":Dart" }.Select(gifts.Shows));
        Assert.Equal([.. games, ":Dart"], gifts.All());
    }

    [Fact]
    public void AGiftTheGameDoesNotShowIsTickedAsItIsChosen()
    {
        var gifts = new GameGifts(Dump(), Project);
        BlockAction Kept(BlockAction now, BlockAction was) => Blocks.WithGiftShown(now, was, gifts);
        Assert.True(Kept(Give(Sword), Give(Arrow)).Show);
        Assert.True(Kept(Wear(Shield), BlockValues.Change("link:shield", Shield, "wear", "")).Show);
        Assert.True(Kept(Give("{which}"), Give(Arrow)).Show);
        // Not one that is there already, nor one whose author took the tick away.
        Assert.Null(Kept(Give(Sword, "2"), Give(Sword)).Show);
        Assert.False(Kept(Give(Shield, show: false), Give(Sword, show: false)).Show);
        // The game shows this one, so there is nothing to tick; and without its files nothing is known.
        Assert.Null(Kept(Give(Arrow, show: true), Give(Sword, show: true)).Show);
        Assert.Null(Blocks.WithGiftShown(Give(Sword), Give(Arrow), null).Show);
        Assert.Null(Kept(new("take-item", "", Sword, "1"), Give(Arrow)).Show);
        // The card of one from before says it, once for each item.
        Assert.Contains("the game does not show", Assert.Single(Blocks.GiftNotes(When("loaded", "", Give(Sword), Give(Sword), Give(Arrow), Give("{which}"), Give(Shield, show: false)), gifts)));
        Assert.Equal(BlockStatus.Preview, Blocks.StatusOf(Give(Sword, show: true))!.Value.Status);
        Assert.EndsWith("and show it", Blocks.Describe(When("loaded", "", Give(Sword, show: true))));
    }

    [Fact]
    public void WithoutATickTheScriptsAreWhatTheyWere()
    {
        Dump();
        BlockRow[] rows(bool? show) => [When("loaded", "", Give(Sword, show: show), Give(Bundle), Wear(Shield, show))];
        var plain = Blocks.Compile(rows(null), [], BlockProject.Of(Project));
        Assert.DoesNotContain("screens", plain.Text + plain.Helpers);
        Assert.Contains("function giveItem(item: string, count: number) {", plain.Helpers);
        Assert.Equal((plain.Text, plain.Helpers), Both(Blocks.Compile(rows(false), [], BlockProject.Of(Project))));
        // A tick on what the game shows says nothing either.
        Assert.Equal((plain.Text, plain.Helpers), Both(Blocks.Compile([When("loaded", "", Give(Sword), Give(Bundle, show: true), Wear(Shield))], [], BlockProject.Of(Project))));
        Assert.DoesNotContain("\"show\"", Blocks.Serialize(rows(null).ToList()));

        var shown = Blocks.Compile(rows(true), [], BlockProject.Of(Project));
        Assert.Contains($"giveItem(\"{Sword}\", 1, true);", shown.Text);
        Assert.Contains($"giveItem(\"{Bundle}\", 1);", shown.Text);
        Assert.Contains($"giveAndPutOn(\"shield\", \"{Shield}\", true);", shown.Text);
        Assert.Contains("screens.gave(item, count, items.held(item) ?? count);", shown.Helpers);
        // The game's names are in it only where it cannot be told before which item it is.
        Assert.DoesNotContain("gameShows", shown.Helpers);

        static (string, string) Both(BlocksCode code) => (code.Text, code.Helpers);
    }

    [Fact]
    public void WhatAFunctionIsGivenIsToldApartAsItRuns()
    {
        Dump();
        OwnItems.Set(Project, "Dart", OwnItems.From, SyntheticItems.Stone);
        BlockRow hand = Blocks.NewFunction("hand") with { Inputs = [new BlockInput("which", Sword)], Then = [Give("{which}", show: true)] };
        BlockRow Run(string item) => When("loaded", "", new BlockAction("run", Name: "hand", Inputs: new() { ["which"] = item }));
        string Helpers(params BlockRow[] rows) => Blocks.Compile([hand, .. rows], [], BlockProject.Of(Project)).Helpers;
        Assert.DoesNotContain("gameShows", Helpers(Run(Sword)));
        string mixed = Helpers(Run(Sword), Run(Bundle), Run(":Dart"));
        Assert.Contains($"const gameShows = new Set([\n  \"{Bundle}\",\n]);", mixed);
        Assert.Contains("if (gameShows.has(item) || item === own(\"Dart\")) return;", mixed);
    }

    [Fact]
    public void AScreenHasToShowWhatIsGiven()
    {
        Dump();
        List<string> Notes(BlockRow row) => Blocks.ScreenNotes(row, [row], () => OwnScreens.ByName(Project));
        Screen("Taken", "Item", giving: false);
        string before = Screens;
        Assert.DoesNotContain("gave", before);
        Assert.Contains("no screen of this mod shows what is given", Assert.Single(Notes(When("loaded", "", Give(Sword, show: true)))));
        Assert.Empty(Notes(When("loaded", "", Give(Sword))));
        // A rule that asks for it has a function to call, which does nothing.
        Blocks.Save(Project, [When("loaded", "", Give(Sword, show: true))]);
        Assert.Contains("gave(_what: string", Screens);
        Screen("Given", "Item");
        Assert.Empty(Notes(When("loaded", "", Give(Sword, show: true))));
        Assert.Contains("Given opens by itself for what a rule gives", Assert.Single(Notes(When("loaded", "", new BlockAction("screen", Name: "Given")))));
        Assert.Contains("gave(what: string", Screens);
        var given = OwnScreens.Read(Project).Single(screen => screen.Name == "Given");
        Assert.Empty(OwnScreens.Problems(given));
        Assert.Contains("{item:given}", string.Join('\n', OwnScreens.Problems(given with { ByGiving = false })));
        Assert.Contains("{item:given}", string.Join('\n', OwnScreens.Problems(given with { ByGiving = false, ByTaking = true })));
    }

    /// <summary>What rules give to Link, on a screen of the mod's own in Longshot's fake game, which tells what the game's own window shows.</summary>
    [LongshotFact]
    public void WhatIsGivenIsShownInLongshot()
    {
        Dump();
        Screen("Given", "Item");
        Screen("Taken", "Item", giving: false);
        BlockRow Do(int value, params BlockAction[] then) => When("flag", "Do", then) with { If = new("eq", $"{value}") };
        BlockAction Hand(string item) => new("run", Name: "hand", Inputs: new() { ["which"] = item });
        Blocks.Save(Project,
        [
            Do(1, Give(Sword, show: true)), Do(2, Give(Bundle), Give(Rupee)), Do(3, Wear(Shield, true)), Do(4, Hand("Item_Mask_Bunny"), Hand(Bundle)), Do(5, Give(Shield)),
            Do(6, Give("Weapon_Shield_Hylian", show: true), Give("Item_Ocarina_Fairy", show: true), new("take-item", "", Arrow, "1", Show: true)),
            Blocks.NewFunction("hand") with { Inputs = [new BlockInput("which", Sword)], Then = [Give("{which}", show: true)] },
        ]);
        ModScripts.AddNeeded(Project);
        var check = ScriptCheck.Run(LongshotFactAttribute.Program(), Project, "local/test");
        Assert.True(check.Ran && check.Problems.Count == 0, string.Join('\n', check.Problems.Select(item => $"{item.File}:{item.Line} {item.Text}")));
        FakeGame.Run(LongshotFactAttribute.Program(), Project, """
            const go = async (game, value, frames = 12) => { game.setFlag("Do", 0); await game.frames(3); game.setFlag("Do", value); await game.frames(frames); };
            const seen = (game) => game.ui.nodes().filter((node) => node.surface === "hud" && node.kind !== "Box").map((node) => node.item ?? node.text ?? node.kind).join(" ");
            export default {
              "what was given": { fake: true, run: async (game, assert) => {
                game.setFlag("Do", 0);
                game.setFlag("PouchContentMaxNum.Rupee", 200).setFlag("PouchContentMaxNum.Arrow", 30);
                game.enterMap("test-field").setPlayer({ position: { x: 0, y: 0, z: 0 }, life: 12, maxLife: 12, rupees: 50, maxRupees: 200 });
                await game.frames(10);
                // One sword: its picture, and no number.
                await go(game, 1);
                assert.equal(seen(game), "Icon");
                assert.equal(game.held?.("Weapon_Sword_Kokiri") ?? 1, 1);
                await game.frames(100);
                assert.equal(seen(game), "");
                // What the game shows, it alone shows.
                await go(game, 2);
                assert.equal(seen(game), "");
                await game.frames(400);
                // Given and put on, once: he has it the second time.
                await go(game, 3);
                assert.equal(seen(game), "Icon");
                await game.frames(100);
                await go(game, 3);
                assert.equal(seen(game), "");
                // A function's input: the mask is shown here, the arrows by the game.
                await go(game, 4);
                assert.equal(seen(game), "Icon");
                await game.frames(100);
                assert.equal(seen(game), "");
                // No tick, nothing shown.
                await go(game, 5);
                assert.equal(seen(game), "");
                // What is taken and what is given come one after another.
                await game.give("Item_Arrow", 5);
                await game.frames(5);
                await go(game, 6);
                assert.equal(seen(game), "-1");
                await game.frames(78);
                assert.equal(seen(game), "Icon");
                await game.frames(78);
                assert.equal(seen(game), "Icon");
                await game.frames(100);
                assert.equal(seen(game), "");
                assert.equal(game.faults.length, 0, JSON.stringify(game.faults));
              } },
              "a gift during a conversation": { fake: true, run: async (game, assert) => {
                game.setFlag("Do", 0);
                game.enterMap("test-field").setPlayer({ position: { x: 0, y: 0, z: 0 }, life: 12, maxLife: 12 });
                await game.frames(10);
                game.setState({ mode: "movie" });
                await game.frames(5);
                await go(game, 1, 60);
                assert.equal(seen(game), "");
                game.setState({ mode: "play" });
                await game.frames(20);
                assert.equal(seen(game), "Icon");
              } },
            };
            """);
    }
}
