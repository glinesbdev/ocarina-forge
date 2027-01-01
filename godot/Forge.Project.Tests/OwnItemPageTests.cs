using System.Diagnostics;
using System.Text;
using System.Text.Json.Nodes;
using OcarinaForge.Import;
using Xunit;
using static OcarinaForge.Project.LongshotPackage;
using static OcarinaForge.Project.Tests.SyntheticItems;

namespace OcarinaForge.Project.Tests;

/// <summary>The page of the + menu a mod has for its own items: what is on it, what it is called, and how it works in Longshot's test game.</summary>
[Trait("Area", "Items")]
public sealed class OwnItemPageTests : IDisposable
{
    const string Mod = "local/test";

    readonly TempFolder _root = new("forge-own-item-page");
    readonly DumpFolder _dump;

    string Project => Path.Combine(_root.Path, "project");
    string PageFile => Path.Combine(Project, OwnItemPage.Shown);

    public OwnItemPageTests()
    {
        string dump = SyntheticDump.Write(Path.Combine(_root.Path, "dump"));
        SyntheticActors.Write(dump);
        Write(dump);
        Directory.CreateDirectory(Project);
        _dump = DumpFolder.Open(dump);
    }

    public void Dispose() => _root.Dispose();

    void Make(string id, string from, string bag = OwnItemEdits.OwnPage, params (string Key, JsonNode? Value)[] values)
    {
        OwnItems.Set(Project, id, OwnItems.From, from);
        if (bag.Length > 0) OwnItems.Set(Project, id, OwnItemEdits.BagKey, bag);
        foreach (var (key, value) in values) OwnItems.Set(Project, id, key, value);
    }

    ModBuild Export(bool current = true, ModManifest? manifest = null)
    {
        var mod = new ModBuild(_dump, Project, Mod, current, [], []) { Name = "my adventure", Manifest = manifest ?? new() };
        foreach (var part in ModParts.All([]).Where(part => part.GetType().Name == "OwnItemPart")) part.Add(mod);
        return mod;
    }

    static string Text(ModBuild mod, string path) => Encoding.UTF8.GetString(mod.Files.Single(file => file.Path == path).Data);

    [Fact]
    public void ItIsCalledAsTheModUntilTheAuthorSaysAnother()
    {
        // The game's tabs begin with a capital, and Longshot takes 48 bytes on one line.
        Assert.Equal(("My adventure", "small things", "Items"), (OwnItemPage.Title("", "my adventure"), OwnItemPage.Title("small things", "my adventure"), OwnItemPage.Title("", "")));
        Assert.Equal("Two lines", OwnItemPage.Title("Two\nlines", ""));
        Assert.Equal((48, 16), (OwnItemPage.Title("", new string('a', 60)).Length, OwnItemPage.Title("", new string('\u3042', 20)).Length));

        Assert.Equal("", OwnItemPage.NameOf(Project));
        OwnItemPage.SetName(Project, null);
        Assert.False(File.Exists(PageFile));
        OwnItemPage.SetName(Project, " Bag of things ");
        Assert.Equal(("Bag of things", "{\n  \"name\": \"Bag of things\"\n}\n"), (OwnItemPage.NameOf(Project), File.ReadAllText(PageFile).ReplaceLineEndings("\n")));
        // (it lies beside the items, and is none)
        Assert.Empty(OwnItems.Ids(Project));
        Assert.Throws<InvalidOperationException>(() => OwnItemPage.SetName(Project, new string('a', 49)));
        OwnItemPage.SetName(Project, "");
        Assert.False(File.Exists(PageFile));
        File.WriteAllText(PageFile, "{ nothing");
        Assert.Throws<InvalidDataException>(() => OwnItemPage.SetName(Project, "x"));
        Assert.Equal("{ nothing", File.ReadAllText(PageFile));
        Make("MoonDisc", Disc);
        var mod = Export();
        Assert.Contains("could not be read", Assert.Single(mod.Warnings, warning => warning.StartsWith(OwnItemPage.Shown, StringComparison.Ordinal)));
        Assert.Contains("const title = \"My adventure\";", Text(mod, OwnItemPage.ScriptPath));
    }

