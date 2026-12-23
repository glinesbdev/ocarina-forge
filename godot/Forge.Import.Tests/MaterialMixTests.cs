using System.Buffers.Binary;
using System.Text;
using Xunit;

namespace OcarinaForge.Import.Tests;

public sealed class MaterialMixTests
{
    const ulong AlbedoSelect = 0x904FFCDCAE9E4A32, Graph = 0x0D8A1BD2BF2C9D42, UpperUvs = 0xD8599BB5E33E099E,
        Color0 = 0x68E131E72BCD91AD, Color1 = 0xE647277D46E8C1D8, Color2 = 0x0187464EC6541F6E, Color3 = 0x961383B79667F911,
        Color4 = 0x655D02146F17B429, Vector0 = 0xD3E83F1EE98ED582, Vector1 = 0xD0053DAEAF42A587,
        Scalar0 = 0x5562B90784066738, Scalar1 = 0xC8FE5105F75AD71F, UpperPlace = 0x50C1CD846E0AC918;

    static readonly Dictionary<string, string> Pictures = new()
    {
        ["_a0"] = "Slate", ["_a1"] = "Moss", ["_rah0"] = "SlateHeight", ["_rah1"] = "MossHeight", ["_gn0"] = "Grain",
    };

    static MaterialMix? Read(string graph, Dictionary<string, string>? pictures = null, string upperUvs = "0", float[]? place = null)
    {
        var data = Material([(AlbedoSelect, "200"), (Graph, graph), (UpperUvs, upperUvs)],
        [
            (Color0, 15, [0.25f, 0.5f, 0.25f, 1]), (Color1, 15, [0.5f, 0.25f, 0.125f, 1]),
            (Color2, 15, [0.125f, 0.125f, 0.125f, 1]), (Color3, 15, [0.75f, 0.75f, 0.75f, 1]),
            (Color4, 15, [0.25f, 0.75f, 0, 1]), (Vector0, 15, [0.5f, 0, 2, 0]), (Vector1, 15, [0.125f, 0.5f, 0.25f, 1]),
            (Scalar0, 12, [0.5f]), (Scalar1, 12, [0]), (UpperPlace, 30, place ?? [0, 1, 1, 0, 0, 0]),
        ]);
        return MaterialMix.Read(data, 0x100, name => (pictures ?? Pictures).GetValueOrDefault(name) ?? "");
    }

    [Fact]
    public void ReadsTwoBlendedPictures()
    {
        var mix = Read("4260383445")!;
        Assert.Equal(MixKind.Blend, mix.Kind);
        Assert.Equal(["Moss", "SlateHeight", "MossHeight"], mix.Pictures);
        Assert.Equal(new Vec3(0.5, 0.25, 0.125), mix.BaseTint);
        Assert.Equal(new Vec3(0.25, 0.5, 0.25), mix.OverTint);
        // The softness has a floor, as in the game's shader.
        Assert.Equal(new Vec4(0.5, 0.01, 0, 0), mix.Blend);
        Assert.Equal(UvTransform.Identity, mix.OverUv);
        Assert.Equal("", Read("241563724")!.BaseHeight);
    }

    [Fact]
    public void ReadsTheDirtOfEachFormula()
    {
        var dirty = Read("1967602002")!;
        Assert.Equal((MixKind.BlendDirt, "Grain", 0.5), (dirty.Kind, dirty.Noise, dirty.DirtAmount));
        Assert.Equal(new Vec4(0.25, 0.75, 0, 1), dirty.DirtLevels);
        Assert.Equal(new Vec4(0, 1, 0, 1), Read("2819834584")!.DirtLevels);
        var edges = Read("2930859018")!;
        Assert.Equal((MixKind.BlendDirtEdges, new Vec4(0.125, 0.5, 0.25, 1)), (edges.Kind, edges.DirtLevels));
        Assert.Equal((MixKind.Dirt, ""), (Read("2486371964")!.Kind, Read("2486371964")!.Over));
        Assert.Equal((MixKind.Painted, "Grain"), (Read("3861358452")!.Kind, Read("3861358452")!.Noise));
    }

