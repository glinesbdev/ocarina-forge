namespace OcarinaForge.Import;

/// <summary>One kind of leaf clump on a map: its meshes and where they stand.</summary>
public sealed class FoliageSpecies
{
    /// <summary>How wide a square of clumps drawn together is, so that those out of view can be left out.</summary>
    public const double CellSize = 128;

    public string Name { get; init; } = "";
    /// <summary>The leaves, then the twigs they grow on.</summary>
    public List<ImportedPart> Parts { get; init; } = new();
    public List<FoliageInstance> Instances { get; init; } = new();

    public IEnumerable<((int X, int Z) Cell, List<FoliageInstance> Instances)> Cells() => Instances
        .GroupBy(one => (X: (int)Math.Floor(one.Position.X / CellSize), Z: (int)Math.Floor(one.Position.Z / CellSize)))
        .OrderBy(group => group.Key).Select(group => (group.Key, group.ToList()));
}

public sealed class ImportedFoliage
{
    public List<FoliageSpecies> Species { get; init; } = new();
    public Dictionary<string, CompressedTexture> Textures { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Romfs paths of every file read.</summary>
    public List<string> Sources { get; } = new();
}

/// <summary>
/// The leaves of a map's trees, bushes and hanging branches. Models have only trunks and branches: the game grows the
/// leaves from <c>Foliage/</c>. A map's <c>LowTree</c> file places branches, a branch's shoot tree carries leaf clumps,
/// and a clump's shoot tree carries leaves, each a card painted with one layer of <c>Foliage_ShootLeaf_Alb</c>.
/// </summary>
public static class FoliageLeaves
{
    const string Textures = "Tex/Foliage_ShootLeaf_Alb.bntx.zs";
    const string TextureList = "Foliage/ResTexArray/ShootLeaf.game__foliage__ResTexArray.bgyml";

    /// <summary>The placement file for a banc, or null for a path that is not a banc's.</summary>
    public static string? PlacementPath(string banc)
    {
        var parts = banc.Replace('\\', '/').Split('/');
        if (parts.Length < 3 || parts[0] != "Banc") return null;
        string stem = parts[^1].Split('.')[0];
        foreach (string suffix in new[] { "_Static", "_Dynamic" })
            if (stem.EndsWith(suffix, StringComparison.Ordinal)) stem = stem[..^suffix.Length];
        return $"Foliage/Placement/Scene/{parts[^2]}/{stem}.LowTree.flnt.zs";
    }

    /// <summary>Null when the map has no leaves. A kind that cannot be read is left out, with a note.</summary>
    public static ImportedFoliage? Load(DumpFolder dump, string banc, List<string> notes)
    {
        if (PlacementPath(banc) is not { } path || Existing(dump, path) is not { } placed) return null;
        var foliage = new ImportedFoliage();
        void Used(string source) { if (!foliage.Sources.Contains(source)) foliage.Sources.Add(source); }
        Used(placed);
        FoliagePlacementFile file;
        var layers = new List<CompressedTexture?>();
        var order = new Dictionary<string, int>(StringComparer.Ordinal);
        try
        {
            file = FoliagePlacementFile.Read(dump.Read(placed));
            if (Existing(dump, Textures) is { } images && dump.Exists(TextureList))
            {
                Used(images);
                Used(TextureList);
                layers = BntxReader.ReadLayers(dump.Read(images));
                if ((dump.ReadByml(TextureList) as Dictionary<string, object?>)?.GetValueOrDefault("TexList") is List<object?> list)
                    for (int i = 0; i < list.Count; i++) order.TryAdd(Stem(list[i] as string ?? ""), i);
            }
        }
        catch (ImportException exc)
        {
            notes.Add($"{placed}: {exc.Message}");
            return null;
        }

        // The name of the layer a parameter file names, once it is among the textures.
        string Layer(string name)
        {
            string stem = Stem(name);
            if (stem.Length == 0 || foliage.Textures.ContainsKey(stem)) return stem;
            if (!order.TryGetValue(stem, out int index) || index >= layers.Count || layers[index] is not { } image) return "";
            foliage.Textures[stem] = new CompressedTexture
            {
                Name = stem, Width = image.Width, Height = image.Height, FormatId = image.FormatId, Codec = image.Codec,
                Srgb = image.Srgb, BlockW = image.BlockW, BlockH = image.BlockH, BytesPerBlock = image.BytesPerBlock,
                Blocks = image.Blocks, MipCount = image.MipCount, Layer = index, Note = image.Note,
            };
            return stem;
        }

        (Dictionary<string, object?> Values, ShootTree Tree) Shoot(string name, string kind)
        {
            string source = GamePath(name);
            var values = FieldLoader.ReadParam(dump, source, notes, new HashSet<string>(), 0)
                ?? throw new ImportException($"{source} is not in this dump");
            Used(source);
            string stem = Stem(values.GetValueOrDefault("ResNodeTree") as string ?? "");
            string tree = Existing(dump, $"Foliage/NodeTree{kind}/{stem}.foliage.flnt.zs")
                ?? throw new ImportException($"{source}: no shoot tree {stem}");
            Used(tree);
            return (values, ShootTree.Read(dump.Read(tree)));
        }

        for (int i = 0; i < file.Species.Count; i++)
        {
            var instances = file.Instances.Where(one => one.Species == i).ToList();
            if (instances.Count == 0) continue;
            string name = Stem(file.Species[i]);
            try
            {
                var branch = Shoot(file.Species[i], "ShootBranch");
                string leafName = (branch.Values.GetValueOrDefault("ShootLeafList") as List<object?>)?.FirstOrDefault() as string
                    ?? throw new ImportException("no leaf clump is named");
                var leaf = Shoot(leafName, "ShootLeaf");
                var parts = Build(branch.Values, branch.Tree, leaf.Values, leaf.Tree,
                    Layer(leaf.Values.GetValueOrDefault("LeafTexName") as string ?? ""),
                    Layer(branch.Values.GetValueOrDefault("BoneTexName") as string ?? ""));
                foliage.Species.Add(new FoliageSpecies { Name = name, Parts = parts, Instances = instances });
            }
            catch (ImportException exc)
            {
                notes.Add($"leaves of {name}: {exc.Message}");
            }
        }
        return foliage.Species.Count == 0 ? null : foliage;
    }