    [Fact]
    public void AnAuthorsOwnManifestNamesTheModAndSoThePage()
    {
        Directory.CreateDirectory(ModOverlay.Path(Project));
        File.WriteAllText(Path.Combine(ModOverlay.Path(Project), LongshotManifest.Toml), "id = \"local/test\"\nname = \"Mushroom days\"\n");
        Assert.Equal("Mushroom days", ExportOptions.ModName(Project));
        // (an export that gives no name has the ID's words)
        Assert.Equal("my map mod", new ModBuild(_dump, Project, "local/my-map-mod", true, [], []).Name);
    }

    [Fact]
    public void TheModHasThePageForTheItemsThatAreOnIt()
    {
        Make("MoonDisc", Disc, values: [(OwnItems.Name, "Moon \"M\" Disc"), (OwnItemEdits.DescriptionKey, "It {comes}\nback.")]);
        Make("OldStone", Stone);
        Make("Pebbles", Seeds);
        Make("Shiny", Arrow);
        Make("StarDisc", Disc, OwnItemEdits.OwnSquare);
        Make("SunDisc", Disc, "");
        var mod = Export();
        string script = Text(mod, OwnItemPage.ScriptPath);
        // A text of the page is as it is: no control tags, so no brace is written twice.
        Assert.Contains($"  {{ id: \":MoonDisc\", name: \"Moon \\u0022M\\u0022 Disc\", text: \"It {{comes}}\\nback.\", icon: null, from: \"{Disc}\", use: true }},\n", script);
        // What Link only has, or cannot use, is shown and not held.
        Assert.Contains($"id: \":OldStone\", name: \"Old Stone\", text: \"\", icon: null, from: \"{Stone}\", use: false", script);
        Assert.Contains($"id: \":Pebbles\", name: \"Pebbles\", text: \"\", icon: null, from: \"{Seeds}\", use: false", script);
        Assert.DoesNotContain("StarDisc", script);
        Assert.DoesNotContain("SunDisc", script);
        Assert.DoesNotContain("/*", script.Split("/** ")[0]);
        Assert.Contains($"const games: string[] = [\"{Disc}\", ", script);

        Assert.Equal((OwnItemPage.ScriptPath, true), (mod.Manifest.Entry, OwnItemPage.Permissions.All(mod.Manifest.ForgePermissions!.Contains)));
        string content = Text(mod, ModOverlay.ContentModule);
        // Longshot gives what Link uses a square to itself, and the page finds it there. A thing he only has can have none.
        Assert.Contains($"slot: ownItemHas(\"content.item.independentSlot\") ? {{ id: \"MoonDisc\" }} : {{ with: \"{Disc}\" }}", content);
        Assert.Contains($"...(ownItemHas(\"game.pauseMenu.addPage\") ? {{}} : {{ slot: {{ with: \"{Stone}\" }} }})", content);
        // Nothing on the page crowds a square, and only the arrow has something to say.
        Assert.DoesNotContain(mod.Warnings, warning => warning.Contains("at a time") || warning.Contains("is left out") || warning.StartsWith("Shiny: ", StringComparison.Ordinal));
        Assert.StartsWith("StarDisc: an item with a square of its own", Assert.Single(mod.Warnings, warning => warning.Contains("Quick Select Items")));
        Assert.True(OwnItemFacter.WhenShown(_dump, Arrow, OwnItemEdits.OwnPage) is ({ } held, false) && held.Contains($"the game's own {Arrow} too"));
        Assert.Null(OwnItemFacter.WhenShown(_dump, Disc, OwnItemEdits.OwnPage));
        Assert.Equal((null, null), (OwnItemFacter.SharedWith(_dump, Disc, OwnItemEdits.OwnPage), OwnItemFacter.SharedWith(_dump, Stone, OwnItemEdits.OwnPage)));
    }

    [Fact]
    public void AModWithNothingOnItHasNoPage()
    {
        Make("MoonDisc", Disc, "");
        Make("StarDisc", Disc, OwnItemEdits.OwnSquare);
        var mod = Export();
        Assert.DoesNotContain(mod.Files, file => file.Path == OwnItemPage.ScriptPath);
        Assert.DoesNotContain("ui.pausemenu", mod.Manifest.ForgePermissions!);
    }