    [Fact]
    public void ReadsThePatchesOfTheGround()
    {
        var ground = Read("1953008850")!;
        Assert.Equal(MixKind.BlendPatches, ground.Kind);
        Assert.Equal((new Vec3(0.125, 0.125, 0.125), new Vec3(0.75, 0.75, 0.75)), (ground.PatchFirst, ground.PatchSecond));
        Assert.Equal(new Vec4(0.5, 0.01, 2, 0.125), ground.Patches);
    }

    [Fact]
    public void ReadsTheColoursOverFur()
    {
        MaterialMix? Fur(string operand, string upperUvs, string over = "Colours") => MaterialMix.Read(
            Material([(AlbedoSelect, "200"), (Graph, "3024184722"), (0x462AA54FB388EA9E, operand), (UpperUvs, upperUvs)],
                [(Color0, 15, [0.25f, 0.5f, 0.25f, 1])]), 0x100, name => name switch { "_a0" => "Strands", "_a1" => over, _ => "" });
        var fur = Fur("5", "1")!;
        // Its colours are for light through it, not for the pictures.
        Assert.Equal((MixKind.Covered, "Colours", MaterialMix.White, MaterialMix.White), (fur.Kind, fur.Over, fur.BaseTint, fur.OverTint));
        Assert.Equal(["Colours"], fur.Pictures);
        Assert.Null(Fur("4", "1"));
        Assert.Null(Fur("5", "0"));
        Assert.Null(Fur("5", "1", ""));
    }

    [Fact]
    public void ReadsAPaintedLayerOnTheSecondUvs()
    {
        Assert.Null(Read("1399555324"));
        var sand = Read("1399555324", upperUvs: "1", place: [0, 2, 2, 0, 0, 0])!;
        Assert.Equal((MixKind.CoveredByPaint, "Moss", true), (sand.Kind, sand.Over, sand.UsesSecondUvs));
        Assert.Equal(2, sand.OverUv.Xu);
        Assert.False(Read("4260383445")!.UsesSecondUvs);
    }

    [Fact]
    public void OnlyAMaskedShaderIsCutOut()
    {
        Assert.DoesNotContain("ALPHA", LayeredShaderText.Code(true));
        string masked = LayeredShaderText.Code(false, masked: true);
        Assert.Contains("ALPHA = base.a;", masked);
        Assert.Contains("cull_back", masked);
    }

    [Fact]
    public void LeavesWhatItCannotDraw()
    {
        Assert.Null(Read("4056943199"));
        Assert.Null(Read("1"));
        Assert.Null(Read("4260383445", new() { ["_a0"] = "Slate" }));
        // The upper picture lies on coordinates that are not imported.
        Assert.Null(Read("4260383445", upperUvs: "1"));
        // Without a noise picture it is a plain blend.
        Assert.Equal(MixKind.Blend, Read("1967602002", new() { ["_a0"] = "Slate", ["_a1"] = "Moss" })!.Kind);
    }

    const ulong FirstPicture = 0x2FFFF7BB126DBF42, SecondPicture = 0xD1204FCD5968BA0E, FirstUvs = 0xC4607FE9FACBEA0D,
        FirstLayer = 0xCB1FAB417509A902, SecondLayer = 0x2259184B33CF6937;

    static byte[] Ground(string graph, string first = "100", string second = "100", string firstUvs = "0", int layer = 35) =>
        Material([(AlbedoSelect, "200"), (Graph, graph), (FirstPicture, first), (SecondPicture, second), (FirstUvs, firstUvs)],
        [
            (FirstLayer, 4, [BitConverter.Int32BitsToSingle(layer)]), (SecondLayer, 4, [BitConverter.Int32BitsToSingle(60)]),
            (Color0, 15, [0.25f, 0.5f, 0.25f, 1]), (Color1, 15, [0.5f, 0.25f, 0.125f, 1]), (Scalar0, 12, [0.5f]), (Scalar1, 12, [0.25f]),
        ]);

