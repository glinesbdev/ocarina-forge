using OcarinaForge.Import;
using Xunit;
using static OcarinaForge.Import.Tests.CompoundFixture;

namespace OcarinaForge.Import.Tests;

public sealed class BakedCollisionCopyTests : IDisposable
{
    const string Static = "Banc/Town/Town_Child_Static.bcett.byml.zs";
    const string Compound = "Phive/StaticCompoundBody/Town/Town_Child.bphsc.zs";
    const ulong New = 0x4000000000000001;

    readonly string _root = Path.Combine(Path.GetTempPath(), "forge-copy-" + Guid.NewGuid().ToString("N"));
    readonly string _dump;

    public BakedCollisionCopyTests() => _dump = SyntheticDump.Write(_root);

    public void Dispose() => Directory.Delete(_root, true);

    [Fact]
    public void GivesACopyBodiesLikeItsSources()
    {
        Banc(Static, (0x11, "Obj_Rock", [0, 0, 0]), (0x12, "Obj_Wall", [10, 0, 0]));
        // The wall has two bodies, the second a metre above it.
        var game = File(new Actor(0x11, [0f, 0, 0]), new Actor(0x12, [10f, 0, 0], [10f, 1, 0]));
        Put(Compound, game);
        var folder = DumpFolder.Open(_dump);

        var result = BakedCollisionCopy.Build(folder, [], [Copy(New, "Obj_Wall", At(10, 0, 7), 0x12)]);

        Assert.Empty(result.CopyFailed);
        Assert.Single(result.Copied);
        var file = Assert.Single(result.Files);
        Assert.Equal(Compound, file.Path);
        // Packed as the game's file is.
        Assert.True(ZstdFrames.IsZstd(file.Data));
        var read = Read(ZstdFrames.Decompress(file.Data, null));
        var before = Read(game);
        foreach (ulong hash in new ulong[] { 0x11, 0x12 })
        {
            Assert.Equal(before.Bodies[hash].Select(body => body.Position), read.Bodies[hash].Select(body => body.Position));
            Assert.Equal(before.Bodies[hash].Select(body => body.Min), read.Bodies[hash].Select(body => body.Min));
        }
        Assert.Equal(0x501u, read.SrtHashes[0x12]);
        Assert.Equal(unchecked((uint)New), read.SrtHashes[New]);
        var copied = read.Bodies[New];
        Assert.Equal([[10f, 0, 7], [10f, 1, 7]], copied.Select(body => body.Position));
        Assert.Equal([9.5f, 0.5f, 6.5f], copied[1].Min);
        Assert.Equal([10.5f, 1.5f, 7.5f], copied[1].Max);
        Assert.All(copied, body =>
        {
            Assert.Equal(1u, body.Material);
            Assert.Equal(before.Bodies[0x12][0].Shape, body.Shape);
            Assert.Equal(0x62, body.Flags);
        });
    }

    [Fact]
    public void TurnsAndScalesTheCopyAndItsBox()
    {
        Banc(Static, (0x11, "Obj_Rock", [0, 0, 0]));
        Put(Compound, File(new Actor(0x11, [0f, 0, 0])));
        var to = new CollisionPose([0, 0, 0], [0, Math.PI / 2, 0], [4, 1, 1]);

        var result = BakedCollisionCopy.Build(DumpFolder.Open(_dump), [], [Copy(New, "Obj_Rock", to, 0x11)]);

        var body = Read(Written(result)).Bodies[New][0];
        Assert.Equal([0f, 0, 0], body.Position);
        Assert.Equal([4f, 1, 1], body.Scale);
        Assert.Equal(Math.Sin(Math.PI / 4), body.Quat[1], 5);
        // It turns and scales now, and no longer moves its shape.
        Assert.Equal(0x6C, body.Flags);
        Assert.Equal(-2, body.Min[2], 4);
        Assert.Equal(2, body.Max[2], 4);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(6)]
    [InlineData(16)]
    public void KeepsTheTreeSoundAsNodesFill(int held)
    {
        var places = Enumerable.Range(0, held).Select(i => (Hash: 0x100UL + (uint)i, At: new[] { i * 3f, 0, 0 })).ToArray();
        Banc(Static, [.. places.Select(place => (place.Hash, "Obj_Rock", place.At))]);
        Put(Compound, File([.. places.Select(place => new Actor(place.Hash, place.At))]));
        // Many near one place, which fills its node again and again, and some far off.
        var copies = Enumerable.Range(0, 60).Select(i => Copy(New + (uint)i, "Obj_Rock",
            At(i % 5 == 0 ? -40 - i : i % 7, i % 3, i % 4), 0x100)).ToArray();

        var result = BakedCollisionCopy.Build(DumpFolder.Open(_dump), [], copies);

        Assert.Empty(result.CopyFailed);
        var read = Read(Written(result));
        Assert.Equal(held + 60, read.Bodies.Count);
        foreach (var copy in copies)
        {
            var body = Assert.Single(read.Bodies[copy.Hash]);
            Assert.Equal(copy.To.Translate.Select(value => (float)value), body.Position);
            Assert.Equal(body.Position.Select(value => value - 0.5f), body.Min);
        }
        Assert.InRange(read.Height, 3, 20);
    }

