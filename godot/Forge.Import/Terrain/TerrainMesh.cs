namespace OcarinaForge.Import;

/// <summary>
/// TerrainArc height meshes:
/// TSCB scale, tile table, TARB/zstd <c>.hght</c>, 257×257 float samples and two more on every side.
/// Material atlases are not decoded.
/// </summary>
public static class TerrainMesh
{
    /// <summary>Added to a map's version when its terrain mesh is baked onto the ground, for how that mesh is made.</summary>
    public const string BakedVersion = "baked-terrain-mesh-4";

    public const int Size = 257;
    const int HeightLog2 = 4;
    /// <summary>A stored grid goes this many samples past its tile on every side, over the tiles around it.</summary>
    const int Border = 2;
    const int Stored = Size + 2 * Border - 1;
    const double ClipPad = 200;
    const double NearM = 70;
    const double MidM = 180;
    const double SkirtM = 4;
    const double BakedVertexSpacing = 2;
    /// <summary>A square beside a hole that falls more than this many times its width has a corner whose height means nothing.</summary>
    const double RimFall = 10;
    /// <summary>A drawn cell that leaves the ground by more than this part of its width is drawn from more heights.</summary>
    const double SteepPart = 0.25;
    /// <summary>Its squares are not made smaller than this, or a high cliff would take every height there is.</summary>
    const double SteepM = 0.9;
    /// <summary>How far from other ground, in metres, ground at the lowest height is drawn.</summary>
    const double FloorReach = 8;
    /// <summary>How high above it that ground is at most.</summary>
    const double FloorRise = 2;
    static readonly int[] Steps = { 8, 16, 32, 64 };

    public sealed class Tile
    {
        public string Name { get; init; } = "";
        public double CenterX { get; init; }
        public double CenterZ { get; init; }
        public double Edge { get; init; }
        public float[] Heights { get; init; } = Array.Empty<float>();
        /// <summary>MaterialAlb index per height sample, or null. -1 is the flat earth colour.</summary>
        public int[]? Layers { get; init; }
        /// <summary>The other material in the texel. -1 when the sample has one index.</summary>
        public int[]? LayerB { get; init; }
        /// <summary>Blend toward <see cref="LayerB"/>. 0 stays on <see cref="Layers"/>.</summary>
        public float[]? Blend { get; init; }
        /// <summary>
        /// Where the game leaves the ground out, such as in a doorway or over a pit: the square from a sample to the
        /// next along x and z. Null when it does nowhere.
        /// </summary>
        public bool[]? Holes { get; init; }
    }

    public static (double Scale, double HeightScale, List<(double X, double Z, double Edge, string Name)> Tiles) ReadTscb(byte[] data)
    {
        if (data.Length < 0x80 || data[0] != (byte)'T' || data[1] != (byte)'S')
            throw new ImportException("not a TSCB terrain index");
        double scale = Bin.F32(data, 0x10);
        double height = Bin.F32(data, 0x14);
        int count = (int)Bin.U32(data, 0x38);
        if (count is <= 0 or > 200000) throw new ImportException($"TSCB tile count {count} is not usable");
        if (scale <= 0 || height == 0) throw new ImportException($"TSCB scales {scale} and {height} are not usable");
        int table = Bin.Rel32(data, 0x78);
        var tiles = new List<(double, double, double, string)>();
        for (int index = 0; index < count; index++)
        {
            int slot = table + index * 4;
            if (slot + 4 > data.Length) break;
            int at = Bin.Rel32(data, slot);
            if (at + 0x64 > data.Length) continue;
            double cx = Bin.F32(data, at);
            double cz = Bin.F32(data, at + 4);
            double edge = Bin.F32(data, at + 8);
            if (edge <= 0) continue;
            int nameAt = Bin.Rel32(data, at + 0x60);
            string name = Bin.CString(data, nameAt, 80).Trim();
            if (name.Length > 0) tiles.Add((cx, cz, edge, name));
        }
        if (tiles.Count == 0) throw new ImportException("TSCB has no named tiles");
        return (scale, height, tiles);
    }

    public static byte[] UnpackHght(byte[] data, ZstdDictionaries? dictionaries)
    {
        if (data.Length >= 4 && data[0] == (byte)'T' && data[1] == (byte)'A' && data[2] == (byte)'R' && data[3] == (byte)'B')
        {
            if (data.Length < 12) throw new ImportException("TARB header is truncated");
            int header = Bin.U16(data, 10);
            if (header < 12 || header >= data.Length)
                throw new ImportException($"TARB header size {header} does not leave a zstd frame");
            data = data.AsSpan(header).ToArray();
        }
        try { return ZstdFrames.Decompress(data, dictionaries); }
        catch (ImportException exc) { throw new ImportException($"heightmap did not decompress: {exc.Message}", exc); }
    }

