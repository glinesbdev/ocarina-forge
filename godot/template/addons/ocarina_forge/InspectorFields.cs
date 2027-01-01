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
    /// <summary>The editor's icon before a button's label. A button with one is a line to read, so it is flat and begins at the left.</summary>
    public string Icon { get; init; } = "";
    /// <summary>Its number is a time of day in minutes: one to set, or one to look at with a slider.</summary>
    public bool Clock { get; init; }
    public bool Slider { get; init; }
    /// <summary>A control of its own in place of a property: a picture.</summary>
    public Func<Control>? Show { get; init; }
    /// <summary>A small control at the end of its line.</summary>
    public Func<Control>? Beside { get; init; }

    public string Path => $"{Section}/{Name}";

    /// <summary>A text that can only be read. It may be longer than the Inspector is wide, so its tooltip has it whole.</summary>
    public static InspectorField Fixed(string section, string name, string label, string text, string tip) =>
        new(section, name, label, $"{text}\n{tip}") { Get = () => text };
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
            if (field.Icon.Length > 0)
                (button.Icon, button.Flat, button.Alignment) = (EditorInterface.Singleton.GetEditorTheme().GetIcon(field.Icon, "EditorIcons"), true, HorizontalAlignment.Left);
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
