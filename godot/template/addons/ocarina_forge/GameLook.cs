using Godot;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// The theme with the look of the game's own windows, bars and texts (<see cref="File"/>), for screens of a mod that are to go with
/// them. The nodes have the look of the game's menus as they are, and each window of the game is a type variation
/// (<see cref="All"/>). It is made of what Longshot can draw: the letters and the pieces of frames of the player's own game, and
/// Forge's drawings (<c>ui/</c> beside this file) in place of the frames that Longshot has no name for.
/// </summary>
internal static class GameLook
{
    /// <summary>
    /// It is made with the first screen that has it, and is the author's from then on: a newer Forge adds what is not in it, and puts
    /// right what it had wrong itself where that is still as it made it (<see cref="Right"/>).
    /// </summary>
    public const string File = $"res://{OwnScreens.Folder}/game.tres";

    const string Drawings = "res://addons/ocarina_forge/ui";

    /// <summary>Which edition of the look a theme was last brought to, on the theme. One without it is of the first.</summary>
    const string EditionMeta = "_forge_look";

    /// <summary>
    /// The second had another light round what is chosen, the third the game's own letters for its numbers, which the project may
    /// not have got yet, and the fourth the words of a balloon as low in it as the game's.
    /// </summary>
    const int Edition = 4, Numbered = 3, Lit = 2;

    static int Of(Theme theme) => theme.GetMeta(EditionMeta, 1).AsInt32();

    /// <summary>The edition the project has the pieces for.</summary>
    static int Within => GameFonts.Numbers.All(name => Face(name) is not null) ? Edition : Lit;

    /// <summary>The game's layouts are three times as large as the view a screen is laid out in, and so are the pictures.</summary>
    const float Third = 1 / 3f;

    // Panels.
    public const string TalkBox = "TalkBox", NaviBox = "NaviBox", Signboard = "Signboard", SystemMessage = "SystemMessage", ShopBox = "ShopBox", ObjectiveBox = "ObjectiveBox", SideBox = "SideBox",
        NamePlate = "NamePlate", NumberPlate = "NumberPlate", PricePlate = "PricePlate", MapPlate = "MapPlate", HintBar = "HintBar", TimerBar = "TimerBar", QuestNotice = "QuestNotice", Balloon = "Balloon",
        PlaceFrame = "PlaceFrame", HudSquare = "HudSquare";

    // Buttons.
    public const string ChoiceButton = "ChoiceButton", ListRow = "ListRow", ItemSquare = "ItemSquare";

    // Texts.
    /// <summary>What <see cref="ScreenExamples"/>' own theme has for a heading, so that a screen which changes to this one keeps it.</summary>
    public const string Heading = "Title";
    public const string PlaceName = "PlaceName", TitleText = "TitleText", NameText = "NameText", SectionTitle = "SectionTitle", TalkText = "TalkText", SmallText = "SmallText", DimText = "DimText",
        NumberText = "NumberText", CountText = "CountText", TotalText = "TotalText", MoreText = "MoreText", LessText = "LessText", KeyCap = "KeyCap", PlateText = "PlateText", BalloonText = "BalloonText", GameOverText = "GameOverText";

    // Lines and bars.
    public const string HeadingLine = "HeadingLine", KnotLine = "KnotLine", CurlLine = "CurlLine", MagicBar = "MagicBar", LifeBar = "LifeBar";

