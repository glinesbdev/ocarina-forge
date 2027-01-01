using Godot;
using System.Text.RegularExpressions;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>The metadata a screen's settings are kept in, on the nodes of its scene. (Godot's own Inspector leaves out names that begin with an underscore.)</summary>
internal static class ScreenMeta
{
    public const string Kind = "_screen", ByRule = "_screen_by_rule", ByTaking = "_screen_by_taking", ByGiving = "_screen_by_giving", Stays = "_screen_stays", There = "_screen_there", Hides = "_screen_hides", WithoutHud = "_screen_without_hud", Tab = "_screen_tab", After = "_screen_after",
        Over = OwnScreens.OverMeta, Above = "_screen_above", Within = "_screen_within", Through = "_screen_through", Stands = "_screen_stands", OverLink = "_screen_over_link";

    public const string While = "_screen_while", Unless = "_screen_unless", Shows = "_screen_shows", Item = "_screen_item", Closes = "_screen_closes", Button = "_screen_button", Taken = "_screen_taken";

    public static string Text(Node node, string meta) => node.HasMeta(meta) ? node.GetMeta(meta).AsString().Trim() : "";
    public static bool On(Node node, string meta) => node.HasMeta(meta) && node.GetMeta(meta).AsBool();
    public static double Number(Node node, string meta, double usual) => node.HasMeta(meta) ? node.GetMeta(meta).AsDouble() : usual;

    /// <summary>What the game is doing while a screen is there, as the bits of a number (<see cref="GameDoing"/>). One that an older Forge had stay without the HUD was always there.</summary>
    public static int ThereIn(Node root) => root.HasMeta(There) ? root.GetMeta(There).AsInt32() & GameDoing.Every : On(root, WithoutHud) ? GameDoing.Every : 1;

    /// <summary>What it hides of the game's own HUD, as the bits of a number (<see cref="GameHud"/>).</summary>
    public static int HidesIn(Node root) => root.HasMeta(Hides) ? root.GetMeta(Hides).AsInt32() & GameHud.Every : 0;

    /// <summary>What a scene is as a screen, or null for one that is none: a part of others, or not Forge's to know.</summary>
    public static string? KindOf(Node root) => Text(root, Kind) is { Length: > 0 } kind && OwnScreens.Kinds.Any(known => known.Kind == kind) ? kind : null;
}

/// <summary>
/// Reads a scene of Control nodes as a screen of the mod's (<see cref="OwnScreen"/>). The scene is laid out once with the project's
/// theme, and not with the editor's, which what is open in the 2D view would have here.
/// </summary>
internal static class ScreenReader
{
    /// <summary>The project's window, which a screen without a parent is laid out in.</summary>
    static Vector2I Window => new(ProjectSettings.GetSetting("display/window/size/viewport_width", 1280).AsInt32(), ProjectSettings.GetSetting("display/window/size/viewport_height", 720).AsInt32());

    /// <summary>A scene that is laid out, for as long as it is looked at.</summary>
    sealed class Stage : IDisposable
    {
        readonly SubViewport _view = new() { RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled, GuiDisableInput = true, ProcessMode = Node.ProcessModeEnum.Disabled };
        public Node Root { get; }

        public Stage(string scene) : this(Open(scene), scene) { }

        /// <param name="root">The scene, which is the stage's from here on.</param>
        /// <param name="scene">What it is called where it is said to be wrong.</param>
        public Stage(Node root, string scene)
        {
            Root = root;
            _view.Size = Window;
            // (what the project's theme does not say is as in the game, and not as in Godot's editor)
            var usual = new Control { Theme = ThemeDB.GetDefaultTheme(), Size = Window };
            var project = new Control { Size = Window };
            if (ProjectSettings.GetSetting("gui/theme/custom", "").AsString() is { Length: > 0 } theme && ResourceLoader.Exists(theme)) project.Theme = ResourceLoader.Load(theme) as Theme;
            _view.AddChild(usual);
            usual.AddChild(project);
            project.AddChild(Root);
            // (the window takes nothing more while the scene that runs still starts, which is where an older Forge's Main.cs exports)
            var tree = (SceneTree)Engine.GetMainLoop();
            (tree.CurrentScene ?? tree.Root).AddChild(_view);
            // (without it nothing has a size or a theme, and the screen would be kept as nothing)
            if (!_view.IsInsideTree())
            {
                _view.Free();
                throw new InvalidOperationException($"{scene} could not be laid out: Godot is still starting.");
            }
            // A text's height is known with its width, which it has from what it is in, and that grows with it.
            for (int pass = 0; pass < 3; pass++) Sort(Root);
        }

        static Node Open(string scene)
        {
            using var packed = ResourceLoader.Load<PackedScene>(scene, "", ResourceLoader.CacheMode.IgnoreDeep) ?? throw new InvalidOperationException($"{scene} could not be opened.");
            return packed.Instantiate();
        }

        static void Sort(Node node)
        {
            if (node is Container container) container.Notification((int)Container.NotificationSortChildren);
            foreach (var child in node.GetChildren()) Sort(child);
        }

        public void Dispose()
        {
            _view.GetParent()?.RemoveChild(_view);
            _view.Free();
        }
    }

    /// <summary>The screen a saved scene is, or null for a scene that is none.</summary>
    /// <exception cref="InvalidOperationException">It cannot be opened, or its root is no Control.</exception>
    public static OwnScreen? Read(string scene)
    {
        using var stage = new Stage(scene);
        return Read(scene, stage.Root);
    }

    static OwnScreen? Read(string scene, Node root)
    {
        if (ScreenMeta.KindOf(root) is not { } kind) return null;
        if (root is not Control control) throw new InvalidOperationException($"{scene} is left out: the topmost node of a screen is a Control, and this is a {root.GetClass()}.");
        Settle(root);
        var motions = Motions(root);
        var made = Made(control, root, motions);
        List<string> still = [.. Players(root).SelectMany(player => OfPlayer(player, root)).Select(said => $"its animation {said}")];
        if (still.Count > 0) made = made with { LeftOut = [.. made.LeftOut ?? [], .. still] };
        bool taking = kind == OwnScreens.Hud && ScreenMeta.On(root, ScreenMeta.ByTaking), giving = kind == OwnScreens.Hud && !taking && ScreenMeta.On(root, ScreenMeta.ByGiving);
        return new OwnScreen(scene, kind, made, taking || giving || ScreenMeta.On(root, ScreenMeta.ByRule),
            kind is OwnScreens.Hud or OwnScreens.Label && ScreenMeta.ThereIn(root) is var there and not 1 ? GameDoing.From(there) : null,
            ScreenMeta.Text(root, ScreenMeta.Tab), ScreenMeta.Text(root, ScreenMeta.After) is { Length: > 0 } after ? after : "items", ScreenMeta.Text(root, ScreenMeta.Over),
            ScreenMeta.Number(root, ScreenMeta.Above, OwnScreens.UsualHeight), ScreenMeta.Number(root, ScreenMeta.Within, 20), ScreenMeta.On(root, ScreenMeta.Through),
            taking, ScreenMeta.Number(root, ScreenMeta.Stays, OwnScreens.UsualStay),
            kind != OwnScreens.Page && ScreenMeta.HidesIn(root) is var hidden and not 0 ? GameHud.From(hidden) : null,
            kind == OwnScreens.Label && ScreenMeta.Text(root, ScreenMeta.Stands) is { Length: > 0 } end ? end : null, giving, kind == OwnScreens.Hud && ScreenMeta.On(root, ScreenMeta.OverLink));
    }

