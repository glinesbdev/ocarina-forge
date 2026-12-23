using System.Globalization;
using System.Text.RegularExpressions;
using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>The dock's tools for an actor's parameters, links, and rails, and for the game's rails.</summary>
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
        AddChild(new Label { Text = "Selected actors and rails" });
        Button("Edit actor parameters", "Copies the game's parameters onto the actor, to edit under Metadata.",
            selected => EditParameters(selected));
        Button("Link first actor to second", "Select the actor, then the place or actor it goes to.", Link);
        Button("Follow the selected rail", "Select the actors and one rail (a Path3D).", Follow);
        Button("Show this map's rails", "Adds the game's rails of the open map, under Rails.", _ => ShowRails());
        _walk = Button(Preview, "Walks a stand-in along the rail of every actor linked to one, and of the game's "
            + "walkers. Select actors or rails to see only theirs. Nothing is saved.", TogglePreview);
        AddSpeed();
        AddChild(new DropPicker { UndoRedo = UndoRedo });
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
            || OwnProps.IdOf(node.SceneFilePath) is not null);

    void EditParameters(Node[] selected)
    {
        // A prefab's part has settings whether it shows a model or is a marker.
        var actors = selected.Where(node => IsActor(node) || node.HasMeta(PrefabPlacer.SourceMeta)).ToArray();
        if (actors.Length == 0)
        {
            _status.Text = "Select an actor in a map's Actors scene.";
            return;
        }
        var maps = ActorMaps.Open(ProjectSettings.GlobalizePath("res://"));
        var lines = new List<string>();
        foreach (var node in actors)
        {
            // An actor both ages share has a placement, and parameters, for each.
            string[] ages = node.HasMeta("ocarina_child_hash") && node.HasMeta("ocarina_adult_hash")
                ? ["child", "adult"] : [""];
            foreach (string age in ages)
            {
                string meta = age.Length == 0 ? MapEdits.ParametersMeta : MapEdits.AgeParametersMeta(age);
                if (node.HasMeta(meta))
                {
                    lines.Add($"{node.Name}: edit {meta} under Metadata in the Inspector.");
                    continue;
                }
                var original = maps.PrefabSource(node) ?? maps.Placement(node, age);
                var parameters = original is null ? null : PlacementParameters.Of(original);
                Set(node, meta, MapEdits.ToVariant(parameters
                    ?? (IReadOnlyDictionary<string, object?>)new Dictionary<string, object?>()),
                    "Edit actor parameters");
                if (parameters is { Count: > 0 })
                    lines.Add($"{node.Name}: {parameters.Count} parameters. Edit {meta} under Metadata in the "
                        + "Inspector.");
                else
                {
                    string used = maps.Examples(node.SceneFilePath);
                    lines.Add($"{node.Name}: it has no parameters. Add entries to {meta} under Metadata. "
                        + (used.Length > 0 ? $"Other placements of this actor use: {used}." : ""));
                }
            }
        }
        _status.Text = string.Join("\n", lines);
    }

    void Link(Node[] selected)
    {
        if (selected.Length != 2 || !selected.All(IsActor))
        {
            _status.Text = "Select two actors: first the one that links, then the one it links to.";
            return;
        }
        Refer(selected[0], MapEdits.LinkMeta, selected[1], "Link actors");
        var maps = ActorMaps.Open(ProjectSettings.GlobalizePath("res://"));
        string? from = maps.Placement(selected[0])?.Source, to = maps.Placement(selected[1])?.Source;
        _status.Text = $"{selected[0].Name} links to {selected[1].Name}. Remove the entry under Metadata to undo it."
            + (from is null || to is null ? " Both must end up in the same map file."
                : from == to ? ""
                : $" It will not be exported: the first is in {File(from)} and the second in {File(to)}, and a link "
                    + "stays within one file.");
    }

    void Follow(Node[] selected)
    {
        var rails = selected.OfType<Path3D>().ToArray();
        var actors = selected.Where(IsActor).ToArray();
        if (rails.Length != 1 || actors.Length == 0 || actors.Length + 1 != selected.Length)
        {
            _status.Text = "Select one rail (a Path3D) and the actors that follow it. Both must be in one scene.";
            return;
        }
        foreach (var actor in actors) Refer(actor, MapEdits.RailMeta, rails[0], "Follow a rail");
        var maps = ActorMaps.Open(ProjectSettings.GlobalizePath("res://"));
        var moving = actors.Where(actor => maps.Placement(actor)?.Source is { } bank
            && !bank.Contains("_Static", StringComparison.Ordinal)).Select(actor => actor.Name.ToString()).ToArray();
        _status.Text = $"Set {actors.Length} actor{(actors.Length == 1 ? "" : "s")} to follow {rails[0].Name}. "
            + (moving.Length == 0 ? "Only actors of the map's static file can follow a rail."
                : $"Not exported for {string.Join(", ", moving)}: only actors of the map's static file can follow a "
                    + "rail.");
        foreach (var actor in actors)
        {
            string gyaml = maps.Placement(actor)?.Gyaml ?? actor.SceneFilePath.GetFile().GetBaseName();
            if (maps.Schedules.Read(gyaml).Walking == RailWalking.Never)
                _status.Text += $"\n{actor.Name} will not walk it in the game: its schedule never walks a rail. "
                    + maps.Schedules.HowToWalk(gyaml);
        }
    }

    static string File(string bank) => bank[(bank.LastIndexOf('/') + 1)..];

    /// <summary>Adds a node path to the actor's list of them.</summary>
    void Refer(Node actor, string meta, Node target, string action)
    {
        var path = actor.GetPathTo(target);
        var list = new Godot.Collections.Array();
        if (actor.HasMeta(meta))
        {
            var had = actor.GetMeta(meta);
            if (had.VariantType == Variant.Type.Array) list.AddRange(had.AsGodotArray());
            else list.Add(had);
        }
        // A rail replaces the one of its kind in the game, so following again replaces the choice.
        if (meta == MapEdits.RailMeta) list.Clear();
        if (!list.Any(item => item.AsString() == path.ToString())) list.Add(path);
        Set(actor, meta, list.Count == 1 ? list[0] : list, action);
    }

    void Set(Node node, string meta, Variant value, string action)
    {
        if (UndoRedo is null) return;
        UndoRedo.CreateAction(action);
        UndoRedo.AddDoMethod(node, GodotObject.MethodName.SetMeta, meta, value);
        if (node.HasMeta(meta)) UndoRedo.AddUndoMethod(node, GodotObject.MethodName.SetMeta, meta, node.GetMeta(meta));
        else UndoRedo.AddUndoMethod(node, GodotObject.MethodName.RemoveMeta, meta);
        UndoRedo.CommitAction();
        // Shows the new metadata.
        EditorInterface.Singleton.InspectObject(node);
    }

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
        Schedules = new ProjectSchedules(dump, projectDir);
    }

    public static ActorMaps Open(string projectDir)
    {
        var dump = NewMaps.Open(ManifestStore.LoadRequest(projectDir));
        var banks = Bancs(projectDir).SelectMany(banc => FieldLoader.PlacementSources(dump, banc))
            .Select(source => source.Path);
        return new ActorMaps(dump, [.. banks.Distinct()], projectDir);
    }

    /// <summary>The placement file each of the project's maps was made from.</summary>
    static IEnumerable<string> Bancs(string projectDir)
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

    /// <summary>
    /// The game's placement an actor instance stands for, with the file that has it as its source, or null for a new
    /// actor.
    /// </summary>
    /// <param name="only">The age to look in, or empty for whichever has the actor.</param>
    public ActorPlacement? Placement(Node node, string only = "")
    {
        string[] ages = only.Length > 0 ? [only]
            : [.. new[] { "child", "adult" }.OrderBy(age => node.HasMeta($"ocarina_{age}_hash") ? 0 : 1)];
        foreach (string age in ages)
        {
            ulong hash = node is Node3D actor ? LongshotExport.PlacementHash(actor, age) : 0;
            if (hash == 0) continue;
            foreach (string bank in _banks.OrderBy(bank =>
                bank.Contains($"_{age}_", StringComparison.OrdinalIgnoreCase) ? 0 : 1))
                if (Read(bank).FirstOrDefault(found => found.Hash == hash
                        && ProjectPaths.ModelScene(found.Gyaml) == node.SceneFilePath) is { } placement)
                    return placement;
        }
        return null;
    }

    /// <summary>The game's placement a prefab's part is made from, or null for any other node.</summary>
    public ActorPlacement? PrefabSource(Node node) => node.HasMeta(PrefabPlacer.SourceMeta)
        && PrefabStamps.TryParseSource(node.GetMeta(PrefabPlacer.SourceMeta).AsString(), out string bank,
            out ulong hash)
            ? new PrefabPlacements(_dump).Find(bank, hash,
                node.GetMeta(PrefabPlacer.ActorMeta, "").AsString(), out _)
            : null;

    /// <summary>The parameters other placements of a model's actor have, each with one value.</summary>
    public string Examples(string scene)
    {
        var found = new SortedDictionary<string, object?>(StringComparer.Ordinal);
        foreach (string bank in _banks)
            foreach (var placement in Read(bank).Where(item => ProjectPaths.ModelScene(item.Gyaml) == scene))
                foreach (var (key, value) in PlacementParameters.Of(placement) ?? new Dictionary<string, object?>())
                    found.TryAdd(key, value);
        return string.Join(", ", found.Take(20).Select(pair => $"{pair.Key} (such as {Text(pair.Value)})"));

        static string Text(object? value) => value is IList<object?> list
            ? "[" + string.Join(", ", list.Select(Text)) + "]"
            : Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";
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
