using System.Text.RegularExpressions;
using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>Where an exit of a map leads, chosen from lists at the top of its Inspector: one of the game's or a new one.</summary>
[Tool]
internal partial class NewExitInspector : EditorInspectorPlugin
{
    public EditorUndoRedoManager? UndoRedo { get; set; }

    public override bool _CanHandle(GodotObject? @object) => @object is Marker3D marker
        && marker.GetMeta(MapGroups.MarkerMeta, "").AsString() == MapGroups.Exit;

    public override void _ParseBegin(GodotObject? @object) =>
        AddCustomControl(new NewExitPanel { UndoRedo = UndoRedo, Settings = new ExitSettings { Exit = (Node)@object! } });
}

/// <summary>An exit's settings, as Godot's property editors read them: the marker's metadata has them all in one.</summary>
[Tool]
internal partial class ExitSettings : RefCounted
{
    public Node? Exit { get; set; }

    public override Variant _Get(StringName property) => Held().GetValueOrDefault(property.ToString()) as string ?? "";

    /// <summary>What the exit holds, as the export reads it.</summary>
    public IReadOnlyDictionary<string, object?> Held() =>
        IsInstanceValid(Exit) ? MapEdits.Parameters(Exit!, "", "", []) ?? NewExits.Settings() : NewExits.Settings();

    /// <summary>Changes settings, as one step to undo.</summary>
    public void Set(EditorUndoRedoManager undo, string what, params (string Key, string Value)[] values)
    {
        var had = Exit!.GetMeta(MapEdits.ParametersMeta, new Godot.Collections.Dictionary());
        var now = had.VariantType == Variant.Type.Dictionary ? had.AsGodotDictionary().Duplicate(true) : [];
        if (now.Count == 0) now = MapEdits.ToVariant(NewExits.Settings()).AsGodotDictionary();
        foreach (var (key, value) in values) now[key] = value;
        undo.CreateAction(what, UndoRedo.MergeMode.Disable, Exit);
        undo.AddDoMethod(Exit, GodotObject.MethodName.SetMeta, MapEdits.ParametersMeta, now);
        if (Exit.HasMeta(MapEdits.ParametersMeta)) undo.AddUndoMethod(Exit, GodotObject.MethodName.SetMeta, MapEdits.ParametersMeta, had);
        else undo.AddUndoMethod(Exit, GodotObject.MethodName.RemoveMeta, MapEdits.ParametersMeta);
        undo.CommitAction();
    }
}

/// <summary>The lists themselves, of Godot's own property editors.</summary>
[Tool]
internal partial class NewExitPanel : VBoxContainer, ISerializationListener
{
    public EditorUndoRedoManager? UndoRedo { get; set; }
    public ExitSettings? Settings { get; set; }

    /// <summary>The dump's maps, read once for a project's list of maps.</summary>
    static (string Stamp, NewExitChoices Choices)? s_choices;

    bool _listening, _refreshing;

    public override void _EnterTree() => Begin();

    public override void _ExitTree() => End();

    public void OnBeforeSerialize() => End();

    public void OnAfterDeserialize() => Callable.From(Again).CallDeferred();

    void Again()
    {
        if (IsInsideTree()) Begin();
    }

    void Begin()
    {
        if (UndoRedo is null || Settings is null || _listening) return;
        _listening = true;
        UndoRedo.HistoryChanged += Later;
        UndoRedo.VersionChanged += Later;
        Name = "Exit";
        Build();
    }

    void End()
    {
        if (UndoRedo is null || !_listening) return;
        _listening = false;
        UndoRedo.HistoryChanged -= Later;
        UndoRedo.VersionChanged -= Later;
    }

    // A change may rebuild the control it came from, so that waits for the change to finish.
    void Later()
    {
        if (_refreshing) return;
        _refreshing = true;
        Callable.From(Refresh).CallDeferred();
    }

    void Refresh()
    {
        _refreshing = false;
        if (IsInsideTree() && _listening && IsInstanceValid(Settings?.Exit) && Settings!.Exit!.IsInsideTree()) Build();
    }

    void Build()
    {
        foreach (var child in GetChildren())
        {
            RemoveChild(child);
            child.QueueFree();
        }
        try
        {
            string project = ProjectSettings.GlobalizePath("res://");
            var choices = Choices(project);
            var held = Settings!.Held();
            string from = From(project);
            var ages = NewExitChoices.Ages(from);
            if (ages.Contains("child")) Row(NewExits.ChildMap, "Leads to (child)", "The map Link comes to as a child.", choices.Maps("child"));
            if (ages.Contains("adult")) Row(NewExits.AdultMap, "Leads to (adult)", "The map Link comes to as an adult.", choices.Maps("adult"));
            Row(NewExits.StartPoint, "Start point there", "Where he stands as he arrives: a start point of that map, by its name.",
                Starts(choices, project, [.. ages.Select(age => held.GetValueOrDefault(age == "child" ? NewExits.ChildMap : NewExits.AdultMap) as string ?? "")
                    .Where(map => map.Length > 0).Distinct()]));
            Row(NewExits.Arrive, "Arrival", "What the game plays as he arrives. The first is the plain one, for a place he walks into.",
                [("", choices.Arrivals())]);
            foreach (string problem in choices.Problems(held, from, map => Placed(project, map))) Say(problem, warning: true);
            Say("Link leaves by the box under this exit, and walks toward its Anchor_FieldDungeonEntranceGo.");
        }
        catch (Exception ex) when (ex is ImportException or IOException or InvalidOperationException or ArgumentException or UnauthorizedAccessException)
        {
            Say($"Where this exit can lead cannot be shown: {ex.Message}", warning: true);
        }
    }