    /// <summary>
    /// Where a node is in a screen that is only being made, on a screen of the usual size. A box grows with what is in it, and has its
    /// size, and the place that hangs on it, only once it is laid out.
    /// </summary>
    /// <exception cref="InvalidOperationException">It could not be laid out.</exception>
    public static Vector2 PlaceOf(Control root, NodePath node)
    {
        // (a copy, so that nothing of being laid out is kept in the one that is made)
        using var stage = new Stage(root.Duplicate(), root.Name);
        return stage.Root.GetNode<Control>(node).Position;
    }

    /// <summary>What of a node of an open scene the game will not have, as the Inspector says it. Null for one that is not there at all.</summary>
    public static List<string>? LeftOutOf(Node node)
    {
        if (node is not Control control) return node is AnimationPlayer player && ScreenInspector.RootOf(node) is { } root ? [.. OfPlayer(player, root).Select(said => $"the animation {said}")] : null;
        if (!ScreenScript.Known.Contains(ClassOf(control))) return null;
        return LeftOut(control);
    }

    // ---- a node ----

    /// <summary>The class <see cref="ScreenScript"/> has for a node: a box or a flow is one of two there, and is one with a way it goes here.</summary>
    public static string ClassOf(Control control) => control.GetClass() switch
    {
        "BoxContainer" => ((BoxContainer)control).Vertical ? "VBoxContainer" : "HBoxContainer",
        "FlowContainer" => ((FlowContainer)control).Vertical ? "VFlowContainer" : "HFlowContainer",
        "ReferenceRect" => "Control",
        var name => name,
    };

    static ScreenNode Made(Control control, Node root, Dictionary<Node, (ScreenMotion? Enter, ScreenMotion? Exit, ScreenTurn? Turn)> motions)
    {
        string kind = ClassOf(control);
        if (!ScreenScript.Known.Contains(kind)) return new ScreenNode { Name = control.Name, Class = kind };
        var needs = control.GetCombinedMinimumSize();
        var least = control.CustomMinimumSize;
        var (enter, exit, turn) = motions.GetValueOrDefault(control);
        var tint = control.Modulate;
        // (a node that comes out of nothing is as clear as it ends)
        if (tint.A == 0 && enter?.Opacity is { } opacity) tint.A = opacity[1];
        var children = control.GetChildren().Where(child => child is not (Control { Visible: false } or Node2D { Visible: false } or AnimationPlayer)).Select(child => child is Control inner
            ? Made(inner, root, motions) : new ScreenNode { Name = child.Name, Class = child.GetClass() }).ToList();
        var said = LeftOut(control);
        var most = control.GetCombinedMaximumSize();
        var (moved, zoom) = Pose.Of(control).Drawn(control);
        var node = new ScreenNode
        {
            Name = control.Name, Class = kind,
            Anchors = [control.AnchorLeft, control.AnchorTop, control.AnchorRight, control.AnchorBottom],
            Offsets = [control.OffsetLeft, control.OffsetTop, control.OffsetRight, control.OffsetBottom],
            Size = [control.Size.X, control.Size.Y], Needs = [needs.X, needs.Y], Least = [least.X, least.Y], Most = most.X < 0 && most.Y < 0 ? null : [most.X, most.Y],
            Moved = moved.IsZeroApprox() ? null : [moved.X, moved.Y], Zoom = Mathf.IsEqualApprox(zoom, 1) ? null : zoom,
            Grow = [(int)control.GrowHorizontal, (int)control.GrowVertical], Flags = [(int)control.SizeFlagsHorizontal, (int)control.SizeFlagsVertical], Ratio = control.SizeFlagsStretchRatio,
            Tint = tint == Colors.White ? null : Colour(tint), OwnTint = control.SelfModulate == Colors.White ? null : Colour(control.SelfModulate), Clips = control.ClipContents,
            While = Named(control, ScreenMeta.While), Unless = Named(control, ScreenMeta.Unless), Enter = enter, Exit = control == root ? exit : null,
            LeftOut = said.Count > 0 ? said : null, Children = children.Count > 0 ? children : null,
        };
        return control switch
        {
            Label label => node with { Text = TextOf(label), Look = LookOf(label, "normal"), Prompt = Named(label, ScreenMeta.Button) is { } does && ScreenScript.Prompts.Any(known => known.Action == does) ? does : null },
            Button button => ButtonOf(node, button),
            TextureRect picture => node with { Picture = PictureOf(picture), Turn = turn ?? TurnOf(picture, null, []) },
            NinePatchRect patch => node with { Look = new ScreenLook(Frame: FrameOf(patch.Texture, patch.RegionRect, [patch.PatchMarginLeft, patch.PatchMarginTop, patch.PatchMarginRight, patch.PatchMarginBottom],
                Colors.White, (int)patch.AxisStretchHorizontal, (int)patch.AxisStretchVertical, patch.DrawCenter)) },
            TextureProgressBar gauge => GaugeOf(node, gauge),
            ColorRect rect => node with { Look = new ScreenLook(Colour(rect.Color)) },
            Panel => node with { Look = LookOf(control, "panel") },
            ProgressBar bar => node with
            {
                Look = LookOf(bar, "background"), Bar = new ScreenBar(bar.MinValue, bar.MaxValue, bar.Value, LookOf(bar, "fill"), (int)bar.FillMode, bar.ShowPercentage, Named(bar, ScreenMeta.Shows)),
                Text = new ScreenText("", bar.GetThemeFontSize("font_size"), Height(bar, bar.GetThemeFontSize("font_size")), Colour(bar.GetThemeColor("font_color")), 1, 1, Weight: WeightOf(bar.GetThemeFont("font"))),
            },
            Separator => control.GetThemeStylebox("separator") switch
            {
                StyleBoxLine line => node with { Line = line.Thickness, LineColor = Colour(line.Color) },
                var drawn when LookOf(control, "separator") is { } look && (look.Deep || look.Fill is not null) =>
                    node with { Look = look, Line = Math.Max(1, control is HSeparator ? drawn.GetMinimumSize().Y : drawn.GetMinimumSize().X), LineColor = "#00000000" },
                _ => node with { Line = 1, LineColor = "#00000000" },
            },
            GridContainer grid => node with { Gaps = [grid.GetThemeConstant("h_separation"), grid.GetThemeConstant("v_separation")], Columns = grid.Columns },
            FlowContainer flow => node with { Gaps = [flow.GetThemeConstant("h_separation"), flow.GetThemeConstant("v_separation")], Align = (int)flow.Alignment },
            BoxContainer box => node with { Gaps = [box.GetThemeConstant("separation"), box.GetThemeConstant("separation")], Align = (int)box.Alignment },
            MarginContainer margin => node with
            {
                Margins = [margin.GetThemeConstant("margin_left"), margin.GetThemeConstant("margin_top"), margin.GetThemeConstant("margin_right"), margin.GetThemeConstant("margin_bottom")],
            },
            PanelContainer => node with { Look = LookOf(control, "panel") },
            ScrollContainer scroll => node with { Look = LookOf(control, "panel"), Sideways = Sideways(scroll) },
            _ => node,
        };
    }

