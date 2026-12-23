namespace OcarinaForge.Import;

/// <summary>A vertex to write: position (metres), normal and tangent (unit), and the first UV set.</summary>
/// <param name="Skin">The bones it moves with, as the vertex stores them (each bone's smooth-matrix slot), and their weights;
/// null keeps those of the vertex it is copied from.</param>
public readonly record struct WriteVertex(Vec3 Position, Vec3 Normal, Vec3 Tangent, Vec2 Uv,
    IReadOnlyList<(int Slot, double Weight)>? Skin = null);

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
    /// <param name="Sharing">How many shapes use its FVTX, itself among them: new vertices are theirs too.</param>
    /// <param name="SkinCount">The bone influences a vertex has (FSHP <c>+0x5A</c>): 0 for a shape drawn whole with one bone.</param>
    /// <param name="Name">The shape's name, as the model's parts are named.</param>
    public sealed record ShapeInfo(int At, int Fvtx, int Meshes, int MeshCount, int VertexCount, IReadOnlyList<int> IndexCapacity,
        IReadOnlyList<(string Name, int Format, int Offset, int Buffer)> Attributes, int Sharing = 1, int SkinCount = 0, string Name = "");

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
            int nameAt = (int)Bin.U64(file, at + 0x08);
            string name = nameAt > 0 && nameAt + 2 < file.Length ? Bin.LengthString(file, nameAt) : "";
            shapes.Add(new ShapeInfo(at, fvtx, meshes, meshCount, count, capacity, attributes, 1, file[at + 0x5A], name));
        }
        return shapes.Select(shape => shape with { Sharing = shapes.Count(other => other.Fvtx == shape.Fvtx) }).ToList();
    }

    /// <summary>
    /// The file with <paramref name="shape"/>'s geometry replaced by <paramref name="vertices"/> and the triangles of
    /// <paramref name="indices"/>. Throws when they do not fit, or a format of the shape is not one this writes.
    /// </summary>
    public static byte[] Replace(byte[] file, ShapeInfo shape, IReadOnlyList<WriteVertex> vertices, IReadOnlyList<int> indices,
        int? template = null)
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
                Array.Copy(file, starts[b] + (long)(template ?? v % shape.VertexCount) * strides[b], output, starts[b] + (long)v * strides[b], strides[b]);
            WriteAttributes(output, attributes, b => starts[b] + (long)v * strides[b], vertices[v], shape.SkinCount);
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
        Bounds(file, output, shape, vertices);
        return output;
    }

    /// <summary>
    /// The file with <paramref name="shape"/>'s geometry replaced: in place when it fits (<see cref="Replace"/>), else in
    /// new buffers the file is grown for (<see cref="Grow"/>).
    /// </summary>
    /// <param name="template">The shape's vertex each new one starts as a copy of (its bone indices and weights among
    /// what is kept), or null for the shape's own vertices in turn.</param>
    public static byte[] Write(byte[] file, ShapeInfo shape, IReadOnlyList<WriteVertex> vertices, IReadOnlyList<int> indices,
        int? template = null) =>
        vertices.Count <= shape.VertexCount && shape.IndexCapacity.All(room => indices.Count <= room)
        && (vertices.Count <= 256 || shape.IndexCapacity.Count == 0 || Width((int)Bin.U32(file, shape.Meshes + 40)) > 1)
            ? Replace(file, shape, vertices, indices, template) : Grow(file, shape, vertices, indices, template);

    /// <summary>
    /// The file with <paramref name="shape"/>'s geometry in new buffers, of any size: room is made at the end of the GPU
    /// block (the file's memory pool), and everything after it moves on. What moves is found through the relocation table:
    /// every pointer it lists at or past the insertion is moved too (the LOD meshes' and the FVTX's pointers to the area
    /// after the GPU block), and so are the table's sections after it, its own place, the header's table offset and file
    /// size, and the GPU block's size. The shape's FVTX and LOD meshes then name the new buffers (every LOD the same
    /// indices), and its bounding boxes and sphere are made of the new vertices, as the game culls a shape by them.
    /// </summary>
    public static byte[] Grow(byte[] file, ShapeInfo shape, IReadOnlyList<WriteVertex> vertices, IReadOnlyList<int> indices,
        int? template = null)
    {
        Check(file);
        if (vertices.Count == 0 || indices.Count == 0 || indices.Count % 3 != 0 || indices.Any(index => index < 0 || index >= vertices.Count))
            throw new ImportException("the indices are not triangles of the vertices");
        long bufferBase = BufferBase(file);
        int info = (int)Bin.U64(file, 0x58 + 88);
        uint gpuSize = Bin.U32(file, info + 4);
        int rlt = (int)Bin.U32(file, 0x18);
        // (a file without a relocation table, as the tests' hand-made tree, has nothing after its buffers to move: it grows
        // at its end, its GPU block to the end with it)
        bool table = rlt != 0;
        int gpuEnd = table ? checked((int)(bufferBase + gpuSize)) : file.Length;
        if (table && (rlt < gpuEnd || rlt + 0x10 > file.Length || file[rlt] != '_' || file[rlt + 1] != 'R' || file[rlt + 2] != 'L' || file[rlt + 3] != 'T'))
            throw new ImportException("the relocation table is not after the GPU block");

        var (attributes, strides, _, _, oldCount) = Vertices(file, shape.Fvtx);
        int align = Bin.U16(file, shape.Fvtx + 0x56) is var a && a > 0 ? a : 1;
        int width = vertices.Count > 65535 ? 4 : 2;
        // (the new buffers, from the GPU block's old end: the vertex buffers, each aligned, then the indices)
        var vertexAt = new int[strides.Length];
        int cursor = 0;
        for (int b = 0; b < strides.Length; b++)
        {
            cursor = (cursor + align - 1) / align * align;
            vertexAt[b] = cursor;
            cursor += strides[b] * vertices.Count;
        }
        cursor = (cursor + 0xFF) & ~0xFF;
        int indexAt = cursor;
        cursor += indices.Count * width;
        int delta = (cursor + 0xFFF) & ~0xFFF;

        var output = new byte[file.Length + delta];
        Array.Copy(file, output, gpuEnd);
        Array.Copy(file, gpuEnd, output, gpuEnd + delta, file.Length - gpuEnd);
        int Moved(int at) => at >= gpuEnd ? at + delta : at;

        // (the pointers the relocation table lists: where each is, and what it names, moved past the insertion)
        int sections = table ? Bin.I32(file, rlt + 8) : 0;
        int entriesAt = rlt + 0x10 + sections * 0x18, entries = 0;
        for (int s = 0; s < sections; s++)
        {
            int at = rlt + 0x10 + s * 0x18, newAt = at + delta;
            uint position = Bin.U32(file, at + 8), size = Bin.U32(file, at + 12);
            if (position >= gpuEnd) BitConverter.TryWriteBytes(output.AsSpan(newAt + 8, 4), position + (uint)delta);
            else if (position + size == gpuEnd && size > 0) BitConverter.TryWriteBytes(output.AsSpan(newAt + 12, 4), size + (uint)delta);
            entries += Bin.I32(file, at + 20);
        }
        for (int e = 0; e < entries; e++)
        {
            int at = entriesAt + e * 8;
            int position = (int)Bin.U32(file, at), structs = Bin.U16(file, at + 4), pointers = file[at + 6], padding = file[at + 7];
            if (position >= gpuEnd) BitConverter.TryWriteBytes(output.AsSpan(at + delta, 4), (uint)(position + delta));
            for (int s = 0; s < structs; s++)
                for (int p = 0; p < pointers; p++)
                {
                    int slot = Moved(position + (s * (pointers + padding) + p) * 8);
                    long value = Bin.I64(output, slot);
                    if (value >= gpuEnd) BitConverter.TryWriteBytes(output.AsSpan(slot, 8), value + delta);
                }
        }
        if (table)
        {
            BitConverter.TryWriteBytes(output.AsSpan(rlt + delta + 4, 4), (uint)(rlt + delta));
            BitConverter.TryWriteBytes(output.AsSpan(0x18, 4), (uint)(rlt + delta));
        }
        BitConverter.TryWriteBytes(output.AsSpan(0x1C, 4), (uint)output.Length);
        BitConverter.TryWriteBytes(output.AsSpan(info + 4, 4), table ? gpuSize + (uint)delta : (uint)(output.Length - bufferBase));

        // (the vertices: each a copy of one of the shape's own, then its own position, normal, tangent and UV)
        var (_, _, oldSizes, oldOffset, _) = Vertices(file, shape.Fvtx);
        var oldStarts = new long[strides.Length];
        long dataAt = bufferBase + oldOffset;
        for (int b = 0; b < strides.Length; b++)
        {
            dataAt = (dataAt + align - 1) & ~(align - 1L);
            oldStarts[b] = dataAt;
            dataAt += oldSizes[b];
        }
        for (int v = 0; v < vertices.Count; v++)
        {
            for (int b = 0; b < strides.Length; b++)
                Array.Copy(file, oldStarts[b] + (long)(template ?? v % oldCount) * strides[b], output, gpuEnd + vertexAt[b] + (long)v * strides[b], strides[b]);
            WriteAttributes(output, attributes, b => gpuEnd + vertexAt[b] + v * strides[b], vertices[v], shape.SkinCount);
        }
        for (int i = 0; i < indices.Count; i++)
        {
            int at = gpuEnd + indexAt + i * width;
            if (width == 2) BitConverter.TryWriteBytes(output.AsSpan(at, 2), (ushort)indices[i]);
            else BitConverter.TryWriteBytes(output.AsSpan(at, 4), (uint)indices[i]);
        }

        // (the FVTX: its first buffer's offset in the GPU block, each buffer's size, the vertex count)
        int relative = gpuEnd - (int)bufferBase;
        BitConverter.TryWriteBytes(output.AsSpan(shape.Fvtx + 0x48, 4), relative + vertexAt[0]);
        int sizeAt = (int)Bin.U64(file, shape.Fvtx + 0x30);
        for (int b = 0; b < strides.Length; b++)
            BitConverter.TryWriteBytes(output.AsSpan(sizeAt + b * 16, 4), (uint)(strides[b] * vertices.Count));
        BitConverter.TryWriteBytes(output.AsSpan(shape.Fvtx + 0x50, 4), (uint)vertices.Count);

        // (each LOD mesh: the one index buffer, its size, one sub-mesh of all of it)
        for (int level = 0; level < shape.MeshCount; level++)
        {
            int mesh = shape.Meshes + level * 0x38;
            BitConverter.TryWriteBytes(output.AsSpan(mesh + 32, 4), (uint)(relative + indexAt));
            BitConverter.TryWriteBytes(output.AsSpan(mesh + 36, 4), 3u);
            BitConverter.TryWriteBytes(output.AsSpan(mesh + 40, 4), width == 2 ? 1u : 2u);
            BitConverter.TryWriteBytes(output.AsSpan(mesh + 44, 4), (uint)indices.Count);
            BitConverter.TryWriteBytes(output.AsSpan(mesh + 48, 4), 0u);
            int indexSizeAt = (int)Bin.U64(file, mesh + 24);
            if (indexSizeAt != 0) BitConverter.TryWriteBytes(output.AsSpan(indexSizeAt, 4), (uint)(indices.Count * width));
            int subAt = (int)Bin.U64(file, mesh), subCount = Bin.U16(file, mesh + 52);
            for (int s = 0; s < subCount && subAt != 0; s++)
            {
                BitConverter.TryWriteBytes(output.AsSpan(subAt + s * 8, 4), 0u);
                BitConverter.TryWriteBytes(output.AsSpan(subAt + s * 8 + 4, 4), (uint)(s == 0 ? indices.Count : 0));
            }
        }
        Bounds(file, output, shape, vertices);
        return output;
    }

    /// <summary>
    /// The shape's bounding boxes (a centre and a half size each, one a sub-mesh and one a LOD) and its bounding sphere,
    /// made of <paramref name="vertices"/>: the game culls a shape by them.
    /// </summary>
    static void Bounds(byte[] file, byte[] output, ShapeInfo shape, IReadOnlyList<WriteVertex> vertices)
    {
        int boxes = 0;
        for (int level = 0; level < shape.MeshCount; level++)
            boxes += Bin.U16(file, shape.Meshes + level * 0x38 + 52) + 1;
        double minX = vertices.Min(v => v.Position.X), maxX = vertices.Max(v => v.Position.X);
        double minY = vertices.Min(v => v.Position.Y), maxY = vertices.Max(v => v.Position.Y);
        double minZ = vertices.Min(v => v.Position.Z), maxZ = vertices.Max(v => v.Position.Z);
        float[] box = [(float)((minX + maxX) / 2), (float)((minY + maxY) / 2), (float)((minZ + maxZ) / 2),
            (float)((maxX - minX) / 2), (float)((maxY - minY) / 2), (float)((maxZ - minZ) / 2)];
        int boxesAt = (int)Bin.U64(file, shape.At + 0x38), sphereAt = (int)Bin.U64(file, shape.At + 0x40);
        for (int i = 0; i < boxes && boxesAt != 0; i++)
            for (int k = 0; k < 6; k++) BitConverter.TryWriteBytes(output.AsSpan(boxesAt + i * 24 + k * 4, 4), box[k]);
        if (sphereAt != 0)
        {
            double radius = vertices.Max(v => Math.Sqrt(Math.Pow(v.Position.X - box[0], 2) + Math.Pow(v.Position.Y - box[1], 2)
                + Math.Pow(v.Position.Z - box[2], 2)));
            float[] sphere = [box[0], box[1], box[2], (float)radius];
            for (int k = 0; k < 4; k++) BitConverter.TryWriteBytes(output.AsSpan(sphereAt + k * 4, 4), sphere[k]);
        }
    }

    /// <summary>
    /// The file with <paramref name="shape"/> drawn empty: each LOD one triangle of its first vertex three times, which
    /// covers no pixel. Its vertices are not changed, so a shape sharing them, or the game's cloth reading them, is not either.
    /// </summary>
    public static byte[] Empty(byte[] file, ShapeInfo shape)
    {
        Check(file);
        var output = (byte[])file.Clone();
        long bufferBase = BufferBase(file);
        for (int level = 0; level < shape.MeshCount; level++)
        {
            int mesh = shape.Meshes + level * 0x38;
            int width = Width((int)Bin.U32(file, mesh + 40));
            if (width == 0 || shape.IndexCapacity[level] < 3) throw new ImportException($"LOD {level} has no room for a triangle");
            long start = bufferBase + Bin.U32(file, mesh + 32);
            Array.Clear(output, (int)start, 3 * width);
            BitConverter.TryWriteBytes(output.AsSpan(mesh + 36, 4), 3u);
            BitConverter.TryWriteBytes(output.AsSpan(mesh + 44, 4), 3u);
            int subAt = (int)Bin.U64(file, mesh), subCount = Bin.U16(file, mesh + 52);
            for (int s = 0; s < subCount && subAt != 0; s++)
            {
                BitConverter.TryWriteBytes(output.AsSpan(subAt + s * 8, 4), 0u);
                BitConverter.TryWriteBytes(output.AsSpan(subAt + s * 8 + 4, 4), (uint)(s == 0 ? 3 : 0));
            }
        }
        return output;
    }

    /// <summary>
    /// The vertices of <paramref name="shape"/> that ride wholly on one bone (the first weight full, the others none):
    /// for each bone index stored, how many and the first. New vertices copied from one keep its bone index and weights
    /// as the game stores them, so they move with that bone however the game maps an index to a bone. A shape with no
    /// influences (<see cref="ShapeInfo.SkinCount"/> 0) is drawn whole with its own bone: one entry, index -1, its first vertex.
    /// </summary>
    public static List<(int Index, int Count, int First)> OneBoneVertices(byte[] file, ShapeInfo shape)
    {
        if (shape.SkinCount == 0) return shape.VertexCount > 0 ? [(-1, shape.VertexCount, 0)] : [];
        var (attributes, strides, sizes, offset, count) = Vertices(file, shape.Fvtx);
        var index = attributes.FirstOrDefault(item => item.Name == "_i0");
        var weight = attributes.FirstOrDefault(item => item.Name == "_w0");
        var moreWeight = attributes.FirstOrDefault(item => item.Name == "_w1");
        // (one bone a vertex: the shape stores its index and no weight)
        bool single = shape.SkinCount == 1;
        if (index.Name is null || (!single && weight.Name is null)) return [];
        int align = Bin.U16(file, shape.Fvtx + 0x56) is var a && a > 0 ? a : 1;
        var starts = new long[strides.Length];
        long dataAt = BufferBase(file) + offset;
        for (int i = 0; i < strides.Length; i++)
        {
            dataAt = (dataAt + align - 1) & ~(align - 1L);
            starts[i] = dataAt;
            dataAt += sizes[i];
        }
        int indexWidth = (index.Format & 0xFF) is 0x0A or 0x12 or 0x15 ? 2 : 1;
        bool Full(int format, long at, bool first)
        {
            // (unsigned normalized weights: 8 bits, U8_4, or 16, U16_4)
            int width = (format & 0xFF) is 0x12 or 0x15 or 0x0A ? 2 : 1;
            int lanes = (format & 0xFF) switch { 0x02 or 0x0A => 1, 0x09 or 0x12 => 2, _ => 4 };
            int max = width == 1 ? 0xFF : 0xFFFF;
            for (int lane = 0; lane < lanes; lane++)
            {
                int value = width == 1 ? file[at + lane] : Bin.U16(file, (int)(at + lane * 2));
                if (value != (first && lane == 0 ? max : 0)) return false;
            }
            return true;
        }
        var byBone = new Dictionary<int, (int Count, int First)>();
        for (int v = 0; v < count; v++)
        {
            if (!single && !Full(weight.Format, starts[weight.Buffer] + (long)v * strides[weight.Buffer] + weight.Offset, true)) continue;
            if (!single && moreWeight.Name is not null
                && !Full(moreWeight.Format, starts[moreWeight.Buffer] + (long)v * strides[moreWeight.Buffer] + moreWeight.Offset, false))
                continue;
            long i = starts[index.Buffer] + (long)v * strides[index.Buffer] + index.Offset;
            int bone = indexWidth == 1 ? file[i] : Bin.U16(file, (int)i);
            byBone[bone] = byBone.TryGetValue(bone, out var had) ? (had.Count + 1, had.First) : (1, v);
        }
        return byBone.Select(pair => (pair.Key, pair.Value.Count, pair.Value.First)).OrderBy(item => item.First).ToList();
    }

    static void WriteAttributes(byte[] output, IReadOnlyList<(string Name, int Format, int Offset, int Buffer)> attributes,
        Func<int, long> vertexStart, WriteVertex vertex, int skinCount)
    {
        foreach (var (name, format, at, buffer) in attributes)
        {
            int place = (int)(vertexStart(buffer) + at);
            switch (name)
            {
                case "_p0": Encode(output, place, format, [vertex.Position.X, vertex.Position.Y, vertex.Position.Z, 1]); break;
                case "_n0": Encode(output, place, format, [vertex.Normal.X, vertex.Normal.Y, vertex.Normal.Z, 1]); break;
                case "_t0": Encode(output, place, format, [vertex.Tangent.X, vertex.Tangent.Y, vertex.Tangent.Z, 1]); break;
                case "_u0": Encode(output, place, format, [vertex.Uv.U, vertex.Uv.V]); break;
            }
        }
        if (vertex.Skin is { } skin) WriteSkin(output, attributes, vertexStart, skin, skinCount);
    }

    /// <summary>
    /// A vertex's bones and weights in <c>_i0</c>/<c>_w0</c> (the first four) and <c>_i1</c>/<c>_w1</c> (the next four):
    /// the heaviest <paramref name="skinCount"/>, their weights made to sum to the format's whole exactly, the lanes left
    /// over bone 0 with no weight.
    /// </summary>
    static void WriteSkin(byte[] output, IReadOnlyList<(string Name, int Format, int Offset, int Buffer)> attributes,
        Func<int, long> vertexStart, IReadOnlyList<(int Slot, double Weight)> skin, int skinCount)
    {
        (string Name, int Format, int Offset, int Buffer)? Find(string name) =>
            attributes.Any(item => item.Name == name) ? attributes.First(item => item.Name == name) : null;
        var index0 = Find("_i0");
        var weight0 = Find("_w0");
        if (skinCount < 2 || index0 is null || weight0 is null)
            throw new ImportException("the shape stores no bone weights: a skinned mesh needs a part of two or more influences");
        var chosen = skin.Where(item => item.Weight > 0).OrderByDescending(item => item.Weight).Take(Math.Min(skinCount, 8)).ToList();
        if (chosen.Count == 0) throw new ImportException("a vertex has no bone weight");
        var sets = new[] { (index0.Value, weight0.Value), (Find("_i1"), Find("_w1")) is ({ } i1, { } w1) ? (i1, w1) : default };
        if (chosen.Count > 4 && sets[1].Item1.Name is null) chosen = chosen.Take(4).ToList();
        int weightWidth = Lanes(weight0.Value.Format).Width;
        int whole = weightWidth == 1 ? 0xFF : 0xFFFF;
        // (whole parts by largest remainder: the stored weights sum to exactly the whole)
        double total = chosen.Sum(item => item.Weight);
        var exact = chosen.Select(item => item.Weight / total * whole).ToArray();
        var stored = exact.Select(value => (int)Math.Floor(value)).ToArray();
        foreach (int i in Enumerable.Range(0, stored.Length).OrderByDescending(i => exact[i] - stored[i]).Take(whole - stored.Sum()))
            stored[i]++;
        for (int set = 0; set < 2; set++)
        {
            var (index, weight) = sets[set];
            if (index.Name is null || weight.Name is null) continue;
            var (indexLanes, indexWidth) = Lanes(index.Format);
            var (weightLanes, width) = Lanes(weight.Format);
            long indexAt = vertexStart(index.Buffer) + index.Offset, weightAt = vertexStart(weight.Buffer) + weight.Offset;
            for (int lane = 0; lane < Math.Max(indexLanes, weightLanes); lane++)
            {
                int k = set * 4 + lane;
                int slot = k < chosen.Count ? chosen[k].Slot : 0, value = k < chosen.Count ? stored[k] : 0;
                if (k < chosen.Count && (lane >= indexLanes || lane >= weightLanes))
                    throw new ImportException($"the shape stores {indexLanes} bones a set, not {chosen.Count}");
                if (slot < 0 || slot > (indexWidth == 1 ? 0xFF : 0xFFFF)) throw new ImportException($"bone slot {slot} does not fit the shape's format");
                if (lane < indexLanes)
                {
                    if (indexWidth == 1) output[indexAt + lane] = (byte)slot;
                    else BitConverter.TryWriteBytes(output.AsSpan((int)(indexAt + lane * 2), 2), (ushort)slot);
                }
                if (lane < weightLanes)
                {
                    if (width == 1) output[weightAt + lane] = (byte)value;
                    else BitConverter.TryWriteBytes(output.AsSpan((int)(weightAt + lane * 2), 2), (ushort)value);
                }
            }
        }
    }

    /// <summary>An integer attribute's lanes and their width in bytes: 8 bits (1, 2 or 4 lanes) or 16 bits (1, 2 or 4).</summary>
    static (int Lanes, int Width) Lanes(int format) => (format & 0xFF) switch
    {
        0x02 => (1, 1), 0x09 => (2, 1), 0x0B => (4, 1),
        0x0A => (1, 2), 0x12 => (2, 2), 0x15 => (4, 2),
        _ => throw new ImportException($"bone format 0x{format:X4} is not one this writes"),
    };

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
