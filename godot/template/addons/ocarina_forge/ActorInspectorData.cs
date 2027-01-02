using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// What the Inspector reads from the dump about placed actors, kept for the session: the project's map files and what
/// the game's actors hold. Read when the first actor is shown, and again when the project gets a map or another dump.
/// </summary>
internal static class ActorInspectorData
{
    static ActorMaps? s_maps;
    static string s_mapsFor = "";
    static (string Romfs, DropContents Contents)? s_contents;

    /// <summary>The project's map files, or null when the dump cannot be read.</summary>
    /// <param name="problem">Why not.</param>
    public static ActorMaps? Maps(out string problem)
    {
        problem = "";
        string projectDir = ProjectSettings.GlobalizePath("res://");
        string stamp = string.Join("|", new[] { ProjectPaths.Manifest, ProjectPaths.Request }
            .Select(file => File.GetLastWriteTimeUtc(ProjectPaths.Disk(projectDir, file)).Ticks));
        if (s_maps is not null && s_mapsFor == stamp) return s_maps;
        s_maps = null;
        try
        {
            s_maps = ActorMaps.Open(projectDir);
            s_mapsFor = stamp;
        }
        catch (Exception ex) when (ex is ImportException or IOException or InvalidOperationException
            or ArgumentException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            problem = ex.Message;
        }
        return s_maps;
    }

    public static DropContents Contents(DumpFolder dump)
    {
        if (s_contents is not { } found || found.Romfs != dump.Romfs)
            s_contents = found = (dump.Romfs, DropContents.Read(dump));
        return found.Contents;
    }
}

/// <summary>
/// One placed actor as the Inspector shows it: which of the game's placements it is, and its settings, which are the
/// metadata <see cref="MapEdits"/> exports. The metadata is the only store: with none, an actor has the game's settings.
/// </summary>
internal sealed class PlacedActor
{
    static readonly IReadOnlyDictionary<string, object?> None = new Dictionary<string, object?>();

    readonly Dictionary<string, ActorPlacement?> _placements = new(StringComparer.Ordinal);
    readonly Dictionary<string, IReadOnlyDictionary<string, object?>> _held = new(StringComparer.Ordinal);
    readonly ActorMaps? _maps;

    /// <param name="scene">What else the open scene places, to tell a duplicate from the game's own.</param>
    public PlacedActor(Node node, ActorMaps? maps, PlacedInScene scene)
    {
        Node = node;
        _maps = maps;
        Shared = node.HasMeta("ocarina_child_hash") && node.HasMeta("ocarina_adult_hash");
        // Settings kept for one age count even on an actor that is not shared, so they are shown.
        Ages = Shared || node.HasMeta(MapEdits.AgeParametersMeta("child")) || node.HasMeta(MapEdits.AgeParametersMeta("adult"))
            ? ["child", "adult"] : [""];
        Own = OwnOf(node);
        var source = maps?.PrefabSource(node);
        foreach (string age in Ages) _placements[age] = source ?? maps?.Placement(node, age, scene.Root is { } root ? maps.SourcesOf(root) : null);
        Gyaml = _placements[Ages[0]]?.Gyaml ?? (node.HasMeta(PrefabPlacer.ActorMeta)
            ? node.GetMeta(PrefabPlacer.ActorMeta).AsString() : Own?.From ?? (OwnItemGround.IdOf(node.SceneFilePath) is not null ? GroundPickups.Template : null) ?? node.SceneFilePath.GetFile().GetBaseName());
        (New, About) = Identify(scene);
    }

    public Node Node { get; }

    /// <summary>The actor of the author's own it is one of, or null. Its settings are then those of what that is made from.</summary>
    public OwnActor? Own { get; }

    /// <summary>The actor, as the game names it.</summary>
    public string Gyaml { get; }

    /// <summary>It stands for a placement of each age.</summary>
    public bool Shared { get; }

    /// <summary>The ages it has parameters for: both when it is shared, else one with no name.</summary>
    public IReadOnlyList<string> Ages { get; }

    /// <summary>The export adds it, so it has none of the game's condition, links and rails.</summary>
    public bool New { get; }

    /// <summary>What a new one is made from, before the name of that placement. Empty for one of the game's.</summary>
    public string About { get; }

    /// <summary>Why it is not exported, or empty.</summary>
    public string Problem { get; private set; } = "";

    /// <summary>The game's placement it is, or is made from.</summary>
    public ActorPlacement? Placement(string age) => _placements.GetValueOrDefault(age);

