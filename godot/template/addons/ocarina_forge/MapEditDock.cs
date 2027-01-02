using System.Text.RegularExpressions;
using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// The dock's tools for the game's rails and who walks them. An actor's own settings are in the Inspector
/// (<see cref="ActorInspector"/>).
/// </summary>
[Tool]
public partial class MapEditDock : VBoxContainer
{
    public EditorUndoRedoManager? UndoRedo { get; set; }
    readonly Label _status = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart };
    WalkPreview? _preview;
    Godot.Button? _walk;
    SpinBox? _speed;

    /// <summary>Where the editor keeps the preview's speed, for this project on this computer.</summary>
    const string Settings = "ocarina_forge", SpeedSetting = "preview_walk_speed";

    public override void _Ready()
    {
        if (GetChildCount() > 0) return;
        AddChild(new MapPlacesPanel { Name = "Places", UndoRedo = UndoRedo });
        AddChild(new Label { Text = "Rails" });
        Button("Show this map's rails", "Adds the game's rails of the open map, under Rails.", _ => ShowRails());
        _walk = Button(Preview, "Walks a stand-in along the rail of every actor linked to one, and of the game's "
            + "walkers. Select actors or rails to see only theirs. Nothing is saved.", TogglePreview);
        AddSpeed();
        AddDays();
        AddChild(_status);
    }

    void AddSpeed()
    {
        var row = new HBoxContainer();
        row.AddChild(new Label { Text = "Preview walk speed", SizeFlagsHorizontal = SizeFlags.ExpandFill });
        _speed = new SpinBox
        {
            MinValue = 0.25, MaxValue = 20, Step = 0.25, Suffix = "x",
            TooltipText = "How fast the walking preview plays. 1 is the speed of the walk animation, and a higher "
                + "number also shortens the stops. It changes nothing in the game.",
        };
        var editor = EditorInterface.Singleton.GetEditorSettings();
        _speed.Value = editor.GetProjectMetadata(Settings, SpeedSetting, 1.0).AsDouble();
        _speed.ValueChanged += value =>
            EditorInterface.Singleton.GetEditorSettings().SetProjectMetadata(Settings, SpeedSetting, value);
        row.AddChild(_speed);
        AddChild(row);
    }

    const string Preview = "Preview walking";

    void TogglePreview(Node[] selected)
    {
        if (_preview is { Days: true }) StopPreview();
        if (_preview is not null)
        {
            StopPreview();
            _status.Text = "Preview stopped.";
            return;
        }
        var scene = EditorInterface.Singleton.GetEditedSceneRoot();
        if (scene is null)
        {
            _status.Text = "Open a map scene under maps/, or its Actors scene, first.";
            return;
        }
        _preview = WalkPreview.Start(ProjectSettings.GlobalizePath("res://"), scene, selected);
        _walk!.Text = "Stop preview";
        _status.Text = _preview.Report;
    }

    void StopPreview()
    {
        if (_preview is { Days: true }) DaysStopped();
        _preview?.Stop();
        _preview = null;
        if (_walk is not null) _walk.Text = Preview;
    }

    public override void _Process(double delta)
    {
        if (_preview is null) return;
        // Another scene was opened, or this one was closed.
        if (!_preview.Alive || EditorInterface.Singleton.GetEditedSceneRoot() != _preview.Scene) StopPreview();
        // Faster time moves the stand-ins and their animations together.
        else _preview.Advance(delta * (_speed?.Value ?? 1));
        FollowDays();
    }

    public override void _ExitTree() => StopPreview();

    Godot.Button Button(string text, string tip, Action<Node[]> pressed)
    {
        var button = new Godot.Button { Text = text, TooltipText = tip };
        button.Pressed += () =>
        {
            try
            {
                pressed([.. EditorInterface.Singleton.GetSelection().GetSelectedNodes()]);
            }
            catch (Exception ex)
            {
                _status.Text = ex.Message;
                GD.PushError(ex.ToString());
            }
        };
        AddChild(button);
        return button;
    }

    internal static bool IsActor(Node node) =>
        node is Node3D && (node.SceneFilePath.StartsWith("res://models/", StringComparison.Ordinal)
            || OwnProps.IdOf(node.SceneFilePath) is not null || OwnActors.IdOf(node.SceneFilePath) is not null || OwnItemGround.IdOf(node.SceneFilePath) is not null);

    void ShowRails()
    {
        var map = EditorInterface.Singleton.GetEditedSceneRoot();
        string projectDir = ProjectSettings.GlobalizePath("res://");
        string? banc = map is null ? null : ActorMaps.Banc(projectDir, map);
        if (map is null || banc is null)
        {
            _status.Text = "Open a map scene under maps/, or its Actors scene, first.";
            return;
        }
        var rails = ActorMaps.NewRails(projectDir, map, banc);
        if (rails.Count == 0)
        {
            _status.Text = "This map has no rails that are not shown already.";
            return;
        }
        if (UndoRedo is null) return;
        UndoRedo.CreateAction("Show the map's rails");
        var parent = map.GetNodeOrNull(MapEdits.RailsNode);
        if (parent is null)
        {
            parent = new Node3D { Name = MapEdits.RailsNode };
            Add(map, parent);
        }
        foreach (var rail in rails) Add(parent, rail);
        UndoRedo.CommitAction();
        _status.Text = $"Showing {rails.Count} rails under Rails. A rail you change replaces the game's in the mod.";

        void Add(Node to, Node node)
        {
            UndoRedo.AddDoMethod(to, Node.MethodName.AddChild, node, true);
            UndoRedo.AddDoProperty(node, Node.PropertyName.Owner, map);
            UndoRedo.AddDoReference(node);
            UndoRedo.AddUndoMethod(to, Node.MethodName.RemoveChild, node);
        }
    }
}

