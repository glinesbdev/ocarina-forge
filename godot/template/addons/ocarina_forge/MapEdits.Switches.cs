using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;
using static OcarinaForge.Project.LongshotPackage;

namespace OcarinaForge.Generated;

/// <summary>What the actors have under "Switches and doors" (<see cref="SwitchTies"/>), read with their map.</summary>
internal sealed partial class MapEdits
{
    /// <param name="Part">A building's part, which goes in the kind of file its game's placement is in.</param>
    sealed record Said(string Path, bool Part, string TurnsOn, IReadOnlyList<string> Waits, bool Lit);

    readonly Dictionary<string, Said> _switches = new(StringComparer.Ordinal);
    HashSet<string> _fixed = new(StringComparer.Ordinal);
    int _fixedFor = -1;

    /// <summary>The flag a node turns on, or empty.</summary>
    internal static string TurnsOn(Node node) => Text(node, SwitchTies.TurnsOnMeta);

    /// <summary>The flags a node waits for, in the author's order.</summary>
    internal static List<string> Waits(Node node) => Names(node, SwitchTies.WaitsMeta);

    /// <summary>The names a node's metadata holds, in the author's order.</summary>
    internal static List<string> Names(Node node, string meta)
    {
        if (!node.HasMeta(meta)) return [];
        var held = node.GetMeta(meta);
        IEnumerable<string> names = held.VariantType switch
        {
            Variant.Type.Array => held.AsGodotArray().Select(item => item.AsString()),
            Variant.Type.PackedStringArray => held.AsStringArray(),
            Variant.Type.String or Variant.Type.StringName => [held.AsString()],
            _ => [],
        };
        return [.. names.Where(name => name.Length > 0).Distinct(StringComparer.Ordinal)];
    }

    /// <summary>A torch that burns from the start.</summary>
    internal static bool Lit(Node node) => node.HasMeta(SwitchTies.LitMeta) && node.GetMeta(SwitchTies.LitMeta).AsBool();

    static string Text(Node node, string meta) =>
        node.HasMeta(meta) && node.GetMeta(meta) is { VariantType: Variant.Type.String or Variant.Type.StringName } held ? held.AsString() : "";

    void Switches(string key, Node node, string path)
    {
        var said = new Said(path, node.HasMeta(PrefabPlacer.SourceMeta), TurnsOn(node), Waits(node), Lit(node));
        if (said.TurnsOn.Length > 0 || said.Waits.Count > 0 || said.Lit) _switches[key] = said;
    }

    /// <summary>
    /// Whether a new actor has to be in its map's static file: only there has an actor logic, and what it is linked to has to be in the
    /// same file.
    /// </summary>
    public bool Fixed(string key)
    {
        if (_switches.Count == 0) return false;
        int read = _switches.Count + _references.Count;
        if (_fixedFor != read)
        {
            _fixedFor = read;
            _fixed = [.. _switches.Keys];
            while (_references.Count(link => !link.Rail && (_fixed.Contains(link.From) ? _fixed.Add(link.To) : _fixed.Contains(link.To) && _fixed.Add(link.From))) > 0) { }
        }
        return _fixed.Contains(key);
    }

    /// <summary>
    /// Puts the logic of the switches and doors in the maps' changes and gives its modules. Once links are known (<see cref="Finish"/>), and
    /// while a new actor still has the name of the game's it is made from.
    /// </summary>
    /// <param name="current">The mod is for a build that takes a mod's own logic files.</param>
    /// <param name="left">Whether a map's file is not in the mod.</param>
    /// <param name="added">The flags the mod adds, by the hash of the name.</param>
    public List<(string Path, byte[] Data)> TieSwitches(string projectDir, IReadOnlyDictionary<string, List<PlacementAddition>> additions,
        IReadOnlyDictionary<uint, string> added, bool current, Func<string, bool> left)
    {
        if (_switches.Count == 0) return [];
        if (!current)
        {
            warnings.Add($"What {_switches.Count} actor{(_switches.Count == 1 ? " has" : "s have")} under Switches and doors is not exported: "
                + "the Longshot that reads this mods folder is from before mods could have logic of their own.");
            return [];
        }
        var ties = new List<SwitchTie>();
        foreach (var (key, said) in _switches)
        {
            if (!_placed.TryGetValue(key, out var at))
            {
                warnings.Add($"{said.Path}: what it has under Switches and doors is not exported, because the actor itself is not.");
                continue;
            }
            if (left(at.Bank)) continue;
            string? actor = at.Original?.Gyaml ?? additions.GetValueOrDefault(at.Bank)?.Find(placed => placed.Hash == at.Hash)?.Gyaml;
            if (actor is null) continue;
            if (said.Part && at.Bank.Contains("_Dynamic.", StringComparison.Ordinal))
            {
                warnings.Add($"{said.Path}: what it has under Switches and doors is not exported. It is a part of a building that goes in the map's "
                    + $"dynamic file, where no actor has logic. Place {actor} by itself from the Game Library, and set this on that one.");
                continue;
            }
            ties.Add(new SwitchTie(said.Path, at.Bank, at.Hash, actor)
            {
                TurnsOn = said.TurnsOn, Waits = said.Waits, Lit = said.Lit,
                Counted = [.. (Banks.GetValueOrDefault(at.Bank)?.Links ?? []).Where(link => link.Hash == at.Hash && !link.Rail).Select(link => link.To)
                    .Concat((at.Original?.SourceRecord?.GetValueOrDefault("Links") as List<object?> ?? []).OfType<Dictionary<string, object?>>()
                        .Select(link => PlacementMap.Hash(link.GetValueOrDefault("Dst")))).Distinct()],
            });
        }
        return SwitchTies.Add(dump, modId, ties, ProjectFlags.Read(projectDir).Flags, added, SwitchTies.NamedIn(projectDir), Bank, warnings);
    }
}
