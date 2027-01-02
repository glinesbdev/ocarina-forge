using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using OcarinaForge.Import;
using Xunit;
using static OcarinaForge.Project.LongshotPackage;
using static OcarinaForge.Project.Tests.SyntheticGear;

namespace OcarinaForge.Project.Tests;

/// <summary>Swords and shields of the author's own: what the game's say of themselves, where one is on the Equipment page, and what goes in the mod.</summary>
[Trait("Area", "Items")]
public sealed class OwnGearTests : IDisposable
{
    const string Mod = "local/test";

    readonly TempFolder _root = new("forge-own-gear");
    readonly DumpFolder _dump;

    string Project => Path.Combine(_root.Path, "project");

    public OwnGearTests()
    {
        string dump = SyntheticDump.Write(Path.Combine(_root.Path, "dump"));
        SyntheticActors.Write(dump);
        Write(dump);
        Directory.CreateDirectory(Project);
        _dump = DumpFolder.Open(dump);
    }

    public void Dispose() => _root.Dispose();

    void Make(string id, string from, params (string Key, JsonNode? Value)[] values)
    {
        OwnItems.Set(Project, id, OwnItems.From, from);
        foreach (var (key, value) in values) OwnItems.Set(Project, id, key, value);
    }

    ModBuild Export()
    {
        var mod = new ModBuild(_dump, Project, Mod, current: true, [], []);
        foreach (var part in ModParts.All([]).Where(part => part.GetType().Name is "OwnItemPart" or "ShopPart" && part.Any(Project))) part.Add(mod);
        return mod;
    }

    static string Content(ModBuild mod) => Encoding.UTF8.GetString(mod.Files.Single(file => file.Path == ModOverlay.ContentModule).Data);
    static string Line(ModBuild mod, string id) => Content(mod).Split('\n').Single(line => line.StartsWith($"ownGear({{ id: \"{id}\"", StringComparison.Ordinal));
    static string Named(string id, string from = Kokiri) => OwnItems.GameName(Mod, new OwnItem(id, from));

    /// <summary>A box from one corner to another, as a file of a mesh.</summary>
    internal static MeshGeometry Box(Vec3 from, Vec3 to)
    {
        var text = new StringBuilder();
        foreach (double z in new[] { from.Z, to.Z })
            foreach (double y in new[] { from.Y, to.Y })
                foreach (double x in new[] { from.X, to.X }) text.Append(CultureInfo.InvariantCulture, $"v {x} {y} {z}\n");
        return ObjMesh.Read(text + "f 1 3 4 2\nf 5 6 8 7\nf 1 2 6 5\nf 3 7 8 4\nf 1 5 7 3\nf 2 4 8 6\n");
    }

    void Shape(string id, params (string Part, MeshGeometry Mesh)[] parts)
    {
        File.WriteAllText(OwnItems.Disk(Project, id, GearShape.File), "a scene");
        GearShape.Keep(Project, id, parts.ToDictionary(part => part.Part, part => ((byte[], IReadOnlyDictionary<string, byte[]>)?)(StaticMesh.Write(part.Mesh, stand: false),
            new Dictionary<string, byte[]> { [GearShape.Colour] = PngImage.Plain(9, 8, 7) })));
    }

    static readonly MeshGeometry Blade = Box(new(-0.05, -0.02, -0.2), new(0.05, 0.02, 1.25)), Scabbard = Box(new(-0.07, -0.04, 0.05), new(0.07, 0.04, 1.3)), Plate = Box(new(-0.4, -0.05, -0.4), new(0.4, 0.08, 0.5));

