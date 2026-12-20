namespace OcarinaForge.Import;

/// <summary>A vertex to write: position (metres), normal and tangent (unit), and the first UV set.</summary>
public readonly record struct WriteVertex(Vec3 Position, Vec3 Normal, Vec3 Tangent, Vec2 Uv);

/// <summary>
/// Writes new geometry into a shape of a BFRES 10 model, in place: the shape's vertex and index buffers keep their size
/// and place, so no offset, size or relocation entry of the file changes. The new vertices and indices must fit in what the
/// shape already has. Each new vertex starts as a copy of one of the shape's own (so the attributes it does not set,
/// such as colours or a second UV set, stay values the shader expects), then its position, normal, tangent and UV are
/// written in the shape's own formats. Every LOD mesh of the shape is given the same triangles.
/// A spike (2026-12-20): does geometry Forge writes draw in the game? Classic shapes only (an FVTX, not the packed
/// meshlets of FSHP flag 0x10).
/// </summary>
public static class BfresGeometryWriter
{
    const int F32_2 = 0x0517, F32_3 = 0x0518, F32_4 = 0x0519;
    const int F16_2 = 0x0512, F16_4 = 0x0515;
    const int S8_4 = 0x020B, U8_4 = 0x010B, S16_2 = 0x0212, U16_2 = 0x0112, SN10 = 0x020E;

    /// <summary>A shape's place in the file and what it can hold.</summary>
    public sealed record ShapeInfo(int At, int Fvtx, int Meshes, int MeshCount, int VertexCount, IReadOnlyList<int> IndexCapacity,
        IReadOnlyList<(string Name, int Format, int Offset, int Buffer)> Attributes);

    /// <summary>The classic shapes of the file's first model, in their order.</summary>
    public static List<ShapeInfo> Shapes(byte[] file)
    {
        Check(file);
        var shapes = new List<ShapeInfo>();
        BufferBase(file);
        for (int at = 0; at + 0x68 <= file.Length; at += 8)
        {
            if (file[at] != 'F' || file[at + 1] != 'S' || file[at + 2] != 'H' || file[at + 3] != 'P') continue;
            int fvtx = (int)Bin.U64(file, at + 0x10), meshes = (int)Bin.U64(file, at + 0x18);
            int meshCount = file[at + 0x5B];
            if (fvtx <= 0 || fvtx + 0x40 > file.Length || file[fvtx] != 'F' || file[fvtx + 1] != 'V' || meshCount == 0) continue;
            var (attributes, _, _, _, count) = Vertices(file, fvtx);
            var capacity = new List<int>();
            for (int level = 0; level < meshCount; level++)
            {
                int mesh = meshes + level * 0x38;
                int sizeAt = (int)Bin.U64(file, mesh + 24);
                int width = Width((int)Bin.U32(file, mesh + 40));
                capacity.Add(sizeAt == 0 || width == 0 ? 0 : (int)Bin.U32(file, sizeAt) / width);
            }
            shapes.Add(new ShapeInfo(at, fvtx, meshes, meshCount, count, capacity, attributes));
        }
        return shapes;
    }