    [Fact]
    public void ReadsWhichGroundPicturesAMaterialHas()
    {
        Assert.Equal(("MaterialAlb#35", "MaterialAlb#60"), GroundPictures.Read(Ground("176268057"), 0x100));
        Assert.Equal(("MaterialAlb#35", ""), GroundPictures.Read(Ground("1308668942", second: "4"), 0x100));
        Assert.Equal(("", ""), GroundPictures.Read(Ground("4260383445", "0", "1"), 0x100));
        // On coordinates that are not imported, and a number that cannot be one.
        Assert.Equal("", GroundPictures.Read(Ground("1308668942", firstUvs: "100"), 0x100).First);
        Assert.Equal("", GroundPictures.Read(Ground("1308668942", layer: -1), 0x100).First);
        Assert.Equal(("", ""), GroundPictures.Read(Ground("176268057")[..0x910], 0x100));
        Assert.Equal((35, null, null), (GroundPictures.Layer("MaterialAlb#35"), GroundPictures.Layer("MaterialAlb"), GroundPictures.Layer("Mt_Rock_Alb")));
    }

    [Fact]
    public void BlendsGroundPicturesByTheHeightInThem()
    {
        var two = MaterialMix.Read(Ground("176268057"), 0x100, name => name switch
            { "_a0" => GroundPictures.Name(35), "_a1" => GroundPictures.Name(60), _ => "" })!;
        Assert.Equal((MixKind.Blend, "MaterialAlb#60", "MaterialAlb#35", "MaterialAlb#60"), (two.Kind, two.Over, two.BaseHeight, two.OverHeight));
        Assert.Equal((new Vec3(0.5, 0.25, 0.125), new Vec3(0.25, 0.5, 0.25)), (two.BaseTint, two.OverTint));
        var own = MaterialMix.Read(Ground("1308668942", second: "4"), 0x100, name => name switch
            { "_a0" => GroundPictures.Name(35), "_a1" => "Moss", "_rah1" => "MossHeight", _ => "" })!;
        Assert.Equal(("Moss", "MaterialAlb#35", "MossHeight"), (own.Over, own.BaseHeight, own.OverHeight));
    }