    [Fact]
    public void TheGamesSixSayWhatOneMadeFromThemDoes()
    {
        // (the tunics are in another made-up game: OwnTunicTests)
        Assert.Equal(GearFacter.All.Where(from => GearFacter.KindOf(from) != GearKind.Tunic), GearFacter.Donors(_dump));
        var (kokiri, master, big) = (GearFacter.Read(_dump, Kokiri)!, GearFacter.Read(_dump, Master)!, GearFacter.Read(_dump, Biggoron)!);
        Assert.Equal((1, 0.9, false, true, KokiriSheath), (kokiri.Strength, kokiri.Hit!.Reach, kokiri.Grown, kokiri.Young, kokiri.Sheath));
        Assert.Equal((2, 1.2, true, false, MasterSheath), (master.Strength, master.Hit!.Reach, master.Grown, master.Young, master.Sheath));
        // (its own file has no list of shapes: a change goes through the one it is based on)
        Assert.Equal(("ControllerSetPath/$parent/ShapeNamePathAry/0/FilePath", 2.2), (big.Hit!.Path, big.Hit.Reach));
        Assert.Contains("both hands", big.Does);
        Assert.Contains("one hand", master.Does);
        var (deku, hylian, mirror) = (GearFacter.Read(_dump, Deku)!, GearFacter.Read(_dump, Hylian)!, GearFacter.Read(_dump, Mirror)!);
        Assert.Contains("fire burns it", deku.Does);
        Assert.Equal((true, true), (deku.Worn, deku.Table));
        Assert.Contains("crouches under it", hylian.Does);
        // (the game marks the Mirror Shield as too large for him too, though only grown-up Link can wear the game's own)
        Assert.Contains("crouches under it", mirror.Does);
        Assert.DoesNotContain("crouches", deku.Does);
        Assert.Equal((null, "SubType/0", "SubType/1"), (deku.Large?.Path, hylian.Large?.Path, mirror.Large?.Path));
        Assert.Equal((true, true), (hylian.Grown, hylian.Young));
        Assert.Null(mirror.Hit);
        Assert.Contains("pedestal", master.Story);
        // An item of one is an item, though not one of the bag.
        var item = OwnItemFacter.Read(_dump, Kokiri);
        Assert.Equal((null, GearKind.Sword, "", false), (item.Problem, item.Gear, item.CarriedIn, item.OwnSquare));
        Assert.Contains("a shield from the Deku, the Hylian or the Mirror Shield", OwnItemFacter.Read(_dump, SyntheticItems.Shield).Problem);
        Assert.DoesNotContain(Kokiri, OwnItemFacter.Donors(_dump));
    }

    /// <summary>A square shows the first thing in it that he has and may use, so a good one has nothing of the game's for his age.</summary>
    [Fact]
    public void OneIsWhereTheGameHasNothingForHisAge()
    {
        IReadOnlyList<GearPlace> At(string id) => GearFacter.Places(_dump, Project, OwnItemExport.Usable(_dump, Project, null).Values)[id];
        Make("Leaf", Kokiri);
        Assert.Equal([new GearPlace(MasterAt, false, true)], At("Leaf"));
        Make("Leaf", Kokiri, (GearEdits.WornKey, GearEdits.ByBoth));
        Assert.Equal([new GearPlace(MasterAt, false, true), new GearPlace(KokiriAt, true, false)], At("Leaf"));
        // A second one of his has the other free square, and a third one takes turns.
        Make("Oak", Kokiri);
        Make("Pine", Kokiri);
        Assert.Equal((BiggoronAt, MasterAt), (At("Oak").Single().At, At("Pine").Single().At));
        Assert.Contains(Export().Warnings, warning => warning.StartsWith("Leaf, Pine are in one square of the Equipment page for young Link", StringComparison.Ordinal));
        // A chosen one is one square for both of him, and what is hidden there is said.
        Make("Pine", Kokiri, (GearEdits.SquareKey, Kokiri), (GearEdits.WornKey, GearEdits.ByBoth));
        Assert.Equal([new GearPlace(KokiriAt, true, true)], At("Pine"));
        Assert.Contains(Export().Warnings, warning => warning.StartsWith("Pine: Link has it in the square of the", StringComparison.Ordinal) && warning.EndsWith("this one is not shown.", StringComparison.Ordinal));
        Make("Plank", Deku);
        Make("Glass", Mirror);
        Assert.Equal((MirrorAt, DekuAt), (At("Plank").Single().At, At("Glass").Single().At));
    }

