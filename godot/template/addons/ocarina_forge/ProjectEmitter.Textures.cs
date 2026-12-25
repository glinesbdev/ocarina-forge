using Godot;
using OcarinaForge.Import;

namespace OcarinaForge.Generated;

public static partial class ProjectEmitter
{
    public static int Probe(bool load)
    {
        string arrayPath = "res://maps/HyruleField/probe-array.res";
        string png = ProjectSettings.GlobalizePath("res://maps/HyruleField/probe.png");
        if (!load)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(png)!);
            var image = Image.CreateEmpty(8, 8, false, Image.Format.Rgba8);
            image.Fill(new Color(0.2f, 0.4f, 0.6f));
            var layers = new Godot.Collections.Array<Image> { image, (Image)image.Duplicate() };
            var array = new Texture2DArray();
            if (array.CreateFromImages(layers) != Error.Ok) throw new InvalidOperationException("rgba array rejected");
            Save(array, arrayPath);
            if (image.SavePng(png) != Error.Ok) throw new InvalidOperationException("png save failed");
            GD.Print("probe saved");
            return 0;
        }
        GD.Print(Describe("array", arrayPath));
        var loaded = Image.LoadFromFile(png);
        GD.Print(loaded is null || loaded.IsEmpty() ? "probe png image null" : $"probe png image ok {loaded.GetWidth()}x{loaded.GetHeight()}");
        if (loaded is not null && !loaded.IsEmpty())
        {
            var layers = new Godot.Collections.Array<Image> { loaded };
            var rebuilt = new Texture2DArray();
            Error error = rebuilt.CreateFromImages(layers);
            GD.Print(error == Error.Ok && rebuilt.GetLayers() == 1 && rebuilt.GetWidth() == 8
                ? $"probe bind ok {rebuilt.GetWidth()}x{rebuilt.GetHeight()} layers {rebuilt.GetLayers()}"
                : $"probe bind failed {error} layers {rebuilt.GetLayers()}");
        }
        return 0;
    }

    static string Describe(string label, string path)
    {
        var array = ResourceLoader.Load<Texture2DArray>(path, cacheMode: ResourceLoader.CacheMode.Ignore);
        if (array is null) return $"probe {label} missing";
        var image = array.GetLayerData(0);
        string state = image is null || image.IsEmpty() ? "image null" : $"image ok {image.GetWidth()}x{image.GetHeight()}";
        return $"probe {label} layers {array.GetLayers()} {state}";
    }

    static bool SaveTexture(CompressedTexture image, string resPath, LoadReport report)
    {
        using var picture = Picture(image, report);
        if (picture is null) return false;
        using var texture = ImageTexture.CreateFromImage(picture);
        texture.ResourceName = image.Name;
        Save(texture, resPath);
        return true;
    }

    static Image? Picture(CompressedTexture image, LoadReport report)
    {
        image = SeeThrough.ForGodot(image);
        var format = image.Codec switch
        {
            GpuCodec.Bc7 => Image.Format.BptcRgba,
            GpuCodec.Bc6 when image.FormatId == 0x1F0A => Image.Format.BptcRgbfu,
            GpuCodec.Bc6 when image.FormatId == 0x1F05 => Image.Format.BptcRgbf,
            GpuCodec.Bc1 => Image.Format.Dxt1,
            GpuCodec.Bc3 => Image.Format.Dxt5,
            GpuCodec.Bc4 => Image.Format.RgtcR,
            GpuCodec.Bc5 => Image.Format.RgtcRg,
            GpuCodec.Rgba8 => Image.Format.Rgba8,
            GpuCodec.Astc when image.BlockW == 4 && image.BlockH == 4 => Image.Format.Astc4X4,
            GpuCodec.Astc when image.BlockW == 8 && image.BlockH == 8 => Image.Format.Astc8X8,
            _ => (Image.Format?)null,
        };
        if (format is null || image.Blocks.Length == 0)
        {
            report.AddReason($"{image.Name}: {image.Codec} is not uploaded");
            report.TexturesFailed++;
            return null;
        }
        bool pixels = image.Codec == GpuCodec.Rgba8;
        int blockW = image.BlockW > 0 ? image.BlockW : pixels ? 1 : 4;
        int blockH = image.BlockH > 0 ? image.BlockH : blockW;
        int bytes = image.BytesPerBlock > 0 ? image.BytesPerBlock : pixels ? 4 : 16;
        int mip0 = MipChain.LevelBytes(image.Width, image.Height, blockW, blockH, bytes, pixels);
        if (image.Blocks.Length < mip0)
        {
            report.AddReason($"{image.Name}: mip 0 has {image.Blocks.Length} bytes, needs {mip0}");
            report.TexturesFailed++;
            return null;
        }
        bool chain = image.Blocks.Length > mip0;
        byte[] data = chain
            ? MipChain.Fit(image.Width, image.Height, blockW, blockH, bytes, pixels, image.Blocks)
            : image.Blocks.AsSpan(0, mip0).ToArray();
        var picture = Image.CreateFromData(image.Width, image.Height, chain, format.Value, data);
        if (picture is not null && !picture.IsEmpty()) return picture;
        picture?.Dispose();
        report.AddReason($"{image.Name}: Godot rejected the image data");
        report.TexturesFailed++;
        return null;
    }
}