    /// <summary>
    /// Heights of exactly 0 are ground at the lowest height a terrain can have, such as the river bed of Zora's Domain,
    /// but whole surroundings are 0 too, and the edge of the world: drawn, an upper floor would hang over the lower ones
    /// as one sheet. Those that go on from ground nearly as low, within <see cref="FloorReach"/> of it, are put back
    /// into the tiles, which have them as no ground.
    /// </summary>
    public static void AddFloor(IReadOnlyList<Tile> tiles, double scale, double heightScale)
    {
        scale = Math.Abs(scale);
        double low = FloorRise / Math.Max(Math.Abs(heightScale), 1e-6);
        if (scale <= 0 || !tiles.Any(tile => tile.Heights.Any(height => !float.IsFinite(height)))) return;
        double left = tiles.Min(tile => tile.CenterX - tile.Edge / 2) * scale, top = tiles.Min(tile => tile.CenterZ - tile.Edge / 2) * scale;
        double wide = tiles.Max(tile => tile.CenterX + tile.Edge / 2) * scale - left, deep = tiles.Max(tile => tile.CenterZ + tile.Edge / 2) * scale - top;
        // One mark a metre, or fewer on the largest maps.
        double cell = Math.Max(1, Math.Max(wide, deep) / 4096);
        int columns = (int)(wide / cell) + 1, rows = (int)(deep / cell) + 1, reach = (int)Math.Ceiling(FloorReach / cell);
        var near = new bool[columns * rows];
        void Each(Tile tile, Action<int, int> visit)
        {
            double sample = tile.Edge * scale / (Size - 1), x0 = (tile.CenterX - tile.Edge / 2) * scale - left, z0 = (tile.CenterZ - tile.Edge / 2) * scale - top;
            for (int z = 0; z < Size; z++)
            for (int x = 0; x < Size; x++)
                visit(z * Size + x, Math.Min((int)((z0 + z * sample) / cell), rows - 1) * columns + Math.Min((int)((x0 + x * sample) / cell), columns - 1));
        }
        foreach (var tile in tiles)
            Each(tile, (sample, mark) => near[mark] |= tile.Heights[sample] <= low && tile.Holes?[sample] != true);
        near = Spread(Spread(near, columns, rows, 1, columns), rows, columns, columns, 1);
        foreach (var tile in tiles)
            Each(tile, (sample, mark) => { if (near[mark] && !float.IsFinite(tile.Heights[sample])) tile.Heights[sample] = 0; });

        // Along each line, marks what is within reach of a mark.
        bool[] Spread(bool[] marks, int length, int lines, int step, int next)
        {
            var spread = new bool[marks.Length];
            for (int line = 0; line < lines; line++)
            {
                int last = int.MinValue / 2;
                for (int i = 0; i < length; i++)
                {
                    int at = line * next + i * step;
                    if (marks[at]) last = i;
                    if (i - last <= reach) spread[at] = true;
                }
                last = int.MaxValue / 2;
                for (int i = length - 1; i >= 0; i--)
                {
                    int at = line * next + i * step;
                    if (marks[at]) last = i;
                    if (last - i <= reach) spread[at] = true;
                }
            }
            return spread;
        }
    }

    public static float[] DecodeHeights(byte[] payload)
    {
        var block = Block(payload, 0x2C);
        if (block is null) throw new ImportException("height block is missing");
        var values = AsFloats(block);
        if (values is null) throw new ImportException("height block is not a 257×257 grid");
        return WithoutStrays(values);
    }

    /// <summary>
    /// Stored heights are parts of the height scale, from about 0 to 1. Tiles of Goron City have a few samples hundreds
    /// or thousands of metres below everything, at -0.39 to -9.7, which no other terrain has: such a one takes the
    /// height of the sample before it.
    /// </summary>
    static float[] WithoutStrays(float[] heights)
    {
        const float least = -0.125f;
        for (int i = 0; i < heights.Length; i++)
            if (heights[i] < least)
                heights[i] = i % Size > 0 ? heights[i - 1] : i > 0 ? heights[i - Size] : float.NaN;
        return heights;
    }

    public const int MateLayerMax = 89;
    const int NoGround = 0x80;

    public sealed class MateGrid
    {
        public int[] Chosen { get; init; } = Array.Empty<int>();
        public int[] Other { get; init; } = Array.Empty<int>();
        public float[] Weight { get; init; } = Array.Empty<float>();
        /// <summary>The samples with no ground from them to the next along x and z, or null when there are none.</summary>
        public bool[]? Holes { get; init; }
    }

    /// <summary>
    /// One MaterialAlb index per sample, plus the other index and the blend toward it.
    /// Retail <c>.mate</c> is the same TARB + zstd wrapper as <c>.hght</c>. A texel is
    /// material A, material B, then two blend bytes. (0, 0, 0, 0) is empty. The top bit of either
    /// index says that there is no ground from the sample to the next; the other seven are the index. An index
    /// above 89 is not a layer (127 falls in that, and 255 is 127 where there is no ground). A blend byte other than 0 or 0x7f is that
    /// byte over 255. 0x7f with no other weight is a halfway mix, and the chosen index stays
    /// on A. A weight of 128 or more chooses B, which is the older diagnostic. Returns null
    /// when the block is not that grid.
    /// </summary>
    public static MateGrid? ReadMateGrid(byte[] file, ZstdDictionaries? dictionaries)
    {
        byte[] payload;
        try { payload = UnpackHght(file, dictionaries); }
        catch (ImportException) { return null; }
        byte[]? block = Block(payload, 0x2C) ?? Block(payload, 0x1C);
        if (block is null && payload.Length >= Size * Size * 4) block = payload;
        if (block is null) return null;
        var linear = MateBytes(block);
        if (linear is null) return null;
        var chosen = new int[Size * Size];
        var other = new int[Size * Size];
        var weight = new float[Size * Size];
        bool[]? holes = null;
        int usable = 0;
        for (int i = 0; i < chosen.Length; i++)
        {
            int b0 = linear[i * 4];
            int b1 = linear[i * 4 + 1];
            int b2 = linear[i * 4 + 2];
            int b3 = linear[i * 4 + 3];
            if (b0 == 0 && b1 == 0 && b2 == 0 && b3 == 0)
            {
                chosen[i] = other[i] = -1;
                continue;
            }
            bool hole = ((b0 | b1) & NoGround) != 0;
            if (hole) (holes ??= new bool[chosen.Length])[i] = true;
            b0 &= ~NoGround;
            b1 &= ~NoGround;
            int first = b0 <= MateLayerMax ? b0 : -1;
            int second = b1 <= MateLayerMax ? b1 : -1;
            float mix = PairWeight(b2, b3);
            int raw = RawWeight(b2, b3);
            int pick;
            if (first >= 0 && second >= 0 && raw >= 128) pick = second;
            else if (first >= 0) pick = first;
            else pick = second;
            chosen[i] = pick;
            other[i] = first >= 0 && second >= 0 ? (pick == first ? second : first) : -1;
            weight[i] = first >= 0 && second >= 0 ? (pick == second ? 1f - mix : mix) : 0f;
            if (pick >= 0 || hole) usable++;
        }
        if (usable * 2 < chosen.Length) return null;
        return new MateGrid { Chosen = chosen, Other = other, Weight = weight, Holes = holes };
    }

