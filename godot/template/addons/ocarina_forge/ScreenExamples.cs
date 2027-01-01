using Godot;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// The scene a new screen starts as: one of each kind that works as it is, to change in the 2D view. How they look is in a theme
/// they share (<see cref="Look"/>), so that a mod's screens go together, and change together.
/// </summary>
internal static class ScreenExamples
{
    /// <summary>The theme of the mod's screens. It is made with the first of them, and is the author's from then on.</summary>
    public const string Look = $"res://{OwnScreens.Folder}/look.tres";

    /// <summary>The type variation of a Label that is a heading.</summary>
    const string Title = GameLook.Heading;

    const string MovesName = "Moves";

    /// <summary>What a window hears while it is open: what Longshot calls it, a controller's button for it, and what it does.</summary>
    internal static readonly IReadOnlyList<(string Action, string Letter, string Words)> WindowKeys = [("confirm", "A", "Select"), ("back", "B", "Back")];

    static readonly Color Ink = new("f4ecdc"), Card = new("2a1c10e0"), Dark = new("120c06d0"), Line = new("8a765a"), Gold = new("d8b25c");

    /// <summary>What the scene of a new screen shows, said before it is made.</summary>
    public static string About(string kind) => kind switch
    {
        OwnScreens.Hud => "It starts with the time of day and a bar with Link's hearts, at the top of the screen. It is there as soon as the game is.",
        OwnScreens.Window => "It starts with a question and two buttons, which close it. A rule in Blocks shows it, and another hears which button was pressed.",
        OwnScreens.Page => "It starts with a heading, a list and a text beside it. Its tab comes after the game's Items.",
        OwnScreens.Label => "It starts with a name and a bar for how much health is left. You choose who it is over in the Inspector.",
        _ => "",
    };

    /// <summary>Makes the scene of a new screen and keeps it as one of the mod's.</summary>
    /// <param name="template">What of the game's it looks like (<see cref="ScreenTemplates"/>), or null for the simple one of its kind.</param>
    /// <returns>Its file.</returns>
    /// <exception cref="InvalidOperationException">It could not be written, or is there already.</exception>
    public static string Make(string kind, string name, ScreenTemplates.Template? template = null)
    {
        string path = OwnScreens.SceneOf(name);
        if (Godot.FileAccess.FileExists(path)) throw new InvalidOperationException($"{path} is already there.");
        DirAccess.MakeDirRecursiveAbsolute(ProjectSettings.GlobalizePath($"res://{OwnScreens.Folder}"));
        var theme = template is null ? Shared() : GameLook.Load();
        var root = template is not null ? template.Make() : kind switch { OwnScreens.Hud => Hud(), OwnScreens.Window => Window(), OwnScreens.Page => Page(), _ => Label() };
        try
        {
            root.Name = name;
            root.Theme = theme;
            root.SetMeta(ScreenMeta.Kind, kind);
            // (one that opens by itself for what is taken or given has said so)
            if (template is { ByRule: true } && !ScreenMeta.On(root, ScreenMeta.ByTaking) && !ScreenMeta.On(root, ScreenMeta.ByGiving)) root.SetMeta(ScreenMeta.ByRule, true);
            ToItsPlace(root);
            Own(root, root);
            using var packed = new PackedScene();
            var done = packed.Pack(root);
            Saved(done == Error.Ok ? ResourceSaver.Save(packed, path) : done, path);
        }
        finally { root.Free(); }
        return path;

        static Theme Shared()
        {
            if (!ResourceLoader.Exists(Look))
            {
                using var made = Theme();
                Saved(ResourceSaver.Save(made, Look), Look);
            }
            // (loaded and not the one that was made, so that the scene names the file and does not have a copy)
            return ResourceLoader.Load<Theme>(Look);
        }

        // (FindChildren also finds a ScrollContainer's own scroll bars, which are not to be saved.)
        static void Own(Node node, Node root)
        {
            foreach (var child in node.GetChildren())
            {
                child.Owner = root;
                Own(child, root);
            }
        }

        static void Saved(Error done, string path)
        {
            if (done != Error.Ok) throw new InvalidOperationException($"{path} could not be written: {done}.");
        }
    }

    // ---- the four ----

    /// <summary>All of the screen, in which nothing takes the mouse.</summary>
    internal static Control Whole()
    {
        var root = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
        root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        return root;
    }

    internal static T In<T>(Node parent, string name, T node) where T : Node
    {
        node.Name = name;
        parent.AddChild(node);
        return node;
    }