    [Fact]
    public void ALargeIconIsASmallerPictureOnThePage()
    {
        Make("MoonDisc", Disc, values: [(OwnItemEdits.IconKey, "big.png")]);
        Make("StarDisc", Disc, values: [(OwnItemEdits.IconKey, "small.png")]);
        // (one half red, the other clear)
        static byte[] Half(int side) => PngImage.Encode([.. Enumerable.Range(0, side * side).SelectMany(at => at % side < side / 2 ? new byte[] { 200, 10, 20, 255 } : [0, 0, 0, 0])], side, side);
        File.WriteAllBytes(OwnItems.Disk(Project, "MoonDisc", "big.png"), Half(1024));
        File.WriteAllBytes(OwnItems.Disk(Project, "StarDisc", "small.png"), Half(256));
        var mod = Export();
        string script = Text(mod, OwnItemPage.ScriptPath);
        Assert.Contains("icon: \"items/MoonDisc/page.png\"", script);
        Assert.Contains("icon: \"items/StarDisc/icon.png\"", script);
        var (rgba, width, height) = PngImage.Decode(mod.Files.Single(file => file.Path == "items/MoonDisc/page.png").Data);
        Assert.Equal((256, 256), (width, height));
        Assert.Equal([200, 10, 20, 255], rgba[(127 * 4)..(128 * 4)]);
        Assert.Equal(0, rgba[(128 * 4) + 3]);
        // The bag's own icon is the author's.
        Assert.Equal(Half(1024), mod.Files.Single(file => file.Path == "items/MoonDisc/icon.png").Data);
    }

    [Fact]
    public void AModThatCannotHaveThePageSaysSo()
    {
        Make("MoonDisc", Disc);
        Make("OldStone", Stone);
        void Without(ModBuild mod, string why)
        {
            Assert.Contains(why, Assert.Single(mod.Warnings, warning => warning.StartsWith("Your mod's own page of the + menu is left out", StringComparison.Ordinal)));
            Assert.DoesNotContain(mod.Files, file => file.Path == OwnItemPage.ScriptPath);
            // (a thing with no square, and no page to be on, would be nowhere)
            Assert.Contains($"name: \"Old Stone\", slot: {{ with: \"{Stone}\" }}", Text(mod, ModOverlay.ContentModule));
        }
        Without(Export(current: false), "too old for it");
        byte[] own = Encoding.UTF8.GetBytes("id = \"local/test\"\npermissions = []\noptionalPermissions = [\"ui.pausemenu\"]\n");
        Without(Export(manifest: new ModManifest(Own: own, OwnRead: new OwnManifest(own))), "ui.pausemenu in optionalPermissions");
        own = Encoding.UTF8.GetBytes("id = \"local/test\"\nentry = \"src/gone.ts\"\n");
        Without(Export(manifest: new ModManifest(Own: own, OwnRead: new OwnManifest(own), Entry: "src/gone.ts")), "names the entry src/gone.ts");
    }

