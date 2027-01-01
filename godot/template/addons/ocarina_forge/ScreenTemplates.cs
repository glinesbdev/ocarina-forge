using Godot;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// The scenes a new screen can start as that look like the game's own: a conversation, a shop, the notice of a found item. Each is
/// made of the theme with the game's look (<see cref="GameLook"/>), stands where the game has its own, and works as it is. The
/// words in it are to be changed.
/// </summary>
internal static class ScreenTemplates
{
    /// <param name="Name">What an <see cref="Of"/> finds it by.</param>
    /// <param name="Words">What of the game it looks like, as the dialog lists it.</param>
    /// <param name="Note">What it does as it is, and what is to be done.</param>
    /// <param name="ByRule">It is there only when a rule in Blocks shows it.</param>
    public sealed record Template(string Kind, string Name, string Words, string Note, Func<Control> Make, bool ByRule = false);

    const string ByARule = "It is there when a rule in Blocks shows it, for as many seconds as that says.";

    public static readonly IReadOnlyList<Template> All =
    [
        new(OwnScreens.Hud, "taken", "What was taken from Link", "It opens over Link when a rule takes rupees or an item: what it was, how many went and how many are left.", Taken, true),
        new(OwnScreens.Hud, "given", "What was given to Link", "It opens over Link when a rule gives what the game does not show itself, such as a sword or a mask: its picture and its name.", Gift, true),
        new(OwnScreens.Hud, "found", "What Link found", $"The item and how many he has of it, over Link. {ByARule}", Found, true),
        new(OwnScreens.Hud, "number", "A number with its picture", "Link's rupees on a plate at the right edge. Another value and picture make it a counter of your own.", Counter),
        new(OwnScreens.Hud, "hearts", "Hearts and magic", "Link's hearts and his magic, each heart there once he has it.", Hearts),
        new(OwnScreens.Hud, "item", "An item in play", "A square with an item, how many Link has, and the button it is on.", Item),
        new(OwnScreens.Hud, "buttons", "What the buttons do", "A bar at the bottom. Each button is shown as the player's own controller or keyboard has it.", Buttons),
        new(OwnScreens.Hud, "next", "What to do next", "The box with the braid from the page of quests, at the right edge.", Next),
        new(OwnScreens.Hud, "place", "The name of a place", $"The name with its curled line, at the bottom left. {ByARule}", Place, true),
        new(OwnScreens.Hud, "great place", "The name of a large place", $"The name at the top, and the corners round the screen. {ByARule}", GreatPlace, true),
        new(OwnScreens.Hud, "quest", "A new quest", $"The notice at the right edge. {ByARule}", Quest, true),
        new(OwnScreens.Hud, "notice", "A small notice", $"One line near the top. {ByARule}", Notice, true),
        new(OwnScreens.Hud, "timer", "The time of a minigame", "The bar at the top. It starts with the time of day.", Timer),
        new(OwnScreens.Hud, "how to", "How something is done", $"A heading, a sentence and the button for it. {ByARule}", HowTo, true),
        new(OwnScreens.Hud, "enemy", "What Navi tells of an enemy", $"The name, where it lives and what helps against it, at the right. {ByARule}", Enemy, true),
        new(OwnScreens.Hud, "words", "Words without a box", $"What is said in a scene, at the bottom. {ByARule}", Said, true),

        new(OwnScreens.Window, "talk", "A conversation with answers", "The box, who speaks, and two answers, which close it.", () => Talk(GameLook.TalkBox, "A traveller", "You have {link:rupees} rupees with you.\nWill you give me one of them?", "Yes", "No")),
        new(OwnScreens.Window, "navi", "Navi speaks", "The box with Navi's light, and an answer that closes it.", () => Talk(GameLook.NaviBox, null, "Look over there!\nSomething is behind that door.", "I see")),
        new(OwnScreens.Window, "sign", "A signboard", "The board, and an answer that closes it.", () => Talk(GameLook.Signboard, null, "Straight on: the old mill.\nMind the bridge.", "Done")),
        new(OwnScreens.Window, "question", "A question of the game", "The question in the middle of the screen, and two buttons, which close it.", Question),
        new(OwnScreens.Window, "shop", "A ware in a shop", "The ware, its price, what is told of it, and two answers, which close it. A rule in Blocks takes the price and gives the ware.", Shop),
        new(OwnScreens.Window, "given", "What an item is", "The item in its light, its name, and what is told of it.", Given),
        new(OwnScreens.Window, "over", "The end of the game", "The large words on black, and two buttons, which close it.", Over),

        new(OwnScreens.Page, "quests", "The page of quests", "A list, and beside it the heading, the text and what to do next.", Quests),
        new(OwnScreens.Page, "items", "The page of items", "Squares with items and how many Link has, and beside them what one is.", Items),
        new(OwnScreens.Page, "options", "The page of options", "Rows with a name and a button each.", Options),

        new(OwnScreens.Label, "balloon", "What someone says in passing", "The balloon with a line of text. You choose who it is over in the Inspector.", Balloon),
        new(OwnScreens.Label, "life", "An enemy's name and health", "The name between its marks, and a bar for how much health is left. You choose who it is over in the Inspector.", Life),
        new(OwnScreens.Label, "plate", "A name on a plate", "The light plate that places have on the map. You choose who it is over in the Inspector.", Plate),
    ];

