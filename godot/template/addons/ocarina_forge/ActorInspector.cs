using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// Shows what the game knows of the selected placed actors at the top of Godot's Inspector: what they are, what they
/// hold, when they are there, what they are linked to and their parameters (<see cref="ActorSettings"/>).
/// </summary>
[Tool]
internal partial class ActorInspector : EditorInspectorPlugin
{
    public EditorUndoRedoManager? UndoRedo { get; set; }

    public override bool _CanHandle(GodotObject? @object) => Actors(@object).Any();

    public override void _ParseBegin(GodotObject @object) =>
        AddCustomControl(new ActorInspectorPanel { UndoRedo = UndoRedo, Actors = [.. Actors(@object)] });

    /// <summary>The placed actors among what the Inspector shows. For several nodes that is an object of Godot's own.</summary>
    /// <remarks>Godot asks about nothing at all too, for each value of a JSON file it shows.</remarks>
    static IEnumerable<Node> Actors(GodotObject? shown) => shown switch
    {
        null => [],
        Node node => ActorSettings.IsPlaced(node) || ActorSettings.OwnIdOf(node) is not null ? [node] : [],
        _ when shown.GetClass() == "MultiNodeEdit" =>
            EditorInterface.Singleton.GetSelection().GetSelectedNodes().Where(ActorSettings.IsPlaced),
        _ => [],
    };
}

/// <summary>The sections themselves, of Godot's own property editors.</summary>
/// <remarks>
/// Signals go to methods, not to lambdas that keep a local: Godot cannot carry those over when the project's code is
/// built again, and prints several errors for each.
/// </remarks>
[Tool]
internal partial class ActorInspectorPanel : VBoxContainer, ISerializationListener
{
    public EditorUndoRedoManager? UndoRedo { get; set; }
    public Node[] Actors { get; set; } = [];

    // The sections the author closed stay closed on the next actor.
    static readonly HashSet<string> s_closed = new(StringComparer.Ordinal);

    readonly ActorSettings _settings = new();
    readonly List<EditorProperty> _editors = [];
    IReadOnlyList<(Node3D From, Node3D To)> _connected = [];
    ActorLines? _lines;
    string _shape = "";
    bool _refreshing, _listening;

    public override void _EnterTree() => Begin();

    public override void _ExitTree() => End();

    // The property editors can only show their values once they are ready.
    public override void _Ready() => _editors.ForEach(Update);

    /// <summary>The project's code is built again and loaded anew, which keeps this control but not what it was doing.</summary>
    public void OnBeforeSerialize() => End();

    public void OnAfterDeserialize() => Callable.From(Again).CallDeferred();

    void Again()
    {
        if (IsInsideTree()) Begin();
    }

    void Begin()
    {
        if (UndoRedo is null || _listening) return;
        _listening = true;
        _settings.UndoRedo = UndoRedo;
        UndoRedo.HistoryChanged += Later;
        UndoRedo.VersionChanged += Later;
        if (_editors.Count > 0) { Connect(); return; }
        Try(() => { _settings.Edit(Actors); Build(); Connect(); });
    }

    /// <summary>The 3D view's lines follow what they join as it is moved.</summary>
    public override void _Process(double delta) => _lines?.Show(_connected);

    void Connect()
    {
        _connected = _settings.Connected();
        if (_connected.Count > 0) _lines ??= new ActorLines();
        _lines?.Show(_connected);
    }

    void End()
    {
        if (UndoRedo is null || !_listening) return;
        _listening = false;
        UndoRedo.HistoryChanged -= Later;
        UndoRedo.VersionChanged -= Later;
        _lines?.Dispose();
        _lines = null;
    }

    // A change may rebuild the control it came from, so that waits for the change to finish.
    internal void Later()
    {
        if (_refreshing) return;
        _refreshing = true;
        Callable.From(Refresh).CallDeferred();
    }

    void Refresh()
    {
        _refreshing = false;
        if (!IsInsideTree()) return;
        Try(() =>
        {
            if (!_settings.Read()) return;
            if (Shape() != _shape) Build();
            else foreach (var editor in _editors) Update(editor);
            Connect();
        });
    }

    /// <summary>What decides which controls there are. The values are read by the controls.</summary>
    string Shape() => string.Join('\n', _settings.Fields.Select(field =>
        $"{field.Path}|{field.Type}|{field.HintText}|{field.Note}|{string.Join(',', field.Choices?.SelectMany(group => group.Values) ?? [])}"));

    void Build()
    {
        Clear();
        _shape = Shape();
        foreach (var section in _settings.Fields.GroupBy(field => field.Section))
        {
            var fold = new FoldableContainer { Name = section.Key, Title = section.Key, Folded = s_closed.Contains(section.Key) };
            fold.FoldingChanged += Folded;
            var rows = new VBoxContainer();
            fold.AddChild(rows);
            AddChild(fold);
            foreach (var field in section) rows.AddChild(field.Note.Length > 0 ? Note(field) : field.Press is not null ? new ActorButton(_settings, field) : Editor(field));
        }
        if (IsNodeReady()) _editors.ForEach(Update);
    }

    void Folded(bool folded)
    {
        foreach (var fold in GetChildren().OfType<FoldableContainer>())
            if (fold.Folded) s_closed.Add(fold.Title);
            else s_closed.Remove(fold.Title);
    }

    void Changed(StringName property, Variant value, StringName field, bool changing)
    {
        _settings.Change(property.ToString(), value);
        // A refused value changes no history, and shows why.
        Later();
    }

    void Clear()
    {
        _editors.Clear();
        foreach (var child in GetChildren())
        {
            RemoveChild(child);
            child.QueueFree();
        }
    }