    [Fact]
    public void FindsAGroundPictureInTheArray()
    {
        string root = Path.Combine(Path.GetTempPath(), "of-ground-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "romfs", "Tex"));
        try
        {
            Assert.Null(new TextureLibrary(DumpFolder.Open(root)).Find(new ImportedModel(), GroundPictures.Name(1), []));
            // One made-up picture of two 4x4 blocks, made an array of two pictures of one.
            byte[] first = [1, 1, 1, 1, 1, 1, 1, 1], second = [2, 2, 2, 2, 2, 2, 2, 2];
            var array = BntxReader.WriteLinear("MaterialAlb", 4, 8, 0x1A06, [.. first, .. second]);
            int info = array.AsSpan().IndexOf("BRTI"u8);
            BinaryPrimitives.WriteInt32LittleEndian(array.AsSpan(info + 0x28), 4);
            BinaryPrimitives.WriteInt32LittleEndian(array.AsSpan(info + 0x30), 2);
            BinaryPrimitives.WriteInt32LittleEndian(array.AsSpan(info + 0x50), 16);
            File.WriteAllBytes(Path.Combine(root, "romfs", "Tex", "MaterialAlb.bntx"), array);
            var library = new TextureLibrary(DumpFolder.Open(root));
            Assert.Equal(second, library.Find(new ImportedModel(), GroundPictures.Name(1), [])!.Blocks);
            Assert.Equal("Tex/MaterialAlb.bntx#1", library.LastSource);
            Assert.Null(library.Find(new ImportedModel(), GroundPictures.Name(2), []));
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void PlacesAPicture()
    {
        var scaled = Read("4260383445", place: [0, 2, 4, 0, 0, 0])!.OverUv;
        Assert.Equal((2, 0, 0), (scaled.Xu, scaled.Xv, scaled.X), Near);
        // Texture rows run down, so scaling keeps the lower edge where it is.
        Assert.Equal((0, 4, -3), (scaled.Yu, scaled.Yv, scaled.Y), Near);
        var turned = UvTransform.Maya([0, 1, 1, Math.PI / 2, 0, 0]);
        // A quarter turn is around the middle, which stays.
        Assert.Equal(0.5, turned.Xu * 0.5 + turned.Xv * 0.5 + turned.X, 6);
        Assert.Equal(0.5, turned.Yu * 0.5 + turned.Yv * 0.5 + turned.Y, 6);

        static bool Near((double, double, double) a, (double, double, double) b) =>
            Math.Abs(a.Item1 - b.Item1) + Math.Abs(a.Item2 - b.Item2) + Math.Abs(a.Item3 - b.Item3) < 1e-9;
    }

    [Fact]
    public void ReadsThePicturesOfAMetal()
    {
        const ulong metalness = 0x404FC0CACA257D65, roughness = 0x5B8EDF6ADDD11E41;
        static string Picture(string sampler) => sampler switch { "_mt0" => "Metal", "_rgh0" => "Rough", _ => "" };
        var metal = Material([(metalness, "3"), (roughness, "2")], []);
        Assert.Equal(("Metal", "Rough"), MaterialMetal.Read(metal, 0x100, Picture));
        Assert.Equal(("", ""), MaterialMetal.Read(metal, 0x100, _ => ""));
        // A formula, which is not worked out.
        Assert.Equal(("", ""), MaterialMetal.Read(Material([(metalness, "203"), (roughness, "2")], []), 0x100, Picture));
        Assert.Equal(("", ""), MaterialMetal.Read(Material([(roughness, "2")], []), 0x100, Picture));
    }

    [Fact]
    public void ABlackMetalnessPictureHasNoMetal()
    {
        static CompressedTexture Map(byte high, GpuCodec codec = GpuCodec.Bc4) => new()
        {
            // Two blocks of the picture, then a smaller copy that does not count.
            Width = 8, Height = 4, Codec = codec,
            Blocks = [0, 0, 255, 255, 255, 255, 255, 255, 3, high, 0, 0, 0, 0, 0, 0, 255, 255, 0, 0, 0, 0, 0, 0],
        };
        Assert.False(MaterialMetal.HasMetal(Map(8)));
        Assert.True(MaterialMetal.HasMetal(Map(230)));
        Assert.False(MaterialMetal.HasMetal(Map(230, GpuCodec.Bc7)));
    }

    /// <summary>A made-up material at 0x100 with these text settings and parameters.</summary>
    static byte[] Material((ulong Name, string Value)[] settings, (ulong Name, int Type, float[] Values)[] parameters)
    {
        const int material = 0x100, info = 0x200, shader = 0x300, names = 0x400, strings = 0x700, list = 0x800,
            values = 0xA00, text = 0xC00;
        var data = new byte[0x1000];
        void Pointer(int at, int to) => BinaryPrimitives.WriteUInt64LittleEndian(data.AsSpan(at), (ulong)to);
        void Short(int at, int value) => BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(at), (ushort)value);
        void Key(int at, ulong name) => BinaryPrimitives.WriteUInt64LittleEndian(data.AsSpan(at), name);
        Pointer(material + 0x10, info);
        Pointer(material + 0x58, values);
        Pointer(info, shader);
        Pointer(info + 0x30, strings);
        int indices = strings + settings.Length * 8;
        Pointer(info + 0x38, indices);
        Short(info + 0x48, settings.Length);
        Pointer(shader + 0x20, list);
        Pointer(shader + 0x40, names);
        Short(shader + 0x4A, parameters.Length);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(names + 4), settings.Length);
        for (int i = 0; i < settings.Length; i++)
        {
            Key(names + 8 + 16 * (i + 1) + 8, settings[i].Name);
            Short(indices + 2 * i, i);
            int at = text + i * 0x20;
            Pointer(strings + i * 8, at);
            Short(at, settings[i].Value.Length);
            Encoding.ASCII.GetBytes(settings[i].Value).CopyTo(data, at + 2);
        }
        int offset = 0;
        for (int i = 0; i < parameters.Length; i++)
        {
            Key(list + i * 24 + 8, parameters[i].Name);
            Short(list + i * 24 + 16, offset);
            Short(list + i * 24 + 18, parameters[i].Type);
            foreach (float value in parameters[i].Values)
            {
                BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(values + offset), value);
                offset += 4;
            }
        }
        return data;
    }
}