    [Fact]
    public void TheModSaysOnlyWhatIsDifferentOfASword()
    {
        Make("Leaf", Kokiri);
        Make("Oak", Biggoron, (GearEdits.StrengthKey, 9), (GearEdits.ReachKey, 3.0), (GearEdits.WornKey, GearEdits.ByBoth), (OwnItemEdits.BuyPriceKey, 12));
        var mod = Export();
        Assert.Equal($"ownGear({{ id: \"Leaf\", from: \"{Kokiri}\", name: \"Leaf\" }});", Line(mod, "Leaf"));
        string oak = Line(mod, "Oak"), path = "ControllerSetPath/$parent/ShapeNamePathAry/0/FilePath";
        // (a capsule of the sword's own thickness to the chosen reach, with the box, the weight and the turning the game has beside it)
        Assert.Contains($"\"{path}/Capsule/0/CenterB/Z\": 2.8 ", oak);
        Assert.Contains($"\"{path}/AutoCalc/Max/Z\": 3, ", oak);
        Assert.Contains($"\"{path}/AutoCalc/Center/Z\": 1.4, ", oak);
        Assert.Contains("WeaponRef: { \"BaseAttack\": 9, \"Range\": 2.8 }", oak);
        Assert.Contains("pouch: { EquipmentPerformance: 9, BuyingPrice: 12 }", oak);
        // One entry for each age, each in a square the game has nothing in for it. Who is not said cannot use it.
        Assert.Contains($"{{ op: \"add\", path: \"EquipmentArray/{MasterAt}/Actor/-\", value: {{ ActorShort: \"{Named("Leaf")}\", IsUsableChild: true }} }}", Content(mod));
        Assert.Contains($"{{ op: \"add\", path: \"EquipmentArray/{BiggoronAt}/Actor/-\", value: {{ ActorShort: \"{Named("Oak")}\", IsUsableChild: true }} }}", Content(mod));
        Assert.Contains($"{{ op: \"add\", path: \"EquipmentArray/{KokiriAt}/Actor/-\", value: {{ ActorShort: \"{Named("Oak")}\", IsUsableAdult: true }} }}", Content(mod));
        Assert.Equal(["content.patch", "save.flags"], mod.Manifest.ForgePermissions!.Order(StringComparer.Ordinal));
        Assert.DoesNotContain("content.item.gameParams", mod.Manifest.Requires ?? []);
        Assert.Contains(mod.Warnings, warning => warning.StartsWith("Preview: Oak: ", StringComparison.Ordinal));
        Assert.DoesNotContain("ownItem", Content(mod));
    }

    /// <summary>A square with nothing he may use has the last thing in it that he has in grey, so one for both is there for the other Link too.</summary>
    [Fact]
    public void OneWornByBothIsNotInGreyInItsOtherSquare()
    {
        Make("Leaf", Kokiri, (GearEdits.WornKey, GearEdits.ByBoth));
        Make("Oak", Kokiri);
        Make("Pine", Kokiri, (GearEdits.SquareKey, Kokiri), (GearEdits.WornKey, GearEdits.ByBoth));
        List<string> Entries() => [.. Content(Export()).Split('\n').Where(line => line.Contains("EquipmentArray/", StringComparison.Ordinal)).Select(line => line.Trim())];
        string Entry(int square, string id, string who) => $"{{ op: \"add\", path: \"EquipmentArray/{square}/Actor/-\", value: {{ ActorShort: \"{Named(id)}\", {who} }} }},";
        // (last, as a square shows the first one in it that he may use: it hides nothing. Pine has one square for both of him, and Oak is the child's.)
        Assert.Equal(
        [
            Entry(MasterAt, "Leaf", "IsUsableChild: true"), Entry(KokiriAt, "Leaf", "IsUsableAdult: true"), Entry(BiggoronAt, "Oak", "IsUsableChild: true"),
            Entry(KokiriAt, "Pine", "IsUsableAdult: true, IsUsableChild: true"), Entry(MasterAt, "Leaf", "IsUsableAdult: true"), Entry(KokiriAt, "Leaf", "IsUsableChild: true"),
        ], Entries());
        IReadOnlyList<string> Said(string id) => GearFacter.Shown(_dump, id, GearKind.Sword, GearFacter.Places(_dump, Project, OwnItemExport.Usable(_dump, Project, null).Values));
        Assert.Contains("in the other's square too", Said("Leaf")[^1]);
        Assert.DoesNotContain(Said("Oak").Concat(Said("Pine")), line => line.Contains("in the other's square too", StringComparison.Ordinal));
    }

    /// <summary>The module's part for what is held up, where one is handed to Link by a chest.</summary>
    string HeldUp(out ModBuild mod, params string[] ids)
    {
        var drops = new OwnItemDrops(_dump, Project, Mod, OwnItemExport.Usable(_dump, Project, null));
        var banks = new Dictionary<string, BankChanges> { [SyntheticItems.Bank] = new() };
        foreach (string id in ids) banks[SyntheticItems.Bank].Values.Add(new ValueEdit(SyntheticItems.ChestHash, $"{PlacementParameters.Key}/{DropContents.Actor}", ValueChange.Set, ":" + id));
        drops.Rename(new Dictionary<string, List<PlacementAddition>>(), banks, null, []);
        mod = new ModBuild(_dump, Project, Mod, current: true, [], []) { HeldUp = drops.HeldUp };
        ModParts.All([]).Single(part => part.GetType().Name == "OwnItemPart").Add(mod);
        return string.Join("\n", banks[SyntheticItems.Bank].Values.Select(edit => (string)edit.Value!)) + "\n" + string.Join("\n", Content(mod).Split('\n').Where(line => line.StartsWith("heldGear(", StringComparison.Ordinal)));
    }

