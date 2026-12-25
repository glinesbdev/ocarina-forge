using System.Buffers.Binary;
using System.Numerics;

namespace OcarinaForge.Import;

/// <summary>
/// A map's volume stats (<c>Phive/VolumeStats/**/*.bpvsts</c>, decompressed): the game's record of what fills the space
/// near its geometry, water among it. The space is a grid of 250 m cells, each a sparse octree whose nodes are stored
/// only where something changes; records are kept for the nodes 3.9 m, 1.95 m and 0.98 m across. This class holds those
/// records as blocks, one for each 3.9 m node, keyed by where the block is in the world, so blocks can be moved,
/// copied between files and written back. <c>docs/formats/water-and-volumes.md</c>, "Volume stats", has the layout.
/// </summary>
/// <remarks>
/// What most bits of a record mean is not known. A record is kept as it is read and written back unchanged. The one
/// field known is <see cref="Flags"/>.
/// </remarks>
public sealed class VolumeStatsFile
{
    const int HeaderLength = 0x40, OriginAt = 0x14, CountsAt = 0x20, WidthsAt = 0x2F;
    static readonly byte[] Magic = "Phive\0"u8.ToArray();

    /// <summary>The size of a cell, in metres, and the depth of a block in a cell's tree.</summary>
    public const int CellSize = 250, BlockDepth = 6;

    /// <summary>How many blocks a cell is across.</summary>
    public const int BlocksPerCell = 1 << BlockDepth;

    /// <summary>The size of a block, of its eight parts, and of a leaf, in metres.</summary>
    public const double BlockSize = (double)CellSize / BlocksPerCell, PartSize = BlockSize / 2, LeafSize = BlockSize / 4;

    /// <summary>The flag bit for water, in the 6-bit flags every record carries.</summary>
    public const int Water = 4;

    readonly byte[] _header;

    /// <summary>The blocks, keyed by their place in the world in blocks: x 3 is 11.72 m to 15.63 m.</summary>
    public SortedDictionary<(int X, int Y, int Z), Block> Blocks { get; } = new(Comparer<(int X, int Y, int Z)>.Default);

    VolumeStatsFile(byte[] header) => _header = header;

    /// <summary>Where the grid starts, in metres. Always a multiple of a cell.</summary>
    public (int X, int Y, int Z) Origin
    {
        get => (BinaryPrimitives.ReadInt32LittleEndian(_header.AsSpan(OriginAt)),
            BinaryPrimitives.ReadInt32LittleEndian(_header.AsSpan(OriginAt + 4)),
            BinaryPrimitives.ReadInt32LittleEndian(_header.AsSpan(OriginAt + 8)));
        set
        {
            if (value.X % CellSize != 0 || value.Y % CellSize != 0 || value.Z % CellSize != 0)
                throw new ArgumentException($"a grid starts on a multiple of {CellSize} m");
            BinaryPrimitives.WriteInt32LittleEndian(_header.AsSpan(OriginAt), value.X);
            BinaryPrimitives.WriteInt32LittleEndian(_header.AsSpan(OriginAt + 4), value.Y);
            BinaryPrimitives.WriteInt32LittleEndian(_header.AsSpan(OriginAt + 8), value.Z);
        }
    }

    /// <summary>How many cells the grid has along each axis.</summary>
    public (int X, int Y, int Z) Cells
    {
        get => ((int)BinaryPrimitives.ReadUInt32LittleEndian(_header.AsSpan(CountsAt)),
            (int)BinaryPrimitives.ReadUInt32LittleEndian(_header.AsSpan(CountsAt + 4)),
            (int)BinaryPrimitives.ReadUInt32LittleEndian(_header.AsSpan(CountsAt + 8)));
        set
        {
            if (value.X < 1 || value.Y < 1 || value.Z < 1) throw new ArgumentException("a grid has at least one cell");
            BinaryPrimitives.WriteUInt32LittleEndian(_header.AsSpan(CountsAt), (uint)value.X);
            BinaryPrimitives.WriteUInt32LittleEndian(_header.AsSpan(CountsAt + 4), (uint)value.Y);
            BinaryPrimitives.WriteUInt32LittleEndian(_header.AsSpan(CountsAt + 8), (uint)value.Z);
        }
    }

