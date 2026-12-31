using Godot;

namespace OcarinaForge.Generated;

/// <summary>Whose line a row is: a trigger (When), a condition (If) or an action (Then).</summary>
public enum ForgeRole { When, If, Then }

/// <summary>What a badge or a footer says about a piece of work.</summary>
public enum ForgeStatus { Proven, Documented, Preview, Error, Saved, Muted }

/// <summary>The four kinds of button of the editors (see docs/research/editor-design-language.md).</summary>
public enum ForgeButtonKind { Primary, Secondary, Icon, Danger }

/// <summary>
/// The design language of Forge's editors, built once: tokens (colour, spacing, radius, icons) read from Godot's editor
/// theme and its scale, and the pieces made from them (<see cref="ForgeButton"/>, <see cref="ForgeBadge"/>,
/// <see cref="ForgeCard"/>, <see cref="ForgeRow"/>, <see cref="ForgeFooter"/>, <see cref="ForgePanel"/>). An editor uses
/// these and does not style controls by hand. Every lookup has a plain fallback, so a control built outside the editor
/// (a test) never throws. The rules: <c>docs/research/editor-design-language.md</c>.
/// </summary>
public static class ForgeUi
{
    // ---- the editor's theme and scale ----

    static Theme? EditorTheme => Engine.IsEditorHint() ? EditorInterface.Singleton?.GetEditorTheme() : null;

    /// <summary>The editor's scale (1 at normal size, 2 on a 4K screen).</summary>
    public static float Scale => Engine.IsEditorHint() && EditorInterface.Singleton is { } editor ? Math.Max(0.5f, editor.GetEditorScale()) : 1f;

    /// <summary>Design pixels times the editor scale.</summary>
    public static int Px(float design) => Mathf.RoundToInt(design * Scale);

    // Spacing and sizes, in design pixels (see the token table).
    public const float Gap = 6, Pad = 10, RowGap = 8, CardGap = 12, Radius = 6, FirstColumn = 200, SecondColumn = 200, LabelColumn = 76;

    /// <summary>A colour of the editor theme, or the fallback where the theme (or the editor) is not there.</summary>
    public static Color ThemeColor(string name, Color fallback)
    {
        var theme = EditorTheme;
        return theme is not null && theme.HasColor(name, "Editor") ? theme.GetColor(name, "Editor") : fallback;
    }

    /// <summary>An editor icon by name; null where the theme lacks it (never an error).</summary>
    public static Texture2D? Icon(string name)
    {
        var theme = EditorTheme;
        return !string.IsNullOrEmpty(name) && theme is not null && theme.HasIcon(name, "EditorIcons") ? theme.GetIcon(name, "EditorIcons") : null;
    }

    /// <summary>True in a dark editor theme.</summary>
    public static bool Dark => ThemeColor("base_color", new Color(0.16f, 0.16f, 0.16f)).Luminance < 0.5f;

    public static Color Accent => ThemeColor("accent_color", new Color(0.34f, 0.62f, 1f));
    public static Color Success => ThemeColor("success_color", new Color(0.45f, 0.95f, 0.5f));
    public static Color ErrorColor => ThemeColor("error_color", new Color(1f, 0.47f, 0.42f));
    public static Color Muted => ThemeColor("font_placeholder_color", new Color(1f, 1f, 1f, 0.45f));

    /// <summary>The colour of a row's icon and word: When blue, If amber, Then green.</summary>
    public static Color Role(ForgeRole role) => role switch
    {
        ForgeRole.When => Dark ? new Color(0.55f, 0.75f, 1f) : new Color(0.1f, 0.35f, 0.8f),
        ForgeRole.If => Dark ? new Color(1f, 0.75f, 0.3f) : new Color(0.7f, 0.42f, 0f),
        _ => Success,
    };

    /// <summary>The colour of a badge or status.</summary>
    public static Color Status(ForgeStatus status) => status switch
    {
        ForgeStatus.Proven or ForgeStatus.Saved => Success,
        ForgeStatus.Documented => Accent,
        ForgeStatus.Preview => Role(ForgeRole.If),
        ForgeStatus.Error => ErrorColor,
        _ => Muted,
    };

