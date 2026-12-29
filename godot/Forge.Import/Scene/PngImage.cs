using System.Buffers.Binary;
using System.IO.Compression;

namespace OcarinaForge.Import;

/// <summary>
/// A PNG's pixels as RGBA8, rows top first: 8-bit grey, grey and alpha, RGB, RGBA and palette images (with their
/// transparency), not interlaced. 16-bit images keep each sample's high byte.
/// </summary>
public static class PngImage
{
    static readonly byte[] Signature = [0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A];

    public static (byte[] Rgba, int Width, int Height) Decode(byte[] png, int mostSide = 8192)
    {
        if (png.Length < 33 || !png.AsSpan(0, 8).SequenceEqual(Signature)) throw new ImportException("the file is not a PNG");
        int width = 0, height = 0, depth = 0, type = 0, interlace = 0;
        byte[]? palette = null, alphas = null;
        var packed = new MemoryStream();
        for (int at = 8; at + 12 <= png.Length;)
        {
            int length = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(at));
            if (length < 0 || at + 12 + length > png.Length) throw new ImportException("the PNG is cut short");
            string kind = System.Text.Encoding.ASCII.GetString(png, at + 4, 4);
            var body = png.AsSpan(at + 8, length);
            switch (kind)
            {
                case "IHDR":
                    width = BinaryPrimitives.ReadInt32BigEndian(body);
                    height = BinaryPrimitives.ReadInt32BigEndian(body[4..]);
                    depth = body[8];
                    type = body[9];
                    interlace = body[12];
                    break;
                case "PLTE": palette = body.ToArray(); break;
                case "tRNS": alphas = body.ToArray(); break;
                case "IDAT": packed.Write(body); break;
            }
            at += 12 + length;
            if (kind == "IEND") break;
        }
        if (width < 1 || height < 1 || width > mostSide || height > mostSide)
            throw new ImportException($"the PNG is {width} by {height}: 1 to {mostSide} pixels a side");
        if (interlace != 0) throw new ImportException("the PNG is interlaced: save it without interlacing");
        int samples = type switch { 0 => 1, 2 => 3, 3 => 1, 4 => 2, 6 => 4, _ => 0 };
        if (samples == 0 || !(depth == 8 || (depth == 16 && type != 3)))
            throw new ImportException($"the PNG's colour type {type} at {depth} bits is not one Forge reads (8-bit RGB, RGBA, grey or palette)");
        if (type == 3 && palette is null) throw new ImportException("the PNG has no palette");

        int bytesPer = samples * depth / 8;
        int stride = width * bytesPer;
        var raw = new byte[(stride + 1) * height];
        packed.Position = 0;
        using (var inflate = new ZLibStream(packed, CompressionMode.Decompress))
        {
            int read = 0;
            while (read < raw.Length)
            {
                int got = inflate.Read(raw, read, raw.Length - read);
                if (got == 0) throw new ImportException("the PNG's image data is cut short");
                read += got;
            }
        }
        var rows = new byte[stride * height];
        for (int y = 0; y < height; y++)
        {
            byte filter = raw[y * (stride + 1)];
            var line = raw.AsSpan(y * (stride + 1) + 1, stride);
            var row = rows.AsSpan(y * stride, stride);
            var up = y > 0 ? rows.AsSpan((y - 1) * stride, stride) : new byte[stride];
            for (int i = 0; i < stride; i++)
            {
                int left = i >= bytesPer ? row[i - bytesPer] : 0, above = up[i], corner = i >= bytesPer ? up[i - bytesPer] : 0;
                row[i] = (byte)(line[i] + filter switch
                {
                    0 => 0,
                    1 => left,
                    2 => above,
                    3 => (left + above) / 2,
                    4 => Paeth(left, above, corner),
                    _ => throw new ImportException($"the PNG has an unknown row filter {filter}"),
                });
            }
        }

