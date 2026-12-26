using System.Text;
using OcarinaForge.Import;
using Xunit;
using static OcarinaForge.Project.LongshotPackage;

namespace OcarinaForge.Project.Tests;

[Trait("Area", "Items")]
public sealed class GroundPickupsTests : IDisposable
{
    const string ModId = "local/test-mod";
    const string Bank = "Banc/Test/Test_Child_Dynamic.bcett.byml";

    readonly string _root = Path.Combine(Path.GetTempPath(), "forge-pickups-" + Guid.NewGuid().ToString("N"));
    readonly DumpFolder _dump;

    public GroundPickupsTests()
    {
        string dump = SyntheticDump.Write(Path.Combine(_root, "dump"));
        // As the game has them: an item's name is in no actor's pack (the bow's is Weapon_Range_Bow's), its table in
        // its own pack, or in the pack of the actor it is named for (the hookshot's here).
        Actor(dump, "Obj_Arrow_Fire", name: "Item_Arrow_Fire", table: "Item_Arrow_Fire", holds: [Table("Item_Arrow_Fire")]);
        Actor(dump, "Item_Range_Bow", name: "Weapon_Range_Bow", table: "Item_Range_Bow", animation: "Item_Range_Bow",
            holds: [Table("Item_Range_Bow"), Animation("Item_Range_Bow")]);
        Actor(dump, "Weapon_Range_Bow", name: "Weapon_Range_Bow");
        Actor(dump, "Item_Hookshot", name: "Item_Hookshot", table: "Weapon_Hookshot");
        Actor(dump, "Weapon_Hookshot", table: "Weapon_Hookshot", holds: [Table("Weapon_Hookshot")]);
        Actor(dump, "Item_Dungeon_Map", name: "Item_Dungeon_Map");
        Actor(dump, "Item_Dungeon_SmallKey");
        Actor(dump, "Obj_Dungeon_SmallKey");
        Actor(dump, "TBox_Rupee_Red");
        Actor(dump, "Obj_Rupee_Red");
        Write(dump, Bank, BymlWriter.Dump(new Dictionary<string, object?>
        {
            ["Actors"] = new List<object?>
            {
                Placed("Enemy_Octorok", 0x21),
                Placed("Obj_TBox_Small", 0x22),
                Placed("Obj_Pot_A_01", 0x23),
            },
        }));
        // The actor table: a chest's bow is the pouch's Weapon_Range_Bow.
        Write(dump, "RSDB/ActorInfo.Product.111.rstbl.byml", BymlWriter.Dump(new List<object?>
        {
            new Dictionary<string, object?> { ["__RowId"] = "Item_Range_Bow", ["ActorName"] = "Weapon_Range_Bow" },
            new Dictionary<string, object?> { ["__RowId"] = "Item_Dungeon_Map", ["ActorName"] = "Item_Dungeon_Map" },
        }));
        // The pouch's table: the bow's row, and the fire arrow pickup's with its own keys.
        Write(dump, "RSDB/PouchActorInfo.Product.111.rstbl.byml", BymlWriter.Dump(new List<object?>
        {
            new Dictionary<string, object?>
            {
                ["__RowId"] = "Obj_Arrow_Fire", ["ExpansionAvility"] = "MPMaxUP", ["MPMax"] = 24,
                ["PouchTabCategory"] = "Item", ["WeaponType"] = "Bow",
            },
            new Dictionary<string, object?>
            {
                ["__RowId"] = "Weapon_Range_Bow", ["PouchTabCategory"] = "Equipment", ["WeaponType"] = "Bow",
            },
        }));
        _dump = DumpFolder.Open(dump);
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    static Dictionary<string, object?> Placed(string gyaml, ulong hash) => new()
    {
        ["Gyaml"] = gyaml,
        ["Hash"] = new BymlU64(hash),
        ["Translate"] = new List<object?> { 0f, 0f, 0f },
    };

    static string Table(string gyaml) => $"GameParameter/GameParameterTable/{gyaml}.engine__actor__GameParameterTable.bgyml";
    static string Animation(string gyaml) => $"Component/AnimationParam/{gyaml}.engine__component__AnimationParam.bgyml";
    static string Name(string gyaml) => $"ActorSystem/ActorName/{gyaml}.engine__actor__ActorName.bgyml";

    // An actor's pack: its ActorParam, naming its name and table files, and the files it holds.
    static void Actor(string dump, string gyaml, string? name = null, string? table = null, string? animation = null,
        string[]? holds = null)
    {
        var components = new Dictionary<string, object?>
        {
            ["ModelInfoRef"] = $"?Component/ModelInfo/{gyaml}.engine__component__ModelInfo.bgyml",
        };
        if (name is not null) components[GroundPickups.NameRef] = "?" + Name(name);
        if (table is not null) components[GroundPickups.TableRef] = "?" + Table(table);
        if (animation is not null) components[GroundPickups.AnimationRef] = "?" + Animation(animation);
        var files = new Dictionary<string, byte[]>
        {
            [$"Actor/{gyaml}.engine__actor__ActorParam.bgyml"] = BymlWriter.Dump(new Dictionary<string, object?>
            {
                ["Components"] = components,
            }),
        };
        foreach (string file in holds ?? []) files[file] = BymlWriter.Dump(new Dictionary<string, object?>());
        Write(dump, $"Pack/Actor/{gyaml}.pack", SarcArchive.Pack(files));
    }

    static void Write(string dump, string path, byte[] data)
    {
        string file = Path.Combine(dump, "romfs", path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllBytes(file, data);
    }

    [Fact]
    public void NamesACopyAsLongshotDoes()
    {
        // Longshot's word: "M" and the FNV-1a 32 of the mod's id, as 8 lower-case hex digits.
        Assert.Equal("M811c9dc5", GroundPickups.Word(""));
        // As Longshot nightly-1542's mod test named a copy of a mod of this id (Obj_M294364e0_ItemRangeBow).
        Assert.Equal("M294364e0", GroundPickups.Word("local/pickup-check"));
        Assert.Equal("ItemRangeBow", GroundPickups.Id("Item_Range_Bow"));
        string longest = GroundPickups.Id("Item_DekuStickBundle_Small_And_More");
        Assert.Equal(24, longest.Length);
        Assert.StartsWith("ItemDekuStickBun", longest);
        Assert.True(GroundPickups.ChestOnly("Item_Range_Bow"));
        Assert.True(GroundPickups.ChestOnly("Tbox_MagicJar_Large"));
        Assert.False(GroundPickups.ChestOnly("Obj_Rupee_Red"));
    }

    [Fact]
    public void UsesTheGamesOwnPickupElseACopy()
    {
        Assert.Equal(new GroundPickup("TBox_Rupee_Red", "Obj_Rupee_Red"),
            GroundPickups.For(_dump, ModId, "TBox_Rupee_Red"));
        Assert.Equal(new GroundPickup("Item_Dungeon_SmallKey", "Obj_Dungeon_SmallKey"),
            GroundPickups.For(_dump, ModId, "Item_Dungeon_SmallKey"));
        // No pack holds the bow's name, so the copy keeps the fire arrow's; its table is in its own pack.
        Assert.Equal(new GroundPickup("Item_Range_Bow", $"Obj_{GroundPickups.Word(ModId)}_ItemRangeBow", "ItemRangeBow",
            Name: null, Table: "Item_Range_Bow", Animation: "Item_Range_Bow", Gives: "Weapon_Range_Bow"), GroundPickups.For(_dump, ModId, "Item_Range_Bow")! with { PouchRow = null });
        // The hookshot's table is in the pack of the actor it is named for.
        Assert.Equal("Weapon_Hookshot", GroundPickups.For(_dump, ModId, "Item_Hookshot")!.Table);
        Assert.Null(GroundPickups.For(_dump, ModId, "Item_Missing"));
        Assert.Null(GroundPickups.For(_dump, ModId, "Obj_Rupee_Red"));
    }

    [Fact]
    public void ADropperDropsThePickupAndAChestKeepsTheItem()
    {
        var parameters = (string value) => new Dictionary<string, object?> { [DropContents.Actor] = value };
        var additions = new Dictionary<string, List<PlacementAddition>>
        {
            [Bank] =
            [
                new(0x31, "Enemy_Wolfos", [0, 0, 0], [0, 0, 0], [1, 1, 1], parameters("Item_Range_Bow")),
                new(0x32, "Obj_TBox_Small", [0, 0, 0], [0, 0, 0], [1, 1, 1], parameters("Item_Range_Bow")),
                new(0x33, "Obj_Pot_A_01", [0, 0, 0], [0, 0, 0], [1, 1, 1], parameters("TBox_Rupee_Red")),
            ],
        };
        var banks = new Dictionary<string, BankChanges> { [Bank] = new() };
        banks[Bank].Values.Add(new ValueEdit(0x21, "Dynamic/Drop__DropActor", ValueChange.Set, "Item_Dungeon_Map"));
        banks[Bank].Values.Add(new ValueEdit(0x22, "Dynamic/Drop__DropActor", ValueChange.Set, "Item_Dungeon_Map"));
        banks[Bank].Values.Add(new ValueEdit(0x23, "Dynamic", ValueChange.Add, parameters("Item_Dungeon_SmallKey")));
        var warnings = new List<string>();

        var pickups = GroundPickups.Replace(_dump, ModId, additions, banks, canCopy: true, "", warnings);

        string word = GroundPickups.Word(ModId);
        Assert.Empty(warnings);
        Assert.Equal($"Obj_{word}_ItemRangeBow", additions[Bank][0].Parameters![DropContents.Actor]);
        Assert.Equal("Item_Range_Bow", additions[Bank][1].Parameters![DropContents.Actor]);
        Assert.Equal("Obj_Rupee_Red", additions[Bank][2].Parameters![DropContents.Actor]);
        Assert.Equal($"Obj_{word}_ItemDungeonMap", banks[Bank].Values[0].Value);
        Assert.Equal("Item_Dungeon_Map", banks[Bank].Values[1].Value);
        Assert.Equal("Obj_Dungeon_SmallKey",
            ((IReadOnlyDictionary<string, object?>)banks[Bank].Values[2].Value!)[DropContents.Actor]);
        Assert.Equal(["Item_Dungeon_Map", "Item_Dungeon_SmallKey", "Item_Range_Bow", "TBox_Rupee_Red"],
            pickups.Select(pickup => pickup.Item));

        string module = GroundPickups.Module(pickups);
        Assert.Contains("import { actor, item, modelOf } from \"longshot/content\";", module);
        Assert.Contains("id: \"ItemRangeBow\",\n  from: \"Obj_Arrow_Fire\",\n  model: modelOf(\"Item_Range_Bow\"),", module);
        // It gives what the pouch keeps, and is named as it in the actor table, as the game's pickups are.
        Assert.Contains("PouchActor: \"Work/Actor/Weapon_Range_Bow.engine__actor__ActorParam.gyml\"", module);
        Assert.Contains("rows: { ActorInfo: { ActorName: \"Weapon_Range_Bow\" } }", module);
        Assert.Contains("rows: { ActorInfo: { ActorName: \"Item_Dungeon_Map\" } }", module);
        // An item(), with a pouch row of the bow's values, the fire arrow's own keys made neutral.
        Assert.Contains("item({\n  id: \"ItemRangeBow\"", module);
        Assert.Contains("pouch: { ExpansionAvility: \"None\", MPMax: 0, PouchTabCategory: \"Equipment\", WeaponType: \"Bow\" }",
            module);
        // The map has no pouch row here, so its copy stays an actor().
        Assert.Contains("actor({\n  id: \"ItemDungeonMap\"", module);
        // Its own animations, made for its model: the fire arrow's move a bone the bow's model lacks.
        Assert.Contains("add: [{ ref: \"AnimationRef\", from: \"Item_Range_Bow\" }, "
            + "{ ref: \"GameParameterTableRef\", from: \"Item_Range_Bow\" }]", module);
        // The bow's name file is in no pack, so Longshot could not copy it (the owner's run, 2026-12-17).
        Assert.DoesNotContain("ActorNameRef", module);
        // The map has no parameter table, so the copy keeps none of the fire arrow's.
        Assert.Contains("id: \"ItemDungeonMap\"", module);
        Assert.Contains("remove: [\"GameParameterTableRef\"]", module);
        // The game's own pickups need no copy.
        Assert.DoesNotContain("Obj_Rupee_Red", module);
        Assert.DoesNotContain("SmallKey", module);
    }

    [Fact]
    public void EachAddedReferenceIsInThePackItIsCopiedFrom()
    {
        // As Longshot makes a copy's pack: each add's file is in the donor's pack, or in the fire arrow's already;
        // else it makes no pack and the drop names an actor that does not exist.
        string[] items = ["Item_Range_Bow", "Item_Hookshot", "Item_Dungeon_Map", "Item_Dungeon_SmallKey", "TBox_Rupee_Red"];
        string module = GroundPickups.Module(items.Select(item => GroundPickups.For(_dump, ModId, item)!));
        var adds = System.Text.RegularExpressions.Regex.Matches(module, @"\{ ref: ""(\w+)"", from: ""(\w+)"" \}");
        Assert.Equal(3, adds.Count);
        var template = Pack(GroundPickups.Template);
        foreach (System.Text.RegularExpressions.Match add in adds)
        {
            string reference = add.Groups[1].Value, donor = add.Groups[2].Value;
            var pack = Pack(donor);
            string member = ActorBehaviour.Member(ActorBehaviour.Components(pack, donor)[reference]);
            Assert.True(pack.TryRead(member, out _) || template.TryRead(member, out _), $"{reference} from {donor}");
        }
    }

    SarcArchive Pack(string gyaml) => new(_dump.Read($"Pack/Actor/{gyaml}.pack"));

    [Fact]
    public void WithoutAContentModuleACopyIsLeftOutAndSaid()
    {
        var additions = new Dictionary<string, List<PlacementAddition>>
        {
            [Bank] =
            [
                new(0x31, "Enemy_Wolfos", [0, 0, 0], [0, 0, 0], [1, 1, 1],
                    new Dictionary<string, object?> { [DropContents.Actor] = "Item_Range_Bow" }),
                new(0x33, "Obj_Pot_A_01", [0, 0, 0], [0, 0, 0], [1, 1, 1],
                    new Dictionary<string, object?> { [DropContents.Actor] = "TBox_Rupee_Red" }),
            ],
        };
        var warnings = new List<string>();

        var pickups = GroundPickups.Replace(_dump, ModId, additions, new Dictionary<string, BankChanges>(),
            canCopy: false, "the mod holds textures", warnings);

        Assert.Equal("Item_Range_Bow", additions[Bank][0].Parameters![DropContents.Actor]);
        Assert.Equal("Obj_Rupee_Red", additions[Bank][1].Parameters![DropContents.Actor]);
        Assert.Contains(warnings, warning => warning.Contains("the mod holds textures", StringComparison.Ordinal));
        Assert.Equal("", GroundPickups.Module(pickups));
    }

    [Fact]
    public void OnlyAsManyCopiesAsThereAreSaveFlagsLeftFor()
    {
        static PlacementAddition Drops(ulong hash, string item) => new(hash, "Obj_Pot_A_01", [0, 0, 0], [0, 0, 0], [1, 1, 1],
            new Dictionary<string, object?> { [DropContents.Actor] = item });
        // (the game has its own pickup of the rupee, which needs no flag)
        var additions = new Dictionary<string, List<PlacementAddition>>
            { [Bank] = [Drops(1, "TBox_Rupee_Red"), Drops(2, "Item_Range_Bow"), Drops(3, "Item_Dungeon_Map"), Drops(4, "Item_Range_Bow"), Drops(5, "Item_Dungeon_Map")] };
        var warnings = new List<string>();

        var pickups = GroundPickups.Replace(_dump, ModId, additions, new Dictionary<string, BankChanges>(), canCopy: true, "", warnings, (1, "there is one left"));

        Assert.Equal(["Item_Range_Bow", "TBox_Rupee_Red"], pickups.Select(pickup => pickup.Item));
        Assert.Equal(["Item_Dungeon_Map", "Item_Dungeon_Map"], additions[Bank].Select(placed => placed.Parameters![DropContents.Actor]).Where(item => item is "Item_Dungeon_Map"));
        Assert.Contains("drops Item_Dungeon_Map, which only chests give in the game. A pickup of it needs a save flag, and there is one left, so it lies", Assert.Single(warnings));
    }

    [Fact]
    public void TheModuleIsAddedToForgesOwn()
    {
        var files = new List<(string Path, byte[] Data)>
        {
            (ModOverlay.ContentModule, Encoding.UTF8.GetBytes("// Written by Ocarina Forge.\nsound({});\n")),
        };
        var manifest = ModOverlay.AddContent(files, new ModManifest(), "actor({});\n");
        Assert.Equal(ModOverlay.ContentModule, manifest.Content);
        Assert.Equal("// Written by Ocarina Forge.\nsound({});\nactor({});\n", Encoding.UTF8.GetString(files[0].Data));
        Assert.Same(manifest, ModOverlay.AddContent(files, manifest, ""));
    }

    [Fact]
    public void APickedUpCopyIsKeptTakenWithTheSave()
    {
        var bow = GroundPickups.For(_dump, ModId, "Item_Range_Bow")!;
        var key = GroundPickups.For(_dump, ModId, "Item_Dungeon_SmallKey")!;
        string script = GroundPickups.Script([bow, key]);
        // Only the copy: the game's own small key pickup needs no switch.
        Assert.Contains($"[\"{bow.Gyaml}\", \"Weapon_Range_Bow\", \"pickup.ItemRangeBow\"],", script);
        Assert.DoesNotContain("SmallKey", script);
        Assert.Contains("if (e.reason !== \"pickedUp\" || e.currentSave === false) return;", script);
        // The game names the pickup by the copy (an item() with its own pouch row), not what it gives.
        Assert.Contains("if ((e.item === actor || e.item === gives) && !save.flags.get(flag))", script);
        Assert.Contains("save.flags.set(flag, 1);", script);
        Assert.Contains("if (save.flags.get(flag)) takeAway(actor);", script);
        Assert.Contains("every(0.2, () => {", script);
        Assert.Contains("const hidden = setVisible(a.actor, false);", script);
        Assert.Equal("", GroundPickups.Script([key]));

        // With no script of the user's, Forge's is the entry.
        var files = new List<(string Path, byte[] Data)>();
        var manifest = ModOverlay.AddScript(files, new ModManifest(Content: ModOverlay.ContentModule),
            GroundPickups.ScriptPath, script, GroundPickups.ScriptPermissions, [GroundPickups.Flag(bow)]);
        Assert.Equal(GroundPickups.ScriptPath, manifest.Entry);
        Assert.Equal(["actors.read", "actors.remove", "actors.write", "content.add", "items.read", "storage"], manifest.Permissions);
        string toml = Encoding.UTF8.GetString(LongshotManifest.New(LongshotManifest.Toml, ModId, "Test", manifest));
        Assert.Contains("entry = \"src/forge-pickups.ts\"", toml);
        Assert.Contains("saveFlags = [{ id = \"pickup.ItemRangeBow\", kind = \"switch\" }]", toml);
        Assert.Contains("multiplayer = \"all\"", toml);

        // With the user's own, theirs stays the entry and imports Forge's.
        files = [("src/main.ts", Encoding.UTF8.GetBytes("import log from \"longshot/log\";\n"))];
        manifest = ModOverlay.AddScript(files, new ModManifest(Entry: "src/main.ts", ScriptPermissions: ["state.read"]),
            GroundPickups.ScriptPath, script, GroundPickups.ScriptPermissions, [GroundPickups.Flag(bow)]);
        Assert.Equal("src/main.ts", manifest.Entry);
        Assert.Equal("import \"./forge-pickups.ts\";\nimport log from \"longshot/log\";\n", Encoding.UTF8.GetString(files[0].Data));
        Assert.Contains("state.read", manifest.Permissions);
        Assert.Contains("actors.remove", manifest.Permissions);
        Assert.Same(manifest, ModOverlay.AddScript(files, manifest, GroundPickups.ScriptPath, "", [], []));
    }
}
