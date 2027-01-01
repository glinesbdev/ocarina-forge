using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using static OcarinaForge.Project.OwnScreens;

namespace OcarinaForge.Project;

/// <summary>
/// <see cref="OwnScreens.Generated"/>: the mod's screens for Longshot's UI. Its layout is that of CSS, so a container of Godot's
/// is a flex box or a grid, and a node with anchors is a box with a place of its own. Longshot's screen is 1920x1080 and the
/// project's 1280x720, so all lengths are <see cref="Scale"/> as large.
/// </summary>
public static class ScreenScript
{
    /// <summary>Longshot's px for one of the project's, whose window is 1280 wide (<c>project.godot</c>).</summary>
    public const float Scale = 1.5f;

    /// <summary>The size of a page of the + menu in the project's px, and where it is on the screen: 1914x899 of Longshot's at 3, 111.</summary>
    public static readonly (int Width, int Height, int X, int Y) PageArea = (1276, 599, 2, 74);

    /// <summary>The smallest and the largest letters Longshot has, and the tracks of a grid, all in its own px.</summary>
    const float SmallestText = 6, LargestText = 160;
    public const int MostColumns = 32;

    /// <summary>The classes of Godot's this knows.</summary>
    public static readonly IReadOnlySet<string> Known = new HashSet<string>(StringComparer.Ordinal)
    {
        "Control", "Panel", "ColorRect", "Label", "Button", "TextureRect", "NinePatchRect", "ProgressBar", "TextureProgressBar", "HSeparator", "VSeparator",
        "HBoxContainer", "VBoxContainer", "GridContainer", "HFlowContainer", "VFlowContainer", "MarginContainer", "PanelContainer", "CenterContainer", "ScrollContainer",
    };

    /// <summary>What Longshot shows the player's own button for, by its names, with a controller's button for it.</summary>
    public static readonly IReadOnlyList<(string Action, string Words, string Letter)> Prompts =
    [
        ("confirm", "confirm (A)", "A"), ("back", "go back (B)", "B"), ("compact", "the other button (Y)", "Y"), ("tabs", "change the page (L and R)", "L R"),
        ("updown", "go up and down", "↕"), ("leftright", "go left and right", "↔"),
    ];

    const int Fill = 1, Expand = 2, ShrinkCenter = 4, ShrinkEnd = 8;

    // ---- a style, as Longshot's UI has it ----

    sealed class Style
    {
        readonly List<(string Key, string Code)> _set = [];
        public Style Set(string key, string code)
        {
            int at = _set.FindIndex(item => item.Key == key);
            if (at >= 0) _set[at] = (key, code);
            else _set.Add((key, code));
            return this;
        }
        public bool Has(string key) => _set.Any(item => item.Key == key);
        public string Code => "{ " + string.Join(", ", _set.Select(item => $"{item.Key}: {item.Code}")) + " }";
        public bool Empty => _set.Count == 0;
    }

    static string Px(double godot) => Number(godot * Scale);
    static string Percent(double part) => part == 0 ? "0" : $"\"{Number(part * 100, 4)}%\"";
    static string Quote(string text) => JsonSerializer.Serialize(text);

    /// <summary>Four sides, one number when they are the same.</summary>
    static string Sides(IReadOnlyList<float> sides) => sides.All(side => side == sides[0]) ? Px(sides[0])
        : $"{{ left: {Px(sides[0])}, top: {Px(sides[1])}, right: {Px(sides[2])}, bottom: {Px(sides[3])} }}";

    static string Corners(IReadOnlyList<float> corners) => corners.All(corner => corner == corners[0]) ? Px(corners[0])
        : $"{{ topLeft: {Px(corners[0])}, topRight: {Px(corners[1])}, bottomRight: {Px(corners[2])}, bottomLeft: {Px(corners[3])} }}";

    // ---- colours: Godot multiplies them on the way down, so they are multiplied here ----