/// <summary>The map files of a project's maps, read from the dump as they are needed.</summary>
internal sealed class ActorMaps
{
    readonly DumpFolder _dump;
    readonly string[] _banks;
    readonly Dictionary<string, List<ActorPlacement>> _read = new(StringComparer.Ordinal);

    List<ActorPlacement> Read(string bank)
    {
        if (!_read.TryGetValue(bank, out var found))
            _read.Add(bank, found = ActorList.Read(_dump.ReadByml(bank), bank));
        return found;
    }

    /// <summary>The dump, with the project's own new maps.</summary>
    public DumpFolder Dump => _dump;

    /// <summary>The actors' schedules, with the project's edits of them.</summary>
    public ProjectSchedules Schedules { get; }

    /// <summary>The rails of one of the project's placement files.</summary>
    public IReadOnlyList<(ulong Hash, IReadOnlyDictionary<string, object?> Rail)> Rails(string bank)
    {
        if (!_rails.TryGetValue(bank, out var found))
            _rails.Add(bank, found = _banks.Contains(bank) ? [.. MapRails.Read(_dump.ReadByml(bank))] : []);
        return found;
    }

    readonly Dictionary<string, List<(ulong Hash, IReadOnlyDictionary<string, object?> Rail)>> _rails =
        new(StringComparer.Ordinal);

    ActorMaps(DumpFolder dump, string[] banks, string projectDir)
    {
        _dump = dump;
        _banks = banks;
        _projectDir = projectDir;
        _prefabs = new PrefabPlacements(dump);
        Schedules = new ProjectSchedules(dump, projectDir);
    }

    readonly string _projectDir;
    readonly PrefabPlacements _prefabs;
    readonly Dictionary<string, string[]?> _sources = new(StringComparer.Ordinal);
    readonly Dictionary<string, IReadOnlyDictionary<string, object?>> _examples = new(StringComparer.Ordinal);

    /// <summary>The placement files of an open scene's map, or null for a scene of no one map, such as a shared one.</summary>
    public string[]? SourcesOf(Node scene)
    {
        if (!_sources.TryGetValue(scene.SceneFilePath, out var found))
            _sources.Add(scene.SceneFilePath, found = Banc(_projectDir, scene) is { } banc
                ? [.. FieldLoader.PlacementSources(_dump, banc).Select(source => source.Path)] : null);
        return found;
    }

    public static ActorMaps Open(string projectDir)
    {
        var dump = NewMaps.Open(ManifestStore.LoadRequest(projectDir));
        var banks = Bancs(projectDir).SelectMany(banc => FieldLoader.PlacementSources(dump, banc))
            .Select(source => source.Path);
        return new ActorMaps(dump, [.. banks.Distinct()], projectDir);
    }

    /// <summary>The placement file each of the project's maps was made from.</summary>
    internal static IEnumerable<string> Bancs(string projectDir)
    {
        var maps = ManifestStore.Load(projectDir)?.Files.Where(pair => pair.Value.Kind == "map")
            .Select(pair => pair.Key).Order(StringComparer.Ordinal) ?? Enumerable.Empty<string>();
        foreach (string map in maps)
        {
            string file = ProjectPaths.Disk(projectDir, map);
            if (!File.Exists(file)) continue;
            // Loading a map scene would load every model in it, and its file names the map's placements.
            var banc = Regex.Match(File.ReadAllText(file), "^metadata/ocarina_banc = \"([^\"]+)\"",
                RegexOptions.Multiline);
            if (banc.Success) yield return banc.Groups[1].Value;
        }
    }

    /// <summary>The placement file of an open scene: a map's own, or that of the map whose actors it holds.</summary>
    public static string? Banc(string projectDir, Node scene) => scene.HasMeta("ocarina_banc")
        ? scene.GetMeta("ocarina_banc").AsString()
        : Bancs(projectDir).FirstOrDefault(banc => MapPaths.ForBanc(banc).Actors == scene.SceneFilePath);

    /// <summary>The name of the map an open scene is of, the same for both ages, or null for a scene of none.</summary>
    public static string? Name(string projectDir, Node scene) => Banc(projectDir, scene) is { } banc ? MapPaths.ForBanc(banc).Name
        : scene.SceneFilePath.Split('/') is ["res:", "", "maps", "shared", var name, "actors", _] ? name : null;