    [Fact]
    public void CopiesFromTheGamesFileWhateverElseTheExportMoved()
    {
        Banc(Static, (0x11, "Obj_Rock", [0, 0, 0]), (0x12, "Obj_Tree", [10, 0, 0]));
        Put(Compound, File(new Actor(0x11, [0f, 0, 0]), new Actor(0x12, [10f, 0, 0])));

        var result = BakedCollisionCopy.Build(DumpFolder.Open(_dump),
            [new CollisionMove(Static, 0x11, "Obj_Rock", At(0, 0, 0), At(0, -10000, 0))],
            [Copy(New, "Obj_Rock", At(5, 0, 0), 0x11)]);

        Assert.Single(result.Moved);
        var read = Read(Written(result));
        Assert.Equal([0f, -10000, 0], read.Bodies[0x11][0].Position);
        Assert.Equal([5f, 0, 0], read.Bodies[New][0].Position);
        Assert.Equal([4.5f, -0.5f, -0.5f], read.Bodies[New][0].Min);
    }

    [Fact]
    public void UsesAnotherPlacementOfTheActorWhereTheSourceIsNot()
    {
        // A map of two halves, each with a file of its own, and a second map that has no rock with collision.
        Banc(Static, (0x11, "Obj_Rock", [-5, 0, 0]), (0x12, "Obj_Rock", [5, 0, 0]));
        Banc("Banc/Cave/Cave_Child_Static.bcett.byml.zs", (0x21, "Obj_Rock", [0, 0, 0]));
        Put("Phive/StaticCompoundBody/Town/Town_Child_X0_Z0.bphsc.zs", File(new Actor(0x11, [-5f, 0, 0])));
        Put("Phive/StaticCompoundBody/Town/Town_Child_X1_Z0.bphsc.zs", File(new Actor(0x12, [5f, 0, 0])));
        Put("Phive/StaticCompoundBody/Cave/Cave_Child.bphsc.zs", File(new Actor(0x77, [0f, 0, 0])));
        Put("Phive/StaticCompoundBody/Town/Town_Child_X1_Z0.bphsc.zs", Shaped(File(new Actor(0x12, [5f, 0, 0])), 0xCD));

        var result = BakedCollisionCopy.Build(DumpFolder.Open(_dump), [],
        [
            // Placed in the other half, past its edge.
            Copy(New, "Obj_Rock", At(900, 0, 0), 0x11),
            // Taken to a map where none has collision: its shape comes along from the map it is in.
            new CollisionCopy("Banc/Cave/Cave_Child_Static.bcett.byml.zs", New + 1, "Obj_Rock", 1, At(0, 0, 0),
                new CollisionSource(Static, 0x11)),
        ]);

        Assert.Empty(result.CopyFailed);
        Assert.Equal(New + 1, Assert.Single(result.Brought).Hash);
        var town = Assert.Single(result.Files, file => file.Path.EndsWith("Town_Child_X1_Z0.bphsc.zs"));
        Assert.Equal([900f, 0, 0], Read(ZstdFrames.Decompress(town.Data, null)).Bodies[New][0].Position);
        var cave = Assert.Single(result.Files, file => file.Path.EndsWith("Cave_Child.bphsc.zs"));
        var read = Read(ZstdFrames.Decompress(cave.Data, null));
        var body = Assert.Single(read.Bodies[New + 1]);
        // The source's own shape, which stands in the file of its half of the town.
        Assert.All(Assert.Single(read.Bodies[New + 1]).Shape, value => Assert.Equal(0xAB, value));
        Assert.All(read.Bodies[0x77][0].Shape, value => Assert.Equal(0xAB, value));
        // Its material entry is appended after the one the cave had.
        Assert.Equal(1u, body.Material);
    }