    /// <summary>The type variations, each with the node it is for and what of the game it looks like.</summary>
    public static readonly IReadOnlyList<(string Name, string Node, string Words)> All =
    [
        (TalkBox, "PanelContainer", "the box of a conversation"), (NaviBox, "PanelContainer", "the box Navi speaks in"), (Signboard, "PanelContainer", "a signboard that is read"),
        (SystemMessage, "PanelContainer", "a message of the game"), (ShopBox, "PanelContainer", "what a shop says of its ware"), (ObjectiveBox, "PanelContainer", "what to do next, on the page of quests"),
        (SideBox, "PanelContainer", "what Navi tells of an enemy"), (NamePlate, "PanelContainer", "who speaks"), (NumberPlate, "PanelContainer", "a number at the side of the screen"),
        (PricePlate, "PanelContainer", "a price"), (MapPlate, "PanelContainer", "the name of a place on the map"), (HintBar, "PanelContainer", "a small notice, and what the buttons do"),
        (TimerBar, "PanelContainer", "the time of a minigame"), (QuestNotice, "PanelContainer", "a new quest"), (Balloon, "PanelContainer", "what someone says in passing"),
        (PlaceFrame, "PanelContainer", "the corners round the name of a large place"), (HudSquare, "PanelContainer", "an item in play"),
        (ChoiceButton, "Button", "an answer in a conversation"), (ListRow, "Button", "a row of a list in the menu"), (ItemSquare, "Button", "a square of the page of items"),
        (PlaceName, "Label", "the name of a place Link comes to"), (Heading, "Label", "the heading of a screen, by the name the simple ones have for it"), (TitleText, "Label", "a heading of the menu"), (NameText, "Label", "the name of a ware or an enemy"), (SectionTitle, "Label", "a heading in a text"),
        (TalkText, "Label", "a conversation"), (SmallText, "Label", "what a button does"), (DimText, "Label", "what matters less"), (NumberText, "Label", "a number"), (CountText, "Label", "how many of an item there are, on its square"), (TotalText, "Label", "how many there may be"),
        (MoreText, "Label", "how many more there are"), (LessText, "Label", "how many fewer there are"), (KeyCap, "Label", "a button of the controller"), (PlateText, "Label", "a text on a light plate"), (BalloonText, "Label", "the words in a balloon"),
        (GameOverText, "Label", "the end of the game"),
        (HeadingLine, "HSeparator", "the line below a heading"), (KnotLine, "HSeparator", "a line with a knot in it"), (CurlLine, "HSeparator", "the line below the name of a place"),
        (MagicBar, "ProgressBar", "Link's magic"), (LifeBar, "ProgressBar", "an enemy's health"),
    ];

    /// <summary>A colour as the game's layouts have it: as linear light, and not as a picture has it.</summary>
    static Color Of(string layout, float alpha = 1) => new(new Color(layout).LinearToSrgb(), alpha);

    public static readonly Color Ink = Of("fffcc6"), Dim = Of("7d6f59"), Red = Of("ff3617"), Green = Of("21da4f");

    static readonly Color White = Colors.White, Black = Colors.Black, Deco = Of("36250d"), Frame = new("7a6448"), Noise = new("3a2c1e"), Box = new("0d0906"), Row = new("0e0a07");

    /// <summary>The theme, made or added to when it is not all there.</summary>
    /// <exception cref="InvalidOperationException">It could not be written.</exception>
    public static Theme Load()
    {
        bool there = ResourceLoader.Exists(File);
        // (loaded and not the one that was made, so that a scene names the file and does not have a copy)
        var theme = there ? ResourceLoader.Load<Theme>(File) ?? throw new InvalidOperationException($"{File} cannot be read.") : new Theme();
        if (there && !Readable() || !(Add(theme, !there) | Right(theme)) && there) return theme;
        var done = ResourceSaver.Save(theme, File);
        if (done != Error.Ok) throw new InvalidOperationException($"{File} could not be written: {done}.");
        return there ? theme : ResourceLoader.Load<Theme>(File);
    }

    /// <summary>Brings the theme of a project that has one up to this Forge's look.</summary>
    /// <returns>What was changed, in words, or null when it was as it is to be.</returns>
    /// <exception cref="InvalidOperationException">It could not be read or written.</exception>
    public static string? Renew()
    {
        if (!ResourceLoader.Exists(File) || !Readable() || ResourceLoader.Load<Theme>(File) is not { } theme || Of(theme) is var was && was >= Within) return null;
        Load();
        var said = new List<string>();
        if (was < Lit) said.Add("the button that is chosen has the game's white line round it, with its words clear");
        if (was < Numbered && Within >= Numbered) said.Add("numbers have the game's own letters for them");
        if (Within == Edition) said.Add("the words in a balloon are as low in it as the game's");
        return $"{File} has the look of this Forge now: {string.Join(", and ", said)}. What you changed in it is as it was.";
    }

    /// <summary>Whether everything the theme names can be read. One with a picture that Godot has not imported yet would be written without it.</summary>
    static bool Readable() => ResourceLoader.GetDependencies(File).Select(needs => needs.Split("::")[^1]).All(path => ResourceLoader.Exists(path) && ResourceLoader.Load(path) is not null);

    // ---- pieces ----

    static T? Loaded<T>(string path) where T : Resource => ResourceLoader.Exists(path) ? ResourceLoader.Load<T>(path) : null;

