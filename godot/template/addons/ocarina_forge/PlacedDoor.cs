using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>A door of a dungeon the open scene adds, with what its author said of it.</summary>
/// <param name="Actor">Its kind, by the game's name.</param>
internal sealed record PlacedDoor(Node3D Node, string Actor, DoorKind Kind, DoorLock Lock)
{
    public List<string> Front { get; } = MapEdits.Barred(Node, DungeonDoors.FrontMeta);
    public List<string> Behind { get; } = MapEdits.Barred(Node, DungeonDoors.BehindMeta);

    /// <summary>How it is built, or null for a kind Forge does not build.</summary>
    public DoorPlan? Plan => !Kind.Offered ? null : DungeonDoors.Plan(Kind, Actor, Lock, Behind.Count > 0 && DungeonDoors.OneSide(Kind, Lock) ? [] : Front, Behind);

    /// <summary>The middle of its opening on the floor, from its own point: a door on hinges has that at the hinge.</summary>
    public Vector3 Middle => Plan?.Parts.FirstOrDefault(part => part.Role == "wall") is { } wall ? new(wall.At[0], wall.At[1], wall.At[2]) : Vector3.Zero;

    /// <summary>The door an actor is, or null when it is none, or when the game or a building brings it.</summary>
    public static PlacedDoor? Of(PlacedActor actor, ActorMaps maps)
    {
        if (!actor.New || actor.Node is not Node3D node || node.HasMeta(PrefabPlacer.SourceMeta) || DungeonDoors.Of(maps.Dump, actor.Gyaml) is not { } kind) return null;
        return new PlacedDoor(node, actor.Gyaml, kind, DungeonDoors.LockNamed(MapEdits.LockedWith(node)) ?? LockOfGame(actor, maps) ?? kind.Begins);
    }

    /// <summary>What the game's door is locked with that an actor is, or is a copy of. Null for any other.</summary>
    public static DoorLock? LockOfGame(PlacedActor actor, ActorMaps? maps) => maps is null || actor.Placement(actor.Ages[0]) is not { } placement || !DungeonDoors.Is(maps.Dump, actor.Gyaml) ? null
        : DungeonDoors.LockOf(maps.Dump, [placement.Source], actor.Gyaml, placement.Hash);

    /// <summary>The doors a scene adds. Only what is named as the game names its doors is looked at closer.</summary>
    public static List<PlacedDoor> In(Node scene)
    {
        var nodes = new PlacedInScene(scene);
        var named = nodes.All.Where(node => Named(NameOf(node))).ToList();
        if (named.Count == 0 || ActorInspectorData.Maps(out _) is not { } maps || maps.SourcesOf(scene) is null) return [];
        return [.. named.Select(node => Of(new PlacedActor(node, maps, nodes), maps)).OfType<PlacedDoor>()];
    }

    /// <summary>How many doors of a scene a small key opens, the game's own among them, and how many small keys there are to find in it.</summary>
    public static (int Doors, int Keys) Count(Node scene, ActorMaps maps)
    {
        int doors = 0, keys = 0;
        var nodes = new PlacedInScene(scene);
        foreach (var node in nodes.All)
        {
            string name = NameOf(node);
            if (Named(name))
            {
                var actor = new PlacedActor(node, maps, nodes);
                if ((Of(actor, maps)?.Lock ?? (actor.New ? null : LockOfGame(actor, maps))) == DoorLock.SmallKey) doors++;
            }
            else if (DungeonKeys.IsSmall(name)) keys++;
            else if (DropContents.IsChest(name) || node.HasMeta(MapEdits.ParametersMeta) || node.HasMeta(MapEdits.AgeParametersMeta("child")) || node.HasMeta(MapEdits.AgeParametersMeta("adult")))
            {
                var actor = new PlacedActor(node, maps, nodes);
                if (DungeonKeys.IsSmall(actor.Held(actor.Ages[0]).GetValueOrDefault(DropContents.Actor) as string)) keys++;
            }
        }
        return (doors, keys);
    }

    static string NameOf(Node node) => PlacedActor.OwnOf(node)?.From ?? node.SceneFilePath.GetFile().GetBaseName();

    /// <summary>Every door of a dungeon is called one of these, and to read each actor's files to know would take long in a large map.</summary>
    static bool Named(string actor) => actor.Contains("Door", StringComparison.Ordinal) || actor.Contains("Shutter", StringComparison.Ordinal);
}