    /// <summary>The editor icon of a status: a check, a warning or an error mark.</summary>
    public static string StatusIcon(ForgeStatus status) => status switch
    {
        ForgeStatus.Proven or ForgeStatus.Saved or ForgeStatus.Documented => "StatusSuccess",
        ForgeStatus.Preview => "StatusWarning",
        ForgeStatus.Error => "StatusError",
        _ => "",
    };

    public static string RoleIcon(ForgeRole role) => role switch { ForgeRole.When => "Signals", ForgeRole.If => "VcsBranches", _ => "Terminal" };

    // ---- boxes ----

    /// <summary>A rounded box in the theme's colours. <paramref name="top"/> and <paramref name="bottom"/> choose which corners round.</summary>
    public static StyleBoxFlat Box(Color fill, Color border, bool top = true, bool bottom = true, float pad = Pad, int border_width = 1)
    {
        int r = Px(Radius);
        var box = new StyleBoxFlat
        {
            BgColor = fill, BorderColor = border,
            CornerRadiusTopLeft = top ? r : 0, CornerRadiusTopRight = top ? r : 0,
            CornerRadiusBottomLeft = bottom ? r : 0, CornerRadiusBottomRight = bottom ? r : 0,
        };
        box.SetBorderWidthAll(Math.Max(border_width, Px(border_width)));
        box.SetContentMarginAll(Px(pad));
        return box;
    }

    public static Color PanelFill => ThemeColor("dark_color_3", new Color(0.12f, 0.12f, 0.13f));
    public static Color CardFill => PanelFill.Lerp(ThemeColor("base_color", new Color(0.16f, 0.16f, 0.16f)), 0.5f);
    public static Color HeaderFill => ThemeColor("base_color", new Color(0.16f, 0.16f, 0.16f));
    public static Color Line => ThemeColor("contrast_color_1", new Color(0.45f, 0.45f, 0.45f)) with { A = 0.55f };

    // ---- small pieces ----

    /// <summary>A thin divider: vertical between header tools, horizontal as a rule.</summary>
    public static Control Divider(bool vertical = true) => new ColorRect
    {
        Color = Line, MouseFilter = Control.MouseFilterEnum.Ignore, Name = "Divider",
        CustomMinimumSize = vertical ? new Vector2(Math.Max(1, Px(1)), Px(22)) : new Vector2(0, Math.Max(1, Px(1))),
        SizeFlagsVertical = vertical ? Control.SizeFlags.ShrinkCenter : Control.SizeFlags.Fill,
    };

    /// <summary>A heading of a panel or a card's name: the main font, larger.</summary>
    public static Label Title(string text)
    {
        var label = new Label { Text = text, VerticalAlignment = VerticalAlignment.Center };
        label.AddThemeFontSizeOverride("font_size", (EditorTheme?.GetDefaultFontSize() is > 0 and var size ? size : 14) + Px(4));
        return label;
    }

    /// <summary>A hint, a path or a footnote: smaller and muted.</summary>
    public static Label Hint(string text, bool wrap = true)
    {
        var label = new Label { Text = text, AutowrapMode = wrap ? TextServer.AutowrapMode.WordSmart : TextServer.AutowrapMode.Off };
        label.AddThemeColorOverride("font_color", Muted);
        label.AddThemeFontSizeOverride("font_size", Math.Max(8, (EditorTheme?.GetDefaultFontSize() ?? 14) - Px(2)));
        return label;
    }

    /// <summary>An inline error: words in the error colour, hidden when there is nothing to say.</summary>
    public static Label Error() => new ForgeError();

    /// <summary>A row whose controls go on under it where there is no room for them beside each other.</summary>
    public static HFlowContainer Flow(string name)
    {
        var row = new HFlowContainer { Name = name, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        row.AddThemeConstantOverride("h_separation", Px(Gap));
        row.AddThemeConstantOverride("v_separation", Px(Gap));
        return row;
    }

    public static ForgeButton Button(ForgeButtonKind kind, string text = "", string icon = "", string tip = "", string name = "") =>
        new(kind, text, icon, tip, name);
}

/// <summary>An inline error: hidden when empty, in the error colour of the theme.</summary>
public partial class ForgeError : Label
{
    bool _painting;

    public ForgeError()
    {
        AutowrapMode = TextServer.AutowrapMode.WordSmart;
        Visible = false;
        CustomMinimumSize = new Vector2(ForgeUi.Px(240), 0);
        Name = "Error";
    }