    /// <summary>The game holds up a thing of its own that turns, and gives the weapon. A weapon itself would point at the player.</summary>
    [Fact]
    public void AChestHoldsWhatLinkHoldsUp()
    {
        Make("Leaf", Kokiri);
        Make("Plank", Deku, (OwnItemEdits.LookKey, new JsonObject { ["model"] = Hylian }));
        Make("Steel", Master);
        Make("Idle", Kokiri);
        string word = GroundPickups.Word(Mod), said = HeldUp(out var mod, "Leaf", "Plank", "Steel");
        string[] lines = said.Split('\n');
        Assert.Equal([$"Item_{word}_HeldLeaf", $"TBox_{word}_HeldPlank", $"Item_{word}_HeldSteel"], lines[..3]);
        string Gives(string id, string from) => $"Work/Actor/{Named(id, from)}.engine__actor__ActorParam.gyml";
        string leaf = Gives("Leaf", Kokiri), plank = Gives("Plank", Deku);
        Assert.Equal("heldGear({ id: \"HeldLeaf\", from: \"Item_Sword_Kokiri\", components: { PouchContent: { PouchActor: \"" + leaf + "\", IsOpenActionGuide: false } }, rows: { ActorInfo: { ActorName: \"" + Named("Leaf")
            + "\" } }, pouch: { ChildEquipment: \"" + leaf + "\", AdultEquipment: \"" + leaf + "\" }, gameParams: { PlayerEquipmentActor: { set: { Child: \"" + leaf + "\", Adult: \"" + leaf + "\" } } } });", lines[3]);
        // With the look of another it is that one's, which turns as it should, and gives the author's all the same.
        Assert.StartsWith("heldGear({ id: \"HeldPlank\", from: \"TBox_Shield_Hylian\", components: ", lines[4]);
        Assert.Contains(plank, lines[4]);
        // Nothing of the game's is held up with the Master Sword's model.
        Assert.StartsWith("heldGear({ id: \"HeldSteel\", from: \"Item_Sword_Kokiri\", model: heldGearModelOf(\"" + Master + "\"), components: ", lines[5]);
        Assert.Equal(6, lines.Length);
        Assert.Contains("content.item.gameParams", mod.Manifest.Requires!);
        // One that nobody hands to him has none, and a merchant's goods name the weapon as the game's do.
        Assert.DoesNotContain("heldGear", Content(Export()));
        Assert.Equal((true, true, false), (GearHeld.Hands(DropContents.Actor), GearHeld.Hands("Drop__CheckActor"), GearHeld.Hands("ScrubBusiness_ShopItemActorName0")));
    }

    [Fact]
    public void WhatLinkHoldsUpHasTheAuthorsShapeAndPictures()
    {
        Make("Leaf", Kokiri);
        Shape("Leaf", (GearShape.Sword, Blade));
        foreach (var (id, from) in new[] { ("Plank", Deku), ("Steel", Master) })
        {
            Make(id, from);
            string texture = ActorLooks.Textures(ModelLocator.Find(_dump, from, [])!.Model).First();
            Directory.CreateDirectory(OwnItemEdits.Pictures(Project, id));
            File.WriteAllBytes(Path.Combine(OwnItemEdits.Pictures(Project, id), "a.png"), PngImage.Plain(1, 2, 3));
            OwnItems.Set(Project, id, OwnItemEdits.LookKey, new JsonObject { ["skin"] = new JsonObject { [texture] = "a.png" } });
        }
        Make("Zweihander", Biggoron);
        Shape("Zweihander", (GearShape.Sword, Blade));
        string[] lines = HeldUp(out var mod, "Leaf", "Plank", "Steel", "Zweihander").Split('\n')[4..];
        // (the shape is in the game's model, whose bone turns it)
        Assert.StartsWith("heldGear({ id: \"HeldLeaf\", from: \"Item_Sword_Kokiri\", model: heldGearModel({ id: \"HeldShapeLeaf\", gltf: \"items/Leaf/sword.glb\"", lines[0]);
        Assert.Contains(mod.Files, file => file.Path == "items/Leaf/sword.glb");
        Assert.StartsWith("heldGear({ id: \"HeldPlank\", from: \"TBox_Shield_Deku\", skin: { ", lines[1]);
        // A painted Master Sword has its model from one before it.
        Assert.Equal("heldGear({ id: \"HeldBaseSteel\", from: \"Item_Sword_Kokiri\", model: heldGearModelOf(\"" + Master + "\") });", lines[2]);
        Assert.StartsWith("heldGear({ id: \"HeldSteel\", from: \"Item_" + GroundPickups.Word(Mod) + "_HeldBaseSteel\", skin: { ", lines[3]);
        // A shape is always in the plain sword's model, so it turns as that one does.
        Assert.StartsWith("heldGear({ id: \"HeldZweihander\", from: \"Item_Sword_Kokiri\", model: heldGearModel({ ", lines[4]);
    }

