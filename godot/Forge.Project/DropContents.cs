using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>
/// What the game's placements drop or hold: every value of the parameters that set it, which kinds of actor use
/// them, and the scene a chest plays for what it holds.
/// </summary>
public sealed class DropContents
{
    /// <summary>The one actor a chest holds, or a pot or rock drops.</summary>
    public const string Actor = "Drop__DropActor";

    /// <summary>The table a pot, plant or enemy picks its drop from.</summary>
    public const string Table = "Drop__DropTable";

    /// <summary>The scene a chest plays as it is opened, made for the one item it holds.</summary>
    public const string Scene = "GetEventName";

    /// <summary>The parameters that choose what an actor holds, in the order a picker shows them.</summary>
    public static readonly IReadOnlyList<string> Keys = [Actor, Table];

    // How often each value is used, for each key, by each kind of actor.
    readonly Dictionary<string, Dictionary<string, Dictionary<string, int>>> _uses = new(StringComparer.Ordinal);
    // How often each scene is played for each item.
    readonly Dictionary<string, Dictionary<string, int>> _scenes = new(StringComparer.Ordinal);
    readonly HashSet<string> _withScenes = new(StringComparer.Ordinal);
    // The game's pickups: actors with a row of their own in the pouch's table.
    List<string> _pickups = [];

    /// <summary>Reads every placement file of the game's maps under <c>Banc/</c>.</summary>
    public static DropContents Read(DumpFolder dump)
    {
        string banc = Path.Combine(dump.Romfs, "Banc");
        var files = Directory.Exists(banc)
            ? Directory.EnumerateFiles(banc, "*.bcett.byml.zs", SearchOption.AllDirectories)
                .Select(path => Path.GetRelativePath(dump.Romfs, path).Replace('\\', '/'))
                .Order(StringComparer.Ordinal)
            : Enumerable.Empty<string>();
        var found = Of(files.SelectMany(file => ActorList.Read(dump.ReadByml(file), file)));
        found._pickups = [.. GroundPickups.PouchRows(dump).Keys
            // (Obj_Item_Base: the base every pickup copies, with no model and nothing to give)
            .Where(actor => actor.StartsWith("Obj_", StringComparison.Ordinal) && actor != "Obj_Item_Base"
                && (dump.Exists($"Pack/Actor/{actor}.pack.zs") || dump.Exists($"Pack/Actor/{actor}.pack")))
            .Order(StringComparer.Ordinal)];
        return found;
    }

    /// <summary>The same, with these actors as the game's pickups (<see cref="Pickups"/>).</summary>
    public DropContents WithPickups(IEnumerable<string> pickups)
    {
        _pickups = [.. pickups.Order(StringComparer.Ordinal)];
        return this;
    }

    /// <summary>
    /// The game's pickups no placement drops, for an actor that is no chest to drop: each actor with a row of its own in
    /// the pouch's table (<c>Obj_Token_Gold</c>, which a Gold Skulltula gives through its own behaviour, never a
    /// placement's <c>Drop__DropActor</c>). Empty for a chest, which hands over items, and for other keys.
    /// </summary>
    public IReadOnlyList<string> Pickups(string gyaml, string key)
    {
        if (key != Actor || IsChest(gyaml)) return [];
        var shown = (_uses.GetValueOrDefault(key) ?? []).Values.SelectMany(values => values.Keys)
            .ToHashSet(StringComparer.Ordinal);
        return [.. _pickups.Where(pickup => !shown.Contains(pickup))];
    }

    public static DropContents Of(IEnumerable<ActorPlacement> placements)
    {
        var found = new DropContents();
        foreach (var placement in placements)
        {
            if (PlacementParameters.Of(placement) is not { } parameters) continue;
            foreach (string key in Keys)
                if (parameters.GetValueOrDefault(key) is string value && value.Length > 0)
                    Count(Kinds(found._uses, key), placement.Gyaml, value);
            if (parameters.GetValueOrDefault(Scene) is string scene && scene.Length > 0)
            {
                found._withScenes.Add(placement.Gyaml);
                if (parameters.GetValueOrDefault(Actor) is string item && item.Length > 0)
                    Count(found._scenes, item, scene);
            }
        }
        return found;

        static Dictionary<string, Dictionary<string, int>> Kinds(
            Dictionary<string, Dictionary<string, Dictionary<string, int>>> uses, string key) =>
            uses.TryGetValue(key, out var kinds) ? kinds : uses[key] = new(StringComparer.Ordinal);
    }

