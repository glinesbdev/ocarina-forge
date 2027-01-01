using OcarinaForge.Import;
using Xunit;
using static OcarinaForge.Project.Tests.SyntheticGear;

namespace OcarinaForge.Project.Tests;

/// <summary>The author's own swords and shields in blocks: where one can be named, what is said where it cannot be, and what its script does.</summary>
[Trait("Area", "Blocks")]
public sealed class GearBlocksTests : IDisposable
{
    readonly TempFolder _root = new("forge-gear-blocks");
    string Project => Path.Combine(_root.Path, "project");

    public GearBlocksTests()
    {
        string dump = SyntheticDump.Write(Path.Combine(_root.Path, "dump"));
        SyntheticActors.Write(dump);
        Write(dump);
        ManifestStore.SaveRequest(Project, new ProjectRequest { Dump = dump });
        OwnItems.Set(Project, "Leaf", OwnItems.From, Kokiri);
        OwnItems.Set(Project, "Oak", OwnItems.From, Biggoron);
        OwnItems.Set(Project, "Bark", OwnItems.From, Deku);
    }

    public void Dispose() => _root.Dispose();

    static BlockRow When(string kind, string arg, params BlockAction[] then) => Blocks.NewRow(kind, arg, null) with { Then = [.. then] };
    static BlockRow If(BlockRow row, string subject, string value, string op = "eq") => row with { And = [new(subject, "", op, value)] };
    static BlockAction Say(string text) => Blocks.Log(text);
    static BlockAction PutOn(string slot, string item, string op) => new("equip", slot, item, "", op);

    string Code(IReadOnlyList<BlockRow> rows, params DamageBlock[] rules)
    {
        var sync = Blocks.Save(Project, rows, rules);
        Assert.Empty(sync.Code.Problems.SelectMany(said => said));
        return File.ReadAllText(Blocks.GeneratedPath(Project)).ReplaceLineEndings("\n") + File.ReadAllText(Blocks.HelpersPath(Project));
    }

    string Only(BlockRow row) => Assert.Single(Blocks.Save(Project, [row]).Code.Problems[0]);

    [Fact]
    public void OneIsNamedWhereverTheGamesAre()
    {
        string code = Code(
        [
            If(When("hit", "", Say("x")), "hit:with", ":Leaf"), If(When("hit", "", Say("x")), "hit:with", "Item_DekuStick"), If(When("saved", "", Say("x")), "link:sword", ":Oak"),
            If(When("saved", "", Say("x")), "link:shield", ":Bark", "ne"), When("equipment", ":Bark", Say("{equipment:now:name}")), If(When("link-blocks", "", Say("x")), "hit:blocker", ":Bark"),
            If(When("blocks", "", Say("x")), "hit:source", ":Oak"), If(When("equipment", "", Say("x")), "equipment:was", ":Leaf"),
        ], Blocks.NewRule() with { Side = "dealt", With = ":Oak", Scale = "3" });
        Assert.Contains("(e.damageType === \"smallWeapon\" || e.damageType === \"largeWeapon\") && e.sourceKind === \"player\" && worn(\"Weapon\") === own(\"Leaf\")", code);
        // (a sword for both hands hits as a Deku Stick does)
        Assert.Contains("\"Weapon_Sword_Biggoron\", own(\"Oak\")].includes(worn(\"Weapon\"))", code);
        Assert.Contains("worn(\"Weapon\") === own(\"Oak\")", code);
        Assert.Contains("worn(\"Shield\") !== own(\"Bark\")", code);
        Assert.Contains("(e.item ?? \"none\") === own(\"Bark\")", code);
        Assert.Contains("e.sourceType === own(\"Oak\")", code);
        Assert.Contains("onlyWhile(() => worn(\"Weapon\") === own(\"Oak\")", code);
        Assert.Contains("damageType: \"largeWeapon\"", code);
        Assert.Contains("with Oak", Blocks.NameOf(Blocks.NewRule() with { With = ":Oak" }));
        // Each box offers what fits it.
        var gear = BlockProject.GearIn(Project);
        Assert.Equal([":Leaf", ":Oak"], Blocks.OwnGear("hit:with", gear).Select(item => item.Name));
        Assert.Equal([":Bark"], Blocks.OwnGear("link:shield", gear).Select(item => item.Name));
        Assert.Equal([":Bark", ":Leaf", ":Oak"], Blocks.OwnGear("equipment:now", gear).Select(item => item.Name));
        Assert.Empty(Blocks.OwnGear("link:tunic", gear));
    }