    public static int[]? ReadMate(byte[] file, ZstdDictionaries? dictionaries) => ReadMateGrid(file, dictionaries)?.Chosen;

    /// <summary>Blend toward material B. 0x7f alone is halfway. Both bytes 0 stays on A.</summary>
    public static float PairWeight(int b2, int b3)
    {
        int raw = RawWeight(b2, b3);
        if (raw >= 0) return raw / 255f;
        if (b2 == 0x7F || b3 == 0x7F) return 0.5f;
        return 0f;
    }

    static int RawWeight(int b2, int b3)
    {
        if (b2 is not 0 and not 0x7F) return b2;
        if (b3 is not 0 and not 0x7F) return b3;
        return -1;
    }

    static byte[]? MateBytes(byte[] block)
    {
        int tight = Size * Size * 4;
        if (block.Length == tight) return block;
        return OfTile(block, HeightLog2);
    }

    /// <summary>The tile's own samples, edge to edge, of a block-linear grid that has a border.</summary>
    static byte[]? OfTile(byte[] block, int log2)
    {
        int swizzled = BlockLinear.SurfaceBytes(Stored, Stored, 1, 1, 4, log2);
        if (swizzled <= 0 || block.Length < swizzled) return null;
        var linear = BlockLinear.Deswizzle(Stored, Stored, 1, 1, 4, 0, log2, block.AsSpan(0, swizzled));
        if (linear.Length < Stored * Stored * 4) return null;
        var own = new byte[Size * Size * 4];
        for (int row = 0; row < Size; row++)
            linear.AsSpan(((row + Border) * Stored + Border) * 4, Size * 4).CopyTo(own.AsSpan(row * Size * 4));
        return own;
    }

