using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>
/// Where an exit can lead: the game's maps and the project's own, the start points of each, and the scenes the game plays
/// as Link arrives. Read once from the dump and kept.
/// </summary>
public sealed class NewExitChoices
{
    readonly DumpFolder _dump;
    readonly HashSet<string> _game;
    readonly Dictionary<string, string> _own;
    readonly Dictionary<string, IReadOnlySet<string>> _starts = new(StringComparer.Ordinal);
    IReadOnlyList<string>? _arrivals;

    /// <param name="own">The project's new maps.</param>
    public NewExitChoices(DumpFolder dump, IEnumerable<NewMapEntry> own)
    {
        _dump = dump;
        _own = own.ToDictionary(entry => entry.Name, entry => entry.From, StringComparer.Ordinal);
        _game = GameMapTable.Names(dump).Where(name => !_own.ContainsKey(name)).ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>The maps an exit can lead to for Link as a child or as an adult, by heading.</summary>
    /// <param name="age"><c>child</c> or <c>adult</c>: a map of the other age alone is left out.</param>
    public IReadOnlyList<(string Heading, IReadOnlyList<string> Values)> Maps(string age)
    {
        string other = age == "child" ? "Adult" : "Child";
        return
        [
            ("Your maps", Fit(_own.Keys)),
            // (a test map or a dream's stage is no place to walk to)
            ("The game's maps", Fit(_game.Where(NewMaps.Copyable))),
        ];

        IReadOnlyList<string> Fit(IEnumerable<string> names) =>
            [.. names.Where(name => !name.Split('_').Contains(other)).Order(StringComparer.Ordinal)];
    }

    /// <summary>The names of a map's start points, the project's added ones too.</summary>
    /// <param name="added">The start points the project adds, by map.</param>
    public IReadOnlySet<string> StartPoints(string map, Func<string, IEnumerable<string>>? added = null)
    {
        if (!_starts.TryGetValue(map, out var found))
            _starts.Add(map, found = StartTable.Names(_dump, _own.GetValueOrDefault(map, map))
                .Where(name => name.Length > 0).ToHashSet(StringComparer.Ordinal));
        return added is null ? found : found.Concat(added(map)).ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>
    /// The scenes the game's exits play as Link arrives, the plain one first, then the most used. Reads every map's file
    /// the first time.
    /// </summary>
    public IReadOnlyList<string> Arrivals()
    {
        if (_arrivals is not null) return _arrivals;
        var uses = new Dictionary<string, int>(StringComparer.Ordinal);
        string banc = Path.Combine(_dump.Romfs, "Banc");
        foreach (string file in Directory.Exists(banc)
            // Every one of the game's exits stands in a static file.
            ? Directory.EnumerateFiles(banc, "*_Static.bcett.byml*", SearchOption.AllDirectories) : [])
        {
            object? document;
            try { document = _dump.ReadByml(Path.GetRelativePath(_dump.Romfs, file).Replace('\\', '/')); }
            catch (ImportException) { continue; }
            foreach (var exit in ActorList.Read(document, "static").Where(MapGroups.IsExit))
                if (PlacementParameters.Of(exit)?.GetValueOrDefault(NewExits.Arrive) is string { Length: > 0 } name)
                    uses[name] = uses.GetValueOrDefault(name) + 1;
        }
        uses.Remove(NewExits.PlainArrive);
        return _arrivals = [NewExits.PlainArrive, .. uses.OrderByDescending(pair => pair.Value)
            .ThenBy(pair => pair.Key, StringComparer.Ordinal).Select(pair => pair.Key)];
    }

    /// <summary>
    /// The map an exit leads to for Link of the other age when it leads to this one: the same place at that age, or the same
    /// map when it has no age. Every exit of the game's names both. Null when there is none.
    /// </summary>
    public string? OtherAge(string map)
    {
        var parts = map.Split('_');
        if (!parts.Contains("Child") && !parts.Contains("Adult")) return map;
        string other = string.Join('_', parts.Select(part => part switch { "Child" => "Adult", "Adult" => "Child", _ => part }));
        return _game.Contains(other) || _own.ContainsKey(other) ? other : null;
    }

    /// <summary>What is wrong with where an exit leads, a sentence each.</summary>
    /// <param name="settings">The exit's settings.</param>
    public IReadOnlyList<string> Problems(IReadOnlyDictionary<string, object?> settings,
        Func<string, IEnumerable<string>>? added = null)
    {
        var problems = new List<string>();
        string start = Text(NewExits.StartPoint);
        var maps = new[] { (Key: NewExits.ChildMap, Age: "child"), (Key: NewExits.AdultMap, Age: "adult") }
            .Select(item => (Map: Text(item.Key), item.Age)).ToList();
        foreach (var (map, age) in maps)
        {
            if (map.Length == 0) problems.Add($"It leads nowhere for Link as {(age == "child" ? "a child" : "an adult")}.");
            // Without the map table there is nothing to compare with.
            else if (_game.Count > 0 && !_game.Contains(map) && !_own.ContainsKey(map))
                problems.Add($"There is no map named {map}, in the game or in this project.");
        }
        foreach (string map in maps.Select(item => item.Map).Where(map => _game.Contains(map) || _own.ContainsKey(map)).Distinct())
        {
            var names = StartPoints(map, added);
            if (start.Length == 0) problems.Add($"No start point is chosen in {map}, so where Link arrives there is not known.");
            else if (names.Count > 0 && !names.Contains(start)) problems.Add($"{map} has no start point named {start}.");
        }
        return problems;

        string Text(string key) => settings.GetValueOrDefault(key) as string ?? "";
    }
}