    static float[] Channels(string? colour)
    {
        if (colour is null || !Regex.IsMatch(colour, "^#([0-9a-fA-F]{6}|[0-9a-fA-F]{8})$")) return [1, 1, 1, 1];
        float At(int at) => at < colour.Length ? int.Parse(colour.AsSpan(at, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255f : 1;
        return [At(1), At(3), At(5), At(7)];
    }

    static string Colour(float[] channels)
    {
        string text = "#" + string.Concat(channels.Select(channel => ((int)MathF.Round(Math.Clamp(channel, 0, 1) * 255)).ToString("x2", CultureInfo.InvariantCulture)));
        return text.EndsWith("ff", StringComparison.Ordinal) ? text[..7] : text;
    }

    static float[] Times(float[] one, float[] other) => [.. one.Zip(other, (a, b) => a * b)];
    static string Tinted(string? colour, float[] tint) => Quote(Colour(Times(Channels(colour), tint)));

    static float[] Sum(float[]? sides) => sides is { Length: 4 } ? sides : [0, 0, 0, 0];
    static bool Any(float[]? sides) => sides is not null && sides.Any(side => side > 0);

    /// <summary>Puts what a style box draws into a style.</summary>
    static void Face(Style style, ScreenLook look, float[] tint)
    {
        if (look.Fill is not null) style.Set("background", Tinted(look.Fill, tint));
        if (Any(look.Border)) style.Set("border", Sides(look.Border!)).Set("borderColor", Tinted(look.BorderColor, tint));
        if (Any(look.Radius)) style.Set("borderRadius", Corners(look.Radius!));
        if (look.Shadow is not null && look.ShadowSize > 0)
            style.Set("boxShadow", $"{{ x: {Px(look.ShadowX)}, y: {Px(look.ShadowY)}, blur: {Px(look.ShadowSize)}, spread: {Px(look.ShadowSize / 2)}, color: {Tinted(look.Shadow, tint)} }}");
    }

    /// <summary>How a node comes, or how the whole screen goes.</summary>
    static string Motion(ScreenMotion motion)
    {
        var style = new Style();
        static string Pair(float[] pair, Func<double, string> number) => $"[{number(pair[0])}, {number(pair[1])}]";
        if (motion.Opacity is { } opacity) style.Set("opacity", Pair(opacity, value => Number(Math.Clamp(value, 0, 1), 3)));
        if (motion.X is not null || motion.Y is not null)
        {
            string At(int at) => "{ x: " + Px(motion.X?[at] ?? 0) + ", y: " + Px(motion.Y?[at] ?? 0) + " }";
            style.Set("translate", $"[{At(0)}, {At(1)}]");
        }
        if (motion.Scale is { } scale) style.Set("scale", Pair(scale, value => Number(value, 3)));
        style.Set("duration", Number(Math.Clamp(motion.Duration, 0, 60), 3));
        if (motion.Delay > 0) style.Set("delay", Number(Math.Min(motion.Delay, 60), 3));
        return style.Set("easing", Quote(motion.Easing)).Code;
    }

    // ---- one screen ----

    /// <summary>What a node is in, which says how it gets its place.</summary>
    enum In { Free, Row, Column, Grid, Cell, Centre, FlowRow, FlowColumn, Scroll, World }

    /// <summary>What is used of the game, over all screens, so that the script reads no more.</summary>
    sealed class Used
    {
        public SortedSet<string> Values { get; } = new(StringComparer.Ordinal);
        public SortedSet<string> Flags { get; } = new(StringComparer.Ordinal);
        public SortedSet<string> Items { get; } = new(StringComparer.Ordinal);

        /// <summary>The items of which it shows how many Link can carry.</summary>
        public SortedSet<string> Totals { get; } = new(StringComparer.Ordinal);

        /// <summary>What the game is doing.</summary>
        public bool Doing { get; set; }

        /// <summary>The names the game shows the player.</summary>
        public bool Names { get; set; }

        /// <summary>The game's fonts for numbers.</summary>
        public SortedSet<string> Numbers { get; } = new(StringComparer.Ordinal);

        /// <summary>The bytes each picture that is turned may take (<see cref="OwnScreens.RoomToTurn"/>).</summary>
        public int TurnRoom { get; init; }
    }

    sealed class Writer(OwnScreen screen, int number, Used used, IReadOnlySet<string> ownItems, Func<string, bool> limited)
    {
        readonly StringBuilder _styles = new(), _hooks = new();
        readonly HashSet<string> _names = new(StringComparer.Ordinal) { "constructor", "toString", "valueOf", "hasOwnProperty" };
        int _texts, _conditions, _bars;
        bool _focused;

        bool Label => screen.Kind == OwnScreens.Label;
        ScreenValues.Has Has => screen.Has;
        string S => $"s{number}";

        /// <summary>Keeps a style under a name of its own, and gives how a node names it.</summary>
        string Keep(string name, Style style)
        {
            string plain = Regex.Replace(name, "[^A-Za-z0-9]+(.)?", match => match.Groups[1].Value.ToUpperInvariant());
            plain = plain.Length == 0 || char.IsAsciiDigit(plain[0]) ? "n" + plain : char.ToLowerInvariant(plain[0]) + plain[1..];
            string given = plain;
            for (int i = 2; !_names.Add(given); i++) given = $"{plain}{i}";
            _styles.Append($"  {given}: {style.Code},\n");
            return $" style={{{S}.{given}}}";
        }

        /// <summary>The code that reads a value, from what the script last saw of the game.</summary>
        string Read(string name)
        {
            if (GameValues.FlagOf(name) is { } flag)
            {
                used.Flags.Add(flag);
                return $"marks[{Quote(flag)}]";
            }
            if (GameValues.ItemOf(name) is var (item, what))
            {
                if (what == "total")
                {
                    used.Totals.Add(item);
                    return $"most[{Quote(item)}]";
                }
                if (ownItems.Contains(item)) item = OwnItems.Named(item);
                if (what == "name") return Named("item", Quote(item));
                used.Items.Add(item);
                return $"bag[{Quote(item)}]";
            }
            if (ScreenValues.Find(name) is { Shows: { } kind, Of: { } of }) return Named(kind, Read(of));
            // (what only this kind has is given to it as it is drawn)
            if (ScreenValues.Given(name)) return name[(name.IndexOf(':') + 1)..] is var given && name.StartsWith("actor:", StringComparison.Ordinal) ? "actor." + given : given == "file" ? "what" : given;
            used.Values.Add(name);
            if (name == "game:doing") used.Doing = true;
            // (what a menu has too is read as it is shown)
            return name is "game:doing" or "cutscene:playing" or "talk:open" || BlockValues.SlotOf(name) is not null ? BlockValues.HoleCode(name) : $"seen[{Quote(name)}]";
        }

        string Named(string kind, string file)
        {
            used.Names = true;
            return $"nameOf({Quote(kind)}, {file})";
        }

        /// <summary>A text in braces for JSX: as it is, or one that follows the game.</summary>
        string Words(string text)
        {
            var pieces = ScreenValues.Pieces(text, Has);
            if (pieces.All(piece => piece.Value is null)) return $"{{{Quote(text)}}}";
            string code = "`" + string.Concat(pieces.Select(piece => piece.Value is not null ? $"${{{Read(piece.Text)}}}"
                : piece.Text.Replace("\\", "\\\\").Replace("`", "\\`").Replace("$", "\\$").Replace("\r", "").Replace("\n", "\\n"))) + "`";
            string name = $"text{++_texts}";
            _hooks.Append($"  const {name} = useGame(() => {code});\n");
            return $"{{{name}}}";
        }

        /// <summary>What a node waits for, or null when it is always there.</summary>
        string? Condition(ScreenNode node)
        {
            if (Tests(node) is not { } tests) return null;
            string given = $"shown{++_conditions}";
            _hooks.Append($"  const {given} = useGame(() => {tests});\n");
            return given;
        }

        /// <summary>The test itself.</summary>
        string? Tests(ScreenNode node)
        {
            string? Test(string? name, bool there)
            {
                if (string.IsNullOrWhiteSpace(name) || !ScreenValues.Waits(name, Has)) return null;
                var (value, op, number) = ScreenValues.Test(name);
                if (ScreenValues.State(value) is not { } state) return there ? $"{Read(value)} {op} {number}" : op == "!==" ? $"{Read(value)} === {number}" : $"!({Read(value)} {op} {number})";
                used.Doing = true;
                return $"doing() {(there ? "===" : "!==")} {Quote(state.Name)}";
            }
            var tests = new[] { Test(node.While, true), Test(node.Unless, false) }.OfType<string>().ToList();
            return tests.Count == 0 ? null : string.Join(" && ", tests);
        }

        /// <summary>
        /// Whether the screen is there now, for what it hides of the game's HUD: it is up, and neither what the game is doing nor what its
        /// topmost node waits for hides it. (What is given to a screen as it is drawn, such as an actor's health, is not known out here.)
        /// </summary>
        public string There()
        {
            used.Doing = true;
            if (Label) return $"[...over.keys()].some((key) => key.startsWith({Quote(screen.Name + "|")}))";
            string there = $"up.get({Quote(screen.Name)})?.isMounted === true";
            if (screen.Waits && screen.ThereWhile.Count < GameDoing.All.Count) there += $" && {GameDoing.Test(screen.ThereWhile)}";
            return screen.Has == ScreenValues.Has.None && Tests(screen.Root) is { } tests ? $"{there} && {tests}" : there;
        }

        // ---- places ----

        static bool Wraps(ScreenNode node) => node.Text is { Wraps: true };

        /// <summary>Whether a node is as large as what is in it, across or down, and not as the author made it.</summary>
        static bool Follows(ScreenNode node, int axis) => node.Offsets[axis + 2] - node.Offsets[axis] <= node.Needs[axis] + 0.5f && !(axis == 0 && Wraps(node));

        /// <summary>
        /// Whether a text is what makes a node as wide as it is: its own, or one in what is in it. Not one that wraps or is cut, which is as
        /// wide as it is let.
        /// </summary>
        /// <param name="changes">Only one with a value in it, which can be longer in the game than it is in the editor.</param>
        static bool WideByText(ScreenNode node, bool changes = false) => node.Class switch
        {
            "Label" or "Button" => node.Text is { Wraps: false, Clips: false } text && (!changes || text.Text.Contains('{')),
            "HBoxContainer" or "VBoxContainer" or "GridContainer" or "MarginContainer" or "PanelContainer" or "CenterContainer" => node.Under.Any(child => WideByText(child, changes)),
            _ => false,
        };

        /// <summary>Puts a node with anchors into its place in its parent. True, for each way, when it is round a point and has to be put in a box there.</summary>
        static (bool X, bool Y) Free(Style style, ScreenNode node)
        {
            var inset = new List<string>();
            var margin = new List<string>();
            var size = new List<string>();
            bool Axis(int axis, string start, string end, string length)
            {
                float a = node.Anchors[axis], b = node.Anchors[axis + 2], from = node.Offsets[axis], to = node.Offsets[axis + 2];
                void Edge(string side, float part, float px)
                {
                    if (part == 0) inset.Add($"{side}: {Px(px)}");
                    else
                    {
                        inset.Add($"{side}: {Percent(part)}");
                        if (px != 0) margin.Add($"{side}: {Px(px)}");
                    }
                }
                if (Math.Abs(b - a) > 0.0001f)
                {
                    Edge(start, a, from);
                    Edge(end, 1 - b, -to);
                    return false;
                }
                if (!Follows(node, axis))
                {
                    // (from the nearer side, so that a corner stays a corner)
                    if (a == 1) Edge(end, 0, -to);
                    else Edge(start, a, from);
                    size.Add($"{length}: {Px(to - from)}");
                    return false;
                }
                // (Longshot gives it no more room than its parent has left from there, and cuts a text to that. In Godot it goes on past its parent.)
                if (axis == 0 && node.Grow[0] != 2 && WideByText(node)) margin.Add($"{(node.Grow[0] == 0 ? start : end)}: -1920");
                switch (node.Grow[axis])
                {
                    case 0: Edge(end, 1 - a, -to); return false;
                    case 2: Edge(start, a, (from + to) / 2); size.Add($"{length}: 0"); return true;
                    default: Edge(start, a, from); return false;
                }
            }
            var round = (Axis(0, "left", "right", "width"), Axis(1, "top", "bottom", "height"));
            style.Set("position", "\"absolute\"").Set("inset", $"{{ {string.Join(", ", inset)} }}");
            if (margin.Count > 0) style.Set("margin", $"{{ {string.Join(", ", margin)} }}");
            if (size.Count > 0) style.Set("size", $"{{ {string.Join(", ", size)} }}");
            return round;
        }

        static string Aligned(int flags) => (flags & Fill) != 0 ? "\"stretch\"" : (flags & ShrinkCenter) != 0 ? "\"center\"" : (flags & ShrinkEnd) != 0 ? "\"end\"" : "\"start\"";

        /// <summary>The least a node takes: what the author gave it, or for a picture and the like all it needs, since nothing in it takes room.</summary>
        static void Least(Style style, ScreenNode node)
        {
            bool empty = node.Class is "TextureRect" or "NinePatchRect" or "ProgressBar" or "TextureProgressBar" or "HSeparator" or "VSeparator" or "ColorRect" or "Panel" or "Control";
            float[] least = [.. (empty ? node.Needs : node.Least).Select((px, axis) => Limited(node, axis) ? Math.Min(px, node.Most![axis]) : px)];
            var parts = new List<string>();
            if (least[0] > 0) parts.Add($"width: {Px(least[0])}");
            if (least[1] > 0) parts.Add($"height: {Px(least[1])}");
            if (parts.Count > 0) style.Set("minSize", $"{{ {string.Join(", ", parts)} }}");
        }

        /// <summary>Whether a node has a most it can be, across or down.</summary>
        static bool Limited(ScreenNode node, int axis) => node.Most is { } most && most[axis] >= 0;

        /// <summary>The most a node takes, and a text that wraps no more than there is.</summary>
        static void Most(Style style, ScreenNode node, bool within)
        {
            var parts = new List<string>();
            if (Limited(node, 0)) parts.Add($"width: {Px(node.Most![0])}");
            else if (within) parts.Add("width: \"100%\"");
            if (Limited(node, 1)) parts.Add($"height: {Px(node.Most![1])}");
            if (parts.Count > 0) style.Set("maxSize", $"{{ {string.Join(", ", parts)} }}");
        }

        /// <summary>
        /// A node with anchors that would be larger than it can be, as large as it is: it stays at the side it does not grow to. One
        /// whose size is its parent's is left as it is, since that is only known in the game.
        /// </summary>
        static ScreenNode Fitted(ScreenNode node)
        {
            float[] offsets = [.. node.Offsets];
            for (int axis = 0; axis < 2; axis++)
            {
                float over = offsets[axis + 2] - offsets[axis] - (Limited(node, axis) ? node.Most![axis] : float.MaxValue);
                if (over <= 0 || Stretches(node, axis)) continue;
                if (node.Grow[axis] != 1) offsets[axis] += node.Grow[axis] == 0 ? over : over / 2;
                if (node.Grow[axis] != 0) offsets[axis + 2] -= node.Grow[axis] == 1 ? over : over / 2;
            }
            return node with { Offsets = offsets };
        }

        static bool Stretches(ScreenNode node, int axis) => Math.Abs(node.Anchors[axis + 2] - node.Anchors[axis]) > 0.0001f;

        /// <summary>
        /// Gives a node its place in what it is in. What comes back is the style of a box round it, when it needs one: round a point
        /// it grows from both ways, or in the room it is given and does not fill.
        /// </summary>
        /// <param name="shares">Others in the row or column take of its free room too.</param>
        Style? Place(Style style, ScreenNode node, In place, bool shares)
        {
            // (the width that the author gave it is the least it has, as in Godot, since the text in the game can need more)
            if (place == In.Free && !Stretches(node, 0) && !Follows(node, 0) && WideByText(node, changes: true))
            {
                float wide = node.Offsets[2] - node.Offsets[0];
                node = node with { Least = [Math.Max(wide, node.Least[0]), node.Least[1]], Needs = [wide, node.Needs[1]] };
            }
            Least(style, node);
            Most(style, node, Wraps(node) && place != In.Free);
            if (Wraps(node) && place != In.Free) style.Set("size", $"{{ width: {Px(Limited(node, 0) ? node.Size[0] : Math.Max(node.Size[0], node.Least[0]))} }}");
            int across = node.Flags[0], down = node.Flags[1];
            switch (place)
            {
                case In.Free:
                {
                    node = Fitted(node);
                    var at = new Style();
                    var (x, y) = Free(at, node);
                    // (one that may not fill its parent, and does not stay at its left or its top)
                    bool heldAcross = Limited(node, 0) && Stretches(node, 0) && node.Grow[0] != 1, heldDown = Limited(node, 1) && Stretches(node, 1) && node.Grow[1] != 1;
                    if (!x && !y && !heldAcross && !heldDown)
                    {
                        Free(style, node);
                        return null;
                    }
                    style.Set("flexShrink", "0");
                    // (the box round it has the width the author gave the node, or none, which it grows from)
                    if (heldAcross || heldDown) style.Set("size", $"{{ {string.Join(", ", new[] { heldAcross ? "width: \"100%\"" : "", heldDown ? "height: \"100%\"" : "" }.Where(part => part.Length > 0))} }}");
                    if (!x && !heldAcross) style.Set("flexGrow", "1");
                    static string Side(int grow) => grow == 0 ? "\"end\"" : "\"center\"";
                    return at.Set("display", "\"flex\"").Set("flexDirection", "\"row\"").Set("justifyContent", x || heldAcross ? Side(node.Grow[0]) : "\"start\"")
                        .Set("alignItems", y || heldDown ? Side(node.Grow[1]) : "\"stretch\"");
                }
                case In.Row or In.Column or In.FlowRow or In.FlowColumn:
                {
                    bool row = place is In.Row or In.FlowRow;
                    int main = row ? across : down, cross = row ? down : across;
                    if ((main & Expand) == 0)
                    {
                        style.Set("flexShrink", "0").Set("alignSelf", Aligned(cross));
                        return null;
                    }
                    // (what is shared starts from nothing, and a node's own padding would be more than that)
                    var room = (main & Fill) != 0 && !shares ? style : new Style();
                    room.Set("flexGrow", Number(Math.Max(node.Ratio, 0.001), 3)).Set("flexShrink", "0").Set("flexBasis", place is In.Row or In.Column ? "0" : "\"auto\"");
                    // (what it cannot take is the others')
                    if (room != style && Limited(node, row ? 0 : 1)) room.Set("maxSize", row ? $"{{ width: {Px(node.Most![0])} }}" : $"{{ height: {Px(node.Most![1])} }}");
                    if (room == style)
                    {
                        style.Set("alignSelf", Aligned(cross));
                        return null;
                    }
                    room.Set("alignSelf", "\"stretch\"");
                    return Cell(style, room, across, down);
                }
                case In.Grid:
                    style.Set("justifySelf", Aligned(across)).Set("alignSelf", Aligned(down));
                    return null;
                case In.Cell:
                    style.Set("gridRow", "{ start: 1, end: 2 }").Set("gridColumn", "{ start: 1, end: 2 }").Set("justifySelf", Aligned(across)).Set("alignSelf", Aligned(down));
                    return null;
                case In.Centre:
                    style.Set("gridRow", "{ start: 1, end: 2 }").Set("gridColumn", "{ start: 1, end: 2 }").Set("justifySelf", "\"center\"").Set("alignSelf", "\"center\"");
                    return null;
                case In.Scroll:
                    // (as wide as the view only when it expands, as in Godot)
                    style.Set("flexShrink", "0").Set("alignSelf", (across & Expand) != 0 ? Aligned(across) : "\"start\"");
                    return null;
                default:
                    var size = new List<string>();
                    if (!Follows(node, 0)) size.Add($"width: {Px(node.Size[0])}");
                    if (!Follows(node, 1)) size.Add($"height: {Px(node.Size[1])}");
                    if (size.Count > 0) style.Set("size", $"{{ {string.Join(", ", size)} }}");
                    style.Set("position", "\"relative\"");
                    return null;
            }