    [Fact]
    public void BringsAnActorsCollisionToAMapThatNeverPlacesIt()
    {
        const string cave = "Banc/Cave/Cave_Child_Static.bcett.byml.zs";
        Banc(Static, (0x11, "Obj_House", [-5, 0, 0]), (0x12, "Obj_Bush", [5, 0, 0]));
        Banc(cave, (0x21, "Obj_Rock", [0, 0, 0]));
        // The house has two bodies. The bush has none.
        Put(Compound, Shaped(File(new Actor(0x11, [-5f, 0, 0], [-5f, 0, 0])), 0xCD));
        var game = File(new Actor(0x21, [0f, 0, 0]));
        Put("Phive/StaticCompoundBody/Cave/Cave_Child.bphsc.zs", game);
        var dump = DumpFolder.Open(_dump);
        CollisionCopy Placed(ulong hash, string name, double x) => new(cave, hash, name, (uint)hash, At(x, 0, 0), null);

        var result = BakedCollisionCopy.Build(dump, [],
            [Placed(New, "Obj_House", 3), Placed(New + 1, "Obj_House", 8), Placed(New + 2, "Obj_Bush", 12)]);

        Assert.Empty(result.CopyFailed);
        Assert.Equal([New, New + 1], result.Brought.Select(copy => copy.Hash));
        var written = Written(result);
        var read = Read(written);
        Assert.Equal(3, read.Bodies.Count);
        Assert.Equal([[3f, 0, 0], [3f, 0, 0]], read.Bodies[New].Select(body => body.Position));
        Assert.All(read.Bodies[New].Concat(read.Bodies[New + 1]),
            body => Assert.All(body.Shape, value => Assert.Equal(0xCD, value)));
        Assert.All(read.Bodies[0x21][0].Shape, value => Assert.Equal(0xAB, value));
        // Both houses share one copy of the shape and of its material entry.
        Assert.All(read.Bodies[New].Concat(read.Bodies[New + 1]), body => Assert.Equal(1u, body.Material));
        var one = Written(BakedCollisionCopy.Build(dump, [], [Placed(New, "Obj_House", 3)]));
        Assert.InRange(written.Length - one.Length, 1, 0x40 * 6 + 0x200);
        var actors = new BakedActors(dump);
        Assert.True(actors.Has("Obj_House", cave));
        Assert.False(actors.Has("Obj_Bush", cave));
        Assert.False(actors.Has("Obj_Unseen", cave));
    }

    [Fact]
    public void ReadsNoReferenceInAShapesRawData()
    {
        const string cave = "Banc/Cave/Cave_Child_Static.bcett.byml.zs";
        Banc(Static, (0x11, "Obj_House", [0, 0, 0]));
        Banc(cave, (0x21, "Obj_Rock", [0, 0, 0]));
        var town = WithRawData(new Actor(0x11, [0f, 0, 0]));
        // Bytes of the raw data that would read as the distance to the compound at the start of the data.
        int shape = town.AsSpan().IndexOf(Enumerable.Repeat((byte)0xAB, 0x40).ToArray());
        int data = town.AsSpan().IndexOf("DATA"u8) + 4;
        BitConverter.TryWriteBytes(town.AsSpan(shape + 0x28), (long)(data - shape - 0x28));
        Put(Compound, town);
        Put("Phive/StaticCompoundBody/Cave/Cave_Child.bphsc.zs", WithRawData(new Actor(0x21, [0f, 0, 0])));

        var result = BakedCollisionCopy.Build(DumpFolder.Open(_dump), [],
            [new CollisionCopy(cave, New, "Obj_House", 1, At(3, 0, 0), null)]);

        Assert.Empty(result.CopyFailed);
        Assert.Single(result.Brought);
    }