    public static ImportedPart Build(
        IReadOnlyList<Tile> tiles, double scale, double heightScale,
        (double X, double Y, double Z) origin, (double X0, double Z0, double X1, double Z1)? clip,
        IReadOnlyDictionary<string, int>? steps = null, Func<double, double, double?>? bakedHeight = null)
    {
        var jobs = new List<Job>();
        foreach (var tile in tiles)
        {
            var box = WorldBox(tile, scale, origin);
            if (clip is { } window && !(box.X1 >= window.X0 && box.X0 <= window.X1 && box.Z1 >= window.Z0 && box.Z0 <= window.Z1))
                continue;
            int step = steps != null && steps.TryGetValue(tile.Name, out int chosen) ? chosen : 64;
            if (bakedHeight is not null)
            {
                double sampleSpacing = Math.Abs(tile.Edge * scale) / (Size - 1);
                while (step > 1 && step * sampleSpacing > BakedVertexSpacing) step /= 2;
            }
            var samples = Indices(step);
            var grid = new float?[samples.Count][];
            for (int row = 0; row < samples.Count; row++)
            {
                grid[row] = new float?[samples.Count];
                for (int col = 0; col < samples.Count; col++)
                {
                    float value = tile.Heights[samples[row] * Size + samples[col]];
                    grid[row][col] = float.IsFinite(value) ? value : null;
                }
            }
            var holes = HolesOf(tile, tiles);
            var cells = new List<(int Row, int Col, double X0, double Z0, double X1, double Z1)>();
            for (int row = 0; row < samples.Count - 1; row++)
            for (int col = 0; col < samples.Count - 1; col++)
            {
                // One with a hole in it is drawn sample by sample. It belongs to its tile even where that leaves nothing,
                // so the larger tile under it is not drawn there.
                if (!Open(holes, samples, row, col)
                    && (grid[row][col] is null || grid[row][col + 1] is null || grid[row + 1][col] is null || grid[row + 1][col + 1] is null))
                    continue;
                double x0 = (tile.CenterX - tile.Edge / 2) + tile.Edge * samples[col] / (Size - 1);
                double x1 = (tile.CenterX - tile.Edge / 2) + tile.Edge * samples[col + 1] / (Size - 1);
                double z0 = (tile.CenterZ - tile.Edge / 2) + tile.Edge * samples[row] / (Size - 1);
                double z1 = (tile.CenterZ - tile.Edge / 2) + tile.Edge * samples[row + 1] / (Size - 1);
                cells.Add((row, col, x0, z0, x1, z1));
            }
            jobs.Add(new Job(tile, samples, grid, cells) { Holes = holes });
        }
        var meshes = new List<Cover>();
        foreach (var job in jobs.OrderBy(item => item.Tile.Edge).ThenBy(item => item.Tile.Name, StringComparer.Ordinal))
        {
            var kept = new HashSet<(int, int)>();
            foreach (var cell in job.Cells)
            {
                if (Covered((cell.X0 + cell.X1) * 0.5, (cell.Z0 + cell.Z1) * 0.5, job.Tile.Edge, meshes)) continue;
                kept.Add((cell.Row, cell.Col));
            }
            job.Keep = kept;
            meshes.Add(new Cover(
                job.Tile.Edge,
                job.Tile.CenterX - job.Tile.Edge / 2,
                job.Tile.CenterZ - job.Tile.Edge / 2,
                job.Tile.CenterX + job.Tile.Edge / 2,
                job.Tile.CenterZ + job.Tile.Edge / 2,
                job.Samples,
                kept));
        }
        var positions = new List<Vec3>();
        var indices = new List<int>();
        var uvs = new List<Vec2>();
        var layers = new List<int>();
        var layerB = new List<int>();
        var blends = new List<float>();
        var corners = new List<int>();
        var surface = new List<int>();
        var straight = new List<(int Point, int From, int To, double Part)>();
        foreach (var job in jobs)
        {
            if (job.Keep.Count == 0) continue;
            double skirt = Math.Max(SkirtM, Math.Abs(job.Tile.Edge * scale) * 0.02);
            int last = job.Samples.Count - 2;
            var painters = Painters(job.Tile, tiles);
            var used = new Dictionary<(int, int), int>();
            double UnitX(int sample) => (job.Tile.CenterX - job.Tile.Edge / 2) + job.Tile.Edge * sample / (Size - 1);
            double UnitZ(int sample) => (job.Tile.CenterZ - job.Tile.Edge / 2) + job.Tile.Edge * sample / (Size - 1);
            int Vert(int row, int col)
            {
                if (used.TryGetValue((row, col), out int existing)) return existing;
                // The three corners of every triangle below differ in the last number.
                return used[(row, col)] = Add(job.Samples[col], job.Samples[row], job.Grid[row][col] ?? 0, (row + 2 * col) % 3);
            }
            int Ground(int sx, int sz) => Add(sx, sz, job.Tile.Heights[sz * Size + sx], 0);
            int Add(int sx, int sz, float height, int corner)
            {
                double unitX = UnitX(sx);
                double unitZ = UnitZ(sz);
                double x = unitX * scale + origin.X;
                double z = unitZ * scale + origin.Z;
                double y = bakedHeight?.Invoke(x, z) ?? (height * heightScale + origin.Y);
                var position = new Vec3(x, y, z);
                int index = positions.Count;
                positions.Add(position);
                uvs.Add(new Vec2(position.X / 8.0, position.Z / 8.0));
                var (layer, partner, mix) = Paint(painters, unitX, unitZ);
                layers.Add(layer);
                layerB.Add(partner);
                blends.Add(mix);
                corners.Add(corner);
                return index;
            }
            int[] Facing(int i0, int i1, int i2)
            {
                var p0 = positions[i0];
                var p1 = positions[i1];
                var p2 = positions[i2];
                double facing = (p1.Z - p0.Z) * (p2.X - p0.X) - (p1.X - p0.X) * (p2.Z - p0.Z);
                return facing < 0 ? [i0, i2, i1] : [i0, i1, i2];
            }
            void FaceUp(int i0, int i1, int i2)
            {
                int[] face = Facing(i0, i1, i2);
                indices.AddRange(face);
                surface.AddRange(face);
            }
            int Below(int top) => Copy(top, skirt, corners[top]);
            int Corner(int point, int corner) => Copy(point, 0, corner);
            int Copy(int top, double down, int corner)
            {
                var at = positions[top];
                positions.Add(new Vec3(at.X, at.Y - down, at.Z));
                uvs.Add(uvs[top]);
                layers.Add(layers[top]);
                layerB.Add(layerB[top]);
                blends.Add(blends[top]);
                corners.Add(corner);
                return positions.Count - 1;
            }
            void SkirtEdge(int top0, int top1, string outward)
            {
                int bot0 = Below(top0);
                int bot1 = Below(top1);
                if (outward is "-z" or "+x")
                {
                    indices.Add(top0); indices.Add(top1); indices.Add(bot0);
                    indices.Add(top1); indices.Add(bot1); indices.Add(bot0);
                }
                else
                {
                    indices.Add(top0); indices.Add(bot0); indices.Add(top1);
                    indices.Add(bot0); indices.Add(bot1); indices.Add(top1);
                }
            }
            var stepOf = new Dictionary<(int, int), int>();
            // How many samples wide the squares are that a cell is drawn in: one where it has a hole.
            int StepOf(int row, int col)
            {
                if (stepOf.TryGetValue((row, col), out int known)) return known;
                return stepOf[(row, col)] = Open(job, row, col) ? 1 : SquaresFor(job, row, col, scale, heightScale);
            }
            // A cell in squares smaller than itself: a steep one, or what is left of one with a hole in it. The heights
            // in a hole mean nothing, so that cell's own corners cannot be drawn between.
            void Cut(int row, int col, int step)
            {
                int left = job.Samples[col], top = job.Samples[row], right = job.Samples[col + 1], bottom = job.Samples[row + 1];
                var points = new Dictionary<(int, int), int>();
                var own = new Dictionary<(int, int), int>();
                int Beside(int r, int c) => job.Keep.Contains((r, c)) ? StepOf(r, c) : 0;
                bool Whole(int r, int c) => Beside(r, c) == right - left;
                bool west = Whole(row, col - 1), east = Whole(row, col + 1), north = Whole(row - 1, col), south = Whole(row + 1, col);
                int Point(int sx, int sz)
                {
                    if (points.TryGetValue((sx, sz), out int existing)) return existing;
                    // Along a whole cell it keeps to that cell's straight edge.
                    if (sx == left && west || sx == right && east)
                    {
                        int edge = sx == left ? col : col + 1;
                        if (sz == top) return points[(sx, sz)] = Vert(row, edge);
                        if (sz == bottom) return points[(sx, sz)] = Vert(row + 1, edge);
                        return points[(sx, sz)] = Along(Vert(row, edge), Vert(row + 1, edge), (sz - top) / (double)(bottom - top), sx, sz);
                    }
                    if (sz == top && north || sz == bottom && south)
                    {
                        int edge = sz == top ? row : row + 1;
                        if (sx == left) return points[(sx, sz)] = Vert(edge, col);
                        if (sx == right) return points[(sx, sz)] = Vert(edge, col + 1);
                        return points[(sx, sz)] = Along(Vert(edge, col), Vert(edge, col + 1), (sx - left) / (double)(right - left), sx, sz);
                    }
                    // Along a cell drawn in larger squares than this one it keeps to the edges of those.
                    int beside = sx == left ? Beside(row, col - 1) : sx == right ? Beside(row, col + 1) : 0;
                    if (beside > step && (sz - top) % beside is > 0 and var down)
                        return points[(sx, sz)] = Along(Point(sx, sz - down), Point(sx, sz - down + beside), down / (double)beside, sx, sz);
                    beside = sz == top ? Beside(row - 1, col) : sz == bottom ? Beside(row + 1, col) : 0;
                    if (beside > step && (sx - left) % beside is > 0 and var over)
                        return points[(sx, sz)] = Along(Point(sx - over, sz), Point(sx - over + beside, sz), over / (double)beside, sx, sz);
                    return points[(sx, sz)] = Ground(sx, sz);
                }
                int Along(int from, int to, double part, int sx, int sz)
                {
                    int index = Ground(sx, sz);
                    var at = positions[index];
                    positions[index] = new Vec3(at.X, positions[from].Y * (1 - part) + positions[to].Y * part, at.Z);
                    straight.Add((index, from, to, part));
                    return index;
                }
                int Own(int sx, int sz) => own.TryGetValue((sx, sz), out int existing) ? existing
                    : own[(sx, sz)] = Corner(Point(sx, sz), ((sz - top) / step + 2 * ((sx - left) / step)) % 3);
                bool Known(int sx, int sz) => float.IsFinite(job.Tile.Heights[sz * Size + sx]);
                double Fall(int sx, int sz)
                {
                    double[] at = [positions[Point(sx, sz)].Y, positions[Point(sx + step, sz)].Y, positions[Point(sx, sz + step)].Y, positions[Point(sx + step, sz + step)].Y];
                    return at.Max() - at.Min();
                }
                for (int z = top; z < bottom; z += step)
                for (int x = left; x < right; x += step)
                {
                    if (!Known(x, z) || !Known(x + step, z) || !Known(x, z + step) || !Known(x + step, z + step)) continue;
                    // A cell with a hole in it has squares of one sample.
                    if (job.Holes is { } holes && (holes[z * Size + x]
                        || CountHoles(holes, x - 1, z - 1, x + 2, z + 2) > 0 && Fall(x, z) > RimFall * Math.Abs(job.Tile.Edge * scale) / (Size - 1))) continue;
                    // A corner of a whole cell keeps that cell's place among the three, so this cell has its own points.
                    int p = Own(x, z), q = Own(x + step, z), r = Own(x, z + step), s = Own(x + step, z + step);
                    FaceUp(p, r, q);
                    FaceUp(q, r, s);
                    if (z == 0) SkirtEdge(p, q, "-z");
                    if (z + step == Size - 1) SkirtEdge(r, s, "+z");
                    if (x == 0) SkirtEdge(p, r, "-x");
                    if (x + step == Size - 1) SkirtEdge(q, s, "+x");
                }
            }
            foreach (var (row, col) in job.Keep)
            {
                if (StepOf(row, col) is var step && step < job.Samples[col + 1] - job.Samples[col])
                {
                    Cut(row, col, step);
                    continue;
                }
                int a = Vert(row, col);
                int b = Vert(row, col + 1);
                int c = Vert(row + 1, col);
                int d = Vert(row + 1, col + 1);
                FaceUp(a, c, b);
                FaceUp(b, c, d);
                if (row == 0) SkirtEdge(a, b, "-z");
                if (row == last) SkirtEdge(c, d, "+z");
                if (col == 0) SkirtEdge(a, c, "-x");
                if (col == last) SkirtEdge(b, d, "+x");
            }
        }
        var normals = GroundNormals(positions, surface, straight);
        bool painted = layers.Any(layer => layer >= 0);
        return new ImportedPart
        {
            Name = "terrain",
            Positions = positions,
            Indices = indices,
            Uvs = uvs,
            Normals = normals,
            MaterialLayers = painted ? layers : null,
            MaterialLayerB = painted ? layerB : null,
            MaterialBlend = painted ? blends : null,
            MaterialCorner = painted ? corners : null,
            Material = "terrain",
            Alpha = "opaque",
            DoubleSided = true,
        };
    }

