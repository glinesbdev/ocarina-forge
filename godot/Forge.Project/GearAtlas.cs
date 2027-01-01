using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>A picture of a material: RGBA8, rows top first.</summary>
public sealed record GearPicture(byte[] Rgba, int Width, int Height);

/// <summary>What a material is painted with, as Godot has it: each picture is multiplied by its number.</summary>
/// <param name="Tint">The colour, 0 to 1, as it is shown.</param>
/// <param name="RoughOf">Which of its picture's four numbers the roughness is, from 0.</param>
public sealed record GearPaint(GearPicture? Colour, (double R, double G, double B) Tint, GearPicture? Rough, int RoughOf, double Roughness, GearPicture? Metal, int MetalOf, double Metallic);

/// <summary>A piece of a shape with one material, where it is in the scene. Its texture coordinates go from the picture's top left, and past 1 where it is repeated.</summary>
public sealed record GearSurface(IReadOnlyList<WriteVertex> Vertices, IReadOnlyList<int> Indices, GearPaint Paint);

/// <summary>
/// Makes one mesh with one material of a shape with several, as Link's things have in a mod: every material's picture is a part of one
/// picture. A material without a picture is a patch of its colour, and one that repeats its picture has it there as often as the shape shows it.
/// </summary>
public static class GearAtlas
{
    /// <summary>The side of the picture of several materials at most, and of one that has the whole picture to itself.</summary>
    public const int MostSide = 2048, MostAlone = 4096;

    /// <summary>The pixels of a patch of one colour, and those around each part, so that none is seen in another from afar.</summary>
    const int Patch = 8, Rim = 4;

    sealed class Tile(GearPaint paint, List<GearSurface> surfaces)
    {
        public readonly GearPaint Paint = paint;
        public readonly List<GearSurface> Surfaces = surfaces;
        public double U, V, Wide = 1, High = 1;
        public int X, Y, Width, Height;
    }

    /// <summary>The mesh, and its pictures as PNGs by the names of <see cref="GearShape"/>.</summary>
    /// <param name="said">Gets what came out less well than it is in the scene.</param>
    public static (MeshGeometry Mesh, Dictionary<string, byte[]> Pictures) Make(IReadOnlyList<GearSurface> surfaces, ICollection<string>? said = null)
    {
        var tiles = surfaces.GroupBy(surface => surface.Paint).Select(group => new Tile(group.Key, [.. group])).ToList();
        foreach (var tile in tiles) Measure(tile);
        int side = Place(tiles, said, out int high);
        var mesh = Merge(tiles, side, high);
        var pictures = new Dictionary<string, byte[]>(StringComparer.Ordinal)
        {
            [GearShape.Colour] = Draw(tiles, side, high, paint => paint.Colour, Coloured, paint => Coloured(paint)(255, 255, 255)),
            [GearShape.Rough] = Draw(tiles, side, high, paint => paint.Rough, paint => One(paint.RoughOf, paint.Roughness), paint => Grey(paint.Roughness)),
        };
        if (tiles.Any(tile => tile.Paint.Metallic > 0))
            pictures[GearShape.Metal] = Draw(tiles, side, high, paint => paint.Metallic > 0 ? paint.Metal : null, paint => One(paint.MetalOf, paint.Metallic), paint => Grey(paint.Metallic));
        return (mesh, pictures);
    }

    /// <summary>How much of its picture a material shows, and how large that is.</summary>
    static void Measure(Tile tile)
    {
        var drawn = new[] { tile.Paint.Colour, tile.Paint.Rough, tile.Paint.Metallic > 0 ? tile.Paint.Metal : null }.OfType<GearPicture>().ToList();
        if (drawn.Count == 0)
        {
            (tile.Width, tile.Height) = (Patch, Patch);
            return;
        }
        var uvs = tile.Surfaces.SelectMany(surface => surface.Indices.Select(index => surface.Vertices[index].Uv)).ToList();
        double left = uvs.Min(uv => uv.U), right = uvs.Max(uv => uv.U), top = uvs.Min(uv => uv.V), bottom = uvs.Max(uv => uv.V);
        // (most shapes stay within their picture, which is then taken as it is)
        const double near = 0.001;
        if (left < -near || right > 1 + near || top < -near || bottom > 1 + near)
            (tile.U, tile.V, tile.Wide, tile.High) = (left, top, Math.Max(right - left, 0.001), Math.Max(bottom - top, 0.001));
        tile.Width = Math.Clamp((int)Math.Ceiling(tile.Wide * drawn.Max(picture => picture.Width) - 0.001), 1, MostAlone);
        tile.Height = Math.Clamp((int)Math.Ceiling(tile.High * drawn.Max(picture => picture.Height) - 0.001), 1, MostAlone);
    }