    /// <summary>The placement's parameters in the game. Empty for an actor that is made from none.</summary>
    public IReadOnlyDictionary<string, object?> Game(string age) =>
        Placement(age) is { } placement ? PlacementParameters.Of(placement) ?? None : None;

    /// <summary>What it has now: its own whole set, else the game's.</summary>
    public IReadOnlyDictionary<string, object?> Held(string age)
    {
        if (!_held.TryGetValue(age, out var held))
            _held.Add(age, held = MapEdits.Parameters(Node, age, Node.Name, []) ?? Game(age));
        return held;
    }

    /// <summary>Its settings were changed, here or by an undo.</summary>
    public void Forget() => _held.Clear();

    /// <summary>
    /// The metadata that gives it a whole set of parameters, and its new value: null when that is the game's set, which
    /// needs none.
    /// </summary>
    public (string Meta, Variant? Value) Keep(string age, IReadOnlyDictionary<string, object?> whole)
    {
        string meta = age.Length == 0 ? MapEdits.ParametersMeta : MapEdits.AgeParametersMeta(age);
        // Without an age's own set, one kept for both ages would count.
        bool covered = age.Length > 0 && Node.HasMeta(MapEdits.ParametersMeta);
        return (meta, !covered && PatchValues.Same(Game(age), whole) ? (Variant?)null : MapEdits.ToVariant(whole));
    }

    /// <summary>The game's condition of the placement it is or is made from, in each of its ages.</summary>
    public IEnumerable<(string Age, PlacementCondition? Condition)> GameConditions()
    {
        foreach (string age in Ages)
        {
            if (Placement(age) is not { } placement) continue;
            PlacementCondition.TryRead(placement.SourceRecord?.GetValueOrDefault(PlacementCondition.Key), out var condition);
            yield return (age, condition);
        }
    }

    internal static OwnActor? OwnOf(Node node)
    {
        if (OwnActors.IdOf(node.SceneFilePath) is not { } id) return null;
        try { return OwnActors.Read(ProjectSettings.GlobalizePath("res://"), id); }
        // (its scene's Inspector says what is wrong with the file, and the export)
        catch (InvalidDataException) { return null; }
    }

    (bool New, string About) Identify(PlacedInScene scene)
    {
        if (Node.HasMeta(PrefabPlacer.SourceMeta)) return (true, "New, a building's part made from ");
        if (Node.HasMeta(LongshotExport.NewHashMeta)) return (true, "New");
        ulong hash = Node is Node3D spatial ? LongshotExport.PlacementHash(spatial, "child") : 0;
        if (hash == 0) return (true, "New");
        if (_maps is null) return (false, "");
        if (Placement(Ages[0]) is not { } placement)
        {
            if (!LongshotExport.HasRecordedHash(Node)) return (true, "New");
            Problem = "The game's placement it stands for is in none of this project's maps, so it is not exported.";
            return (false, "");
        }
        if (_maps.SourcesOf(scene.Root) is { } sources && !sources.Contains(placement.Source))
            return (true, "New, a copy from another map of ");
        // As the export tells them apart: of several with one identity, the one that kept its name is the game's.
        string name = LongshotExport.OriginalName(Node, placement);
        if (Node.Name == name) return (false, "");
        var same = scene.With(hash).Where(other => other != Node && other.SceneFilePath == Node.SceneFilePath).ToList();
        if (same.Count == 0) return (false, "");
        if (same.Any(other => other.Name == name)) return (true, "New, a copy of ");
        Problem = $"Several actors here stand for this placement, so none is exported. Name one of them {name}.";
        return (false, "");
    }
}

/// <summary>The actors of an open scene by the placement they carry, read once as something is selected.</summary>
internal sealed class PlacedInScene(Node root)
{
    ILookup<ulong, Node>? _actors;

    public Node Root => root;

    public IEnumerable<Node> With(ulong hash)
    {
        _actors ??= Walk(root).ToLookup(actor => LongshotExport.PlacementHash(actor, "child"), actor => (Node)actor);
        return _actors[hash];
    }

    public IEnumerable<Node> All => Walk(root);

    static IEnumerable<Node3D> Walk(Node at)
    {
        foreach (var child in at.GetChildren())
        {
            // Of the scenes in a map only the map's own hold placed actors: a model's parts are none.
            if (child.SceneFilePath.Length == 0 || child.SceneFilePath.StartsWith("res://maps/", StringComparison.Ordinal))
                foreach (var inner in Walk(child)) yield return inner;
            else if (child is Node3D actor && !child.HasMeta(PrefabPlacer.SourceMeta))
                yield return actor;
        }
    }
}
