using Godot;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>The flags the project's mod adds, and which flag shows an actor.</summary>
[Tool]
public partial class FlagDock : VBoxContainer
{
    public EditorUndoRedoManager? UndoRedo { get; set; }

    readonly ItemList _flags = new()
    {
        SizeFlagsVertical = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, 120),
    };
    readonly LineEdit _name = new() { PlaceholderText = "Flag name, such as MyMod_MetSaria" };
    readonly OptionButton _kind = new();
    readonly CheckBox _on = new() { Text = "Starts on" };
    readonly SpinBox _number = new()
    {
        MinValue = int.MinValue, MaxValue = int.MaxValue, Step = 1, Prefix = "Starts at", Visible = false,
    };
    readonly LineEdit _note = new() { PlaceholderText = "What it is for (kept in the project only)" };
    readonly LineEdit _condition = new()
    {
        PlaceholderText = "Flag that shows the selected actors",
        TooltipText = "One of the flags above, or any on/off flag of the game by its name.",
    };
    readonly Godot.Button _save = ForgeUi.Button(ForgeButtonKind.Primary, "Save flag", "Save", "", "SaveFlag");
    readonly Godot.Button _remove = new() { Text = "Remove flag" };
    readonly Label _status = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart };

    string _project = "";
    List<ProjectFlag> _listed = [];

    public override void _Ready()
    {
        if (GetChildCount() > 0) return;
        Name = "Flags";
        _project = ProjectSettings.GlobalizePath("res://");

        AddChild(new Label { Text = "Project flags" });
        AddChild(new Label
        {
            Text = "A flag your mod adds lasts until the game quits. No save keeps it.",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
        });
        AddChild(_flags);
        AddChild(_name);
        _kind.AddItem("On or off");
        _kind.AddItem("Number");
        _kind.ItemSelected += _ => ShowStart();
        AddChild(_kind);
        AddChild(_on);
        AddChild(_number);
        AddChild(_note);
        var edit = new HBoxContainer();
        edit.AddChild(_save);
        edit.AddChild(_remove);
        var reload = ForgeUi.Button(ForgeButtonKind.Secondary, "Reload", "Reload", "Reads mod/flags.json again.");
        reload.Pressed += Refresh;
        edit.AddChild(reload);
        AddChild(edit);
        _save.Pressed += () => Try(SaveFlag);
        _remove.Pressed += () => Try(RemoveFlag);
        _flags.ItemSelected += at => Choose((int)at);

        AddChild(new HSeparator());
        AddChild(new Label { Text = "Selected actors" });
        AddChild(_condition);
        Condition("Show while on", "The game places the selected actors only while the flag is on.",
            nodes => Show(nodes, whileOff: false));
        Condition("Show while off", "The game places the selected actors only while the flag is off.",
            nodes => Show(nodes, whileOff: true));
        Condition("Always show", "The selected actors have no condition, even if the game gives them one.",
            nodes => Set(nodes, new Godot.Collections.Dictionary(), "Always shown"));
        Condition("Remove my condition", "An actor of the game goes back to the game's condition. A copy, a new "
            + "actor, or a prefab's part then has none.", nodes => Set(nodes, null, "Condition removed"));
        Condition("What shows them?", "Says what condition each selected actor was given here.", Report);
        AddChild(_status);
        Refresh();
    }

    void Refresh()
    {
        var content = ProjectFlags.Read(_project);
        _listed = content.Flags;
        _flags.Clear();
        foreach (var flag in _listed)
            _flags.AddItem(flag.Number
                ? $"{flag.Name}: number, starts at {flag.Default}"
                : $"{flag.Name}: starts {(flag.Default != 0 ? "on" : "off")}");
        // Saving over entries that could not be read would lose them.
        _save.Disabled = _remove.Disabled = content.Problems.Count > 0;
        if (content.Problems.Count > 0)
            _status.Text = "Correct the file, then press Reload.\n" + string.Join("\n", content.Problems);
    }

    void Choose(int at)
    {
        if (at < 0 || at >= _listed.Count) return;
        var flag = _listed[at];
        _name.Text = flag.Name;
        _kind.Selected = flag.Number ? 1 : 0;
        _on.ButtonPressed = !flag.Number && flag.Default != 0;
        _number.Value = flag.Number ? flag.Default : 0;
        _note.Text = flag.Note;
        if (!flag.Number) _condition.Text = flag.Name;
        ShowStart();
    }

    void ShowStart()
    {
        _on.Visible = _kind.Selected == 0;
        _number.Visible = _kind.Selected == 1;
    }

    void SaveFlag()
    {
        string name = _name.Text.Trim();
        bool number = _kind.Selected == 1;
        // A number typed and not yet entered counts too.
        _number.Apply();
        var flag = new ProjectFlag(name, number, number ? (int)_number.Value : _on.ButtonPressed ? 1 : 0,
            _note.Text.Trim());
        string? taken = null;
        if (ProjectFlags.NameProblem(name) is null && GameHas(name))
            taken = " The game has a flag of that name already, so the export will not add this one.";
        ProjectFlags.Put(_project, flag);
        if (!number) _condition.Text = name;
        Refresh();
        _status.Text = $"Saved {name} in mod/{ProjectFlags.FileName}. The next export adds it to the game.{taken}";
        EditorInterface.Singleton.GetResourceFilesystem().Scan();
    }

    void RemoveFlag()
    {
        string name = _name.Text.Trim();
        bool removed = ProjectFlags.Remove(_project, name);
        Refresh();
        _status.Text = removed
            ? $"Removed {name}. Actors it shows keep their condition, and the export warns about them."
            : "Choose one of the project's flags in the list.";
    }

    bool GameHas(string name)
    {
        try
        {
            var dump = OcarinaForge.Import.DumpFolder.Open(ManifestStore.LoadRequest(_project).Dump);
            return ProjectFlags.Game(dump, out _).ContainsKey(OcarinaForge.Import.Murmur3.Hash32(name));
        }
        catch (Exception ex) when (ex is InvalidOperationException or OcarinaForge.Import.ImportException
            or IOException)
        {
            // The export checks the name again.
            return false;
        }
    }

    void Show(Node[] nodes, bool whileOff)
    {
        string flag = _condition.Text.Trim();
        if (ProjectFlags.NameProblem(flag) is { } why)
        {
            _status.Text = why;
            return;
        }
        if (_listed.FirstOrDefault(item => item.Name == flag) is { Number: true })
        {
            _status.Text = $"{flag} holds a number. Only an on/off flag can show an actor.";
            return;
        }
        Set(nodes, MapEdits.ToVariant(new PlacementCondition(flag, whileOff).Value).AsGodotDictionary(),
            $"Shown while {flag} is {(whileOff ? "off" : "on")}");
    }

    /// <summary>Gives the nodes a condition, or takes it away, as one step to undo.</summary>
    void Set(Node[] nodes, Godot.Collections.Dictionary? condition, string done)
    {
        if (UndoRedo is null) return;
        const string meta = PrefabPlacer.PresenceMeta;
        UndoRedo.CreateAction(done);
        foreach (var node in nodes)
        {
            if (condition is not null)
                UndoRedo.AddDoMethod(node, GodotObject.MethodName.SetMeta, meta, condition.Duplicate());
            else if (node.HasMeta(meta)) UndoRedo.AddDoMethod(node, GodotObject.MethodName.RemoveMeta, meta);
            if (node.HasMeta(meta))
                UndoRedo.AddUndoMethod(node, GodotObject.MethodName.SetMeta, meta, node.GetMeta(meta));
            else if (condition is not null) UndoRedo.AddUndoMethod(node, GodotObject.MethodName.RemoveMeta, meta);
        }
        UndoRedo.CommitAction();
        // Shows the new metadata. With more nodes selected, inspecting one would leave only it selected.
        if (nodes.Length == 1) EditorInterface.Singleton.InspectObject(nodes[0]);
        _status.Text = $"{done}: {Names(nodes)}. Save the scene, then export the mod.";
    }

    void Report(Node[] nodes) => _status.Text = string.Join("\n", nodes.Select(node =>
    {
        var warnings = new List<string>();
        var (said, condition) = MapEdits.Condition(node, node.Name.ToString(), warnings);
        if (warnings.Count > 0) return warnings[0];
        if (!said)
            return node.HasMeta(PrefabPlacer.SourceMeta) ? $"{node.Name}: no condition."
                : $"{node.Name}: nothing set here. An actor of the game keeps the game's condition, if any.";
        return condition is null ? $"{node.Name}: always shown."
            : $"{node.Name}: shown while {condition.Flag} is {(condition.WhileOff ? "off" : "on")}.";
    }));

    static string Names(Node[] nodes) => nodes.Length == 1 ? nodes[0].Name.ToString() : $"{nodes.Length} actors";

    void Condition(string text, string tip, Action<Node[]> pressed)
    {
        var button = new Godot.Button { Text = text, TooltipText = tip };
        button.Pressed += () => Try(() =>
        {
            // A prefab's part has a condition whether it shows a model or is a marker.
            Node[] actors = [.. EditorInterface.Singleton.GetSelection().GetSelectedNodes()
                .Where(node => MapEditDock.IsActor(node) || node.HasMeta(PrefabPlacer.SourceMeta))];
            if (actors.Length == 0) _status.Text = "Select actors in a map's Actors scene.";
            else pressed(actors);
        });
        AddChild(button);
    }

    void Try(Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex)
        {
            _status.Text = ex.Message;
            GD.PushError(ex.ToString());
        }
    }
}