    /// <summary>The game's scene reads 31 letters of the name, so what is held up for one with a long name has a shorter one.</summary>
    [Fact]
    public void WhatLinkHoldsUpHasANameTheGameReadsToItsEnd()
    {
        string[] ids = ["TwelveLetter", "ThirteenLetteA", "ThirteenLetteB", "TwentyFourLettersInAWord"];
        foreach (string id in ids) Make(id, Hylian);
        string[] lines = HeldUp(out _, ids).Split('\n'), names = lines[..4];
        Assert.Equal(4, names.Distinct().Count());
        Assert.All(names, name => Assert.True(name.Length <= HandedItems.LongestName, name));
        Assert.Equal($"TBox_{GroundPickups.Word(Mod)}_HeldTwelveLetter", names[0]);
        foreach (string name in names) Assert.Contains(lines[4..], line => line.StartsWith($"heldGear({{ id: \"{name[(name.LastIndexOf('_') + 1)..]}\"", StringComparison.Ordinal));
    }

    /// <summary>A conversation hands it over as a chest does.</summary>
    [Fact]
    public void AConversationHandsOverWhatLinkHoldsUp()
    {
        string dump = SyntheticDump.Write(Path.Combine(_root.Path, "dump2"));
        SyntheticActors.Write(dump);
        SyntheticTalks.Add(dump);
        Write(dump);
        Make("Leaf", Kokiri);
        Make("Disc", SyntheticItems.Disc);
        OwnTalks.Save(Project, "Gift", new OwnTalk { Steps = [new() { Id = 1, Do = TalkDo.Give, Item = ":Leaf" }, new() { Id = 2, Do = TalkDo.Give, Item = ":Disc" }] });
        var mod = new ModBuild(DumpFolder.Open(dump), Project, Mod, current: true, [], []);
        new OwnTalkExport().Add(mod);
        string all = string.Join("\n", mod.Files.Where(file => file.Path.Contains("/EventFlow/", StringComparison.Ordinal))
            .Select(file => Encoding.Latin1.GetString(file.Path.EndsWith(".zs", StringComparison.Ordinal) ? ZstdFrames.Decompress(file.Data, null) : file.Data)));
        Assert.Contains($"Item_{GroundPickups.Word(Mod)}_HeldLeaf", all);
        Assert.DoesNotContain(Named("Leaf"), all);
        Assert.Contains(Named("Disc", SyntheticItems.Disc), all);
        Assert.Equal(["Leaf"], mod.HeldUp);
    }

    [Fact]
    public void AShieldTurnsAsLinkHoldsItUpInAShop()
    {
        Make("Plank", Deku);
        Make("Glass", Deku, (OwnItemEdits.LookKey, new JsonObject { ["model"] = Mirror }));
        Shops.Set(Project, SyntheticItems.Keeper, 0, Shops.Item, ":Plank");
        Shops.Set(Project, SyntheticItems.Keeper, 1, Shops.Item, ":Glass");
        string content = Content(Export());
        Assert.Contains("{ ref: \"AnimationRef\", from: \"Obj_Shield_Deku\" }", content);
        Assert.Contains("{ ref: \"AnimationRef\", from: \"Item_Shield_Mirror\" }", content);
        Assert.DoesNotContain($"{{ ref: \"AnimationRef\", from: \"{Deku}\" }}", content);
    }