    /// <summary>
    /// The page in Longshot's test game. That one lets Link hold two of the game's items and none of a mod's, so they are on the page
    /// here in place of a mod's own.
    /// </summary>
    [LongshotFact]
    public void LinkHoldsWhatIsChosenOnThePage()
    {
        PageItem[] items =
        [
            new("Item_DinFire", "Moon Disc", "It {comes} back.", "items/MoonDisc/icon.png", "Item_Boomerang", true),
            new("Item_NayruLove", "Star Disc", "", null, "Item_Boomerang", true),
            new("Item_Token_Gerudo", "Old Stone", "Heavy.", null, "Item_Token_Gerudo", false),
            new("Item_Hookshot", "Never Found", "", null, "Item_Hookshot", true),
        ];
        var files = new List<(string Path, byte[] Data)> { ("items/MoonDisc/icon.png", PngImage.Plain(10, 200, 10)) };
        var manifest = ModOverlay.AddScript(files, new ModManifest(), OwnItemPage.ScriptPath, OwnItemPage.Script("My adventure", items, ["Item_Bomb", "Item_DinFire"]), OwnItemPage.Permissions, []);
        string output = Run(files, manifest, """
            import { nativeItemSelected, selectNativeItem } from "longshot/items";
            const page = { id: "forge-items" };
            async function start(game) {
              game.enterMap("test-field");
              await game.frames(5);
            }
            export default {
              "the page has what Link has": { fake: true, run: async (game, assert) => {
                await start(game);
                const { menu, ui } = game;
                // It comes right after the game's Items, by the mod's name.
                const at = menu.pausePages.indexOf("items");
                assert.equal(menu.pausePages[at + 1].label, "My adventure");
                menu.openPause(page);
                await game.frames(5);
                assert.equal(ui.text(), "Nothing here yet.");
                assert.equal(menu.pauseFooter.length, 0);
                menu.closePause();
                game.setHeld("Item_NayruLove", 1);
                game.setHeld("Item_Token_Gerudo", 3);
                await game.frames(5);
                menu.openPause(page);
                await game.frames(5);
                assert.equal(ui.text(), "3 Star Disc");
                const squares = () => ui.nodes().filter((node) => node.kind === "Pressable").map((node) => node.props.label);
                assert.equal(squares().join(), "Star Disc,Old Stone");
                // What he only has is read, and there is no button for it.
                assert.equal(menu.pauseFooter.map((button) => button.label).join(), "Hold");
                assert.equal(ui.reachable().missed.length, 0);
                ui.nav("right");
                await game.frames(3);
                assert.equal(ui.text(), "3 Old Stone Heavy.");
                assert.equal(menu.pauseFooter.length, 0);
                menu.closePause();
                await game.frames(5);
                game.setHeld("Item_DinFire", 1);
                menu.openPause(page);
                await game.frames(5);
                assert.equal(ui.text(), "3 Moon Disc It {comes} back.");
              } },
              "Hold puts it in his hand once the menu is closed": { fake: true, run: async (game, assert) => {
                await start(game);
                const { menu, ui } = game;
                game.setHeld("Item_DinFire", 1);
                game.setHeld("Item_NayruLove", 1);
                await game.frames(120);
                menu.openPause(page);
                await game.frames(5);
                assert.equal(menu.pauseFooter[0].enabled, true);
                menu.pressFooterButton("x");
                await game.frames(5);
                assert.ok(ui.text().endsWith("In Link's hand"), ui.text());
                assert.equal(menu.pauseFooter[0].enabled, false);
                menu.closePause();
                await game.frames(30);
                assert.equal(nativeItemSelected("Item_DinFire"), true);
                // The page opens on it, and knows it from the game.
                await game.frames(120);
                menu.openPause(page);
                await game.frames(5);
                assert.ok(ui.text().endsWith("In Link's hand"), ui.text());
                menu.closePause();
                await game.frames(5);
                // (another way of choosing one)
                assert.equal(selectNativeItem("Item_NayruLove"), true);
                await game.frames(120);
                menu.openPause(page);
                await game.frames(5);
                assert.equal(ui.text(), "Star Disc In Link's hand");
              } },
              "what he chose later on another page counts": { fake: true, run: async (game, assert) => {
                await start(game);
                const { menu } = game;
                game.setHeld("Item_DinFire", 1);
                game.setHeld("Item_NayruLove", 1);
                await game.frames(120);
                menu.openPause(page);
                await game.frames(5);
                menu.pressFooterButton("x");
                await game.frames(5);
                menu.selectPage("items");
                await game.frames(120);
                menu.closePause();
                await game.frames(1);
                assert.equal(selectNativeItem("Item_NayruLove"), true);
                await game.frames(60);
                assert.equal(nativeItemSelected("Item_NayruLove"), true);
              } },
              "it gives up on one he lost meanwhile": { fake: true, run: async (game, assert) => {
                await start(game);
                const { menu } = game;
                game.setHeld("Item_DinFire", 1);
                await game.frames(120);
                menu.openPause(page);
                await game.frames(5);
                menu.pressFooterButton("x");
                await game.frames(5);
                game.setHeld("Item_DinFire", 0);
                menu.closePause();
                await game.frames(120);
                game.setHeld("Item_DinFire", 1);
                await game.frames(120);
                assert.equal(nativeItemSelected("Item_DinFire"), false);
              } },
            };
            """);
        Assert.Contains("4 passed, 0 failed", output);
    }