    [Theory]
    [InlineData(true)]
    // A map none of whose shapes has a mass does not say what one is.
    [InlineData(false)]
    public void BringsAShapesMassFromAfterOtherShapes(bool known)
    {
        const string cave = "Banc/Cave/Cave_Child_Static.bcett.byml.zs";
        Banc(Static, (0x11, "Obj_House", [0, 0, 0]));
        Banc(cave, (0x21, "Obj_Rock", [0, 0, 0]));
        Put(Compound, WithMass(new Actor(0x11, [0f, 0, 0])));
        var rock = new Actor(0x21, [0f, 0, 0]);
        Put("Phive/StaticCompoundBody/Cave/Cave_Child.bphsc.zs", known ? WithMass(rock) : File(rock));

        var result = BakedCollisionCopy.Build(DumpFolder.Open(_dump), [],
            [new CollisionCopy(cave, New, "Obj_House", 1, At(3, 0, 0), null)]);

        if (!known)
        {
            Assert.Empty(result.Brought);
            Assert.Contains("hknpShapeMassProperties", Assert.Single(result.CopyFailed).Why);
            return;
        }
        Assert.Empty(result.CopyFailed);
        var written = Written(result);
        byte[] shape = Assert.Single(Read(written).Bodies[New]).Shape;
        // The second shape between them stayed behind, so the mass is nearer than it was.
        int at = written.AsSpan().LastIndexOf(shape) + 8;
        long distance = BitConverter.ToInt64(written, at);
        Assert.Equal(0x38, distance);
        Assert.All(written.AsSpan((int)(at + distance), 0x40).ToArray(), value => Assert.Equal(0xCC, value));
    }

    [Theory]
    // The destination has no collision of the body's layer; the shape reaches outside itself; the source is one of a
    // group; and its collision stands apart from it, which for a new actor cannot be told from another's.
    [InlineData("layer", "nowhere to put")]
    [InlineData("shared", "shares with others")]
    [InlineData("grouped", "group of placements")]
    [InlineData("apart", "does not stand where")]
    public void SaysWhyCollisionCannotBeBrought(string broken, string why)
    {
        const string cave = "Banc/Cave/Cave_Child_Static.bcett.byml.zs";
        Banc(Static, (0x11, "Obj_House", [0, 0, 0]));
        Banc(cave, (0x21, "Obj_Rock", [0, 0, 0]));
        var town = File(new Actor(0x11, [broken == "apart" ? 2f : 0, 0, 0]) { Grouped = broken == "grouped" });
        if (broken == "layer") town[(int)BitConverter.ToUInt32(town, 0x1C) + 5] = 9;
        if (broken == "shared")
        {
            // A distance inside the shape that lands on the compound at the start of the data.
            int shape = town.AsSpan().IndexOf(Enumerable.Repeat((byte)0xAB, 0x40).ToArray());
            int data = town.AsSpan().IndexOf("DATA"u8) + 4;
            BitConverter.TryWriteBytes(town.AsSpan(shape + 8), (long)(data - shape - 8 + ((shape - data) & 7)));
        }
        Put(Compound, town);
        Put("Phive/StaticCompoundBody/Cave/Cave_Child.bphsc.zs", File(new Actor(0x21, [0f, 0, 0])));

        var result = BakedCollisionCopy.Build(DumpFolder.Open(_dump), [],
            [new CollisionCopy(cave, New, "Obj_House", 1, At(3, 0, 0), null)]);

        Assert.Empty(result.Files);
        Assert.Contains(why, Assert.Single(result.CopyFailed).Why);
    }