    /// <summary>Finds each part's place in the picture. Returns the picture's width.</summary>
    static int Place(List<Tile> tiles, ICollection<string>? said, out int high)
    {
        if (tiles.Count == 1)
        {
            high = tiles[0].Height;
            return tiles[0].Width;
        }
        var order = tiles.OrderByDescending(tile => tile.Height).ThenByDescending(tile => tile.Width).ToList();
        var full = order.Select(tile => (tile.Width, tile.Height)).ToList();
        for (double scale = 1; ; scale *= 0.9)
        {
            for (int at = 0; at < order.Count; at++)
                if (order[at].Paint is not { Colour: null, Rough: null, Metal: null }) (order[at].Width, order[at].Height) = (Math.Max((int)(full[at].Width * scale), 1), Math.Max((int)(full[at].Height * scale), 1));
            for (int side = 32; side <= MostSide; side *= 2)
                if (Shelves(order, side) is var needs && needs <= side)
                {
                    if (scale < 0.75) said?.Add($"Its pictures together are more than {MostSide} x {MostSide}, so they are at {scale:P0} of their size: use smaller ones, or repeat them less.");
                    high = 32;
                    while (high < needs) high *= 2;
                    return side;
                }
        }
    }

    /// <summary>Puts them side by side in rows, the highest first. Returns how high that is.</summary>
    static int Shelves(List<Tile> order, int side)
    {
        int x = 0, y = 0, row = 0;
        foreach (var tile in order)
        {
            int width = tile.Width + Rim * 2, height = tile.Height + Rim * 2;
            if (width > side) return int.MaxValue;
            if (x + width > side) (x, y, row) = (0, y + row, 0);
            (tile.X, tile.Y) = (x + Rim, y + Rim);
            x += width;
            row = Math.Max(row, height);
        }
        return y + row;
    }

    static MeshGeometry Merge(List<Tile> tiles, int side, int high)
    {
        var (vertices, indices) = (new List<WriteVertex>(), new List<int>());
        foreach (var tile in tiles)
            foreach (var surface in tile.Surfaces)
            {
                bool plain = tile.Paint is { Colour: null, Rough: null } && (tile.Paint.Metal is null || tile.Paint.Metallic <= 0);
                // (only those that a triangle has: one left over in a file would count for the size)
                var kept = new Dictionary<int, int>();
                foreach (int index in surface.Indices)
                {
                    if (!kept.TryGetValue(index, out int at))
                    {
                        kept[index] = at = vertices.Count;
                        var vertex = surface.Vertices[index];
                        double u = plain ? 0.5 : (vertex.Uv.U - tile.U) / tile.Wide, v = plain ? 0.5 : (vertex.Uv.V - tile.V) / tile.High;
                        vertices.Add(vertex with { Uv = new Vec2((tile.X + Math.Clamp(u, 0, 1) * tile.Width) / side, (tile.Y + Math.Clamp(v, 0, 1) * tile.Height) / high) });
                    }
                    indices.Add(at);
                }
            }
        return new MeshGeometry(vertices, indices, new Vec3(vertices.Min(v => v.Position.X), vertices.Min(v => v.Position.Y), vertices.Min(v => v.Position.Z)),
            new Vec3(vertices.Max(v => v.Position.X), vertices.Max(v => v.Position.Y), vertices.Max(v => v.Position.Z)));
    }

    /// <summary>One of the pictures, with every material's part in its place. One that is the same all over is small.</summary>
    static byte[] Draw(List<Tile> tiles, int side, int high, Func<GearPaint, GearPicture?> of, Func<GearPaint, Func<byte, byte, byte, (byte R, byte G, byte B)>> through,
        Func<GearPaint, (byte R, byte G, byte B)> plain)
    {
        if (tiles.All(tile => of(tile.Paint) is null) && tiles.Select(tile => plain(tile.Paint)).Distinct().Count() == 1)
        {
            var (r, g, b) = plain(tiles[0].Paint);
            return PngImage.Encode([.. Enumerable.Repeat(new byte[] { r, g, b, 255 }, 16 * 16).SelectMany(pixel => pixel)], 16, 16);
        }
        byte[] all = new byte[side * high * 4];
        for (int at = 3; at < all.Length; at += 4) all[at] = 255;
        int rim = tiles.Count == 1 ? 0 : Rim;
        foreach (var tile in tiles)
        {
            var (picture, change, flat) = (of(tile.Paint), through(tile.Paint), plain(tile.Paint));
            Parallel.For(-rim, tile.Height + rim, row =>
            {
                for (int column = -rim; column < tile.Width + rim; column++)
                {
                    var (r, g, b) = flat;
                    if (picture is not null)
                    {
                        // (the rim has what is at the edge)
                        double u = tile.U + (Math.Clamp(column, 0, tile.Width - 1) + 0.5) / tile.Width * tile.Wide, v = tile.V + (Math.Clamp(row, 0, tile.Height - 1) + 0.5) / tile.Height * tile.High;
                        var (pr, pg, pb) = Sample(picture, u, v);
                        (r, g, b) = change(pr, pg, pb);
                    }
                    int to = ((tile.Y + row) * side + tile.X + column) * 4;
                    (all[to], all[to + 1], all[to + 2]) = (r, g, b);
                }
            });
        }
        return PngImage.Encode(all, side, high);
    }