    /// <summary>Shows the problems (one per line), or hides the label when there are none.</summary>
    public void Say(IEnumerable<string> problems)
    {
        Text = string.Join("\n", problems);
        Visible = Text.Length > 0;
    }

    public override void _Notification(int what)
    {
        if ((what == NotificationThemeChanged || what == NotificationEnterTree) && !_painting)
        {
            _painting = true;
            try { AddThemeColorOverride("font_color", ForgeUi.ErrorColor); }
            finally { _painting = false; }
        }
    }
}

/// <summary>A button of one of the four kinds. An icon is the editor's own, kept in step with the theme.</summary>
public partial class ForgeButton : Button
{
    readonly ForgeButtonKind _kind;
    string _icon;

    public ForgeButton(ForgeButtonKind kind, string text, string icon, string tip, string name)
    {
        _kind = kind;
        _icon = icon;
        Text = text;
        TooltipText = tip;
        if (name.Length > 0) Name = name;
        Flat = kind == ForgeButtonKind.Icon;
        FocusMode = FocusModeEnum.All;
        Look();
    }

    /// <summary>Changes the icon (for a toggle that shows another picture).</summary>
    public void SetIcon(string icon)
    {
        _icon = icon;
        Look();
    }

    public override void _Notification(int what)
    {
        if (what == NotificationThemeChanged || what == NotificationEnterTree) Look();
    }

    bool _looking;

    void Look()
    {
        if (_looking) return;
        _looking = true;
        try { LookNow(); }
        finally { _looking = false; }
    }

    void LookNow()
    {
        Icon = ForgeUi.Icon(_icon);
        if (_kind == ForgeButtonKind.Icon || _kind == ForgeButtonKind.Danger)
            CustomMinimumSize = new Vector2(ForgeUi.Px(30), ForgeUi.Px(28));
        if (_kind == ForgeButtonKind.Danger)
        {
            var danger = ForgeUi.ErrorColor;
            foreach (string state in new[] { "icon_normal_color", "icon_hover_color", "icon_pressed_color", "icon_focus_color", "font_color", "font_hover_color" })
                AddThemeColorOverride(state, danger);
        }
        if (_kind == ForgeButtonKind.Primary)
        {
            var accent = ForgeUi.Accent;
            var fill = ForgeUi.Box(accent.Darkened(0.15f), accent, pad: 6);
            AddThemeStyleboxOverride("normal", fill);
            AddThemeStyleboxOverride("hover", ForgeUi.Box(accent, accent.Lightened(0.2f), pad: 6));
            AddThemeStyleboxOverride("pressed", ForgeUi.Box(accent.Darkened(0.3f), accent, pad: 6));
            AddThemeStyleboxOverride("focus", ForgeUi.Box(Colors.Transparent, accent.Lightened(0.4f), pad: 6));
            foreach (string state in new[] { "font_color", "font_hover_color", "font_pressed_color", "font_focus_color", "icon_normal_color", "icon_hover_color", "icon_pressed_color", "icon_focus_color" })
                AddThemeColorOverride(state, Colors.White);
        }
    }
}

/// <summary>A pill with an icon, a word and a tooltip. Colour is never the only signal: the icon and the word say it too.</summary>
public partial class ForgeBadge : HBoxContainer
{
    readonly TextureRect _icon = new()
    {
        StretchMode = TextureRect.StretchModeEnum.KeepCentered, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
        MouseFilter = MouseFilterEnum.Pass,
    };
    readonly Label _word = new() { VerticalAlignment = VerticalAlignment.Center, MouseFilter = MouseFilterEnum.Pass };
    ForgeStatus _status = ForgeStatus.Muted;
    string? _iconName;

    public ForgeBadge()
    {
        Name = "Badge";
        Visible = false;
        AddThemeConstantOverride("separation", ForgeUi.Px(4));
        AddChild(_icon);
        AddChild(_word);
    }

    public ForgeStatus Status => _status;

    /// <summary>The word the badge shows.</summary>
    public string Word => _word.Text;

    /// <param name="icon">An editor icon to show instead of the status's own (a lock for "Game", a pencil for "Yours").</param>
    public void Set(ForgeStatus status, string word, string tip = "", string? icon = null)
    {
        _iconName = icon;
        _status = status;
        Visible = true;
        _word.Text = word;
        TooltipText = tip;
        Paint();
    }