    /// <summary>The map the exit is in, or empty for one that stands for the exit of a map of each age.</summary>
    string From(string project) => Settings!.Exit is { } exit && !(exit.HasMeta("ocarina_child_hash") && exit.HasMeta("ocarina_adult_hash"))
        && EditorInterface.Singleton.GetEditedSceneRoot() is { } open && ActorMaps.Banc(project, open) is { } banc ? Blocks.GameMapName(banc) : "";

    static NewExitChoices Choices(string project)
    {
        string stamp = $"{project}|{File.GetLastWriteTimeUtc(ProjectPaths.Disk(project, ProjectPaths.Request)).Ticks}";
        if (s_choices is { } known && known.Stamp == stamp) return known.Choices;
        var request = ManifestStore.LoadRequest(project);
        var choices = new NewExitChoices(NewMaps.Open(request), request.NewMaps);
        s_choices = (stamp, choices);
        return choices;
    }

    void Row(string key, string label, string tip, IReadOnlyList<(string Heading, IReadOnlyList<string> Values)> values)
    {
        var editor = new ActorListProperty { Name = key, Choices = values, Label = label, TooltipText = tip };
        editor.SetObjectAndProperty(Settings, key);
        editor.PropertyChanged += Changed;
        AddChild(editor);
        editor.UpdateProperty();
    }

    void Changed(StringName property, Variant value, StringName field, bool changing)
    {
        string key = property.ToString(), chosen = value.AsString();
        var values = new List<(string, string)> { (key, chosen) };
        // The game's exits name a map for both ages, so the other one is filled in when it has none yet.
        string other = key == NewExits.ChildMap ? NewExits.AdultMap : key == NewExits.AdultMap ? NewExits.ChildMap : "";
        if (other.Length > 0 && Settings!.Held().GetValueOrDefault(other) is not string { Length: > 0 }
            && Choices(ProjectSettings.GlobalizePath("res://")).OtherAge(chosen) is { } map) values.Add((other, map));
        Settings!.Set(UndoRedo!, $"Change where {Settings.Exit!.Name} leads", [.. values]);
    }

    /// <summary>
    /// The start points of the maps an exit leads to: those that both ages' maps have come first, and those the author placed
    /// in a blank map before the ones that stand where the map it was made from has them.
    /// </summary>
    static IReadOnlyList<(string Heading, IReadOnlyList<string> Values)> Starts(NewExitChoices choices, string project, List<string> maps)
    {
        if (maps.Count == 0) return [];
        var each = maps.Select(map => (Map: map, Names: choices.StartPoints(map, name => Placed(project, name)))).ToList();
        if (each.Count == 1)
        {
            if (choices.BlankFrom(maps[0]) is not { } shell) return [("", Sorted(each[0].Names))];
            var own = Placed(project, maps[0]).ToHashSet(StringComparer.Ordinal);
            return [("Yours", Sorted(own)), ($"Where {shell} has them, with nothing built there", Sorted(each[0].Names.Except(own)))];
        }
        var both = each[0].Names.Intersect(each[1].Names).ToList();
        return [($"In {each[0].Map} and {each[1].Map}", Sorted(both)), .. each.Select(item => ($"Only in {item.Map}", Sorted(item.Names.Except(both))))];

        static IReadOnlyList<string> Sorted(IEnumerable<string> names) => [.. names.Order(StringComparer.Ordinal)];
    }

    /// <summary>The start points of a map that its author placed, by its saved scene and the open one: those added, and the game's that were moved.</summary>
    static IReadOnlySet<string> Placed(string project, string map)
    {
        var found = new HashSet<string>(StringComparer.Ordinal);
        foreach (string banc in ActorMaps.Bancs(project).Where(banc => Blocks.GameMapName(banc) == map))
        {
            string scene = MapPaths.ForBanc(banc).Scene, file = ProjectPaths.Disk(project, scene);
            if (AssetLibraryDock.OpenMap() is { } open && open.SceneFilePath == scene)
                found.UnionWith(open.FindChildren(MapGroups.StartPrefix + "*", nameof(Marker3D)).Cast<Marker3D>()
                    .Where(marker => marker.Owner == open || Moved(marker)).Select(marker => marker.Name.ToString()[MapGroups.StartPrefix.Length..]));
            // (one of the scene inside it has no type here, and a transform when it was moved)
            else if (File.Exists(file))
                found.UnionWith(Regex.Matches(File.ReadAllText(file),
                    $"^\\[node name=\"{MapGroups.StartPrefix}([^\"]+)\"(?: type=\"Marker3D\"|[^\\]\\r\\n]*\\]\\r?\\ntransform = )", RegexOptions.Multiline)
                    .Select(match => match.Groups[1].Value));
        }
        return found;

        static bool Moved(Marker3D marker) => ActorInspectorData.Maps(out _)?.StartPoint(marker) is { } game
            && marker.GlobalPosition.DistanceTo(new Vector3((float)game.X, (float)game.Y, (float)game.Z)) > 0.05f;
    }

    void Say(string text, bool warning = false)
    {
        var line = new Label { Text = text, AutowrapMode = TextServer.AutowrapMode.WordSmart };
        if (warning) line.AddThemeColorOverride("font_color", EditorInterface.Singleton.GetEditorTheme().GetColor("warning_color", "Editor"));
        AddChild(line);
    }
}