    static void Count(Dictionary<string, Dictionary<string, int>> counts, string of, string value)
    {
        if (!counts.TryGetValue(of, out var values)) counts[of] = values = new(StringComparer.Ordinal);
        values[value] = values.GetValueOrDefault(value) + 1;
    }

    /// <summary>
    /// The keys an actor of this kind sets in the game, and any of them its own parameters have, in the order of
    /// <see cref="Keys"/>.
    /// </summary>
    public IReadOnlyList<string> KeysOf(string gyaml, IReadOnlyDictionary<string, object?>? parameters) =>
        [.. Keys.Where(key => (_uses.GetValueOrDefault(key)?.ContainsKey(gyaml) ?? false)
            || (parameters?.ContainsKey(key) ?? false))];

    /// <summary>
    /// The values of a key: first those actors of this kind use in the game, then those of other kinds, each the
    /// most used first.
    /// </summary>
    public (IReadOnlyList<string> Own, IReadOnlyList<string> Others) Choices(string gyaml, string key)
    {
        var kinds = _uses.GetValueOrDefault(key);
        if (kinds is null) return ([], []);
        var own = Ranked(kinds.GetValueOrDefault(gyaml) ?? new Dictionary<string, int>());
        var all = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var values in kinds.Values)
            foreach (var (value, count) in values) all[value] = all.GetValueOrDefault(value) + count;
        var mine = own.ToHashSet(StringComparer.Ordinal);
        // What only chests hold is offered to droppers too: the export drops a pickup of it (GroundPickups).
        return (own, [.. Ranked(all).Where(value => !mine.Contains(value))]);

        static List<string> Ranked(Dictionary<string, int> counts) => [.. counts
            .OrderByDescending(pair => pair.Value).ThenBy(pair => pair.Key, StringComparer.Ordinal)
            .Select(pair => pair.Key)];
    }

    /// <summary>Whether actors of this kind are chests, which hand over what they hold with a get scene.</summary>
    public static bool IsChest(string gyaml) => gyaml.Contains("TBox", StringComparison.OrdinalIgnoreCase);

    /// <summary>The kinds of chest that hold an item in the game, the most used first. Empty for one no chest holds.</summary>
    public IReadOnlyList<string> ChestsOf(string item) => [.. (_uses.GetValueOrDefault(Actor) ?? []).Where(kind => IsChest(kind.Key) && kind.Value.ContainsKey(item))
        .OrderByDescending(kind => kind.Value[item]).ThenBy(kind => kind.Key, StringComparer.Ordinal).Select(kind => kind.Key)];

    /// <summary>Whether actors of this kind play a scene for what they hold, as the game's chests do.</summary>
    public bool PlaysScenes(string gyaml) => _withScenes.Contains(gyaml);

    /// <summary>The scenes the game plays for an item, the most used first.</summary>
    public IReadOnlyList<string> Scenes(string item) => _scenes.TryGetValue(item, out var scenes)
        ? [.. scenes.OrderByDescending(pair => pair.Value).ThenBy(pair => pair.Key, StringComparer.Ordinal)
            .Select(pair => pair.Key)]
        : [];

    /// <summary>
    /// The parameters with a new value for a key. A chest's scene is made for the item it held, so when the item
    /// changes the scene goes, unless the game also plays it for the new item.
    /// </summary>
    public Dictionary<string, object?> Choose(IReadOnlyDictionary<string, object?>? parameters, string key,
        string value)
    {
        var result = Copy(parameters);
        result[key] = value;
        if (key == Actor && result.GetValueOrDefault(Scene) is string scene && !Scenes(value).Contains(scene))
            result.Remove(Scene);
        return result;
    }

    /// <summary>The parameters with a chest's scene set, or taken out for null or empty.</summary>
    public static Dictionary<string, object?> ChooseScene(IReadOnlyDictionary<string, object?>? parameters,
        string? scene)
    {
        var result = Copy(parameters);
        if (string.IsNullOrEmpty(scene)) result.Remove(Scene);
        else result[Scene] = scene;
        return result;
    }

    static Dictionary<string, object?> Copy(IReadOnlyDictionary<string, object?>? parameters) =>
        parameters is null ? new(StringComparer.Ordinal) : new(parameters, StringComparer.Ordinal);
}