    /// <summary>Several grounds of one map as one. A sample without a material counts as the flat earth colour.</summary>
    public static ImportedPart Join(IReadOnlyList<ImportedPart> parts)
    {
        var drawn = parts.Where(part => part.Indices.Count > 0).ToList();
        if (drawn.Count <= 1) return drawn.Count == 1 ? drawn[0] : parts[0];
        bool painted = drawn.Any(part => part.MaterialLayers is not null);
        List<T>? Each<T>(Func<ImportedPart, List<T>?> list, T missing) => painted
            ? drawn.SelectMany(part => list(part) ?? Enumerable.Repeat(missing, part.Positions.Count)).ToList() : null;
        var indices = new List<int>();
        int before = 0;
        foreach (var part in drawn)
        {
            foreach (int index in part.Indices) indices.Add(index + before);
            before += part.Positions.Count;
        }
        return new ImportedPart
        {
            Name = "terrain",
            Positions = drawn.SelectMany(part => part.Positions).ToList(),
            Indices = indices,
            Uvs = drawn.SelectMany(part => part.Uvs!).ToList(),
            Normals = drawn.SelectMany(part => part.Normals!).ToList(),
            MaterialLayers = Each(part => part.MaterialLayers, -1),
            MaterialLayerB = Each(part => part.MaterialLayerB, -1),
            MaterialBlend = Each(part => part.MaterialBlend, 0f),
            MaterialCorner = Each(part => part.MaterialCorner, 0),
            Material = "terrain",
            Alpha = "opaque",
            DoubleSided = true,
        };
    }