    public override void _Notification(int what)
    {
        if (what == NotificationThemeChanged || what == NotificationEnterTree) Paint();
    }

    bool _painting;

    void Paint()
    {
        if (_painting) return;
        _painting = true;
        try { PaintNow(); }
        finally { _painting = false; }
    }

    void PaintNow()
    {
        var color = ForgeUi.Status(_status);
        _icon.Texture = ForgeUi.Icon(_iconName ?? ForgeUi.StatusIcon(_status));
        _icon.CustomMinimumSize = new Vector2(ForgeUi.Px(16), ForgeUi.Px(16));
        _icon.Modulate = color;
        _icon.Visible = _icon.Texture is not null;
        _word.AddThemeColorOverride("font_color", color);
    }
}

/// <summary>
/// A named card: a header with the name (editable or fixed), a badge and icon-button actions, and a body of rows. The
/// header holds nothing else.
/// </summary>
public partial class ForgeCard : PanelContainer
{
    readonly PanelContainer _head = new() { Name = "Header" };
    readonly HBoxContainer _actions = new() { Name = "Actions" };
    readonly Control _divider = ForgeUi.Divider();
    readonly TextureRect _kindIcon = new()
    {
        StretchMode = TextureRect.StretchModeEnum.KeepCentered, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
        Visible = false, MouseFilter = MouseFilterEnum.Ignore, Name = "KindIcon",
    };
    readonly MarginContainer _bodyMargin = new() { SizeFlagsHorizontal = SizeFlags.ExpandFill };
    string _iconName = "";
    Color _iconColor = Colors.White;
    bool _hover;
    bool _selected;

    /// <summary>A colour the card's fill leans toward (a kind: says, checks, does). Null for the plain card.</summary>
    public Color? Tint { get => _tint; set { _tint = value; Paint(); } }
    Color? _tint;

    /// <summary>The border when the card is neither selected nor hovered. Null for the plain line colour.</summary>
    public Color? Edge { get => _edge; set { _edge = value; Paint(); } }
    Color? _edge;

    /// <summary>When true the border lights up under the mouse.</summary>
    public bool Hoverable
    {
        get => _hoverable;
        set
        {
            _hoverable = value;
            if (!value) return;
            MouseEntered += () => { _hover = true; Paint(); };
            MouseExited += () => { _hover = false; Paint(); };
        }
    }
    bool _hoverable;

    /// <summary>A kind icon at the left of the header, in a colour.</summary>
    public void SetIcon(string icon, Color color)
    {
        _iconName = icon;
        _iconColor = color;
        Paint();
    }

    /// <summary>Lets the card take the height it is given (for a list card in a column).</summary>
    public void Fill()
    {
        SizeFlagsVertical = SizeFlags.ExpandFill;
        GetChild<Control>(0).SizeFlagsVertical = SizeFlags.ExpandFill;
        _bodyMargin.SizeFlagsVertical = SizeFlags.ExpandFill;
        Body.SizeFlagsVertical = SizeFlags.ExpandFill;
    }

    /// <summary>The editable name; null on a card with a fixed name.</summary>
    public LineEdit? NameEdit { get; }

    /// <summary>The name shown, when it is fixed.</summary>
    public Label? NameLabel { get; }

    /// <summary>The badge in the header.</summary>
    public ForgeBadge Badge { get; } = new();

    /// <summary>Where the rows go.</summary>
    public VBoxContainer Body { get; } = new() { Name = "Body" };