    public static Template? Of(string kind, string name) => All.FirstOrDefault(template => template.Kind == kind && template.Name == name);

    // ---- what they are made of ----

    static T In<T>(Node parent, string name, T node) where T : Node => ScreenExamples.In(parent, name, node);

    static T Styled<T>(T node, string look) where T : Control
    {
        node.ThemeTypeVariation = look;
        return node;
    }

    /// <summary>Puts a node at a point of its parent (0 to 1) and px from it, from where it grows as far as it has to: 0 is on from there, 1 is back, 2 both ways.</summary>
    static T At<T>(T node, float x, float y, float right, float down, int across = 2, int along = 2, float width = 0, float height = 0) where T : Control
    {
        (node.AnchorLeft, node.AnchorRight, node.AnchorTop, node.AnchorBottom) = (x, x, y, y);
        (node.OffsetLeft, node.OffsetRight) = across switch { 0 => (right, right + width), 1 => (right - width, right), _ => (right - width / 2, right + width / 2) };
        (node.OffsetTop, node.OffsetBottom) = along switch { 0 => (down, down + height), 1 => (down - height, down), _ => (down - height / 2, down + height / 2) };
        static Control.GrowDirection Way(int way) => way switch { 0 => Control.GrowDirection.End, 1 => Control.GrowDirection.Begin, _ => Control.GrowDirection.Both };
        (node.GrowHorizontal, node.GrowVertical) = (Way(across), Way(along));
        return node;
    }

