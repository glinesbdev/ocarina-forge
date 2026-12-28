using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>One line of a section of the Inspector: a property, or a remark.</summary>
/// <param name="Section">The section's title.</param>
/// <param name="Name">The property's name within its section.</param>
internal sealed record InspectorField(string Section, string Name, string Label, string Tip)
{
    public Variant.Type Type { get; init; } = Variant.Type.String;
    public PropertyHint Hint { get; init; }
    public string HintText { get; init; } = "";
    public Func<Variant> Get { get; init; } = () => default;
    /// <summary>Changes it, or is null when it can only be read.</summary>
    public Action<Variant>? Set { get; init; }
    /// <summary>Goes back to the game's value.</summary>
    public Action? Revert { get; init; }
    /// <summary>Whether it differs from the game's value.</summary>
    public Func<bool> Changed { get; init; } = () => false;
    /// <summary>The values of a list, in groups with a heading each.</summary>
    public IReadOnlyList<(string Heading, IReadOnlyList<string> Values)>? Choices { get; init; }
    /// <summary>It names a flag, so the box offers them.</summary>
    public bool Flag { get; init; }
    /// <summary>The names the box offers as one is typed, each with a remark. They are asked for each time, as the game's are read in the background.</summary>
    public Func<IEnumerable<(string Name, string Note, bool Dim)>>? Names { get; init; }
    /// <summary>A remark, or a warning, in place of a property.</summary>
    public string Note { get; init; } = "";
    public bool Warning { get; init; }
    /// <summary>It is a button with the label on it, in place of a property. Given what was chosen from its menu, if it has one.</summary>
    public Action<string>? Press { get; init; }
    public IReadOnlyList<string> Menu { get; init; } = [];

    public string Path => $"{Section}/{Name}";

    /// <summary>A text that can only be read. It may be longer than the Inspector is wide, so its tooltip has it whole.</summary>
    public static InspectorField Fixed(string section, string name, string label, string text, string tip) =>
        new(section, name, label, $"{text}\n{tip}") { Get = () => text };
}

/// <summary>Sections of rows in the Inspector, of Godot's own property editors, for what a <see cref="FieldSettings"/> has.</summary>
/// <remarks>
/// Signals go to methods, not to lambdas that keep a local: Godot cannot carry those over when the project's code is
/// built again, and prints several errors for each.
/// </remarks>
[Tool]
internal abstract partial class FieldsPanel : VBoxContainer, ISerializationListener
{
    public EditorUndoRedoManager? UndoRedo { get; set; }

    protected abstract FieldSettings Settings { get; }

    /// <summary>What the rows are, as a message says it: <c>This actor's settings</c>.</summary>
    protected abstract string About { get; }

    /// <summary>Reads what is shown for the first time.</summary>
    protected abstract void Open();

    /// <summary>The rows show what is there now.</summary>
    protected virtual void Shown() { }

    /// <summary>The panel goes, or the project's code is about to be loaded anew.</summary>
    protected virtual void Closed() { }

    // The sections the author closed stay closed on whatever is shown next.
    static readonly HashSet<string> s_closed = new(StringComparer.Ordinal);