    static Font? Face(string name) => Loaded<Font>(GameFonts.FileOf(name));

    /// <summary>A picture of the game's, or null when the project has none of it.</summary>
    public static Texture2D? Picture(string kind, string name) => Loaded<Texture2D>($"res://{GameIcons.Folder}/{kind}/{name}.png");

    /// <summary>One of Forge's drawings.</summary>
    public static Texture2D? Drawing(string name) => Loaded<Texture2D>($"{Drawings}/{name}.svg");

    /// <summary>A picture whose sides keep their size: how much of it left, top, right and below does.</summary>
    static StyleBoxTexture? Nine(Texture2D? texture, Color tint, float left = 0, float top = 0, float right = 0, float bottom = 0, bool hollow = false) => texture is null ? null : new StyleBoxTexture
        { Texture = texture, ModulateColor = tint, TextureMarginLeft = left, TextureMarginTop = top, TextureMarginRight = right, TextureMarginBottom = bottom, DrawCenter = !hollow };

    static StyleBoxTexture? All4(Texture2D? texture, Color tint, float side, bool hollow = false) => Nine(texture, tint, side, side, side, side, hollow);

    static StyleBoxFlat Flat(Color? fill, Color? border = null, int width = 0, int round = 0)
    {
        var box = new StyleBoxFlat { BgColor = fill ?? Colors.Transparent, DrawCenter = fill is not null, BorderColor = border ?? Colors.Transparent };
        box.SetBorderWidthAll(width);
        box.SetCornerRadiusAll(round);
        return box;
    }

    static StyleBoxFlat Glow(StyleBoxFlat box, Color colour, int size)
    {
        (box.ShadowColor, box.ShadowSize) = (colour, size);
        return box;
    }

    static StyleBoxLayer? Layer(StyleBox? box, float scale = Third) => box is null ? null : new StyleBoxLayer { Box = box, Scale = scale };

    /// <summary>A layer that is so many px in from each side, or out of it with a number below nothing.</summary>
    static StyleBoxLayer? In(StyleBox? box, float left, float top, float right, float bottom, float scale = Third)
    {
        if (Layer(box, scale) is not { } layer) return null;
        (layer.OffsetLeft, layer.OffsetTop, layer.OffsetRight, layer.OffsetBottom) = (left, top, -right, -bottom);
        return layer;
    }

    static StyleBoxLayer? In(StyleBox? box, float by, float scale = Third) => In(box, by, by, by, by, scale);

    /// <summary>A layer of a size of its own, by the middle of it and a point of the box (0 to 1).</summary>
    static StyleBoxLayer? Spot(Texture2D? texture, Color tint, float x, float y, float width, float height, float right = 0, float down = 0)
    {
        if (Layer(Nine(texture, tint), 1) is not { } layer) return null;
        (layer.AnchorLeft, layer.AnchorRight, layer.AnchorTop, layer.AnchorBottom) = (x, x, y, y);
        (layer.OffsetLeft, layer.OffsetTop, layer.OffsetRight, layer.OffsetBottom) = (right - width / 2, down - height / 2, right + width / 2, down + height / 2);
        return layer;
    }

    /// <summary>A layer along one side of the box, so many px thick.</summary>
    static StyleBoxLayer? Edge(StyleBox? box, bool top, float thick, float scale = 1)
    {
        if (Layer(box, scale) is not { } layer) return null;
        (layer.AnchorTop, layer.AnchorBottom) = top ? (0, 0) : (1, 1);
        (layer.OffsetTop, layer.OffsetBottom) = top ? (0f, thick) : (-thick, 0f);
        return layer;
    }

    static StyleBox Pad(StyleBox box, float across, float down) => Pad(box, across, down, across, down);

    static StyleBox Pad(StyleBox box, float left, float top, float right, float bottom)
    {
        (box.ContentMarginLeft, box.ContentMarginTop, box.ContentMarginRight, box.ContentMarginBottom) = (left, top, right, bottom);
        return box;
    }

    static StyleBox Layers(params StyleBoxLayer?[] layers) => new StyleBoxLayers { Layers = [.. layers.OfType<StyleBoxLayer>()] };