    /// <summary>The bits of a record for a block, a part, and a leaf. Set by the file and the same for all of them.</summary>
    public (int Block, int Part, int Leaf) Widths =>
        (_header[WidthsAt + BlockDepth - 1], _header[WidthsAt + BlockDepth], _header[WidthsAt + BlockDepth + 1]);

    /// <summary>A 3.9 m node and what is below it.</summary>
    /// <param name="Parts">The 1.95 m nodes stored inside it, by octant: bit 1 is +x, 2 is +y, 4 is +z.</param>
    public sealed record Block(BigInteger Record, SortedDictionary<int, Part> Parts);

    /// <summary>A 1.95 m node and the 0.98 m leaves stored inside it, by octant.</summary>
    public sealed record Part(BigInteger Record, SortedDictionary<int, BigInteger> Leaves);

    /// <summary>The 6 flag bits of a record <paramref name="width"/> bits long.</summary>
    /// <remarks>
    /// They are the top six bits in the files known, except the 7-bit leaves and 48-bit blocks (the lowest six) and the
    /// 244-bit leaves (six bits below the top one). A parent's flags are the OR of its children's.
    /// </remarks>
    public static int Flags(BigInteger record, int width) => width switch
    {
        <= 7 or 48 => (int)(record & 63),
        244 => (int)((record >> 237) & 63),
        _ => (int)((record >> (width - 6)) & 63),
    };

    /// <summary>A block's place in the world, in blocks, from a point in metres.</summary>
    public static (int X, int Y, int Z) BlockAt(double x, double y, double z) =>
        ((int)Math.Floor(x / BlockSize), (int)Math.Floor(y / BlockSize), (int)Math.Floor(z / BlockSize));

    /// <summary>An empty file laid out like <paramref name="template"/>: the same record widths, no blocks.</summary>
    public static VolumeStatsFile Like(VolumeStatsFile template) => new((byte[])template._header.Clone());

    /// <summary>
    /// An empty file with records of these widths, and the four bytes the game's files end their header with (field
    /// widths inside the records, it seems; 5, 1, 2, 44 with the narrowest records, Hyrule Field's water tiles).
    /// </summary>
    public static VolumeStatsFile Create((int X, int Y, int Z) origin, (int X, int Y, int Z) cells,
        (int Block, int Part, int Leaf) widths, byte[] tail)
    {
        if (tail.Length != 4) throw new ArgumentException("the header ends with four bytes");
        var header = new byte[HeaderLength];
        Magic.CopyTo(header, 0);
        header[6] = 1;
        header[0x0C] = 0x14;
        header[0x2C] = header[0x2D] = header[0x2E] = 3;
        header[WidthsAt + BlockDepth - 1] = checked((byte)widths.Block);
        header[WidthsAt + BlockDepth] = checked((byte)widths.Part);
        header[WidthsAt + BlockDepth + 1] = checked((byte)widths.Leaf);
        tail.CopyTo(header, 0x3C);
        return new VolumeStatsFile(header) { Origin = origin, Cells = cells };
    }

