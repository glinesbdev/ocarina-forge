namespace OcarinaForge.Import;

/// <summary>The metalness and roughness pictures of a material (docs/formats/materials-and-textures.md, "Metal").</summary>
public static class MaterialMetal
{
    const ulong MetalnessSelect = 0x404FC0CACA257D65;    // ns_metalness_select
    const ulong RoughnessSelect = 0x5B8EDF6ADDD11E41;    // ns_roughness_select
    /// <summary>A map that is nowhere above this, of 255, has no metal in it.</summary>
    const int LeastMetal = 64;

    /// <summary>
    /// The two pictures of a version-10 material that takes both straight from a picture, or two empty names.
    /// <paramref name="picture"/> gives the texture of a sampler.
    /// </summary>
    public static (string Metalness, string Roughness) Read(byte[] data, int material, Func<string, string> picture)
    {
        try
        {
            if (FmatParameters.Open(data, material) is not { } file) return ("", "");
            // One digit is one of the material's pictures. Larger numbers are formulas and constants.
            if (file.Option(MetalnessSelect).Length != 1 || file.Option(RoughnessSelect).Length != 1) return ("", "");
            string metalness = picture("_mt0"), roughness = picture("_rgh0");
            return metalness.Length > 0 && roughness.Length > 0 ? (metalness, roughness) : ("", "");
        }
        catch (Exception error) when (error is ArgumentException or IndexOutOfRangeException)
        {
            return ("", "");
        }
    }

    /// <summary>Whether a metalness picture has any metal. Many materials that are all wood or cloth carry a black one.</summary>
    public static bool HasMetal(CompressedTexture image)
    {
        if (image.Codec != GpuCodec.Bc4) return false;
        // A block starts with the two values that the rest of it lies between.
        int end = Math.Min(image.Blocks.Length, (image.Width + 3) / 4 * ((image.Height + 3) / 4) * 8);
        for (int at = 0; at + 8 <= end; at += 8)
            if (Math.Max(image.Blocks[at], image.Blocks[at + 1]) > LeastMetal) return true;
        return false;
    }
}
