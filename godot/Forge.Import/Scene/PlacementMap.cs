namespace OcarinaForge.Import;

/// <summary>A placement and the file that holds it.</summary>
public sealed record MapPlacement(string Bank, ActorPlacement Actor);

/// <summary>A group of a placement file that ties placements to a logic module (<c>AiGroups</c>).</summary>
/// <param name="Members">The placements it names.</param>
public sealed record LogicGroup(string Bank, ulong Hash, string Logic, IReadOnlyList<ulong> Members)
{
    /// <summary>The logic modules it holds besides its placements, each by its own logic's name.</summary>
    public IReadOnlyList<string> Modules { get; init; } = [];
}

/// <summary>One map in one age: the placements and logic groups of its static and dynamic files.</summary>
/// <param name="Name">The path both files share, such as <c>Banc/Market/Market_Child</c>.</param>
/// <param name="Baked">The placements with collision baked into the map.</param>
public sealed record PlacementMap(string Name, IReadOnlyList<MapPlacement> Placements,
    IReadOnlyList<LogicGroup> Groups, IReadOnlySet<ulong> Baked)
{
    static readonly string[] Kinds = ["_Static", "_Dynamic"];

    /// <summary>The same map in the other age, as <see cref="Name"/> spells it, or null for a map without ages.</summary>
    public string? OtherAge => Name.EndsWith("_Child", StringComparison.Ordinal) ? Name[..^6] + "_Adult"
        : Name.EndsWith("_Adult", StringComparison.Ordinal) ? Name[..^6] + "_Child" : null;

    /// <summary><c>child</c>, <c>adult</c>, or empty.</summary>
    public string Age => Name.EndsWith("_Child", StringComparison.Ordinal) ? "child"
        : Name.EndsWith("_Adult", StringComparison.Ordinal) ? "adult" : "";

    /// <summary>
    /// The name of the map a text means: one of its placement files, the path they share, or that path's last part,
    /// such as <c>Market_Child</c>.
    /// </summary>
    public static string NameOf(string text)
    {
        string name = text.Replace('\\', '/');
        int end = name.IndexOf(".bcett", StringComparison.Ordinal);
        if (end >= 0) name = name[..end];
        foreach (string kind in Kinds)
            if (name.EndsWith(kind, StringComparison.Ordinal)) name = name[..^kind.Length];
        if (name.Contains('/')) return name;
        // The folder is the name without its age.
        string folder = name;
        foreach (string age in new[] { "_Child", "_Adult" })
        {
            int at = folder.IndexOf(age, StringComparison.Ordinal);
            if (at > 0) folder = folder[..at];
        }
        return $"Banc/{folder}/{name}";
    }

    public static bool Exists(DumpFolder dump, string map) => Files(dump, NameOf(map)).Any();

    public static PlacementMap Load(DumpFolder dump, string map)
    {
        string name = NameOf(map);
        var placements = new List<MapPlacement>();
        var groups = new List<LogicGroup>();
        var baked = new HashSet<ulong>();
        foreach (string bank in Files(dump, name))
        {
            var document = dump.ReadByml(bank);
            placements.AddRange(ActorList.Read(document, bank.Contains("_Dynamic.", StringComparison.Ordinal)
                ? "dynamic" : "static").Select(actor => new MapPlacement(bank, actor)));
            groups.AddRange(ReadGroups(document, bank));
            baked.UnionWith(BakedCollision.Placements(dump, bank));
        }
        if (placements.Count == 0) throw new ImportException($"the dump has no placements for the map {name}");
        return new PlacementMap(name, placements, groups, baked);
    }

    /// <summary>The logic groups of a map's static and dynamic files, without reading its placements.</summary>
    public static IReadOnlyList<LogicGroup> GroupsOf(DumpFolder dump, string map)
    {
        string name = NameOf(map);
        return [.. Files(dump, name).SelectMany(bank => ReadGroups(dump.ReadByml(bank), bank))];
    }

    static IEnumerable<string> Files(DumpFolder dump, string name) => Kinds
        .Select(kind => new[] { $"{name}{kind}.bcett.byml.zs", $"{name}{kind}.bcett.byml" }.FirstOrDefault(dump.Exists))
        .OfType<string>();

    /// <summary>The logic groups a placement file holds.</summary>
    public static IEnumerable<LogicGroup> ReadGroups(object? document, string bank)
    {
        if (document is not Dictionary<string, object?> root
            || root.GetValueOrDefault("AiGroups") is not List<object?> groups) yield break;
        foreach (var group in groups.OfType<Dictionary<string, object?>>())
        {
            var references = (group.GetValueOrDefault("References") as List<object?> ?? [])
                .OfType<Dictionary<string, object?>>().ToList();
            var members = references.Where(reference => !IsModule(reference))
                .Select(reference => Hash(reference.GetValueOrDefault("Reference")))
                .Where(hash => hash != 0).ToList();
            yield return new LogicGroup(bank, Hash(group.GetValueOrDefault("Hash")),
                group.GetValueOrDefault("Logic") as string ?? "", members)
            {
                Modules = references.Where(IsModule).Select(reference => (string)reference["Logic"]!).ToList(),
            };
        }
    }

    /// <summary>
    /// Whether a group's reference is a logic module inside the group, such as a boss room's warp, and not one of its
    /// placements. Its number names the module alone (<c>docs/formats/buildings-and-logic-groups.md</c>, "Sub-modules").
    /// </summary>
    public static bool IsModule(IReadOnlyDictionary<string, object?> reference) =>
        reference.GetValueOrDefault("Logic") is string;

    /// <summary>A placement or rail hash as a file writes it, or zero.</summary>
    public static ulong Hash(object? value) => value switch
    {
        BymlU64 number => number.Value,
        long number => unchecked((ulong)number),
        int number => unchecked((uint)number),
        Dictionary<string, object?> wrapped => Hash(wrapped.GetValueOrDefault("Value")),
        _ => 0,
    };
}