    /// <param name="name">The card's name.</param>
    /// <param name="editable">Whether the user can rename it where it is shown.</param>
    /// <param name="placeholder">What an empty editable name says (the default name the card would use).</param>
    public ForgeCard(string name, bool editable = true, string placeholder = "Name this rule")
    {
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
        var column = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        column.AddThemeConstantOverride("separation", 0);
        _head.MouseFilter = MouseFilterEnum.Pass;
        var named = new HBoxContainer { Name = "Named", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        named.AddThemeConstantOverride("separation", ForgeUi.Px(ForgeUi.Gap));
        named.AddChild(_kindIcon);
        if (editable)
        {
            NameEdit = new LineEdit
            {
                Name = "CardName", Text = name, PlaceholderText = placeholder, Flat = true,
                SizeFlagsHorizontal = SizeFlags.ExpandFill, SelectAllOnFocus = false,
                TooltipText = "The name of this card. Click to rename it.",
            };
            NameEdit.AddThemeFontSizeOverride("font_size", Math.Max(12, ForgeUi.Px(16)));
            named.AddChild(NameEdit);
        }
        else
        {
            NameLabel = ForgeUi.Title(name);
            NameLabel.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            named.AddChild(NameLabel);
        }
        _divider.Visible = false;
        var tools = new HBoxContainer { Name = "Tools" };
        tools.AddThemeConstantOverride("separation", ForgeUi.Px(ForgeUi.Gap));
        tools.AddChild(_divider);
        tools.AddChild(_actions);
        _actions.AddThemeConstantOverride("separation", ForgeUi.Px(4));
        // (where a card can be narrow, its buttons go under its name rather than out of sight)
        Container line = editable ? ForgeUi.Flow("Line") : new HBoxContainer { Name = "Line" };
        if (!editable) line.AddThemeConstantOverride("separation", ForgeUi.Px(ForgeUi.Gap));
        foreach (var part in new Control[] { named, Badge, tools }) line.AddChild(part);
        _head.AddChild(line);
        column.AddChild(_head);
        var body = _bodyMargin;
        foreach (string side in new[] { "left", "right", "top", "bottom" })
            body.AddThemeConstantOverride("margin_" + side, ForgeUi.Px(ForgeUi.Pad));
        Body.AddThemeConstantOverride("separation", ForgeUi.Px(ForgeUi.RowGap));
        body.AddChild(Body);
        column.AddChild(body);
        AddChild(column);
        Paint();
    }

    /// <summary>Adds an icon button (up, down, delete) to the header.</summary>
    public void AddAction(Button button)
    {
        _actions.AddChild(button);
        _divider.Visible = true;
    }

    /// <summary>Marks the card that holds the selection (the one whose code is marked).</summary>
    public bool Selected
    {
        get => _selected;
        set
        {
            if (_selected == value) return;
            _selected = value;
            Paint();
        }
    }

    public override void _Notification(int what)
    {
        if (what == NotificationThemeChanged || what == NotificationEnterTree) Paint();
    }

    bool _painting;

    void Paint()
    {
        if (_painting) return;
        _painting = true;
        try { PaintNow(); }
        finally { _painting = false; }
    }

    void PaintNow()
    {
        var border = _selected ? ForgeUi.Accent : _hover ? ForgeUi.Accent with { A = 0.6f } : _edge ?? ForgeUi.Line;
        var fill = _tint is { } tint ? ForgeUi.CardFill.Lerp(tint, 0.12f) : ForgeUi.CardFill;
        _kindIcon.Texture = ForgeUi.Icon(_iconName);
        _kindIcon.Visible = _kindIcon.Texture is not null;
        _kindIcon.Modulate = _iconColor;
        _kindIcon.CustomMinimumSize = new Vector2(ForgeUi.Px(18), ForgeUi.Px(18));
        AddThemeStyleboxOverride("panel", ForgeUi.Box(fill, border, pad: 0, border_width: _selected ? 2 : 1));
        _head.AddThemeStyleboxOverride("panel", ForgeUi.Box(ForgeUi.HeaderFill, border with { A = 0f }, bottom: false, pad: ForgeUi.Gap));
    }
}

/// <summary>
/// A labelled row: a coloured icon and word (When, If, Then), then fields in two aligned columns. The first column holds a
/// dropdown, the second the free field and is wide enough for a full flag name. A row joined to the next draws the thin
/// vertical line that makes the rows read top to bottom.
/// </summary>
public partial class ForgeRow : HBoxContainer
{
    readonly ForgeRole _role;
    readonly TextureRect _icon = new()
    {
        StretchMode = TextureRect.StretchModeEnum.KeepCentered, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
    };
    readonly Label _word = new() { VerticalAlignment = VerticalAlignment.Center };

    /// <summary>The first column (a dropdown).</summary>
    public HBoxContainer First { get; } = new() { Name = "First" };