    /// <summary>
    /// The meshes of a branch with its leaf clumps, in the clump's own space. Twigs are drawn for the branch only: a
    /// clump's own are a few centimetres long. <c>BoneBendScale</c>, wind, and the leaf tints are not applied.
    /// </summary>
    internal static List<ImportedPart> Build(Dictionary<string, object?> branch, ShootTree branchTree,
        Dictionary<string, object?> leaf, ShootTree leafTree, string leafTexture, string barkTexture)
    {
        double branchRoot = Number(branch, "RootSizeScale"), leafRoot = Number(leaf, "RootSizeScale");
        var twigs = Grow(branchTree, branchRoot * Number(branch, "BoneLengthScale"));
        var stalks = Grow(leafTree, leafRoot * Number(leaf, "BoneLengthScale"));
        double clump = branchRoot * Number(branch, "SizeScale");
        double blade = leafRoot * Number(leaf, "LeafSizeScale");
        double aspect = Number(leaf, "LeafAspect", 0.5);

        var cards = new Shape();
        foreach (var held in branchTree.Leaves)
        {
            var (x, y, z) = Frame(held.Direction, held.Normal);
            Vec3 Turn(Vec3 v) => Sum(Times(x, v.X), Sum(Times(y, v.Y), Times(z, v.Z)));
            var at = At(twigs, held);
            foreach (var one in leafTree.Leaves)
            {
                var (side, up, face) = Frame(one.Direction, one.Normal);
                double length = one.Size * blade * held.Size * clump;
                var foot = Sum(at, Times(Turn(At(stalks, one)), held.Size * clump));
                var tip = Sum(foot, Times(Turn(up), length));
                // The pictures are square with the leaf upright in them, so an aspect of a half is a square card.
                var half = Times(Turn(side), length * aspect);
                cards.Card(Sum(foot, Times(half, -1)), Sum(foot, half), Sum(tip, half), Sum(tip, Times(half, -1)), Turn(face));
            }
        }
        var wood = new Shape();
        double width = Number(branch, "BoneWidthScale", 0.03) * branchRoot / 2;
        for (int i = 0; i < twigs.Count; i++)
        {
            int depth = 0;
            for (int up = branchTree.Bones[i].Parent; up >= 0; up = branchTree.Bones[up].Parent) depth++;
            wood.Twig(twigs[i].Start, twigs[i].End, width / (1 + depth * 0.35), width / (1 + (depth + 1) * 0.35));
        }
        var parts = new List<ImportedPart>();
        if (cards.Indices.Count > 0) parts.Add(cards.Part("leaves", leafTexture, "mask"));
        if (wood.Indices.Count > 0) parts.Add(wood.Part("twigs", barkTexture, "opaque"));
        return parts;
    }

