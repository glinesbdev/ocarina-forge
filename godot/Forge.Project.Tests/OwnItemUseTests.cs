using System.Diagnostics;
using System.Text;
using System.Text.Json.Nodes;
using OcarinaForge.Import;
using Xunit;
using static OcarinaForge.Project.LongshotPackage;
using static OcarinaForge.Project.Tests.SyntheticItems;

namespace OcarinaForge.Project.Tests;

/// <summary>What happens when Link uses an item of the author's own: what is offered, what goes in the mod, and how it works in Longshot's test game.</summary>
[Trait("Area", "Items")]
public sealed class OwnItemUseTests : IDisposable
{
    const string Mod = "local/test", Pot = "Obj_Pot_Zz", Bomb = "Obj_Bomb_Zz", Rock = "Obj_Rock_Zz";

    readonly TempFolder _root = new("forge-own-item-use");
    readonly DumpFolder _dump;

    string Project => Path.Combine(_root.Path, "project");

    public OwnItemUseTests()
    {
        string dump = SyntheticDump.Write(Path.Combine(_root.Path, "dump"));
        SyntheticActors.Write(dump);
        Write(dump);
        // The seeds are a thing he can lift and set down, the pot one he can only throw, and the rock takes the Silver Gauntlets.
        Liftable(dump, Seeds, Seeds, "Stone", "None", "PutAndThrow");
        Liftable(dump, Pot, Pot, "Tsubo", "None", "ThrowOnly");
        Liftable(dump, Bomb, Pot, "Bomb", "Low", "PutAndThrow");
        Liftable(dump, Rock, Pot, "Stone", "Middle", "ThrowOnly");
        Directory.CreateDirectory(Project);
        _dump = DumpFolder.Open(dump);
    }

    public void Dispose() => _root.Dispose();

    /// <summary>Writes an actor like another of the dump's, with what the game says of a thing Link lifts.</summary>
    internal static void Liftable(string dump, string actor, string like, string type, string grade, string how)
    {
        string Pack(string name) => Path.Combine(dump, "romfs", "Pack", "Actor", name + ".pack.zs");
        var held = new SarcArchive(DumpFolder.Open(dump).Read($"Pack/Actor/{like}.pack.zs"));
        var files = held.Names.ToDictionary(name => name.Replace($"Actor/{like}.", $"Actor/{actor}."), name => held.Read(name));
        string param = $"Actor/{actor}.engine__actor__ActorParam.bgyml", lift = $"Component/LiftableParam/{actor}.game__component__LiftableParam.bgyml";
        var root = (Dictionary<string, object?>)Byml.Load(files[param])!;
        ((Dictionary<string, object?>)root["Components"]!)["LiftableRef"] = "?" + lift;
        files[param] = BymlWriter.Dump(root);
        files[lift] = BymlWriter.Dump(new Dictionary<string, object?>
        {
            ["LiftableType"] = new BymlU32(Murmur3.Hash32(type)), ["LiftGrade"] = new BymlU32(Murmur3.Hash32(grade)), ["PutThrowPossibility"] = new BymlU32(Murmur3.Hash32(how)),
        });
        File.WriteAllBytes(Pack(actor), ZstdFrames.Compress(SarcArchive.Pack(files)));
    }

    void Make(string id, string from, params (string Key, JsonNode? Value)[] values)
    {
        OwnItems.Set(Project, id, OwnItems.From, from);
        OwnItems.Set(Project, id, OwnItemEdits.BagKey, OwnItemEdits.OwnPage);
        foreach (var (key, value) in values) OwnItems.Set(Project, id, key, value);
    }

    ModBuild Export()
    {
        var mod = new ModBuild(_dump, Project, Mod, true, [], []) { Name = "my adventure", Manifest = new() };
        foreach (var part in ModParts.All([]).Where(part => part.GetType().Name == "OwnItemPart")) part.Add(mod);
        return mod;
    }

    static string Text(ModBuild mod, string path) => Encoding.UTF8.GetString(mod.Files.Single(file => file.Path == path).Data);

