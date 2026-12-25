namespace OcarinaForge.Import;

/// <summary>What a material does with its pictures, as its compiled shader has it (docs/formats/materials-and-textures.md, "Model shaders").</summary>
public enum MixKind
{
    /// <summary>One picture, with dirt over it.</summary>
    Dirt,
    /// <summary>Two pictures, blended by their heights and a painted mask.</summary>
    Blend,
    /// <summary>The same, with dirt over it.</summary>
    BlendDirt,
    /// <summary>The same, with two more colours the mask leads the dirt towards.</summary>
    BlendDirtEdges,
    /// <summary>Two pictures, blended, darkened in patches. Used on the ground.</summary>
    BlendPatches,
    /// <summary>One picture times the vertex colour, where a mask picture says so.</summary>
    Painted,
    /// <summary>
    /// A picture laid over another where its alpha says so, on the second set of coordinates: the colours of fur and
    /// feathers over the strands they are made of. The strands' alpha is where the part is see-through.
    /// </summary>
    Covered,
    /// <summary>The same on an opaque part, where the first vertex colour's alpha says so: sand on a ledge, moss on a house.</summary>
    CoveredByPaint,
}

/// <summary>
/// The pictures and numbers of a material that is more than one tinted picture. Colours are linear. Its vertex colours
/// are <see cref="ImportedPart.MixColours"/>.
/// </summary>
public sealed record MaterialMix
{
    public required MixKind Kind { get; init; }
    /// <summary>The picture laid over the base one, such as moss. Empty when there is none.</summary>
    public string Over { get; init; } = "";
    /// <summary>The heights of the two pictures, in blue, or in alpha when it is a ground picture. Without one it counts as 0.5.</summary>
    public string BaseHeight { get; init; } = "";
    public string OverHeight { get; init; } = "";
    /// <summary>Where the dirt is, or for <see cref="MixKind.Painted"/> where the paint is, in red.</summary>
    public string Noise { get; init; } = "";
    public Vec3 BaseTint { get; init; } = White;
    public Vec3 OverTint { get; init; } = White;
    /// <summary>Threshold, softness, and how much the upper height and the painted mask move the threshold.</summary>
    public Vec4 Blend { get; init; }
    /// <summary>The dirt where the noise is black and white. 0.5 leaves the picture as it is.</summary>
    public Vec3 DirtLow { get; init; }
    public Vec3 DirtHigh { get; init; }
    /// <summary>How the noise is stretched: from X..Y to Z..W.</summary>
    public Vec4 DirtLevels { get; init; } = new(0, 1, 0, 1);
    public double DirtAmount { get; init; }
    /// <summary>What the mask leads the dirt towards above and below its middle.</summary>
    public Vec3 EdgeHigh { get; init; }
    public Vec3 EdgeLow { get; init; }
    /// <summary>The colours of the patches. White leaves the ground as it is.</summary>
    public Vec3 PatchFirst { get; init; } = White;
    public Vec3 PatchSecond { get; init; } = White;
    /// <summary>Threshold, softness, how much the mask moves it, and how far the first patch is from the second.</summary>
    public Vec4 Patches { get; init; }
    /// <summary>Where on their picture the base, the upper one, and the noise are looked up.</summary>
    public UvTransform BaseUv { get; init; } = UvTransform.Identity;
    public UvTransform OverUv { get; init; } = UvTransform.Identity;
    public UvTransform NoiseUv { get; init; } = UvTransform.Identity;

    public static readonly Vec3 White = new(1, 1, 1);

    /// <summary>Whether the upper picture is looked up with <see cref="ImportedPart.OverUvs"/>.</summary>
    public bool UsesSecondUvs => Kind is MixKind.Covered or MixKind.CoveredByPaint;

    public IEnumerable<string> Pictures => new[] { Over, BaseHeight, OverHeight, Noise }.Where(name => name.Length > 0);

    const ulong AlbedoSelect = 0x904FFCDCAE9E4A32;       // ns_albedo_select
    const ulong Graph = 0x0D8A1BD2BF2C9D42;              // ns_expression_evaluate_graph
    const ulong OperandB = 0x462AA54FB388EA9E;           // ns_operation0_operand_b
    static readonly ulong[] Colours =                    // ns_param_color0 to 5
        [0x68E131E72BCD91AD, 0xE647277D46E8C1D8, 0x0187464EC6541F6E, 0x961383B79667F911, 0x655D02146F17B429, 0xF98173481C0CBF24];
    static readonly ulong[] Scalars =                    // ns_param_scalar0 to 3
        [0x5562B90784066738, 0xC8FE5105F75AD71F, 0xB61B3B19F9EFD69F, 0x3851331D68FBD697];
    static readonly ulong[] Vectors = [0xD3E83F1EE98ED582, 0xD0053DAEAF42A587];                        // ns_param_vector0, 1
    static readonly ulong[] Transforms = [0x5E0F8E359DEB7624, 0x50C1CD846E0AC918, 0x90B8A4F549D4833D]; // ns_tex_mtx0 to 2
    static readonly ulong[] Mappings = [0xC4607FE9FACBEA0D, 0xD8599BB5E33E099E, 0x23CC62B3FE0EA494];   // ns_texcoord0_mapping to 2
    const int Float = 12, Float4 = 15, Transform = 30;
    const string FirstUvs = "0", SecondUvs = "1";