    /// <summary>
    /// The light round what is chosen in the game's menus: a white line against the outside of the button, and a soft blue one beyond
    /// it. (The game's own pictures of it, <c>CmnBtnCursorLine_00</c> and <c>CmnBtnCursorGlow_00</c>, are solid in the middle, since
    /// the game cuts the line out of them. Drawn as they are, they cover the button and its words.)
    /// </summary>
    /// <param name="face">How far in from its sides the button's own face begins.</param>
    static StyleBoxLayer?[] Light(float face = 0) => [In(Glow(Flat(null, White, 4), new Color("6882ff", 0.55f), 7), face - 4, 1)];

    // ---- the theme ----

    /// <summary>
    /// Puts right what an earlier edition had wrong, once, and only where it is as Forge made it. True when the theme was of one.
    /// The first had a light that covers the words of the button it is round, and none for the one the mouse is over, both that and
    /// the second had the letters of the other texts for numbers, and all three had the words of a balloon too high in it.
    /// </summary>
    static bool Right(Theme theme)
    {
        int was = Of(theme), now = Within;
        if (was >= now) return false;
        if (was < Lit) Relight(theme);
        if (was < Numbered && now >= Numbered)
            foreach (var (name, size) in new[] { (NumberText, 28), (CountText, 36), (TotalText, 19), (MoreText, 22), (LessText, 22) })
            {
                if (!theme.HasFontSize("font_size", name) || theme.GetFontSize("font_size", name) != size || theme.HasFont("font", name) && theme.GetFont("font", name) != Face(GameFonts.Strong)) continue;
                var (face, own, _) = Letters(name);
                theme.SetFont("font", name, Face(face));
                theme.SetFontSize("font_size", name, own);
            }
        if (now == Edition && theme.HasStylebox("panel", Balloon) && theme.GetStylebox("panel", Balloon) is StyleBoxLayers { ContentMarginLeft: 22, ContentMarginTop: 9, ContentMarginRight: 22, ContentMarginBottom: 17 } balloon)
            Pad(balloon, 21, 13, 21, 11);
        theme.SetMeta(EditionMeta, now);
        return true;
    }

    static void Relight(Theme theme)
    {
        foreach (string name in new[] { "Button", ChoiceButton, ListRow, ItemSquare })
        {
            if (theme.HasStylebox("focus", name) && Covers(theme.GetStylebox("focus", name))) theme.SetStylebox("focus", name, Layers(Light()));
            // (what the author made the light of a button is the light of it under the mouse too)
            if (Held("normal") is not { } face || Held("focus") is not { } light) continue;
            if (Held("hover") is { } hover && hover.SequenceEqual(face)) Put("hover", [.. hover, .. light]);
            if (Held("pressed") is { } pressed && pressed.Count == face.Count + 1 && pressed.Take(face.Count).SequenceEqual(face)) Put("pressed", [.. pressed, .. light]);

            List<StyleBoxLayer>? Held(string state) => theme.HasStylebox(state, name) && theme.GetStylebox(state, name) is StyleBoxLayers box ? [.. box.Layers] : null;
            void Put(string state, List<StyleBoxLayer> layers) => ((StyleBoxLayers)theme.GetStylebox(state, name)).Layers = [.. layers];
        }

        static bool Covers(StyleBox light) => light is StyleBoxLayers { Layers: [{ } glow, { } line] } && Was(glow, "CmnBtnCursorGlow_00", new Color(1, 0.96f, 0.81f, 0.5f)) && Was(line, "CmnBtnCursorLine_00", White);
        static bool Was(StyleBoxLayer layer, string picture, Color tint) => layer.Box is StyleBoxTexture { Texture: { } texture } box && texture.ResourcePath.GetFile() == $"{picture}.png" && box.ModulateColor.IsEqualApprox(tint)
            && Mathf.IsEqualApprox(layer.Scale, 0.4f) && Mathf.IsEqualApprox(layer.OffsetLeft, -10);
    }

    /// <summary>Puts in what is not there. True when anything was.</summary>
    static bool Add(Theme theme, bool whole)
    {
        bool added = whole;
        if (whole)
        {
            Menus(theme);
            theme.SetMeta(EditionMeta, Within);
        }
        var there = theme.GetTypeList().ToHashSet();
        foreach (var (name, node, _) in All)
        {
            if (there.Contains(name)) continue;
            theme.AddType(name);
            theme.SetTypeVariation(name, node);
            if (node == "PanelContainer") theme.SetStylebox("panel", name, Panel(name));
            else if (node == "HSeparator") Lined(theme, name);
            else if (node == "ProgressBar") Bar(theme, name);
            else if (node == "Button") Pressed(theme, name);
            else Words(theme, name);
            added = true;
        }
        return added;
    }