    /// <summary>
    /// The file with <paramref name="shape"/>'s geometry replaced by <paramref name="vertices"/> and the triangles of
    /// <paramref name="indices"/>. Throws when they do not fit, or a format of the shape is not one this writes.
    /// </summary>
    public static byte[] Replace(byte[] file, ShapeInfo shape, IReadOnlyList<WriteVertex> vertices, IReadOnlyList<int> indices)
    {
        if (vertices.Count > shape.VertexCount)
            throw new ImportException($"{vertices.Count} vertices do not fit in the shape's {shape.VertexCount}");
        if (indices.Count % 3 != 0 || indices.Any(index => index < 0 || index >= vertices.Count))
            throw new ImportException("the indices are not triangles of the vertices");
        var output = (byte[])file.Clone();
        long bufferBase = BufferBase(file);
        var (attributes, strides, sizes, offset, _) = Vertices(file, shape.Fvtx);
        int align = Bin.U16(file, shape.Fvtx + 0x56) is var a && a > 0 ? a : 1;
        // (each buffer's start, as the reader finds them: one after the other from the FVTX's offset, aligned)
        var starts = new long[strides.Length];
        long dataAt = bufferBase + offset;
        for (int i = 0; i < strides.Length; i++)
        {
            dataAt = (dataAt + align - 1) & ~(align - 1L);
            starts[i] = dataAt;
            dataAt += sizes[i];
        }
        for (int v = 0; v < vertices.Count; v++)
        {
            // (a copy of one of the shape's own vertices first: the attributes not written below keep usable values)
            for (int b = 0; b < strides.Length; b++)
                Array.Copy(file, starts[b] + (long)(v % shape.VertexCount) * strides[b], output, starts[b] + (long)v * strides[b], strides[b]);
            var vertex = vertices[v];
            foreach (var (name, format, at, buffer) in attributes)
            {
                int place = (int)(starts[buffer] + (long)v * strides[buffer] + at);
                switch (name)
                {
                    case "_p0": Encode(output, place, format, [vertex.Position.X, vertex.Position.Y, vertex.Position.Z, 1]); break;
                    case "_n0": Encode(output, place, format, [vertex.Normal.X, vertex.Normal.Y, vertex.Normal.Z, 1]); break;
                    case "_t0": Encode(output, place, format, [vertex.Tangent.X, vertex.Tangent.Y, vertex.Tangent.Z, 1]); break;
                    case "_u0": Encode(output, place, format, [vertex.Uv.U, vertex.Uv.V]); break;
                }
            }
        }
        for (int level = 0; level < shape.MeshCount; level++)
        {
            int mesh = shape.Meshes + level * 0x38;
            int format = (int)Bin.U32(file, mesh + 40), width = Width(format);
            if (indices.Count > shape.IndexCapacity[level])
                throw new ImportException($"{indices.Count} indices do not fit in LOD {level}'s {shape.IndexCapacity[level]}");
            if (width == 0 || (width == 1 && vertices.Count > 256)) throw new ImportException($"index format {format} cannot hold these");
            long start = bufferBase + Bin.U32(file, mesh + 32);
            for (int i = 0; i < indices.Count; i++)
            {
                int at = (int)(start + i * width);
                switch (width)
                {
                    case 1: output[at] = (byte)indices[i]; break;
                    case 2: BitConverter.TryWriteBytes(output.AsSpan(at, 2), (ushort)indices[i]); break;
                    default: BitConverter.TryWriteBytes(output.AsSpan(at, 4), (uint)indices[i]); break;
                }
            }
            BitConverter.TryWriteBytes(output.AsSpan(mesh + 36, 4), 3u);                 // triangles
            BitConverter.TryWriteBytes(output.AsSpan(mesh + 44, 4), (uint)indices.Count);
            BitConverter.TryWriteBytes(output.AsSpan(mesh + 48, 4), 0u);                 // first vertex
            int subAt = (int)Bin.U64(file, mesh), subCount = Bin.U16(file, mesh + 52);
            if (subAt != 0 && subCount > 0)
            {
                // (one sub-mesh of every index; any others drawn empty)
                for (int s = 0; s < subCount; s++)
                {
                    BitConverter.TryWriteBytes(output.AsSpan(subAt + s * 8, 4), 0u);
                    BitConverter.TryWriteBytes(output.AsSpan(subAt + s * 8 + 4, 4), (uint)(s == 0 ? indices.Count : 0));
                }
            }
        }
        return output;
    }

    static void Check(byte[] file)
    {
        if (file.Length < 0x100 || file[0] != 'F' || file[1] != 'R' || file[2] != 'E' || file[3] != 'S')
            throw new ImportException("not a BFRES file");
        if (((Bin.U32(file, 0x08) >> 16) & 0xFFFF) != 10) throw new ImportException("only BFRES version 10 is written");
    }

