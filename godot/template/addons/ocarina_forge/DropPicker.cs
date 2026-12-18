using Godot;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// What the selected actor holds or drops, chosen from what the game's actors hold: a chest's item and the scene it
/// plays, or the table a pot or plant drops from. It writes the actor's <c>ocarina_params</c>.
/// </summary>
[Tool]
public partial class DropPicker : VBoxContainer
{
    public EditorUndoRedoManager? UndoRedo { get; set; }

    // Read once for each dump: it takes about a second.
    static (string Romfs, DropContents Contents)? _catalog;

    bool _refreshing;

    public override void _EnterTree()
    {
        EditorInterface.Singleton.GetSelection().SelectionChanged += Later;
        if (UndoRedo is not null) UndoRedo.HistoryChanged += Later;
        Later();
    }

    public override void _ExitTree()
    {
        EditorInterface.Singleton.GetSelection().SelectionChanged -= Later;
        if (UndoRedo is not null) UndoRedo.HistoryChanged -= Later;
    }

    // A choice rebuilds the list it came from, so the rebuild waits for the choice to finish.
    void Later()
    {
        if (_refreshing) return;
        _refreshing = true;
        Callable.From(Refresh).CallDeferred();
    }

    void Refresh()
    {
        _refreshing = false;
        foreach (var child in GetChildren())
        {
            RemoveChild(child);
            child.QueueFree();
        }
        Visible = false;
        try
        {
            Fill();
        }
        catch (Exception ex)
        {
            Visible = true;
            AddChild(new Label { Text = $"Contents: {ex.Message}", AutowrapMode = TextServer.AutowrapMode.WordSmart });
            GD.PushError(ex.ToString());
        }
    }

    void Fill()
    {
        var selected = EditorInterface.Singleton.GetSelection().GetSelectedNodes();
        if (selected.Count != 1) return;
        var node = selected[0];
        if (!MapEditDock.IsActor(node) && !node.HasMeta(PrefabPlacer.SourceMeta)) return;
        string projectDir = ProjectSettings.GlobalizePath("res://");
        var target = Target.Of(node, projectDir);
        var contents = Catalog(projectDir);
        var keys = contents.KeysOf(target.Gyaml, target.Parameters);
        if (keys.Count == 0) return;

        Visible = true;
        AddChild(new Label { Text = "Contents of the selected actor" });
        foreach (string key in keys)
        {
            string current = target.Parameters?.GetValueOrDefault(key) as string ?? "";
            var (own, others) = contents.Choices(target.Gyaml, key);
            Row(key == DropContents.Actor ? "Holds" : "Drops from",
                key == DropContents.Actor
                    ? "The one thing it holds or drops: an item, rupees, a key. The list starts with what this kind "
                        + "of actor holds in the game."
                    : "The table it picks a drop from. The list starts with the tables this kind of actor uses in "
                        + "the game.",
                current, own, others, "Other actors use",
                value => Write(node, target, parameters => contents.Choose(parameters, key, value), "Change contents"),
                contents.Pickups(target.Gyaml, key), "The game's pickups");
            if (key == DropContents.Actor && !DropContents.IsChest(target.Gyaml) && GroundPickups.ChestOnly(current))
                AddChild(new Label
                {
                    Text = $"Only chests hold {current} in the game. The export drops a pickup of it instead: the "
                        + "game's own where it has one (Obj_Rupee_Red for TBox_Rupee_Red), else a copy of the fire "
                        + "arrow's pickup that gives it, which Longshot makes as the game starts.",
                    AutowrapMode = TextServer.AutowrapMode.WordSmart,
                    Modulate = new Color(1, 1, 1, 0.7f),
                });
            if (key != DropContents.Actor || !contents.PlaysScenes(target.Gyaml)) continue;
            string scene = target.Parameters?.GetValueOrDefault(DropContents.Scene) as string ?? "";
            Row("Opening scene",
                "The scene it plays as it is opened. The game makes one for each item that has one, and it may "
                    + "set that item's story flags. None gives the item without a scene of its own.",
                scene.Length == 0 ? None : scene, [None, .. contents.Scenes(current)], [], "",
                value => Write(node, target, parameters => DropContents.ChooseScene(parameters,
                    value == None ? null : value), "Change opening scene"));
        }
        AddChild(new Label
        {
            Text = "A choice is written to the actor's parameters (Metadata, "
                + $"{(target.Ages.Length == 1 && target.Ages[0].Length == 0 ? MapEdits.ParametersMeta : "ocarina_<age>_params")}).",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            Modulate = new Color(1, 1, 1, 0.7f),
        });
    }

    const string None = "None";