    /// <summary>What the nodes have as they are: the look of the game's menus.</summary>
    static void Menus(Theme theme)
    {
        theme.DefaultFont = Face(GameFonts.Text);
        theme.DefaultFontSize = 18;
        theme.SetColor("font_color", "Label", Ink);
        Buttons(theme, "Button", [
            Layer(Flat(new Color(Box, 0.88f)), 1), In(All4(Drawing("frame"), new Color(Deco, 0.75f), 60, true), 5)], 26, 13);
        foreach (string panel in new[] { "Panel", "PanelContainer" })
            theme.SetStylebox("panel", panel, Pad(Layers(Layer(Flat(new Color(Row, 0.86f), new Color(Frame, 0.55f), 1), 1), In(All4(Drawing("frame"), new Color(Frame, 0.85f), 60, true), 6)), 26, 22));
        theme.SetStylebox("background", "ProgressBar", Flat(new Color(0, 0, 0, 0.7f), new Color(Frame, 0.8f), 1));
        theme.SetStylebox("fill", "ProgressBar", Inside(Flat(Ink), 2));
        theme.SetColor("font_color", "ProgressBar", Ink);
        theme.SetFontSize("font_size", "ProgressBar", 14);
        // (the separators of a list: thin, and clear at their ends)
        theme.SetStylebox("separator", "HSeparator", Pad(Layers(Across(Drawing("fade"), new Color(Ink, 0.55f), 2)), 0, 1));
        theme.SetConstant("separation", "HSeparator", 10);
        theme.SetStylebox("separator", "VSeparator", new StyleBoxLine { Color = new Color(Ink, 0.35f), Thickness = 1, Vertical = true });
        theme.SetConstant("separation", "VBoxContainer", 10);
        theme.SetConstant("separation", "HBoxContainer", 14);
    }

    /// <summary>A line of a height through the middle.</summary>
    static StyleBoxLayer? Across(Texture2D? texture, Color tint, float thick)
    {
        if (Layer(Nine(texture, tint), 1) is not { } layer) return null;
        (layer.AnchorTop, layer.AnchorBottom, layer.OffsetTop, layer.OffsetBottom) = (0.5f, 0.5f, -thick / 2, thick / 2);
        return layer;
    }

    /// <summary>A fill that leaves so many px round it.</summary>
    static StyleBox Inside(StyleBox fill, float by) => Layers(In(fill, by, 1));