    [Fact]
    public void AShieldIsPutOnByItsOwnName()
    {
        Make("Plank", Deku);
        Make("Glass", Mirror);
        var mod = Export();
        string work = $"Work/Actor/{Named("Plank", Deku)}.engine__actor__ActorParam.gyml";
        Assert.Contains($"gameParams: {{ PlayerEquipmentActor: {{ set: {{ Child: \"{work}\", Adult: \"{work}\" }} }} }}", Line(mod, "Plank"));
        Assert.Contains($"pouch: {{ ChildEquipment: \"{work}\", AdultEquipment: \"{work}\" }}", Line(mod, "Plank"));
        Assert.Contains("content.item.gameParams", mod.Manifest.Requires!);
        Assert.Contains($"\"PouchActor\": \"Work/Actor/{Named("Glass", Mirror)}.engine__actor__ActorParam.gyml\"", Line(mod, "Glass"));
        Assert.DoesNotContain("gameParams", Line(mod, "Glass"));
    }

    [Fact]
    public void ALookBringsItsSheath()
    {
        Make("Leaf", Kokiri, (OwnItemEdits.LookKey, new JsonObject { ["model"] = Master }));
        Make("Odd", Kokiri, (OwnItemEdits.LookKey, new JsonObject { ["model"] = Deku }));
        var mod = Export();
        string leaf = Line(mod, "Leaf"), sheath = $"Work/Actor/{MasterSheath}.engine__actor__ActorParam.gyml";
        // (the made-up game's models are all one, so what is taken over is which of its colours: the real ones have a modelOf)
        Assert.Contains($"add: [{{ ref: \"ModelInfoRef\", from: \"{Master}\" }}]", leaf);
        Assert.Contains($"\"SheathName\": \"{sheath}\"", leaf);
        Assert.Contains("\"SheathTransOffset/Z\": 2", leaf);
        Assert.Contains($"WeaponSheathName: \"{sheath}\"", leaf);
        Assert.Contains(mod.Warnings, warning => warning.Contains($"its look is left out: {Deku} is no sword", StringComparison.Ordinal));
        Assert.DoesNotContain("model:", Line(mod, "Odd"));
    }

    [Fact]
    public void AShapeOfItsOwnKeepsItsPlaceInHisHand()
    {
        Make("Leaf", Kokiri);
        Make("Plank", Deku);
        Shape("Leaf", (GearShape.Sword, Blade), (GearShape.Sheath, Scabbard));
        Shape("Plank", (GearShape.Shield, Plate));
        var mod = Export();
        byte[] File(string path) => mod.Files.Single(file => file.Path == path).Data;
        var (sword, sheath) = (StaticMesh.Read(File("items/Leaf/sword.lsmesh")).Mesh, StaticMesh.Read(File("items/Leaf/sheath.lsmesh")).Mesh);
        Assert.Equal((-0.2, 1.25, -0.05), (Math.Round(sword.Min.Z, 5), Math.Round(sword.Max.Z, 5), Math.Round(sword.Min.X, 5)));
        Assert.Equal((0.05, 1.3), (Math.Round(sheath.Min.Z, 5), Math.Round(sheath.Max.Z, 5)));
        Assert.Contains("mesh: { file: \"items/Leaf/sword.lsmesh\", shape: ", Line(mod, "Leaf"));
        Assert.Contains("ownGearActor({ id: \"SheathLeaf\", from: \"" + KokiriSheath + "\", mesh: { file: \"items/Leaf/sheath.lsmesh\"", Content(mod));
        // Longer than the game's, so it hits farther: as much past its tip as the game's does past its own.
        double tip = GearModel.Of(_dump, Kokiri)!.Tip, reach = GearEdits.Read(Project, "Leaf").ReachOf(_dump, Project, "Leaf", GearFacter.Read(_dump, Kokiri)!)!.Value;
        Assert.Equal(Math.Clamp(Math.Round(0.9 + 1.25 - tip, 2), GearEdits.LeastReach, GearEdits.MostReach), reach);
        // A shield turns by a bone as he wears it, so it is put in the game's model.
        Assert.Contains("model: ownGearModel({ id: \"ShapePlank\", gltf: \"items/Plank/shield.glb\"", Line(mod, "Plank"));
        Assert.Equal("glTF"u8.ToArray(), File("items/Plank/shield.glb")[..4]);

        // A scene that is gone leaves nothing of it in the mod, whatever is in its folder still.
        System.IO.File.Delete(OwnItems.Disk(Project, "Leaf", GearShape.File));
        var without = Export();
        Assert.DoesNotContain(without.Files, file => file.Path.StartsWith("items/Leaf/", StringComparison.Ordinal));
        Assert.DoesNotContain("mesh:", Line(without, "Leaf"));
        // So does a part with nothing under it any more.
        Shape("Leaf", (GearShape.Sword, Blade));
        Assert.DoesNotContain(Export().Files, file => file.Path.Contains("sheath", StringComparison.Ordinal));
        Assert.False(System.IO.File.Exists(GearShape.MeshFile(Project, "Leaf", GearShape.Sheath)));
    }

