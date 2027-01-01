using System.Text;
using OcarinaForge.Import;
using Xunit;
using static OcarinaForge.Project.LongshotPackage;
using static OcarinaForge.Project.Tests.SyntheticItems;

namespace OcarinaForge.Project.Tests;

/// <summary>The script that keeps the game from explaining an item of the mod's as one of its own.</summary>
[Trait("Area", "Items")]
public sealed class OwnItemCardsTests : IDisposable
{
    const string Mod = "local/test";

    readonly TempFolder _root = new("forge-own-item-cards");
    readonly DumpFolder _dump;

    string Project => Path.Combine(_root.Path, "project");

    public OwnItemCardsTests()
    {
        string dump = SyntheticDump.Write(Path.Combine(_root.Path, "dump"));
        SyntheticActors.Write(dump);
        Write(dump);
        Directory.CreateDirectory(Project);
        _dump = DumpFolder.Open(dump);
    }

    public void Dispose() => _root.Dispose();

    ModBuild Export(ModManifest? manifest = null)
    {
        var mod = new ModBuild(_dump, Project, Mod, true, [], []) { Name = "my adventure", Manifest = manifest ?? new() };
        foreach (var part in ModParts.All([]).Where(part => part.GetType().Name == "OwnItemPart")) part.Add(mod);
        return mod;
    }

    [Fact]
    public void ACopyOfWhatTheGameExplainsHasTheScript()
    {
        OwnItems.Set(Project, "OldStone", OwnItems.From, Stone);
        // (the button has a value for it, and the game no card of that name)
        OwnItems.Set(Project, "Glow", OwnItems.From, Light);
        // (what Link does with it is the author's: the button has no value of the game's for it)
        OwnItems.Set(Project, "Whistle", OwnItems.From, Disc);
        OwnItems.Set(Project, "Whistle", OwnItemUse.Key, OwnItemUse.Yours);
        var without = Export();
        Assert.DoesNotContain(without.Files, file => file.Path == OwnItemCards.ScriptPath);
        Assert.Null(without.Manifest.Entry);

        OwnItems.Set(Project, "MoonDisc", OwnItems.From, Disc);
        OwnItems.Set(Project, "StarDisc", OwnItems.From, Disc);
        var mod = Export();
        string script = Encoding.UTF8.GetString(mod.Files.Single(file => file.Path == OwnItemCards.ScriptPath).Data);
        Assert.Contains($"const cards: Card[] = [\n  {{ name: \"Boomerang\", games: [\"{Disc}\"], ours: [\":MoonDisc\", \":StarDisc\"] }},\n];", script);
        Assert.Equal((OwnItemCards.ScriptPath, true), (mod.Manifest.Entry, OwnItemCards.Permissions.All(mod.Manifest.ForgePermissions!.Contains)));

        byte[] own = Encoding.UTF8.GetBytes("id = \"local/test\"\npermissions = []\noptionalPermissions = [\"storage\"]\n");
        mod = Export(new ModManifest(Own: own, OwnRead: new OwnManifest(own)));
        Assert.DoesNotContain(mod.Files, file => file.Path == OwnItemCards.ScriptPath);
        Assert.Contains("storage in optionalPermissions", Assert.Single(mod.Warnings, warning => warning.StartsWith("MoonDisc, StarDisc: the game explains them once", StringComparison.Ordinal)));
    }

    /// <summary>The script in Longshot's test game, with items of the game's in place of the mod's.</summary>
    [LongshotFact]
    public void TheCardWaitsForTheGamesOwn()
    {
        var files = new List<(string Path, byte[] Data)>();
        string script = OwnItemCards.Script([new("Boomerang", ["Item_Boomerang"], ["Item_Hookshot"]), new("Bomb", ["Item_Bomb"], [":Unmade"])]);
        var manifest = ModOverlay.AddScript(files, new ModManifest(), OwnItemCards.ScriptPath, script, OwnItemCards.Permissions, []);
        files.Add((LongshotManifest.Toml, LongshotManifest.New(LongshotManifest.Toml, Mod, "Test", manifest)));
        files.Add(("test/cards.test.ts", Encoding.UTF8.GetBytes("""
            const card = "ActionGuide_IsEnd.Boomerang";
            async function start(game, shown = 0) {
              game.setFlag(card, shown);
              game.setFlag("ActionGuide_IsEnd.Bomb", 0);
              game.enterMap("test-field");
              await game.frames(5);
            }
            export default {
              "it counts as shown until he has the game's own": { fake: true, run: async (game, assert) => {
                await start(game);
                // (before the mod's comes: out of a chest the game asks for the card while no script can write)
                assert.equal(game.flag(card), 1);
                game.setHeld("Item_Hookshot", 1);
                await game.frames(3);
                assert.equal(game.flag(card), 1);
                // The game's own comes: it is as it was, and stays as the game then has it.
                game.setHeld("Item_Boomerang", 1);
                await game.frames(3);
                assert.equal(game.flag(card), 0);
                game.setFlag(card, 1);
                game.setHeld("Item_Boomerang", 0);
                await game.frames(3);
                game.setHeld("Item_Boomerang", 1);
                await game.frames(3);
                assert.equal(game.flag(card), 1);
                // One whose items could not be made is left alone, and said once.
                assert.equal(game.flag("ActionGuide_IsEnd.Bomb"), 0);
                assert.equal(game.logs.filter((line) => line.text.includes(":Unmade")).length, 1);
                assert.equal(game.faults.length, 0);
              } },
              "a later session knows it from the save": { fake: true, run: async (game, assert) => {
                await start(game);
                game.saveGame(2);
                await game.frames(3);
                // (a save in which the game itself showed it)
                game.loadSlot(5);
                await game.frames(3);
                game.setHeld("Item_Boomerang", 1);
                await game.frames(3);
                assert.equal(game.flag(card), 1);
                game.setHeld("Item_Boomerang", 0);
                game.loadSlot(2);
                await game.frames(3);
                assert.equal(game.flag(card), 1);
                game.setHeld("Item_Boomerang", 1);
                await game.frames(3);
                assert.equal(game.flag(card), 0);
              } },
              "it is the game's while he has that": { fake: true, run: async (game, assert) => {
                game.setHeld("Item_Boomerang", 1);
                await start(game);
                assert.equal(game.flag(card), 0);
                game.setHeld("Item_Hookshot", 1);
                await game.frames(3);
                assert.equal(game.flag(card), 0);
              } },
              "one that was shown stays shown": { fake: true, run: async (game, assert) => {
                await start(game, 1);
                game.setHeld("Item_Hookshot", 1);
                await game.frames(3);
                game.setHeld("Item_Boomerang", 1);
                await game.frames(3);
                assert.equal(game.flag(card), 1);
              } },
            };
            """)));
        string folder = Path.Combine(_root.Path, "mod");
        foreach (var (path, data) in files)
        {
            string file = Path.Combine(folder, path);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllBytes(file, data);
        }
        FakeGame.Test(LongshotFactAttribute.Program(), folder, Path.Combine(_root.Path, "cache"));
    }
}