    [Fact]
    public async Task WhatLinkCanLiftIsFoundInTheGame()
    {
        Assert.Equal((LiftGrade.Low, "Bombs", true, true), LiftableThings.Of(_dump, Bomb) is { } bomb ? (bomb.Grade, bomb.Kind, bomb.CanSetDown, bomb.Fuse) : default);
        Assert.Equal((LiftGrade.Middle, false, false), LiftableThings.Of(_dump, Rock) is { } rock ? (rock.Grade, rock.CanSetDown, rock.Fuse) : default);
        Assert.Null(LiftableThings.Of(_dump, Disc));
        LiftableThings.List(_dump, out var ready);
        await ready;
        // (the bomb and the rock have no row in the actor table here, so no model either)
        Assert.Equal([Seeds, Pot], LiftableThings.List(_dump, out _)!.Select(thing => thing.Actor));
    }

    [Fact]
    public void ANewItemBeginsWithWhatFits()
    {
        Assert.Equal((OwnItemUse.Throws, ""), (OwnItemUse.For(_dump, Seeds), OwnItemUse.For(_dump, Disc)));
        Assert.Null(OwnItemUse.WhyNot(_dump, Seeds, OwnItemEdits.OwnPage));
        Assert.Contains("only has", OwnItemUse.WhyNot(_dump, Stone, OwnItemEdits.OwnPage));
        Assert.Contains($"in the square of {Seeds}", OwnItemUse.WhyNot(_dump, Seeds, ""));
    }

    [Fact]
    public void AnItemThatIsLeftAsItIsIsExportedAsBefore()
    {
        Make("Pebbles", Seeds);
        var mod = Export();
        Assert.DoesNotContain(mod.Files, file => file.Path == OwnItemUseScript.ScriptPath || file.Path.EndsWith(OwnItemEvents.Generated, StringComparison.Ordinal));
        Assert.DoesNotContain("FixedMaxNum", Text(mod, ModOverlay.ContentModule));
        Assert.DoesNotContain("quick", Text(mod, OwnItemPage.ScriptPath));
        Assert.Contains(mod.Warnings, warning => warning.Contains("When Link uses it", StringComparison.Ordinal));
    }

    [Fact]
    public void OneHeThrowsHasANumberOfItsOwn()
    {
        Make("Pebbles", Seeds, (OwnItemUse.Key, OwnItemUse.Throws), (OwnItemUse.MostKey, 12), (OwnItemUse.LiftKey, "low"));
        var mod = Export();
        string content = Text(mod, ModOverlay.ContentModule);
        Assert.Contains("FixedMaxNum: 12", content);
        Assert.Contains("MaxNumGameData: \"\"", content);
        Assert.Contains("SmallBagActor: \"\"", content);
        Assert.Contains($"\"LiftGrade\": {Murmur3.Hash32("Low")}", content);
        string script = Text(mod, OwnItemUseScript.ScriptPath);
        Assert.Contains("id: \"Pebbles\"", script);
        Assert.Contains("thing: \":Pebbles\"", script);
        Assert.Contains("grade: 1, back: true, fuse: false, uses: true", script);
        Assert.DoesNotContain(mod.Warnings, warning => warning.Contains("Choose what happens", StringComparison.Ordinal));
        // The page shows its number, and where to choose it.
        string page = Text(mod, OwnItemPage.ScriptPath);
        Assert.All(["use: false, quick: true }", "quick?: boolean };", "{count > 1 || item.quick ?", "shown.item.quick ? <Text"], text => Assert.Contains(text, page));
        Assert.Contains("\"items.registerUsable\"", string.Join(",", mod.Manifest.Requires!.Select(need => $"\"{need}\"")));
    }