    /// <summary>
    /// Normals of the ground alone. The skirts under a tile's edge would turn that edge's normals sideways, and two
    /// tiles that meet have a vertex each there: every vertex at one place takes the one normal of the ground there.
    /// </summary>
    static List<Vec3> GroundNormals(List<Vec3> positions, List<int> surface, List<(int Point, int From, int To, double Part)> straight)
    {
        var places = new Dictionary<(long, long), int>();
        var place = new int[positions.Count];
        for (int i = 0; i < place.Length; i++)
        {
            var key = ((long)Math.Round(positions[i].X * 1000), (long)Math.Round(positions[i].Z * 1000));
            if (!places.TryGetValue(key, out int first)) places[key] = first = i;
            place[i] = first;
        }
        // Each face keeps its own heights; only the sums are shared.
        var sums = new (double X, double Y, double Z)[positions.Count];
        for (int i = 0; i < surface.Count; i += 3)
        {
            var a = positions[surface[i]];
            var b = positions[surface[i + 1]];
            var c = positions[surface[i + 2]];
            double ux = b.X - a.X, uy = b.Y - a.Y, uz = b.Z - a.Z;
            double vx = c.X - a.X, vy = c.Y - a.Y, vz = c.Z - a.Z;
            for (int k = 0; k < 3; k++)
            {
                ref var sum = ref sums[place[surface[i + k]]];
                sum = (sum.X + uy * vz - uz * vy, sum.Y + uz * vx - ux * vz, sum.Z + ux * vy - uy * vx);
            }
        }
        // A point on a whole cell's edge is lit as that cell is there.
        foreach (var (point, from, to, part) in straight)
        {
            var (ax, ay, az) = Unit(sums[place[from]]);
            var (bx, by, bz) = Unit(sums[place[to]]);
            sums[place[point]] = (ax + (bx - ax) * part, ay + (by - ay) * part, az + (bz - az) * part);
        }
        var normals = new List<Vec3>(positions.Count);
        foreach (int first in place)
        {
            var (x, y, z) = Unit(sums[first]);
            normals.Add(new Vec3(x, y, z));
        }
        return normals;
    }

    static (double X, double Y, double Z) Unit((double X, double Y, double Z) sum)
    {
        double length = Math.Sqrt(sum.X * sum.X + sum.Y * sum.Y + sum.Z * sum.Z);
        return length < 1e-12 ? (0, 1, 0) : (sum.X / length, sum.Y / length, sum.Z / length);
    }

    /// <summary>
    /// The tiles whose material grids paint one tile, first choice first: its own, then the larger ones around it,
    /// smallest first. A small tile often has heights and no <c>.mate</c>; the ground there is the larger tile's.
    /// </summary>
    static List<Tile> Painters(Tile tile, IReadOnlyList<Tile> tiles) =>
        tiles.Where(other => other.Layers is { Length: Size * Size } && (ReferenceEquals(other, tile)
                || other.Edge > tile.Edge
                && Math.Abs(tile.CenterX - other.CenterX) < other.Edge / 2
                && Math.Abs(tile.CenterZ - other.CenterZ) < other.Edge / 2))
            .OrderBy(other => other.Edge).ToList();

    /// <summary>
    /// Where a tile has no ground, by its own material grid or, where that says nothing, the larger tile's around it.
    /// </summary>
    static bool[]? HolesOf(Tile tile, IReadOnlyList<Tile> tiles)
    {
        var painters = Painters(tile, tiles);
        if (painters.All(painter => painter.Holes is null)) return null;
        var holes = new bool[Size * Size];
        bool any = false;
        for (int row = 0; row < Size - 1; row++)
        for (int col = 0; col < Size - 1; col++)
        {
            double unitX = (tile.CenterX - tile.Edge / 2) + tile.Edge * (col + 0.5) / (Size - 1);
            double unitZ = (tile.CenterZ - tile.Edge / 2) + tile.Edge * (row + 0.5) / (Size - 1);
            foreach (var painter in painters)
            {
                // The sample whose square the middle of this one is in.
                double half = painter.Edge / (Size - 1) / 2;
                int sample = SampleAt(painter, unitX - half, unitZ - half);
                bool hole = painter.Holes is { } mask && mask[sample];
                if (!hole && painter.Layers![sample] < 0) continue;
                any |= holes[row * Size + col] = hole;
                break;
            }
        }
        return any ? holes : null;
    }

    /// <summary>
    /// The largest squares, in samples, that keep a cell near its tile's ground, down to about a metre. On flat ground the cell itself; a cliff
    /// drawn from a height every few metres would be a row of teeth.
    /// </summary>
    static int SquaresFor(Job job, int row, int col, double scale, double heightScale)
    {
        int left = job.Samples[col], top = job.Samples[row], width = job.Samples[col + 1] - left;
        var heights = job.Tile.Heights;
        for (int z = top; z <= top + width; z++)
        for (int x = left; x <= left + width; x++)
            if (!float.IsFinite(heights[z * Size + x])) return width;
        double sample = Math.Abs(job.Tile.Edge * scale) / (Size - 1);
        double allowed = SteepPart * width * sample / Math.Abs(heightScale);
        int step = width;
        while (step > 1 && step / 2 * sample >= SteepM && !Near(step)) step /= 2;
        return step;

        bool Near(int step)
        {
            for (int z = top; z <= top + width; z++)
            for (int x = left; x <= left + width; x++)
            {
                int x0 = Math.Min(x - (x - left) % step, left + width - step), z0 = Math.Min(z - (z - top) % step, top + width - step);
                double u = (x - x0) / (double)step, v = (z - z0) / (double)step;
                double a = heights[z0 * Size + x0], b = heights[z0 * Size + x0 + step];
                double c = heights[(z0 + step) * Size + x0], d = heights[(z0 + step) * Size + x0 + step];
                // The two triangles of a square meet between b and c.
                double drawn = u + v <= 1 ? a + (b - a) * u + (c - a) * v : d + (c - d) * (1 - u) + (b - d) * (1 - v);
                if (Math.Abs(drawn - heights[z * Size + x]) > allowed) return false;
            }
            return true;
        }
    }