    Control Editor(ActorField field)
    {
        bool fixedValue = field.Set is null;
        var editor = field.Choices is { } choices ? new ActorListProperty { Choices = choices }
            : field.Flag ? new ActorFlagProperty()
            : EditorInspector.InstantiatePropertyEditor(_settings, field.Type, field.Path, field.Hint, field.HintText,
                (uint)PropertyUsageFlags.Editor);
        // Metadata that is new to a node has Godot build the whole Inspector again, in the middle of a drag too.
        foreach (var number in editor.FindChildren("*", nameof(EditorSpinSlider), true, false))
            ((EditorSpinSlider)number).DeferredDragMode = true;
        editor.Name = field.Name;
        editor.SetObjectAndProperty(_settings, field.Path);
        editor.Label = field.Label;
        editor.TooltipText = field.Tip;
        editor.ReadOnly = fixedValue;
        editor.PropertyChanged += Changed;
        _editors.Add(editor);
        return editor;
    }

    static void Update(EditorProperty editor)
    {
        editor.UpdateProperty();
        // The revert arrow. Godot's own Inspector does this after each change.
        editor.Call("_update_editor_property_status");
    }

    static Control Note(ActorField field)
    {
        var row = new HBoxContainer { Name = field.Name, TooltipText = field.Tip };
        var text = new Label
        {
            Text = field.Note, TooltipText = field.Tip, MouseFilter = MouseFilterEnum.Pass,
            AutowrapMode = TextServer.AutowrapMode.WordSmart, SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        if (field.Warning)
        {
            var theme = EditorInterface.Singleton.GetEditorTheme();
            row.AddChild(new TextureRect
            {
                Texture = theme.GetIcon("NodeWarning", "EditorIcons"), StretchMode = TextureRect.StretchModeEnum.KeepCentered,
                SizeFlagsVertical = SizeFlags.ShrinkBegin,
            });
            text.AddThemeColorOverride("font_color", theme.GetColor("warning_color", "Editor"));
        }
        row.AddChild(text);
        return row;
    }

    void Try(Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex)
        {
            Clear();
            _shape = "";
            AddChild(Note(new ActorField("", "Problem", "", "")
                { Note = $"This actor's settings cannot be shown: {ex.Message}", Warning = true }));
            // What is wrong with a dump's file is said by the line itself.
            if (ex is not (ImportException or IOException or InvalidOperationException)) GD.PushError(ex.ToString());
        }
    }
}

/// <summary>A property chosen from a list with headings.</summary>
[Tool]
internal partial class ActorListProperty : EditorProperty
{
    public IReadOnlyList<(string Heading, IReadOnlyList<string> Values)> Choices { get; set; } = [];

    // As Godot's own lists in the Inspector look.
    readonly OptionButton _options = new()
        { ClipText = true, FitToLongestItem = false, Flat = true, ThemeTypeVariation = "EditorInspectorButton" };

    public override void _EnterTree()
    {
        if (_options.GetParent() is not null) return;
        _options.GetPopup().MaxSize = new Vector2I(0, 600);
        foreach (var (heading, values) in Choices)
        {
            if (values.Count == 0) continue;
            if (heading.Length > 0) _options.AddSeparator(heading);
            foreach (string value in values) _options.AddItem(value);
        }
        _options.ItemSelected += Chosen;
        AddChild(_options);
        AddFocusable(_options);
    }

    void Chosen(long index) => EmitChanged(GetEditedProperty(), _options.GetItemText((int)index));

    public override void _UpdateProperty()
    {
        string current = GetEditedObject().Get(GetEditedProperty()).AsString();
        int found = -1;
        for (int index = 0; index < _options.ItemCount && found < 0; index++)
            if (!_options.IsItemSeparator(index) && _options.GetItemText(index) == current) found = index;
        // One the game never uses here, set by hand, still shows as the one chosen.
        if (found < 0 && current.Length > 0)
        {
            _options.AddItem(current);
            found = _options.ItemCount - 1;
        }
        _options.Selected = found;
    }

    public override void _SetReadOnly(bool readOnly) => _options.Disabled = readOnly;
}

/// <summary>The name of a flag, with the project's and the game's offered as it is typed.</summary>
[Tool]
internal partial class ActorFlagProperty : EditorProperty
{
    readonly LineEdit _name = new() { PlaceholderText = "None" };

    public override void _EnterTree()
    {
        if (_name.GetParent() is not null) return;
        string project = ProjectSettings.GlobalizePath("res://");
        FlagSuggest.Attach(_name, () => GameFlagNames.Bools(project), Keep);
        _name.TextSubmitted += Submitted;
        _name.FocusExited += Keep;
        _name.FocusEntered += Request;
        AddChild(_name);
        AddFocusable(_name);
    }

    void Submitted(string text) => Keep();

    // The game's names are read in the background, the first time one is wanted.
    static void Request()
    {
        string project = ProjectSettings.GlobalizePath("res://");
        try { GameFlagNames.Request(project, ManifestStore.LoadRequest(project).Dump); }
        catch (InvalidOperationException) { }
    }

    void Keep()
    {
        if (_name.Text.Trim() != Current) EmitChanged(GetEditedProperty(), _name.Text);
    }

    string Current => GetEditedObject().Get(GetEditedProperty()).AsString();

    public override void _UpdateProperty()
    {
        // What is being typed is left alone.
        if (!_name.HasFocus() || _name.Text.Trim().Length == 0) _name.Text = Current;
    }

    public override void _SetReadOnly(bool readOnly) => _name.Editable = !readOnly;
}