    [Fact]
    public void WhereOneCannotBeIsSaidInWords()
    {
        Assert.Contains("Leaf is a sword of yours, and this names a shield", Only(If(When("saved", "", Say("x")), "link:shield", ":Leaf")));
        Assert.Contains("Bark is a shield of yours, and this names a sword", Only(If(When("hit", "", Say("x")), "hit:with", ":Bark")));
        Assert.Contains("Bark is a shield of yours", Assert.Single(Blocks.Save(Project, [], [Blocks.NewRule() with { With = ":Bark", Scale = "2" }]).Code.Problems[0]));
        Assert.Contains("only swords, shields and tunics can be made", Only(If(When("saved", "", Say("x")), "link:mask", ":Leaf")));
        Assert.Contains("Leaf is a sword of yours, and this names a tunic", Only(If(When("saved", "", Say("x")), "link:tunic", ":Leaf")));
        Assert.Contains("only swords, shields and tunics can be made", Only(When("saved", "", PutOn("boots", ":Leaf", "give"))));
        // A sword is no actor, but where an enemy's block is said to be of one.
        Assert.Contains("this names an actor", Only(If(When("hit", "", Say("x")), "hit:source", ":Oak")));
        // Longshot puts on only the game's own.
        string wear = Only(When("saved", "", PutOn("sword", ":Leaf", "wear")));
        Assert.Contains("Leaf is your own, and a rule puts on only the game's own. Choose \"give\"", wear);
        var give = When("saved", "", PutOn("sword", ":Leaf", "give"));
        Assert.Contains("puts it on himself in the + menu", Assert.Single(Blocks.GearNotes(give)));
        Assert.Contains("give Link Leaf if he lacks it, to put on in the + menu", Blocks.Describe(give));
        string code = Code([give]);
        Assert.Contains("giveAndPutOn(\"weapon\", own(\"Leaf\"))", code);
        Assert.Contains("is a mod's own, which Link puts on himself in the + menu", code);
        // A project without one has no line of it.
        Assert.DoesNotContain("a mod's own", Blocks.Compile([When("saved", "", PutOn("sword", Kokiri, "give"))], [], BlockProject.None).Helpers);
    }

    [Fact]
    public void ANewNameIsSaidEverywhere()
    {
        Code([If(When("hit", "", Say("x")), "hit:with", ":Leaf"), If(When("saved", "", PutOn("sword", ":Leaf", "give")), "link:sword", ":Leaf"), When("equipment", ":Leaf", Say("x")),
            If(When("blocks", "", Say("x")), "hit:source", ":Leaf")], Blocks.NewRule() with { With = ":Leaf", Scale = "2" });
        Assert.True(Blocks.NamesOwn(Project, "Leaf"));
        Directory.Move(Path.GetDirectoryName(OwnItems.Disk(Project, "Leaf", "item.json"))!, Path.GetDirectoryName(OwnItems.Disk(Project, "Fern", "item.json"))!);
        Assert.NotNull(Blocks.RenameOwn(Project, "Leaf", "Fern"));
        string kept = File.ReadAllText(Blocks.Path(Project));
        Assert.DoesNotContain("Leaf", kept);
        Assert.Equal(6, kept.Split(":Fern").Length - 1);
    }

    [LongshotFact]
    public void TheyAreWornHitWithAndGivenInLongshotsFakeGame()
    {
        string leaf = OwnItems.GameName("local/test", OwnItems.Read(Project, "Leaf")), bark = OwnItems.GameName("local/test", OwnItems.Read(Project, "Bark"));
        Blocks.Save(Project,
        [
            If(When("hit", "", Say("with Leaf")), "hit:with", ":Leaf"), If(When("hit", "", Say("with the Kokiri Sword")), "hit:with", Kokiri), When("equipment", ":Bark", Say("puts on Bark")),
            If(When("link-blocks", "", Say("Bark takes it")), "hit:blocker", ":Bark"), When("flag", "Give", PutOn("sword", ":Leaf", "give")),
        ], [Blocks.NewRule() with { Side = "dealt", With = ":Leaf", Scale = "3" }]);
        var check = ScriptCheck.Run(LongshotFactAttribute.Program(), Project, "local/test");
        Assert.True(check.Ran && check.Ok, string.Join("; ", check.Problems.Select(item => $"{item.File}:{item.Line} {item.Text}")));
        FakeGame.Run(LongshotFactAttribute.Program(), Project, $$"""
            import * as items from "longshot/items";
            export default {
              "the mod's own are worn, hit with and given": { fake: true, run: async (game, assert) => {
                game.enterMap("test-field").setPlayer({ position: { x: 0, y: 0, z: 0 }, life: 12, maxLife: 12 });
                game.setFlag("Give", 0, { kind: "int" });
                game.setActor("e", { type: "Enemy_Dekubaba", file: "Enemy_Dekubaba", life: 100, maxLife: 100 });
                await game.frames(5);
                const said = async (what) => {
                  const from = game.logs.length;
                  await what();
                  await game.frames(200);
                  return game.logs.slice(from).map((l) => l.text).join("; ");
                };
                const hit = () => game.damage({ target: "e", hit: 1, sourceKind: "player", source: "Player", owner: "Player", damageType: "smallWeapon" }).hit;
                game.setEquipment("weapon", "{{Kokiri}}");
                await game.frames(3);
                let dealt = 0;
                assert.equal(await said(() => { dealt = hit(); }), "with the Kokiri Sword");
                assert.equal(dealt, 1);
                game.setEquipment("weapon", "{{leaf}}");
                await game.frames(3);
                assert.equal(await said(() => { dealt = hit(); }), "with Leaf");
                assert.equal(dealt, 3);
                assert.equal(await said(() => game.setEquipment("shield", "{{bark}}")), "puts on Bark");
                assert.equal(await said(() => game.guard({ target: "Player" })), "Bark takes it");
                assert.equal(await said(() => game.setFlag("Give", 1, { kind: "int" })), "{{leaf}} is a mod's own, which Link puts on himself in the + menu.");
                assert.equal(items.held("{{leaf}}"), 1);
              } },
            };
            """, $$"""
            import { item } from "longshot/content";
            item({ id: "Leaf", from: "{{Kokiri}}", name: "Leaf", slot: { with: "{{Kokiri}}" } });

            """);
    }
}