    [Fact]
    public void LeavesAloneWhatNeedsNoCollisionOrCannotBeTold()
    {
        Banc(Static, (0x11, "Obj_Rock", [0, 0, 0]), (0x12, "Obj_Tree", [10, 0, 0]), (0x13, "Obj_Pot", [20, 0, 0]),
            (0x14, "Obj_Pot", [22, 0, 0]), (0x15, "Obj_Gate", [30, 0, 0]), (0x16, "Obj_Fence", [40, 0, 0]),
            (0x17, "Obj_Fence", [45, 0, 0]), (0x18, "Obj_Sign", [50, 0, 0]), (0x19, "Obj_Sign", [55, 0, 0]));
        Put(Compound, File(new Actor(0x11, [0f, 0, 0]), new Actor(0x13, [20f, 0, 0]),
            new Actor(0x15, [30f, 0, 0]) { Grouped = true },
            // One fence's collision stands apart from it, and one has none of the other's second body.
            new Actor(0x16, [40f, 0, 0]), new Actor(0x17, [46f, 0, 0]),
            new Actor(0x18, [50f, 0, 0]), new Actor(0x19, [55f, 0, 0], [55f, 1, 0])));

        var result = BakedCollisionCopy.Build(DumpFolder.Open(_dump), [],
        [
            // Nothing to copy: the tree has no baked collision, and neither does an actor the map has none of.
            Copy(New, "Obj_Tree", At(1, 0, 0), 0x12),
            Copy(New + 1, "Obj_Tree", At(2, 0, 0)),
            Copy(New + 2, "Obj_Unseen", At(3, 0, 0)),
            // Some pots have collision and some do not.
            Copy(New + 3, "Obj_Pot", At(4, 0, 0)),
            Copy(New + 4, "Obj_Gate", At(5, 0, 0), 0x15),
            Copy(New + 5, "Obj_Fence", At(6, 0, 0)),
            Copy(New + 6, "Obj_Sign", At(7, 0, 0)),
            // A new rock gets what the map's rock has.
            Copy(New + 7, "Obj_Rock", At(8, 0, 0)),
        ]);

        Assert.Equal(New + 7, Assert.Single(result.Copied).Hash);
        Assert.Equal([New + 3, New + 4, New + 5, New + 6], result.CopyFailed.Select(item => item.Copy.Hash).Order());
        Assert.Contains("only some", Why(New + 3));
        Assert.Contains("group of placements", Why(New + 4));
        Assert.Contains("do not all have the same collision", Why(New + 5));
        Assert.Contains("do not all have the same collision", Why(New + 6));
        Assert.Equal(8, Read(Written(result)).Bodies.Count);

        string Why(ulong hash) => result.CopyFailed.Single(item => item.Copy.Hash == hash).Why;
    }

    [Theory]
    // The lookup table, the count of bodies, a node's parent, and the node an instance names.
    [InlineData("lookup")]
    [InlineData("count")]
    [InlineData("parent")]
    [InlineData("leaf")]
    [InlineData("section")]
    public void ChangesNothingInAFileItDoesNotKnow(string broken)
    {
        Banc(Static, (0x11, "Obj_Rock", [0, 0, 0]));
        var file = File(new Actor(0x11, [0f, 0, 0]));
        int data = file.AsSpan().IndexOf("DATA"u8) + 4;
        // The tree's two nodes follow the one instance.
        int node = data + 0xC0 + 0x40 + 128;
        int at = broken switch
        {
            "lookup" => (int)BitConverter.ToUInt32(file, 0x14),
            "count" => 0xC510 + 20,
            "parent" => node + 0x78,
            "leaf" => data + 0xC0 + 0x1D,
            _ => 0x28C + 4,
        };
        file[at] ^= 0x01;
        Put(Compound, file);

        var result = BakedCollisionCopy.Build(DumpFolder.Open(_dump), [], [Copy(New, "Obj_Rock", At(1, 0, 0), 0x11)]);

        Assert.Empty(result.Files);
        Assert.Empty(result.Copied);
        Assert.Contains(Compound, Assert.Single(result.CopyFailed).Why);
    }

    static CollisionPose At(double x, double y, double z) => new([x, y, z], [0, 0, 0], [1, 1, 1]);

    static CollisionCopy Copy(ulong hash, string name, CollisionPose to, ulong? source = null) => new(Static, hash,
        name, (uint)hash, to, source is { } from ? new CollisionSource(Static, from) : null);

    static byte[] Written(BakedChanges result) =>
        ZstdFrames.Decompress(Assert.Single(result.Files).Data, null);

    void Banc(string path, params (ulong Hash, string Name, float[] At)[] actors) => Write(path,
        ZstdFrames.Compress(BymlWriter.Dump(new Dictionary<string, object?>
        {
            ["Actors"] = actors.Select(actor => (object?)new Dictionary<string, object?>
            {
                ["Gyaml"] = actor.Name,
                ["Hash"] = new BymlU64(actor.Hash),
                ["Translate"] = actor.At.Select(value => (object?)value).ToList(),
            }).ToList(),
        })));

    void Put(string path, byte[] data) => Write(path, ZstdFrames.Compress(data));

    void Write(string path, byte[] data)
    {
        string file = Path.Combine(_dump, "romfs", path.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        System.IO.File.WriteAllBytes(file, data);
    }
}