    static (byte R, byte G, byte B) Sample(GearPicture picture, double u, double v)
    {
        double x = u * picture.Width - 0.5, y = v * picture.Height - 0.5;
        int left = (int)Math.Floor(x), top = (int)Math.Floor(y);
        double across = x - left, down = y - top;
        byte[] rgba = picture.Rgba;
        int a = At(left, top), b = At(left + 1, top), c = At(left, top + 1), d = At(left + 1, top + 1);
        return (Mixed(0), Mixed(1), Mixed(2));

        byte Mixed(int part) => (byte)Math.Round((rgba[a + part] * (1 - across) + rgba[b + part] * across) * (1 - down) + (rgba[c + part] * (1 - across) + rgba[d + part] * across) * down);
        int At(int column, int row) => (Wrapped(row, picture.Height) * picture.Width + Wrapped(column, picture.Width)) * 4;
        static int Wrapped(int at, int size) => (at % size + size) % size;
    }

    /// <summary>A picture's colour times the material's, which Godot multiplies as light.</summary>
    static Func<byte, byte, byte, (byte, byte, byte)> Coloured(GearPaint paint)
    {
        byte[] r = Table(paint.Tint.R), g = Table(paint.Tint.G), b = Table(paint.Tint.B);
        return (red, green, blue) => (r[red], g[green], b[blue]);

        static byte[] Table(double tint) => [.. Enumerable.Range(0, 256).Select(value => tint >= 1 ? (byte)value : (byte)Math.Round(Shown(Light(value / 255.0) * Light(Math.Max(tint, 0))) * 255))];
        static double Light(double shown) => shown <= 0.04045 ? shown / 12.92 : Math.Pow((shown + 0.055) / 1.055, 2.4);
        static double Shown(double light) => light <= 0.0031308 ? light * 12.92 : 1.055 * Math.Pow(light, 1 / 2.4) - 0.055;
    }

    static Func<byte, byte, byte, (byte, byte, byte)> One(int part, double times) => (r, g, b) => Grey((part switch { 0 => r, 1 => g, 2 => b, _ => 255 }) / 255.0 * times);

    static (byte, byte, byte) Grey(double value) => (byte)Math.Round(Math.Clamp(value, 0, 1) * 255) is var grey ? (grey, grey, grey) : default;
}

/// <summary>The picture of a sword or a shield for Link's bag, made of one Godot drew of it, with the shadow the game has under each.</summary>
public static class GearIcon
{
    /// <summary>The files, in the item's folder: Forge's, so a picture of the author's own is never written over.</summary>
    public const string File = "drawn.png";

    /// <summary>How much larger it is drawn than it is kept: the edges come out soft that way.</summary>
    public const int Times = 4;

    /// <summary>How far a sword leans to the right in the game's pictures, in degrees. A shield stands.</summary>
    public const double Slant = 20;

    /// <summary>The side of the game's own: the swords' are twice as large as all others.</summary>
    public static int Side(GearKind kind) => kind == GearKind.Sword ? 683 : 341;

    /// <summary>The picture and its shadow as PNGs, or null for one that shows nothing.</summary>
    /// <param name="rgba">What Godot drew, <see cref="Times"/> as large.</param>
    public static (byte[] Icon, byte[] Shadow)? Made(byte[] rgba, int drawn, int side)
    {
        if (!Enumerable.Range(0, rgba.Length / 4).Any(at => rgba[at * 4 + 3] > 0)) return null;
        byte[] icon = PngImage.Shrunk(rgba, drawn, drawn, side, side);
        // The game's shadows are black, of the same outline with a soft edge, and smaller files.
        int small = side * 3 / 5;
        byte[] shadow = PngImage.Shrunk(icon, side, side, small, small);
        var dark = new double[small * small];
        for (int at = 0; at < dark.Length; at++) dark[at] = shadow[at * 4 + 3];
        int reach = Math.Max(small / 70, 1);
        for (int pass = 0; pass < 2; pass++) dark = Soft(Soft(dark, small, reach, 1), small, reach, small);
        for (int at = 0; at < dark.Length; at++)
            (shadow[at * 4], shadow[at * 4 + 1], shadow[at * 4 + 2], shadow[at * 4 + 3]) = (0, 0, 0, (byte)Math.Round(dark[at]));
        return (PngImage.Encode(icon, side, side), PngImage.Encode(shadow, small, small));
    }

