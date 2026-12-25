namespace OcarinaForge.Import;

/// <summary>
/// The colour the game multiplies a material's base picture by, from the material's shader settings. Many pictures
/// are pale on purpose and get their colour this way: one grey slate serves the red, brown, and blue roofs of a town.
/// Settings are named by a 64-bit hash. The names are in the game's <c>Shader/ExternalBinaryString.bfres</c>.
/// <see cref="MaterialMix"/> has what else a material does with its pictures.
/// </summary>
public static class MaterialTint
{
    /// <summary>
    /// How a model's colours and pictures are written. A model from before this version is imported again, whatever it is: its
    /// project files do not say whether the game's own file has a tint.
    /// </summary>
    public const string Version = "bfres-tint-8";

    const ulong AlbedoSelect = 0x904FFCDCAE9E4A32;   // ns_albedo_select
    const ulong Graph = 0x0D8A1BD2BF2C9D42;          // ns_expression_evaluate_graph
    const ulong SurfaceGraph = 0x7F4CB29D66246452;   // ns_overwrite_surface_graph
    const ulong OperandB = 0x462AA54FB388EA9E;       // ns_operation0_operand_b
    const ulong Color0 = 0x68E131E72BCD91AD;         // ns_param_color0
    const ulong Color1 = 0xE647277D46E8C1D8;         // ns_param_color1

    /// <summary>One picture times the first vertex colour. The second has no such graph, and dirt that is left out.</summary>
    const string PictureTimesVertexColour = "4056943199", DirtyPlaster = "1408049530";
    /// <summary>The same where a mask picture is white.</summary>
    const string PaintedPicture = "3861358452";
    /// <summary>Two pictures, blended. <c>ns_param_color1</c> multiplies the lower one, <c>_a0</c>.</summary>
    static readonly HashSet<string> TwoPictures =
        ["4260383445", "1967602002", "2819834584", "2930859018", "241563724", "1953008850", "176268057", "1308668942"];
    /// <summary>Hair: strands between two colours, which are the material's own.</summary>
    const string Strands = "2979515529";
    const string FirstResult = "200", VertexColour = "300";
    const int Float4 = 15;

    /// <summary>
    /// The colour of hair whose picture is not among the game's files, as Link's as a child is not: between its two
    /// colours. Linear. Null for any other material.
    /// </summary>
    public static Vec3? Hair(byte[] data, int material)
    {
        try
        {
            if (FmatParameters.Open(data, material) is not { } file || file.Option(Graph) != Strands
                || file.Numbers(Color0, Float4) is not { } one || file.Numbers(Color1, Float4) is not { } other) return null;
            var colour = new Vec3((one[0] + other[0]) / 2, (one[1] + other[1]) / 2, (one[2] + other[2]) / 2);
            return colour is { X: >= 0 and <= 1, Y: >= 0 and <= 1, Z: >= 0 and <= 1 } ? colour : null;
        }
        catch (Exception error) when (error is ArgumentException or IndexOutOfRangeException)
        {
            return null;
        }
    }

    /// <summary>
    /// A version-10 material's tint: one colour for all of it, or whether its vertices hold it. Both are linear.
    /// Neither for a material whose formula is not one of those that are understood.
    /// </summary>
    public static (Vec3? Colour, bool FromVertices) Read(byte[] data, int material)
    {
        try
        {
            if (FmatParameters.Open(data, material) is not { } file || file.Option(AlbedoSelect) != FirstResult) return default;
            string graph = file.Option(Graph);
            if (graph == PictureTimesVertexColour || graph.Length == 0 && file.Option(SurfaceGraph) == DirtyPlaster)
                return (null, file.Option(OperandB) == VertexColour);
            if (graph == PaintedPicture) return (null, true);
            if (!TwoPictures.Contains(graph) || file.Numbers(Color1, Float4) is not { } values) return default;
            var colour = new Vec3(values[0], values[1], values[2]);
            bool usable = values.Take(3).All(value => value is >= 0 and <= 16);
            return (usable && colour != new Vec3(1, 1, 1) ? colour : null, false);
        }
        catch (Exception error) when (error is ArgumentException or IndexOutOfRangeException)
        {
            return default;
        }
    }
}