            static Style Cell(Style style, Style room, int across, int down)
            {
                style.Set("justifySelf", Aligned(across & ~Expand)).Set("alignSelf", Aligned(down & ~Expand));
                return room.Set("display", "\"grid\"").Set("gridTemplateColumns", "[\"1fr\"]").Set("gridTemplateRows", "[\"1fr\"]");
            }
        }

        // ---- nodes ----

        /// <summary>How many times as large what is written now is drawn, with all that it is in.</summary>
        float _zoom = 1;

        /// <summary>A node with all that is in it, as JSX. Empty for one that is left out.</summary>
        public string Node(ScreenNode node, In place, float[] tint, string indent, bool shares = false)
        {
            if (!Known.Contains(node.Class)) return "";
            string? shown = Condition(node);
            tint = Times(tint, Channels(node.Tint));
            var own = Times(tint, Channels(node.OwnTint));
            var style = new Style();
            var round = Place(style, node, place, shares);
            if (node.Clips) style.Set("overflow", "\"hidden\"");
            if (node.Moved is { } moved) style.Set("translate", $"{{ x: {Px(moved[0])}, y: {Px(moved[1])} }}");
            if (node.Zoom is { } zoom) style.Set("scale", Number(zoom, 4));
            if (node.Enter is { } enter) style.Set("enter", Motion(enter));
            string inner = indent + (shown is null ? "" : "  ") + (round is null ? "" : "  ");
            float before = _zoom;
            _zoom *= node.Zoom ?? 1;
            string code = Element(node, style, tint, own, inner);
            _zoom = before;
            if (round is not null)
            {
                string outer = indent + (shown is null ? "" : "  ");
                code = $"{outer}<Box{Keep(node.Name + " place", round)}>\n{code}{outer}</Box>\n";
            }
            return shown is null ? code : $"{indent}{{{shown} ? (\n{code}{indent}) : null}}\n";
        }

        string Under(ScreenNode node, In place, float[] tint, string indent)
        {
            bool shares = place is In.Row or In.Column && node.Under.Count(child => (child.Flags[place == In.Row ? 0 : 1] & Expand) != 0) > 1;
            return string.Concat(node.Under.Select(child => Node(child, place, tint, indent, shares)));
        }

        static string Whole(string indent, string open, string tag, string inside) =>
            inside.Length == 0 ? $"{indent}<{open} />\n" : $"{indent}<{open}>\n{inside}{indent}</{tag}>\n";

        string Element(ScreenNode node, Style style, float[] tint, float[] own, string indent)
        {
            string deeper = indent + "  ";
            switch (node.Class)
            {
                case "Label": return Text(node, style, tint, own, indent);
                case "Button": return Button(node, style, tint, own, indent);
                case "TextureRect":
                    string picture = Picture(node, own, deeper);
                    return Whole(indent, "Box" + Keep(node.Name, style), "Box", picture + Under(node, In.Free, tint, deeper));
                case "ProgressBar" or "TextureProgressBar":
                    string bar = Bar(node, own, deeper);
                    if (node.Look is { } back) bar = Backing(node, back, own, deeper) + bar;
                    if (node.Bar?.Over is { } front) bar += Backing(node, front, own, deeper);
                    return Whole(indent, "Box" + Keep(node.Name, style), "Box", bar + Under(node, In.Free, tint, deeper));
                case "HSeparator" or "VSeparator":
                {
                    bool level = node.Class == "HSeparator";
                    float thick = Math.Max(node.Line, 1);
                    var line = new Style().Set("position", "\"absolute\"").Set("background", Tinted(node.LineColor, own))
                        .Set("inset", level ? "{ left: 0, right: 0, top: \"50%\" }" : "{ top: 0, bottom: 0, left: \"50%\" }")
                        .Set("margin", level ? $"{{ top: {Px(-thick / 2)} }}" : $"{{ left: {Px(-thick / 2)} }}")
                        .Set("size", level ? $"{{ height: {Px(thick)} }}" : $"{{ width: {Px(thick)} }}");
                    if (!style.Has("position")) style.Set("position", "\"relative\"");
                    if (node.Look is { } drawn)
                    {
                        // (as Godot has it: as thick as the style needs to be, in the middle)
                        float[] size = level ? [node.Size[0], node.Line] : [node.Line, node.Size[1]];
                        var room = new Style().Set("position", "\"absolute\"").Set("inset", level ? "{ left: 0, right: 0, top: \"50%\" }" : "{ top: 0, bottom: 0, left: \"50%\" }")
                            .Set("margin", level ? $"{{ top: {Px(-node.Line / 2)} }}" : $"{{ left: {Px(-node.Line / 2)} }}").Set("size", level ? $"{{ height: {Px(node.Line)} }}" : $"{{ width: {Px(node.Line)} }}");
                        return Whole(indent, "Box" + Keep(node.Name, style), "Box", Whole(deeper, "Box" + Keep(node.Name + " line", room), "Box", Drawn(node.Name, drawn, own, size, deeper + "  ")));
                    }
                    return Whole(indent, "Box" + Keep(node.Name, style), "Box", $"{deeper}<Box{Keep(node.Name + " line", line)} />\n");
                }
            }

            var place = node.Class switch
            {
                "HBoxContainer" => In.Row, "VBoxContainer" => In.Column, "GridContainer" => In.Grid, "HFlowContainer" => In.FlowRow, "VFlowContainer" => In.FlowColumn,
                "MarginContainer" or "PanelContainer" => In.Cell, "CenterContainer" => In.Centre, "ScrollContainer" => In.Scroll, _ => In.Free,
            };
            string gapsAre = $"{{ width: {Px(node.Gaps?[0] ?? 0)}, height: {Px(node.Gaps?[1] ?? 0)} }}";
            string aligned = node.Align switch { 1 => "\"center\"", 2 => "\"end\"", _ => "\"start\"" };
            string inside = "";
            string tag = "Box", more = "";
            switch (place)
            {
                case In.Row or In.Column or In.FlowRow or In.FlowColumn:
                    style.Set("display", "\"flex\"").Set("flexDirection", place is In.Row or In.FlowRow ? "\"row\"" : "\"column\"").Set("gap", gapsAre).Set("justifyContent", aligned);
                    if (place is In.FlowRow or In.FlowColumn) style.Set("flexWrap", "\"wrap\"").Set("alignContent", "\"start\"");
                    break;
                case In.Grid:
                {
                    int columns = Math.Clamp(node.Columns, 1, MostColumns);
                    bool Wide(int column) => node.Under.Where((child, at) => at % columns == column).Any(child => (child.Flags[0] & Expand) != 0);
                    int rows = (node.Under.Count + columns - 1) / columns;
                    bool Tall(int row) => node.Under.Skip(row * columns).Take(columns).Any(child => (child.Flags[1] & Expand) != 0);
                    style.Set("display", "\"grid\"").Set("gridTemplateColumns", $"[{string.Join(", ", Enumerable.Range(0, columns).Select(column => Wide(column) ? "\"1fr\"" : "\"auto\""))}]");
                    if (rows is > 0 and <= MostColumns && Enumerable.Range(0, rows).Any(Tall))
                        style.Set("gridTemplateRows", $"[{string.Join(", ", Enumerable.Range(0, rows).Select(row => Tall(row) ? "\"1fr\"" : "\"auto\""))}]");
                    // (what is left over stays at the end)
                    style.Set("gap", gapsAre).Set("justifyContent", "\"start\"").Set("alignContent", "\"start\"");
                    if (Enumerable.Range(0, columns).Any(Wide)) style.Set("justifyContent", "\"stretch\"");
                    if (style.Has("gridTemplateRows")) style.Set("alignContent", "\"stretch\"");
                    break;
                }
                case In.Cell or In.Centre:
                    style.Set("display", "\"grid\"").Set("gridTemplateColumns", "[\"1fr\"]").Set("gridTemplateRows", "[\"1fr\"]");
                    if (node.Class == "MarginContainer" && Any(node.Margins)) style.Set("padding", Sides(node.Margins!));
                    break;
                case In.Scroll:
                    tag = "Scroll";
                    if (node.Sideways) more = " axis=\"inline\"";
                    break;
                default:
                    if (!style.Has("position")) style.Set("position", "\"relative\"");
                    break;
            }
            if (node.Look is { } look)
            {
                if (look.Deep)
                {
                    inside = Backing(node, look, own, deeper);
                    if (place != In.Free) Inside(style, look with { Border = null });
                }
                // (a border takes room from what has a place of its own, as it does not in Godot)
                else if (place == In.Free && Any(look.Border) && node.Under.Count > 0) inside = Backing(node, look, own, deeper);
                else
                {
                    Face(style, look, own);
                    if (place != In.Free) Inside(style, look);
                }
            }
            return Whole(indent, tag + Keep(node.Name, style) + more, tag, inside + Under(node, place, tint, deeper));
        }

        /// <summary>The room a style box keeps free round what is in it. Longshot adds its border to it, and Godot does not.</summary>
        static void Inside(Style style, ScreenLook look)
        {
            var border = Sum(look.Border);
            float[] room = [.. Sum(look.Padding).Select((side, at) => Math.Max(0, side - border[at]))];
            if (Any(room)) style.Set("padding", Sides(room));
        }

        /// <summary>A node's look as a box of its own behind what is in it.</summary>
        string Backing(ScreenNode node, ScreenLook look, float[] tint, string indent)
        {
            var back = new Style().Set("position", "\"absolute\"").Set("inset", "0");
            if (look.Deep) return Whole(indent, "Box" + Keep(node.Name + " back", back), "Box", Drawn(node.Name, look, tint, node.Size, indent + "  "));
            Face(back, look, tint);
            return $"{indent}<Box{Keep(node.Name + " back", back)} />\n";
        }

        /// <summary>What a look draws, for a box that has its place already.</summary>
        /// <param name="size">How large that box is in the editor, by which a picture that is there again and again is counted.</param>
        string Drawn(string name, ScreenLook look, float[] tint, float[] size, string indent)
        {
            var code = new StringBuilder();
            if (look.Fill is not null || Any(look.Border) || look.Shadow is not null)
            {
                var face = new Style().Set("position", "\"absolute\"").Set("inset", "0");
                Face(face, look, tint);
                code.Append($"{indent}<Box{Keep(name + " face", face)} />\n");
            }
            if (look.Frame is { } frame) code.Append(Framed(frame, tint, size, indent));
            foreach (var layer in look.Layers ?? [])
            {
                var at = new Style();
                Free(at, new ScreenNode { Anchors = layer.Anchors, Offsets = layer.Offsets, Needs = [-1, -1] });
                if (layer.Look.Deep) code.Append(Whole(indent, "Box" + Keep(name + " layer", at), "Box", Drawn(name, layer.Look, tint, SizeOf(layer, size), indent + "  ")));
                else
                {
                    Face(at, layer.Look, tint);
                    code.Append($"{indent}<Box{Keep(name + " layer", at)} />\n");
                }
            }
            return code.ToString();
        }

        /// <summary>The most times a picture is there again in a row, so that a small one on a large box does not take all the room Longshot has.</summary>
        const int MostTiles = 40;

        /// <summary>A picture in pieces. The script has a function that lays them out, since the box may be of any size there, and so may the player's screen.</summary>
        string Framed(ScreenFrame frame, float[] tint, float[] size, string indent)
        {
            if (frame.Picture.Source is not { } source || frame.Picture is not { Width: > 0, Height: > 0 } picture) return "";
            tint = Times(tint, Channels(frame.Tint));
            string colour = Colour([tint[0], tint[1], tint[2], 1]);
            float[] cut = frame.Cut is { Length: 4 } given ? given : [0, 0, picture.Width, picture.Height], sides = frame.Margins;
            bool plain = frame.Cut is null && !Any(sides) && frame.Tiles?.Any(tiled => tiled) != true && !frame.Hollow;
            string look = $"src={Attribute(source)}" + (colour == "#ffffff" ? "" : $" tint={Attribute(colour)}") + (tint[3] < 1 ? $" opacity={{{Number(tint[3], 3)}}}" : "");
            if (plain) return $"{indent}<Picture {look} />\n";
            int Again(int axis)
            {
                float one = (cut[axis + 2] - sides[axis] - sides[axis + 2]) * frame.Scale, room = size[axis] - (sides[axis] + sides[axis + 2]) * frame.Scale;
                return frame.Tiles?[axis] != true || one <= 0 || room <= 0 ? 1 : Math.Clamp((int)MathF.Round(room / one), 1, MostTiles);
            }
            string Four(IEnumerable<float> numbers) => $"[{string.Join(", ", numbers.Select(number => Number(number)))}]";
            return $"{indent}<Frame {look} size={{{Four([picture.Width, picture.Height])}}}" + (frame.Cut is null ? "" : $" cut={{{Four(cut)}}}") + $" keep={{{Four(sides)}}} scale={{{Number(frame.Scale * Scale, 4)}}} room={{{Four([Math.Max(size[0], 1) * Scale, Math.Max(size[1], 1) * Scale])}}}"
                + (_zoom == 1 ? "" : $" zoom={{{Number(_zoom, 4)}}}")
                + (Again(0) is var across && Again(1) is var down && across * down > 1 ? $" times={{[{across}, {down}]}}" : "") + (frame.Hollow ? " hollow" : "") + " />\n";
        }

        /// <summary>The style of a text's letters.</summary>
        Style Letters(Style style, ScreenText text, string colour, float[] tint)
        {
            float size = Math.Clamp(text.Size * Scale, SmallestText, LargestText);
            style.Set("font", "\"game\"").Set("fontSize", Number(size)).Set("lineHeight", $"{{ px: {Number(Math.Max(text.LineHeight * Scale, size))} }}").Set("color", Tinted(colour, tint));
            if (text.Weight > 0) style.Set("fontWeight", Number(text.Weight));
            if (!text.Wraps) style.Set("textWrapMode", "\"noWrap\"");
            style.Set("textAlign", text.AlignX switch { 1 => "\"center\"", 2 => "\"right\"", 3 => "\"justify\"", _ => "\"left\"" });
            return style;
        }

        static string Cut(ScreenText text) => text.Lines > 0 ? $" maxLines={{{text.Lines}}}" : "";

        /// <summary>A text in a style it has already: one of Longshot's, or a number in one of the game's fonts for them.</summary>
        string Written(ScreenText text, string style, float[] tint)
        {
            if (text.Numbers is not { } font || !GameNumbers.Write(text.Text, Has)) return $"<Text{style}{Cut(text)}>{Words(text.Text)}</Text>";
            used.Numbers.Add(font);
            double size = Math.Clamp(text.Size * Scale, SmallestText, LargestText);
            string align = text.AlignX switch { 1 => " align=\"center\"", 2 => " align=\"end\"", _ => "" };
            return $"<GameNumber font=\"{font}\" size={{{Number(size)}}} line={{{Number(Math.Max(text.LineHeight * Scale, size))}}} color={{{Tinted(text.Color, tint)}}}{align} text={Words(text.Text)}{style} />";
        }

        string Text(ScreenNode node, Style style, float[] tint, float[] own, string indent)
        {
            var text = node.Text ?? new ScreenText("", 16, 23, "#ffffff");
            // (Longshot's icon of a button is one and a half times as high as its letters, and brings its own box, which is as the label's)
            if (node.Prompt is { Length: > 0 } action)
                return $"{indent}<ButtonPrompt{Keep(node.Name, style.Set("fontSize", Number(Math.Clamp(Math.Max(node.Size[1], 6) * Scale / 1.5, SmallestText, LargestText))).Set("color", Tinted(node.Look?.Fill ?? text.Color, own)))} action=\"{action}\" {{...ownIcons}} />\n";
            if (node.Look is null && node.Under.Count == 0 && text.AlignY is 0 or 3)
                return $"{indent}{Written(text, Keep(node.Name, Letters(style, text, text.Color, own)), own)}\n";
            string deeper = indent + "  ";
            style.Set("display", "\"flex\"").Set("flexDirection", "\"column\"").Set("alignItems", "\"stretch\"")
                .Set("justifyContent", text.AlignY switch { 1 => "\"center\"", 2 => "\"end\"", _ => "\"start\"" });
            if (!style.Has("position")) style.Set("position", "\"relative\"");
            string inside = "";
            if (node.Look is { } look)
            {
                if (look.Deep || Any(look.Border) && node.Under.Count > 0) inside = Backing(node, look, own, deeper);
                else Face(style, look, own);
                Inside(style, inside.Length > 0 ? look with { Border = null } : look);
            }
            var letters = Letters(new Style(), text, text.Color, own).Set("flexShrink", "0");
            return Whole(indent, "Box" + Keep(node.Name, style), "Box",
                inside + $"{deeper}{Written(text, Keep(node.Name + " text", letters), own)}\n" + Under(node, In.Free, tint, deeper));
        }

        static readonly string[] States = ["hover", "focus", "press", "disabled"];

        /// <summary>The round corners of a look, which one of layers has from the first that is as large as all of it.</summary>
        static float[]? Round(ScreenLook look) => Any(look.Radius) ? look.Radius
            : look.Layers?.Where(layer => layer.Anchors is [0, 0, 1, 1] && layer.Offsets.All(side => side == 0)).Select(layer => Round(layer.Look)).FirstOrDefault(round => round is not null);

        string Button(ScreenNode node, Style style, float[] tint, float[] own, string indent)
        {
            string deeper = indent + "  ";
            var text = node.Text ?? new ScreenText("", 16, 23, "#ffffff", 1, 1);
            style.Set("display", "\"flex\"").Set("flexDirection", "\"row\"").Set("alignItems", "\"center\"")
                .Set("justifyContent", text.AlignX switch { 0 => "\"start\"", 2 => "\"end\"", _ => "\"center\"" });
            if (!style.Has("position")) style.Set("position", "\"relative\"");
            Inside(style, (node.Look ?? new ScreenLook()) with { Border = null });
            // (Longshot has a look of its own for what the player is at, which the author's is instead of)
            string none = new Style().Set("background", "\"transparent\"").Code;
            style.Set("background", "\"transparent\"").Set("hover", none).Set("focus", none).Set("press", none);

            var looks = node.Looks ?? [];
            var normal = node.Look ?? new ScreenLook();
            // The looks are boxes behind the words with nothing in them, so that no border moves anything.
            // (the edge Longshot lights round what the player is at has the corners of the button itself)
            if (Round(normal) is { } round) style.Set("borderRadius", Corners(round));
            var back = new Style().Set("position", "\"absolute\"").Set("inset", "0");
            Face(back, normal, own);
            foreach (string state in States)
                if (state != "focus" && looks.TryGetValue(state, out var look))
                {
                    var changed = new Style();
                    Face(changed, look, own);
                    if (look.Fill is null && normal.Fill is not null) changed.Set("background", "\"transparent\"");
                    if (!Any(look.Border) && Any(normal.Border)) changed.Set("border", "0");
                    if (!changed.Empty) back.Set(state, changed.Code);
                }
            string behind = $"{deeper}<Box{Keep(node.Name + " back", back)} />\n";
            // Looks of pictures are all there, each clear but for the one of now.
            bool deep = normal.Deep || looks.Values.Any(look => look.Deep);
            if (deep)
            {
                var others = States.Where(state => state != "focus" && looks.ContainsKey(state)).ToList();
                behind = Of("", normal) + string.Concat(others.Select(state => Of(state, looks[state]))) + (looks.TryGetValue("focus", out var focused) ? Of("focus", focused) : "");
                string Of(string state, ScreenLook look)
                {
                    var shown = new Style().Set("position", "\"absolute\"").Set("inset", "0");
                    if (state.Length > 0) shown.Set("opacity", "0");
                    // (each of the states Longshot has goes before those that are named earlier)
                    foreach (string now in States)
                        if (now == state) shown.Set(now, "{ opacity: 1 }");
                        else if (state != "focus" && others.Contains(now) && Array.IndexOf(States, now) > Array.IndexOf(States, state)) shown.Set(now, "{ opacity: 0 }");
                    string drawn = Drawn(node.Name, look, own, node.Size, deeper + "  ");
                    return drawn.Length == 0 && state != "" ? "" : Whole(deeper, "Box" + Keep($"{node.Name} {(state.Length > 0 ? state : "back")}", shown), "Box", drawn);
                }
            }
            // Godot draws the look of the focus over the one the button has.
            else if (looks.TryGetValue("focus", out var at) && (at.Fill is not null || Any(at.Border)))
            {
                var over = new Style();
                Face(over, at with { Radius = null }, own);
                var ring = new Style().Set("position", "\"absolute\"").Set("inset", "0");
                if (Any(at.Radius)) ring.Set("borderRadius", Corners(at.Radius!));
                behind += $"{deeper}<Box{Keep(node.Name + " focus", ring.Set("focus", over.Code))} />\n";
            }
            var letters = Letters(new Style().Set("position", "\"relative\"").Set("flexShrink", "0"), text, text.Color, own);
            foreach (string state in States)
                if (node.Inks is not null && node.Inks.TryGetValue(state, out string? ink) && ink != text.Color) letters.Set(state, new Style().Set("color", Tinted(ink, own)).Code);

            string first = _focused || node.Disabled ? "" : " autoFocus";
            _focused |= !node.Disabled;
            string open = $"Pressable{Keep(node.Name, style)} label={Attribute(text.Text.Length > 0 ? text.Text : node.Name)} focusKey={Attribute(node.Name)}{first}"
                + (node.Disabled ? " disabled" : "") + $" onPress={{() => press({Quote(screen.Name)}, {Quote(node.Name)}, {(node.Closes ? "true" : "false")})}}";
            string words = text.Text.Length == 0 ? "" : $"{deeper}<Text{Keep(node.Name + " text", letters)}>{Words(text.Text)}</Text>\n";
            return Whole(indent, open, "Pressable", behind + words + Under(node, In.Free, tint, deeper));
        }

        static string Attribute(string text) => $"{{{Quote(text)}}}";

        string Picture(ScreenNode node, float[] tint, string indent)
        {
            if (node.Picture is not { } picture) return "";
            if (picture.Taken && screen.ForAThing)
            {
                var place = new Style().Set("position", "\"absolute\"").Set("inset", "0").Set("size", "{ width: \"100%\", height: \"100%\" }");
                if (tint[3] < 1) place.Set("opacity", Number(tint[3], 3));
                return $"{indent}<TakenPicture what={{what}}{Keep(node.Name + " picture", place)} />\n";
            }
            if (TurnedPicture.Of(node, used.TurnRoom) is { } turned) return Turned(node, turned, tint, indent);
            if (picture.Source is not { } source) return "";
            float width = picture.Width, height = picture.Height;
            bool known = width > 0 && height > 0, middle = picture.Mode == 3, cut = false;
            // (an icon has no fit of its own: Longshot shows all of it, in the middle of its box, so to cover the node its box is larger than that)
            if (picture is { Icon: true, Mode: 6 } && known && node.Size[0] > 0 && node.Size[1] > 0)
            {
                float times = Math.Max(node.Size[0] / width, node.Size[1] / height);
                (width, height, middle, cut) = (width * times, height * times, true, true);
            }
            var style = new Style().Set("position", "\"absolute\"");
            // (kept as large as it is: at the corner, or in the middle)
            if (picture.Mode == 2 && known) style.Set("inset", "{ left: 0, top: 0 }").Set("size", $"{{ width: {Px(width)}, height: {Px(height)} }}");
            else if (middle && known)
                style.Set("inset", "{ left: \"50%\", top: \"50%\" }").Set("margin", $"{{ left: {Px(-width / 2)}, top: {Px(-height / 2)} }}").Set("size", $"{{ width: {Px(width)}, height: {Px(height)} }}");
            else style.Set("inset", "0").Set("size", "{ width: \"100%\", height: \"100%\" }");
            if (tint[3] < 1) style.Set("opacity", Number(tint[3], 3));
            string colour = Colour([tint[0], tint[1], tint[2], 1]), look = colour == "#ffffff" ? "" : $" tint={Attribute(colour)}";
            if (!picture.Icon)
            {
                string fit = picture.Mode switch { 4 or 5 => "contain", 6 => "cover", _ => "fill" };
                return $"{indent}<Image src={Attribute(source)} fit=\"{fit}\"{look}{Keep(node.Name + " picture", style)} />\n";
            }
            string which = picture.Item is { Length: > 0 } item ? $"item={Attribute(item)}" : $"mapIcon={Attribute(picture.MapIcon!)}";
            string edge = cut ? Keep(node.Name + " edge", new Style().Set("position", "\"absolute\"").Set("inset", "0").Set("overflow", "\"hidden\"")) : "";
            string icon = $"{indent}{(cut ? "  " : "")}<Icon {which}{look}{Keep(node.Name + " icon", style)} />\n";
            return cut ? $"{indent}<Box{edge}>\n{icon}{indent}</Box>\n" : icon;
        }

        /// <summary>A picture that is turned, about the middle of its node: a part of the one that has all its turns.</summary>
        string Turned(ScreenNode node, TurnedPicture turned, float[] tint, string indent)
        {
            string half = Number(-turned.Shows / 2.0), all = Number(turned.Shows);
            var style = new Style().Set("position", "\"absolute\"").Set("inset", "{ left: \"50%\", top: \"50%\" }").Set("margin", $"{{ left: {half}, top: {half} }}").Set("size", $"{{ width: {all}, height: {all} }}");
            if (tint[3] < 1) style.Set("opacity", Number(tint[3], 3));
            string colour = Colour([tint[0], tint[1], tint[2], 1]);
            var turn = node.Turn!;
            return $"{indent}<{(turned.Shown.Length > 1 ? "Turning" : "Turned")} src={Attribute(turned.File(node))} side={{{all}}} across={{{turned.Across}}} down={{{turned.Down}}} turns={{[{string.Join(", ", turned.Shown)}]}}"
                + (turned.Places is { } places ? $" places={{[{string.Join(", ", places.Chunk(2).Select(place => $"[{Px(place[0])}, {Px(place[1])}]"))}]}}" : "")
                + (turned.Shown.Length > 1 ? $" seconds={{{Number(turn.Duration, 3)}}}" + (turn.Delay > 0 ? $" delay={{{Number(turn.Delay, 3)}}}" : "") : "")
                + (colour == "#ffffff" ? "" : $" tint={Attribute(colour)}") + $"{Keep(node.Name + " picture", style)} />\n";
        }

        string Bar(ScreenNode node, float[] tint, string indent)
        {
            if (node.Bar is not { } bar) return "";
            string part;
            double span = bar.Most - bar.Least;
            if (bar.Shows is { Length: > 0 } name && ScreenValues.Counts(name, Has))
            {
                part = $"part{++_bars}";
                string most = !bar.Ranged && ScreenValues.MostOf(name, limited) is { } other ? $"0, {Read(other)}" : $"{Number(bar.Least, 4)}, {Number(bar.Most, 4)}";
                _hooks.Append($"  const {part} = useGame(() => partOf({Read(name)}, {most}));\n");
            }
            else part = Number(span > 0 ? Math.Clamp((bar.Value - bar.Least) / span, 0, 1) * 100 : 0);
            bool live = part.StartsWith("part", StringComparison.Ordinal);
            string long_ = live ? $"`${{{part}}}%`" : $"\"{part}%\"";
            var fill = new Style().Set("position", "\"absolute\"").Set("inset", bar.Direction switch
            {
                1 => "{ right: 0, top: 0, bottom: 0 }", 2 => "{ left: 0, right: 0, top: 0 }", 3 => "{ left: 0, right: 0, bottom: 0 }", _ => "{ left: 0, top: 0, bottom: 0 }",
            });
            string filled = "";
            if (bar.Room is { } room && bar.Fill is { } whole)
            {
                // (what fills it is as large as all of the bar, and is cut off where that ends)
                fill.Set("overflow", "\"hidden\"");
                var all = new Style().Set("position", "\"absolute\"").Set("inset", bar.Direction switch { 1 => "{ right: 0, top: 0 }", 3 => "{ left: 0, bottom: 0 }", _ => "{ left: 0, top: 0 }" })
                    .Set("size", $"{{ width: {Px(room[0])}, height: {Px(room[1])} }}");
                filled = Whole(indent + "  ", "Box" + Keep(node.Name + " whole", all), "Box", Drawn(node.Name, whole, tint, room, indent + "    "));
            }
            else if (bar.Fill is { Deep: true } made) filled = Drawn(node.Name, made, tint, node.Size, indent + "  ");
            else if (bar.Fill is { } look) Face(fill, look, tint);
            string kept = Keep(node.Name + " fill", fill);
            string style = kept[" style={".Length..^1];
            string code = Whole(indent, $"Box style={{[{style}, {{ size: {{ {(bar.Direction >= 2 ? "height" : "width")}: {long_} }} }}]}}", "Box", filled);
            if (!bar.Percent || node.Text is not { } text) return code;
            var middle = new Style().Set("position", "\"absolute\"").Set("inset", "0").Set("display", "\"flex\"").Set("alignItems", "\"center\"").Set("justifyContent", "\"center\"");
            return code + $"{indent}<Box{Keep(node.Name + " middle", middle)}>\n{indent}  <Text{Keep(node.Name + " text", Letters(new Style(), text, text.Color, tint))}>"
                + (live ? $"{{`${{Math.round({part})}}%`}}" : $"{{\"{Math.Round(double.Parse(part, CultureInfo.InvariantCulture))}%\"}}") + $"</Text>\n{indent}</Box>\n";
        }

        // ---- the whole ----

        /// <summary>
        /// A label with its middle or one of its ends over the actor. Longshot has the middle of what it is given there, so for an
        /// end that is a room of two halves, each as wide as the label, and one of them empty.
        /// </summary>
        string Standing(string? end, ScreenNode root, float[] tint)
        {
            if (end is not (OwnScreens.LeftEnd or OwnScreens.RightEnd)) return Node(root, In.World, tint, "      ");
            const string Empty = "        <Box />\n";
            string halves = "Box" + Keep("Halves", new Style().Set("display", "\"grid\"").Set("gridTemplateColumns", "[\"1fr\", \"1fr\"]")), placed = Node(root, In.World, tint, "        ");
            return Whole("      ", halves, "Box", end == OwnScreens.LeftEnd ? Empty + placed : placed + Empty);
        }

        /// <summary>
        /// A whole screen that moves with Link, its middle on the top of his head. Longshot has what it is given there stand on the point,
        /// so it is given the upper half, and the lower one hangs out of it. (Who he is is asked again: a load makes another of him.)
        /// </summary>
        string OverLink(Style all, string inside)
        {
            _hooks.Append($"  const link = useGame(() => player.actor()?.key), tall = useGame(() => state().age === \"adult\" ? {Number(OwnScreens.AdultLink)} : {Number(OwnScreens.ChildLink)});\n");
            string half = Keep("Over Link", all.Set("size", "{ width: 1920, height: 540 }")), gone = Gone();
            string whole = Keep("Whole screen", new Style().Set("position", "\"absolute\"").Set("inset", "{ left: 0, top: 0 }").Set("size", "{ width: 1920, height: 1080 }"));
            if (gone.Length > 0) whole = $" style={{[{whole[" style={".Length..^1]}{gone}]}}";
            return $"    <World at={{link ?? {{ x: 0, y: -10000, z: 0 }}}} offset={{{{ x: 0, y: tall, z: 0 }}}} maxDistance={{1000}} occlude=\"none\"{half}>\n"
                + Whole("      ", "Box" + whole, "Box", inside) + "    </World>\n";
        }

        /// <summary>What hides a HUD piece while the game does what it is not there for, as one more of the styles of the box it is in.</summary>
        string Gone()
        {
            if (screen.ThereWhile.Count >= GameDoing.All.Count) return "";
            used.Doing = true;
            _hooks.Append($"  const there = useGame(() => {GameDoing.Test(screen.ThereWhile)});\n");
            return ", there ? {} : { display: \"none\" }";
        }

        public string Code()
        {
            float[] white = [1, 1, 1, 1];
            string name = $"Screen{number}", body;
            var root = screen.Root;
            string exit = root.Exit is { } goes ? Motion(goes) : "";
            var all = new Style().Set("position", "\"relative\"").Set("size", "{ width: \"100%\", height: \"100%\" }");
            switch (screen.Kind)
            {
                case Page:
                    // (the menu's pane is the page's whole room, wherever the scene has it)
                    body = Node(root with { Anchors = [0, 0, 1, 1], Offsets = [0, 0, 0, 0] }, In.Free, white, "      ");
                    body = Whole("    ", "Box" + Keep("Whole page", all), "Box", body);
                    break;
                case OwnScreens.Window:
                {
                    var window = new Style().Set("padding", "0").Set("background", "\"transparent\"");
                    if (exit.Length > 0) window.Set("exit", exit);
                    body = Whole("      ", "Box" + Keep("Whole screen", all), "Box", Node(root, In.Free, white, "        "));
                    body = $"    <Window titleBar={{false}} fullscreen{Keep("Window", window)} onClose={{() => closed({Quote(screen.Name)})}}>\n{body}    </Window>\n";
                    break;
                }
                case OwnScreens.Label:
                    used.Doing |= screen.ThereWhile.Count < GameDoing.All.Count;
                    body = $"    <World at={{who}} offset={{{{ x: 0, y: {Number(screen.Above)}, z: 0 }}}} maxDistance={{{Number(Math.Clamp(screen.Within, 1, 1000))}}} occlude=\"{(screen.Through ? "none" : "hide")}\">\n"
                        + Standing(screen.Stands, root, white) + "    </World>\n";
                    break;
                default:
                    // (what is on the HUD is only as large as it says, so it says how large the screen is)
                    if (exit.Length > 0) all.Set("exit", exit);
                    if (screen.OverLink)
                    {
                        body = OverLink(all, Node(root, In.Free, white, "        "));
                        break;
                    }
                    string kept = Keep("Whole screen", all);
                    _hooks.Append("  const across = useGame(() => room(\"width\"));\n  const down = useGame(() => room(\"height\"));\n");
                    // (what the game does now may hide it: it stays where it is, so that it does not come in anew when a menu closes)
                    string gone = Gone();
                    body = Whole("    ", $"Box style={{[{kept[" style={".Length..^1]}, {{ size: {{ width: across, height: down }} }}{gone}]}}", "Box", Node(root, In.Free, white, "      "));
                    break;
            }
            string given = Label ? "{ who, actor }: { who: Who; actor: Its }" : screen.ByTaking ? "{ what, taken, left, total }: Took" : screen.ByGiving ? "{ what, given, has, total }: Gave" : "";
            return $"// ---- {screen.Name} ({screen.Scene}) ----\n\nconst {S} = styles({{\n{_styles}}});\n\nfunction {name}({given}) {{\n{_hooks}  return (\n{body}  );\n}}\n\n";
        }
    }

    // ---- the script ----

    /// <summary>What Link has, of <c>link</c>, and what the state of the game tells, of <c>now</c>, by the names of <see cref="GameValues"/>.</summary>
    static readonly SortedDictionary<string, string> LinkCode = new(StringComparer.Ordinal)
    {
        ["link:hearts"] = "(link.life ?? 0) / 4", ["link:maxHearts"] = "(link.maxLife ?? 0) / 4", ["link:health"] = "link.life ?? 0", ["link:maxHealth"] = "link.maxLife ?? 0",
        ["link:rupees"] = "link.rupees ?? 0", ["link:maxRupees"] = "link.maxRupees ?? 0",
    }, StateCode = new(StringComparer.Ordinal)
    {
        ["link:age"] = "now.age ?? seen[\"link:age\"]", ["map:file"] = "now.map ?? seen[\"map:file\"]", ["time:hour"] = "Math.round(hour * 100) / 100",
        [GameValues.Clock] = "`${Math.floor(hour)}:${`${Math.floor((hour % 1) * 60)}`.padStart(2, \"0\")}`",
    };

    /// <param name="project">What the mod has of its own: the flags that are kept in the save, which are read another way, its actors and its items.</param>
    public static string Compile(IReadOnlyList<OwnScreen> screens, BlockProject project)
    {
        var kept = project.Kept.ToHashSet(StringComparer.Ordinal);
        var used = new Used { TurnRoom = OwnScreens.RoomToTurn(screens) };
        var parts = new StringBuilder();
        // (what the author's own items are made from, which is limited as they are)
        var made = (project.ItemFaces?.Value ?? []).ToDictionary(item => item.Key, item => item.Value.From, StringComparer.Ordinal);
        var hiding = new List<string>();
        for (int i = 0; i < screens.Count; i++)
        {
            var writer = new Writer(screens[i], i + 1, used, project.Items, item => project.OwnMost?.Value.ContainsKey(item) == true || CarryLimits.Has(made.GetValueOrDefault(item, item)));
            parts.Append(writer.Code());
            if (screens[i].InPlaceOf is { Count: > 0 } hidden)
                hiding.Add($"  {{ parts: [{string.Join(", ", hidden.Select(Quote))}], there: () => {writer.There()} }},\n");
        }
        var hides = screens.SelectMany(screen => screen.InPlaceOf).ToHashSet(StringComparer.Ordinal);

        var code = new StringBuilder(Marker + "\n" + About.ReplaceLineEndings("\n"));
        bool labels = screens.Any(screen => screen.Kind == OwnScreens.Label), pages = screens.Any(screen => screen.Kind == Page);
        bool hud = screens.Any(screen => screen is { Kind: Hud, OverLink: false }), over = screens.Any(screen => screen is { Kind: Hud, OverLink: true }), windows = screens.Any(screen => screen.Kind == OwnScreens.Window);
        // (what is read as it is shown is not kept from what the game was last seen with)
        var seen = used.Values.Where(value => LinkCode.ContainsKey(value) || StateCode.ContainsKey(value) || value is "link:magic" or "link:maxMagic").ToList();
        bool ofLink = seen.Any(LinkCode.ContainsKey), ofState = seen.Any(StateCode.ContainsKey);
        bool magic = seen.Contains("link:magic"), mostMagic = seen.Contains("link:maxMagic");
        bool wears = used.Values.Overlaps(["link:sword", "link:shield", "link:tunic"]), puts = used.Values.Overlaps(["link:mask", "link:boots"]), talks = used.Values.Contains("talk:open");
        bool totals = used.Totals.Count > 0 || screens.Any(screen => screen is { Kind: Hud, ForAThing: true });
        bool marks = used.Flags.Count > 0 || magic || mostMagic || totals || wears || puts, keeps = used.Flags.Any(kept.Contains);
        bool reads = seen.Count + used.Flags.Count + used.Items.Count + used.Totals.Count > 0;
        var taking = screens.Where(screen => screen is { Kind: Hud, ByTaking: true }).ToList();
        var giving = screens.Where(screen => screen is { Kind: Hud, ByTaking: false, ByGiving: true }).ToList();
        List<OwnScreen> things = [.. taking, .. giving];
        // (a mask is given by one name and has its icon under another, which the game is asked for)
        bool asksIcons = giving.Any(OwnScreens.PicturesTaken);
        used.Names |= asksIcons;
        used.Doing |= things.Any(screen => screen.ThereWhile.Count < GameDoing.All.Count);
        bool link = ofLink || labels || over, plays = used.Doing && project.Plays || used.Values.Contains("cutscene:playing");

        var own = screens.Where(screen => screen.Kind == OwnScreens.Label && Blocks.IsOwn(screen.Over, out _)).Select(screen => screen.Over.Trim()[1..]).Distinct().Order(StringComparer.Ordinal).ToList();
        string body = parts.ToString();
        bool prompts = body.Contains("<ButtonPrompt", StringComparison.Ordinal);
        string[] shared = [.. new[] { hides.Count > 0 ? "NotAvailableError" : "", pages || prompts ? "has" : "" }.Where(name => name.Length > 0)];
        if (shared.Length > 0) code.Append($"import {{ {string.Join(", ", shared)} }} from \"longshot\";\n");
        if (labels) code.Append("import type { ActorInfo } from \"longshot\";\nimport { list } from \"longshot/actors\";\n");
        if (used.Names) code.Append(GameValues.NamesImport).Append('\n');
        string[] game = [.. new[] { marks ? "flags" : "", ofState || used.Doing || over ? "state" : "", reads || labels || things.Count > 0 || hides.Count > 0 ? "update" : "" }.Where(name => name.Length > 0)];
        if (game.Length > 0) code.Append($"import {{ {string.Join(", ", game)} }} from \"longshot/game\";\n");
        if (used.Items.Count > 0) code.Append("import { held } from \"longshot/items\";\n");
        if (puts) code.Append("import items from \"longshot/items\";\n");
        code.Append("import log from \"longshot/log\";\n");
        if (own.Count > 0) code.Append("import { self } from \"longshot/mods\";\n");
        if (link) code.Append("import player from \"longshot/player\";\n");
        bool numbers = used.Numbers.Count > 0;
        if (numbers) code.Append("import romfs from \"longshot/romfs\";\n");
        // (what has a clock is only in a script that has a picture that turns as it comes)
        bool turning = body.Contains("<Turning ", StringComparison.Ordinal);
        if (turning) code.Append("import * as time from \"longshot/time\";\n");
        bool frames = body.Contains("<Frame ", StringComparison.Ordinal), whole = body.Contains("<Picture ", StringComparison.Ordinal);
        bool turned = turning || body.Contains("<Turned ", StringComparison.Ordinal), ofTaken = things.Any(OwnScreens.PicturesTaken), images = frames || whole || ofTaken;
        var pieces = new[] { "Box", "ButtonPrompt", "Icon", "Image", "Pressable", "Scroll", "Text", "Window", "World" }.Where(piece => body.Contains($"<{piece}", StringComparison.Ordinal)).ToHashSet(StringComparer.Ordinal);
        if (ofTaken) pieces.Add("Icon");
        if (asksIcons) pieces.Add("useGame");
        if (images) pieces.Add("Image");
        if (turned) pieces.UnionWith(turning ? ["Box", "Image", "useEffect", "useState"] : ["Box", "Image"]);
        if (numbers) pieces.UnionWith(["Box", "Canvas", "Text", "useGame"]);
        if (pages) pieces.Add("createPausePage");
        pieces.UnionWith(GameHud.Imports(hides));
        pieces.Add("mount");
        if (hud || frames) pieces.Add("screen");
        if (frames) pieces.UnionWith(["useGame", "useState"]);
        if (screens.Count > 0) pieces.Add("styles");
        if (body.Contains("useGame(", StringComparison.Ordinal)) pieces.Add("useGame");
        code.Append($"import {{ {string.Join(", ", pieces.Order(StringComparer.Ordinal))} }} from \"longshot/ui\";\nimport type {{ Mounted, {(ofTaken || numbers || turned ? "StyleRef, " : "")}UiElement }} from \"longshot/ui\";\n");
        if (plays) code.Append($"import {{ cutscenes }} from \"./{Cutscenes.Generated}\";\n");
        if (keeps) code.Append($"import {{ kept }} from \"./{KeptFlags.Generated}\";\n");
        if (talks) code.Append($"import {{ talks }} from \"./{OwnTalks.Generated}\";\n");
        code.Append('\n');

        if (reads)
        {
            code.Append("// ---- what the screens show of the game, as it was last seen: a menu has no Link\n\n");
            if (seen.Count > 0)
                code.Append($"const seen = {{ {string.Join(", ", seen.Select(value => $"{Quote(value)}: {(value == GameValues.Clock ? "\"0:00\"" : GameValues.Find(value)!.Number ? "0" : "\"\"")}"))} }};\n");
            if (used.Flags.Count > 0) code.Append($"const marks: Record<string, number> = {{ {string.Join(", ", used.Flags.Select(flag => $"{Quote(flag)}: 0"))} }};\n");
            if (used.Items.Count > 0) code.Append($"const bag: Record<string, number> = {{ {string.Join(", ", used.Items.Select(item => $"{Quote(item)}: 0"))} }};\n");
            if (used.Totals.Count > 0) code.Append($"const most: Record<string, number> = {{ {string.Join(", ", used.Totals.Select(item => $"{Quote(item)}: 0"))} }};\n");
            code.Append("\nupdate.on(() => {\n");
            if (ofLink)
            {
                code.Append("  const link = player.state();\n  if (link) {\n");
                foreach (string value in seen.Where(LinkCode.ContainsKey)) code.Append($"    seen[{Quote(value)}] = {LinkCode[value]};\n");
                code.Append("  }\n");
            }
            if (magic) code.Append("  if (flags.has(\"PlayerStatus.MP\")) seen[\"link:magic\"] = flags.get(\"PlayerStatus.MP\");\n");
            if (mostMagic) code.Append("  if (flags.has(\"PlayerStatus.MPMax\")) seen[\"link:maxMagic\"] = flags.get(\"PlayerStatus.MPMax\");\n");
            if (ofState)
            {
                code.Append("  const now = state();\n");
                if (seen.Contains("time:hour") || seen.Contains(GameValues.Clock)) code.Append("  const hour = now.timeOfDay ?? 0;\n");
                foreach (string value in seen.Where(StateCode.ContainsKey)) code.Append($"  seen[{Quote(value)}] = {StateCode[value]};\n");
            }
            if (used.Flags.Count > 0)
                code.Append(keeps
                    ? "  for (const flag of Object.keys(marks)) {\n    if (kept.has(flag)) marks[flag] = kept.get(flag);\n    else if (flags.has(flag)) marks[flag] = flags.get(flag);\n  }\n"
                    : "  for (const flag of Object.keys(marks)) if (flags.has(flag)) marks[flag] = flags.get(flag);\n");
            if (used.Items.Count > 0)
                code.Append("  for (const item of Object.keys(bag)) {\n    // (one the game does not know, as when the mod's items could not be made)\n    try { bag[item] = held(item) ?? bag[item]; } catch { }\n  }\n");
            if (used.Totals.Count > 0) code.Append("  for (const item of Object.keys(most)) most[item] = mostOf(item);\n");
            code.Append("});\n\n");
        }
        if (totals) code.Append(string.Join('\n', CarryLimits.Code(made, project.OwnMost?.Value))).Append('\n');
        if (prompts) code.Append("/** The game's own icons of the buttons, where this Longshot can show them. */\nconst ownIcons = has(\"ui.buttonPrompt.gameIcon\") ? { gameIcon: true } : {};\n\n");
        if (used.Doing) code.Append(string.Join('\n', GameDoing.Code(project.Plays))).Append('\n');
        if (hides.Count > 0) code.Append(string.Join('\n', GameHud.Code(hides))).Append('\n');
        if (wears) code.Append(string.Join('\n', BlockValues.WornCode)).Append('\n');
        if (puts) code.Append(string.Join('\n', BlockValues.PutOnCode)).Append('\n');
        if (used.Names) code.Append(string.Join('\n', GameValues.NamesCode(waits: false))).Append('\n');
        if (body.Contains("partOf(", StringComparison.Ordinal))
            code.Append("/** How much of a bar is full, in hundredths. */\nfunction partOf(value: number, least: number, most: number): number {\n"
                + "  return most > least ? Math.round(Math.min(1, Math.max(0, (value - least) / (most - least))) * 1000) / 10 : 0;\n}\n\n");
        if (hud)
            code.Append("/** How large the screen is as the HUD measures it: 1920 by 1080, and more one way on a screen of another shape. */\nfunction room(side: \"width\" | \"height\"): number {\n"
                + "  const now = screen();\n  return now ? Math.round(now[side] / now.scale) : side === \"width\" ? 1920 : 1080;\n}\n\n");
        if (numbers) code.Append(GameNumbers.Code(used.Numbers));
        if (whole) code.Append(Pictured);
        if (frames) code.Append(FramesCode);
        if (turned) code.Append(TurnedCode);
        if (turning) code.Append(TurningCode);
        if (labels) code.Append("type Who = ActorInfo[\"actor\"];\n/** What a label shows of who it is over. */\ntype Its = { file: string; health: number; maxHealth: number };\n\n");
        if (taking.Count > 0)
            code.Append("/** What a rule took from Link: its name in the game, how many, how many he has left, and how many he can carry. */\ntype Took = { what: string; taken: number; left: number; total: number };\n\n");
        if (giving.Count > 0)
            code.Append("/** What a rule gave to Link: its name in the game, how many, how many he has now, and how many he can carry. */\ntype Gave = { what: string; given: number; has: number; total: number };\n\n");
        if (ofTaken)
            code.Append((asksIcons ? GivenPicture : TakenPicture).Replace("/*FACES*/", string.Join(", ", (project.ItemFaces?.Value ?? []).OrderBy(item => item.Key, StringComparer.Ordinal)
                .Select(item => $"{Quote(item.Key)}: {(item.Value.Icon ? $"{{ icon: {Quote(OwnScreens.ItemPicture(item.Key))} }}" : $"{{ from: {Quote(item.Value.From)} }}")}"))));
        code.Append(body);

        code.Append("// ---- showing them ----\n\n");
        if (own.Count > 0) code.Append(string.Join('\n', Blocks.OwnHelper(own, project, []))).Append('\n');
        // (Longshot hides what goes with the game wherever the game's own HUD is off, so one that is there in a scene, a load or the title does not)
        code.Append("type Screen = { kind: \"hud\" | \"window\" | \"label\"" + (over ? " | \"over\"" : "") + "; draw: () => UiElement; withGame: boolean };\n\nconst all: Record<string, Screen> = {\n");
        for (int i = 0; i < screens.Count; i++)
            if (screens[i] is { Kind: Hud or OwnScreens.Window } screen)
                code.Append($"  {Quote(screen.Name)}: {{ kind: \"{(screen is { Kind: Hud, OverLink: true } ? "over" : screen.Kind)}\", draw: () => <Screen{i + 1}{(screen.ByTaking ? " {...took}" : screen is { Kind: Hud, ByGiving: true } ? " {...gave}" : "")} />, withGame: {(screen.ThereWhile.All(state => state is GameDoing.Play or GameDoing.Menu) ? "true" : "false")} }},\n");
        code.Append("};\n");
        (string Kind, string Open)[] ways = [.. new[] { ("window", windows ? OpenWindow : ""), ("over", over ? OpenOver : ""), (Hud, hud ? OpenHud : "") }.Where(way => way.Item2.Length > 0)];
        code.Append(ways.Length == 0 ? NoShowing : Showing.Replace("/*OPEN*/", string.Join("\n      : ", ways.Select((way, i) => (i < ways.Length - 1 ? $"screen.kind === \"{way.Kind}\" ? " : "") + way.Open))));
        code.Append(labels ? Labels.Replace("/*LABELS*/\n", string.Concat(screens.Select((screen, i) => (screen, i)).Where(item => item.screen.Kind == OwnScreens.Label).Select(item =>
            $"  {{ screen: {Quote(item.screen.Name)}, file: {(Blocks.IsOwn(item.screen.Over, out string id) ? $"own({Quote(id)})" : Quote(item.screen.Over.Trim()))}, within: {Number(Math.Clamp(item.screen.Within, 1, 1000))}, on: {(item.screen.ByRule ? "false" : "true")},\n"
            + $"    there: () => {(item.screen.ThereWhile.Count < GameDoing.All.Count ? GameDoing.Test(item.screen.ThereWhile) : "true")},\n"
            + $"    draw: (who, actor) => <Screen{item.i + 1} who={{who}} actor={{actor}} /> }},\n"))) : "");
        if (hides.Count > 0) code.Append(Hiding.Replace("/*HIDING*/\n", string.Concat(hiding)));
        if (things.Count > 0) code.Append(ThingsCode(taking, giving));
        code.Append(Outside.Replace("/*TOOK*/\n", (taking.Count > 0 ? Took : NoTook) + (giving.Count > 0 ? Gave : project.AsksGave?.Value == true ? NoGave : "")).Replace("/*LABEL-SHOW*/\n", labels ? "    const label = labels.find((one) => one.screen === name);\n    if (label) { label.on = true; label.until = seconds > 0 ? seconds : null; return; }\n" : "")
            .Replace("/*LABEL-HIDE*/\n", labels ? "    const label = labels.find((one) => one.screen === name);\n    if (label) label.on = false;\n" : "")
            .Replace("/*LABEL-SHOWN*/", labels ? "labels.some((one) => one.screen === name && one.on) || " : ""));
        for (int i = 0; i < screens.Count; i++)
            if (screens[i].Kind == Hud && !screens[i].ByRule) code.Append($"open({Quote(screens[i].Name)}, 0);\n");
        if (pages)
        {
            code.Append("\nif (has(\"game.pauseMenu.addPage\")) {\n");
            for (int i = 0; i < screens.Count; i++)
                if (screens[i] is { Kind: Page } page)
                    code.Append($"  createPausePage({{ id: {Quote(PageId(page.Name))}, label: {Quote(TabOf(page))} }}, {{ after: {Quote(Tabs.Any(tab => tab.Tab == page.After) ? page.After : "items")} }}).mount(<Screen{i + 1} />);\n");
            code.Append("} else log.warn(\"This Longshot has no pages of a mod's own in the + menu, so those of this mod are not there.\");\n");
        }
        return code.ToString().ReplaceLineEndings("\n");
    }

    /// <summary>What Longshot knows a page by: small letters, digits and hyphens, and what tells two such names apart.</summary>
    static string PageId(string name) => $"screen-{Regex.Replace(name.ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-')[..Math.Min(24, Regex.Replace(name.ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-').Length)]}-{Blocks.Hash(name)[..4].ToLowerInvariant()}";

    const string About = """
        // In a script: import { screens } from "./screens.generated.tsx"; then screens.show("Name") and screens.pressed.on((e) => { ... });

        """;

    const string Pictured = """
        /** A picture that fills what it is in. */
        function Picture({ src, tint, opacity = 1 }: { src: string; tint?: string; opacity?: number }): UiElement {
          return <Image src={src} fit="fill" tint={tint} style={{ position: "absolute", inset: 0, size: { width: "100%", height: "100%" }, opacity }} />;
        }


        """;

    /// <summary>One of the turns of a picture, which has all of them: a box that cuts off the others. (A canvas could show it too, but is not as clear as what it is in.)</summary>
    const string TurnedCode = """
        type Turns = {
          /** A picture of all its turns: how large each is, and how many are beside and below each other. */
          src: string; side: number; across: number; down: number;
          /** Which is there, moment by moment, and how far its middle is from where the node's is then. */
          turns: number[]; places?: [number, number][]; tint?: `#${string}`; style: StyleRef;
        };

        /** A picture that is turned: Longshot turns none of a mod's own. */
        function Turned({ src, side, across, down, turns, places, tint, style, now = 0 }: Turns & { now?: number }): UiElement {
          const turn = turns[now], [x, y] = places?.[now] ?? [0, 0];
          return (
            <Box style={style}>
              <Box style={{ position: "absolute", inset: 0, overflow: "hidden", translate: { x, y } }}>
                <Image src={src} fit="fill" tint={tint} style={{ position: "absolute", inset: { left: 0, top: 0 }, size: { width: side * across, height: side * down },
                  translate: { x: -(turn % across) * side, y: -Math.floor(turn / across) * side } }} />
              </Box>
            </Box>
          );
        }


        """;

    const string TurningCode = """
        /** One that turns as it comes. */
        function Turning({ seconds, delay = 0, ...picture }: Turns & { seconds: number; delay?: number }): UiElement {
          const [now, go] = useState(0), last = picture.turns.length - 1;
          useEffect(() => {
            const since = time.now() + delay * 1000;
            // (twice for each moment, so that none is missed; it is over when the picture is where it ends)
            const clock = time.every(seconds / (last + 1) / 2, () => {
              const at = Math.min(last, Math.max(0, Math.floor(((time.now() - since) / 1000 / seconds) * (last + 1))));
              go(at);
              if (at === last) clock.off();
            });
            return () => clock.off();
          }, []);
          return <Turned {...picture} now={now} />;
        }


        """;

    /// <summary>
    /// A picture in pieces. Longshot cuts each piece to whole pixels of the player's screen, and it rounds where a piece starts and
    /// how long it is each by itself, so pieces that only meet somewhere in a pixel leave a line between them or draw one twice. These
    /// are laid out on whole pixels: on a box so much larger that a pixel is several of Longshot's units there, drawn as much smaller.
    /// Each is a hair longer than its pixels, and all of them stand a hair on, so that no length and no place falls below a whole one.
    /// In a piece only parts of a hundred are known, and none below nothing: the picture is in the middle of a box so wide that it
    /// hangs over as far as it has to.
    /// </summary>
    const string FramesCode = """
        type FrameOf = { src: string; tint?: string; opacity?: number; size: number[]; cut?: number[]; keep: number[]; scale: number; room: number[]; zoom?: number; times?: number[]; hollow?: boolean };
        /** One of the pieces along a side: where it is and how long, in pixels, and what it shows of the picture. */
        type Piece = { middle: boolean; at: number; long: number; from: number; dots: number };

        /** A picture whose corners keep their size, with what is between them as long as there is room. `room` is how large it is before the game has said it. */
        function Frame({ src, tint, opacity = 1, size, cut = [0, 0, ...size], keep, scale, room, zoom = 1, times = [1, 1], hollow = false }: FrameOf): UiElement {
          const [is, resize] = useState(room);
          const pixel = useGame(() => screen()?.scale ?? 1) * zoom;
          const all = is.map((long) => Math.max(Math.round(long * pixel), 1));
          // (Longshot takes no length above 16384)
          const unit = Math.max(Math.min(Math.floor(16000 / Math.max(...all)), 16), 1), hair = Math.ceil(unit / 8);
          const along = (axis: 0 | 1): Piece[] => {
            const whole = all[axis], from = cut[axis], till = from + cut[axis + 2], corner = (at: number): number => Math.round(keep[at] * scale * pixel);
            // (where there is no room for both corners, the last shows what is left of it)
            const first = Math.min(corner(axis), whole), last = Math.min(corner(axis + 2), whole - first), between = whole - first - last;
            const starts = first > 0 ? keep[axis] * first / corner(axis) : 0, ends = last > 0 ? keep[axis + 2] * last / corner(axis + 2) : 0;
            const edge = (at: number): number => first + Math.round(between * at / times[axis]);
            return [
              { middle: false, at: 0, long: first, from, dots: starts },
              ...Array.from({ length: times[axis] }, (_, at) => ({ middle: true, at: edge(at), long: edge(at + 1) - edge(at), from: from + keep[axis], dots: Math.max(till - from - keep[axis] - keep[axis + 2], 1) })),
              { middle: false, at: whole - last, long: last, from: till - ends, dots: ends },
            ].filter((piece) => piece.long > 0);
          };
          const part = (n: number): `${number}%` => `${Math.round(n * 1e7) / 1e5}%`;
          // (a box is at most ten times what it is in, so a larger one is in others)
          const steps = (n: number): number[] => n > 10 ? [10, ...steps(n / 10)] : [n];
          // How many times as long as its piece the box is that the picture is in, and where it is there: a little over the piece's edge at each end of it.
          const placed = (piece: Piece, whole: number): { box: number[]; at: number; long: number } => {
            const one = piece.dots / (piece.long * unit), dots = piece.dots + hair * one, over = Math.max(piece.from, whole - piece.from - dots) + 3 * one, box = dots + 2 * over;
            return { box: steps(box / dots), at: (over - piece.from - 2 * one) / box, long: (whole + 4 * one) / box };
          };
          const centre = { justifyContent: "center", alignItems: "center" } as const;
          const down = along(1), pieces: UiElement[] = [];
          for (const x of along(0)) for (const y of down) {
            if (hollow && x.middle && y.middle) continue;
            const w = placed(x, size[0]), h = placed(y, size[1]), deep = Math.max(w.box.length, h.box.length);
            let inner: UiElement = <Image src={src} fit="fill" tint={tint} style={{ position: "absolute", opacity, inset: { left: part(w.at), top: part(h.at) }, size: { width: part(w.long), height: part(h.long) } }} />;
            for (let i = deep - 1; i >= 0; i--) inner = <Box style={{ flexShrink: 0, ...centre, size: { width: part(w.box[i] ?? 1), height: part(h.box[i] ?? 1) } }}>{inner}</Box>;
            pieces.push(<Box key={`${x.at} ${y.at}`} style={{ position: "absolute", overflow: "hidden", ...centre, inset: { left: x.at * unit, top: y.at * unit }, size: { width: x.long * unit + hair, height: y.long * unit + hair } }}>{inner}</Box>);
          }
          // (it grows to the left and up from the last corner, as what is beyond the other sides would make a list longer; and it is made smaller about its middle)
          const back = (axis: 0 | 1): number => (all[axis] / pixel + all[axis] * unit) / 2 - is[axis] + hair + 0.08 / pixel;
          return <Box style={{ position: "absolute", inset: 0 }} onLayout={(now) => { if (now.width > 0 && now.height > 0) resize([now.width, now.height]); }}>
            <Box style={{ position: "absolute", inset: { right: hair - 0.1, bottom: hair - 0.1 }, size: { width: all[0] * unit, height: all[1] * unit }, scale: 1 / (unit * pixel), translate: { x: back(0), y: back(1) } }}>{pieces}</Box>
          </Box>;
        }


        """;

    const string OpenWindow = "mount(screen.draw(), { surface: \"window\", open: true, focus: true, ...time })", OpenOver = "mount(screen.draw(), { surface: \"world\", ...time })";
    const string OpenHud = "mount(screen.draw(), { surface: \"hud\", stack: false, hideWithGame: screen.withGame, ...time })";

    const string NoShowing = """
        const up = new Map<string, Mounted>();
        function open(name: string, _seconds: number): void { log.warn(`No screen called "${name}" can be shown.`); }

        """;

    const string Showing = """

        /** The ones on the screen. */
        const up = new Map<string, Mounted>();

        function open(name: string, seconds: number): void {
          const screen = all[name];
          if (!screen) { log.warn(`No screen called "${name}" can be shown.`); return; }
          up.get(name)?.unmount();
          const time = seconds > 0 ? { for: seconds } : {};
          try {
            up.set(name, /*OPEN*/);
          } catch (error) {
            up.delete(name);
            log.warn(`The screen "${name}" cannot be shown: ${error}`);
          }
        }

        """;

    const string Labels = """

        // Labels: one for each actor in reach, as an actor is not there for long.
        type Label = { screen: string; file: string; within: number; on: boolean; until?: number | null; there: () => boolean; draw: (who: Who, actor: Its) => UiElement };
        const labels: Label[] = [
        /*LABELS*/
        ];
        const over = new Map<string, { root: Mounted; actor: Its }>();
        const MOST = 64;

        update.on((frame) => {
          const at = player.state()?.position;
          const now = new Set<string>();
          for (const label of labels) {
            if (label.on && label.until) {
              label.until -= frame?.dt ?? 0;
              if (label.until <= 0) { label.on = false; label.until = null; }
            }
            if (!label.on || !at || label.file === "" || !label.there()) continue;
            for (const a of list({ file: label.file, near: { position: at, within: label.within }, nearest: true, limit: 16 })) {
              if (a.life !== null && a.life <= 0) continue;
              const key = `${label.screen}|${a.key}`, actor = { file: a.file, health: a.life ?? 0, maxHealth: a.maxLife ?? 0 }, was = over.get(key);
              if (!was && over.size >= MOST) continue;
              now.add(key);
              try {
                if (!was) over.set(key, { root: mount(label.draw(a.actor, actor), { surface: "world" }), actor });
                else if (was.actor.health !== actor.health || was.actor.maxHealth !== actor.maxHealth) {
                  was.root.update(label.draw(a.actor, actor));
                  was.actor = actor;
                }
              } catch (error) { log.warn(`The label "${label.screen}" cannot be shown: ${error}`); label.on = false; }
            }
          }
          for (const [key, one] of over) if (!now.has(key)) { one.root.unmount(); over.delete(key); }
        });

        """;

    /// <summary>The picture of what was taken or given. One of the mod's own items is known by its name in the game: a word, the mod's, and its own.</summary>
    const string TakenPicture = """
        const faces: Record<string, { icon?: string; from?: string }> = { /*FACES*/ };

        /** The icon of an item, the game's or this mod's own. */
        function TakenPicture({ what, style }: { what: string; style: StyleRef }): UiElement {
          const face = faces[/_M[0-9a-f]{8}_(\w+)$/.exec(what)?.[1] ?? ""];
          return face?.icon ? <Image src={face.icon} fit="contain" style={style} /> : <Icon item={face?.from ?? what} style={style} />;
        }


        """;

    /// <summary>The same where something is given: gear can have its icon under another name than the one it is given by, and a song has none.</summary>
    const string GivenPicture = """
        const faces: Record<string, { icon?: string; from?: string }> = { /*FACES*/ };

        const icons = new Map<string, string | null>();
        /** What the game has an item's icon under, once it has answered: null until then, and for what has none, such as a song. */
        function iconOf(item: string): string | null {
          if (!icons.has(item)) {
            icons.set(item, null);
            texts.item(item).then((found) => { icons.set(item, found ? found.icon : item); }, () => { icons.set(item, item); });
          }
          return icons.get(item) ?? null;
        }

        /** The icon of an item, the game's or this mod's own. */
        function TakenPicture({ what, style }: { what: string; style: StyleRef }): UiElement | null {
          const face = faces[/_M[0-9a-f]{8}_(\w+)$/.exec(what)?.[1] ?? ""];
          const icon = useGame(() => iconOf(face?.from ?? what));
          return face?.icon ? <Image src={face.icon} fit="contain" style={style} /> : icon ? <Icon item={icon} style={style} /> : null;
        }


        """;

    const string Hiding = """

        // What the screens take the place of: each hides these parts of the game's own HUD while it is there.
        const inPlaceOf: { parts: string[]; there: () => boolean }[] = [
        /*HIDING*/
        ];

        update.on(() => {
          const hidden = new Set<string>();
          for (const one of inPlaceOf) if (one.there()) for (const part of one.parts) hidden.add(part);
          holdHud(hidden, doing());
        });

        """;

    /// <summary>What shows what was taken and what was given: one line of them for both, so that no two are over Link at a time.</summary>
    static string ThingsCode(IReadOnlyList<OwnScreen> taking, IReadOnlyList<OwnScreen> giving)
    {
        static string Lists(string words, string first, string list, string waiting, string type, IReadOnlyList<OwnScreen> screens) =>
            $"\n// {words} Link: shown one after another, as soon as he is in play again.\nlet {first} }};\nconst {list} = [\n"
            + string.Concat(screens.Select(screen => $"  {{ screen: {Quote(screen.Name)}, stays: {Number(Math.Clamp(screen.Stays, 0.1, OwnScreens.LongestStay))}, there: () => {(screen.ThereWhile.Count < GameDoing.All.Count ? GameDoing.Test(screen.ThereWhile) : "true")} }},\n"))
            + $"];\nconst {waiting}: {type}[] = [];\n";

        const string Take = "took = waiting.shift() ?? took;", Give = "gave = gifts.shift() ?? gave;";
        string take = "waiting.length === 0 ? [] : takings.filter((one) => one.there());", give = "gifts.length === 0 ? [] : givings.filter((one) => one.there());";
        return (taking.Count > 0 ? Lists("What was taken from", "took: Took = { what: \"Obj_Rupee_Green\", taken: 0, left: 0, total: 0", "takings", "waiting", "Took", taking) : "")
            + (giving.Count > 0 ? Lists("What was given to", "gave: Gave = { what: \"Obj_Rupee_Green\", given: 0, has: 0, total: 0", "givings", "gifts", "Gave", giving) : "")
            + Things.Replace("/*NEXT*/\n", taking.Count > 0 && giving.Count > 0
                ? $"  let now = {take}\n  if (now.length > 0) {Take}\n  else {{\n    now = {give}\n    if (now.length === 0) return;\n    {Give}\n  }}\n"
                : $"  const now = {(taking.Count > 0 ? take : give)}\n  if (now.length === 0) return;\n  {(taking.Count > 0 ? Take : Give)}\n");
    }

    const string Things = """
        let until = 0;

        update.on((frame) => {
          if (until > 0) { until -= frame?.dt ?? 0; return; }
        /*NEXT*/
          for (const one of now) open(one.screen, one.stays);
          // (the next one waits until this one has gone)
          until = Math.max(...now.map((one) => one.stays)) + 0.3;
        });

        """;

    const string Took = """
          /** Shows what was taken from Link: its name in the game, how many, and how many he has left. The same thing taken again before it is shown is added to it. */
          took(what: string, taken: number, left: number): void {
            if (!(taken > 0)) return;
            const same = waiting.find((one) => one.what === what);
            if (same) { same.taken += taken; same.left = left; }
            else if (waiting.length < 16) waiting.push({ what, taken, left, total: mostOf(what) });
          },

        """;

    const string NoTook = """
          /** Shows what was taken from Link, on a screen that opens when a rule takes something. This mod has none. */
          took(_what: string, _taken: number, _left: number): void {},

        """;

    const string Gave = """
          /** Shows what was given to Link: its name in the game, how many, and how many he has now. The same thing given again before it is shown is added to it. */
          gave(what: string, given: number, has: number): void {
            if (!(given > 0)) return;
            const same = gifts.find((one) => one.what === what);
            if (same) { same.given += given; same.has = has; }
            else if (gifts.length < 16) gifts.push({ what, given, has, total: mostOf(what) });
          },

        """;

    const string NoGave = """
          /** Shows what was given to Link, on a screen that opens when a rule gives something. This mod has none. */
          gave(_what: string, _given: number, _has: number): void {},

        """;

    const string Outside = """

        /** What is told of a button that the player pressed. */
        export type ScreenPress = { screen: string; button: string };
        const listening: Array<(e: ScreenPress) => void> = [];

        export const screens = {
          /** Shows a screen, for some seconds or until it is hidden. One that is there already comes again. */
          show(name: string, seconds = 0): void {
        /*LABEL-SHOW*/
            open(name, seconds);
          },
          /** Hides a screen. */
          hide(name: string): void {
        /*LABEL-HIDE*/
            up.get(name)?.unmount();
            up.delete(name);
          },
        /*TOOK*/
          /** Whether a screen is there now. */
          isShown(name: string): boolean { return /*LABEL-SHOWN*/up.get(name)?.isMounted === true; },
          /** Calls fn each time the player presses a button of a screen. */
          pressed: { on(fn: (e: ScreenPress) => void): void { listening.push(fn); } },
        };

        /** The player closed a window. */
        function closed(name: string): void {
          up.get(name)?.unmount();
          up.delete(name);
        }

        /** The player pressed a button. The screen goes first, so that what hears of it can show another. */
        function press(screen: string, button: string, closes: boolean): void {
          if (closes) closed(screen);
          for (const fn of listening) {
            try { fn({ screen, button }); }
            catch (error) { log.error(`The button "${button}" of the screen "${screen}": ${error}`); }
          }
        }

        """;
}