    /// <summary>A whole mod with an item of each kind on its page: Longshot takes the items as declared, and the page by their names.</summary>
    [LongshotFact]
    public void LongshotTakesAModWithThePage()
    {
        Make("MoonDisc", Disc);
        Make("Pebbles", Seeds);
        OwnItemPage.SetName(Project, "Odds and ends");
        var mod = Export();
        string output = Run(mod.Files, mod.Manifest, $$"""
            import { held } from "longshot/items";
            export default {
              "the mod's items are on its page": { fake: true, run: async (game, assert) => {
                // (the squares of the made-up game, which the test game has none of)
                game.romfs.add("{{OwnItemFacter.Squares}}", new Uint8Array([{{string.Join(",", _dump.Read(OwnItemFacter.Squares))}}]));
                game.enterMap("test-field");
                await game.frames(5);
                assert.equal(game.content?.error, null, JSON.stringify(game.content));
                game.menu.openPause({ id: "forge-items" });
                await game.frames(60);
                assert.equal(game.menu.activePage.label, "Odds and ends");
                assert.equal(game.ui.text(), "Nothing here yet.");
                assert.equal(held(":MoonDisc"), 0);
                game.setHeld(game.content.names.MoonDisc, 1);
                game.setHeld(game.content.names.Pebbles, 12);
                await game.frames(60);
                assert.equal(game.ui.text(), "12 Moon Disc");
                assert.equal(game.faults.length, 0);
              } },
              // A mod whose items could not be made, as here without that table, still has a page that works.
              "a page without its items is an empty one": { fake: true, run: async (game, assert) => {
                game.enterMap("test-field");
                await game.frames(5);
                assert.ok(game.content.error);
                game.menu.openPause({ id: "forge-items" });
                await game.frames(60);
                assert.equal(game.ui.text(), "Nothing here yet.");
                assert.equal(game.faults.length, 0);
              } },
            };
            """);
        Assert.Contains("2 passed, 0 failed", output);
    }

    /// <summary>What the scripts call an item of the mod's own: its files still name the one it is a copy of, and Longshot reads the name there.</summary>
    [LongshotFact]
    public void AnOwnItemGoesByItsOwnName()
    {
        Make("MoonDisc", Disc, values: (OwnItems.Name, "Moon Disc"));
        var mod = Export();
        mod.Manifest = ModOverlay.AddScript(mod.Files, mod.Manifest, "src/mine.ts", string.Join('\n',
        [
            "import log from \"longshot/log\";", "import { mapLoaded } from \"longshot/game\";", GameValues.NamesImport, .. GameValues.NamesCode(waits: true),
            $"mapLoaded.on((e) => withNames([[\"item\", e.map], [\"item\", \":MoonDisc\"], [\"item\", \"{Disc}\"]], () => log.info(`names: ${{nameOf(\"item\", e.map)}}, ${{nameOf(\"item\", \":MoonDisc\")}}, ${{nameOf(\"item\", \"{Disc}\")}}`)));", "",
        ]), ["content.read", "state.read"], []);
        string output = Run(mod.Files, mod.Manifest, $$"""
            export default {
              "each by its own name": { fake: true, run: async (game, assert) => {
                game.romfs.add("{{OwnItemFacter.Squares}}", new Uint8Array([{{string.Join(",", _dump.Read(OwnItemFacter.Squares))}}]));
                await game.start();
                assert.equal(game.content.error, null, JSON.stringify(game.content));
                const mine = game.content.names.MoonDisc;
                game.contentData({
                  language: "en-US", texts: { USen: { "ActorMsg/PouchContent.msbt": { {{Disc}}_Name: "Boomerang" } } },
                  items: { {{Disc}}: {}, [mine]: { alias: "{{Disc}}" } },
                });
                game.enterMap("test-field");
                await game.frames(5);
                // (the map is called as the item is, which gives the script its name)
                game.enterMap(mine);
                await game.frames(30);
                assert.equal(game.logs.map((line) => line.text).filter((line) => line.startsWith("names")).join(), "names: Moon Disc, Moon Disc, Boomerang");
              } },
            };
            """);
        Assert.Contains("1 passed, 0 failed", output);
    }

    string Run(IEnumerable<(string Path, byte[] Data)> files, ModManifest manifest, string test)
    {
        string mod = Path.Combine(_root.Path, "mod");
        foreach (var (path, data) in files.Append((LongshotManifest.Toml, LongshotManifest.New(LongshotManifest.Toml, Mod, "Test", manifest))).Append(("test/page.test.ts", Encoding.UTF8.GetBytes(test))))
        {
            string file = Path.Combine(mod, path);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllBytes(file, data);
        }
        var start = new ProcessStartInfo(LongshotFactAttribute.Program()) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (string argument in new[] { "mod", "test", mod }) start.ArgumentList.Add(argument);
        start.Environment["LONGSHOT_CACHE"] = Path.Combine(_root.Path, "cache");
        using var process = Process.Start(start)!;
        var errors = process.StandardError.ReadToEndAsync();
        string output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        Assert.True(process.ExitCode == 0, output + errors.Result);
        return output + errors.Result;
    }
}