    /// <summary>What was in a mod before there were swords and shields is as it was.</summary>
    [Fact]
    public void TheOtherItemsAreAsTheyWere()
    {
        Make("MoonDisc", SyntheticItems.Disc, (OwnItemEdits.BagKey, OwnItemEdits.OwnPage));
        Make("Pebbles", SyntheticItems.Seeds, (OwnItemEdits.BuyPriceKey, 30));
        var before = Export();
        Make("Leaf", Kokiri);
        var after = Export();
        Assert.EndsWith(Content(before)[Content(before).IndexOf("// The author's own items", StringComparison.Ordinal)..], Content(after));
        foreach (var file in before.Files.Where(file => file.Path != ModOverlay.ContentModule)) Assert.Equal(file.Data, after.Files.Single(other => other.Path == file.Path).Data);
    }

    [Fact]
    public void OneLiesOnTheGroundAndIsForSale()
    {
        Make("Leaf", Kokiri, (OwnItemEdits.BuyPriceKey, 50));
        Shape("Leaf", (GearShape.Sword, Blade));
        Make("Plank", Deku);
        var drops = new OwnItemDrops(_dump, Project, Mod, OwnItemExport.Usable(_dump, Project, null));
        string ground = GroundPickups.Module([drops.Pickup(":Leaf")!, drops.Pickup(":Plank")!]);
        Assert.Contains("model: gearModel({ id: \"LyingLeaf\", gltf: \"items/Leaf/sword.glb\"", ground);
        Assert.Contains($"PouchActor: \"Work/Actor/{Named("Leaf")}.engine__actor__ActorParam.gyml\"", ground);
        Assert.Contains($"model: modelOf(\"{Deku}\")", ground);
        Assert.DoesNotContain("ChildEquipment", ground);
        Shops.Set(Project, SyntheticItems.Keeper, 0, Shops.Item, ":Leaf");
        Shops.Set(Project, SyntheticItems.Keeper, 1, Shops.Item, ":Plank");
        var mod = Export();
        Assert.Contains("gearModel({ id: \"ShelfLeaf\"", Content(mod));
        Assert.Contains(mod.Files, file => file.Path == "items/Leaf/sword.glb");
        Assert.Contains($"shopModel(\"{Deku}\")", Content(mod));
        // The game's own is nobody's to sell where no shop has it, and why is said.
        Assert.Contains("Make an item of your own from it", ShopExport.Problem(_dump, Project, Master, new ShopChange(Master, 5, null, null), []));
    }

    [Theory]
    [InlineData("Sword", -0.05, -0.2, 0.05, 1.2, null)]
    [InlineData("Sword", -1.2, -0.05, 0.2, 0.05, "turn it -90° about Y")]
    [InlineData("Sword", -0.05, 0.4, 0.05, 1.8, "the handle is not there")]
    [InlineData("Sword", -5, -60, 5, 60, "check the file's units")]
    public void AMeshThatIsNotInHisHandIsSaid(string part, double x0, double z0, double x1, double z1, string? said)
    {
        string? odd = GearShape.Odd(GearKind.Sword, part, new(x0, -0.02, z0), new(x1, 0.02, z1));
        if (said is null) Assert.Null(odd);
        else Assert.Contains(said, odd);
    }

