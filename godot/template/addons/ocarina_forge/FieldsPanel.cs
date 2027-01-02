using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>Sections of rows in the Inspector, of Godot's own property editors, for what a <see cref="FieldSettings"/> has.</summary>
/// <remarks>
/// Signals go to methods, not to lambdas that keep a local: Godot cannot carry those over when the project's code is
/// built again, and prints several errors for each.
/// (In a file of its own name: without one, Godot puts a class that two others are made from in twice at a build, and says so in red.)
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

    public override void _Notification(int what)
    {
        if (what == NotificationSortChildren) Callable.From(Fit).CallDeferred();
    }

    /// <summary>A text that wraps while the rows are laid out grows its section after the section got its place, and Godot leaves it at that: the last line was cut off.</summary>
    void Fit()
    {
        if (!IsInsideTree() || !GetChildren().OfType<FoldableContainer>().Any(fold => fold.Visible && fold.Size.Y < fold.GetCombinedMinimumSize().Y)) return;
        UpdateMinimumSize();
        QueueSort();
    }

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
        $"{field.Path}|{field.Type}|{field.HintText}|{field.Note}|{field.Beside is null}|{(field.Press is null ? "" : field.Label + field.Icon)}|{string.Join(',', field.Choices?.SelectMany(group => group.Values) ?? [])}"));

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
            foreach (var field in section) rows.AddChild(Line(field, field.Note.Length > 0 ? Note(field) : field.Show is not null ? field.Show() : field.Press is not null ? new FieldButton(Settings, field) : Editor(field)));
        }
        if (IsNodeReady()) _editors.ForEach(Update);
    }

    static Control Line(InspectorField field, Control shown)
    {
        if (field.Beside is null) return shown;
        var line = new HBoxContainer { Name = shown.Name };
        shown.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        line.AddChild(shown);
        line.AddChild(field.Beside());
        return line;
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
            : field.Clock ? field.Slider ? new HourProperty() : new ClockProperty()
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