    static bool Sideways(ScrollContainer scroll) => scroll.VerticalScrollMode == ScrollContainer.ScrollMode.Disabled && scroll.HorizontalScrollMode != ScrollContainer.ScrollMode.Disabled;

    static string? Named(Node node, string meta) => ScreenMeta.Text(node, meta) is { Length: > 0 } name ? name : null;

    static string Colour(Color colour) => "#" + (colour.A >= 1 ? colour.ToHtml(false) : colour.ToHtml());

    // ---- texts ----

    /// <summary>The weight that says which of the game's faces a font is, also as another resource has it: 0 for one that is none.</summary>
    static int WeightOf(Font? font) => font switch
    {
        null => 0,
        FontVariation { BaseFont: { } of } => WeightOf(of),
        _ => GameFonts.WeightOf(font.ResourcePath) ?? 0,
    };

    /// <summary>Which of the game's two fonts for numbers one is, also as another resource has it, or null.</summary>
    static string? NumbersOf(Font? font) => font switch
    {
        null => null,
        FontVariation { BaseFont: { } of } => NumbersOf(of),
        _ => GameFonts.NumbersOf(font.ResourcePath),
    };

    static float Height(Control control, int size) => control.GetThemeFont("font").GetHeight(size);

    static ScreenText TextOf(Label label)
    {
        var settings = label.LabelSettings;
        int size = settings?.FontSize ?? label.GetThemeFontSize("font_size");
        float height = (settings?.Font ?? label.GetThemeFont("font")).GetHeight(size);
        // (what is between two lines is above none that is alone)
        if (label.GetLineCount() > 1) height += settings?.LineSpacing ?? label.GetThemeConstant("line_spacing");
        return new ScreenText(SaidBy(label) is { } value ? value : label.Uppercase ? Capitals(label.Text) : label.Text, size, height, Colour(settings?.FontColor ?? label.GetThemeColor("font_color")),
            (int)label.HorizontalAlignment, (int)label.VerticalAlignment, label.AutowrapMode != TextServer.AutowrapMode.Off, Math.Max(label.MaxLinesVisible, 0), WeightOf(settings?.Font ?? label.GetThemeFont("font")), NumbersOf(settings?.Font ?? label.GetThemeFont("font")),
            label.ClipText || label.TextOverrunBehavior != TextServer.OverrunBehavior.NoTrimming);
    }

    /// <summary>A text in capitals, but for the names of values in it.</summary>
    static string Capitals(string text) => Regex.Replace(text, @"\{[^{}]*\}|[^{}]+", part => part.Value[0] == '{' && GameValues.InBraces.IsMatch(part.Value) ? part.Value : part.Value.ToUpperInvariant());

    /// <summary>The text a Label has in the game when that is not the one Godot shows: a value alone, or a text with values in braces.</summary>
    public static string? SaidBy(Label label) => ScreenMeta.Text(label, ScreenMeta.Shows) is { Length: > 0 } shows ? shows.Contains('{') ? shows : $"{{{shows}}}" : null;

    static readonly (string State, string Look, string Ink)[] States =
        [("hover", "hover", "font_hover_color"), ("focus", "focus", "font_focus_color"), ("press", "pressed", "font_pressed_color"), ("disabled", "disabled", "font_disabled_color")];

    static ScreenNode ButtonOf(ScreenNode node, Button button)
    {
        int size = button.GetThemeFontSize("font_size");
        var looks = new Dictionary<string, ScreenLook>();
        var inks = new Dictionary<string, string>();
        foreach (var (state, look, ink) in States)
        {
            if ((!button.Flat || state == "focus") && LookOf(button, look) is { } found) looks[state] = found;
            inks[state] = Colour(button.GetThemeColor(ink));
        }
        // (a flat one keeps its padding, and draws nothing)
        var normal = LookOf(button, "normal");
        return node with
        {
            Look = button.Flat ? new ScreenLook(Padding: normal?.Padding) : normal, Looks = looks, Inks = inks, Closes = ScreenMeta.On(button, ScreenMeta.Closes), Disabled = button.Disabled,
            Text = new ScreenText(button.Text, size, Height(button, size), Colour(button.GetThemeColor("font_color")), (int)button.Alignment, 1, Weight: WeightOf(button.GetThemeFont("font")),
                Clips: button.ClipText || button.TextOverrunBehavior != TextServer.OverrunBehavior.NoTrimming),
        };
    }

    // ---- looks ----

    static ScreenLook? LookOf(Control control, string name) => LookOf(control.GetThemeStylebox(name), 1);

    /// <param name="scale">How large it is drawn, as a layer of another may say.</param>
    static ScreenLook? LookOf(StyleBox? box, float scale)
    {
        if (box is null) return null;
        float[] padding = [box.GetMargin(Side.Left), box.GetMargin(Side.Top), box.GetMargin(Side.Right), box.GetMargin(Side.Bottom)];
        bool pads = padding.Any(side => side > 0);
        var bare = new ScreenLook(Padding: pads ? padding : null);
        switch (box)
        {
            case StyleBoxTexture texture:
            {
                var frame = FrameOf(texture.Texture, texture.RegionRect, [texture.TextureMarginLeft, texture.TextureMarginTop, texture.TextureMarginRight, texture.TextureMarginBottom], texture.ModulateColor,
                    (int)texture.AxisStretchHorizontal, (int)texture.AxisStretchVertical, texture.DrawCenter);
                return frame is null ? pads ? bare : null
                    : Grown(bare with { Frame = frame with { Scale = scale } }, [texture.ExpandMarginLeft, texture.ExpandMarginTop, texture.ExpandMarginRight, texture.ExpandMarginBottom], scale);
            }
            case StyleBoxLayers layers:
            {
                var made = layers.Layers.OfType<StyleBoxLayer>().Where(layer => layer.Box is not null)
                    .Select(layer => LookOf(layer.Box, scale * layer.Scale) is { } look ? new ScreenLayer(look with { Padding = null }, [layer.AnchorLeft, layer.AnchorTop, layer.AnchorRight, layer.AnchorBottom],
                        [layer.OffsetLeft * scale, layer.OffsetTop * scale, layer.OffsetRight * scale, layer.OffsetBottom * scale]) : null).OfType<ScreenLayer>().ToList();
                return made.Count > 0 ? bare with { Layers = made } : pads ? bare : null;
            }
            case not StyleBoxFlat: return pads ? bare : null;
        }
        var flat = (StyleBoxFlat)box;
        float[] border = [flat.BorderWidthLeft * scale, flat.BorderWidthTop * scale, flat.BorderWidthRight * scale, flat.BorderWidthBottom * scale];
        float[] radius = [flat.CornerRadiusTopLeft * scale, flat.CornerRadiusTopRight * scale, flat.CornerRadiusBottomRight * scale, flat.CornerRadiusBottomLeft * scale];
        bool shadow = flat.ShadowSize > 0 && flat.ShadowColor.A > 0;
        return Grown(new ScreenLook(flat.DrawCenter ? Colour(flat.BgColor) : null, border.Any(side => side > 0) ? border : null, border.Any(side => side > 0) ? Colour(flat.BorderColor) : null,
            radius.Any(corner => corner > 0) ? radius : null, pads ? padding : null, shadow ? Colour(flat.ShadowColor) : null, shadow ? flat.ShadowSize * scale : 0,
            shadow ? flat.ShadowOffset.X * scale : 0, shadow ? flat.ShadowOffset.Y * scale : 0),
            [flat.ExpandMarginLeft, flat.ExpandMarginTop, flat.ExpandMarginRight, flat.ExpandMarginBottom], scale);

        // One that is drawn larger than what it is on: a layer that hangs over.
        static ScreenLook Grown(ScreenLook look, float[] by, float scale) => by.All(side => side == 0) ? look
            : new ScreenLook(Padding: look.Padding, Layers: [new ScreenLayer(look with { Padding = null }, [0, 0, 1, 1], [-by[0] * scale, -by[1] * scale, by[2] * scale, by[3] * scale])]);
    }