    static StyleBox Panel(string name)
    {
        var plate = new Color(Black, 0.82f);
        var edge = new Color(Deco, 0.9f);
        switch (name)
        {
            case TalkBox:
                return Pad(Layers(Layer(Nine(Drawing("talk"), plate, 300, 0, 300, 0)), Layer(Nine(Drawing("talk_line"), edge, 300, 0, 300, 0)), Layer(Nine(Drawing("talk_ends"), new Color(Deco, 0.7f), 300, 0, 300, 0))), 104, 26);
            case NaviBox:
                return Pad(Glow(Flat(new Color(Black, 0.78f), Of("5370ff", 0.9f), 2, 90), Of("5370ff", 0.55f), 14), 90, 26);
            case Signboard:
                return Pad(Layers(Layer(Flat(plate, new Color(Deco, 0.45f), 1), 1), In(All4(Drawing("corners"), edge, 200, true), 5)), 80, 30);
            case SystemMessage:
                return Pad(Layers(Layer(Nine(Drawing("fade"), new Color(Black, 0.86f)), 1), Edge(Nine(Drawing("fade"), new Color(Deco, 0.8f)), true, 1.5f), Edge(Nine(Drawing("fade"), new Color(Deco, 0.8f)), false, 1.5f)), 130, 34);
            case ShopBox:
                return Pad(Layers(Layer(Flat(new Color(Black, 0.86f), edge, 1), 1), In(Flat(null, new Color(Deco, 0.3f), 1), 4, 1)), 60, 24);
            case ObjectiveBox:
            {
                var side = Nine(Picture(GameIcons.Frames, "NextActionWinDeco_00"), Frame);
                if (side is not null) side.AxisStretchVertical = StyleBoxTexture.AxisStretchMode.TileFit;
                var strip = In(side, 7, 7, 0, 7, 0.34f);
                if (strip is not null) (strip.AnchorRight, strip.OffsetRight) = (0, 7 + 43 * 0.34f);
                return Pad(Layers(Piece("NextActionWinBg_01", Box, 90) ?? Layer(Flat(Box), 1), Piece("NextActionWinBg_02", new Color(Noise, 0.8f), 90),
                    Piece("NextActionWinBg_00", Frame, 90, hollow: true) ?? Layer(Flat(null, Frame, 1), 1), strip), strip is null ? 26 : 38, 20, 26, 20);
            }
            case SideBox:
                return Pad(Layers(Layer(Flat(plate), 1), In(All4(Drawing("corners"), new Color(Deco, 0.8f), 200, true), 8)), 34, 34);
            case NamePlate:
                return Pad(Layers(Layer(Nine(Picture(GameIcons.Menus, "MessageNameTextBg_00"), Of("25190c"), 60, 30, 60, 30)) ?? Layer(All4(Drawing("notch"), new Color(0.1f, 0.075f, 0.05f, 0.96f), 60)),
                    Layer(All4(Drawing("notch_line"), Of("483e26", 0.9f), 60, true))), 24, 5);
            case NumberPlate:
                return Pad(Layers(Layer(Nine(Drawing("side"), new Color(Black, 0.75f), 50)), Layer(Nine(Drawing("side_line"), new Color(Deco, 0.8f), 50, 20, 0, 20))), 26, 3, 70, 3);
            case PricePlate:
                return Pad(Layers(Layer(All4(Drawing("notch"), Of("25190c", 0.8f), 60)), Layer(All4(Drawing("notch_line"), new Color(Deco, 0.8f), 60, true))), 20, 6);
            case MapPlate:
                return Pad(Layers(Layer(All4(Drawing("notch"), Of("cea836"), 60)), In(All4(Drawing("notch_line"), new Color(0.24f, 0.17f, 0.06f, 0.85f), 60, true), 3)), 22, 5);
            case HintBar:
                return Pad(Layers(Layer(Nine(Drawing("fade"), new Color(Black, 0.72f)), 1)), 110, 9);
            case TimerBar:
                return Pad(Layers(Layer(Nine(Drawing("fade"), new Color(Black, 0.78f)), 1), Edge(Nine(Drawing("fade"), new Color(Deco, 0.8f)), true, 1), Edge(Nine(Drawing("fade"), new Color(Deco, 0.8f)), false, 1)), 80, 4);
            case QuestNotice:
                return Pad(Layers(Layer(Nine(Drawing("fade_right"), new Color(Black, 0.84f)), 1), Edge(Nine(Drawing("fade_right"), new Color(Deco, 0.9f)), true, 1.5f), Edge(Nine(Drawing("fade_right"), new Color(Deco, 0.9f)), false, 1.5f)), 22, 14, 90, 14);
            case Balloon:
            {
                // (the game's has its tail below, at the left)
                var own = Nine(Picture(GameIcons.Menus, "BalloonWindowCommon_00"), plate, 60, 42, 46, 48);
                return own is null ? Pad(Flat(plate, null, 0, 16), 20, 8) : Pad(Layers(Layer(own, 0.5f)), 21, 13, 21, 11);
            }
            case PlaceFrame:
                return Pad(Layers(Layer(All4(Drawing("corners"), Ink, 200, true), 0.5f)), 90, 60);
            default: // (HudSquare)
                return Pad(Layers(Layer(Flat(new Color(Black, 0.72f)), 1), Layer(Nine(Picture(GameIcons.Menus, "SelectItemBase_01"), new Color(Deco, 0.95f)), 1) ?? In(All4(Drawing("frame"), new Color(Deco, 0.95f), 60, true), 3)), 12, 12);
        }
    }

    /// <summary>A piece of the game's frames as a layer, or null when the project has none.</summary>
    static StyleBoxLayer? Piece(string name, Color tint, float side, float scale = Third, bool hollow = false) => Layer(All4(Picture(GameIcons.Frames, name), tint, side, hollow), scale);