    [Fact]
    public void WhatCannotBeIsSaid()
    {
        Make("Loud", Seeds, (OwnItemUse.Key, OwnItemUse.Throws), (OwnItemUse.TakesKey, Disc));
        Make("Gone", Seeds, (OwnItemUse.Key, OwnItemUse.Throws), (OwnItemUse.TakesKey, ":Nobody"));
        Make("Soft", Seeds, (OwnItemUse.Key, OwnItemUse.Ahead), (OwnItemUse.TakesKey, Pot));
        Make("Odd", Seeds, (OwnItemUse.Key, "sings"), (OwnItemUse.MostKey, 400));
        Make("Shared", Seeds, (OwnItemUse.Key, OwnItemUse.Yours), (OwnItemEdits.BagKey, null));
        var said = Export().Warnings;
        Assert.Contains($"Loud: nothing happens when Link uses it: Link cannot lift {Disc}.", said);
        Assert.Contains("Gone: nothing happens when Link uses it: your project has no Nobody.", said);
        Assert.Contains(said, warning => warning.StartsWith("Soft: nothing happens when Link uses it: Obj_Pot_Zz is no bomb", StringComparison.Ordinal));
        Assert.Contains(said, warning => warning.StartsWith($"Shared: nothing happens when Link uses it: it is in the square of {Seeds}", StringComparison.Ordinal));
        Assert.Contains("items/Odd/item.json: \"whenUsed\" is nothing Forge knows, so it is left out.", said);
        Assert.Contains("items/Odd/item.json: \"mostCarried\" is no whole number from 1 to 99, so it is left out.", said);
    }

    [Fact]
    public void ThePickupThatGivesItSaysTheNumberToo()
    {
        Make("Pebbles", Seeds, (OwnItemUse.Key, OwnItemUse.Throws), (OwnItemUse.MostKey, 12));
        Make("Handful", Seeds, (OwnItemUse.Key, OwnItemUse.Throws), (OwnItemUse.MostKey, 12), (OwnItemUse.AtOnceKey, 5));
        var drops = new OwnItemDrops(_dump, Project, Mod, OwnItemExport.Usable(_dump, Project, null), []);
        drops.Lying[1] = "Pebbles";
        drops.Lying[2] = "Handful";
        var used = GroundPickups.Replace(_dump, Mod, new Dictionary<string, List<PlacementAddition>>(), new Dictionary<string, BankChanges>(), true, "", [], own: drops);
        Assert.Equal(2, used.Count);
        Assert.All(used, pickup => Assert.True(pickup.Again));
        string module = GroundPickups.Module(used);
        string one = module.Split("item({").Single(text => text.Contains("Pebbles", StringComparison.Ordinal)), five = module.Split("item({").Single(text => text.Contains("Handful", StringComparison.Ordinal));
        Assert.Contains("FixedMaxNum: 12", one);
        Assert.Contains("BundleActorNum: 5", five);
        Assert.Contains("IsBundle: true", five);
        Assert.Contains("name: \"Handful\"", five);
        Assert.DoesNotContain("FixedMaxNum", five);
    }

    [Theory]
    [InlineData("res://items/Pebbles/Pebbles.tscn", "Pebbles")]
    [InlineData("res://items/Pebbles/other.tscn", null)]
    [InlineData("res://actors/Pebbles/Pebbles.tscn", null)]
    public void TheSceneOfOneOnTheGroundNamesItsItem(string scene, string? id) => Assert.Equal(id, OwnItemGround.IdOf(scene));

    [Fact]
    public void TheAuthorsScriptsHearOfIt()
    {
        Assert.False(OwnItemEvents.Refresh(Project));
        Make("Whistle", Disc, (OwnItemUse.Key, OwnItemUse.Yours));
        string file = Path.Combine(ModScripts.Path(Project), OwnItemEvents.Generated);
        Assert.True(OwnItemEvents.Refresh(Project));
        Assert.False(OwnItemEvents.Refresh(Project));
        Assert.Contains("  Whistle: item(\"Whistle\"),\n", File.ReadAllText(file));
        OwnItems.Set(Project, "Whistle", OwnItemUse.Key, null);
        Assert.True(OwnItemEvents.Refresh(Project));
        Assert.DoesNotContain("Whistle: item", File.ReadAllText(file));
        // One changed by hand stays.
        File.AppendAllText(file, "// mine\n");
        OwnItems.Set(Project, "Whistle", OwnItemUse.Key, OwnItemUse.Yours);
        Assert.False(OwnItemEvents.Refresh(Project));
        Assert.Contains(Export().Warnings, warning => warning.StartsWith("mod/src/items.generated.ts was changed by hand", StringComparison.Ordinal));
    }

    [Fact]
    public void AnActorThatIsTakenOutKeepsItsItemUnderANewName()
    {
        Make("Horn", Seeds, (OwnItemUse.Key, OwnItemUse.Throws), (OwnItemUse.TakesKey, ":Fowl"));
        Make("Pebbles", Seeds, (OwnItemUse.Key, OwnItemUse.Throws));
        Assert.Equal(["Horn"], OwnItemUse.Follow(Project, "Fowl", "Bird"));
        Assert.Equal(":Bird", OwnItemUse.Read(Project, "Horn").Takes);
        Assert.Contains("items/Horn/item.json", OwnItemUsers.Of(Project, "Bird"));
    }

