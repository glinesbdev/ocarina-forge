namespace OcarinaForge.Import;

/// <summary>
/// The pictures of the ground, which models take too: steps, floors, the tops of walls. They are the layers of one
/// array, <c>Tex/MaterialAlb.bntx.zs</c>, with a height in alpha. A material says by number which layer it wants
/// (docs/formats/materials-and-textures.md, "Ground pictures on models").
/// </summary>
public static class GroundPictures
{
    const string Prefix = "MaterialAlb#";
    const ulong FirstPicture = 0x2FFFF7BB126DBF42, SecondPicture = 0xD1204FCD5968BA0E;  // ns_texture0_sampler, 4
    const ulong FirstLayer = 0xCB1FAB417509A902, SecondLayer = 0x2259184B33CF6937;      // ns_param_texture0_array_index, 4
    const ulong FirstMapping = 0xC4607FE9FACBEA0D;                                      // ns_texcoord0_mapping
    const string FromTheArray = "100";

    /// <summary>The name a layer goes by as a texture. No file of the game has a name like it.</summary>
    public static string Name(int layer) => Prefix + layer;

    public static bool Is(string texture) => Layer(texture) is not null;

    public static int? Layer(string texture) =>
        texture.StartsWith(Prefix, StringComparison.Ordinal) && int.TryParse(texture.AsSpan(Prefix.Length), out int layer) ? layer : null;

    /// <summary>Where a dump has the array, or nothing.</summary>
    public static string File(DumpFolder dump) =>
        new[] { "Tex/MaterialAlb.bntx.zs", "Tex/MaterialAlb.bntx" }.FirstOrDefault(dump.Exists) ?? "";

    /// <summary>
    /// The layers a version-10 material has as its first and second picture, empty for one that is its own or that does not
    /// lie on the model's first texture coordinates.
    /// </summary>
    public static (string First, string Second) Read(byte[] data, int material)
    {
        try
        {
            if (FmatParameters.Open(data, material) is not { } file) return ("", "");
            string Picture(ulong sampler, ulong layer) =>
                file.Option(sampler) == FromTheArray && file.Number(layer) is >= 0 and < 1024 and int at ? Name(at) : "";
            string first = file.Option(FirstMapping) is "" or "0" ? Picture(FirstPicture, FirstLayer) : "";
            return (first, Picture(SecondPicture, SecondLayer));
        }
        catch (Exception error) when (error is ArgumentException or IndexOutOfRangeException)
        {
            return ("", "");
        }
    }
}
