using System.Text.Json;
using Xunit;

namespace OcarinaForge.Import.Tests;

public class ImportTests
{
    static string Fixture(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", name);

    [Fact]
    public void V10TreeMatchesFixture()
    {
        var models = BfresReader.Read(File.ReadAllBytes(Fixture("v10-tree.bfres")));
        var expected = JsonSerializer.Deserialize<List<ExpectedModel>>(File.ReadAllText(Fixture("v10-tree.expected.json")), JsonOptions)!;
        Assert.Equal(expected[0].Name, models[0].Name);
        Assert.Empty(models[0].Notes);
        Assert.Equal(2, models[0].Parts.Count);
        for (int i = 0; i < 2; i++)
        {
            var part = models[0].Parts[i];
            var want = expected[0].Parts[i];
            Assert.Equal(want.Name, part.Name);
            Assert.Equal(want.Material, part.Material);
            Assert.Equal(want.Texture, part.Texture);
            Assert.Equal(want.AlbedoSampler, part.AlbedoSampler);
            Assert.Equal(want.Alpha, part.Alpha);
            Assert.Equal(want.DoubleSided, part.DoubleSided);
            Assert.Equal(want.Indices, part.Indices);
            Assert.Equal(want.Positions.Select(p => (p[0], p[1], p[2])), part.Positions.Select(p => (p.X, p.Y, p.Z)));
            Assert.Equal(want.Binds.Select(b => (b[0], b[1])), part.Binds);
        }
    }

    [Fact]
    public void MeshletMatchesFixture()
    {
        var models = BfresReader.Read(File.ReadAllBytes(Fixture("meshlet.bfres")));
        var part = Assert.Single(models[0].Parts);
        var expected = JsonSerializer.Deserialize<JsonElement>(File.ReadAllText(Fixture("meshlet.expected.json")));
        var positions = expected.GetProperty("positions").EnumerateArray().Select(item => (item[0].GetDouble(), item[1].GetDouble(), item[2].GetDouble())).ToList();
        Assert.Equal(positions, part.Positions.Select(p => (p.X, p.Y, p.Z)));
        Assert.Equal(expected.GetProperty("indices").EnumerateArray().Select(item => item.GetInt32()), part.Indices);
        var normal = part.Normals![0];
        Assert.Equal(0, normal.X, 4);
        Assert.Equal(0, normal.Y, 4);
        Assert.Equal(-1, normal.Z, 4);
        Assert.Equal((0, 0), (part.Uvs![0].U, part.Uvs[0].V));
        Assert.Equal((0.5, 0), (part.Uvs[1].U, part.Uvs[1].V));
    }

    [Fact]
    public void BancRoundTripReadsHashAndYaw()
    {
        var document = Byml.Load(File.ReadAllBytes(Fixture("banc.bcett.byml")));
        var actors = ActorList.Read(document, "static");
        var actor = Assert.Single(actors);
        Assert.Equal("Obj_Tree", actor.Gyaml);
        Assert.Equal(0x11UL, actor.Hash);
        Assert.Equal(1.5, actor.X);
        Assert.Equal(10, actor.Y);
        Assert.Equal(-3, actor.Z);
        Assert.Equal(Math.PI / 2, actor.Ry, 5);
        var moved = BindPose.Apply(actor.Matrix(), 1, 0, 0);
        Assert.Equal(1.5, moved.X, 5);
        Assert.Equal(10, moved.Y, 5);
        Assert.Equal(-4, moved.Z, 5);
    }

    [Fact]
    public void YawTakesLocalXToWorldMinusZ()
    {
        var matrix = BindPose.Matrix(0, 0, 0, 0, Math.PI / 2, 0, 1, 1, 1);
        var point = BindPose.Apply(matrix, 1, 0, 0);
        Assert.Equal(0, point.X, 5);
        Assert.Equal(0, point.Y, 5);
        Assert.Equal(-1, point.Z, 5);
    }

    [Fact]
    public void AnglesRebuildARotationIncludingAQuarterTurnAboutY()
    {
        double quarter = Math.PI / 2;
        double[] around = [0, 0.3, -1.1, quarter, -quarter, 3.1];
        double[] about = [0, 0.4, quarter, -quarter, quarter - 1e-4, -quarter + 1e-7, 2.5];
        foreach (double x in around)
        foreach (double y in about)
        foreach (double z in around)
        {
            // The editor holds rotations in single precision.
            double[] matrix = Array.ConvertAll(BindPose.Matrix(0, 0, 0, x, y, z, 1, 1, 1),
                value => (double)(float)value);
            var angles = BindPose.Angles(matrix[0], matrix[4], matrix[8], matrix[1], matrix[5], matrix[2], matrix[6]);
            var rebuilt = BindPose.Matrix(0, 0, 0, angles.X, angles.Y, angles.Z, 1, 1, 1);
            for (int i = 0; i < matrix.Length; i++) Assert.Equal(matrix[i], rebuilt[i], 2e-6);
        }
    }

    [Fact]
    public void Bc7StaysCompressed()
    {
        var image = Assert.Single(BntxReader.Read(SyntheticDump.Bark()));
        Assert.Equal(GpuCodec.Bc7, image.Codec);
        Assert.True(image.Srgb);
        Assert.Equal(64, image.Blocks.Length);
        Assert.NotEqual(8 * 8 * 4, image.Blocks.Length);
    }

    [Fact]
    public void Switch2GobOrderRoundTripsSixteenByteBlocks()
    {
        var linear = new byte[2 * 2 * 16];
        for (int i = 0; i < linear.Length; i++) linear[i] = (byte)(i * 17);
        var swizzled = BlockLinear.Swizzle(8, 8, 4, 4, 16, 0, 1, linear, BlockLinear.Switch2);
        var back = BlockLinear.Deswizzle(8, 8, 4, 4, 16, 0, 1, swizzled, BlockLinear.Switch2);
        Assert.Equal(linear, back);
        Assert.NotEqual(linear, swizzled);
    }

    /// <summary>The byte of a sample in a 512-byte GOB, by the game's order: bit 4 y0, 5 y1, 6 x0, 7 y2, 8 x1.</summary>
    static int InGob(int xBytes, int y) =>
        xBytes & 15 | (y & 1) << 4 | (y >> 1 & 1) << 5 | (xBytes >> 4 & 1) << 6 | (y >> 2 & 1) << 7 | (xBytes >> 5 & 1) << 8;

    [Theory]
    [InlineData(4)]
    [InlineData(8)]
    [InlineData(16)]
    public void EveryElementSizeUsesTheSwitch2GobOrder(int bytesPer)
    {
        int across = 64 / bytesPer;
        for (int y = 0; y < 8; y++)
        for (int x = 0; x < across; x++)
            Assert.Equal(InGob(x * bytesPer, y), BlockLinear.GobAddress(x, y, across, bytesPer, 1));
    }

    [Theory]
    [InlineData(0x1A01)]
    [InlineData(0x1D01)]
    public void ABlockLinearEightByteTextureReadsInTheSwitch2Order(int format)
    {
        // 16 by 8 blocks of 8 bytes: two GOBs side by side, each block holding its own number.
        var tiled = new byte[1024];
        var linear = new byte[1024];
        for (int y = 0; y < 8; y++)
        for (int x = 0; x < 16; x++)
        {
            int number = y * 16 + x;
            linear[number * 8] = (byte)number;
            tiled[x / 8 * 512 + InGob(x % 8 * 8, y)] = (byte)number;
        }
        var file = BntxReader.WriteLinear("Tiled", 64, 32, format, tiled);
        int header = (int)BitConverter.ToUInt64(file, (int)BitConverter.ToUInt64(file, 0x28));
        file[header + 0x12] = 0; // tile mode: block-linear
        Assert.Equal(linear, Assert.Single(BntxReader.Read(file)).Blocks);
    }

    [Fact]
    public void ASmallerLevelHasItsOwnBlockHeight()
    {
        // 32 by 32 blocks in blocks of 4 GOBs, then 16 by 16 blocks in blocks of 2, each block holding its own number.
        static (byte[] Linear, byte[] Tiled) Level(int side, int gobs)
        {
            var linear = new byte[side * side * 8];
            var tiled = new byte[side * side * 8];
            for (int y = 0; y < side; y++)
            for (int x = 0; x < side; x++)
            {
                int gob = y / (8 * gobs) * gobs * (side / 8) + x / 8 * gobs + y % (8 * gobs) / 8;
                var number = BitConverter.GetBytes((ushort)(y * side + x));
                number.CopyTo(linear, (y * side + x) * 8);
                number.CopyTo(tiled, gob * 512 + InGob(x % 8 * 8, y % 8));
            }
            return (linear, tiled);
        }
        var (large, largeTiled) = Level(32, 4);
        var (small, smallTiled) = Level(16, 2);
        var file = BntxReader.WriteLinearMips("Levels", 128, 128, 0x1D01, [largeTiled, smallTiled]);
        int header = (int)BitConverter.ToUInt64(file, (int)BitConverter.ToUInt64(file, 0x28));
        file[header + 0x12] = 0; // tile mode: block-linear
        file[header + 0x34] = 2; // block height: 4 GOBs
        Assert.Equal(large.Concat(small), Assert.Single(BntxReader.Read(file)).Blocks);
    }

    [Fact]
    public void ABlockLinearHeightTileReadsInTheSwitch2OrderToItsLastColumn()
    {
        // The picture has two samples more than the tile on every side.
        const int size = TerrainMesh.Size, stored = 260, border = 2, surface = 417792, gobsAcross = 17;
        var payload = new byte[0x40 + surface];
        BitConverter.GetBytes(0x14).CopyTo(payload, 0x2C);
        BitConverter.GetBytes(surface).CopyTo(payload, 0x30);
        static float Height(int x, int y) => 0.01f + y * 0.0002f + x * 0.0001f;
        for (int y = 0; y < stored; y++)
        for (int x = 0; x < stored; x++)
        {
            // Blocks of 16 GOBs, one above the other.
            int gob = y / 128 * 16 * gobsAcross + x / 16 * 16 + y % 128 / 8;
            BitConverter.GetBytes(Height(x, y)).CopyTo(payload, 0x40 + gob * 512 + InGob(x % 16 * 4, y % 8));
        }
        var heights = TerrainMesh.DecodeHeights(payload);
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
            Assert.Equal(Height(x + border, y + border), heights[y * size + x]);
    }

    [Fact]
    public void SarcRoundTrip()
    {
        var packed = SarcArchive.Pack(new Dictionary<string, byte[]> { ["a.txt"] = "hello"u8.ToArray(), ["b/c.bin"] = new byte[] { 1, 2, 3 } });
        var archive = new SarcArchive(packed);
        Assert.Equal("hello"u8.ToArray(), archive.Read("a.txt"));
        Assert.Equal(new byte[] { 1, 2, 3 }, archive.Read("b/c.bin"));
    }

    [Fact]
    public void FlightStaysAtOriginForZeroDtAndFinishesTheLoop()
    {
        var flight = new FieldFlight();
        var pose = flight.Sample(0);
        Assert.Equal(0, pose.X);
        Assert.Equal(190, pose.Y);
        Assert.Equal(0, pose.Z);
        Assert.Equal(150, pose.LookY);
        Assert.False(flight.Done);
        int frames = 0;
        while (!flight.Done && frames < 100000)
        {
            flight.Sample(FieldFlight.FrameDt);
            frames++;
        }
        Assert.True(flight.Done);
        var end = flight.Sample(FieldFlight.FrameDt);
        Assert.Equal(0, end.X, 4);
        Assert.Equal(0, end.Z, 4);
    }

    [Fact]
    public void AnActorThatIsATerrainIsDrawnWhereItStands()
    {
        string root = SyntheticDump.Write(Path.Combine(Path.GetTempPath(), "of-bed-" + Guid.NewGuid().ToString("N"))), romfs = Path.Combine(root, "romfs");
        try
        {
            string banc = Path.Combine(romfs, FieldLoader.DefaultBanc[..^3]), ground = Path.Combine(romfs, "TerrainArc", "Field");
            int before = FieldLoader.Load(DumpFolder.Open(root)).Terrain!.Positions.Count;
            var placed = (Dictionary<string, object?>)Byml.Load(File.ReadAllBytes(banc))!;
            ((List<object?>)placed["Actors"]!).Add(new Dictionary<string, object?>
                { ["Gyaml"] = "Bed_02", ["Hash"] = 77, ["Translate"] = new List<object?> { 10f, 200f, 20f } });
            File.WriteAllBytes(banc, BymlWriter.Dump(placed));
            // The tiles alone do not make a terrain: the index is in the actor's pack.
            Directory.CreateDirectory(Path.Combine(romfs, "TerrainArc", "Bed_02"));
            File.Copy(Path.Combine(ground, "ground.hght"), Path.Combine(romfs, "TerrainArc", "Bed_02", "ground.hght"));
            Assert.Equal(before, FieldLoader.Load(DumpFolder.Open(root)).Terrain!.Positions.Count);
            Directory.CreateDirectory(Path.Combine(romfs, "Pack", "Actor"));
            var pack = SarcArchive.Pack(new Dictionary<string, byte[]> { ["TerrainArc/Bed_02.tscb"] = File.ReadAllBytes(ground + ".tscb") });
            var dump = DumpFolder.Open(root);
            File.WriteAllBytes(Path.Combine(romfs, "Pack", "Actor", "Bed_02.pack.zs"), ZstdFrames.Compress(pack, null));
            var field = FieldLoader.Load(dump, rebakeTerrain: true);
            var terrain = field.Terrain!;
            Assert.Equal(2 * before, terrain.Positions.Count);
            Assert.Equal(terrain.Positions.Count, terrain.Normals!.Count);
            Assert.True(terrain.Indices.Max() < terrain.Positions.Count);
            Assert.Equal(250, terrain.Positions.Skip(before).Max(point => point.Y), 3);
            Assert.Equal(10 - 128, terrain.Positions.Skip(before).Min(point => point.X), 3);
            Assert.Contains("Pack/Actor/Bed_02.pack.zs#TerrainArc/Bed_02.tscb", field.TerrainSources);
            // The map's finer heights are not the bed's.
            Assert.Equal(250, field.TerrainWithBakedGround(new BakedFieldHeightMap())!.Positions.Max(point => point.Y), 3);
        }
        finally { Directory.Delete(root, true); }
    }

    [Theory]
    [InlineData("CmnTex_Map_WaterFall_Big_Gn3", true)]
    [InlineData("Water_WaterTemple_WaterSlope_A_Hgt", true)]
    [InlineData("Water_Kokiri_River_A_Alb", false)]
    [InlineData("Ground_Hgtown_A", false)]
    public void MasksAndHeightsAreNotAColour(string texture, bool expected) => Assert.Equal(expected, AlbedoRank.IsMaskOrHeight(texture));

    [Theory]
    [InlineData("CmnTex_Map_WaterFallRapid_C_1_Emm", true)]
    [InlineData("Water__Common_A_Nrm", true)]
    [InlineData("CmnTex_BakeDefault", false)]
    [InlineData("Rock_WaterTemple_BlueWall_A_Nrm", false)]
    public void FoamIsKnownByItsPictures(string texture, bool expected) => Assert.Equal(expected, ShapeFilter.IsWaterPicture(texture));

    [Fact]
    public void TheLowestGroundIsDrawnOnlyNearOtherGround()
    {
        // 256 m wide, a sample a metre. A strip of ground 1 m high on the left, and nothing but the lowest height elsewhere.
        const int size = TerrainMesh.Size;
        var heights = Enumerable.Range(0, size * size).Select(i => i % size <= 20 ? 0.5f : float.NaN).ToArray();
        var tile = new TerrainMesh.Tile { Name = "bed", Edge = 256, Heights = heights };
        TerrainMesh.AddFloor([tile], 1, 2);
        Assert.Equal((0.5f, 0f, 0f), (heights[20], heights[21], heights[28]));
        Assert.True(float.IsNaN(heights[30]) && float.IsNaN(heights[^1]));
        Assert.Equal(0f, heights[(size - 1) * size + 28]);
        // The foot of a cliff is not a floor.
        var cliff = new TerrainMesh.Tile { Name = "cliff", Edge = 256, Heights = Enumerable.Range(0, size * size).Select(i => i % size <= 20 ? 0.5f : float.NaN).ToArray() };
        TerrainMesh.AddFloor([cliff], 1, 100);
        Assert.True(float.IsNaN(cliff.Heights[21]));
        // Ground that is cut out is none, and a terrain without any stays empty.
        var empty = new TerrainMesh.Tile { Name = "none", Edge = 256, Heights = Enumerable.Repeat(float.NaN, size * size).ToArray(), Holes = new bool[size * size] };
        empty.Heights[500] = 0.5f;
        empty.Holes![500] = true;
        TerrainMesh.AddFloor([empty], 1, 2);
        Assert.True(float.IsNaN(empty.Heights[501]));
    }

    [Fact]
    public void AStrayHeightTakesTheOneBesideIt()
    {
        string root = SyntheticDump.Write(Path.Combine(Path.GetTempPath(), "of-stray-" + Guid.NewGuid().ToString("N")));
        try
        {
            var payload = File.ReadAllBytes(Path.Combine(root, "romfs", "TerrainArc", "Field", "ground.hght"));
            if (ZstdFrames.IsZstd(payload)) payload = ZstdFrames.Decompress(payload, null);
            BitConverter.GetBytes(-9.5f).CopyTo(payload, 0x40 + 4 * 300);
            Assert.All(TerrainMesh.DecodeHeights(payload), height => Assert.Equal(0.5f, height));
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void SyntheticFieldLoadsTerrainActorsAndBc7()
    {
        string root = SyntheticDump.Write(Path.Combine(Path.GetTempPath(), "of-synth-" + Guid.NewGuid().ToString("N")));
        try
        {
            var field = FieldLoader.Load(DumpFolder.Open(root));
            Assert.Equal(3, field.Actors.Count(actor => actor.Model is not null));
            var model = field.Actors[0].Model!;
            Assert.Equal(2, model.Parts.Count);
            Assert.True(field.Actors[0].Textures.ContainsKey("Bark_Alb"));
            Assert.Equal(64, field.Actors[0].Textures["Bark_Alb"].Blocks.Length);
            Assert.Equal(64, field.Bc7Bytes);
            Assert.NotNull(field.Terrain);
            Assert.InRange(field.Terrain!.Positions.Max(point => point.Y), 49.9, 50.1);
            string cache = Path.Combine(root, "cache", "field.ofm");
            model.Parts[0].Tint = new Vec3(0.5, 0.25, 2);
            model.Parts[1].VertexTint = [new Vec3(1, 0.5, 0), new Vec3(0, 0, 1)];
            ImportCache.Save(cache, field);
            var loaded = ImportCache.TryLoad(cache);
            Assert.NotNull(loaded);
            Assert.Equal(field.Actors.Count, loaded!.Actors.Count);
            Assert.Equal(model.Parts[0].Tint, loaded.Actors[0].Model!.Parts[0].Tint);
            Assert.Equal(model.Parts[1].VertexTint, loaded.Actors[0].Model!.Parts[1].VertexTint);
            Assert.Null(loaded.Actors[0].Model!.Parts[1].Tint);
            Assert.Equal(field.Terrain.Positions.Count, loaded.Terrain!.Positions.Count);
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [Fact]
    public void GodotMipChainCountsTheTailBlock()
    {
        Assert.Equal(158416, MipChain.Expected(341, 341, 4, 4, 16, false));
        Assert.Equal(174776, MipChain.Expected(512, 512, 4, 4, 8, false));
        Assert.Equal(20040, MipChain.Expected(171, 171, 4, 4, 8, false));
        var shortChain = new byte[158400];
        Assert.Equal(158416, MipChain.Fit(341, 341, 4, 4, 16, false, shortChain).Length);
    }

    [Fact]
    public void MipReaderKeepsTheLevelAfterTheBlockSizedOne()
    {
        byte[] level0 = new byte[64];
        byte[] level1 = new byte[16];
        byte[] level2 = new byte[16];
        level2[0] = 0xAB;
        var file = BntxReader.WriteLinearMips("Tail", 8, 8, 0x2001, new[] { level0, level1, level2 });
        var image = Assert.Single(BntxReader.Read(file));
        Assert.Equal(64 + 16 + 16, image.Blocks.Length);
        Assert.Equal(0xAB, image.Blocks[^16]);
    }

    [Fact]
    public void BoneIndexIsTheRawByte()
    {
        Assert.Equal(200, BfresReader.PaletteSlot(new byte[] { 200, 1, 2, 3 }, 0x010B, 0));
        Assert.Equal(255, BfresReader.PaletteSlot(new byte[] { 255, 0, 0, 0 }, 0x020B, 0));
        Assert.Equal(200, BfresReader.PaletteSlot(new byte[] { 200 }, 0x0302, 0));
        Assert.Equal(200, BfresReader.PaletteSlot(new byte[] { 200, 1 }, 0x0309, 0));
        Assert.Equal(200, BfresReader.PaletteSlot(new byte[] { 200, 1, 2, 3 }, 0x030B, 0));
    }

    [Fact]
    public void YawBoneBakesLocalXToWorldMinusZAndTheNormalFollows()
    {
        var turn = BindPose.Euler(0, Math.PI / 2, 0);
        var bones = new List<BindPose.Bone>
        {
            new(-1, 0, 0, 0, 0, 0, 0, 1, 1, 1, 1, 0, 0),
            new(0, 0, 0, 0, turn.X, turn.Y, turn.Z, turn.W, 1, 1, 1, 0x1000, 0),
            new(0, 4, 0, 0, 0, 0, 0, 1, 1, 1, 1, 0, -1),
        };
        var point = new List<(double X, double Y, double Z)> { (1, 0, 0) };
        BindPose.Bake(point, bones, Array.Empty<int>(), 1, null);
        Assert.InRange(point[0].X, -1e-4, 1e-4);
        Assert.InRange(point[0].Z, -1 - 1e-4, -1 + 1e-4);
        var placed = new List<(double X, double Y, double Z)> { (1, 0, 0), (0, 1, 0) };
        BindPose.Bake(placed, bones, new[] { 1, 2 }, 0, new[] { 0, 1 });
        Assert.InRange(placed[0].Z, -1 - 1e-4, -1 + 1e-4);
        Assert.InRange(placed[1].X, -1e-4, 1e-4);
        Assert.InRange(placed[1].Y, 1 - 1e-4, 1 + 1e-4);
        var quadRaw = new List<(double X, double Y, double Z)> { (0, 0, 0), (0, 1, 0), (0, 0, 1) };
        BindPose.Bake(quadRaw, bones, Array.Empty<int>(), 1, null);
        var quad = quadRaw.Select(p => new Vec3(p.X, p.Y, p.Z)).ToList();
        var normal = MeshNormals.Generate(quad, new List<int> { 0, 1, 2 })[0];
        Assert.InRange(normal.Z, -1 - 1e-4, -1 + 1e-4);
        Assert.InRange(normal.X, -1e-4, 1e-4);
    }

    [Fact]
    public void ATerrainTileWithNoMaterialsIsPaintedByTheLargerTileUnderIt()
    {
        const int size = TerrainMesh.Size;
        static T[] Fill<T>(Func<int, int, T> at)
        {
            var values = new T[size * size];
            for (int z = 0; z < size; z++)
            for (int x = 0; x < size; x++)
                values[z * size + x] = at(x, z);
            return values;
        }
        var heights = Fill((_, _) => 0.25f);
        // The larger tile: 3 west of x = 0 and 5 from there, blending toward 7. The largest: 9, never seen here.
        var large = new TerrainMesh.Tile
        {
            Name = "large", Edge = 512, Heights = heights,
            Layers = Fill((x, _) => x < 128 ? 3 : 5), LayerB = Fill((_, _) => 7), Blend = Fill((_, _) => 0.25f),
        };
        var largest = new TerrainMesh.Tile { Name = "largest", Edge = 1024, Heights = heights, Layers = Fill((_, _) => 9) };
        var bare = new TerrainMesh.Tile { Name = "bare", Edge = 128, Heights = heights };
        var own = new TerrainMesh.Tile { Name = "own", CenterX = 128, Edge = 128, Heights = heights, Layers = Fill((_, _) => 1) };

        var part = TerrainMesh.Build([largest, bare, large, own], 1, 100, (0, 0, 0), (-60, -60, 190, 60));

        for (int i = 0; i < part.Positions.Count; i++)
        {
            var at = part.Positions[i];
            if (Math.Abs(at.X) < 64 && Math.Abs(at.Z) < 64)
            {
                Assert.Equal(at.X < 0 ? 3 : 5, part.MaterialLayers![i]);
                Assert.Equal(7, part.MaterialLayerB![i]);
                Assert.Equal(0.25f, part.MaterialBlend![i]);
            }
            // (a point of the tile with its own materials, between the larger tile's points)
            else if (at.X == 96 && at.Z == 32)
                Assert.Equal(1, part.MaterialLayers![i]);
        }
        Assert.Contains(part.Positions, at => at.X == 32 && at.Z == 32);
        Assert.Contains(part.Positions, at => at.X == 96 && at.Z == 32);
        Assert.DoesNotContain(-1, part.MaterialLayers!);
    }

    [Fact]
    public void VolumesAreQuietAndPlantsAreNot()
    {
        Assert.Contains("volume", ActorList.SkipReason("ForbidAutoPlacementAreaBox"));
        Assert.Contains("volume", ActorList.SkipReason("VolumeFogArea"));
        Assert.Contains("cubemap", ActorList.SkipReason("Land_HyruleField_CubemapModel_A_01"));
        Assert.Contains("cubemap", ShapeFilter.OmitReason("CubemapOnly5", "Mt_CubemapOnly"));
        Assert.Contains("wheat", ActorList.SkipReason("Land_HrlField_FarWheat"));
        Assert.Equal("", ActorList.SkipReason("Land_HrlField_FarMountain_A_01"));
        Assert.Equal("", ActorList.SkipReason("Land_Tree_GenericBroadleaf_A_01"));
        Assert.Contains("marker", ActorList.SkipReason("Land_HrlField_Airwall_Outer_Boundary"));
        Assert.Contains("marker", ActorList.SkipReason("Obj_Gimmick_AnswerPosAnchor"));
        Assert.Equal("", ActorList.SkipReason("Land_Graveyard_Plants_A_08"));
    }

    [Fact]
    public void PackStringNamesTheModelFile()
    {
        string root = Path.Combine(Path.GetTempPath(), "of-model-" + Guid.NewGuid().ToString("N"));
        string romfs = Path.Combine(root, "romfs");
        Directory.CreateDirectory(Path.Combine(romfs, "Pack", "Actor"));
        Directory.CreateDirectory(Path.Combine(romfs, "Model"));
        File.WriteAllBytes(Path.Combine(romfs, "Model", "Plants.Plants_A.bfres"), File.ReadAllBytes(Fixture("v10-tree.bfres")));
        var pack = SarcArchive.Pack(new Dictionary<string, byte[]>
        {
            ["note.txt"] = System.Text.Encoding.ASCII.GetBytes("see Model/Plants.Plants_A.bfres please"),
        });
        File.WriteAllBytes(Path.Combine(romfs, "Pack", "Actor", "Land_Plant.pack"), pack);
        try
        {
            var found = ModelLocator.Find(DumpFolder.Open(root), "Land_Plant", new List<string>());
            Assert.NotNull(found);
            Assert.EndsWith("Model/Plants.Plants_A.bfres", found!.Path.Replace('\\', '/'));
            Assert.NotEmpty(found.Model.Parts);
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [Fact]
    public void MateGridPicksMaterialAUnlessBlendIsHigh()
    {
        const int tight = 257 * 257 * 4;
        var payload = new byte[0x40 + tight];
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(0x2C), 0x14);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(0x30), tight);
        for (int i = 0; i < 257 * 257; i++)
        {
            payload[0x40 + i * 4] = 3;
            payload[0x40 + i * 4 + 1] = 9;
            payload[0x40 + i * 4 + 2] = 0;
        }
        payload[0x40 + 2] = 200;
        var layers = TerrainMesh.ReadMate(payload, null);
        Assert.NotNull(layers);
        Assert.Equal(9, layers![0]);
        Assert.Equal(3, layers[1]);
        payload[0x40 + 2] = 0x7F;
        var halfway = TerrainMesh.ReadMateGrid(payload, null);
        Assert.NotNull(halfway);
        Assert.Equal(3, halfway!.Chosen[0]);
        Assert.Equal(9, halfway.Other[0]);
        Assert.InRange(halfway.Weight[0], 0.49f, 0.51f);
        Assert.Equal(200f / 255f, TerrainMesh.PairWeight(200, 0), 3);
    }

    [Fact]
    public void GroundThatMeetsAtATileEdgeIsLitAlikeAndEveryTriangleHasThreeCorners()
    {
        const int size = TerrainMesh.Size;
        // One slope, 1 up for 4 along x, over two tiles that meet at x = 0.
        TerrainMesh.Tile Slope(string name, double centre) => new()
        {
            Name = name, CenterX = centre, Edge = 256, Layers = new int[size * size],
            Heights = Enumerable.Range(0, size * size).Select(i => (float)((centre - 128 + i % size + 256) / 4)).ToArray(),
        };
        var part = TerrainMesh.Build([Slope("west", -128), Slope("east", 128)], 1, 1, (0, 0, 0), null);

        Assert.True(part.Positions.Count(at => at.X == 0 && at.Z == 0) >= 2);
        double up = 1 / Math.Sqrt(1 + 1 / 16d);
        Assert.All(part.Normals!, normal =>
        {
            Assert.Equal(up, normal.Y, 6);
            Assert.Equal(-up / 4, normal.X, 6);
        });
        int ground = 0;
        for (int i = 0; i < part.Indices.Count; i += 3)
        {
            var face = part.Indices.Skip(i).Take(3).ToArray();
            // (a skirt has two vertices at one place)
            if (face.Select(v => (part.Positions[v].X, part.Positions[v].Z)).Distinct().Count() < 3) continue;
            ground++;
            Assert.Equal([0, 1, 2], face.Select(v => part.MaterialCorner![v]).Order());
        }
        Assert.True(ground > 0);
    }

    [Fact]
    public void AGroundBuiltLaterUsesTheProjectsNumbersForItsMaterials()
    {
        static ImportedPart Ground() => new() { MaterialLayers = [0, 56, 9], MaterialLayerB = [-1, 9, 40] };
        var field = new ImportedField { Terrain = Ground(), RebuildTerrain = _ => Ground() };

        field.NumberTerrainLayers(new() { [0] = 0, [56] = 1, [9] = 2 });
        // The second picture could not be unpacked, so the third moves up.
        field.MoveTerrainLayers([0, -1, 1]);

        foreach (var part in new[] { field.Terrain, field.TerrainWithBakedGround(new BakedFieldHeightMap()) })
        {
            Assert.Equal([0, -1, 1], part!.MaterialLayers!);
            Assert.Equal([-1, 1, -1], part.MaterialLayerB!);
        }
    }

    [Fact]
    public void TerrainRebakeUsesWorldHeightsAndKeepsMaterialAndSkirt()
    {
        int sampleCount = TerrainMesh.Size * TerrainMesh.Size;
        var tile = new TerrainMesh.Tile
        {
            Edge = 1,
            Heights = Enumerable.Repeat(0.25f, sampleCount).ToArray(),
            Layers = Enumerable.Repeat(3, sampleCount).ToArray(),
        };
        var origin = (X: 64d, Y: 10d, Z: 64d);
        var original = TerrainMesh.Build([tile], 128, 20, origin, null);
        var rebaked = TerrainMesh.Build([tile], 128, 20, origin, null,
            bakedHeight: (x, z) => x == 0 && z == 0 ? null : 100 + x / 2);
        Assert.True(rebaked.Indices.Count > original.Indices.Count);
        Assert.Equal(new[] { 11d, 15d }, rebaked.Positions
            .Where(position => position.X == 0 && position.Z == 0)
            .Select(position => position.Y).Distinct().OrderBy(value => value));
        Assert.Equal(new[] { 97d, 101d }, rebaked.Positions
            .Where(position => position.X == 2 && position.Z == 0)
            .Select(position => position.Y).Distinct().OrderBy(value => value));
        Assert.All(rebaked.MaterialLayers!, layer => Assert.Equal(3, layer));
        Assert.NotNull(rebaked.Normals);
        Assert.Equal(rebaked.Positions.Count, rebaked.Normals.Count);
    }

    [Fact]
    public void HelpersAreSkippedAndPlantsStay()
    {
        Assert.Contains("marker", ActorList.SkipReason("LookAttentionActor_HidingHoleEntrance"));
        Assert.Contains("marker", ActorList.SkipReason("ShowToCameraPoint"));
        Assert.Contains("marker", ActorList.SkipReason("Obj_HorseJumpForbidHeight"));
        Assert.Equal("", ActorList.SkipReason("Land_Graveyard_Plants_A_08"));
        Assert.Equal("", ActorList.SkipReason("Land_kokiri_Plant_A_02_DropFixed_03"));
        Assert.Contains("Land_kokiri_Plant_A_02", ModelLocator.PlacementStems("Land_kokiri_Plant_A_02_DropFixed_03"));
        Assert.Contains("Land_Graveyard_Plants_A", ModelLocator.PlacementStems("Land_Graveyard_Plants_A_08"));
        Assert.Contains("Land_Graveyard_Plants", ModelLocator.PlacementStems("Land_Graveyard_Plants_A_08"));
        Assert.Contains("Land_LonLon_Plant_A", ModelLocator.PlacementStems("Land_LonLon_Plant_A_01"));
        Assert.Contains("Land_LonLon_Plant", ModelLocator.PlacementStems("Land_LonLon_Plant_A_01"));
        Assert.Contains("marker", ActorList.SkipReason("FairySpirit_AppearPoint_SunSong"));
        Assert.Contains("marker", ActorList.SkipReason("MiniGame_Supporter"));
        Assert.Contains("marker", ActorList.SkipReason("HrlField_Note_15"));
    }

    [Fact]
    public void DropFixedPlantUsesTheUnsuffixedFile()
    {
        string root = Path.Combine(Path.GetTempPath(), "of-plant-" + Guid.NewGuid().ToString("N"));
        string romfs = Path.Combine(root, "romfs");
        Directory.CreateDirectory(Path.Combine(romfs, "Model"));
        File.WriteAllBytes(Path.Combine(romfs, "Model", "Land_kokiri_Plant_A_02.Land_kokiri_Plant_A_02.bfres"), File.ReadAllBytes(Fixture("v10-tree.bfres")));
        try
        {
            var found = ModelLocator.Find(DumpFolder.Open(root), "Land_kokiri_Plant_A_02_DropFixed_03", new List<string>());
            Assert.NotNull(found);
            Assert.EndsWith("Model/Land_kokiri_Plant_A_02.Land_kokiri_Plant_A_02.bfres", found!.Path.Replace('\\', '/'));
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void BoundsBoxIsNotDrawn()
    {
        var box = new ImportedPart
        {
            Name = "bounds",
            Positions = Enumerable.Range(0, 8).Select(i => new Vec3(i, 0, 0)).ToList(),
        };
        var wall = new ImportedPart
        {
            Name = "wall",
            Positions = Enumerable.Range(0, 30).Select(i => new Vec3(i * 0.1, 1, 0)).ToList(),
            Uvs = Enumerable.Range(0, 30).Select(_ => new Vec2(0, 0)).ToList(),
        };
        var parts = new List<ImportedPart> { box, wall };
        ShapeFilter.Hide(parts);
        Assert.Contains("bounds", box.OmitReason);
        Assert.Equal("", wall.OmitReason);
        var slab = new ImportedPart
        {
            Name = "pPlane1",
            Material = "Mt_FieldSlab",
            Positions = Enumerable.Range(0, 40).Select(i => new Vec3(i * 0.5, 0, (i % 2) * 0.02)).ToList(),
        };
        var kept = new ImportedPart
        {
            Name = "cliff",
            Positions = Enumerable.Range(0, 12).Select(i => new Vec3(i, i, 1)).ToList(),
            Uvs = Enumerable.Range(0, 12).Select(_ => new Vec2(0, 0)).ToList(),
        };
        var field = new List<ImportedPart> { slab, kept };
        ShapeFilter.Hide(field);
        Assert.Contains("slab", slab.OmitReason);
        Assert.Contains("pPlane1", slab.OmitReason);
        Assert.Equal("", kept.OmitReason);
    }

    [Fact]
    public void SharedCliffAlbedoIsFoundInsideAShorterBntx()
    {
        string root = Path.Combine(Path.GetTempPath(), "of-tex-" + Guid.NewGuid().ToString("N"));
        string romfs = Path.Combine(root, "romfs", "Tex");
        Directory.CreateDirectory(romfs);
        File.WriteAllBytes(
            Path.Combine(romfs, "CmnTex_Rock.bntx"),
            BntxReader.WriteLinear("CmnTex_Rock_HrlField_UmeCliff_Near_A_Alb", 8, 8, 0x2006, new byte[64]));
        try
        {
            var library = new TextureLibrary(DumpFolder.Open(root));
            var image = library.Find(new ImportedModel(), "CmnTex_Rock_HrlField_UmeCliff_Near_A_Alb", Array.Empty<string>());
            Assert.NotNull(image);
            Assert.Contains("CmnTex_Rock.bntx", library.LastSource.Replace('\\', '/'));
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void GraveyardPlantUsesTheProjectFile()
    {
        string root = Path.Combine(Path.GetTempPath(), "of-grave-" + Guid.NewGuid().ToString("N"));
        string romfs = Path.Combine(root, "romfs");
        Directory.CreateDirectory(Path.Combine(romfs, "Model"));
        Directory.CreateDirectory(Path.Combine(romfs, "Pack", "Actor"));
        File.WriteAllBytes(Path.Combine(romfs, "Model", "Land_Graveyard_Plants.Land_Graveyard_Plants.bfres"), File.ReadAllBytes(Fixture("v10-tree.bfres")));
        var pack = SarcArchive.Pack(new Dictionary<string, byte[]>
        {
            ["note.txt"] = System.Text.Encoding.ASCII.GetBytes("Model/Land_LonLon_Plant.Land_LonLon_Plant.bfres"),
        });
        File.WriteAllBytes(Path.Combine(romfs, "Pack", "Actor", "Land_LonLon_Plant.pack"), pack);
        File.WriteAllBytes(Path.Combine(romfs, "Model", "Land_LonLon_Plant.Land_LonLon_Plant.bfres"), File.ReadAllBytes(Fixture("v10-tree.bfres")));
        try
        {
            var grave = ModelLocator.Find(DumpFolder.Open(root), "Land_Graveyard_Plants_A_08", new List<string>());
            Assert.NotNull(grave);
            Assert.EndsWith("Model/Land_Graveyard_Plants.Land_Graveyard_Plants.bfres", grave!.Path.Replace('\\', '/'));
            var lon = ModelLocator.Find(DumpFolder.Open(root), "Land_LonLon_Plant_A_01", new List<string>());
            Assert.NotNull(lon);
            Assert.EndsWith("Model/Land_LonLon_Plant.Land_LonLon_Plant.bfres", lon!.Path.Replace('\\', '/'));
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void LinearFskaSamplesTheTranslation()
    {
        var clips = FskaReader.Read(LinearClip(), 10);
        Assert.Single(clips);
        Assert.Equal("Walk", clips[0].Name);
        Assert.Equal(10, clips[0].FrameCount);
        Assert.False(clips[0].Euler);
        var bone = Assert.Single(clips[0].Bones);
        Assert.Equal("Root", bone.Bone);
        Assert.Equal(0, bone.Index);
        var start = bone.Keys.First(key => key.Frame == 0);
        var end = bone.Keys.First(key => key.Frame == 10);
        Assert.InRange(start.Px, -1e-4f, 1e-4f);
        Assert.InRange(end.Px, 10 - 1e-3f, 10 + 1e-3f);
        var mid = bone.Keys.FirstOrDefault(key => Math.Abs(key.Frame - 5) < 0.01f);
        if (mid is not null) Assert.InRange(mid.Px, 5 - 0.05f, 5 + 0.05f);
    }

    [Fact]
    public void EachBoneOfAMixedClipSaysHowItTurns()
    {
        var data = LinearClip();
        void U16(int at, ushort value) => System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(at), value);
        void U32(int at, uint value) => System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(at), value);
        void F32(int at, float value) => System.Buffers.Binary.BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(at), value);
        U32(0x104, 0x2200);
        // Angles: a quarter turn about X, with 1 after them as the game's files have.
        System.Buffers.Binary.BinaryPrimitives.WriteUInt64LittleEndian(data.AsSpan(0x210), 0x3A0);
        U32(0x228, 1 << 4);
        F32(0x3A0, MathF.PI / 2);
        F32(0x3AC, 1);
        var angles = Assert.Single(Assert.Single(FskaReader.Read(data, 10)).Bones).Keys[0];
        Assert.Equal(MathF.Sqrt(0.5f), angles.Rx, 4);
        Assert.Equal(MathF.Sqrt(0.5f), angles.Rw, 4);

        // A bone with the flag holds quaternions, and its one curve has whole ones: none, then a quarter turn about Y.
        U32(0x228, 0x100000 | 1 << 4);
        U16(0x290, 0x4081);
        U32(0x294, 0x20);
        U16(0x300, 0);
        U16(0x302, 10 * 32);
        for (int i = 0; i < 8; i++) F32(0x320 + i * 4, i switch { 3 => 1, 5 or 7 => MathF.Sqrt(0.5f), _ => 0 });
        var keys = Assert.Single(Assert.Single(FskaReader.Read(data, 10)).Bones).Keys;
        Assert.Equal(new[] { 0f, 10f }, keys.Select(key => key.Frame));
        Assert.Equal((0f, 0f, 0f, 1f), (keys[0].Rx, keys[0].Ry, keys[0].Rz, keys[0].Rw));
        Assert.Equal(MathF.Sqrt(0.5f), keys[1].Ry, 4);
        Assert.Equal(MathF.Sqrt(0.5f), keys[1].Rw, 4);
    }

    [Fact]
    public void CompactFskaUsesUnsignedKeysAndSeparateFrameValueAndSlopeScales()
    {
        var data = LinearClip();
        void U16(int at, ushort value) => System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(at), value);
        void F32(int at, float value) => System.Buffers.Binary.BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(at), value);
        U16(0x290, 0x4C06);
        data[0x300] = 0;
        data[0x301] = 20;
        F32(0x2A0, 0.5f);
        F32(0x2A4, 0.00025f);
        F32(0x2A8, 10f);
        F32(0x320, 0.1f);
        F32(0x324, -1f);
        U16(0x328, 0);
        U16(0x32A, 10);
        U16(0x32C, 40000);
        U16(0x32E, 20);
        var keys = Assert.Single(Assert.Single(FskaReader.Read(data, 10)).Bones).Keys;
        Assert.Equal(new[] { 0f, 5f, 10f }, keys.Select(key => key.Frame));
        Assert.Equal(10f, keys[0].Px, 4);
        Assert.Equal(13.75f, keys[1].Px, 4);
        Assert.Equal(20f, keys[2].Px, 4);
    }

    [Theory]
    [InlineData("TestActor", false, true)]
    [InlineData("Animal_Epona_Adult", false, true)]
    [InlineData("Animal_Epona_Child", true, false)]
    public void ActorAnimationReferenceRespectsTheChildEponaRig(string gyaml, bool retarget, bool importsClip)
    {
        string root = Path.Combine(Path.GetTempPath(), "of-animation-" + Guid.NewGuid().ToString("N"));
        string romfs = Path.Combine(root, "romfs");
        Directory.CreateDirectory(Path.Combine(romfs, "Model"));
        Directory.CreateDirectory(Path.Combine(romfs, "Pack", "Actor"));
        try
        {
            const string component = "Component/AnimationParam/Shared.engine__component__AnimationParam.bgyml";
            var actor = new Dictionary<string, object?>
            {
                ["Components"] = new Dictionary<string, object?> { ["AnimationRef"] = "?" + component },
            };
            var animation = new Dictionary<string, object?>
            {
                ["AnimationResources"] = new List<object?>
                {
                    new Dictionary<string, object?> { ["ModelProjectName"] = "Shared", ["IsRetarget"] = retarget },
                },
            };
            File.WriteAllBytes(Path.Combine(romfs, "Pack", "Actor", gyaml + ".pack"),
                SarcArchive.Pack(new Dictionary<string, byte[]>
                {
                    [$"Actor/{gyaml}.engine__actor__ActorParam.bgyml"] = BymlWriter.Dump(actor),
                    [component] = BymlWriter.Dump(animation),
                }));
            var clip = LinearClip();
            "FRES    "u8.CopyTo(clip);
            clip[0x0A] = 10;
            clip[0x0C] = 0xFF;
            clip[0x0D] = 0xFE;
            File.WriteAllBytes(Path.Combine(romfs, "Model", "Shared.anim.bfres"), clip);
            var resolved = new ResolvedModel
            {
                Model = new ImportedModel
                {
                    Name = "DifferentModel",
                    Skeleton = new List<ImportedBone> { new() { Name = "Other" }, new() { Name = "Root" } },
                },
            };
            var notes = new List<string>();
            var locator = new AnimationLocator(DumpFolder.Open(root));
            locator.Attach(gyaml, resolved, notes);
            Assert.Contains($"Pack/Actor/{gyaml}.pack#{component}", resolved.Model.AnimationSources);
            if (importsClip)
            {
                var first = Assert.Single(resolved.Model.Clips);
                Assert.Equal("Walk", first.Name);
                Assert.Contains("Model/Shared.anim.bfres", resolved.Model.AnimationSources);
                var second = new ResolvedModel
                {
                    Model = new ImportedModel { Skeleton = new List<ImportedBone> { new() { Name = "Root" } } },
                };
                locator.Attach(gyaml, second, notes);
                var secondClip = Assert.Single(second.Model.Clips);
                Assert.NotSame(first, secondClip);
                Assert.NotSame(Assert.Single(first.Bones), Assert.Single(secondClip.Bones));
                Assert.True(secondClip.KeysCompensated);
            }
            else
            {
                Assert.Empty(resolved.Model.Clips);
                Assert.DoesNotContain("Model/Shared.anim.bfres", resolved.Model.AnimationSources);
            }
            Assert.Empty(notes);
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void AstcSixBySixDecodesSrgbAlbedo()
    {
        // One LDR void-extent block with RGBA channels 255, 128, 0, 255.
        byte[] block = [0xFC, 0xFD, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0x80, 0x80, 0, 0, 0xFF, 0xFF];
        var image = Assert.Single(BntxReader.Read(BntxReader.WriteLinear("Albedo", 6, 6, 0x3106, block)));
        Assert.True(image.Srgb);
        Assert.Equal(6, image.BlockW);
        Assert.Equal(6, image.BlockH);
        var rgba = AstcPixels.DecodeMipZero(image);
        Assert.Equal(6 * 6 * 4, rgba.Length);
        Assert.All(rgba.Chunk(4), pixel => Assert.Equal(new byte[] { 255, 128, 0, 255 }, pixel));
    }

    static byte[] LinearClip()
    {
        var data = new byte[0x400];
        void U64(int at, ulong value) => System.Buffers.Binary.BinaryPrimitives.WriteUInt64LittleEndian(data.AsSpan(at), value);
        void U32(int at, uint value) => System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(at), value);
        void U16(int at, ushort value) => System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(at), value);
        void F32(int at, float value) => System.Buffers.Binary.BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(at), value);
        int StringAt(int at, string text)
        {
            var raw = System.Text.Encoding.UTF8.GetBytes(text);
            U16(at, (ushort)raw.Length);
            raw.CopyTo(data.AsSpan(at + 2));
            return at;
        }
        int walk = StringAt(0x360, "Walk");
        int root = StringAt(0x370, "Root");
        U64(0x58, 0x100);
        U64(0x60, 0x180);
        U32(0x184, 1);
        U64(0x1A0, (ulong)walk);
        data[0x100] = (byte)'F'; data[0x101] = (byte)'S'; data[0x102] = (byte)'K'; data[0x103] = (byte)'A';
        U64(0x108, (ulong)walk);
        U64(0x120, 0x340);
        U64(0x128, 0x200);
        U32(0x140, 10);
        U32(0x144, 1);
        U16(0x14C, 1);
        U64(0x200, (ulong)root);
        U64(0x208, 0x280);
        data[0x200 + 46] = 1;
        U16(0x340, 0);
        U64(0x280, 0x300);
        U64(0x288, 0x320);
        U16(0x290, 1 << 4);
        U16(0x292, 2);
        U32(0x294, 0x10);
        F32(0x2A0, 1);
        F32(0x2A8, 10);
        F32(0x300, 0);
        F32(0x304, 10);
        F32(0x320, 0);
        F32(0x324, 10);
        F32(0x328, 10);
        F32(0x32C, 0);
        return data;
    }

    [Fact]
    public void Bc4AndBc5StayOneAndTwoChannels()
    {
        var bc4 = BntxReader.Read(BntxReader.WriteLinear("Gn", 8, 8, 0x1D01, new byte[8 * 8 / 2]));
        Assert.Equal(GpuCodec.Bc4, bc4[0].Codec);
        Assert.Equal(8, bc4[0].BytesPerBlock);
        var bc5 = BntxReader.Read(BntxReader.WriteLinear("Nrm", 8, 8, 0x1E01, new byte[8 * 8]));
        Assert.Equal(GpuCodec.Bc5, bc5[0].Codec);
        Assert.Equal(16, bc5[0].BytesPerBlock);
    }

    [Fact]
    public void InvertAndDecomposeRoundTripAYaw()
    {
        var turn = BindPose.Euler(0, Math.PI / 2, 0);
        var matrix = BindPose.Trs(1, 2, 3, turn.X, turn.Y, turn.Z, turn.W, 1, 1, 1);
        var back = BindPose.Multiply(matrix, BindPose.Invert(matrix));
        Assert.InRange(back[0], 1 - 1e-6, 1 + 1e-6);
        Assert.InRange(back[5], 1 - 1e-6, 1 + 1e-6);
        Assert.InRange(Math.Abs(back[3]), 0, 1e-5);
        var decomposed = BindPose.Decompose(matrix);
        Assert.InRange(decomposed.Px, 1 - 1e-5, 1 + 1e-5);
        Assert.InRange(decomposed.Pz, 3 - 1e-5, 3 + 1e-5);
        Assert.InRange(decomposed.Ry, turn.Y - 1e-5, turn.Y + 1e-5);
    }

    [Fact]
    public void ScaleCompensationFoldsParentScaleIntoTheChild()
    {
        var model = Rig("ParentScale");
        model.Skeleton[0].Sx = model.Skeleton[0].Sy = model.Skeleton[0].Sz = 2;
        model.Skeleton[0].BindSx = model.Skeleton[0].BindSy = model.Skeleton[0].BindSz = 2;
        model.Skeleton[1].ScaleCompensate = true;
        model.Skeleton[1].Py = 1;
        SkinBinder.Apply(model);
        Assert.InRange(model.Skeleton[1].Py, 1 - 1e-4, 1 + 1e-4);
        Assert.InRange(model.Skeleton[1].Sy, 0.5 - 1e-4, 0.5 + 1e-4);
        Assert.True(model.Skeleton[1].RestCompensated);
    }

    [Fact]
    public void ASmallPoseStaysNearRestAndAWrongIndexBlowsTheBounds()
    {
        var calm = SkinnedQuad("Player_Adult", bone: 2);
        calm.Clips.Add(Move("Wait", "Hand", 2, 0, 2, 0.4f, 1));
        SkinBinder.Apply(calm);
        Assert.InRange(SkinBinder.WorstExtentRatio(calm), 0.5, 1.5);
        Assert.DoesNotContain(calm.SkinFindings, line => line.Contains("posed bounds", StringComparison.Ordinal));

        var blown = SkinnedQuad("Player_Child", bone: 1);
        blown.Clips.Add(Move("Wait", "Decoy", 1, 4, 0, 4, 8));
        SkinBinder.Apply(blown);
        Assert.True(SkinBinder.WorstExtentRatio(blown) > 3);
        Assert.Contains(blown.SkinFindings, line => line.Contains("posed bounds", StringComparison.Ordinal));
    }

    [Fact]
    public void ShapeTableBeatsAPaletteThatScalesTheWrongBone()
    {
        var model = SkinnedQuad("Player_Adult", bone: 0);
        model.Parts[0].SkinCount = 2;
        model.Parts[0].ShapeBones = new List<int> { 2 };
        model.MatrixPalette = new List<int> { 1, 2, 0 };
        model.SmoothMatrices = 3;
        model.Clips.Add(Move("Wait", "Decoy", 1, 4, 0, 4, 8));
        SkinBinder.Apply(model);
        Assert.Contains(model.SkinMapping, new[] { "shape", "shape-direct" });
        Assert.All(model.Parts[0].Weights!, skin => Assert.Equal(2, skin.A));
        Assert.InRange(SkinBinder.WorstExtentRatio(model), 0.5, 1.5);
    }

    [Fact]
    public void AShapeTableCannotRemapOnlySomeWeightedSlots()
    {
        var model = SkinnedQuad("MixedPalette", bone: 0);
        var part = model.Parts[0];
        part.ShapeBones.Add(2);
        part.Weights![3] = new VertexSkin(1, 0, 0, 0, 1, 0, 0, 0);
        model.MatrixPalette = new List<int> { 1, 2, 0 };
        model.SmoothMatrices = 3;
        model.Clips.Add(Move("Wait", "Decoy", 1, 4, 0, 4, 8));
        SkinBinder.Apply(model);
        Assert.DoesNotContain(model.SkinMapping, new[] { "shape", "shape-direct" });
    }

    [Fact]
    public void RigidTailBakesABoneLocalVertexOntoThatBone()
    {
        var model = Rig("Player_Child");
        model.Skeleton[2].Rigid = 0;
        model.MatrixPalette = new List<int> { 1, 2 };
        model.SmoothMatrices = 1;
        model.RigidMatrices = 1;
        model.Parts.Add(new ImportedPart
        {
            Name = "Hat",
            SkinCount = 1,
            Positions = new List<Vec3> { new(0, 0, 0), new(0.2, 0, 0), new(0, 0.2, 0), new(0.2, 0.2, 0) },
            Weights = new List<VertexSkin>
            {
                new(0, 0, 0, 0, 1, 0, 0, 0), new(0, 0, 0, 0, 1, 0, 0, 0),
                new(0, 0, 0, 0, 1, 0, 0, 0), new(0, 0, 0, 0, 1, 0, 0, 0),
            },
        });
        model.Clips.Add(Move("Wait", "Decoy", 1, 4, 0, 4, 8));
        SkinBinder.Apply(model);
        Assert.Equal("rigid-tail", model.SkinMapping);
        Assert.All(model.Parts[0].Positions, point => Assert.InRange(point.Y, 1.9, 2.3));
        Assert.InRange(SkinBinder.WorstExtentRatio(model), 0.5, 1.5);
    }

    [Fact]
    public void AnIndexPastTheSkeletonIsFlagged()
    {
        var model = SkinnedQuad("Cow", bone: 40);
        SkinBinder.Apply(model);
        Assert.Contains(model.SkinFindings, line => line.Contains("outside 0..2", StringComparison.Ordinal));
        Assert.All(model.Parts[0].Weights!, skin => Assert.Equal(0, skin.A));
    }

    static ImportedModel Rig(string name) => new()
    {
        Name = name,
        Skeleton = new List<ImportedBone>
        {
            new() { Name = "Root", Parent = -1, Rw = 1, Sx = 1, Sy = 1, Sz = 1, BindSx = 1, BindSy = 1, BindSz = 1, Rigid = -1 },
            new() { Name = "Decoy", Parent = 0, Px = 4, Rw = 1, Sx = 1, Sy = 1, Sz = 1, BindSx = 1, BindSy = 1, BindSz = 1, Rigid = -1 },
            new() { Name = "Hand", Parent = 0, Py = 2, Rw = 1, Sx = 1, Sy = 1, Sz = 1, BindSx = 1, BindSy = 1, BindSz = 1, Rigid = -1 },
        },
    };

    static ImportedModel SkinnedQuad(string name, int bone)
    {
        var model = Rig(name);
        var weight = new VertexSkin(bone, 0, 0, 0, 1, 0, 0, 0);
        model.Parts.Add(new ImportedPart
        {
            Name = "Body",
            SkinCount = 2,
            Positions = new List<Vec3> { new(0, 2, 0), new(0.3, 2, 0), new(0, 2.3, 0), new(0.3, 2.3, 0) },
            Weights = new List<VertexSkin> { weight, weight, weight, weight },
        });
        return model;
    }

    static ImportedClip Move(string name, string bone, int index, float x0, float y0, float x1, float scale) => new()
    {
        Name = name,
        FrameCount = 11,
        Bones = new List<ImportedBoneTrack>
        {
            new()
            {
                Bone = bone,
                Index = index,
                Keys = new List<ImportedPoseKey>
                {
                    new() { Frame = 0, Px = x0, Py = y0, Rw = 1, Sx = 1, Sy = 1, Sz = 1 },
                    new() { Frame = 10, Px = x1, Py = y0, Rw = 1, Sx = scale, Sy = scale, Sz = scale },
                },
            },
        },
    };

    static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true, PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    sealed class ExpectedModel
    {
        public string Name { get; set; } = "";
        public List<ExpectedPart> Parts { get; set; } = new();
    }

    sealed class ExpectedPart
    {
        public string Name { get; set; } = "";
        public string Material { get; set; } = "";
        public string Texture { get; set; } = "";
        public string AlbedoSampler { get; set; } = "";
        public string Alpha { get; set; } = "";
        [System.Text.Json.Serialization.JsonPropertyName("double_sided")]
        public bool DoubleSided { get; set; }
        public List<int> Indices { get; set; } = new();
        public List<double[]> Positions { get; set; } = new();
        public List<string[]> Binds { get; set; } = new();
    }
}
