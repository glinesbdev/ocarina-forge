using OcarinaForge.Import;
using Xunit;
using static OcarinaForge.Import.Tests.CollisionFixture;

namespace OcarinaForge.Import.Tests;

public sealed class BakedCollisionMoveTests
{
    [Fact]
    public void MovesAnActorsCollisionAndTheBoxesAboveIt()
    {
        var file = Simple((0x11, [0, 0, 0]), (0x12, [10, 0, 0]));
        var moved = BakedCollisionMove.Move(file, 0x11, At(0, 0, 0), At(0, 0, 7))!;

        Assert.Equal(file.Length, moved.Length);
        Assert.Equal([0f, 0, 7], Position(moved, 0));
        Assert.Equal([10f, 0, 0], Position(moved, 1));
        Same(([-0.5f, -0.5f, 6.5f], [0.5f, 0.5f, 7.5f]), Box(moved, 2, 2, 0));
        Same(Box(file, 2, 2, 1), Box(moved, 2, 2, 1));
        // The root's box holds both actors where they now are.
        Same(([-0.5f, -0.5f, -0.5f], [10.5f, 0.5f, 7.5f]), Box(moved, 2, 1, 0));
        // The actor and body tables are as they were.
        Assert.Equal(file.AsSpan(0, DataAt(file)).ToArray(), moved.AsSpan(0, DataAt(file)).ToArray());
    }

    [Fact]
    public void TurnsTheBoxWithTheActor()
    {
        var file = File([([0, 0, 0], [1, 1, 1])], [(0x11, 0, 0)], [0],
            [Node(), Node(new Lane([-2, 0, -0.5f], [2, 1, 0.5f], 0))]);
        var turned = BakedCollisionMove.Move(file, 0x11, At(0, 0, 0),
            new CollisionPose([0, 0, 0], [0, Math.PI / 2, 0], [1, 1, 1]))!;

        Same(([-0.5f, 0, -2], [0.5f, 1, 2]), Box(turned, 1, 1, 0));
        Assert.Equal(Math.Sin(Math.PI / 4), Turn(turned, 0)[1], 5);
        Assert.Equal(Math.Cos(Math.PI / 4), Turn(turned, 0)[3], 5);
    }

    [Fact]
    public void KeepsAPieceSetApartFromItsActorInPlaceBesideIt()
    {
        // The instance stands a metre along X from its actor, which turns a quarter about Y and moves along X.
        var file = File([([1, 0, 0], [1, 1, 1])], [(0x11, 0, 0)], [0],
            [Node(), Node(new Lane([0.5f, 0, -0.5f], [1.5f, 1, 0.5f], 0))]);
        var moved = BakedCollisionMove.Move(file, 0x11, At(0, 0, 0),
            new CollisionPose([5, 0, 0], [0, Math.PI / 2, 0], [1, 1, 1]))!;

        var at = Position(moved, 0);
        Assert.Equal(5, at[0], 4);
        Assert.Equal(-1, at[2], 4);
    }

    [Fact]
    public void FollowsNodesNamedFromOne()
    {
        var file = File([([0, 0, 0], [1, 1, 1]), ([4, 0, 0], [1, 1, 1])], [(0x11, 0, 0), (0x12, 1, 1)], [0, 1],
        [
            FlaggedNode(false, 0),
            FlaggedNode(false, 0, new Lane([-1, -1, -1], [5, 1, 1], 3)),
            FlaggedNode(true, 1, new Lane([-1, -1, -1], [1, 1, 1], 0), new Lane([3, -1, -1], [5, 1, 1], 1)),
        ]);
        var moved = BakedCollisionMove.Move(file, 0x12, At(4, 0, 0), At(4, 6, 0))!;

        Same(([3, 5, -1], [5, 7, 1]), Box(moved, 2, 2, 1));
        Same(([-1, -1, -1], [5, 7, 1]), Box(moved, 2, 1, 0));
    }