    /// <summary>Each the mean of those beside it, in the direction <paramref name="step"/> goes.</summary>
    static double[] Soft(double[] from, int side, int reach, int step)
    {
        var to = new double[from.Length];
        for (int row = 0; row < side; row++)
            for (int column = 0; column < side; column++)
            {
                int at = row * side + column, along = step == 1 ? column : row;
                double sum = 0;
                for (int by = -reach; by <= reach; by++)
                    if (along + by >= 0 && along + by < side) sum += from[at + by * step];
                to[at] = sum / (reach * 2 + 1);
            }
        return to;
    }

    /// <summary>Keeps them in the item's folder. Returns what its file says for the icon.</summary>
    public static string Keep(string projectDir, string id, (byte[] Icon, byte[] Shadow) made)
    {
        foreach (var (name, png) in new[] { (File, made.Icon), (OwnItemExport.ShadowOf(File), made.Shadow) })
        {
            string file = OwnItems.Disk(projectDir, id, name);
            RunJournal.Writing(file);
            System.IO.File.WriteAllBytes(file, png);
        }
        return File;
    }
}

/// <summary>The files that a mesh file of the author's needs beside it.</summary>
public static class MeshFiles
{
    /// <summary>Their paths from the file's folder: the buffers and pictures of a <c>.gltf</c>, the materials of an <c>.obj</c> and their pictures.</summary>
    /// <exception cref="InvalidOperationException">One of them is not there, or not beside it.</exception>
    public static List<string> Beside(string file)
    {
        string folder = Path.GetDirectoryName(file)!;
        List<string> named;
        try
        {
            named = Path.GetExtension(file).ToLowerInvariant() switch { ".gltf" => OfGltf(file), ".obj" => OfObj(file), _ => [] };
        }
        catch (Exception ex) when (ex is System.Text.Json.JsonException or InvalidOperationException) { throw new InvalidOperationException($"{Path.GetFileName(file)} cannot be read: {ex.Message.TrimEnd('.')}."); }
        foreach (string name in named)
        {
            if (Path.IsPathRooted(name) || name.Split('/', '\\').Contains("..") || name.Contains(':'))
                throw new InvalidOperationException($"{Path.GetFileName(file)} names {name}, which is not in its folder: save it as .glb, which has everything in one file.");
            if (!File.Exists(Path.Combine(folder, name))) throw new InvalidOperationException($"{Path.GetFileName(file)} needs {name}, which is not beside it.");
        }
        return [.. named.Distinct(StringComparer.OrdinalIgnoreCase)];
    }

    static List<string> OfGltf(string file) => System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(file)) is not System.Text.Json.Nodes.JsonObject root ? []
        : [.. new[] { "buffers", "images" }.SelectMany(list => (root[list] as System.Text.Json.Nodes.JsonArray)?.Select(item => item?["uri"]?.GetValue<string>()) ?? [])
            .OfType<string>().Where(uri => !uri.StartsWith("data:", StringComparison.OrdinalIgnoreCase)).Select(Uri.UnescapeDataString)];

    static List<string> OfObj(string file)
    {
        var named = Named(file, "mtllib").ToList();
        foreach (string library in named.ToList())
            if (Path.Combine(Path.GetDirectoryName(file)!, library) is var at && File.Exists(at))
                named.AddRange(Named(at, "map_Kd", "map_Ks", "map_Ke", "map_Bump", "map_bump", "bump", "norm").Where(picture => File.Exists(Path.Combine(Path.GetDirectoryName(file)!, picture))));
        // (an OBJ without its materials is a shape all the same)
        named.RemoveAll(name => !File.Exists(Path.Combine(Path.GetDirectoryName(file)!, name)));
        return named;
    }

    static IEnumerable<string> Named(string file, params string[] words) => File.ReadLines(file).Select(line => line.Trim())
        .Where(line => words.Any(word => line.StartsWith(word + " ", StringComparison.Ordinal))).Select(line => line[(line.IndexOf(' ') + 1)..].Trim())
        // (options such as "-bm 0.3" stand before the name)
        .Select(rest => rest.StartsWith('-') ? rest[(rest.LastIndexOf(' ') + 1)..] : rest);
}