    readonly List<EditorProperty> _editors = [];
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
        Settings.UndoRedo = UndoRedo;
        UndoRedo.HistoryChanged += Later;
        UndoRedo.VersionChanged += Later;
        if (_editors.Count > 0) { Shown(); return; }
        Try(() => { Open(); Build(); Shown(); });
    }

    void End()
    {
        if (UndoRedo is null || !_listening) return;
        _listening = false;
        UndoRedo.HistoryChanged -= Later;
        UndoRedo.VersionChanged -= Later;
        Closed();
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
            if (!Settings.Read()) return;
            if (Shape() != _shape) BuildAround();
            else foreach (var editor in _editors) Update(editor);
            Shown();
        });
    }

    /// <summary>Makes the controls anew, and the keyboard stays in the text that is typed: a remark beside it may come or go with a letter.</summary>
    void BuildAround()
    {
        var typed = GetViewport().GuiGetFocusOwner();
        string? at = typed is null ? null : _editors.Find(editor => editor.IsAncestorOf(typed))?.GetEditedProperty().ToString();
        var (line, column) = typed switch { TextEdit text => (text.GetCaretLine(), text.GetCaretColumn()), LineEdit text => (0, text.CaretColumn), _ => (0, -1) };
        Build();
        if (at is null || column < 0 || _editors.Find(editor => editor.GetEditedProperty().ToString() == at) is not { } same) return;
        foreach (var child in same.FindChildren("*", "Control", true, false))
        {
            if (child is TextEdit text) { text.GrabFocus(); text.SetCaretLine(line); text.SetCaretColumn(column); }
            else if (child is LineEdit field) { field.GrabFocus(); field.CaretColumn = column; }
            else continue;
            return;
        }
    }

    /// <summary>What decides which controls there are. The values are read by the controls.</summary>
    string Shape() => string.Join('\n', Settings.Fields.Select(field =>
        $"{field.Path}|{field.Type}|{field.HintText}|{field.Note}|{string.Join(',', field.Choices?.SelectMany(group => group.Values) ?? [])}"));

    void Build()
    {
        Clear();
        _shape = Shape();
        foreach (var section in Settings.Fields.GroupBy(field => field.Section))
        {
            var fold = new FoldableContainer { Name = section.Key, Title = section.Key, Folded = s_closed.Contains(section.Key) };
            fold.FoldingChanged += Folded;
            var rows = new VBoxContainer();
            fold.AddChild(rows);
            AddChild(fold);
            foreach (var field in section) rows.AddChild(field.Note.Length > 0 ? Note(field) : field.Press is not null ? new FieldButton(Settings, field) : Editor(field));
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
        Settings.Change(property.ToString(), value);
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

    Control Editor(InspectorField field)
    {
        bool fixedValue = field.Set is null;
        var editor = field.Choices is { } choices ? new ListProperty { Choices = choices }
            : field.Flag || field.Names is not null ? new NameProperty { Names = field.Names }
            : EditorInspector.InstantiatePropertyEditor(Settings, field.Type, field.Path, field.Hint, field.HintText,
                (uint)PropertyUsageFlags.Editor);
        // Metadata that is new to a node has Godot build the whole Inspector again, in the middle of a drag too.
        foreach (var number in editor.FindChildren("*", nameof(EditorSpinSlider), true, false))
            ((EditorSpinSlider)number).DeferredDragMode = true;
        editor.Name = field.Name;
        editor.SetObjectAndProperty(Settings, field.Path);
        editor.Label = field.Label;
        editor.TooltipText = field.Tip;
        editor.ReadOnly = fixedValue;
        editor.PropertyChanged += Changed;
        _editors.Add(editor);
        return editor;
    }

    static void Update(EditorProperty editor)
    {
        if (!Typing(editor)) editor.UpdateProperty();
        // The revert arrow. Godot's own Inspector does this after each change.
        editor.Call("_update_editor_property_status");
    }

    /// <summary>A text that is being typed differs from what was kept of it only by the space at its end, which the next word needs.</summary>
    static bool Typing(EditorProperty editor)
    {
        if (editor.GetViewport()?.GuiGetFocusOwner() is not { } field || !editor.IsAncestorOf(field)) return false;
        string? typed = field switch { LineEdit line => line.Text, TextEdit text => text.Text, _ => null };
        return typed is not null && editor.GetEditedObject().Get(editor.GetEditedProperty()) is { VariantType: Variant.Type.String } kept
            && typed.Length > 0 && typed.Trim() == kept.AsString().Trim();
    }

    static Control Note(InspectorField field)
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
            AddChild(Note(new InspectorField("", "Problem", "", "")
                { Note = $"{About} cannot be shown: {ex.Message}", Warning = true }));
            // What is wrong with a dump's file is said by the line itself.
            if (ex is not (ImportException or IOException or InvalidOperationException)) GD.PushError(ex.ToString());
        }
    }
}

/// <summary>A property chosen from a list with headings.</summary>
[Tool]
internal partial class ListProperty : EditorProperty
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

/// <summary>A name, with those there are offered as it is typed: the project's flags and the game's, or others.</summary>
[Tool]
internal partial class NameProperty : EditorProperty
{
    /// <summary>What is offered, or null for flags.</summary>
    public Func<IEnumerable<(string Name, string Note, bool Dim)>>? Names { get; set; }

    readonly LineEdit _name = new() { PlaceholderText = "None" };

    public override void _EnterTree()
    {
        if (_name.GetParent() is not null) return;
        string project = ProjectSettings.GlobalizePath("res://");
        if (Names is { } names) FlagSuggest.AttachNames(_name, "NameList", names, Keep);
        else FlagSuggest.Attach(_name, () => GameFlagNames.Bools(project), Keep);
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
        GameNames.Request();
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

/// <summary>A button among the properties of the Inspector, or one with a menu.</summary>
[Tool]
internal partial class FieldButton : MarginContainer
{
    readonly FieldSettings? _settings;
    readonly string _path = "";

    public FieldButton() { }

    public FieldButton(FieldSettings settings, InspectorField field)
    {
        (_settings, _path, Name) = (settings, field.Path, field.Name);
        if (field.Menu.Count == 0)
        {
            var button = new Godot.Button { Name = "Button", Text = field.Label, TooltipText = field.Tip, ClipText = true };
            button.Pressed += Pressed;
            AddChild(button);
            return;
        }
        var menu = new MenuButton { Name = "Button", Text = field.Label, TooltipText = field.Tip, ClipText = true, Flat = false };
        foreach (string item in field.Menu) menu.GetPopup().AddItem(item);
        menu.GetPopup().IndexPressed += Chosen;
        AddChild(menu);
    }

    void Pressed() => Say("");
    void Chosen(long index) => Say(GetNode<MenuButton>("Button").GetPopup().GetItemText((int)index));

    void Say(string chosen)
    {
        Node? at = GetParent();
        while (at is not null and not FieldsPanel) at = at.GetParent();
        _settings?.Press(_path, chosen);
        // A refused press changes no history, and shows why. (One that opens another scene takes the Inspector's rows along.)
        if (at is FieldsPanel panel && IsInstanceValid(panel)) panel.Later();
    }
}