    [Fact]
    public void AMapWhereOneLiesIsFound()
    {
        Make("Pebbles", Seeds);
        Directory.CreateDirectory(Path.Combine(Project, "maps"));
        File.WriteAllText(Path.Combine(Project, "maps", "Field.tscn"), "[gd_scene format=3]\n\n[ext_resource type=\"PackedScene\" path=\"res://items/Pebbles/Pebbles.tscn\" id=\"1\"]\n");
        Assert.Equal(["maps/Field.tscn"], OwnItemUsers.Of(Project, "Pebbles", lying: true));
        Assert.Empty(OwnItemUsers.Of(Project, "Pebbles"));
    }

    /// <summary>The whole of it in Longshot's test game, which does what Link does where the test says so: it moves no thing by itself.</summary>
    [LongshotFact]
    public void LinkTakesOutWhatTheAuthorChose()
    {
        Make("Pebbles", Seeds, (OwnItemUse.Key, OwnItemUse.Throws), (OwnItemUse.MostKey, 12));
        Make("Boulder", Seeds, (OwnItemUse.Key, OwnItemUse.Throws), (OwnItemUse.TakesKey, Rock));
        Make("Cracker", Seeds, (OwnItemUse.Key, OwnItemUse.Ahead), (OwnItemUse.TakesKey, Bomb));
        Make("Whistle", Disc, (OwnItemUse.Key, OwnItemUse.Yours), (OwnItemUse.UsesUpKey, false));
        var mod = Export();
        // (the test game lets Link hold two of the game's items, which are none of the made-up dump's)
        var used = OwnItemUseScript.Items(_dump, Project, OwnItemExport.Usable(_dump, Project, null), []);
        Assert.Equal(["Boulder", "Cracker", "Pebbles", "Whistle"], used.Select(item => item.Id));
        int at = mod.Files.FindIndex(file => file.Path == OwnItemUseScript.ScriptPath);
        mod.Files[at] = (OwnItemUseScript.ScriptPath, Encoding.UTF8.GetBytes(OwnItemUseScript.Script(used, ["Item_DinFire", "Item_NayruLove"])));
        mod.Manifest = ModOverlay.AddScript(mod.Files, mod.Manifest, "src/mine.ts", """
            import log from "longshot/log";
            import { items } from "./items.generated.ts";
            let heard = 0;
            items.Whistle.used.on((e) => { heard++; log.info(`whistle ${heard} ${e.item} ${e.yaw}`); });
            """, [], []);
        string output = Run(mod.Files, mod.Manifest, $$"""
            import { held } from "longshot/items";
            const table = new Uint8Array([{{string.Join(",", _dump.Read(OwnItemFacter.Squares))}}]);
            const texts = (game) => game.logs.map((line) => line.text).join("\n");
            const name = (game, id) => game.content.names[id];
            const link = (game, spot = {}) => game.enterMap("KokiriForest_Child", { age: "child" }).setPlayer({ position: { x: 0, y: 10, z: 0 }, life: 12, ...spot });
            async function start(game, natives = ["Item_NayruLove"]) {
              game.romfs.add("{{OwnItemFacter.Squares}}", table);
              await game.start();
              if (game.content.error) throw new Error(game.content.error);
              link(game);
              for (const item of natives) game.setHeld(item, 1);
              await game.frames(60);
            }
            async function press(game, button) {
              game.input.setPad({ buttons: { [button]: true } });
              await game.frames(4);
              game.input.setPad({ buttons: { [button]: false } });
              await game.frames(4);
            }
            async function use(game, id) {
              game.selectUsable(`:${id}`);
              await game.frames(5);
              const before = game.spawned.live.length;
              await press(game, "zr");
              for (let i = 0; i < 120 && game.spawned.live.length === before; i++) await game.frames(1);
              // (on the ground, as the game has it)
              if (game.spawned.live.length > before) game.setActor(last(game), { lift: "free", shootable: true, body: true });
              await game.frames(2);
            }
            const last = (game) => game.spawned.live.at(-1)?.testKey;
            export default {
              "he takes it out, lifts it, and it puts itself away": { fake: true, run: async (game, assert) => {
                await start(game);
                game.setHeld(name(game, "Pebbles"), 3);
                await use(game, "Pebbles");
                assert.equal(game.spawned.live.length, 1, texts(game));
                assert.equal(held(":Pebbles"), 2);
                const key = last(game);
                await game.frames(30);
                assert.ok(game.input.presses.length > 0, "A is pressed");
                assert.equal(game.usableDisplay(":Pebbles").selected, true);
                game.setActor(key, { lift: "carried" });
                await game.frames(60);
                assert.equal(game.usableDisplay(":Pebbles").selected, false, texts(game));
                game.setActor(key, { lift: "thrown", thrownVelocity: { x: 0, y: 4, z: 8 } });
                await game.frames(30);
                assert.equal(held(":Pebbles"), 2, "one is used");
                await use(game, "Pebbles");
                assert.equal(held(":Pebbles"), 1, texts(game));
                assert.equal(game.faults.length, 0);
              } },
              "one he does not lift is taken away and goes back in the bag": { fake: true, run: async (game, assert) => {
                await start(game);
                game.setHeld(name(game, "Pebbles"), 3);
                await use(game, "Pebbles");
                await game.frames(400);
                assert.equal(game.spawned.live.length, 0, texts(game));
                assert.equal(held(":Pebbles"), 3, texts(game));
                assert.ok(texts(game).includes("Link could not lift Pebbles here."), texts(game));
              } },
              "B puts it back": { fake: true, run: async (game, assert) => {
                await start(game);
                game.setHeld(name(game, "Pebbles"), 3);
                await use(game, "Pebbles");
                const key = last(game);
                game.setActor(key, { lift: "carried" });
                await game.frames(60);
                await press(game, "b");
                game.setActor(key, { lift: "putDown" });
                await game.frames(5);
                game.setActor(key, { lift: "free" });
                await game.frames(60);
                assert.equal(game.spawned.live.length, 0, texts(game));
                assert.equal(held(":Pebbles"), 3, texts(game));
              } },
              "one he sets down himself stays, and is used": { fake: true, run: async (game, assert) => {
                await start(game);
                game.setHeld(name(game, "Pebbles"), 3);
                await use(game, "Pebbles");
                const key = last(game);
                game.setActor(key, { lift: "carried" });
                await game.frames(60);
                game.setActor(key, { lift: "putDown" });
                await game.frames(5);
                game.setActor(key, { lift: "free" });
                await game.frames(200);
                assert.equal(game.spawned.live.length, 1, texts(game));
                assert.equal(held(":Pebbles"), 2, texts(game));
              } },
              "another map with it in his hands gives it back": { fake: true, run: async (game, assert) => {
                await start(game);
                game.setHeld(name(game, "Pebbles"), 3);
                await use(game, "Pebbles");
                const key = last(game);
                game.setActor(key, { lift: "carried" });
                await game.frames(60);
                game.removeActor(key);
                game.enterMap("test-field").setPlayer({ position: { x: 0, y: 0, z: 0 }, life: 12 });
                await game.frames(200);
                assert.equal(held(":Pebbles"), 3, texts(game));
              } },
              "with none left, or nothing to put it away for, he is told": { fake: true, run: async (game, assert) => {
                await start(game, []);
                game.setHeld(name(game, "Pebbles"), 1);
                await use(game, "Pebbles");
                assert.ok(texts(game).includes("Link needs another item to put Pebbles away for."), texts(game));
                game.setHeld("Item_DinFire", 1);
                game.setHeld(name(game, "Pebbles"), 0);
                await game.frames(60);
                await use(game, "Pebbles");
                assert.equal(game.spawned.live.length, 0);
                assert.ok(texts(game).includes("No Pebbles left."), texts(game));
              } },
              "a thing of the game's asks for the gauntlets it needs": { fake: true, run: async (game, assert) => {
                await start(game);
                game.setHeld(name(game, "Boulder"), 2);
                game.setHeld("Item_Gauntlet_Goron", 1);
                await use(game, "Boulder");
                assert.ok(texts(game).includes("Boulder: too heavy for Link."), texts(game));
                game.setHeld("Item_Gauntlet_Gold", 1);
                await use(game, "Boulder");
                assert.equal(game.spawned.live.at(-1)?.type, "{{Rock}}", texts(game));
              } },
              "nothing is taken out before someone who would answer, or in a menu": { fake: true, run: async (game, assert) => {
                await start(game);
                game.setHeld(name(game, "Pebbles"), 3);
                game.setActor("saria", { file: "Npc_Saria", position: { x: 0, y: 10, z: 1 } });
                await use(game, "Pebbles");
                assert.equal(game.spawned.live.length, 0, texts(game));
                assert.ok(texts(game).includes("Not here: something else is too close."), texts(game));
                game.removeActor("saria");
                game.menu.openPause({ id: "forge-items" });
                await use(game, "Pebbles");
                assert.equal(game.spawned.live.length, 0, texts(game));
              } },
              "what flies round Link, stands behind him or only has such a name does not keep him from it": { fake: true, run: async (game, assert) => {
                await start(game);
                game.setHeld(name(game, "Pebbles"), 5);
                const near = { x: 0.3, y: 10.8, z: 0.4 };
                for (const [key, file] of [["navi", "Npc_Navi"], ["starter", "Npc_EventStarter"], ["hat", "Npc_Equipment_001"], ["fairy", "Npc_Fairy"], ["frame", "Land_SpiritTemple_DoorFrame_A_01"], ["hinge", "Obj_Door_Hinge_A_01"]])
                  game.setActor(key, { file, position: near });
                game.setActor("behind", { file: "Npc_Saria", position: { x: 0, y: 10, z: -1.2 } });
                game.setActor("pot", { file: "Obj_Pot_A_01", position: near });
                game.setAttention("pot", 0);
                await use(game, "Pebbles");
                assert.equal(game.spawned.live.length, 1, texts(game));
                game.setActor(last(game), { lift: "carried" });
                await game.frames(60);
                game.setActor(last(game), { lift: "thrown", thrownVelocity: { x: 0, y: 4, z: 8 } });
                await game.frames(30);
                game.setAttention("pot", 4);
                await use(game, "Pebbles");
                assert.equal(held(":Pebbles"), 3, texts(game));
                assert.ok(!texts(game).includes("too close"), texts(game));
              } },
              "the log names who would answer": { fake: true, run: async (game, assert) => {
                await start(game);
                game.setHeld(name(game, "Pebbles"), 3);
                game.setActor("door", { file: "Obj_Kokiri_Door_A_01", position: { x: 0, y: 10, z: 1 } });
                await use(game, "Pebbles");
                assert.ok(texts(game).includes("items: A is for Obj_Kokiri_Door_A_01 (by its name, 1.0 m)"), texts(game));
                game.removeActor("door");
                game.setActor("cow", { file: "Animal_Cow", position: { x: 0, y: 10, z: 2 } });
                game.setAttention("cow", 1);
                await use(game, "Pebbles");
                assert.ok(texts(game).includes("items: A is for Animal_Cow (Navi's kind 1, 2.0 m)"), texts(game));
                assert.equal(game.spawned.live.length, 0, texts(game));
              } },
              "a load with one out gives it back": { fake: true, run: async (game, assert) => {
                await start(game);
                game.setHeld(name(game, "Pebbles"), 3);
                await use(game, "Pebbles");
                game.setActor(last(game), { lift: "carried" });
                await game.frames(30);
                game.saveGame(0);
                await game.frames(5);
                game.fresh();
                await game.frames(5);
                game.loadSlot(0);
                game.setHeld(name(game, "Pebbles"), 2);
                game.setHeld("Item_NayruLove", 1);
                link(game);
                await game.frames(200);
                assert.equal(held(":Pebbles"), 3, texts(game));
                await game.frames(200);
                assert.equal(held(":Pebbles"), 3, "only once");
              } },
              "one thrown ahead is lit at once, and stays chosen": { fake: true, run: async (game, assert) => {
                await start(game);
                game.setHeld(name(game, "Cracker"), 2);
                game.setHeld("Item_Gauntlet_Goron", 1);
                await use(game, "Cracker");
                assert.equal(game.spawned.live.length, 1, texts(game));
                assert.equal(held(":Cracker"), 1);
                assert.equal(game.usableDisplay(":Cracker").selected, true);
                await use(game, "Cracker");
                assert.equal(held(":Cracker"), 0);
              } },
              "a script hears of the one that does something of its own": { fake: true, run: async (game, assert) => {
                await start(game);
                game.setHeld(name(game, "Whistle"), 1);
                await use(game, "Whistle");
                await use(game, "Whistle");
                assert.ok(texts(game).includes("whistle 2 :Whistle 0"), texts(game));
                assert.equal(held(":Whistle"), 1);
              } },
            };
            """);
        Assert.Contains("13 passed, 0 failed", output);
    }

