using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;
using static OcarinaForge.Project.LongshotPackage;

namespace OcarinaForge.Generated;

/// <summary>The doors of dungeons a map adds (<see cref="DungeonDoors"/>), and what their authors said of them.</summary>
internal sealed partial class MapEdits
{
    /// <param name="Part">A building's part, which the building brings with its logic.</param>
    /// <param name="Hash">The game's placement it is a copy of, or zero.</param>
    sealed record DoorNode(string Path, bool Part, string Lock, IReadOnlyList<string> Front, IReadOnlyList<string> Behind, ulong Hash)
    {
        public bool Says => Lock.Length > 0 || Front.Count > 0 || Behind.Count > 0;
    }

    // Every actor's, as which of them are doors is known only with the game's name of each.
    readonly Dictionary<string, DoorNode> _doors = new(StringComparer.Ordinal);

    /// <summary>The flags that open a door's bars, in the author's order.</summary>
    internal static List<string> Barred(Node node, string meta) => Names(node, meta);

    internal static string LockedWith(Node node) => Text(node, DungeonDoors.LockMeta);

    void Doors(string key, Node node, string path, string age) => _doors[key] = new DoorNode(path, node.HasMeta(PrefabPlacer.SourceMeta), LockedWith(node),
        Barred(node, DungeonDoors.FrontMeta), Barred(node, DungeonDoors.BehindMeta), node is Node3D actor ? LongshotExport.PlacementHash(actor, age) : 0);

    /// <summary>The same for an actor whose kind is known: a door of a dungeon needs its logic, and what it is built of is linked to it.</summary>
    public bool Fixed(string key, string actor) => Fixed(key) || DungeonDoors.Is(dump, actor);

    /// <summary>Builds the doors the maps add, in the maps' changes and the additions, and gives their modules. At the same moment as <see cref="TieSwitches"/>.</summary>
    /// <param name="banks">The files of the maps the project has, to find what a copy of the game's door is locked with.</param>
    /// <param name="solid">Told of each piece, for its collision.</param>
    public List<(string Path, byte[] Data)> BuildDoors(string projectDir, IReadOnlyDictionary<string, List<PlacementAddition>> additions,
        IReadOnlyDictionary<uint, string> added, bool current, Func<string, bool> left, IReadOnlyList<string> banks, Action<string, PlacementAddition, string> solid)
    {
        var ties = new List<DoorTie>();
        foreach (var (key, said) in _doors)
        {
            if (!_placed.TryGetValue(key, out var at) || left(at.Bank)) continue;
            string? actor = at.Original?.Gyaml ?? additions.GetValueOrDefault(at.Bank)?.Find(placed => placed.Hash == at.Hash)?.Gyaml;
            if (actor is null || (at.Original is not null && !said.Says) || !DungeonDoors.Is(dump, actor)) continue;
            if (at.Original is not null || said.Part)
            {
                if (said.Says)
                    warnings.Add($"{said.Path}: what it is locked with and its bars are not exported. "
                        + (said.Part ? $"It is a part of a building, which brings the logic the game gave it. Place {actor} by itself from the Game Library, and set this on that one."
                            : "It is one of the game's own doors, which keeps its logic. Set this on a duplicate of it, or on one from the Game Library."));
                continue;
            }
            var kind = DungeonDoors.Of(dump, actor)!;
            var begins = said.Hash == 0 ? null : DungeonDoors.LockOf(dump, banks.OrderBy(bank => bank == at.Bank ? 0 : 1), actor, said.Hash);
            ties.Add(new DoorTie(said.Path, at.Bank, at.Hash, actor)
            {
                Lock = DungeonDoors.LockNamed(said.Lock) ?? begins ?? kind.Begins, Front = said.Front, Behind = said.Behind,
            });
        }
        if (ties.Count == 0) return [];
        if (!current)
        {
            warnings.Add($"{ties.Count} door{(ties.Count == 1 ? " of a dungeon does" : "s of dungeons do")} not open: the Longshot that reads this mods folder is from before mods could have logic of their own.");
            return [];
        }
        var files = DungeonDoorExport.Add(dump, modId, ties, ProjectFlags.Read(projectDir).Flags, added, SwitchTies.NamedIn(projectDir),
            _switches.Values.Select(item => item.TurnsOn).ToHashSet(StringComparer.Ordinal), additions, Bank, solid, warnings);
        DungeonKeys.Check(dump, ties, additions, Banks, warnings);
        return files;
    }
}