    /// <summary>
    /// The game's placement an actor instance stands for, with the file that has it as its source, or null for a new
    /// actor.
    /// </summary>
    /// <param name="only">The age to look in, or empty for whichever has the actor.</param>
    /// <param name="first">The files of the map the actor is in: a new map has its source's placements, by the same numbers.</param>
    public ActorPlacement? Placement(Node node, string only = "", string[]? first = null)
    {
        string[] ages = only.Length > 0 ? [only]
            : [.. new[] { "child", "adult" }.OrderBy(age => node.HasMeta($"ocarina_{age}_hash") ? 0 : 1)];
        foreach (string age in ages)
        {
            ulong hash = node is Node3D actor ? LongshotExport.PlacementHash(actor, age) : 0;
            if (hash == 0) continue;
            foreach (string bank in _banks.OrderBy(bank =>
                bank.Contains($"_{age}_", StringComparison.OrdinalIgnoreCase) ? 0 : 1).OrderBy(bank => first?.Contains(bank) == true ? 0 : 1))
                if (Read(bank).FirstOrDefault(found => found.Hash == hash
                        && ProjectPaths.ModelScene(found.Gyaml) == node.SceneFilePath) is { } placement)
                    return placement;
        }
        return null;
    }

    /// <summary>One of those rails, or null.</summary>
    public IReadOnlyDictionary<string, object?>? Rail(string bank, ulong hash) => Rails(bank).FirstOrDefault(rail => rail.Hash == hash).Rail;

    /// <summary>The kinds of actors one of the game's placements is linked to.</summary>
    public IReadOnlySet<string> Linked(ActorPlacement placement) => DayMaps.Linked(Read(placement.Source), placement);

    /// <summary>The game's start point that a marker stands for, or null for one that was added.</summary>
    public ActorPlacement? StartPoint(Node3D marker) =>
        new[] { "child", "adult" }.Select(age => LongshotExport.PlacementHash(marker, age)).FirstOrDefault(hash => hash != 0) is var known and not 0
            ? _banks.SelectMany(Read).FirstOrDefault(found => found.Hash == known && MapGroups.IsStart(found)) : null;

    /// <summary>The game's placement a prefab's part is made from, or null for any other node.</summary>
    public ActorPlacement? PrefabSource(Node node) => node.HasMeta(PrefabPlacer.SourceMeta)
        && PrefabStamps.TryParseSource(node.GetMeta(PrefabPlacer.SourceMeta).AsString(), out string bank,
            out ulong hash)
            ? _prefabs.Find(bank, hash,
                node.GetMeta(PrefabPlacer.ActorMeta, "").AsString(), out _)
            : null;

    /// <summary>The parameters the maps' placements of a model's actor have, each with one of its values.</summary>
    public IReadOnlyDictionary<string, object?> Examples(string scene)
    {
        if (_examples.TryGetValue(scene, out var known)) return known;
        var found = new SortedDictionary<string, object?>(StringComparer.Ordinal);
        foreach (string bank in _banks)
            foreach (var placement in Read(bank).Where(item => ProjectPaths.ModelScene(item.Gyaml) == scene))
                foreach (var (key, value) in PlacementParameters.Of(placement) ?? new Dictionary<string, object?>())
                    found.TryAdd(key, value);
        _examples.Add(scene, found);
        return found;
    }

    /// <summary>A node for each rail of a map's files that the map does not show yet.</summary>
    public static List<Path3D> NewRails(string projectDir, Node map, string banc)
    {
        var dump = NewMaps.Open(ManifestStore.LoadRequest(projectDir));
        var shown = new HashSet<string>(StringComparer.Ordinal);
        Walk(map);
        var found = new List<Path3D>();
        foreach (var (bank, _) in FieldLoader.PlacementSources(dump, banc))
        {
            foreach (var (hash, rail) in MapRails.Read(dump.ReadByml(bank)))
            {
                var points = MapRails.Points(rail);
                if (points.Count < 2 || shown.Contains($"{bank}|{hash:x16}")) continue;
                var curve = new Curve3D();
                foreach (var point in points)
                {
                    var at = Vector(point.Position);
                    curve.AddPoint(at, point.In is null ? Vector3.Zero : Vector(point.In) - at,
                        point.Out is null ? Vector3.Zero : Vector(point.Out) - at);
                }
                curve.Closed = rail.GetValueOrDefault("IsClosed") is true;
                string kind = rail.GetValueOrDefault("Gyaml") as string ?? "Rail";
                var node = new Path3D { Name = $"{ProjectPaths.Safe(kind)}_{hash:x}", Curve = curve };
                node.SetMeta(MapEdits.RailHashMeta, $"{hash:x16}");
                node.SetMeta(MapEdits.RailBankMeta, bank);
                found.Add(node);
            }
        }
        return found;

        void Walk(Node node)
        {
            if (node.HasMeta(MapEdits.RailHashMeta))
                shown.Add($"{node.GetMeta(MapEdits.RailBankMeta, "").AsString()}|"
                    + node.GetMeta(MapEdits.RailHashMeta).AsString());
            foreach (var child in node.GetChildren()) Walk(child);
        }

        static Vector3 Vector(float[] values) => new(values[0], values[1], values[2]);
    }
}
