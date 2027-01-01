using OcarinaForge.Import;

namespace OcarinaForge.Project.Tests;

/// <summary>
/// Swords and shields of a made-up game, beside what <see cref="SyntheticItems"/> has: the six one of the author's own can be made from,
/// with numbers of their own, their sheaths, what Link holds up as he gets one, and the squares of the Equipment page. Biggoron's has where it hits from the file it is based on.
/// </summary>
static class SyntheticGear
{
    public const string Kokiri = "Weapon_Sword_Kokiri", Master = "Weapon_Sword_Master", Biggoron = "Weapon_Sword_Biggoron",
        Deku = "Weapon_Shield_Deku", Hylian = "Weapon_Shield_Hylian", Mirror = "Weapon_Shield_Mirror", KokiriSheath = "Weapon_Sheath_Zz", MasterSheath = "Weapon_Sheath_Yy";

    /// <summary>The squares, in the page's order.</summary>
    public const int BiggoronAt = 0, MasterAt = 1, KokiriAt = 2, MirrorAt = 3, HylianAt = 4, DekuAt = 5;

    public static void Write(string dump)
    {
        SyntheticItems.Write(dump);
        string romfs = Path.Combine(dump, "romfs");

        Sword(Kokiri, strength: 1, to: 0.8f, radius: 0.1f, KokiriSheath, based: false);
        Sword(Master, strength: 2, to: 1.1f, radius: 0.1f, MasterSheath, based: false);
        Sword(Biggoron, strength: 4, to: 2f, radius: 0.2f, KokiriSheath, based: true);
        foreach (string sheath in new[] { KokiriSheath, MasterSheath })
            Pack(sheath, new() { ["SheathRef"] = $"Component/SheathParam/{sheath}" }, new() { [$"Component/SheathParam/{sheath}"] = new() { ["Zz"] = 1 } });
        Pack(Deku, new() { ["PouchContentRef"] = "Component/PouchContent/Zz_Deku", ["ShieldRef"] = "Component/ShieldParam/Zz_Deku", ["ChemicalRef"] = "Component/Chemical/Wood", [GroundPickups.AnimationRef] = $"Component/Animation/{Deku}", ["GameParameterTableRef"] = "GameParameter/GameParameterTable/Zz_Deku" }, new()
        {
            ["Component/PouchContent/Zz_Deku"] = [], ["Component/ShieldParam/Zz_Deku"] = Kinds("DekuShield", "CanEat"), ["Component/Chemical/Wood"] = [], [$"Component/Animation/{Deku}"] = [],
            ["GameParameter/GameParameterTable/Zz_Deku"] = new() { ["Components"] = new Dictionary<string, object?> { ["PlayerEquipmentActor"] = "?GameParameter/PlayerEquipmentActor/Zz.bgyml" } },
        });
        // (the two large ones have the mark in another place of their lists)
        Pack(Hylian, new() { ["PouchContentRef"] = "Component/PouchContent/Zz_Hylian", ["ShieldRef"] = "Component/ShieldParam/Zz_Hylian" }, new() { ["Component/PouchContent/Zz_Hylian"] = [], ["Component/ShieldParam/Zz_Hylian"] = Kinds("ForAdult", "HyliaShield") });
        Pack(Mirror, new() { ["PouchContentRef"] = "Component/PouchContent/Zz_Mirror", ["ShieldRef"] = "Component/ShieldParam/Zz_Mirror" }, new() { ["Component/PouchContent/Zz_Mirror"] = new() { ["PouchActor"] = Work(Mirror) }, ["Component/ShieldParam/Zz_Mirror"] = Kinds("Blunt", "ForAdult", "MirrorShield") });

        // What is held up gives the weapon. The Deku one's has no card, and nothing is there for the Master Sword.
        (string Held, string Gives)[] held = [("Item_Sword_Kokiri", Kokiri), ("Item_Sword_Biggoron", Biggoron), ("Item_Shield_Mirror", Mirror), ("TBox_Shield_Hylian", Hylian), ("TBox_Shield_Deku", Deku)];
        foreach (var (thing, gives) in held)
            Pack(thing, new() { ["PouchContentRef"] = $"Component/PouchContent/{thing}", [GroundPickups.AnimationRef] = $"Component/Animation/{thing}" },
                new() { [$"Component/PouchContent/{thing}"] = gives == Deku ? [] : new() { [OwnItemFacter.Card] = true }, [$"Component/Animation/{thing}"] = [] });
        // (it lies and turns: the shield itself has only how it is worn)
        Pack("Obj_Shield_Deku", new() { [GroundPickups.AnimationRef] = "Component/Animation/Obj_Shield_Deku" }, new() { ["Component/Animation/Obj_Shield_Deku"] = [] });

        string[] all = [Kokiri, Master, Biggoron, Deku, Hylian, Mirror];
        Rows("ActorInfo", [.. all.Concat([KokiriSheath, MasterSheath]).Select(actor => (actor, new Dictionary<string, object?> { ["ActorName"] = actor, ["ModelProjectName"] = "Thing", ["FmdbName"] = "Thing" })),
            .. held.Select(thing => (thing.Held, new Dictionary<string, object?> { ["ActorName"] = thing.Gives }))]);
        Rows("PouchActorInfo", [.. held.Select(thing => (thing.Held, Row("Weapon", ("ChildEquipment", Work(thing.Gives))))), (Kokiri, Row("Weapon", ("WeaponType", "SmallSword"), ("EquipmentPerformance", 1))), (Master, Row("Weapon", ("WeaponType", "SmallSword"), ("EquipmentPerformance", 2))),
            (Biggoron, Row("Weapon", ("WeaponType", "LargeSword"), ("EquipmentPerformance", 4), ("BuyingPrice", 150))),
            (Deku, Row("Shield", ("WeaponSubType", "DekuShield,CanEat"), ("BuyingPrice", 40), ("ChildEquipment", Work(Deku)), ("AdultEquipment", Work(Deku)))),
            (Hylian, Row("Shield", ("WeaponSubType", "ForAdult,HyliaShield"))), (Mirror, Row("Shield", ("WeaponSubType", "Blunt,ForAdult,MirrorShield")))]);
        string table = Path.Combine(romfs, OwnItemFacter.Squares.Replace('/', Path.DirectorySeparatorChar));
        var squares = (Dictionary<string, object?>)Byml.Load(File.ReadAllBytes(table))!;
        squares[GearFacter.Page] = new List<object?>
        {
            Square((Biggoron, true, false), ("Weapon_Sword_Zz", true, false)), Square((Master, true, false)), Square((Kokiri, false, true)),
            Square((Mirror, true, false)), Square((Hylian, true, true)), Square((Deku, false, true)), Square(("Armor_Zz", true, true)),
        };
        File.WriteAllBytes(table, BymlWriter.Dump(squares));

        static Dictionary<string, object?> Row(string kind, params (string Key, object? Value)[] more) =>
            more.Concat([("PouchCategory", kind), ("PouchTabCategory", "Equipment")]).ToDictionary(pair => pair.Item1, pair => pair.Item2);

        static Dictionary<string, object?> Square(params (string Actor, bool Grown, bool Young)[] things) => new()
        {
            ["Actor"] = things.Select(thing =>
            {
                var entry = new Dictionary<string, object?> { ["ActorShort"] = thing.Actor };
                if (thing.Grown) entry["IsUsableAdult"] = true;
                if (thing.Young) entry["IsUsableChild"] = true;
                return (object?)entry;
            }).ToList(),
        };

        static Dictionary<string, object?> Kinds(params string[] kinds) => new() { ["SubType"] = kinds.Select(kind => (object?)Murmur3.Hash32(kind)).ToList() };

        static string Work(string actor) => $"Work/Actor/{actor}.engine__actor__ActorParam.gyml";

        static Dictionary<string, object?> At(float z) => new() { ["X"] = 0f, ["Y"] = 0f, ["Z"] = z };

        void Sword(string sword, int strength, float to, float radius, string sheath, bool based)
        {
            string set = $"Phive/ControllerSetParam/{sword}", shape = $"Phive/ShapeParam/{sword}", first = $"Phive/ControllerSetParam/{sword}_Base";
            Dictionary<string, object?> list = new() { ["ShapeNamePathAry"] = new List<object?> { new Dictionary<string, object?> { ["Name"] = "Atk", ["FilePath"] = $"Work/{shape}.gyml" } } };
            var parts = new Dictionary<string, Dictionary<string, object?>>
            {
                [$"Component/PouchContent/{sword}"] = [],
                [$"Component/WeaponParam/{sword}"] = new() { ["BaseAttack"] = strength, ["Range"] = to, ["SheathName"] = Work(sheath), ["SheathTransOffset"] = At(strength) },
                [$"Component/Physics/{sword}"] = new() { ["ControllerSetPath"] = $"Work/{set}.gyml" },
                [set] = based ? new() { ["$parent"] = $"Work/{first}.gyml" } : list,
                [shape] = new() { ["Capsule"] = new List<object?> { new Dictionary<string, object?> { ["CenterA"] = At(0), ["CenterB"] = At(to), ["Radius"] = radius } } },
            };
            if (based) parts[first] = list;
            Pack(sword, new() { ["PouchContentRef"] = $"Component/PouchContent/{sword}", ["WeaponRef"] = $"Component/WeaponParam/{sword}", ["PhysicsRef"] = $"Component/Physics/{sword}" }, parts);
        }

        void Pack(string actor, Dictionary<string, string> components, Dictionary<string, Dictionary<string, object?>> parts)
        {
            components["ModelInfoRef"] = $"Component/ModelInfo/{actor}";
            parts[$"Component/ModelInfo/{actor}"] = new() { ["ModelProjectName"] = "Thing", ["FmdbName"] = "Thing" };
            parts[$"Actor/{actor}.engine__actor__ActorParam"] = new() { ["Components"] = components.ToDictionary(pair => pair.Key, pair => (object?)$"?{pair.Value}.bgyml") };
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