    /// <summary>The game turns a shield about a bone beside Link's hand, so one whose middle is at his hand sits askew (seen 2026-12-31).</summary>
    [Fact]
    public void AShieldWhoseMiddleIsNotWhereTheGameTurnsItIsSaid()
    {
        var model = new ImportedModel { Skeleton = { new ImportedBone { Name = "Root", Py = 0.02 }, new ImportedBone { Name = "Skl_Root", Parent = 0, Px = 0.14, Py = 0.05, Pz = -0.01 } } };
        var middle = GearModel.MiddleOf(model);
        Assert.Equal((0.14, 0.07, -0.01), (Math.Round(middle.X, 5), Math.Round(middle.Y, 5), Math.Round(middle.Z, 5)));
        Assert.Null(Odd(0.14, 0.07, 0));
        Assert.Null(Odd(0.1, 0.03, 0.04));
        string said = Odd(0, 0.03, 0)!;
        Assert.Contains("Its middle is 0.15 m from", said);
        Assert.Contains("(0.14, 0.07, -0.01)", said);
        // Without the game's files nothing says where that is.
        Assert.Null(GearShape.Odd(GearKind.Shield, GearShape.Shield, new(-0.3, 0, -0.4), new(0.3, 0.05, 0.4)));
        Assert.Contains("turn it", GearShape.Odd(GearKind.Shield, GearShape.Shield, new(-0.3, -0.4, 0), new(0.3, 0.4, 0.05)));
        // One without that bone turns about the middle of what is seen of it.
        Assert.Equal(new Vec3(1, 2, 3), GearModel.MiddleOf(new ImportedModel { Parts = { new ImportedPart { Positions = [new(0, 0, 0), new(2, 4, 6)] } } }));

        string? Odd(double x, double y, double z) => GearShape.Odd(GearKind.Shield, GearShape.Shield, new(x - 0.3, y - 0.03, z - 0.4), new(x + 0.3, y + 0.03, z + 0.4), middle);
    }

    /// <summary>A mark is one of a list's numbers, and a mod can change such a number and not take it out (a child had the Mirror Shield's on his back, seen 2027-01-01).</summary>
    [Fact]
    public void AShieldTooLargeForYoungLinkFitsHimWhereTheAuthorSaysSo()
    {
        Make("Glass", Mirror, (GearEdits.WornKey, GearEdits.ByBoth));
        Assert.DoesNotContain("ShieldRef", Content(Export()));
        Make("Glass", Mirror, (GearEdits.FitsKey, true));
        Make("Steel", Hylian, (GearEdits.FitsKey, true));
        // (one that fits him anyway, and a sword, have nothing to change)
        Make("Plank", Deku, (GearEdits.FitsKey, true));
        Make("Leaf", Kokiri, (GearEdits.FitsKey, true));
        var mod = Export();
        Assert.Contains($"ShieldRef: {{ \"SubType/1\": {Murmur3.Hash32("Blunt")} }}", Line(mod, "Glass"));
        Assert.Contains("pouch: { WeaponSubType: \"Blunt,MirrorShield\" }", Line(mod, "Glass"));
        Assert.Contains($"ShieldRef: {{ \"SubType/0\": {Murmur3.Hash32("HyliaShield")} }}", Line(mod, "Steel"));
        Assert.Contains("pouch: { WeaponSubType: \"HyliaShield\" }", Line(mod, "Steel"));
        foreach (string other in new[] { "Plank", "Leaf" }) Assert.DoesNotContain("SubType", Line(mod, other));
    }

    [Fact]
    public void AWrongNumberIsSaidAndLeftOut()
    {
        Make("Leaf", Kokiri, (GearEdits.StrengthKey, 0), (GearEdits.ReachKey, 99), (GearEdits.WornKey, "nobody"), (GearEdits.SquareKey, "Weapon_Zz"));
        var mod = Export();
        Assert.DoesNotContain("components", Line(mod, "Leaf"));
        foreach (string what in new[] { "\"strength\"", "\"reach\"", "\"wornBy\"", "its square is left out" }) Assert.Contains(mod.Warnings, warning => warning.Contains(what, StringComparison.Ordinal));
    }

    [LongshotFact]
    public void LongshotTakesTheModule()
    {
        Make("Leaf", Kokiri, (GearEdits.StrengthKey, 4), (GearEdits.WornKey, GearEdits.ByBoth));
        Make("Oak", Biggoron, (GearEdits.ReachKey, 3.0));
        Make("Plank", Deku);
        Shape("Leaf", (GearShape.Sword, Blade), (GearShape.Sheath, Scabbard));
        Shape("Plank", (GearShape.Shield, Plate));
        Make("Steel", Master);
        Make("Glass", Mirror, (GearEdits.WornKey, GearEdits.ByBoth), (GearEdits.FitsKey, true));
        HeldUp(out var mod, "Leaf", "Oak", "Plank", "Steel", "Glass");
        string folder = Path.Combine(_root.Path, "mod");
        mod.Files.Add((LongshotManifest.Toml, LongshotManifest.New(LongshotManifest.Toml, Mod, "Test", mod.Manifest)));
        foreach (var (path, data) in mod.Files)
        {
            string file = Path.Combine(folder, path);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllBytes(file, data);
        }
        FakeGame.Test(LongshotFactAttribute.Program(), folder, Path.Combine(_root.Path, "cache"), "check");
    }
}