    static Control Hud()
    {
        var root = Whole();
        var box = In(root, "Box", new PanelContainer());
        box.SetAnchorsPreset(Control.LayoutPreset.CenterTop);
        box.GrowHorizontal = Control.GrowDirection.Both;
        (box.OffsetTop, box.OffsetBottom) = (20, 20);
        var rows = In(box, "Rows", new VBoxContainer());
        In(rows, "Clock", new Godot.Label { Text = "Time  {time:clock}", HorizontalAlignment = HorizontalAlignment.Center });
        var bar = In(rows, "Hearts", new ProgressBar { CustomMinimumSize = new Vector2(180, 14), ShowPercentage = false, Value = 60 });
        bar.SetMeta(ScreenMeta.Shows, "link:hearts");
        return root;
    }

    static Control Window()
    {
        var root = Whole();
        In(root, "Shade", new ColorRect { Color = new Color(0, 0, 0, 0.45f), MouseFilter = Control.MouseFilterEnum.Ignore }).SetAnchorsPreset(Control.LayoutPreset.FullRect);
        var middle = In(root, "Middle", new CenterContainer());
        middle.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        var rows = In(In(middle, "Box", new PanelContainer()), "Rows", new VBoxContainer());
        In(rows, "Heading", new Godot.Label { Text = "A question", ThemeTypeVariation = Title, HorizontalAlignment = HorizontalAlignment.Center });
        In(rows, "Words", new Godot.Label
        {
            Text = "You have {link:rupees} rupees. Do you want to spend some of them?", AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(420, 0),
            HorizontalAlignment = HorizontalAlignment.Center,
        });
        var choices = In(rows, "Choices", new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center });
        foreach (string choice in new[] { "Yes", "No" })
            In(choices, choice, new Godot.Button { Text = choice, CustomMinimumSize = new Vector2(120, 0) }).SetMeta(ScreenMeta.Closes, true);
        var keys = In(root, "Keys", new HBoxContainer { GrowHorizontal = Control.GrowDirection.Begin, GrowVertical = Control.GrowDirection.Begin, MouseFilter = Control.MouseFilterEnum.Ignore });
        (keys.AnchorLeft, keys.AnchorTop, keys.AnchorRight, keys.AnchorBottom) = (1, 1, 1, 1);
        (keys.OffsetLeft, keys.OffsetTop, keys.OffsetRight, keys.OffsetBottom) = (-32, -18, -32, -18);
        keys.AddThemeConstantOverride("separation", 28);
        foreach (var (action, letter, words) in WindowKeys)
        {
            var pair = In(keys, $"{words} row", new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore });
            pair.AddThemeConstantOverride("separation", 8);
            In(pair, words, new Godot.Label { Text = words });
            In(pair, $"{words} button", new Godot.Label { Text = letter }).SetMeta(ScreenMeta.Button, action);
        }
        Moves(root, middle);
        return root;
    }

    static Control Page()
    {
        // (the room Longshot gives a page, below the tabs)
        var (width, height, x, y) = ScreenScript.PageArea;
        var root = new MarginContainer { Position = new Vector2(x, y), Size = new Vector2(width, height), MouseFilter = Control.MouseFilterEnum.Ignore };
        foreach (string side in new[] { "margin_left", "margin_right" }) root.AddThemeConstantOverride(side, 90);
        foreach (string side in new[] { "margin_top", "margin_bottom" }) root.AddThemeConstantOverride(side, 28);
        var rows = In(root, "Rows", new VBoxContainer());
        In(rows, "Heading", new Godot.Label { Text = "A page of your own", ThemeTypeVariation = Title });
        In(rows, "Line", new HSeparator());
        var columns = In(rows, "Columns", new HBoxContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill });
        var list = In(columns, "List", new ScrollContainer { CustomMinimumSize = new Vector2(340, 0), HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled });
        var entries = In(list, "Entries", new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill });
        foreach (string entry in new[] { "First", "Second", "Third" }) In(entries, entry, new Godot.Button { Text = $"The {entry.ToLowerInvariant()} entry", Alignment = HorizontalAlignment.Left });
        var card = In(columns, "Card", new PanelContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill });
        In(card, "Words", new Godot.Label
        {
            Text = "Link has {link:hearts} of {link:maxHearts} hearts and {link:rupees} rupees.\nWrite what your page tells here.", AutowrapMode = TextServer.AutowrapMode.WordSmart,
            SizeFlagsVertical = Control.SizeFlags.Fill,
        });
        return root;
    }

    static Control Label()
    {
        var root = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        var rows = In(root, "Rows", new VBoxContainer());
        In(rows, "Who", new Godot.Label { Text = "{actor:name}", HorizontalAlignment = HorizontalAlignment.Center });
        var bar = In(rows, "Health", new ProgressBar { CustomMinimumSize = new Vector2(110, 10), ShowPercentage = false, Value = 70 });
        bar.SetMeta(ScreenMeta.Shows, "actor:health");
        // (as small as what is in it: it has no scene round it that would make it so)
        root.Size = Vector2.Zero;
        return root;
    }

    /// <summary>How the window comes and goes, to change in the Animation panel.</summary>
    /// <param name="inner">What comes from somewhere, a node right in the screen, or null for nothing.</param>
    /// <param name="from">Where it comes from, in px from where it is. As a rule from a little below.</param>
    /// <remarks>An animation has places and not anchors: until <see cref="ToItsPlace"/> it has how far it moves.</remarks>
    internal static void Moves(Control root, Control? inner, Vector2? from = null, float seconds = 0.2f)
    {
        var player = In(root, MovesName, new AnimationPlayer());
        var library = new AnimationLibrary();
        library.AddAnimation(ScreenReader.EnterName, Fade(".", 0, 1, 0.5f, inner, seconds));
        library.AddAnimation(ScreenReader.ExitName, Fade(".", 1, 0, 2, null, 0.2f));
        player.AddAnimationLibrary("", library);

        Animation Fade(string path, float first, float last, float ease, Control? comes, float length)
        {
            var animation = new Animation { Length = length };
            Key(animation, $"{path}:modulate", new Color(1, 1, 1, first), new Color(1, 1, 1, last), ease);
            if (comes is not null) Key(animation, $"{comes.Name}:position", from ?? new Vector2(0, 24), Vector2.Zero, ease);
            return animation;
        }

        static void Key(Animation animation, string path, Variant from, Variant to, float ease)
        {
            int track = animation.AddTrack(Animation.TrackType.Value);
            animation.TrackSetPath(track, path);
            animation.TrackInsertKey(track, 0, from, ease);
            animation.TrackInsertKey(track, animation.Length, to);
        }
    }

    /// <summary>Has what comes from somewhere end where it is, now that all of the screen is there: Godot puts it where the animation says.</summary>
    static void ToItsPlace(Control root)
    {
        if (root.GetNodeOrNull<AnimationPlayer>(MovesName)?.GetAnimation(ScreenReader.EnterName) is not { } enter) return;
        for (int track = 0; track < enter.GetTrackCount(); track++)
        {
            var path = enter.TrackGetPath(track);
            if (path.GetConcatenatedSubNames() != "position") continue;
            var place = ScreenReader.PlaceOf(root, new NodePath(path.GetConcatenatedNames()));
            for (int key = 0; key < enter.TrackGetKeyCount(track); key++) enter.TrackSetKeyValue(track, key, place + enter.TrackGetKeyValue(track, key).AsVector2());
        }
    }

    // ---- the theme ----

    static StyleBoxFlat Box(Color fill, Color border, int width, int round, float across, float down)
    {
        var box = new StyleBoxFlat { BgColor = fill, BorderColor = border, ContentMarginLeft = across, ContentMarginRight = across, ContentMarginTop = down, ContentMarginBottom = down };
        box.SetBorderWidthAll(width);
        box.SetCornerRadiusAll(round);
        return box;
    }

    static Theme Theme()
    {
        var theme = new Theme { DefaultFontSize = 20 };
        theme.SetColor("font_color", "Label", Ink);
        theme.AddType(Title);
        theme.SetTypeVariation(Title, "Label");
        theme.SetFontSize("font_size", Title, 32);
        theme.SetColor("font_color", Title, Gold);

        var focus = Box(Card, Gold, 3, 8, 16, 8);
        focus.DrawCenter = false;
        theme.SetStylebox("normal", "Button", Box(Card, Line, 1, 8, 16, 8));
        theme.SetStylebox("hover", "Button", Box(Card.Lightened(0.08f), Line, 1, 8, 16, 8));
        theme.SetStylebox("pressed", "Button", Box(Dark, Gold, 1, 8, 16, 8));
        theme.SetStylebox("disabled", "Button", Box(new Color(Card, 0.4f), new Color(Line, 0.4f), 1, 8, 16, 8));
        theme.SetStylebox("focus", "Button", focus);
        foreach (string colour in new[] { "font_color", "font_hover_color", "font_focus_color", "font_pressed_color" }) theme.SetColor(colour, "Button", Ink);
        theme.SetColor("font_disabled_color", "Button", new Color(Ink, 0.4f));

        foreach (string panel in new[] { "Panel", "PanelContainer" }) theme.SetStylebox("panel", panel, Box(Card, Line, 2, 12, 20, 14));
        theme.SetStylebox("background", "ProgressBar", Box(Dark, Line, 0, 4, 0, 0));
        theme.SetStylebox("fill", "ProgressBar", Box(Gold, Line, 0, 4, 0, 0));
        theme.SetColor("font_color", "ProgressBar", Ink);
        theme.SetFontSize("font_size", "ProgressBar", 14);
        theme.SetStylebox("separator", "HSeparator", new StyleBoxLine { Color = Line, Thickness = 2 });
        theme.SetStylebox("separator", "VSeparator", new StyleBoxLine { Color = Line, Thickness = 2, Vertical = true });
        theme.SetConstant("separation", "VBoxContainer", 10);
        theme.SetConstant("separation", "HBoxContainer", 16);
        return theme;
    }
}