    static void Pressed(Theme theme, string name)
    {
        switch (name)
        {
            case ChoiceButton:
            {
                var line = In(Flat(null, new Color(Deco, 0.55f), 1, 28), 4, 1);
                Buttons(theme, name, [Layer(Flat(new Color(Black, 0.84f), new Color(Deco, 0.5f), 1, 32), 1), line], 46, 14, [In(Flat(null, Ink, 2, 28), 4, 1), Arrow()]);
                break;
            }
            case ListRow:
                Buttons(theme, name, [Layer(Nine(Drawing("fade_right"), new Color(Row, 0.9f)), 1), Layer(Nine(Picture(GameIcons.Frames, "ChallengeIndexBg_01"), new Color(Noise, 0.8f)), 1)], 24, 15,
                    [Layer(Nine(Drawing("fade_right"), new Color(0.2f, 0.31f, 0.7f, 0.55f)), 1), Edge(Nine(Drawing("fade_right"), new Color(0.49f, 0.58f, 0.88f, 0.6f)), true, 1), Edge(Nine(Drawing("fade_right"), new Color(0.49f, 0.58f, 0.88f, 0.6f)), false, 1), Mark()]);
                break;
            default: // (ItemSquare)
                Buttons(theme, name, [In(Flat(new Color("171009")), 5, 1), In(Nine(Picture(GameIcons.Frames, "ValidItemBase_00"), new Color("3b2c1d")), 5, 1),
                    In(Nine(Picture(GameIcons.Frames, "ValidItemBase_01"), new Color("9a8262")), 2, 1) ?? In(Flat(null, new Color("9a8262"), 1), 3, 1)], 12, 12, Light(5));
                break;
        }

        // The arrow beside the answer that is chosen, and the bar beside the row.
        static StyleBoxLayer? Arrow() => Spot(Drawing("arrow"), Ink, 0, 0.5f, 18, 24, 6);
        static StyleBoxLayer? Mark()
        {
            if (Layer(Nine(Picture(GameIcons.Frames, "ChallengeSelect_00"), White), 1) is not { } bar) return null;
            (bar.AnchorRight, bar.OffsetLeft, bar.OffsetRight, bar.OffsetTop, bar.OffsetBottom) = (0, -15, 15, -8, 8);
            return bar;
        }
    }

    /// <summary>The five looks of a button.</summary>
    /// <param name="focus">What is drawn over it while it is chosen, with the keys or with the mouse (which Longshot shows as two looks, never both at once). The light of the game's menus when there is none.</param>
    static void Buttons(Theme theme, string name, StyleBoxLayer?[] face, float across, float down, StyleBoxLayer?[]? focus = null)
    {
        focus ??= Light();
        var over = Layer(Flat(new Color(White, 0.07f)), 1);
        theme.SetStylebox("normal", name, Pad(Layers(face), across, down));
        theme.SetStylebox("hover", name, Pad(Layers([.. face, .. focus]), across, down));
        theme.SetStylebox("pressed", name, Pad(Layers([.. face, name == ChoiceButton ? In(Flat(new Color(White, 0.1f), null, 0, 28), 4, 1) : over, .. focus]), across, down));
        theme.SetStylebox("disabled", name, Pad(Layers([.. face.OfType<StyleBoxLayer>().Take(1)]), across, down));
        theme.SetStylebox("focus", name, Layers(focus));
        foreach (string colour in new[] { "font_color", "font_hover_color", "font_focus_color", "font_pressed_color", "font_hover_pressed_color" }) theme.SetColor(colour, name, Ink);
        theme.SetColor("font_disabled_color", name, new Color(Dim, 0.6f));
    }

    /// <summary>The face, the size and the colour of a text. Numbers have the letters of the other texts, a little smaller, until the project has theirs.</summary>
    static (string Face, int Size, Color Colour) Letters(string name)
    {
        bool own = Within == Edition;
        return name switch
        {
            PlaceName => (GameFonts.Title, 47, Ink), Heading => (GameFonts.Title, 31, Ink), TitleText => (GameFonts.Title, 37, Ink), NameText => (GameFonts.Title, 31, Ink), SectionTitle => (GameFonts.Title, 20, Ink),
            TalkText => (GameFonts.Text, 24, White), SmallText => (GameFonts.Text, 16, Ink), DimText => (GameFonts.Text, 18, Dim),
            NumberText => own ? (GameFonts.Number, 30, Ink) : (GameFonts.Strong, 28, Ink), TotalText => own ? (GameFonts.Number, 20, Dim) : (GameFonts.Strong, 19, Dim),
            MoreText => own ? (GameFonts.Number, 24, Green) : (GameFonts.Strong, 22, Green), LessText => own ? (GameFonts.Number, 24, Red) : (GameFonts.Strong, 22, Red),
            CountText => (own ? GameFonts.NumberDeco : GameFonts.Strong, 36, Ink),
            KeyCap => (GameFonts.Strong, 15, new Color("1c150c")), PlateText => (GameFonts.Title, 17, new Color("2c1f0b")), BalloonText => (GameFonts.Text, 19, Ink), _ => (GameFonts.Title, 104, new Color("c22312")),
        };
    }