    /// <summary>A texture that is drawn in pieces, or null when there is none, or one that no mod may have.</summary>
    /// <param name="region">The part of it that is drawn, or nothing for all.</param>
    /// <param name="across">As Godot's: 0 is stretched, 1 is there again and again, 2 the same as often as it fits.</param>
    static ScreenFrame? FrameOf(Texture2D? texture, Rect2 region, float[] margins, Color tint, int across, int down, bool center)
    {
        if (texture is null) return null;
        if (texture is AtlasTexture { Atlas: { } whole } atlas)
        {
            var part = atlas.Region.HasArea() ? atlas.Region : new Rect2(Vector2.Zero, whole.GetSize());
            region = region.HasArea() ? new Rect2(part.Position + region.Position, region.Size) : part;
            texture = whole;
        }
        var picture = PictureOf(texture);
        if (picture.Source is null) return null;
        return new ScreenFrame(picture, margins, region.HasArea() && region != new Rect2(Vector2.Zero, texture.GetSize()) ? [region.Position.X, region.Position.Y, region.Size.X, region.Size.Y] : null, 1,
            tint == Colors.White ? null : Colour(tint), across + down > 0 ? [across > 0, down > 0] : null, !center);
    }

    static ScreenNode GaugeOf(ScreenNode node, TextureProgressBar gauge)
    {
        float[] margins = gauge.NinePatchStretch ? [gauge.StretchMarginLeft, gauge.StretchMarginTop, gauge.StretchMarginRight, gauge.StretchMarginBottom] : [0, 0, 0, 0];
        ScreenLook? Of(Texture2D? texture, Color tint, Vector2 at)
        {
            if (FrameOf(texture, default, margins, tint, 0, 0, true) is not { } frame) return null;
            var look = new ScreenLook(Frame: frame);
            // (without it each picture is as large as it is, whatever the size of the node)
            if (gauge.NinePatchStretch && at == Vector2.Zero) return look;
            var size = gauge.NinePatchStretch ? gauge.Size : texture!.GetSize();
            return new ScreenLook(Layers: [new ScreenLayer(look, [0, 0, 0, 0], [at.X, at.Y, at.X + size.X, at.Y + size.Y])]);
        }
        var room = gauge.NinePatchStretch || gauge.TextureProgress is null ? gauge.Size : gauge.TextureProgress.GetSize() + gauge.TextureProgressOffset;
        return node with
        {
            Look = Of(gauge.TextureUnder, gauge.TintUnder, Vector2.Zero),
            Bar = new ScreenBar(gauge.MinValue, gauge.MaxValue, gauge.Value, Of(gauge.TextureProgress, gauge.TintProgress, gauge.TextureProgressOffset), gauge.FillMode is >= 0 and <= 3 ? gauge.FillMode : 0,
                Shows: Named(gauge, ScreenMeta.Shows), Over: Of(gauge.TextureOver, gauge.TintOver, Vector2.Zero), Room: [room.X, room.Y]),
        };
    }

    // ---- pictures ----

    /// <summary>The file a texture is of, or its own place in the scene. One cut out of another is as the other is, when that is the game's.</summary>
    static string PathOf(Texture2D texture)
    {
        if (texture is not AtlasTexture { Atlas: { } whole }) return texture.ResourcePath;
        // (a copy of an icon is the game's too, wherever it is)
        string of = IconOf(whole) is { } icon ? $"res://{GameIcons.Folder}/{icon.Name}" : PathOf(whole);
        return OwnScreens.IsGames(of) ? of : texture.ResourcePath;
    }

    static ScreenPicture? PictureOf(TextureRect rect)
    {
        if (ScreenMeta.On(rect, ScreenMeta.Taken)) return new ScreenPicture(Taken: true);
        if (Named(rect, ScreenMeta.Item) is { } item) return new ScreenPicture(Item: item);
        return rect.Texture is { } texture ? PictureOf(texture) with { Mode = (int)rect.StretchMode } : null;
    }

    static ScreenPicture PictureOf(Texture2D texture)
    {
        var size = texture.GetSize();
        var picture = new ScreenPicture(PathOf(texture), size.X, size.Y);
        return IconOf(texture) is { } icon ? picture.As(icon.Kind, icon.Name) : picture;
    }

    /// <summary>Which of the game's icons or pieces of frames a texture is, all of it. Null for one that is not, or is cut out of one.</summary>
    public static (string Kind, string Name)? IconOf(Texture2D texture) => texture is AtlasTexture ? null : GameIcons.Of(Project, texture.ResourcePath);

    /// <summary>The pictures of the project's screens as PNG files, by where they are in the mod.</summary>
    public static Dictionary<string, byte[]> Pictures(IReadOnlyCollection<OwnScreen> screens, List<string> warnings)
    {
        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        var plain = OwnScreens.PicturesOf(screens).ToHashSet(StringComparer.Ordinal);
        var turned = OwnScreens.Turned(screens).ToLookup(item => item.Node.Picture!.Path, StringComparer.Ordinal);
        var found = new HashSet<string>(StringComparer.Ordinal);
        foreach (var screen in screens)
        {
            var wanted = OwnScreens.PicturesOf([screen]).Concat(OwnScreens.Turned([screen]).Select(item => item.Node.Picture!.Path)).Distinct(StringComparer.Ordinal).Where(path => !found.Contains(path)).ToList();
            foreach (string path in wanted.Where(path => !path.Contains("::")))
                Keep(path, FromFile(path));
            if (!wanted.Any(path => path.Contains("::"))) continue;
            // (one that is in no file of its own is only known with its scene, or with the theme that scene has)
            try
            {
                using var stage = new Stage(screen.Scene);
                foreach (var texture in stage.Root.FindChildren("*", "Control", true, false).Append(stage.Root).OfType<Control>().SelectMany(TexturesOf))
                    if (wanted.Contains(texture.ResourcePath) && !found.Contains(texture.ResourcePath)) Keep(texture.ResourcePath, texture.GetImage());
            }
            catch (InvalidOperationException ex) { warnings.Add(ex.Message); }
        }
        return files;

        static IEnumerable<Texture2D> TexturesOf(Control control)
        {
            var own = control switch
            {
                TextureRect rect => [rect.Texture], NinePatchRect patch => [patch.Texture], TextureProgressBar gauge => new[] { gauge.TextureUnder, gauge.TextureProgress, gauge.TextureOver }, _ => [],
            };
            return own.OfType<Texture2D>().Concat(StylesOf(control).SelectMany(name => InStyle(control.GetThemeStylebox(name)))).Select(texture => texture is AtlasTexture { Atlas: { } whole } && control is not TextureRect ? whole : texture);
        }

        static IEnumerable<Texture2D> InStyle(StyleBox? box) => box switch
        {
            StyleBoxTexture { Texture: { } texture } => [texture],
            StyleBoxLayers layers => layers.Layers.OfType<StyleBoxLayer>().SelectMany(layer => InStyle(layer.Box)),
            _ => [],
        };

        void Keep(string path, Image? image)
        {
            if (image is null || image.IsEmpty())
            {
                warnings.Add($"The picture {path} could not be read, so the screens are without it.");
                return;
            }
            found.Add(path);
            if (turned.Contains(path) && Rgba(image) is var dots)
                foreach (var (file, node, drawn) in turned[path]) files[file] = drawn.Draw(dots, image.GetWidth(), image.GetHeight(), node);
            if (!plain.Contains(path)) return;
            if (image.IsCompressed()) image.Decompress();
            var (width, height) = OwnScreens.PictureSize(screens, path, image.GetWidth(), image.GetHeight());
            if (width != image.GetWidth() || height != image.GetHeight()) image.Resize(width, height, Image.Interpolation.Lanczos);
            files[OwnScreens.PictureFile(path)] = image.SavePngToBuffer();
        }
    }