    /// <summary>Both columns: side by side, or where there is no room for that, one under the other.</summary>
    readonly HFlowContainer _fields = ForgeUi.Flow("Fields");

    /// <summary>The second column (the free field, wide).</summary>
    public HFlowContainer Second { get; } = ForgeUi.Flow("Second");

    /// <summary>What is done with the whole row (duplicate, remove): at the right of its first line, or in a narrow card after its fields.</summary>
    public HBoxContainer Tools { get; } = new() { Name = "Tools", SizeFlagsVertical = SizeFlags.ShrinkBegin };

    /// <summary>How wide a row is that has room for its tools beside the fields.</summary>
    const float ToolsBeside = 520;

    /// <summary>True when another row follows, so the line is drawn down to it.</summary>
    public bool JoinNext { get; set; }

    public ForgeRow(ForgeRole role, string word)
    {
        _role = role;
        Name = word;
        _word.Text = word;
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
        AddThemeConstantOverride("separation", ForgeUi.Px(ForgeUi.Gap));
        _icon.CustomMinimumSize = new Vector2(ForgeUi.Px(24), ForgeUi.Px(24));
        _icon.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        _word.CustomMinimumSize = new Vector2(ForgeUi.Px(ForgeUi.LabelColumn - 30), 0);
        First.CustomMinimumSize = new Vector2(ForgeUi.Px(ForgeUi.FirstColumn), 0);
        Second.CustomMinimumSize = new Vector2(ForgeUi.Px(ForgeUi.SecondColumn), 0);
        First.AddThemeConstantOverride("separation", ForgeUi.Px(ForgeUi.Gap));
        First.ChildEnteredTree += child => { if (child is OptionButton choice) choice.SizeFlagsHorizontal = SizeFlags.ExpandFill; };
        First.SizeFlagsVertical = SizeFlags.ShrinkBegin;
        Tools.AddThemeConstantOverride("separation", ForgeUi.Px(ForgeUi.Gap));
        AddChild(_icon);
        AddChild(_word);
        _fields.AddChild(First);
        _fields.AddChild(Second);
        // (the icon and the word stay beside the first of two lines)
        _fields.Resized += () => AtTop(_top ?? (_fields.GetLineCount() > 1 || Second.GetLineCount() > 1 ? First : null));
        AddChild(_fields);
        AddChild(Tools);
        Resized += () => CallDeferred(MethodName.PlaceTools);
        Paint();
    }

    public ForgeRole Role => _role;

    void PlaceTools()
    {
        Container home = Size.X >= ForgeUi.Px(ToolsBeside) ? this : Second;
        if (Tools.GetParent() == home) return;
        Tools.GetParent()?.RemoveChild(Tools);
        home.AddChild(Tools);
    }

    /// <summary>For a row that can be several lines high: its icon, word and other fields stay beside the first line.</summary>
    /// <param name="like">A field of one line, whose height the first line has.</param>
    public void KeepAtTop(Control like)
    {
        foreach (var field in First.GetChildren().Concat(Second.GetChildren()).OfType<Control>().Where(field => field is not NameList))
            field.SizeFlagsVertical = SizeFlags.ShrinkBegin;
        _top = like;
        AtTop(like);
        like.Resized += () => AtTop(like);
    }

    /// <summary>The field whose line the icon and the word stay beside, whatever is under it.</summary>
    Control? _top;

    void AtTop(Control? like)
    {
        _icon.SizeFlagsVertical = like is null ? SizeFlags.ShrinkCenter : SizeFlags.ShrinkBegin;
        _word.SizeFlagsVertical = like is null ? SizeFlags.Fill : SizeFlags.ShrinkBegin;
        _icon.CustomMinimumSize = _icon.CustomMinimumSize with { Y = like?.Size.Y ?? ForgeUi.Px(24) };
        _word.CustomMinimumSize = _word.CustomMinimumSize with { Y = like?.Size.Y ?? 0 };
    }

    public override void _Notification(int what)
    {
        if (what == NotificationThemeChanged || what == NotificationEnterTree) Paint();
    }

    bool _painting;

    void Paint()
    {
        if (_painting) return;
        _painting = true;
        try { PaintNow(); }
        finally { _painting = false; }
    }

