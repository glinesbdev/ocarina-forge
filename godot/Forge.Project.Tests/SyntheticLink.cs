using OcarinaForge.Import;

namespace OcarinaForge.Project.Tests;

/// <summary>
/// Link of a made-up game, young and grown-up, each with a few other figures of his that have the same model, and the two tunics beside
/// what <see cref="SyntheticGear"/> has: as he wears them, as they lie, and as a shop sells them. Each model has two pictures.
/// </summary>
static class SyntheticLink
{
    public const string Cloth = "Angin_Tile_A_Alb", Dark = "Angin_Tile_A_Dark_Alb", Hair = "Mt_Hair_Zz_Alb",
        GoronCloth = "Mt_Angin_Armor_Adult_Goron_Alb", ZoraCloth = "Mt_Angin_Armor_Adult_Zora_Alb", Inner = "Mt_Inner_Zz_Alb";

    /// <summary>The squares of the Equipment page that the tunics are in.</summary>
    public const int ZoraAt = 7, GoronAt = 8, NormalAt = 9;

    public static void Write(string dump)
    {
        string romfs = Path.Combine(dump, "romfs");

        // (two of his have a model of their own, and the cap of the opening has only the darker cloth)
        Model("Player_Child", [Cloth, Dark], "Root", "Arm");
        Model("Player_Child_Op", [Cloth, Dark], "Root", "Arm");
        Model("Dm_Obj_ChildHat_A_01", [Dark], "Root");
        Model("Player_Adult", [Cloth, Hair], "Root", "Arm");
        Model("Player_Adult_Dark", [Hair], "Root", "Arm");
        Model("Npc_Mido", [Cloth, Hair], "Root");
        (string Actor, string Model)[] figures = [("Player_Child", "Player_Child"), ("PouchPlayer_Child", "Player_Child"), ("Dm_Player_Child_Op", "Player_Child_Op"), ("Dm_Obj_ChildHat_A_01", "Dm_Obj_ChildHat_A_01"),
            ("Player_Adult", "Player_Adult"), ("PouchPlayer_Adult", "Player_Adult"), ("Player_Base", "Player_Adult"), ("Player_Adult_Dark", "Player_Adult_Dark"), ("Npc_Mido", "Npc_Mido")];
        foreach (var (actor, model) in figures) Pack(actor, model, [], []);
        Rows("ActorInfo", [.. figures.Select(figure => (figure.Actor, Info(figure.Actor, figure.Model)))]);

        foreach (var (kind, cloth, effect) in new[] { ("Goron", GoronCloth, "HeatResistant"), ("Zora", ZoraCloth, "UnderwaterBreathing") })
        {
            string worn = $"Armor_Adult_{kind}", lies = $"Obj_Armor_{kind}", sold = $"Shop_Armor_{kind}";
            Model(worn, [cloth, Inner], "Root");
            Model(lies, [cloth], "Root");
            Pack(worn, worn, new() { ["PouchContentRef"] = $"Component/PouchContent/{worn}", ["ArmorRef"] = $"Component/ArmorParam/{worn}" }, new()
            {
                [$"Component/PouchContent/{worn}"] = new() { ["PouchActor"] = "" },
                [$"Component/ArmorParam/{worn}"] = new()
                {
                    ["ArmorEffect"] = new List<object?> { new BymlU32(Murmur3.Hash32("CanEat")), new BymlU32(Murmur3.Hash32(effect)) },
                    ["HiddenMaterialGroupList"] = new List<object?> { Group($"G_{kind}_Glove"), Group($"G_{kind}_Boots") }, ["HideMaterialGroupNameList"] = new List<object?> { "G_Cloth" },
                },
            });
            Pack(lies, lies, new() { ["PouchContentRef"] = $"Component/PouchContent/{lies}", [GroundPickups.AnimationRef] = $"Component/Animation/{lies}", ["GameParameterTableRef"] = $"GameParameter/GameParameterTable/{lies}" }, new()
            {
                [$"Component/PouchContent/{lies}"] = new() { [OwnItemFacter.Card] = true }, [$"Component/Animation/{lies}"] = [],
                [$"GameParameter/GameParameterTable/{lies}"] = new() { ["Components"] = new Dictionary<string, object?> { ["PlayerEquipmentActor"] = "?GameParameter/PlayerEquipmentActor/Zz.bgyml" } },
            });
            Pack(sold, lies, [], []);
            Rows("ActorInfo", (worn, Info(worn, worn)), (lies, Info(worn, lies)), (sold, Info(worn, lies)));
            Rows("PouchActorInfo", (worn, Row(("PouchCategory", "Armor"), ("ArmorEffectType", effect), ("BuyingPrice", 300))), (lies, Row(("PouchCategory", "Armor"), ("AdultEquipment", Work(worn)))), (sold, Row(("BuyingPrice", 300))));
        }

        string table = Path.Combine(romfs, OwnItemFacter.Squares.Replace('/', Path.DirectorySeparatorChar));
        var squares = (Dictionary<string, object?>)Byml.Load(File.ReadAllBytes(table))!;
        ((List<object?>)squares[GearFacter.Page]!).AddRange([Square("Armor_Adult_Zora"), Square("Armor_Adult_Goron"), Square("Armor_Adult_Normal")]);
        File.WriteAllBytes(table, BymlWriter.Dump(squares));

        static Dictionary<string, object?> Square(string actor) => new() { ["Actor"] = new List<object?> { new Dictionary<string, object?> { ["ActorShort"] = actor, ["IsUsableAdult"] = true } } };
        static Dictionary<string, object?> Group(string name) => new() { ["GroupName"] = name, ["Zz"] = 1 };
        static Dictionary<string, object?> Row(params (string Key, object? Value)[] more) => more.Append(("PouchTabCategory", "Equipment")).ToDictionary(pair => pair.Item1, pair => pair.Item2);
        static Dictionary<string, object?> Info(string named, string model) => new() { ["ActorName"] = named, ["ModelProjectName"] = model, ["FmdbName"] = model };
        static string Work(string actor) => $"Work/Actor/{actor}.engine__actor__ActorParam.gyml";

        void Model(string model, string[] textures, params string[] bones) => File.WriteAllBytes(Path.Combine(romfs, "Model", $"{model}.{model}.bfres"), GoldenExportFixture.Rigged(model, textures, bones));

        void Pack(string actor, string model, Dictionary<string, string> components, Dictionary<string, Dictionary<string, object?>> parts)
        {
            components["ModelInfoRef"] = $"Component/ModelInfo/{actor}";
            parts[$"Component/ModelInfo/{actor}"] = new() { ["ModelProjectName"] = model, ["FmdbName"] = model };
            parts[$"Actor/{actor}.engine__actor__ActorParam"] = new() { ["Components"] = components.ToDictionary(pair => pair.Key, pair => (object?)$"?{pair.Value}.bgyml") };
            // (the two that are played are made from one more, and have its file in their packs)
            if (actor is "Player_Child" or "Player_Adult") parts["Actor/Player_Base.engine__actor__ActorParam"] = new() { ["Components"] = new Dictionary<string, object?>() };
            string file = Path.Combine(romfs, "Pack", "Actor", $"{actor}.pack.zs");
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllBytes(file, ZstdFrames.Compress(SarcArchive.Pack(parts.ToDictionary(part => part.Key + ".bgyml", part => BymlWriter.Dump(part.Value)))));
        }

        void Rows(string name, params (string Actor, Dictionary<string, object?> Row)[] rows)
        {
            string file = Directory.EnumerateFiles(Path.Combine(romfs, "RSDB"), $"{name}.Product.*").MinBy(found => found.Length)!, path = Path.GetRelativePath(romfs, file).Replace('\\', '/');
            var all = (List<object?>)DumpFolder.Open(dump).ReadByml(path)!;
            all.AddRange(rows.Select(row => (object?)new Dictionary<string, object?>(row.Row) { ["__RowId"] = row.Actor }));
            File.WriteAllBytes(file, path.EndsWith(".zs", StringComparison.Ordinal) ? ZstdFrames.Compress(BymlWriter.Dump(all)) : BymlWriter.Dump(all));
        }
    }
}
