using System.Buffers.Binary;
using OcarinaForge.Import;

namespace OcarinaForge.Import.Tests;

/// <summary>
/// A synthetic town with one house, in both ages. The house's two meshes stand at (10, 0, 10), turned a quarter turn,
/// so the point (x, z) beside it in its own directions is at (10 + z, 10 - x) in the map.
/// </summary>
public static class PrefabFixture
{
    public const string Child = "Banc/Town/Town_Child";
    public const string ChildDynamic = Child + "_Dynamic.bcett.byml";
    public const string ChildStatic = Child + "_Static.bcett.byml";

    public const ulong Shell = 0x100, Interior = 0x101, Table = 0x102, Door = 0x103, Bed = 0x104, Villager = 0x105,
        Pot = 0x106, Cliff = 0x107, Square = 0x108, Room = 0x109, Anchor = 0x10A, Sleep = 0x10B, Request = 0x10C,
        Beside = 0x10D, Stranger = 0x10E, Moved = 0x10F, Plant = 0x110, Bedside = 0x111,
        Barrel = 0x112, Track = 0x113, Web = 0x114;
    public const ulong BedGroup = 0x900, TownGroup = 0x901, DoorGroup = 0x902;

    public static string Write(string root)
    {
        string dump = SyntheticDump.Write(root);
        Boxes(dump, 111,
            ("Land_Town_House_A_01", (2, 0, -3), (8, 5, 3)),
            ("Land_Town_Interior_A_01", (3, 0, -2), (7, 3, 2)),
            ("Land_Town_Interior_A_02", (-1, 0, -1), (1, 1, 1)),
            ("Land_Town_Cliff_A_01", (-1, 0, -1), (1, 1, 1)),
            ("Land_Town_Square_A_01", (-20, 0, -20), (20, 1, 20)),
            ("Obj_Town_Door_A_01", (0, 0, 0), (1, 2, 1)),
            ("Obj_Common_Bed_A_01", (0, 0, 0), (1, 1, 2)),
            ("Obj_Pot_A_01", (0, 0, 0), (1, 1, 1)),
            ("Land_Town_Barrel_A_01", (0, 0, 0), (1, 1, 1)),
            ("Land_Town_WheelTrack_A_01", (-1, 0, -1), (1, 0.1f, 1)),
            ("Land_SkulltulaGold_SpiderWeb_A_01", (-1, 0, -1), (1, 1, 1)),
            ("Npc_Villager", (0, 0, 0), (1, 2, 1)));
        // An older table, which the newer one replaces.
        Boxes(dump, 110, ("Land_Town_House_A_01", (0, 0, 0), (1, 1, 1)));

        Bank(dump, ChildDynamic,
        [
            Place("Land_Town_House_A_01", Shell, 10, 0, 10, yaw: Math.PI / 2),
            Place("Land_Town_Interior_A_01", Interior, 10, 0, 10, yaw: Math.PI / 2),
            Local("Land_Town_Interior_A_02", Table, 5, 1, 0),
            Local("Obj_Pot_A_01", Pot, 3, 0, 1),
            Local("Land_Town_Cliff_A_01", Cliff, 6, 0, -2),
            Local("Land_Town_Square_A_01", Square, 5, 0, 1),
            // Inside the box only if the house's turn is ignored.
            Place("Land_Town_Interior_A_02", Beside, 15, 1, 10),
            Local("Land_Town_Interior_A_02", Moved, 7, 1, 1),
            // A plant has no model box.
            Local("Land_Town_Plant_A_01", Plant, 3, 0, -1),
            // Against the wall from outside: 2 m past the house's box, which ends at 8.
            Local("Land_Town_Barrel_A_01", Barrel, 10, 0, 0),
            Local("Land_Town_WheelTrack_A_01", Track, 6, 0, 1),
            Local("Land_SkulltulaGold_SpiderWeb_A_01", Web, 7, 2, 0),
        ], []);
        Bank(dump, ChildStatic,
        [
            // With the groups that name them: a group's members are in its own file.
            Local("Obj_Town_Door_A_01", Door, 8.2, 0, 0),
            Local("Obj_Common_Bed_A_01", Bed, 4, 0, 2),
            With(Local("Npc_Villager", Villager, 5, 0, 1),
                ("Links", Links((Anchor, "Reference"), (Sleep, "Reference"), (Stranger, "Reference"))),
                ("Presence", new Dictionary<string, object?> { ["FlagName"] = "Villager_IsHome" }),
                ("Dynamic", new Dictionary<string, object?> { ["Mood"] = 1 })),
            Local("IndoorAreaBox", Room, 5, 0, 0),
            Local("AnchorAction1", Anchor, 4, 0, 0),
            Place("AnchorSleep", Sleep, 40, 0, 40),
            With(Local("EventRequestActor", Request, 4, 2, 2),
                ("Links", Links((Bed, "Reference"), (Bedside, "Reference")))),
            Place("StartPos", Bedside, 50, 0, 50),
            With(Place("Npc_Villager", Stranger, 60, 0, 60), ("Links", Links((Door, "Reference")))),
        ],
        [
            Group(BedGroup, "Common_BedSet", Bed, Request),
            WithModule(Group(TownGroup, "Town_Common", Room, Stranger)),
            // A rule of this town's for its door alone.
            Group(DoorGroup, "Logic/Module/Town_ShutDoor/Town_ShutDoor_1a.logic.module.ain", Door),
        ]);
        // As an adult, the table stands where it did and the other one has gone elsewhere.
        Bank(dump, "Banc/Town/Town_Adult_Dynamic.bcett.byml",
        [
            Place("Land_Town_House_A_01", 0x200, 10, 0, 10, yaw: Math.PI / 2),
            Place("Land_Town_Interior_A_01", 0x201, 10, 0, 10, yaw: Math.PI / 2),
            Local("Land_Town_Interior_A_02", 0x202, 5.1, 1, 0),
            Local("Land_Town_Interior_A_02", 0x203, 7, 1, -1),
        ], []);
        Collision(dump, "Town/Town_Child.Nin_Ounce_NVN2.bphsc", Shell, Table);
        return dump;
    }

