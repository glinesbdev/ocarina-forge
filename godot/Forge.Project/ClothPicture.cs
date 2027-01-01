using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>
/// Cloth in a colour of the author's, as a picture in place of the game's: a weave made of numbers alone, so there is nothing of the
/// game in it, and the same bytes each time.
/// </summary>
public static class ClothPicture
{
    /// <summary>How wide and high it is, as the game's picture of Link's clothes is.</summary>
    public const int Side = 512;

    /// <summary>What the game's pictures of cloth have for alpha: those of Link's own clothes, and those of the two tunics.</summary>
    public const byte OfLink = 224, OfTunic = 255;

    /// <summary>How much lighter and darker than its mean the weave is at most.</summary>
    const double Deep = 0.16;

    /// <summary>How many pixels a thread is wide, and how many knots the soft patches have along a side.</summary>
    const int Thread = 8, Knots = 16;

    static readonly Lazy<double[]> Weave = new(Woven);

    /// <summary>Whether a picture of a model is one of cloth that a colour can be given to: the game calls the cloth of Link's clothes <c>Angin</c>.</summary>
    public static bool Is(string texture) => ActorLooks.Kind(texture) == "colour" && texture.Contains("Angin_", StringComparison.Ordinal)
        // (the clasps and hems on it)
        && !texture.Contains("_Acs_", StringComparison.Ordinal);

    /// <summary>Whether it is the cloth of the shorts that young Link has under his tunic, which is a darker one.</summary>
    public static bool IsShorts(string texture) => Is(texture) && texture.Contains("_Dark_", StringComparison.Ordinal);

    /// <summary>A colour as a file has it, <c>#6b3fa0</c>, or null for what is none.</summary>
    public static (byte R, byte G, byte B)? Parse(string? text) => text is { Length: 7 } && text[0] == '#'
        && int.TryParse(text.AsSpan(1), System.Globalization.NumberStyles.AllowHexSpecifier, System.Globalization.CultureInfo.InvariantCulture, out int value)
            ? ((byte)(value >> 16), (byte)(value >> 8), (byte)value) : null;

    public static string Text(byte r, byte g, byte b) => $"#{r:x2}{g:x2}{b:x2}";

    /// <summary>The picture of a colour, as RGBA.</summary>
    /// <remarks>The game's pictures are sRGB, as a colour the author picks is, so its numbers go in as they are, and the mean of the weave is 1.</remarks>
    public static byte[] Rgba((byte R, byte G, byte B) colour, byte alpha)
    {
        var (weave, rgba) = (Weave.Value, new byte[Side * Side * 4]);
        // (a bright colour has no room above it: with less of a weave its mean stays what was asked for)
        double most = Math.Max(colour.R, Math.Max(colour.G, colour.B)), depth = most == 0 ? 0 : Math.Min(Deep, 255 / most - 1);
        for (int at = 0; at < weave.Length; at++)
        {
            double light = 1 + depth * weave[at];
            rgba[at * 4] = Lit(colour.R * light);
            rgba[at * 4 + 1] = Lit(colour.G * light);
            rgba[at * 4 + 2] = Lit(colour.B * light);
            rgba[at * 4 + 3] = alpha;
        }
        return rgba;

        static byte Lit(double value) => (byte)Math.Clamp((int)Math.Floor(value + 0.5), 0, 255);
    }

    public static byte[] Png((byte R, byte G, byte B) colour, byte alpha) => PngImage.Encode(Rgba(colour, alpha), Side, Side);