    [Fact]
    public void ChangesNothingItCannotMoveWhole()
    {
        var file = Simple((0x11, [0, 0, 0]));
        Assert.Null(BakedCollisionMove.Move(file, 0x99, At(0, 0, 0), At(1, 0, 0)));
        var bodiless = File([([0, 0, 0], [1, 1, 1])], [(0x11, uint.MaxValue, uint.MaxValue)], [0], [Node()]);
        Assert.Null(BakedCollisionMove.Move(bodiless, 0x11, At(0, 0, 0), At(1, 0, 0)));

        // A tree with no box for the instance would leave the moved collision where queries do not look.
        var lost = File([([0, 0, 0], [1, 1, 1])], [(0x11, 0, 0)], [0],
            [Node(), Node(new Lane([8, 8, 8], [9, 9, 9], 7))]);
        Assert.Contains("no box", Fails(lost, At(1, 0, 0)));
        Assert.Contains("zero or negative", Fails(file, new CollisionPose([1, 0, 0], [0, 0, 0], [-1, 1, 1])));
        Assert.Contains("body table", Fails(
            File([([0, 0, 0], [1, 1, 1])], [(0x11, 0, 4)], [0], [Node()]), At(1, 0, 0)));
        Assert.Contains("not a Phive", Fails(new byte[0x40], At(1, 0, 0)));
        Assert.Throws<ImportException>(() => BakedCollisionMove.Move(file.AsSpan(0, file.Length - 40).ToArray(),
            0x11, At(0, 0, 0), At(1, 0, 0)));

        static string Fails(byte[] data, CollisionPose to) =>
            Assert.Throws<ImportException>(() => BakedCollisionMove.Move(data, 0x11, At(0, 0, 0), to)).Message;
    }

    [Fact]
    public void ChangesEveryFileThatHoldsAnActorOrNone()
    {
        string root = Path.Combine(Path.GetTempPath(), "forge-move-" + Guid.NewGuid().ToString("N"));
        try
        {
            string dump = SyntheticDump.Write(root);
            // Actor 11 and 12 are in the first file. Actor 11 is also in the second, which cannot be patched for it.
            string first = Put("Town_Child_X0_Z0", Simple((0x11, [0, 0, 0]), (0x12, [10, 0, 0])), packed: true);
            Put("Town_Child_X0_Z1", File([([0, 0, 0], [1, 1, 1])], [(0x11, 0, 0)], [0],
                [Node(), Node(new Lane([8, 8, 8], [9, 9, 9], 7))]), packed: false);
            Put("Town_Child_X1_Z0", Simple((0x13, [0, 5, 0])), packed: false);
            var folder = DumpFolder.Open(dump);

            var result = BakedCollisionMove.Build(folder,
            [
                new("Banc/Town/Town_Child_Static.bcett.byml.zs", 0x11, "A", At(0, 0, 0), At(0, 0, 3)),
                new("Banc/Town/Town_Child_Dynamic.bcett.byml.zs", 0x12, "B", At(10, 0, 0), At(10, 0, 4)),
                new("Banc/Town/Town_Child_Static.bcett.byml.zs", 0x13, "C", At(0, 5, 0), At(0, 5, 2)),
                new("Banc/Town/Town_Child_Static.bcett.byml.zs", 0x14, "D", At(0, 0, 0), At(1, 0, 0)),
            ]);

            Assert.Equal(["B", "C"], result.Moved.Select(move => move.Name).Order());
            Assert.Equal(["A", "D"], result.Failed.Select(item => item.Move.Name).Order());
            Assert.Contains("Town_Child_X0_Z1", result.Failed.Single(item => item.Move.Name == "A").Why);
            Assert.Equal(2, result.Files.Count);
            var packed = result.Files.Single(file => file.Path == first).Data;
            // Packed as the game's file is.
            Assert.True(ZstdFrames.IsZstd(packed));
            var data = ZstdFrames.Decompress(packed, null);
            Assert.Equal([0f, 0, 0], Position(data, 0));
            Assert.Equal([10f, 0, 4], Position(data, 1));
            Assert.False(ZstdFrames.IsZstd(result.Files.Single(file => file.Path != first).Data));

            string Put(string name, byte[] data, bool packed)
            {
                string path = $"Phive/StaticCompoundBody/Town/{name}.bphsc" + (packed ? ".zs" : "");
                string file = Path.Combine(dump, "romfs", path);
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                System.IO.File.WriteAllBytes(file, packed ? ZstdFrames.Compress(data) : data);
                return path;
            }
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    static CollisionPose At(double x, double y, double z) => new([x, y, z], [0, 0, 0], [1, 1, 1]);

    static void Same((float[] Min, float[] Max) expected, (float[] Min, float[] Max) actual)
    {
        for (int axis = 0; axis < 3; axis++)
        {
            Assert.Equal(expected.Min[axis], actual.Min[axis], 4);
            Assert.Equal(expected.Max[axis], actual.Max[axis], 4);
        }
    }
}