    /// <summary>A placement at a point beside the house, in the house's own directions.</summary>
    static Dictionary<string, object?> Local(string actor, ulong hash, double x, double y, double z) =>
        Place(actor, hash, 10 + z, y, 10 - x);

    static Dictionary<string, object?> Place(string actor, ulong hash, double x, double y, double z,
        double yaw = 0) => new()
    {
        ["Gyaml"] = actor, ["Hash"] = new BymlU64(hash),
        ["Translate"] = new List<object?> { (float)x, (float)y, (float)z },
        ["Rotate"] = new List<object?> { 0f, (float)yaw, 0f },
    };

    static Dictionary<string, object?> With(Dictionary<string, object?> actor,
        params (string Key, object? Value)[] values)
    {
        foreach (var (key, value) in values) actor[key] = value;
        return actor;
    }

    static List<object?> Links(params (ulong To, string Name)[] links) => links
        .Select(link => (object?)new Dictionary<string, object?>
        {
            ["Dst"] = new BymlU64(link.To), ["Name"] = link.Name,
        }).ToList();

    static Dictionary<string, object?> Group(ulong hash, string logic, params ulong[] members) => new()
    {
        ["Hash"] = new BymlU64(hash), ["Logic"] = logic,
        ["References"] = members.Select(member => (object?)new Dictionary<string, object?>
        {
            ["Reference"] = new BymlU64(member),
        }).ToList(),
    };

    /// <summary>The number of the module inside the town's group: small, as some of the game's are.</summary>
    public const ulong TownModule = 0x4c41aba686208b63;

    static Dictionary<string, object?> WithModule(Dictionary<string, object?> group)
    {
        ((List<object?>)group["References"]!).Insert(1, new Dictionary<string, object?>
        {
            ["Id"] = "AiGroup", ["InstanceName"] = "Town_Warp_1a_2b",
            ["Logic"] = "Logic/Module/Town_Warp/Town_Warp_1a.logic.module.ain", ["Path"] = "_1/AiGroup",
            ["Reference"] = new BymlU64(TownModule),
        });
        return group;
    }

    public static void Bank(string dump, string path, List<Dictionary<string, object?>> actors,
        List<Dictionary<string, object?>> groups)
    {
        string file = Path.Combine(dump, "romfs", path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllBytes(file, BymlWriter.Dump(new Dictionary<string, object?>
        {
            ["Actors"] = actors.Cast<object?>().ToList(),
            ["AiGroups"] = groups.Cast<object?>().ToList(),
        }));
    }

    static void Boxes(string dump, int version,
        params (string Actor, (float X, float Y, float Z) Min, (float X, float Y, float Z) Max)[] rows)
    {
        string file = Path.Combine(dump, "romfs", "RSDB", $"ActorInfo.Product.{version}.rstbl.byml");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllBytes(file, BymlWriter.Dump(rows.Select(row => (object?)new Dictionary<string, object?>
        {
            ["__RowId"] = row.Actor, ["ModelAabbMin"] = Corner(row.Min), ["ModelAabbMax"] = Corner(row.Max),
        }).ToList()));

        static Dictionary<string, object?> Corner((float X, float Y, float Z) at) =>
            new() { ["X"] = at.X, ["Y"] = at.Y, ["Z"] = at.Z };
    }

    /// <summary>A collision file that holds only the actor table, with a body for each placement.</summary>
    static void Collision(string dump, string path, params ulong[] solid)
    {
        var data = new byte[0x30 + solid.Length * 0x20];
        "Phive\0"u8.CopyTo(data);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(0x10), 0x30);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(0x14), (uint)data.Length);
        for (int i = 0; i < solid.Length; i++)
            BinaryPrimitives.WriteUInt64LittleEndian(data.AsSpan(0x38 + i * 0x20), solid[i]);
        string file = Path.Combine(dump, "romfs", "Phive", "StaticCompoundBody", path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllBytes(file, data);
    }
}