    /// <summary>A picture's dots, four bytes each. It is left as one of these.</summary>
    static byte[] Rgba(Image image)
    {
        if (image.IsCompressed()) image.Decompress();
        if (image.HasMipmaps()) image.ClearMipmaps();
        if (image.GetFormat() != Image.Format.Rgba8) image.Convert(Image.Format.Rgba8);
        return image.GetData();
    }

    /// <summary>The names of the styles a node is drawn with, as its theme has them.</summary>
    static string[] StylesOf(Control control) => control switch
    {
        Label => ["normal"], Button => ["normal", .. States.Select(state => state.Look)], ProgressBar => ["background", "fill"], Separator => ["separator"],
        Panel or PanelContainer or ScrollContainer => ["panel"], _ => [],
    };

    /// <summary>A picture as its author made it: what Godot imported of it may be smaller, and is not there in an export without a screen.</summary>
    static Image? FromFile(string path)
    {
        if (path.GetExtension().ToLowerInvariant() is "png" or "jpg" or "jpeg" or "webp" or "bmp" or "tga" or "svg" && Godot.FileAccess.FileExists(path))
        {
            var image = new Image();
            byte[] data = Godot.FileAccess.GetFileAsBytes(path);
            var read = path.GetExtension().ToLowerInvariant() switch
            {
                "png" => image.LoadPngFromBuffer(data), "webp" => image.LoadWebpFromBuffer(data), "bmp" => image.LoadBmpFromBuffer(data), "svg" => image.LoadSvgFromBuffer(data),
                "tga" => image.LoadTgaFromBuffer(data), _ => image.LoadJpgFromBuffer(data),
            };
            if (read == Error.Ok) return image;
        }
        return ResourceLoader.Load<Texture2D>(path)?.GetImage();
    }

    // ---- what is not carried over ----

    static List<string> LeftOut(Control control)
    {
        var said = new List<string>();
        void If(bool there, string what) { if (there) said.Add(what); }
        If(control.GetScript().As<Script>() is not null, "its script: the game runs none of Godot's");
        If(control.Rotation != 0 && !Turns(control), $"its rotation: {OnlyPictures}");
        If(control.OffsetTransformEnabled && control.OffsetTransformRotation != 0 && !Turns(control), $"the rotation of its offset transform: {OnlyPictures}");
        If((control.Rotation != 0 || control.OffsetTransformEnabled && control.OffsetTransformRotation != 0) && Turns(control) && control.GetChildren().Any(child => child is Control { Visible: true }),
            "the rotation of what is in it: only its picture is turned");
        If(!Even(control.Scale), "its scale, which is not the same across and down: change its size instead");
        If(control.OffsetTransformEnabled && !Even(control.OffsetTransformScale), "the scale of its offset transform, which is not the same across and down: change its size instead");
        If(control.Material is not null, "its material");
        If(control.TopLevel, "Top Level");
        If(control.ZIndex != 0, "its Z index: what is lower in the scene is in front");
        switch (control)
        {
            case Label label:
            {
                var settings = label.LabelSettings;
                If(Outline(settings?.OutlineSize ?? label.GetThemeConstant("outline_size"), settings?.OutlineColor ?? label.GetThemeColor("font_outline_color")), "its text's outline");
                If((settings is null ? label.GetThemeColor("font_shadow_color") : settings.ShadowColor).A > 0 && (settings is null || settings.ShadowSize > 0), "its text's shadow");
                If((settings?.Font is not null || label.HasThemeFontOverride("font")) && WeightOf(settings?.Font ?? label.GetThemeFont("font")) == 0, "its font: the game's own is used");
                If(label.VisibleCharacters >= 0, "Visible Characters");
                If(NumbersOf(settings?.Font ?? label.GetThemeFont("font")) is not null && (SaidBy(label) ?? label.Text) is { Length: > 0 } says && !GameNumbers.Write(says, ScreenValues.Has.All),
                    "its font: it has only digits, spaces and + , - . / :, so the plain one is used for all of its text");
                Style("normal", "background");
                break;
            }
            case Button button:
                If(button.Icon is not null, "its icon: put a TextureRect in it instead");
                If(Outline(button.GetThemeConstant("outline_size"), button.GetThemeColor("font_outline_color")), "its text's outline");
                If(button.HasThemeFontOverride("font") && WeightOf(button.GetThemeFont("font")) == 0, "its font: the game's own is used");
                If(NumbersOf(button.GetThemeFont("font")) is not null, "its font: the one for numbers is only on a Label, so the plain one is used");
                If(button.ToggleMode, "Toggle Mode");
                foreach (var (_, look, _) in States) Style(look, $"look when {look}");
                Style("normal", "background");
                break;
            case TextureRect rect:
            {
                If(rect.FlipH || rect.FlipV, "its flip");
                bool icon = rect.HasMeta(ScreenMeta.Item) || rect.Texture is { } shown && IconOf(shown) is { Kind: not GameIcons.Frames };
                If(rect.StretchMode == TextureRect.StretchModeEnum.Tile, icon ? "its tiling: the icon is there once" : "its tiling: the picture is stretched");
                If(icon && rect.StretchMode == TextureRect.StretchModeEnum.Scale && rect.Texture is { } whole && Math.Abs(rect.Size.X * whole.GetHeight() - rect.Size.Y * whole.GetWidth()) > whole.GetWidth() + whole.GetHeight(),
                    "its stretching: the game shows an icon with its own proportions");
                If(!icon && rect.Texture is { } texture && Taken(texture), TakenWords);
                break;
            }
            case NinePatchRect patch:
                If(patch.Texture is { } pieces && FrameOf(pieces, default, [0, 0, 0, 0], Colors.White, 0, 0, true) is null, TakenWords);
                break;
            case TextureProgressBar gauge:
                If(gauge.FillMode > 3, "its fill mode: it fills to the right");
                If(new[] { gauge.TextureUnder, gauge.TextureProgress, gauge.TextureOver }.OfType<Texture2D>().Any(shown => FrameOf(shown, default, [0, 0, 0, 0], Colors.White, 0, 0, true) is null), TakenWords);
                break;
            case ProgressBar bar:
                Style("background", "background");
                Style("fill", "fill");
                If(bar.ShowPercentage && NumbersOf(bar.GetThemeFont("font")) is not null, "its font: the one for numbers is only on a Label, so the plain one is used");
                If(bar.Indeterminate, "Indeterminate");
                break;
            case Separator:
                if (control.GetThemeStylebox("separator") is not StyleBoxLine) Style("separator", "line");
                break;
            case FlowContainer flow:
                If(flow.ReverseFill, "Reverse Fill");
                break;
            case CenterContainer center:
                If(center.UseTopLeft, "Use Top Left");
                break;
            case GridContainer grid:
                If(grid.Columns > ScreenScript.MostColumns, $"its columns past {ScreenScript.MostColumns}");
                break;
            case ScrollContainer:
                If(LookOf(control, "panel") is { Deep: true }, "its background: put it in a PanelContainer with that look");
                break;
            case Panel or PanelContainer:
                Style("panel", "background");
                break;
        }
        return said;

        // (whole, or with a part of it that is a picture of a frame: a part of an icon is no icon)
        static bool Taken(Texture2D texture) => PictureOf(texture) is { OfGame: false } picture && OwnScreens.IsGames(picture.Path);

        static bool Outline(int size, Color colour) => size > 0 && colour.A > 0;

        void Style(string name, string what) => Box(control.GetThemeStylebox(name), what);

        void Box(StyleBox? box, string what)
        {
            switch (box)
            {
                case null or StyleBoxEmpty: break;
                case StyleBoxFlat flat:
                    if (flat.Skew != Vector2.Zero) said.Add($"the skew of its {what}");
                    break;
                case StyleBoxTexture texture:
                    if (texture.Texture is { } shown && FrameOf(shown, default, [0, 0, 0, 0], Colors.White, 0, 0, true) is null && !said.Contains(TakenWords)) said.Add(TakenWords);
                    break;
                case StyleBoxLayers layers:
                    foreach (var layer in layers.Layers.OfType<StyleBoxLayer>()) Box(layer.Box, what);
                    break;
                default: said.Add($"its {what}: a {box.GetClass()} is not carried over, only a StyleBoxFlat, a StyleBoxTexture and StyleBoxLayers of these"); break;
            }
        }
    }