    /// <summary>
    /// Threads over and under each other with a soft unevenness, from -1 to 1 with a mean of 0. It goes on over its edges, as the game
    /// lays the cloth of Link's clothes side by side. Only sums and products, which are the same on every computer.
    /// </summary>
    static double[] Woven()
    {
        var weave = new double[Side * Side];
        for (int y = 0; y < Side; y++)
            for (int x = 0; x < Side; x++)
            {
                // (each thread is round, and two cross where one goes over the other)
                double across = Round(x), along = Round(y);
                double thread = (x / Thread + y / Thread) % 2 == 0 ? across : along;
                weave[y * Side + x] = thread + 0.8 * Patch(x, y);
            }
        double mean = weave.Sum() / weave.Length, most = weave.Max(value => Math.Abs(value - mean));
        for (int at = 0; at < weave.Length; at++) weave[at] = (weave[at] - mean) / most;
        return weave;

        static double Round(int at)
        {
            double from = (at % Thread + 0.5) / Thread * 2 - 1;
            return 0.5 - from * from;
        }

        static double Patch(int x, int y)
        {
            const int step = Side / Knots;
            int column = x / step, row = y / step;
            double right = (x % step + 0.5) / step, down = (y % step + 0.5) / step;
            double Between(int at) => Knot(column, at) * (1 - right) + Knot(column + 1, at) * right;
            return Between(row) * (1 - down) + Between(row + 1) * down;
        }

        static double Knot(int column, int row)
        {
            uint value = (uint)((column % Knots) * 73856093) ^ (uint)((row % Knots) * 19349663);
            value = (value ^ (value >> 13)) * 1274126177;
            return ((value ^ (value >> 16)) & 0xFFFF) / 65535.0 - 0.5;
        }
    }

    /// <summary>One of the game's pictures of a model, from the dump. Null where it is not there or cannot be read.</summary>
    public static GameIcon? Game(DumpFolder dump, string texture)
    {
        try
        {
            string file = $"Tex/{texture}.bntx.zs";
            if (!dump.Exists(file)) file = file[..^3];
            return dump.Exists(file) ? GameIconReader.Item(dump.Read(file), texture) : null;
        }
        catch (Exception e) when (e is ImportException or IOException or InvalidDataException or ArgumentException) { return null; }
    }

    static readonly Dictionary<(string Dump, string Texture), (byte R, byte G, byte B)?> Means = [];

    /// <summary>The mean of one of the game's pictures, which is what is shown until the author chooses a colour. Null where it cannot be read. Kept for the session.</summary>
    public static (byte R, byte G, byte B)? Mean(DumpFolder dump, string texture)
    {
        lock (Means)
            if (Means.TryGetValue((dump.Root, texture), out var known)) return known;
        (byte, byte, byte)? mean = null;
        if (Game(dump, texture) is { } picture)
        {
            long r = 0, g = 0, b = 0, count = picture.Rgba.Length / 4;
            for (int at = 0; at < picture.Rgba.Length; at += 4) (r, g, b) = (r + picture.Rgba[at], g + picture.Rgba[at + 1], b + picture.Rgba[at + 2]);
            mean = ((byte)(r / count), (byte)(g / count), (byte)(b / count));
        }
        lock (Means) Means[(dump.Root, texture)] = mean;
        return mean;
    }

    /// <summary>The colours of a file: a texture's name and <c>#6b3fa0</c>. What is no colour is left out and said.</summary>
    internal static Dictionary<string, string> Read(System.Text.Json.Nodes.JsonNode? node, string shown, ICollection<string>? warnings)
    {
        var colours = new Dictionary<string, string>(StringComparer.Ordinal);
        if (node is not System.Text.Json.Nodes.JsonObject map)
        {
            if (node is not null) warnings?.Add($"{shown}: \"colours\" is no list of pictures and their colours, so it is left out.");
            return colours;
        }
        foreach (var (texture, value) in map)
            if (value is System.Text.Json.Nodes.JsonValue one && one.TryGetValue<string>(out string? text) && Parse(text) is { } colour) colours[texture] = Text(colour.R, colour.G, colour.B);
            else warnings?.Add($"{shown}: the colour of {texture} is none such as #6b3fa0, so it is left out.");
        return colours;
    }

    internal static System.Text.Json.Nodes.JsonObject? Node(IReadOnlyDictionary<string, string> colours) => Texts(colours);

    /// <summary>A list of textures and what is for each, by their names, or null for none.</summary>
    internal static System.Text.Json.Nodes.JsonObject? Texts(IReadOnlyDictionary<string, string> texts)
    {
        if (texts.Count == 0) return null;
        var map = new System.Text.Json.Nodes.JsonObject();
        foreach (var (texture, text) in texts.OrderBy(pair => pair.Key, StringComparer.Ordinal)) map[texture] = text;
        return map;
    }
}
