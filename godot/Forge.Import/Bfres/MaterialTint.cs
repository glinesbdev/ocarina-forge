namespace OcarinaForge.Import;

/// <summary>
/// The colour the game multiplies a material's base picture by, from the material's shader settings. Many pictures
/// are pale on purpose and get their colour this way: one grey slate serves the red, brown, and blue roofs of a town.
/// Settings are named by a 64-bit hash. The names are in the game's <c>Shader/ExternalBinaryString.bfres</c>.
/// </summary>
public static class MaterialTint
{
    const ulong AlbedoSelect = 0x904FFCDCAE9E4A32;   // ns_albedo_select
    const ulong Graph = 0x0D8A1BD2BF2C9D42;          // ns_expression_evaluate_graph
    const ulong OperandB = 0x462AA54FB388EA9E;       // ns_operation0_operand_b
    const ulong Color1 = 0xE647277D46E8C1D8;         // ns_param_color1

    /// <summary>One picture times the first vertex colour.</summary>
    const string PictureTimesVertexColour = "4056943199";
    /// <summary>
    /// The same where a mask picture is white, which is nearly all of it: hinges and worn edges are left out. The
    /// mask is not applied here, so those are tinted too.
    /// </summary>
    const string PaintedPicture = "3861358452";
    /// <summary>
    /// Two pictures, blended, some with dirt over them. <c>ns_param_color1</c> multiplies the lower one, <c>_a0</c>.
    /// </summary>
    static readonly HashSet<string> TwoPictures = ["4260383445", "1967602002", "2819834584", "2930859018", "241563724"];
    const string FirstResult = "200", VertexColour = "300";
    const int Float4 = 15;

    /// <summary>
    /// A version-10 material's tint: one colour for all of it, or whether its vertices hold it. Both are linear.
    /// Neither for a material whose formula is not one of those that are understood.
    /// </summary>
    public static (Vec3? Colour, bool FromVertices) Read(byte[] data, int material)
    {
        try
        {
            int info = Pointer(data, material + 0x10);
            if (info == 0) return default;
            int shader = Pointer(data, info);
            if (shader == 0) return default;
            var options = Options(data, info, shader);
            if (options.GetValueOrDefault(AlbedoSelect) != FirstResult) return default;
            string graph = options.GetValueOrDefault(Graph) ?? "";
            if (graph == PictureTimesVertexColour)
                return (null, options.GetValueOrDefault(OperandB) == VertexColour);
            if (graph == PaintedPicture) return (null, true);
            if (!TwoPictures.Contains(graph)) return default;
            return (Parameter(data, material, shader, Color1), false);
        }
        catch (Exception error) when (error is ArgumentException or IndexOutOfRangeException)
        {
            return default;
        }
    }

    /// <summary>
    /// Makes the vertex tints of a model fit what a mesh can hold, 0 to 1. Some brighten the picture: the most any of
    /// a material's vertices does goes to the material's own colour. All parts of a material then have one, since they
    /// share it.
    /// </summary>
    public static void Settle(List<ImportedPart> parts)
    {
        foreach (var group in parts.GroupBy(part => part.Material, StringComparer.Ordinal))
        {
            var tinted = group.Where(part => part.VertexTint is { Count: > 0 }).ToList();
            if (tinted.Count == 0) continue;
            double most = Math.Max(1, tinted.Max(part => part.VertexTint!.Max(colour => Math.Max(colour.X, Math.Max(colour.Y, colour.Z)))));
            foreach (var part in group)
            {
                var from = part.VertexTint ?? Enumerable.Repeat(new Vec3(1, 1, 1), part.Positions.Count).ToList();
                part.VertexTint = from.Select(colour => new Vec3(
                    Math.Max(0, colour.X) / most, Math.Max(0, colour.Y) / most, Math.Max(0, colour.Z) / most)).ToList();
                if (most > 1) part.Tint = new Vec3(most, most, most);
            }
        }
    }

    /// <summary>The settings this material makes. The ones it leaves at their default are not listed in the file.</summary>
    static Dictionary<ulong, string> Options(byte[] data, int info, int shader)
    {
        var options = new Dictionary<ulong, string>();
        int names = Pointer(data, shader + 0x40), values = Pointer(data, info + 0x30), indices = Pointer(data, info + 0x38);
        int count = Bin.U16(data, info + 0x48);
        if (names == 0 || values == 0 || indices < values) return options;
        // On/off settings come first and are bits elsewhere. The rest are strings, stored right before the index list.
        int switches = count - (indices - values) / 8;
        if (switches < 0) return options;
        int known = (int)Bin.U32(data, names + 4);
        for (int i = switches; i < count; i++)
        {
            int option = Bin.U16(data, indices + i * 2);
            if (option >= known) continue;
            options[Key(data, names, option)] = Bin.LengthString(data, Pointer(data, values + (i - switches) * 8));
        }
        return options;
    }

    static Vec3? Parameter(byte[] data, int material, int shader, ulong name)
    {
        int list = Pointer(data, shader + 0x20), values = Pointer(data, material + 0x58);
        int count = Bin.U16(data, shader + 0x4A);
        if (list == 0 || values == 0) return null;
        for (int i = 0; i < count; i++)
        {
            int entry = list + i * 24;
            if (Bin.U64(data, entry + 8) != name) continue;
            if (Bin.U16(data, entry + 18) != Float4) return null;
            int at = values + Bin.U16(data, entry + 16);
            var colour = new Vec3(Bin.F32(data, at), Bin.F32(data, at + 4), Bin.F32(data, at + 8));
            bool usable = new[] { colour.X, colour.Y, colour.Z }.All(value => double.IsFinite(value) && value is >= 0 and <= 16);
            return usable && colour != new Vec3(1, 1, 1) ? colour : null;
        }
        return null;
    }

    static ulong Key(byte[] data, int dictionary, int index) => Bin.U64(data, dictionary + 8 + 16 * (index + 1) + 8);

    static int Pointer(byte[] data, int at)
    {
        ulong value = Bin.U64(data, at);
        return value < (ulong)data.Length ? (int)value : 0;
    }
}