    const string TakenWords = $"its picture: it was taken from your game, and a mod cannot carry that. Use a picture of your own, or one of the game's in res://{GameIcons.Folder}";

    // ---- where it is drawn, and how it comes and goes ----

    static bool Even(Vector2 scale) => scale.X >= 0 && Mathf.IsEqualApprox(scale.X, scale.Y);

    /// <summary>What moves a node from the place it has and makes it larger there: its position, its scale and its offset transform.</summary>
    struct Pose
    {
        public Vector2 Position, Move, MoveRatio;

        /// <summary>How far it is turned, and its offset transform is, in radians. Only a picture is (<see cref="TurnOf"/>).</summary>
        public float Turn, OwnTurn;

        /// <summary>The scale, and the offset transform's. One that is not the same across and down is not carried over.</summary>
        public float Scale, Zoom;

        public static Pose Of(Control control)
        {
            var pose = new Pose { Scale = Even(control.Scale) ? control.Scale.X : 1, Zoom = 1 };
            if (!control.OffsetTransformEnabled) return pose;
            (pose.Move, pose.MoveRatio) = (control.OffsetTransformPosition, control.OffsetTransformPositionRatio);
            if (Even(control.OffsetTransformScale)) pose.Zoom = control.OffsetTransformScale.X;
            return pose;
        }

        /// <summary>
        /// How far its middle is from where it is without these, and how many times as large it is. Godot has it about a pivot, and
        /// Longshot about the middle, which is the same but for where the middle is then.
        /// </summary>
        public readonly (Vector2 Moved, float Zoom) Drawn(Control control)
        {
            var size = control.Size;
            var pivot = control.PivotOffset + control.PivotOffsetRatio * size;
            var own = control.OffsetTransformPivot + control.OffsetTransformPivotRatio * size;
            // (the offset transform first, and the scale and the rotation of all of that)
            var middle = own + ((size / 2 - own) * Zoom).Rotated(OwnTurn) + Move + MoveRatio * size;
            return (Position + pivot + ((middle - pivot) * Scale).Rotated(Turn) - size / 2, Scale * Zoom);
        }
    }

    public const string EnterName = "enter", ExitName = "exit";

    static IEnumerable<AnimationPlayer> Players(Node root) => root.FindChildren("*", "AnimationPlayer", true, false).OfType<AnimationPlayer>();

    /// <summary>
    /// Puts what a screen begins with as it comes where it ends. Godot shows an animation's first moment once its player is chosen, and
    /// a scene that is saved then has its nodes there. What is anywhere else was put there by the author, and stays.
    /// </summary>
    static void Settle(Node root)
    {
        foreach (var player in Players(root))
        {
            if (!player.HasAnimation(EnterName) || player.GetNodeOrNull(player.RootNode) is not { } from) continue;
            var animation = player.GetAnimation(EnterName);
            for (int track = 0; track < animation.GetTrackCount(); track++)
            {
                var path = animation.TrackGetPath(track);
                int keys = animation.TrackGetKeyCount(track);
                string moves = path.GetConcatenatedSubNames();
                if (animation.TrackGetType(track) != Animation.TrackType.Value || keys < 2 || moves is not ("modulate" or "modulate:a") && !Moving.Contains(moves) && !Turning.Contains(moves)) continue;
                if (from.GetNodeOrNull(new NodePath(path.GetConcatenatedNames())) is not Control control || !Same(control.GetIndexed(moves), animation.TrackGetKeyValue(track, 0))) continue;
                control.SetIndexed(moves, animation.TrackGetKeyValue(track, keys - 1));
            }
        }

        static bool Same(Variant one, Variant other) => one.VariantType == Variant.Type.Vector2 ? one.AsVector2().DistanceTo(other.AsVector2()) < 0.01f
            : one.VariantType == Variant.Type.Color ? one.AsColor().IsEqualApprox(other.AsColor()) : Math.Abs(one.AsSingle() - other.AsSingle()) < 0.001f;
    }

    static Dictionary<Node, (ScreenMotion? Enter, ScreenMotion? Exit, ScreenTurn? Turn)> Motions(Node root)
    {
        var found = new Dictionary<Node, (ScreenMotion?, ScreenMotion?, ScreenTurn?)>();
        foreach (var player in Players(root))
        {
            var from = player.GetNodeOrNull(player.RootNode);
            if (from is null) continue;
            foreach (string name in new[] { EnterName, ExitName })
            {
                if (!player.HasAnimation(name)) continue;
                var animation = player.GetAnimation(name);
                foreach (var group in Enumerable.Range(0, animation.GetTrackCount()).GroupBy(track => new NodePath(animation.TrackGetPath(track).GetConcatenatedNames())))
                    if (from.GetNodeOrNull(group.Key) is Control control)
                    {
                        var (enter, exit, turn) = found.GetValueOrDefault(control);
                        var motion = Motion(control, animation, group, name == EnterName);
                        if (name == EnterName && control is TextureRect picture) turn = TurnOf(picture, animation, [.. group]) ?? turn;
                        found[control] = name == EnterName ? (motion ?? enter, exit, turn) : (enter, motion ?? exit, turn);
                    }
            }
        }
        return found;
    }