    /// <summary>Rules of the Blocks tab: what they do when one is used, and what they give and take is at once in the bag and on the square.</summary>
    [LongshotFact]
    public void RulesHearOfAUseAndChangeTheNumber()
    {
        Make("Charm", Disc, (OwnItemUse.Key, OwnItemUse.Yours), (OwnItemUse.MostKey, 12));
        Make("Whistle", Disc, (OwnItemUse.Key, OwnItemUse.Yours), (OwnItemUse.UsesUpKey, false));
        BlockRow When(string kind, string arg, string? eq, params BlockAction[] then) =>
            Blocks.NewRow(kind, arg, null) with { If = eq is null ? new("any", "0") : new("eq", eq), Then = [.. then] };
        Blocks.Save(Project,
        [
            When("item-used", ":Charm", null, Blocks.Log("used {item:name} {item:file} {item:Charm:count}/{item:Charm:total}")),
            When("item-used", "", null, Blocks.Log("any {item:file}")),
            When("item-used", ":Whistle, :Charm", null, Blocks.Log("one of two")),
            When("flag", "Go", "1", new BlockAction("give-item", Name: ":Charm", Number: "2")),
            When("flag", "Go", "2", new BlockAction("take-item", Name: ":Charm", Number: "1")),
            When("flag", "Go", "4", new BlockAction("give-item", Name: ":Charm", Number: "2"), new BlockAction("give-item", Name: ":Charm", Number: "2")),
            When("flag", "Go", "5", new BlockAction("take-item", Name: ":Charm", Number: "5")),
            When("flag", "Go", "5", new BlockAction("give-item", Name: ":Charm", Number: "5")),
            When("flag", "Go", "3", Blocks.Log("few")) with { And = [new("item:count", ":Charm", "lt", "4")] },
            When("flag", "Go", "3", Blocks.Log("many")) with { And = [new("item:count", ":Charm", "ge", "4")] },
        ]);
        Assert.Empty(Blocks.Save(Project, Blocks.Read(Project).Rows).Code.Problems.SelectMany(said => said));
        Assert.Contains("write {item:Charm:count}", Assert.Single(Blocks.ProblemsOf(When("saved", "", null, Blocks.Log("{item::Charm:count} left")))));
        // The game counts a take a frame later (the fake game at once): what a rule took makes room in the same frame.
        Assert.Contains("took[0] === (player.state()?.frame ?? 0) ? took[1] : items.held(item) ?? 0", File.ReadAllText(System.IO.Path.Combine(ModScripts.Path(Project), Blocks.GeneratedHelpers)));
        var mod = Export();
        ModScripts.AddNeeded(Project);
        foreach (string file in Directory.EnumerateFiles(ModScripts.Path(Project)).Where(file => System.IO.Path.GetFileName(file) != ModScripts.Entry && System.IO.Path.GetFileName(file) != OwnItemEvents.Generated))
            mod.Files.Add(($"src/{System.IO.Path.GetFileName(file)}", File.ReadAllBytes(file)));
        mod.Manifest = ModOverlay.AddScript(mod.Files, mod.Manifest, "src/mine.ts", $"import \"./{Blocks.Generated}\";\n", ModScripts.Permissions(Project), []);
        string output = Run(mod.Files, mod.Manifest, $$"""
            import { held } from "longshot/items";
            const table = new Uint8Array([{{string.Join(",", _dump.Read(OwnItemFacter.Squares))}}]);
            const told = (game, from = 0) => game.logs.slice(from).map((line) => line.text).filter((text) => /^(used|any|one of|few|many|\d+ of)/.test(text)).join("; ");
            async function start(game) {
              game.romfs.add("{{OwnItemFacter.Squares}}", table);
              game.setFlag("Go", 0, { kind: "int" });
              await game.start();
              if (game.content.error) throw new Error(game.content.error);
              game.enterMap("KokiriForest_Child", { age: "child" }).setPlayer({ position: { x: 0, y: 10, z: 0 }, life: 12 });
              game.setHeld("Item_NayruLove", 1);
              await game.frames(60);
            }
            async function use(game, id) {
              game.selectUsable(`:${id}`);
              await game.frames(5);
              game.input.setPad({ buttons: { zr: true } });
              await game.frames(4);
              game.input.setPad({ buttons: { zr: false } });
              await game.frames(90);
            }
            const go = async (game, value) => { game.setFlag("Go", value); await game.frames(6); };
            export default {
              "used": { fake: true, run: async (game, assert) => {
                await start(game);
                game.setHeld(game.content.names.Charm, 3);
                game.setHeld(game.content.names.Whistle, 1);
                await use(game, "Charm");
                // (a name in the game's words is read first, so that line comes last)
                assert.match(told(game), /^any \S+_Charm; one of two; used \S+ \S+_Charm 2\/12$/);
                const from = game.logs.length;
                await use(game, "Whistle");
                assert.match(told(game, from), /^any \S+_Whistle; one of two$/);
                assert.equal(game.faults.length, 0);
              } },
              "the number": { fake: true, run: async (game, assert) => {
                await start(game);
                game.setHeld(game.content.names.Charm, 3);
                await game.frames(3);
                assert.equal(game.usableDisplay(":Charm").count, 3);
                await go(game, 3);
                assert.equal(told(game), "few");
                await go(game, 1);
                assert.deepEqual([held(":Charm"), game.usableDisplay(":Charm").count], [5, 5]);
                await go(game, 3);
                assert.equal(told(game), "few; many");
                await go(game, 2);
                assert.deepEqual([held(":Charm"), game.usableDisplay(":Charm").count], [4, 4]);
              } },
              "no more than he can carry": { fake: true, run: async (game, assert) => {
                await start(game);
                game.setHeld(game.content.names.Charm, 9);
                await game.frames(3);
                await go(game, 4);
                await game.frames(60);
                assert.equal(held(":Charm"), 12);
                assert.match(told(game), /^1 of \S+_Charm not given: Link can carry 12\.$/);
                await go(game, 1);
                await game.frames(60);
                assert.equal(held(":Charm"), 12);
                // What came is no longer counted as on its way.
                game.setHeld(game.content.names.Charm, 10);
                await game.frames(3);
                await go(game, 4);
                await game.frames(60);
                assert.equal(held(":Charm"), 12);
                // Five taken make room for five, in the same frame.
                await go(game, 5);
                await game.frames(60);
                assert.equal(held(":Charm"), 12, told(game));
                assert.equal(game.faults.length, 0);
              } },
            };
            """);
        Assert.Contains("3 passed, 0 failed", output);
    }

    string Run(IEnumerable<(string Path, byte[] Data)> files, ModManifest manifest, string test)
    {
        string mod = Path.Combine(_root.Path, "mod");
        foreach (var (path, data) in files.Append((LongshotManifest.Toml, LongshotManifest.New(LongshotManifest.Toml, Mod, "Test", manifest))).Append(("test/use.test.ts", Encoding.UTF8.GetBytes(test))))
        {
            string file = Path.Combine(mod, path);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllBytes(file, data);
        }
        string output = "";
        foreach (string check in new[] { "check", "test" })
        {
            var start = new ProcessStartInfo(LongshotFactAttribute.Program()) { RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true, UseShellExecute = false };
            foreach (string argument in new[] { "mod", check, mod }) start.ArgumentList.Add(argument);
            start.Environment["LONGSHOT_CACHE"] = Path.Combine(_root.Path, "cache");
            using var process = Process.Start(start)!;
            process.StandardInput.Close();
            var errors = process.StandardError.ReadToEndAsync();
            output += process.StandardOutput.ReadToEnd();
            process.WaitForExit();
            Assert.True(process.ExitCode == 0, output + errors.Result);
            output += errors.Result;
        }
        return output;
    }
}