    static void Words(Theme theme, string name)
    {
        var (face, size, colour) = Letters(name);
        if (Face(face) is { } font) theme.SetFont("font", name, font);
        theme.SetFontSize("font_size", name, size);
        theme.SetColor("font_color", name, colour);
        if (name == KeyCap) theme.SetStylebox("normal", name, Pad(Glow(Flat(Ink, null, 0, 5), new Color(Black, 0.45f), 3), 7, 1));
    }

    static void Lined(Theme theme, string name)
    {
        var (box, room) = name switch
        {
            KnotLine => (Layers(Half(true), Half(false), Picture(GameIcons.Frames, "OptionSeparateMark_00") is { } knot ? Spot(knot, Ink, 0.5f, 0.5f, 70, 70f * knot.GetHeight() / knot.GetWidth()) : Spot(Drawing("diamond"), Ink, 0.5f, 0.5f, 12, 12)), 22f),
            CurlLine => (Layers(Before(62, 2), Thins(62, 22, 2), Last(Picture(GameIcons.Frames, "LocationDecoLine_01") ?? Drawing("line_end"), 66)), 30f),
            _ => (Layers(Across(Drawing("fade_right"), new Color(Ink, 0.75f), 1.5f), Spot(Drawing("diamond"), Ink, 0, 0.5f, 9, 9, 4)), 9f),
        };
        theme.SetStylebox("separator", name, Pad(box, 0, room / 2));
        theme.SetConstant("separation", name, (int)room);

        // The line to the left or the right of the knot.
        static StyleBoxLayer? Half(bool first)
        {
            if (Across(Drawing("fade"), new Color(Ink, 0.6f), 1.5f) is not { } line) return null;
            (line.AnchorLeft, line.AnchorRight, line.OffsetLeft, line.OffsetRight) = first ? (0f, 0.5f, 0f, -30f) : (0.5f, 1f, 30f, 0f);
            return line;
        }

        static StyleBoxLayer Before(float end, float thick)
        {
            var line = Layer(Flat(Ink), 1)!;
            (line.AnchorTop, line.AnchorBottom, line.OffsetTop, line.OffsetBottom, line.OffsetRight) = (0.5f, 0.5f, -thick / 2, thick / 2, -end);
            return line;
        }

        // The curl begins as a line as thin as a hair, so the line before it runs out over that.
        static StyleBoxLayer? Thins(float from, float to, float thick)
        {
            if (Across(Drawing("fade_right"), Ink, thick) is not { } line) return null;
            (line.AnchorLeft, line.OffsetLeft, line.OffsetRight) = (1, -from, -to);
            return line;
        }

        static StyleBoxLayer? Last(Texture2D? end, float wide)
        {
            if (end is null) return null;
            float high = wide * end.GetHeight() / end.GetWidth();
            return Spot(end, Ink, 1, 0.5f, wide, high, -wide / 2, -1);
        }
    }

    static void Bar(Theme theme, string name)
    {
        var (fill, light, back) = name == MagicBar ? (new Color("2f9e63"), new Color("7fe0a6"), new Color(0, 0, 0, 0.65f)) : (new Color("c8371f"), new Color("ff9a78"), new Color(0, 0, 0, 0.72f));
        theme.SetStylebox("background", name, Flat(back, new Color(Deco, 0.7f), 1));
        theme.SetStylebox("fill", name, Layers(In(Flat(fill), 1, 1), In(Edge(Flat(new Color(light, 0.6f)), true, 2)!, 1)));
        theme.SetFontSize("font_size", name, 12);
    }

    /// <summary>A layer moved in from the sides and the top.</summary>
    static StyleBoxLayer In(StyleBoxLayer layer, float by)
    {
        layer.OffsetLeft += by;
        layer.OffsetRight -= by;
        layer.OffsetTop += by;
        layer.OffsetBottom += by;
        return layer;
    }
}