    public static VolumeStatsFile Read(byte[] data)
    {
        if (data.Length < HeaderLength + Magic.Length || !data.AsSpan(0, Magic.Length).SequenceEqual(Magic)
            || !data.AsSpan(data.Length - Magic.Length).SequenceEqual(Magic))
            throw new ImportException("this is not a volume stats file (no Phive header and footer)");
        var file = new VolumeStatsFile(data[..HeaderLength]);
        for (int depth = 1; depth < BlockDepth; depth++)
            if (data[WidthsAt + depth - 1] != 0)
                throw new ImportException($"volume stats with records at depth {depth} are not known");
        var (ox, oy, oz) = file.Origin;
        if (ox % CellSize != 0 || oy % CellSize != 0 || oz % CellSize != 0)
            throw new ImportException($"volume stats grid starts at ({ox}, {oy}, {oz}), not on a cell");
        var (nx, ny, nz) = file.Cells;
        var (bw, pw, lw) = file.Widths;
        int at = HeaderLength;
        for (int cell = 0; cell < nx * ny * nz; cell++)
        {
            int treeBytes = I32(data, at);
            at += 4;
            int treeStart = at;
            var levels = new uint[BlockDepth + 2][];
            for (int depth = 0; depth < levels.Length; depth++)
            {
                int count = I32(data, at);
                if (count < 0 || at + 4 + 4L * count > data.Length)
                    throw new ImportException($"volume stats cell {cell} level {depth} runs past the file");
                levels[depth] = new uint[count];
                for (int i = 0; i < count; i++) levels[depth][i] = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(at + 4 + 4 * i));
                at += 4 + 4 * count;
            }
            if (at - treeStart != treeBytes)
                throw new ImportException($"volume stats cell {cell} says its tree is {treeBytes} bytes, not {at - treeStart}");
            var sections = new byte[BlockDepth + 2][];
            for (int k = 0; k < sections.Length; k++)
            {
                int size = I32(data, at);
                if (size < 0 || at + 4L + size > data.Length)
                    throw new ImportException($"volume stats cell {cell} section {k} runs past the file");
                sections[k] = data[(at + 4)..(at + 4 + size)];
                at += 4 + size;
            }

            // Walk the masks down to the blocks, checking each level's ranks and counts.
            var corner = (X: ox / CellSize * BlocksPerCell + cell / (nz * ny) * BlocksPerCell,
                Y: oy / CellSize * BlocksPerCell + cell / nz % ny * BlocksPerCell,
                Z: oz / CellSize * BlocksPerCell + cell % nz * BlocksPerCell);
            var nodes = new List<(int X, int Y, int Z)>();
            if (levels[0].Length > 1) throw new ImportException($"volume stats cell {cell} has {levels[0].Length} roots");
            if (levels[0].Length == 1) nodes.Add((0, 0, 0));
            for (int depth = 0; depth < BlockDepth; depth++)
            {
                if (levels[depth].Length != nodes.Count)
                    throw new ImportException($"volume stats cell {cell} level {depth} has {levels[depth].Length} "
                        + $"masks for {nodes.Count} nodes");
                var next = new List<(int X, int Y, int Z)>();
                Children(levels[depth], nodes, next, cell, depth);
                nodes = next;
            }
            if (levels[BlockDepth].Length != nodes.Count)
                throw new ImportException($"volume stats cell {cell} has {levels[BlockDepth].Length} block masks for "
                    + $"{nodes.Count} blocks");
            int parts = CheckRanks(levels[BlockDepth], cell, BlockDepth);
            if (levels[BlockDepth + 1].Length != parts)
                throw new ImportException($"volume stats cell {cell} has {levels[BlockDepth + 1].Length} part masks for "
                    + $"{parts} parts");
            int leaves = CheckRanks(levels[BlockDepth + 1], cell, BlockDepth + 1);
            for (int k = 0; k < BlockDepth - 1; k++)
                if (sections[k].Length != 0)
                    throw new ImportException($"volume stats cell {cell} has records at depth {k + 1}");
            var blockRecords = new BitReader(sections[BlockDepth - 1], bw, nodes.Count, cell);
            var partRecords = new BitReader(sections[BlockDepth], pw, parts, cell);
            var leafRecords = new BitReader(sections[BlockDepth + 1], lw, leaves, cell);
            int partIndex = 0;
            for (int i = 0; i < nodes.Count; i++)
            {
                var block = new Block(blockRecords.Next(), new SortedDictionary<int, Part>());
                uint mask = levels[BlockDepth][i] & 0xFF;
                for (int octant = 0; octant < 8; octant++)
                {
                    if ((mask >> octant & 1) == 0) continue;
                    var part = new Part(partRecords.Next(), new SortedDictionary<int, BigInteger>());
                    uint leafMask = levels[BlockDepth + 1][partIndex++] & 0xFF;
                    for (int leaf = 0; leaf < 8; leaf++)
                        if ((leafMask >> leaf & 1) != 0) part.Leaves[leaf] = leafRecords.Next();
                    block.Parts[octant] = part;
                }
                var (x, y, z) = nodes[i];
                if (!file.Blocks.TryAdd((corner.X + x, corner.Y + y, corner.Z + z), block))
                    throw new ImportException($"volume stats cell {cell} holds a block twice");
            }
        }
        if (at != data.Length - Magic.Length)
            throw new ImportException($"volume stats end at 0x{at:X}, not at the footer (0x{data.Length - Magic.Length:X})");
        return file;
    }

    static void Children(uint[] masks, List<(int X, int Y, int Z)> nodes, List<(int X, int Y, int Z)> next, int cell,
        int depth)
    {
        int rank = 0;
        for (int i = 0; i < masks.Length; i++)
        {
            if (masks[i] >> 8 != rank)
                throw new ImportException($"volume stats cell {cell} level {depth} node {i} has rank {masks[i] >> 8}, "
                    + $"not {rank}");
            var (x, y, z) = nodes[i];
            for (int octant = 0; octant < 8; octant++)
                if ((masks[i] >> octant & 1) != 0)
                    next.Add((x * 2 + (octant & 1), y * 2 + (octant >> 1 & 1), z * 2 + (octant >> 2 & 1)));
            rank += BitOperations.PopCount(masks[i] & 0xFF);
        }
    }

    static int CheckRanks(uint[] masks, int cell, int depth)
    {
        int rank = 0;
        for (int i = 0; i < masks.Length; i++)
        {
            if (masks[i] >> 8 != rank)
                throw new ImportException($"volume stats cell {cell} level {depth} node {i} has rank {masks[i] >> 8}, "
                    + $"not {rank}");
            rank += BitOperations.PopCount(masks[i] & 0xFF);
        }
        return rank;
    }

    /// <summary>The file, with every block in the cell that holds it. A block outside the grid is refused.</summary>
    public byte[] Write()
    {
        var (ox, oy, oz) = Origin;
        var (nx, ny, nz) = Cells;
        var (bw, pw, lw) = Widths;
        int baseX = ox / CellSize * BlocksPerCell, baseY = oy / CellSize * BlocksPerCell, baseZ = oz / CellSize * BlocksPerCell;
        var byCell = new List<(long Order, (int X, int Y, int Z) Local, Block Block)>[nx * ny * nz];
        foreach (var ((x, y, z), block) in Blocks)
        {
            int lx = x - baseX, ly = y - baseY, lz = z - baseZ;
            int cx = lx >> BlockDepth, cy = ly >> BlockDepth, cz = lz >> BlockDepth;
            if (lx < 0 || ly < 0 || lz < 0 || cx >= nx || cy >= ny || cz >= nz)
                throw new InvalidOperationException($"block ({x}, {y}, {z}) is outside the volume stats grid");
            var local = (lx & (BlocksPerCell - 1), ly & (BlocksPerCell - 1), lz & (BlocksPerCell - 1));
            (byCell[cz + nz * (cy + ny * cx)] ??= []).Add((Order(local), local, block));
        }
        using var output = new MemoryStream();
        output.Write(_header);
        var word = new byte[4];
        void Put(int value)
        {
            BinaryPrimitives.WriteInt32LittleEndian(word, value);
            output.Write(word);
        }
        foreach (var held in byCell)
        {
            var blocks = (held ?? []).OrderBy(entry => entry.Order).ToList();
            var levels = new List<uint>[BlockDepth + 2];
            for (int depth = 0; depth < levels.Length; depth++) levels[depth] = [];
            // Depths 0 to 5: each node is a prefix of the blocks' paths, in path order.
            for (int depth = 0; depth < BlockDepth && blocks.Count > 0; depth++)
            {
                int shift = 3 * (BlockDepth - depth);
                for (int i = 0; i < blocks.Count;)
                {
                    long prefix = blocks[i].Order >> shift;
                    uint mask = 0;
                    for (; i < blocks.Count && blocks[i].Order >> shift == prefix; i++)
                        mask |= 1u << (int)(blocks[i].Order >> (shift - 3) & 7);
                    levels[depth].Add(mask);
                }
            }
            foreach (var (_, _, block) in blocks)
            {
                levels[BlockDepth].Add(Mask(block.Parts.Keys));
                foreach (var part in block.Parts.Values) levels[BlockDepth + 1].Add(Mask(part.Leaves.Keys));
            }
            Put(32 + 4 * levels.Sum(level => level.Count));
            foreach (var level in levels)
            {
                Put(level.Count);
                int rank = 0;
                foreach (uint mask in level)
                {
                    Put((int)((uint)rank << 8 | mask));
                    rank += BitOperations.PopCount(mask);
                }
            }
            for (int k = 0; k < BlockDepth - 1; k++) Put(0);
            byte[][] sections =
            [
                Pack(blocks.Select(entry => entry.Block.Record), bw),
                Pack(blocks.SelectMany(entry => entry.Block.Parts.Values).Select(part => part.Record), pw),
                Pack(blocks.SelectMany(entry => entry.Block.Parts.Values).SelectMany(part => part.Leaves.Values), lw),
            ];
            foreach (byte[] section in sections)
            {
                Put(section.Length);
                output.Write(section);
            }
        }
        output.Write(Magic);
        return output.ToArray();
    }

    /// <summary>A block's place in its cell's tree: one octant digit for each depth, the first the highest.</summary>
    static long Order((int X, int Y, int Z) local)
    {
        long order = 0;
        for (int depth = BlockDepth - 1; depth >= 0; depth--)
            order = order << 3 | (long)((local.X >> depth & 1) | (local.Y >> depth & 1) << 1 | (local.Z >> depth & 1) << 2);
        return order;
    }

    static uint Mask(IEnumerable<int> octants) => octants.Aggregate(0u, (mask, octant) => mask | 1u << octant);

    static byte[] Pack(IEnumerable<BigInteger> records, int width)
    {
        var all = records.ToList();
        var bytes = new byte[(all.Count * (long)width + 7) / 8];
        var limit = BigInteger.One << width;
        long bit = 0;
        foreach (var record in all)
        {
            if (record.Sign < 0 || record >= limit) throw new InvalidOperationException($"a record is wider than {width} bits");
            // Its bytes, moved up to the bit it starts on and ORed in.
            byte[] value = (record << (int)(bit % 8)).ToByteArray(isUnsigned: true, isBigEndian: false);
            long at = bit / 8;
            for (int i = 0; i < value.Length && at + i < bytes.Length; i++) bytes[at + i] |= value[i];
            bit += width;
        }
        return bytes;
    }

    sealed class BitReader
    {
        readonly byte[] _data;
        readonly int _width;
        readonly BigInteger _mask;
        long _bit;

        public BitReader(byte[] data, int width, int count, int cell)
        {
            if (data.Length != (count * (long)width + 7) / 8)
                throw new ImportException($"volume stats cell {cell} has {data.Length} bytes for {count} records of "
                    + $"{width} bits");
            (_data, _width, _mask) = (data, width, (BigInteger.One << width) - 1);
        }

        public BigInteger Next()
        {
            long first = _bit / 8, end = Math.Min(_data.Length, (_bit + _width + 7) / 8);
            var value = new BigInteger(_data.AsSpan((int)first, (int)(end - first)), isUnsigned: true, isBigEndian: false);
            value = (value >> (int)(_bit % 8)) & _mask;
            _bit += _width;
            return value;
        }
    }

    static int I32(byte[] data, int at)
    {
        if (at < 0 || at + 4 > data.Length) throw new ImportException($"volume stats run past the file at 0x{at:X}");
        return BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(at));
    }
}