    static List<(Vec3 Start, Vec3 End)> Grow(ShootTree tree, double scale)
    {
        var grown = new List<(Vec3 Start, Vec3 End)>();
        foreach (var bone in tree.Bones)
        {
            var start = bone.Parent < 0 ? Times(bone.Start, scale) : grown[bone.Parent].End;
            grown.Add((start, Sum(start, Times(bone.Direction, bone.Length * scale))));
        }
        return grown;
    }

    static Vec3 At(List<(Vec3 Start, Vec3 End)> bones, ShootLeaf leaf)
    {
        var (start, end) = bones[leaf.Bone];
        return Sum(Times(start, 1 - leaf.Along), Times(end, leaf.Along));
    }

    /// <summary>Right-handed axes with Y along <paramref name="direction"/> and Z near <paramref name="normal"/>.</summary>
    static (Vec3 X, Vec3 Y, Vec3 Z) Frame(Vec3 direction, Vec3 normal)
    {
        var y = Unit(direction, new Vec3(0, 1, 0));
        var x = Cross(y, normal);
        if (Dot(x, x) < 1e-8) x = Cross(y, Math.Abs(y.Z) < 0.9 ? new Vec3(0, 0, 1) : new Vec3(1, 0, 0));
        x = Unit(x, new Vec3(1, 0, 0));
        return (x, y, Cross(x, y));
    }

    sealed class Shape
    {
        public List<Vec3> Positions { get; } = [];
        public List<Vec3> Normals { get; } = [];
        public List<Vec2> Uvs { get; } = [];
        public List<int> Indices { get; } = [];

        void Add(Vec3 position, Vec3 normal, double u, double v)
        {
            Positions.Add(position);
            Normals.Add(normal);
            Uvs.Add(new Vec2(u, v));
        }

        public void Card(Vec3 a, Vec3 b, Vec3 c, Vec3 d, Vec3 normal)
        {
            int first = Positions.Count;
            Add(a, normal, 0, 1);
            Add(b, normal, 1, 1);
            Add(c, normal, 1, 0);
            Add(d, normal, 0, 0);
            Indices.AddRange([first, first + 1, first + 2, first, first + 2, first + 3]);
        }

        /// <summary>A three-sided tube.</summary>
        public void Twig(Vec3 start, Vec3 end, double wide, double narrow)
        {
            var along = Sum(end, Times(start, -1));
            double length = Math.Sqrt(Dot(along, along));
            if (length < 1e-6) return;
            var (x, _, z) = Frame(along, new Vec3(0, 0, 1));
            int first = Positions.Count;
            for (int i = 0; i <= 3; i++)
            {
                double turn = i * Math.Tau / 3;
                var side = Sum(Times(x, Math.Sin(turn)), Times(z, Math.Cos(turn)));
                Add(Sum(start, Times(side, wide)), side, i / 3.0, length);
                Add(Sum(end, Times(side, narrow)), side, i / 3.0, 0);
            }
            for (int i = 0; i < 3; i++)
            {
                int at = first + i * 2;
                Indices.AddRange([at, at + 2, at + 3, at, at + 3, at + 1]);
            }
        }

        public ImportedPart Part(string name, string texture, string alpha) => new()
        {
            Name = name, Material = name, Texture = texture, Alpha = alpha, DoubleSided = alpha == "mask",
            Positions = Positions, Normals = Normals, Uvs = Uvs, Indices = Indices,
        };
    }

    static double Number(Dictionary<string, object?> values, string key, double missing = 1) => values.GetValueOrDefault(key) switch
    {
        float number => number,
        double number => number,
        int number => number,
        _ => missing,
    };

    static string Stem(string path) => path.Split('/')[^1].Split('.')[0];

    static string GamePath(string name)
    {
        string path = name.StartsWith("Work/", StringComparison.Ordinal) ? name[5..] : name;
        return path.EndsWith(".gyml", StringComparison.Ordinal) ? path[..^5] + ".bgyml" : path;
    }

    static string? Existing(DumpFolder dump, string path) => dump.Exists(path) ? path
        : dump.Exists(path[..^3]) ? path[..^3] : null;

    static Vec3 Sum(Vec3 a, Vec3 b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
    static Vec3 Times(Vec3 a, double by) => new(a.X * by, a.Y * by, a.Z * by);
    static double Dot(Vec3 a, Vec3 b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;
    static Vec3 Cross(Vec3 a, Vec3 b) => new(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);
    static Vec3 Unit(Vec3 a, Vec3 missing)
    {
        double length = Math.Sqrt(Dot(a, a));
        return length < 1e-6 ? missing : Times(a, 1 / length);
    }
}