        var rgba = new byte[width * height * 4];
        int step = depth / 8;
        for (int p = 0; p < width * height; p++)
        {
            int s = p * bytesPer;
            byte Sample(int k) => rows[s + k * step];
            byte r, g, b, a = 255;
            switch (type)
            {
                case 0: r = g = b = Sample(0); break;
                case 4: r = g = b = Sample(0); a = Sample(1); break;
                case 2: r = Sample(0); g = Sample(1); b = Sample(2); break;
                case 6: r = Sample(0); g = Sample(1); b = Sample(2); a = Sample(3); break;
                default:
                    int index = rows[s];
                    if (index * 3 + 2 >= palette!.Length) throw new ImportException("the PNG names a colour its palette lacks");
                    r = palette[index * 3]; g = palette[index * 3 + 1]; b = palette[index * 3 + 2];
                    if (alphas is not null && index < alphas.Length) a = alphas[index];
                    break;
            }
            rgba[p * 4] = r; rgba[p * 4 + 1] = g; rgba[p * 4 + 2] = b; rgba[p * 4 + 3] = a;
        }
        return (rgba, width, height);
    }

    /// <summary>A small PNG of one colour, for what has to have a picture and was given none.</summary>
    public static byte[] Plain(byte r, byte g, byte b)
    {
        const int side = 4;
        return Write([.. Enumerable.Repeat(new[] { r, g, b }, side * side).SelectMany(pixel => pixel)], side, side, 3);
    }

    /// <summary>A PNG of RGBA8 pixels, rows top first.</summary>
    /// <param name="mark">A remark for <see cref="MarkOf"/> to find again, or null.</param>
    public static byte[] Encode(byte[] rgba, int width, int height, string? mark = null) => Write(rgba, width, height, 4, mark);

    /// <summary>The word a PNG's remark is kept under.</summary>
    const string Marked = "Ocarina Forge";

    /// <summary>The remark a PNG was written with, while its picture is still the one it was written of. Null for any other file.</summary>
    public static string? MarkOf(Stream png)
    {
        Span<byte> head = stackalloc byte[8 + 25 + 8];
        if (png.ReadAtLeast(head, head.Length, throwOnEndOfStream: false) < head.Length || !head[..8].SequenceEqual(Signature) || !head[^4..].SequenceEqual("tEXt"u8)) return null;
        int length = BinaryPrimitives.ReadInt32BigEndian(head[^8..]);
        if (length is < 0 or > 512) return null;
        var rest = new byte[length + 4 + 8];
        if (png.ReadAtLeast(rest, rest.Length, throwOnEndOfStream: false) < rest.Length || !rest.AsSpan(length + 8).SequenceEqual("IDAT"u8)) return null;
        string[] parts = System.Text.Encoding.Latin1.GetString(rest, 0, length).Split('\0');
        if (parts.Length != 2 || parts[0] != Marked || parts[1].LastIndexOf(' ') is var end && end < 0) return null;
        // (the sum of the picture's data: a program that saves the file again may keep the remark)
        Span<byte> sum = stackalloc byte[4];
        try { png.Seek(BinaryPrimitives.ReadInt32BigEndian(rest.AsSpan(length + 4)), SeekOrigin.Current); }
        catch (IOException) { return null; }
        return png.ReadAtLeast(sum, 4, throwOnEndOfStream: false) == 4 && Convert.ToHexString(sum) == parts[1][(end + 1)..] ? parts[1][..end] : null;
    }

    /// <summary>
    /// An RGBA8 picture made smaller: each new pixel is the mean of those it covers, by how much of each it does. What is
    /// clear has no say in the colour.
    /// </summary>
    public static byte[] Shrunk(byte[] rgba, int width, int height, int toWidth, int toHeight)
    {
        if (toWidth > width || toHeight > height) throw new ArgumentException($"{toWidth} by {toHeight} is larger than {width} by {height}");
        var small = new byte[toWidth * toHeight * 4];
        for (int y = 0; y < toHeight; y++)
            for (int x = 0; x < toWidth; x++)
            {
                double left = (double)x * width / toWidth, right = (double)(x + 1) * width / toWidth, top = (double)y * height / toHeight, bottom = (double)(y + 1) * height / toHeight;
                double r = 0, g = 0, b = 0, a = 0;
                for (int row = (int)top; row < Math.Min(height, (int)Math.Ceiling(bottom)); row++)
                    for (int column = (int)left; column < Math.Min(width, (int)Math.Ceiling(right)); column++)
                    {
                        double part = (Math.Min(right, column + 1) - Math.Max(left, column)) * (Math.Min(bottom, row + 1) - Math.Max(top, row));
                        int from = (row * width + column) * 4;
                        double alpha = part * rgba[from + 3];
                        r += alpha * rgba[from]; g += alpha * rgba[from + 1]; b += alpha * rgba[from + 2]; a += alpha;
                    }
                int at = (y * toWidth + x) * 4;
                if (a <= 0) continue;
                small[at] = (byte)Math.Round(r / a); small[at + 1] = (byte)Math.Round(g / a); small[at + 2] = (byte)Math.Round(b / a);
                small[at + 3] = (byte)Math.Round(a / ((right - left) * (bottom - top)));
            }
        return small;
    }

    static byte[] Write(byte[] pixels, int width, int height, int samples, string? mark = null)
    {
        var rows = new MemoryStream();
        for (int y = 0; y < height; y++)
        {
            rows.WriteByte(0);
            rows.Write(pixels, y * width * samples, width * samples);
        }
        var packed = new MemoryStream();
        using (var zlib = new ZLibStream(packed, CompressionLevel.Optimal, leaveOpen: true)) zlib.Write(rows.ToArray());
        var png = new MemoryStream();
        png.Write(Signature);
        byte[] head = [0, 0, 0, 0, 0, 0, 0, 0, 8, (byte)(samples == 4 ? 6 : 2), 0, 0, 0];
        BinaryPrimitives.WriteInt32BigEndian(head, width);
        BinaryPrimitives.WriteInt32BigEndian(head.AsSpan(4), height);
        Chunk("IHDR", head);
        byte[] picture = packed.ToArray();
        if (mark is not null) Chunk("tEXt", System.Text.Encoding.Latin1.GetBytes($"{Marked}\0{mark} {Sum("IDAT", picture):X8}"));
        Chunk("IDAT", picture);
        Chunk("IEND", []);
        return png.ToArray();

        void Chunk(string kind, byte[] data)
        {
            byte[] word = new byte[4];
            BinaryPrimitives.WriteInt32BigEndian(word, data.Length);
            png.Write(word);
            png.Write(System.Text.Encoding.ASCII.GetBytes(kind));
            png.Write(data);
            BinaryPrimitives.WriteUInt32BigEndian(word, Sum(kind, data));
            png.Write(word);
        }
    }

    /// <summary>The CRC a PNG has after each of its chunks.</summary>
    static uint Sum(string kind, byte[] data)
    {
        uint crc = uint.MaxValue;
        foreach (char value in kind) Add((byte)value);
        foreach (byte value in data) Add(value);
        return ~crc;

        void Add(byte value)
        {
            crc ^= value;
            for (int bit = 0; bit < 8; bit++) crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320 : crc >> 1;
        }
    }

    static int Paeth(int a, int b, int c)
    {
        int p = a + b - c, pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
        return pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
    }
}