    static PanelContainer Box(string look) => Styled(new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore }, look);

    static Label Text(string words, string? look = null, HorizontalAlignment side = HorizontalAlignment.Left)
    {
        var label = new Label { Text = words, HorizontalAlignment = side, VerticalAlignment = VerticalAlignment.Center };
        return look is null ? label : Styled(label, look);
    }

    /// <summary>A text that shows a value of the game, with one it could be for Godot to show.</summary>
    static Label Shown(string value, string like, string look = GameLook.NumberText, HorizontalAlignment side = HorizontalAlignment.Left)
    {
        var label = Text(like, look, side);
        label.SetMeta(ScreenMeta.Shows, value);
        return label;
    }

    /// <summary>How many Link has of an item, at the right of a width of its own.</summary>
    static Label Counted(string item, float width)
    {
        var number = Shown(GameValues.Count(item), "12", GameLook.CountText, HorizontalAlignment.Right);
        number.CustomMinimumSize = new Vector2(width, 0);
        return number;
    }

    static Label Middle(string words, string? look = null) => Text(words, look, HorizontalAlignment.Center);

    static Label Wrapped(Label label, float width)
    {
        label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        label.CustomMinimumSize = new Vector2(width, 0);
        label.VerticalAlignment = VerticalAlignment.Top;
        return label;
    }

    /// <summary>A text that shows the player's own button for something, and in Godot the letter of a controller.</summary>
    static Label Key(string action, string letter)
    {
        var key = Middle(letter, GameLook.KeyCap);
        key.CustomMinimumSize = new Vector2(24, 24);
        key.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        key.SetMeta(ScreenMeta.Button, action);
        return key;
    }

    static TextureRect Picture(Texture2D? texture, float width, float height, Color? tint = null) => new()
    {
        Texture = texture, CustomMinimumSize = new Vector2(width, height), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
        MouseFilter = Control.MouseFilterEnum.Ignore, SelfModulate = tint ?? Colors.White, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter,
    };

    static TextureRect Mark(string name, float width, float height, Color tint, string other = "diamond") => Picture(GameLook.Picture(GameIcons.Menus, name) ?? GameLook.Drawing(other), width, height, tint);

    static TextureRect Icon(string item, float size) => Picture(GameLook.Picture(GameIcons.Items, item), size, size);

    static readonly Color Gold = new("ffd28a");

    static VBoxContainer Rows(Node parent, int gap, string name = "Rows")
    {
        var rows = In(parent, name, new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore });
        rows.AddThemeConstantOverride("separation", gap);
        return rows;
    }

    static HBoxContainer Row(Node parent, int gap, string name = "Row", bool middle = false)
    {
        var row = In(parent, name, new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore, Alignment = middle ? BoxContainer.AlignmentMode.Center : BoxContainer.AlignmentMode.Begin });
        row.AddThemeConstantOverride("separation", gap);
        return row;
    }

    static MarginContainer Margins(int left, int top, int right, int bottom)
    {
        var margin = new MarginContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        foreach (var (side, px) in new[] { ("margin_left", left), ("margin_top", top), ("margin_right", right), ("margin_bottom", bottom) }) margin.AddThemeConstantOverride(side, px);
        return margin;
    }

    /// <summary>The answers beside a box, each of which closes the window.</summary>
    static void Answers(Control root, float x, float y, params string[] answers)
    {
        var rows = At(Rows(root, 6, "Answers"), 0.5f, 0.5f, x, y);
        foreach (string answer in answers)
        {
            var button = In(rows, answer, Styled(new Button { Text = answer, CustomMinimumSize = new Vector2(260, 0), Alignment = HorizontalAlignment.Left }, GameLook.ChoiceButton));
            button.SetMeta(ScreenMeta.Closes, true);
        }
    }

    /// <summary>What a window hears, at its foot as the game's menus have it, each with the player's own button or key.</summary>
    static void Keys(Control root)
    {
        // (the bar runs out over the edge of the screen, as it does in the game)
        var row = Row(At(In(root, "Keys", Box(GameLook.HintBar)), 1, 1, 78, -12, 1, 1), 30);
        foreach (var (action, letter, words) in ScreenExamples.WindowKeys)
        {
            var pair = Row(row, 8, $"{words} row");
            In(pair, words, Text(words, GameLook.SmallText));
            In(pair, $"{words} button", Key(action, letter));
        }
    }

    static void Shade(Control root, float dark) =>
        In(root, "Shade", new ColorRect { Color = new Color(0, 0, 0, dark), MouseFilter = Control.MouseFilterEnum.Ignore }).SetAnchorsPreset(Control.LayoutPreset.FullRect);

    static Control Whole() => ScreenExamples.Whole();

    // ---- on the HUD ----

    /// <summary>The light behind an item, with its ring.</summary>
    static Control Light(Node parent, float size)
    {
        var light = In(parent, "Light", new Control { CustomMinimumSize = new Vector2(size, size), MouseFilter = Control.MouseFilterEnum.Ignore });
        In(light, "Glow", Picture(GameLook.Drawing("light"), 0, 0, new Color(1, 0.98f, 0.88f, 0.85f))).SetAnchorsPreset(Control.LayoutPreset.FullRect);
        In(light, "Ring", Picture(GameLook.Drawing("ring"), 0, 0, new Color("ffd98a"))).SetAnchorsPreset(Control.LayoutPreset.FullRect);
        return light;
    }

    /// <summary>What Link has just had or lost, as the game shows it: the item over his head, and at its corner how many he has now of how many he can carry.</summary>
    static Control Over(string item, bool taken, bool given = false)
    {
        var root = Whole();
        // (the middle is the top of his head; the game has the item 60 to 87 of 1080 px above that, which are two thirds as many here)
        root.SetMeta(ScreenMeta.OverLink, true);
        var notice = At(In(root, "Notice", new Control { MouseFilter = Control.MouseFilterEnum.Ignore }), 0.5f, 0.5f, -5, -50, width: 112, height: 112);
        var icon = At(In(notice, "Item", Icon(item, 60)), 0.5f, 0.5f, 0, 0, width: 60, height: 60);
        if (taken)
        {
            icon.SetMeta(ScreenMeta.Taken, true);
            root.SetMeta(ScreenMeta.ByTaking, true);
            At(In(notice, "Taken", Shown("-{item:taken}", "-5", GameLook.LessText)), 0.5f, 0.5f, 17, -14, 0);
        }
        string has = taken ? "item:left" : given ? "item:has" : GameValues.Count(item), most = taken || given ? "item:total" : GameValues.Total(item);
        Control counts;
        if (given)
        {
            icon.SetMeta(ScreenMeta.Taken, true);
            root.SetMeta(ScreenMeta.ByGiving, true);
            // (one sword has no number: its name is where the number would be, and above the number of what he has more of)
            var words = At(Rows(notice, 0, "Words"), 0.5f, 0.5f, 17, 32, 0, 1);
            In(words, "Name", Shown("item:name", "Kokiri Sword", GameLook.SectionTitle));
            counts = Row(words, 2, "Counts");
            counts.SetMeta(ScreenMeta.While, "item:has > 1");
        }
        else counts = At(Row(notice, 2, "Counts"), 0.5f, 0.5f, 16, 17, 0);
        In(counts, "Count", Shown(has, taken ? "45" : "12"));
        // (nothing limits how many he has of most things)
        var of = Row(counts, 2, "Of");
        of.SetMeta(ScreenMeta.While, $"{most} > 0");
        // (smaller letters, on the line that the larger ones stand on)
        (of.OffsetTransformEnabled, of.OffsetTransformPosition) = (true, new Vector2(0, 3));
        In(of, "Slash", Text("/", GameLook.TotalText));
        In(of, "Most", Shown(most, taken ? "200" : "20", GameLook.TotalText));
        ScreenExamples.Moves(root, notice, new Vector2(0, 14));
        return root;
    }

    static Control Taken() => Over("Obj_Rupee_Green", true);

    static Control Gift() => Over("Weapon_Sword_Kokiri", false, true);

    static Control Found() => Over("Item_Bomb", false);

    static Control Counter()
    {
        var root = Whole();
        var plate = At(In(root, "Plate", Box(GameLook.NumberPlate)), 1, 0, 0, 214, 1);
        var row = Row(plate, 8);
        In(row, "Picture", Icon("Obj_Rupee_Green", 34));
        In(row, "Number", Shown("link:rupees", "50")).CustomMinimumSize = new Vector2(64, 0);
        return root;
    }

    static Control Hearts()
    {
        var root = Whole();
        var rows = At(Rows(root, 8), 0, 0, 57, 130, 0, 0);
        var grid = In(rows, "Hearts", new GridContainer { Columns = 10, MouseFilter = Control.MouseFilterEnum.Ignore });
        grid.AddThemeConstantOverride("h_separation", 2);
        grid.AddThemeConstantOverride("v_separation", 1);
        Texture2D? heart = GameLook.Picture(GameIcons.Menus, "HeartW_00_ASTC4x4"), under = GameLook.Picture(GameIcons.Menus, "HeartBase_00"), over = GameLook.Picture(GameIcons.Menus, "HeartFrame_00");
        for (int i = 1; i <= 20; i++)
        {
            var one = In(grid, $"Heart {i}", new TextureProgressBar
            {
                CustomMinimumSize = new Vector2(24, 20), NinePatchStretch = true, MinValue = i - 1, MaxValue = i, Step = 0.25, Value = Math.Clamp(8.5, i - 1, i), MouseFilter = Control.MouseFilterEnum.Ignore,
                TextureUnder = under ?? GameLook.Drawing("diamond"), TextureProgress = heart ?? GameLook.Drawing("diamond"), TextureOver = over, TintUnder = new Color(0, 0, 0, 0.55f),
                TintProgress = heart is null ? GameLook.Red : Colors.White,
            });
            one.SetMeta(ScreenMeta.Shows, "link:hearts");
            // (Link starts with three)
            if (i > 3) one.SetMeta(ScreenMeta.While, $"link:maxHearts >= {i}");
        }
        var magic = In(rows, "Magic", Styled(new ProgressBar { CustomMinimumSize = new Vector2(256, 11), ShowPercentage = false, Value = 70, SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin }, GameLook.MagicBar));
        magic.SetMeta(ScreenMeta.Shows, "link:magic");
        magic.SetMeta(ScreenMeta.While, "link:maxMagic");
        return root;
    }

    static Control Item()
    {
        var root = Whole();
        var square = At(In(root, "Square", Box(GameLook.HudSquare)), 1, 0, -58, 214, 1, 0, 80, 80);
        In(square, "Item", Icon("Item_Bomb", 54));
        At(In(root, "Number", Counted("Item_Bomb", 72)), 1, 0, -62, 260, 1, 0, 72);
        At(In(root, "Button", Key("confirm", "A")), 1, 0, -98, 306, 2, 0);
        return root;
    }

    static Control Buttons()
    {
        var root = Whole();
        var row = Row(At(In(root, "Bar", Box(GameLook.HintBar)), 0.5f, 1, 0, -28, 2, 1), 10);
        foreach (var (action, letter, words) in new[] { ("confirm", "A", "Speak"), ("back", "B", "Leave") })
        {
            In(row, $"{words} button", Key(action, letter));
            In(row, words, Text(words, GameLook.SmallText));
        }
        return root;
    }

    static Control Next()
    {
        var root = Whole();
        var row = Row(At(In(root, "Box", Box(GameLook.ObjectiveBox)), 1, 0, -40, 200, 1, 0), 12);
        In(row, "Dot", Mark("ChallengeIndexDot_01", 20, 20, GameLook.Red)).SizeFlagsVertical = Control.SizeFlags.ShrinkBegin;
        In(row, "Words", Wrapped(Text("Go to the old mill and look for its key."), 270));
        return root;
    }

    static Control Place()
    {
        var root = Whole();
        var rows = At(Rows(root, 0, "Name"), 0, 1, 67, -76, 0, 1);
        rows.CustomMinimumSize = new Vector2(476, 0);
        In(rows, "Place", Text("The Old Mill", GameLook.PlaceName));
        In(rows, "Line", Styled(new HSeparator(), GameLook.CurlLine));
        ScreenExamples.Moves(root, rows, new Vector2(-30, 0), 0.6f);
        return root;
    }

    static Control GreatPlace()
    {
        var root = Whole();
        var frame = In(root, "Frame", Box(GameLook.PlaceFrame));
        frame.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        (frame.OffsetLeft, frame.OffsetTop, frame.OffsetRight, frame.OffsetBottom) = (28, 28, -28, -28);
        In(frame, "Place", Middle("The Wide Meadow", GameLook.PlaceName)).SizeFlagsVertical = Control.SizeFlags.ShrinkBegin;
        ScreenExamples.Moves(root, null, Vector2.Zero, 0.8f);
        return root;
    }

    static Control Quest()
    {
        var root = Whole();
        var box = At(In(root, "Box", Box(GameLook.QuestNotice)), 1, 0, 0, 226, 1, 0, 470);
        var rows = Rows(box, 4);
        In(rows, "Heading", Text("New quest", GameLook.SectionTitle));
        var row = Row(rows, 12);
        In(row, "Dot", Mark("ChallengeIndexDot_01", 20, 20, GameLook.Red));
        In(row, "Quest", Text("The key to the mill"));
        ScreenExamples.Moves(root, box, new Vector2(40, 0), 0.3f);
        return root;
    }

    static Control Notice()
    {
        var root = Whole();
        var bar = At(In(root, "Bar", Box(GameLook.HintBar)), 0.5f, 0, 0, 170);
        In(bar, "Words", Middle("The door is open."));
        ScreenExamples.Moves(root, null, Vector2.Zero, 0.3f);
        return root;
    }

    static Control Timer()
    {
        var root = Whole();
        var row = Row(At(In(root, "Bar", Box(GameLook.TimerBar)), 0.5f, 0, 0, 59), 18, middle: true);
        var orange = new Color("ffd08a");
        In(row, "Left", Mark("DemoNicknameDeco_02", 22, 22, orange));
        In(row, "Time", Shown("time:clock", "12:00", side: HorizontalAlignment.Center)).CustomMinimumSize = new Vector2(110, 0);
        In(row, "Right", Mark("DemoNicknameDeco_02", 22, 22, orange));
        return root;
    }

    static Control HowTo()
    {
        var root = Whole();
        var rows = Rows(At(In(root, "Box", Box(GameLook.SystemMessage)), 0.5f, 0.5f, 0, -33, width: 780), 10);
        In(rows, "Heading", Middle("Rolling", GameLook.NameText));
        In(rows, "Line", Styled(new HSeparator(), GameLook.KnotLine));
        In(rows, "Words", Middle("Run, and press the button to roll."));
        var row = Row(rows, 10, "Button row", true);
        In(row, "Button", Key("confirm", "A"));
        In(row, "Does", Text("Roll", GameLook.SmallText));
        ScreenExamples.Moves(root, null, Vector2.Zero, 0.3f);
        return root;
    }

    static Control Enemy()
    {
        var root = Whole();
        var box = At(In(root, "Box", Box(GameLook.SideBox)), 1, 0.5f, -36, 0, 1, 2, 440);
        var rows = Rows(box, 14);
        var name = Row(rows, 14, "Name row", true);
        In(name, "Left", Picture(GameLook.Drawing("name_left"), 42, 22, GameLook.Ink));
        In(name, "Name", Middle("Hollow Lantern", GameLook.NameText));
        In(name, "Right", Picture(GameLook.Drawing("name_right"), 42, 22, GameLook.Ink));
        In(rows, "Words", Wrapped(Middle("A light that follows whoever comes by.\nOnce it is out, it can be cut."), 360));
        In(rows, "Lives", Middle("Where it lives", GameLook.SectionTitle));
        In(rows, "Line", Styled(new HSeparator(), GameLook.KnotLine));
        In(rows, "Where", Middle("Beside the old mill"));
        In(rows, "Helps", Middle("What helps", GameLook.SectionTitle));
        In(rows, "Second line", Styled(new HSeparator(), GameLook.KnotLine));
        var items = Row(rows, 10, "Items", true);
        foreach (string item in new[] { "Weapon_Shield_Hylian", "Item_DekuNut" }) In(In(items, item, Box(GameLook.HudSquare)), "Item", Icon(item, 38));
        ScreenExamples.Moves(root, box, new Vector2(40, 0), 0.3f);
        return root;
    }

    static Control Said()
    {
        var root = Whole();
        var bar = At(In(root, "Bar", Box(GameLook.HintBar)), 0.5f, 1, 0, -70, 2, 1);
        In(bar, "Words", Middle("It has grown quiet in the forest.", GameLook.TalkText));
        ScreenExamples.Moves(root, null, Vector2.Zero, 0.3f);
        return root;
    }

    // ---- windows ----

    static Control Talk(string look, string? who, string words, params string[] answers)
    {
        var root = Whole();
        var box = At(In(root, "Box", Box(look)), 0.5f, 0.5f, -60, 235, width: 733, height: 200);
        In(box, "Words", Middle(words, GameLook.TalkText));
        if (who is not null)
        {
            var plate = At(In(root, "Name plate", Box(GameLook.NamePlate)), 0.5f, 0.5f, -330, 148);
            In(plate, "Name", Middle(who)).AddThemeFontSizeOverride("font_size", 20);
        }
        // (beside the box, over its end, as the game has them)
        Answers(root, 444, 235, answers);
        Keys(root);
        ScreenExamples.Moves(root, null, Vector2.Zero, 0.2f);
        return root;
    }

    static Control Question()
    {
        var root = Whole();
        Shade(root, 0.45f);
        var box = At(In(root, "Box", Box(GameLook.SystemMessage)), 0.5f, 0.5f, 0, -20, width: 900);
        var rows = Rows(box, 22);
        In(rows, "Words", Wrapped(Middle("Do you want to give up and start again?"), 480));
        // (as far apart as in the game, which leaves room for the light round the one that is chosen)
        var buttons = Rows(rows, 15, "Buttons");
        buttons.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
        foreach (string answer in new[] { "Yes", "No" }) In(buttons, answer, new Button { Text = answer, CustomMinimumSize = new Vector2(243, 0) }).SetMeta(ScreenMeta.Closes, true);
        Keys(root);
        ScreenExamples.Moves(root, null, Vector2.Zero, 0.2f);
        return root;
    }

    static Control Shop()
    {
        var root = Whole();
        var box = At(In(root, "Box", Box(GameLook.ShopBox)), 0.5f, 0.5f, -60, 231, width: 733, height: 200);
        var rows = Rows(box, 4);
        var top = Row(rows, 12, "Ware row");
        In(top, "Item", Icon("Item_Bomb", 44));
        In(top, "Ware", Text("Bombs", GameLook.NameText)).SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        var price = Row(In(top, "Price plate", Box(GameLook.PricePlate)), 8);
        In(price, "Rupee", Mark("ShopPriceIcon_00", 18, 26, GameLook.Ink));
        In(price, "Price", Text("30", GameLook.NumberText));
        In(rows, "Line", Styled(new HSeparator(), GameLook.KnotLine));
        In(rows, "Words", Wrapped(Middle("Bombs that go off a while after they are lit. You have {link:rupees} rupees."), 560));
        Answers(root, 444, 231, "Buy", "Not now");
        Keys(root);
        ScreenExamples.Moves(root, null, Vector2.Zero, 0.2f);
        return root;
    }

    static Control Given()
    {
        var root = Whole();
        Shade(root, 0.55f);
        var rows = At(Rows(root, 8), 0.5f, 0.5f, 0, 0);
        rows.CustomMinimumSize = new Vector2(760, 0);
        var light = Light(rows, 190);
        light.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
        At(In(light, "Item", Icon("Item_Ocarina_Fairy", 96)), 0.5f, 0.5f, 0, 0, width: 96, height: 96);
        In(rows, "Name", Middle("The old ocarina", GameLook.NameText));
        In(rows, "Line", Styled(new HSeparator { CustomMinimumSize = new Vector2(460, 0), SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter }, GameLook.KnotLine));
        In(rows, "Words", Wrapped(Middle("Someone left it in the woods long ago.\nWho plays it is heard far away."), 700));
        In(rows, "Room", new Control { CustomMinimumSize = new Vector2(0, 4), MouseFilter = Control.MouseFilterEnum.Ignore });
        In(rows, "Done", new Button { Text = "Done", CustomMinimumSize = new Vector2(243, 0), SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter }).SetMeta(ScreenMeta.Closes, true);
        Keys(root);
        ScreenExamples.Moves(root, rows, new Vector2(0, 20), 0.3f);
        return root;
    }

    static Control Over()
    {
        var root = Whole();
        Shade(root, 0.92f);
        var rows = At(Rows(root, 16), 0.5f, 0.5f, 0, 0);
        In(rows, "Words", Middle("Game Over", GameLook.GameOverText));
        In(rows, "Room", new Control { CustomMinimumSize = new Vector2(0, 30), MouseFilter = Control.MouseFilterEnum.Ignore });
        foreach (string answer in new[] { "Go on", "Stop" }) In(rows, answer, new Button { Text = answer, CustomMinimumSize = new Vector2(243, 0), SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter }).SetMeta(ScreenMeta.Closes, true);
        Keys(root);
        ScreenExamples.Moves(root, null, Vector2.Zero, 0.8f);
        return root;
    }

    // ---- pages ----

    static (MarginContainer Root, HBoxContainer Columns) Page()
    {
        // (the room Longshot gives a page, below the tabs)
        var (width, height, x, y) = ScreenScript.PageArea;
        var root = Margins(80, 26, 80, 26);
        (root.Position, root.Size) = (new Vector2(x, y), new Vector2(width, height));
        return (root, Row(root, 44, "Columns"));
    }

    static VBoxContainer Card(Node columns, string heading, string words)
    {
        var rows = Rows(columns, 12, "Details");
        rows.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        In(rows, "Heading", Text(heading, GameLook.TitleText));
        In(rows, "Line", Styled(new HSeparator(), GameLook.HeadingLine));
        In(rows, "Words", Wrapped(Text(words), 0));
        return rows;
    }

    static VBoxContainer Listed(Node columns, float width, int gap)
    {
        var list = In(columns, "List", new ScrollContainer { CustomMinimumSize = new Vector2(width, 0), HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled });
        var entries = Rows(list, gap, "Entries");
        entries.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        return entries;
    }

    static Control Quests()
    {
        var (root, columns) = Page();
        var entries = Listed(columns, 390, 6);
        foreach (string quest in new[] { "The key to the mill", "A song for the evening", "Three lanterns" })
            In(entries, quest, Styled(new Button { Text = quest, Alignment = HorizontalAlignment.Left, CustomMinimumSize = new Vector2(0, 62) }, GameLook.ListRow));
        var card = Card(columns, "The key to the mill", "The miller had a key, and now it is gone.\nLink has {link:hearts} of {link:maxHearts} hearts to look for it with.");
        In(card, "Room", new Control { SizeFlagsVertical = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore });
        var next = Row(In(card, "Next", Box(GameLook.ObjectiveBox)), 12);
        In(next, "Dot", Mark("ChallengeIndexDot_01", 20, 20, GameLook.Red)).SizeFlagsVertical = Control.SizeFlags.ShrinkBegin;
        In(next, "To do", Wrapped(Text("Ask by the bridge whether anyone has seen it."), 0)).SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        return root;
    }

    static Control Items()
    {
        var (root, columns) = Page();
        var grid = In(columns, "Squares", new GridContainer { Columns = 5, SizeFlagsVertical = Control.SizeFlags.ShrinkBegin });
        foreach (string gap in new[] { "h_separation", "v_separation" }) grid.AddThemeConstantOverride(gap, 8);
        foreach (string item in new[]
                 {
                     "Item_DekuStick", "Item_DekuNut", "Item_Bomb", "Weapon_Range_Bow", "Item_Arrow_Fire", "Weapon_Range_SlingShot", "Item_Ocarina_Fairy", "Item_Bombchu", "Item_Hookshot", "Item_Arrow_Ice",
                     "Item_Boomerang", "Armor_GlassTruth", "Item_MagicBean", "Item_Hammer", "Item_Arrow_Light",
                 })
        {
            var square = In(grid, item, Styled(new Button { CustomMinimumSize = new Vector2(104, 104), TooltipText = item }, GameLook.ItemSquare));
            // (one he has not got leaves its square empty)
            var icon = At(In(square, "Icon", Icon(item, 0)), 0.5f, 0.5f, 0, 0, width: 70, height: 70);
            icon.SetMeta(ScreenMeta.While, GameValues.Count(item));
            if (item is not ("Item_DekuStick" or "Item_DekuNut" or "Item_Bomb" or "Item_Bombchu" or "Item_MagicBean")) continue;
            var number = At(In(square, "Number", Counted(item, 84)), 1, 1, -10, -4, 1, 1, 84);
            number.AddThemeFontSizeOverride("font_size", 20);
            number.SetMeta(ScreenMeta.While, GameValues.Count(item));
        }
        Card(columns, "Items", "What Link carries.\nWrite what your page tells here.");
        return root;
    }

    static Control Options()
    {
        var (root, columns) = Page();
        var entries = Listed(columns, 0, 4);
        entries.GetParent<Control>().SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        In(entries, "Heading", Text("Options", GameLook.TitleText));
        In(entries, "Line", Styled(new HSeparator(), GameLook.HeadingLine));
        foreach (var (option, now) in new[] { ("Harder enemies", "Off"), ("Hints", "On"), ("Rumors", "On") })
        {
            var row = Row(entries, 20, $"{option} row");
            In(row, "Name", Text(option)).SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            In(row, option, new Button { Text = now, CustomMinimumSize = new Vector2(243, 0) });
            // (a list cuts off what is beyond its side, which the light round a button is)
            In(row, "Room", new Control { MouseFilter = Control.MouseFilterEnum.Ignore });
            In(entries, $"{option} line", new HSeparator());
        }
        return root;
    }

    // ---- over someone ----

    static Control Balloon()
    {
        var root = Box(GameLook.Balloon);
        In(root, "Words", Middle("What a day!", GameLook.BalloonText));
        // (its tail is at the left, and that is over who speaks; the game has it as far from there as this, however near he is)
        root.SetMeta(ScreenMeta.Stands, OwnScreens.LeftEnd);
        (root.OffsetTransformEnabled, root.OffsetTransformPosition) = (true, new Vector2(7, -7));
        root.Size = Vector2.Zero;
        return root;
    }

    static Control Life()
    {
        var root = Rows0();
        var name = Row(root, 8, "Name row", true);
        In(name, "Left", Picture(GameLook.Drawing("name_left"), 30, 16, GameLook.Ink));
        In(name, "Name", Shown("actor:name", "Hollow Lantern", GameLook.SectionTitle, HorizontalAlignment.Center));
        In(name, "Right", Picture(GameLook.Drawing("name_right"), 30, 16, GameLook.Ink));
        var bar = In(root, "Health", Styled(new ProgressBar { CustomMinimumSize = new Vector2(180, 9), ShowPercentage = false, Value = 70, SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter }, GameLook.LifeBar));
        bar.SetMeta(ScreenMeta.Shows, "actor:health");
        root.Size = Vector2.Zero;
        return root;

        static VBoxContainer Rows0()
        {
            var rows = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            rows.AddThemeConstantOverride("separation", 4);
            return rows;
        }
    }

    static Control Plate()
    {
        var root = Box(GameLook.MapPlate);
        In(root, "Name", Middle("The old well", GameLook.PlateText));
        root.Size = Vector2.Zero;
        return root;
    }
}