    /// <summary>Whether a drawn cell has a hole in it, or touches one.</summary>
    static bool Open(Job job, int row, int col) => Open(job.Holes, job.Samples, row, col);

    static bool Open(bool[]? holes, List<int> samples, int row, int col) =>
        holes is not null && CountHoles(holes, samples[col] - 1, samples[row] - 1, samples[col + 1] + 1, samples[row + 1] + 1) > 0;

    static int CountHoles(bool[] holes, int x0, int z0, int x1, int z1)
    {
        int count = 0;
        for (int z = Math.Max(z0, 0); z < Math.Min(z1, Size - 1); z++)
        for (int x = Math.Max(x0, 0); x < Math.Min(x1, Size - 1); x++)
            if (holes[z * Size + x]) count++;
        return count;
    }

    static int SampleAt(Tile tile, double unitX, double unitZ)
    {
        int Sample(double unit, double centre) =>
            Math.Clamp((int)Math.Round((unit - (centre - tile.Edge / 2)) / tile.Edge * (Size - 1)), 0, Size - 1);
        return Sample(unitZ, tile.CenterZ) * Size + Sample(unitX, tile.CenterX);
    }

    static (int Layer, int Partner, float Mix) Paint(List<Tile> painters, double unitX, double unitZ)
    {
        foreach (var tile in painters)
        {
            int sample = SampleAt(tile, unitX, unitZ);
            if (tile.Layers![sample] < 0) continue;
            int partner = tile.LayerB is { Length: Size * Size } partners ? partners[sample] : -1;
            float mix = tile.LayerB is { Length: Size * Size } && tile.Blend is { Length: Size * Size } weights ? weights[sample] : 0f;
            return (tile.Layers[sample], partner, mix);
        }
        return (-1, -1, 0f);
    }

    public static Dictionary<string, int> SampleSteps(
        IReadOnlyList<(double X, double Z, double Edge, string Name)> tiles,
        double scale, (double X, double Y, double Z) origin, (double X, double Z) focus)
    {
        int near = 0;
        var measured = new List<(string Name, double Distance, double Edge)>();
        foreach (var tile in tiles)
        {
            var box = WorldBox(tile.X, tile.Z, tile.Edge, scale, origin);
            double dx = (box.X0 + box.X1) / 2 - focus.X;
            double dz = (box.Z0 + box.Z1) / 2 - focus.Z;
            double distance = Math.Sqrt(dx * dx + dz * dz);
            measured.Add((tile.Name, distance, Math.Abs(tile.Edge * scale)));
            if (distance <= NearM) near++;
        }
        double nearSpacing = near > 24 ? 3 : 2;
        var steps = new Dictionary<string, int>();
        foreach (var (name, distance, edge) in measured)
        {
            double spacing = distance <= NearM ? nearSpacing : distance <= MidM ? 5 : 10;
            int step = StepFor(edge, spacing);
            if (edge <= 24 && step > 8) step = 8;
            else if (edge <= 80 && step > 16) step = 16;
            steps[name] = step;
        }
        return steps;
    }

    public static (double X0, double Z0, double X1, double Z1)? ActorClip(IEnumerable<(double X, double Z)> actors)
    {
        bool any = false;
        double minX = 0, minZ = 0, maxX = 0, maxZ = 0;
        foreach (var (x, z) in actors)
        {
            if (!any) { minX = maxX = x; minZ = maxZ = z; any = true; }
            else
            {
                minX = Math.Min(minX, x); maxX = Math.Max(maxX, x);
                minZ = Math.Min(minZ, z); maxZ = Math.Max(maxZ, z);
            }
        }
        if (!any) return null;
        return (minX - ClipPad, minZ - ClipPad, maxX + ClipPad, maxZ + ClipPad);
    }

    public static List<string> LevelStems(string banc)
    {
        string name = banc.Replace('\\', '/').Split('/').Last();
        foreach (string suffix in new[] { ".bcett.byml.zs", ".bcett.byml" })
        {
            if (name.EndsWith(suffix, StringComparison.Ordinal)) { name = name[..^suffix.Length]; break; }
        }
        var parts = banc.Replace('\\', '/').Split('/');
        string area = parts.Length >= 3 ? parts[1] : "";
        string basis = name;
        foreach (string suffix in new[] { "_Static", "_Dynamic" })
        {
            if (basis.EndsWith(suffix, StringComparison.Ordinal)) { basis = basis[..^suffix.Length]; break; }
        }
        var stems = new List<string>();
        foreach (string text in new[] { basis, area, name })
            if (text.Length > 0 && !stems.Contains(text)) stems.Add(text);
        return stems;
    }

    static int StepFor(double edgeMetres, double spacing)
    {
        if (edgeMetres <= 0) return Steps[^1];
        double raw = 256.0 * spacing / edgeMetres;
        foreach (int step in Steps)
            if (step + 1e-6 >= raw) return step;
        return Steps[^1];
    }

    static List<int> Indices(int step)
    {
        var found = new List<int>();
        for (int i = 0; i < Size; i += step) found.Add(i);
        if (found[^1] != Size - 1) found.Add(Size - 1);
        return found;
    }