    /// <summary>A node's tracks as one movement: from the first key to the last.</summary>
    static ScreenMotion? Motion(Control control, Animation animation, IEnumerable<int> tracks, bool enter)
    {
        double start = double.MaxValue, end = 0;
        float[]? opacity = null;
        string easing = "linear";
        Pose at = Pose.Of(control), to = at;
        bool moves = false;
        foreach (int track in tracks)
        {
            int keys = animation.TrackGetKeyCount(track);
            if (animation.TrackGetType(track) != Animation.TrackType.Value || keys < 2) continue;
            Variant first = animation.TrackGetKeyValue(track, 0), last = animation.TrackGetKeyValue(track, keys - 1);
            switch (animation.TrackGetPath(track).GetConcatenatedSubNames())
            {
                case "modulate": opacity = Of(first.AsColor().A, last.AsColor().A); break;
                case "modulate:a": opacity = Of(first.AsSingle(), last.AsSingle()); break;
                case var path when Put(ref at, path, first, control) && Put(ref to, path, last, control): moves = true; break;
                default: continue;
            }
            if (animation.TrackGetKeyTime(track, 0) < start)
            {
                start = animation.TrackGetKeyTime(track, 0);
                easing = animation.TrackGetKeyTransition(track, 0) switch { 1 => "linear", > 1 => "ease-in", > 0 => "ease-out", < 0 => "ease-in-out", _ => "linear" };
            }
            end = Math.Max(end, animation.TrackGetKeyTime(track, keys - 1));
        }
        if (opacity is null && !moves) return null;
        // (what a node ends at as it comes, and starts from as it goes, is where the scene has it)
        var (one, small) = at.Drawn(control);
        var (other, large) = to.Drawn(control);
        var by = enter ? one - other : other - one;
        float still = enter ? large : small;
        bool placed = !by.IsZeroApprox(), sized = !Mathf.IsEqualApprox(small, large);
        return new ScreenMotion(end - start, start, easing, opacity, placed ? enter ? [by.X, 0] : [0, by.X] : null, placed ? enter ? [by.Y, 0] : [0, by.Y] : null,
            !sized ? null : still <= 0 ? [small, large] : [small / still, large / still]);

        float[] Of(float from, float to)
        {
            float rest = enter ? to : from;
            return control.Modulate.A == 0 || rest <= 0 ? [from, to] : [from / rest, to / rest];
        }
    }

    /// <summary>What turns a node: only the picture of a TextureRect is turned, and only as its screen comes.</summary>
    static readonly HashSet<string> Turning = ["rotation", "rotation_degrees", "offset_transform_rotation"];
    const string OnlyPictures = "only a TextureRect with a picture of your own is turned";

    static bool Turns(Control control) => control is TextureRect rect && PictureOf(rect) is { Own: true };

    /// <summary>How a picture is turned, by its node and by what is done to that as its screen comes. Null for one that is not.</summary>
    static ScreenTurn? TurnOf(TextureRect rect, Animation? animation, int[] tracks)
    {
        tracks = animation is null ? [] : [.. tracks.Where(track => animation.TrackGetType(track) == Animation.TrackType.Value && animation.TrackGetKeyCount(track) > 0 && Turning.Contains(Of(track))
            && (rect.OffsetTransformEnabled || !Of(track).StartsWith("offset", StringComparison.Ordinal)))];
        if (tracks.Length == 0 && rect.Rotation == 0 && !(rect.OffsetTransformEnabled && rect.OffsetTransformRotation != 0) || !Turns(rect)) return null;
        double start = tracks.Length == 0 ? 0 : tracks.Min(track => animation!.TrackGetKeyTime(track, 0)), end = tracks.Length == 0 ? 0 : tracks.Max(track => animation!.TrackGetKeyTime(track, animation.TrackGetKeyCount(track) - 1));
        // From one key to another at one speed, the two are enough. Anything else is as Godot has it, sixty times a second.
        bool steady = tracks is [var one] && animation!.TrackGetKeyCount(one) == 2 && animation.TrackGetKeyTransition(one, 0) == 1 && animation.TrackGetInterpolationType(one) == Animation.InterpolationType.Linear
            && animation.ValueTrackGetUpdateMode(one) == Animation.UpdateMode.Continuous;
        var (angles, places) = Sampled(end <= start ? 1 : steady ? 2 : Often());
        if (steady && places is not null) (angles, places) = Sampled(Often());
        if (angles.All(angle => angle == angles[0]) && places is null) angles = angles[..1];
        if (angles is [var still] && still % 360 == 0) return null;
        float reach = rect.Size.Length() / 2;
        var texture = rect.Texture;
        if ((texture.ResourcePath.Contains("::") ? texture.GetImage() : FromFile(texture.ResourcePath)) is { } image && !image.IsEmpty() && Rgba(image) is var dots)
            reach = TurnedPicture.ReachOf(dots, image.GetWidth(), image.GetHeight(), [rect.Size.X, rect.Size.Y], (int)rect.StretchMode);
        return reach <= 0 ? null : new ScreenTurn(angles, MathF.Round(reach, 2), places, angles.Length > 1 ? Math.Round(end - start, 4) : 0, angles.Length > 1 ? Math.Round(start, 4) : 0);

        string Of(int track) => animation!.TrackGetPath(track).GetConcatenatedSubNames();
        int Often() => Math.Clamp((int)Math.Ceiling((end - start) * 60), 2, 600);

        (float[] Angles, float[]? Places) Sampled(int moments)
        {
            var pose = Pose.Of(rect);
            var (usual, zoom) = pose.Drawn(rect);
            var angles = new float[moments];
            var places = new float[moments * 2];
            for (int moment = 0; moment < moments; moment++)
            {
                (pose.Turn, pose.OwnTurn) = (rect.Rotation, rect.OffsetTransformEnabled ? rect.OffsetTransformRotation : 0);
                foreach (int track in tracks)
                {
                    // (the last key itself is where it ends: a moment later there may be none)
                    float turned = animation!.ValueTrackInterpolate(track, moments == 1 ? end : start + (end - start) * moment / (moments - 1)).AsSingle();
                    if (Of(track).StartsWith("offset", StringComparison.Ordinal)) pose.OwnTurn = turned;
                    else pose.Turn = Of(track) == "rotation" ? turned : Mathf.DegToRad(turned);
                }
                angles[moment] = MathF.Round(Mathf.RadToDeg(pose.Turn + pose.OwnTurn), 3);
                var off = zoom <= 0 ? Vector2.Zero : (pose.Drawn(rect).Moved - usual) / zoom;
                (places[moment * 2], places[moment * 2 + 1]) = (MathF.Round(off.X, 2), MathF.Round(off.Y, 2));
            }
            return (angles, places.All(place => MathF.Abs(place) < 0.05f) ? null : places);
        }
    }