    void PaintNow()
    {
        var color = ForgeUi.Role(_role);
        _icon.Texture = ForgeUi.Icon(ForgeUi.RoleIcon(_role));
        _icon.Modulate = color;
        _word.AddThemeColorOverride("font_color", color);
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (!JoinNext) return;
        float x = _icon.Position.X + _icon.Size.X / 2f;
        float from = _icon.Position.Y + _icon.Size.Y + ForgeUi.Px(2);
        DrawLine(new Vector2(x, from), new Vector2(x, Size.Y + ForgeUi.Px(ForgeUi.RowGap) - ForgeUi.Px(2)), ForgeUi.Line, Math.Max(1, ForgeUi.Px(1)));
    }
}

/// <summary>
/// The status footer: the save state on the left (a check and "Autosaved", or the reason it is not saved), the controls
/// that leave the editor on the right.
/// </summary>
public partial class ForgeFooter : PanelContainer
{
    readonly ForgeBadge _state = new() { Name = "SaveState" };

    /// <summary>The controls on the right (a file name, Convert to script).</summary>
    public HBoxContainer Controls { get; } = new() { Name = "Controls" };

    public ForgeFooter()
    {
        Name = "Footer";
        var box = ForgeUi.Flow("Line");
        box.AddChild(_state);
        box.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
        Controls.AddThemeConstantOverride("separation", ForgeUi.Px(ForgeUi.Gap));
        box.AddChild(Controls);
        AddChild(box);
        Paint();
        Idle("Nothing to save yet.");
    }

    /// <summary>The save state shown: "Autosaved" with the time in its tooltip.</summary>
    public ForgeBadge State => _state;

    public void Saved(string word = "Autosaved", string tip = "") =>
        _state.Set(ForgeStatus.Saved, word, tip.Length > 0 ? tip : "Saved at " + DateTime.Now.ToString("HH:mm:ss") + ".");

    /// <summary>Not saved: the reason, in the error colour.</summary>
    public void NotSaved(string reason) => _state.Set(ForgeStatus.Error, "Not saved", reason);

    /// <summary>Nothing has been written yet (no icon, muted).</summary>
    public void Idle(string tip) => _state.Set(ForgeStatus.Muted, "Autosave is on", tip);

    public override void _Notification(int what)
    {
        if (what == NotificationThemeChanged || what == NotificationEnterTree) Paint();
    }

    bool _painting;

    void Paint()
    {
        if (_painting) return;
        _painting = true;
        try { AddThemeStyleboxOverride("panel", ForgeUi.Box(ForgeUi.PanelFill, ForgeUi.Line with { A = 0f }, pad: ForgeUi.Gap)); }
        finally { _painting = false; }
    }
}

/// <summary>
/// A panel of an editor: a title with tools on the same line (undo, redo, a divider, the primary button), a body, and a
/// footer.
/// </summary>
public partial class ForgePanel : PanelContainer
{
    /// <summary>The title line, with the tools at its right. Those it has no room for are under it.</summary>
    public HFlowContainer Tools { get; } = ForgeUi.Flow("Tools");

    /// <summary>Where the panel's content goes.</summary>
    public VBoxContainer Content { get; } = new() { Name = "Content", SizeFlagsVertical = SizeFlags.ExpandFill };

    readonly VBoxContainer _column = new() { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };

    public ForgePanel(string title)
    {
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
        SizeFlagsVertical = SizeFlags.ExpandFill;
        _column.AddThemeConstantOverride("separation", ForgeUi.Px(ForgeUi.Gap));
        var heading = ForgeUi.Title(title);
        heading.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        Tools.LastWrapAlignment = FlowContainer.LastWrapAlignmentMode.End;
        Tools.AddChild(heading);
        _column.AddChild(Tools);
        _column.AddChild(Content);
        AddChild(_column);
        Paint();
    }

    /// <summary>Adds the footer under the content.</summary>
    public void SetFooter(Control footer) => _column.AddChild(footer);

    public override void _Notification(int what)
    {
        if (what == NotificationThemeChanged || what == NotificationEnterTree) Paint();
    }

    bool _painting;

    void Paint()
    {
        if (_painting) return;
        _painting = true;
        try { AddThemeStyleboxOverride("panel", ForgeUi.Box(ForgeUi.PanelFill, ForgeUi.Line, pad: ForgeUi.Pad)); }
        finally { _painting = false; }
    }
}