    /// <summary>
    /// A version-10 material's mix, or null when it is a plain picture, a tinted one (<see cref="MaterialTint"/>), or a
    /// formula that is not understood. <paramref name="picture"/> gives the texture of a sampler.
    /// </summary>
    public static MaterialMix? Read(byte[] data, int material, Func<string, string> picture)
    {
        try
        {
            if (FmatParameters.Open(data, material) is not { } file) return null;
            if (file.Option(AlbedoSelect) != "200" || picture("_a0").Length == 0) return null;
            string graph = file.Option(Graph);
            if (graph is "3024184722" or "1399555324")
            {
                bool fur = graph == "3024184722";
                if (picture("_a1") is not { Length: > 0 } cover || fur && file.Option(OperandB) != "5") return null;
                if (file.Option(Mappings[1]) != SecondUvs || file.Option(Mappings[0]) is not ("" or FirstUvs)) return null;
                return new MaterialMix { Kind = fur ? MixKind.Covered : MixKind.CoveredByPaint, Over = cover, BaseUv = Uv(0), OverUv = Uv(1) };
            }
            MixKind? kind = graph switch
            {
                "2486371964" => MixKind.Dirt,
                "4260383445" or "241563724" or "176268057" or "1308668942" => MixKind.Blend,
                "1967602002" or "2819834584" => MixKind.BlendDirt,
                "2930859018" => MixKind.BlendDirtEdges,
                "1953008850" => MixKind.BlendPatches,
                "3861358452" => MixKind.Painted,
                _ => null,
            };
            if (kind is null) return null;
            var colours = Colours.Select(name => Colour(file.Numbers(name, Float4))).ToArray();
            var scalars = Scalars.Select(name => file.Numbers(name, Float)?[0] ?? 0).ToArray();
            var first = file.Numbers(Vectors[0], Float4) ?? new double[4];
            var second = file.Numbers(Vectors[1], Float4) ?? new double[4];
            bool blends = kind is not (MixKind.Dirt or MixKind.Painted);
            // Only the two kinds above bring its second set of coordinates, and the generated ones are not worked out.
            bool OwnUvs(int channel) => (file.Option(Mappings[channel]) is { Length: > 0 } mapping ? mapping : FirstUvs) == FirstUvs;
            if (!OwnUvs(0) || blends && !OwnUvs(1)) return null;
            var mix = new MaterialMix { Kind = kind.Value, BaseUv = Uv(0) };
            if (kind == MixKind.Painted)
                return picture("_gn0") is { Length: > 0 } mask ? mix with { Noise = mask, NoiseUv = Uv(0) } : null;
            if (blends)
            {
                string over = picture("_a1");
                if (over.Length == 0) return null;
                string low = picture("_a0");
                mix = mix with
                {
                    Over = over,
                    // This one compares the upper height with a flat middle.
                    BaseHeight = graph == "241563724" ? "" : GroundPictures.Is(low) ? low : First("_rah0", "_rmh0"),
                    OverHeight = GroundPictures.Is(over) ? over : First("_rah1", "_rmh1"),
                    BaseTint = colours[1], OverTint = colours[0], OverUv = Uv(1),
                    Blend = new Vec4(scalars[0], Math.Clamp(scalars[1], 0.01, 1), scalars[2], scalars[3]),
                };
            }
            if (kind == MixKind.BlendPatches)
                return mix with
                {
                    PatchFirst = colours[2], PatchSecond = colours[3],
                    Patches = new Vec4(first[0], Math.Clamp(first[1], 0.01, 1), first[2], Math.Max(0, second[0])),
                };
            if (kind == MixKind.Blend) return mix;
            string noise = picture("_gn0");
            if (noise.Length == 0 || !OwnUvs(2)) return kind == MixKind.Dirt ? null : mix with { Kind = MixKind.Blend };
            var levels = graph switch
            {
                "2819834584" => new Vec4(0, 1, 0, 1),
                "2930859018" => new Vec4(second[0], second[1], second[2], second[3]),
                _ => Levels(file.Numbers(Colours[4], Float4)),
            };
            return mix with
            {
                Noise = noise, NoiseUv = Uv(2), DirtLow = colours[2], DirtHigh = colours[3], DirtLevels = levels,
                DirtAmount = Math.Clamp(first[0], 0, 1), EdgeHigh = colours[4], EdgeLow = colours[5],
            };

            string First(params string[] samplers) => samplers.Select(picture).FirstOrDefault(name => name.Length > 0) ?? "";
            UvTransform Uv(int channel) => UvTransform.Maya(file.Numbers(Transforms[channel], Transform));
        }
        catch (Exception error) when (error is ArgumentException or IndexOutOfRangeException)
        {
            return null;
        }
    }

    static Vec3 Colour(double[]? values) => values is null ? White : new Vec3(values[0], values[1], values[2]);

    static Vec4 Levels(double[]? values) => values is null ? new Vec4(0, 1, 0, 1) : new Vec4(values[0], values[1], values[2], values[3]);
}

/// <summary>A 2x3 matrix on texture coordinates: <c>u' = Xu * u + Xv * v + X</c>, and the same for <c>v'</c>.</summary>
public readonly record struct UvTransform(double Xu, double Xv, double X, double Yu, double Yv, double Y)
{
    public static readonly UvTransform Identity = new(1, 0, 0, 0, 1, 0);

    /// <summary>
    /// From a scale, a rotation in radians and a shift the way Maya puts them together, which is mode 0, the only one
    /// found. The first number is the mode's bits. Turning and shifting follow public notes on Nintendo's formats.
    /// </summary>
    public static UvTransform Maya(double[]? values)
    {
        if (values is null || BitConverter.SingleToInt32Bits((float)values[0]) != 0) return Identity;
        double scaleU = values[1], scaleV = values[2], cos = Math.Cos(values[3]), sin = Math.Sin(values[3]);
        return new UvTransform(
            scaleU * cos, scaleU * sin, scaleU * (-0.5 * cos - (0.5 * sin - 0.5) - values[4]),
            scaleV * -sin, scaleV * cos, scaleV * (-0.5 * cos + (0.5 * sin - 0.5) + values[5]) + 1);
    }
}