    void Row(string text, string tip, string current, IReadOnlyList<string> first, IReadOnlyList<string> rest,
        string restTitle, Action<string> chosen, IReadOnlyList<string>? last = null, string lastTitle = "")
    {
        last ??= [];
        var row = new HBoxContainer { TooltipText = tip };
        row.AddChild(new Label { Text = text, TooltipText = tip });
        var options = new OptionButton { SizeFlagsHorizontal = SizeFlags.ExpandFill, TooltipText = tip };
        options.GetPopup().MaxSize = new Vector2I(0, 600);
        // A value the game never uses here, typed in by hand, still shows as the one chosen.
        if (current.Length > 0 && !first.Contains(current) && !rest.Contains(current) && !last.Contains(current))
            options.AddItem(current);
        foreach (string value in first) options.AddItem(value);
        if (rest.Count > 0)
        {
            options.AddSeparator(restTitle);
            foreach (string value in rest) options.AddItem(value);
        }
        if (last.Count > 0)
        {
            options.AddSeparator(lastTitle);
            foreach (string value in last) options.AddItem(value);
        }
        options.Selected = -1;
        for (int i = 0; i < options.ItemCount; i++)
            if (!options.IsItemSeparator(i) && options.GetItemText(i) == current)
                options.Selected = i;
        options.ItemSelected += index =>
        {
            string value = options.GetItemText((int)index);
            if (value != current) chosen(value);
        };
        row.AddChild(options);
        AddChild(row);
    }

    void Write(Node node, Target target, Func<IReadOnlyDictionary<string, object?>?, Dictionary<string, object?>> change,
        string action)
    {
        if (UndoRedo is null) return;
        UndoRedo.CreateAction(action);
        foreach (string age in target.Ages)
        {
            string meta = age.Length == 0 ? MapEdits.ParametersMeta : MapEdits.AgeParametersMeta(age);
            UndoRedo.AddDoMethod(node, GodotObject.MethodName.SetMeta, meta,
                MapEdits.ToVariant(change(target.Of(age))));
            if (node.HasMeta(meta))
                UndoRedo.AddUndoMethod(node, GodotObject.MethodName.SetMeta, meta, node.GetMeta(meta));
            else UndoRedo.AddUndoMethod(node, GodotObject.MethodName.RemoveMeta, meta);
        }
        UndoRedo.CommitAction();
        // Shows the new metadata.
        EditorInterface.Singleton.InspectObject(node);
    }

    static DropContents Catalog(string projectDir)
    {
        var dump = NewMaps.Open(ManifestStore.LoadRequest(projectDir));
        if (_catalog is { } found && found.Romfs == dump.Romfs) return found.Contents;
        var contents = DropContents.Read(dump);
        _catalog = (dump.Romfs, contents);
        return contents;
    }

    /// <summary>The actor a choice is written to: its kind, its ages, and its parameters in each.</summary>
    sealed class Target
    {
        public string Gyaml { get; private set; } = "";
        public string[] Ages { get; private init; } = [""];
        readonly Dictionary<string, IReadOnlyDictionary<string, object?>?> _parameters = new();

        /// <summary>The parameters the picker shows: those of the first age.</summary>
        public IReadOnlyDictionary<string, object?>? Parameters => Of(Ages[0]);

        public IReadOnlyDictionary<string, object?>? Of(string age) => _parameters.GetValueOrDefault(age);

        public static Target Of(Node node, string projectDir)
        {
            // An actor both ages share has a placement, and parameters, for each.
            string[] ages = node.HasMeta("ocarina_child_hash") && node.HasMeta("ocarina_adult_hash")
                ? ["child", "adult"] : [""];
            var target = new Target
            {
                Gyaml = node.HasMeta(PrefabPlacer.ActorMeta) ? node.GetMeta(PrefabPlacer.ActorMeta).AsString()
                    : System.IO.Path.GetFileNameWithoutExtension(node.SceneFilePath),
                Ages = ages,
            };
            ActorMaps? maps = null;
            var warnings = new List<string>();
            foreach (string age in ages)
            {
                string meta = age.Length == 0 ? MapEdits.ParametersMeta : MapEdits.AgeParametersMeta(age);
                // The actor's own edits, else the game's parameters, as Edit actor parameters copies them.
                var parameters = node.HasMeta(meta) ? MapEdits.Parameters(node, age, node.Name, warnings) : null;
                if (parameters is null)
                {
                    maps ??= ActorMaps.Open(projectDir);
                    var original = maps.PrefabSource(node) ?? maps.Placement(node, age);
                    parameters = original is null ? null : PlacementParameters.Of(original);
                    // A placement of the game names its kind exactly.
                    if (original is not null && !node.HasMeta(PrefabPlacer.ActorMeta)) target.Gyaml = original.Gyaml;
                }
                target._parameters[age] = parameters;
            }
            return target;
        }
    }
}