    static long BufferBase(byte[] file)
    {
        int info = (int)Bin.U64(file, 0x58 + 88);
        long buffer = info != 0 ? Bin.I64(file, info + 8) : 0;
        if ((file[0xEE] & 0x08) != 0) buffer = Bin.U32(file, 0x1C) + 288L;
        if (buffer <= 0 || buffer >= file.Length) throw new ImportException("the file's GPU buffers are not in it");
        return buffer;
    }

    static (List<(string Name, int Format, int Offset, int Buffer)> Attributes, int[] Strides, int[] Sizes, int Offset, int Count)
        Vertices(byte[] file, int fvtx)
    {
        int attrAt = (int)Bin.U64(file, fvtx + 0x08);
        int sizeAt = (int)Bin.U64(file, fvtx + 0x30);
        int strideAt = (int)Bin.U64(file, fvtx + 0x38);
        int offset = Bin.I32(file, fvtx + 0x48);
        int numAttr = file[fvtx + 0x4C], numBuf = file[fvtx + 0x4D];
        int count = (int)Bin.U32(file, fvtx + 0x50);
        var attributes = new List<(string, int, int, int)>();
        for (int i = 0; i < numAttr; i++)
        {
            int at = attrAt + i * 16;
            attributes.Add((Bin.LengthString(file, (int)Bin.U64(file, at)), (file[at + 8] << 8) | file[at + 9],
                Bin.U16(file, at + 12), Bin.U16(file, at + 14)));
        }
        var strides = new int[numBuf];
        var sizes = new int[numBuf];
        for (int i = 0; i < numBuf; i++)
        {
            strides[i] = (int)Bin.U32(file, strideAt + i * 16);
            sizes[i] = (int)Bin.U32(file, sizeAt + i * 16);
        }
        return (attributes, strides, sizes, offset, count);
    }

    static int Width(int format) => format switch { 0 => 1, 1 => 2, 2 => 4, _ => 0 };

    static void Encode(byte[] output, int at, int format, double[] values)
    {
        double V(int i) => i < values.Length ? values[i] : 0;
        switch (format)
        {
            case F32_2 or F32_3 or F32_4:
                for (int i = 0; i < (format == F32_2 ? 2 : format == F32_3 ? 3 : 4); i++)
                    BitConverter.TryWriteBytes(output.AsSpan(at + i * 4, 4), (float)V(i));
                break;
            case F16_2 or F16_4:
                for (int i = 0; i < (format == F16_2 ? 2 : 4); i++)
                    BitConverter.TryWriteBytes(output.AsSpan(at + i * 2, 2), (Half)V(i));
                break;
            case S8_4:
                for (int i = 0; i < 4; i++) output[at + i] = (byte)(sbyte)Math.Clamp(Math.Round(V(i) * 127), -127, 127);
                break;
            case U8_4:
                for (int i = 0; i < 4; i++) output[at + i] = (byte)Math.Clamp(Math.Round(V(i) * 255), 0, 255);
                break;
            case S16_2:
                for (int i = 0; i < 2; i++)
                    BitConverter.TryWriteBytes(output.AsSpan(at + i * 2, 2), (short)Math.Clamp(Math.Round(V(i) * 32767), -32767, 32767));
                break;
            case U16_2:
                for (int i = 0; i < 2; i++)
                    BitConverter.TryWriteBytes(output.AsSpan(at + i * 2, 2), (ushort)Math.Clamp(Math.Round(V(i) * 65535), 0, 65535));
                break;
            case SN10:
            {
                uint packed = 0;
                for (int i = 0; i < 3; i++)
                    packed |= ((uint)(int)Math.Clamp(Math.Round(V(i) * 511), -511, 511) & 0x3FF) << (i * 10);
                // (the top two bits: w, +1 for a tangent's handedness, as the reader leaves them)
                packed |= (uint)(Bin.U32(output, at) & 0xC0000000);
                BitConverter.TryWriteBytes(output.AsSpan(at, 4), packed);
                break;
            }
            default:
                throw new ImportException($"vertex format 0x{format:X4} is not one this writes");
        }
    }
}