    /// <summary>What can move of a node, besides how clear it is.</summary>
    static readonly HashSet<string> Moving = [.. new[] { "position", "scale", "offset_transform_position", "offset_transform_position_ratio", "offset_transform_scale" }.SelectMany(of => new[] { of, $"{of}:x", $"{of}:y" })];

    /// <summary>Puts what a track has into a pose. False for one that does not move it, as an offset transform that is off does not.</summary>
    static bool Put(ref Pose pose, string path, Variant value, Control control)
    {
        if (!Moving.Contains(path)) return false;
        string of = path.Split(':')[0];
        if (of.StartsWith("offset_transform", StringComparison.Ordinal) && !control.OffsetTransformEnabled) return false;
        Vector2 With(Vector2 was) => path.EndsWith(":x", StringComparison.Ordinal) ? was with { X = value.AsSingle() } : path.EndsWith(":y", StringComparison.Ordinal) ? was with { Y = value.AsSingle() } : value.AsVector2();
        float One() => path.Contains(':') ? value.AsSingle() : value.AsVector2().X;
        switch (of)
        {
            case "position": pose.Position = With(pose.Position); break;
            case "scale": pose.Scale = One(); break;
            case "offset_transform_position": pose.Move = With(pose.Move); break;
            case "offset_transform_position_ratio": pose.MoveRatio = With(pose.MoveRatio); break;
            default: pose.Zoom = One(); break;
        }
        return true;
    }

    /// <summary>What of a scene's animations the game will not have.</summary>
    static List<string> OfPlayer(AnimationPlayer player, Node root)
    {
        var said = new List<string>();
        var from = player.GetNodeOrNull(player.RootNode);
        foreach (string name in player.GetAnimationList())
        {
            if (name is not (EnterName or ExitName))
            {
                if (name != "RESET") said.Add($"\"{name}\": only \"{EnterName}\" and \"{ExitName}\" are played");
                continue;
            }
            if (name == ExitName && ScreenMeta.KindOf(root) is OwnScreens.Page or OwnScreens.Label)
            {
                said.Add($"\"{name}\": a page or a label is gone at once");
                continue;
            }
            var animation = player.GetAnimation(name);
            if (animation.LoopMode != Animation.LoopModeEnum.None) said.Add($"\"{name}\", its loop: the game plays it once, and what it moves stays as the last key has it");
            for (int track = 0; track < animation.GetTrackCount(); track++)
            {
                string path = animation.TrackGetPath(track).GetConcatenatedSubNames();
                if (name == ExitName && from?.GetNodeOrNull(new NodePath(animation.TrackGetPath(track).GetConcatenatedNames())) is { } moves && moves != root)
                    said.Add($"\"{name}\", the track {animation.TrackGetPath(track)}: only a screen's topmost node moves as it goes");
                else if (Turning.Contains(path) && animation.TrackGetType(track) == Animation.TrackType.Value)
                {
                    var node = from?.GetNodeOrNull(new NodePath(animation.TrackGetPath(track).GetConcatenatedNames())) as Control;
                    if (name == ExitName) said.Add($"\"{name}\", the track {animation.TrackGetPath(track)}: a picture is turned only as its screen comes");
                    else if (node is null || !Turns(node)) said.Add($"\"{name}\", the track {animation.TrackGetPath(track)}: {OnlyPictures}");
                    else if (path.StartsWith("offset", StringComparison.Ordinal) && !node.OffsetTransformEnabled) said.Add($"\"{name}\", the track {animation.TrackGetPath(track)}: the node's offset transform is not enabled");
                }
                else if (animation.TrackGetType(track) != Animation.TrackType.Value || path is not ("modulate" or "modulate:a") && !Moving.Contains(path))
                    said.Add($"\"{name}\", the track {animation.TrackGetPath(track)}: only modulate, position, scale, those two of an offset transform and the rotation of a picture move");
                else if (path.StartsWith("offset_transform", StringComparison.Ordinal) && from?.GetNodeOrNull(new NodePath(animation.TrackGetPath(track).GetConcatenatedNames())) is Control { OffsetTransformEnabled: false })
                    said.Add($"\"{name}\", the track {animation.TrackGetPath(track)}: the node's offset transform is not enabled");
                else if (animation.TrackGetKeyCount(track) > 2) said.Add($"\"{name}\", the track {animation.TrackGetPath(track)}: only its first and its last key count");
            }
        }
        return said;
    }

    // ---- when ----

    static string Project => ProjectSettings.GlobalizePath("res://");

    /// <summary>A scene was saved: it goes in the list, if it is a screen or was one, and so do those it is a part of.</summary>
    public static void Saved(string path)
    {
        if (!path.StartsWith($"res://{OwnScreens.Folder}/", StringComparison.Ordinal)) return;
        try
        {
            var kept = OwnScreens.Read(Project).Select(screen => screen.Scene).ToList();
            // (a scene that shows this one says so in its file)
            var with = kept.Where(scene => scene != path && File.Exists(ProjectPaths.Disk(Project, scene)) && File.ReadAllText(ProjectPaths.Disk(Project, scene)).Contains($"\"{path}\"", StringComparison.Ordinal));
            foreach (string scene in with.Prepend(path).ToList())
                foreach (string said in Put(scene, kept.Contains(scene))) GD.PushWarning(said);
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            GD.PushWarning($"The screen {path} is not kept: {ex.Message}");
        }
    }

    static List<string> Put(string scene, bool kept)
    {
        var screen = Read(scene);
        return screen is null && !kept ? [] : OwnScreens.Put(Project, scene, screen);
    }

    /// <summary>Brings the list up to date with the saved scenes, for an export: one may have been changed outside the editor.</summary>
    public static void Refresh(string projectDir, List<string> warnings)
    {
        try
        {
            if (GameLook.Renew() is { } renewed) GD.Print(renewed);
            var kept = OwnScreens.Read(projectDir).Select(screen => screen.Scene).ToList();
            var scenes = OwnScreens.Scenes(projectDir);
            foreach (string scene in kept.Except(scenes, StringComparer.Ordinal).ToList()) warnings.AddRange(OwnScreens.Put(projectDir, scene, null));
            foreach (string scene in scenes)
                try { warnings.AddRange(Put(scene, kept.Contains(scene))); }
                catch (InvalidOperationException ex) { warnings.Add(ex.Message); }
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            warnings.Add($"The mod's screens are as they were last kept: {ex.Message}");
        }
    }
}

/// <summary>The pictures of the mod's own screens (<see cref="OwnScreens"/>).</summary>
internal sealed class ScreenPicturesPart : IModPart
{
    static List<OwnScreen> Screens(string projectDir)
    {
        try { return OwnScreens.Read(projectDir); }
        catch (InvalidOperationException) { return []; }
    }
    public bool Any(string projectDir) => Screens(projectDir) is var screens && (OwnScreens.PicturesOf(screens).Count > 0 || OwnScreens.Turned(screens).Count > 0 || OwnScreens.ItemPictures(projectDir, screens).Count > 0);
    public void Add(ModBuild mod)
    {
        mod.Files.AddRange(OwnScreens.ItemPictures(mod.ProjectDir, Screens(mod.ProjectDir)));
        foreach (var (file, data) in ScreenReader.Pictures(Screens(mod.ProjectDir), mod.Warnings)) mod.Files.Add((file, data));
    }
}