    static bool Covered(double unitX, double unitZ, double edge, List<Cover> meshes)
    {
        foreach (var mesh in meshes)
        {
            if (mesh.Edge >= edge - 1e-4) continue;
            if (!(mesh.X0 < unitX && unitX < mesh.X1 && mesh.Z0 < unitZ && unitZ < mesh.Z1)) continue;
            double spanX = mesh.X1 - mesh.X0;
            double spanZ = mesh.Z1 - mesh.Z0;
            if (spanX <= 0 || spanZ <= 0) continue;
            int? column = Bracket(mesh.Samples, (unitX - mesh.X0) / spanX * (Size - 1));
            int? row = Bracket(mesh.Samples, (unitZ - mesh.Z0) / spanZ * (Size - 1));
            if (row is int r && column is int c && mesh.Kept.Contains((r, c))) return true;
        }
        return false;
    }

    static int? Bracket(List<int> samples, double unit)
    {
        if (samples.Count == 0 || unit < samples[0] || unit > samples[^1]) return null;
        for (int index = 0; index < samples.Count - 1; index++)
            if (samples[index] <= unit && unit <= samples[index + 1]) return index;
        return null;
    }

    static (double X0, double Z0, double X1, double Z1) WorldBox(Tile tile, double scale, (double X, double Y, double Z) origin) =>
        WorldBox(tile.CenterX, tile.CenterZ, tile.Edge, scale, origin);

    static (double X0, double Z0, double X1, double Z1) WorldBox(double cx, double cz, double edge, double scale, (double X, double Y, double Z) origin)
    {
        double half = edge / 2;
        return ((cx - half) * scale + origin.X, (cz - half) * scale + origin.Z, (cx + half) * scale + origin.X, (cz + half) * scale + origin.Z);
    }

    static byte[]? Block(byte[] data, int at)
    {
        if (at + 8 > data.Length) return null;
        int start;
        try { start = Bin.Rel32(data, at); }
        catch (ImportException) { return null; }
        int size = (int)Bin.U32(data, at + 4);
        if (size <= 0 || size > 32 * 1024 * 1024 || start < 0 || start + size > data.Length) return null;
        return data.AsSpan(start, size).ToArray();
    }

    static float[]? AsFloats(byte[] block)
    {
        int tight = Size * Size * 4;
        if (block.Length == tight)
        {
            var linear = new float[Size * Size];
            for (int i = 0; i < linear.Length; i++) linear[i] = Bin.F32(block, i * 4);
            return Uncover(FillZeros(linear));
        }
        var chosen = DecodeBlock(block, HeightLog2);
        if (chosen is null) return null;
        int zeros = chosen.Count(value => value == 0f);
        if (zeros > 64)
        {
            float rough = Roughness(chosen);
            foreach (int log2 in new[] { 0, 1, 2, 3, 5 })
            {
                var alt = DecodeBlock(block, log2);
                if (alt is null) continue;
                int altZeros = alt.Count(value => value == 0f);
                float altRough = Roughness(alt);
                if (altZeros * 2 < zeros && altRough <= rough)
                {
                    chosen = alt;
                    zeros = altZeros;
                    rough = altRough;
                }
            }
        }
        return Uncover(FillZeros(chosen));
    }

    static float[]? DecodeBlock(byte[] block, int log2)
    {
        if (OfTile(block, log2) is not { } linear) return null;
        var values = new float[Size * Size];
        for (int i = 0; i < values.Length; i++) values[i] = Bin.F32(linear, i * 4);
        return values;
    }

    static float[] FillZeros(float[] values)
    {
        var current = (float[])values.Clone();
        for (int pass = 0; pass < 2; pass++)
        {
            var next = (float[])current.Clone();
            for (int z = 0; z < Size; z++)
            for (int x = 0; x < Size; x++)
            {
                if (next[z * Size + x] != 0f) continue;
                float left = x > 0 ? next[z * Size + x - 1] : 0;
                float right = x + 1 < Size ? next[z * Size + x + 1] : 0;
                if (left != 0 && right != 0 && float.IsFinite(left) && float.IsFinite(right))
                    next[z * Size + x] = (left + right) * 0.5f;
                else if (x == Size - 1 && left != 0 && float.IsFinite(left)) next[z * Size + x] = left;
                else if (x == 0 && right != 0 && float.IsFinite(right)) next[z * Size + x] = right;
            }
            current = next;
        }
        return current;
    }

    static float[] Uncover(float[] values)
    {
        var output = new float[values.Length];
        for (int i = 0; i < values.Length; i++)
            output[i] = values[i] == 0f ? float.NaN : values[i];
        return output;
    }

    static float Roughness(float[] values)
    {
        double total = 0;
        int count = 0;
        for (int z = 0; z < Size - 1; z++)
        for (int x = 0; x < Size - 1; x++)
        {
            float here = values[z * Size + x];
            if (!float.IsFinite(here)) continue;
            float right = values[z * Size + x + 1];
            float down = values[(z + 1) * Size + x];
            if (float.IsFinite(right)) { total += Math.Abs(here - right); count++; }
            if (float.IsFinite(down)) { total += Math.Abs(here - down); count++; }
        }
        return count == 0 ? 1e9f : (float)(total / count);
    }

    sealed class Job
    {
        public Tile Tile { get; }
        public List<int> Samples { get; }
        public float?[][] Grid { get; }
        public List<(int Row, int Col, double X0, double Z0, double X1, double Z1)> Cells { get; }
        public HashSet<(int, int)> Keep { get; set; } = new();
        public bool[]? Holes { get; init; }
        public Job(Tile tile, List<int> samples, float?[][] grid, List<(int, int, double, double, double, double)> cells)
        {
            Tile = tile;
            Samples = samples;
            Grid = grid;
            Cells = cells;
        }
    }

    sealed record Cover(double Edge, double X0, double Z0, double X1, double Z1, List<int> Samples, HashSet<(int, int)> Kept);
}
