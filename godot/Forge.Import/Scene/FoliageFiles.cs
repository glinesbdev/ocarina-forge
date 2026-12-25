using System.Buffers.Binary;
using System.Text;

namespace OcarinaForge.Import;

/// <summary>
/// One clump of a <c>Foliage/Placement</c> file. <paramref name="X"/> and <paramref name="Y"/> are unit axes in the
/// world, and the third is their cross product.
/// </summary>
public readonly record struct FoliageInstance(int Species, Vec3 Position, double Scale, Vec3 X, Vec3 Y);

/// <summary>
/// A <c>Foliage/Placement/Scene/&lt;map&gt;/&lt;banc&gt;.LowTree.flnt</c> file: the kinds of clump a map has and where
/// each stands. <c>Ornament</c> files have the same layout. See <c>docs/formats/foliage.md</c>, "Foliage".
/// </summary>
public sealed class FoliagePlacementFile
{
    const int Header = 0x20, NameSize = 0x100, RecordSize = 0x40;

    /// <summary>The parameter files the clumps name, such as <c>Work/Foliage/ResShootBranch/….gyml</c>.</summary>
    public List<string> Species { get; } = [];
    public List<FoliageInstance> Instances { get; } = [];

    public static FoliagePlacementFile Read(ReadOnlySpan<byte> data)
    {
        if (data.Length < Header) throw new ImportException("foliage placement: the file is shorter than its header");
        uint names = Bin.U32(data, 0), count = Bin.U32(data, 4);
        if (Bin.U32(data, 8) != 2 || Header + (long)names * NameSize + (long)count * RecordSize > data.Length)
            throw new ImportException("foliage placement: not a layout this reads");
        var file = new FoliagePlacementFile();
        for (int i = 0; i < names; i++)
        {
            int at = Header + i * NameSize;
            file.Species.Add(Encoding.UTF8.GetString(data.Slice(at + 1, data[at])));
        }
        for (int i = 0; i < count; i++)
        {
            int at = Header + (int)names * NameSize + i * RecordSize;
            int species = Bin.U16(data, at + 0x30);
            if (species >= names) throw new ImportException($"foliage placement: clump {i} names kind {species} of {names}");
            file.Instances.Add(new FoliageInstance(species, Vector(data, at), Bin.F32(data, at + 0xC),
                Vector(data, at + 0x10), Vector(data, at + 0x20)));
        }
        return file;
    }

    static Vec3 Vector(ReadOnlySpan<byte> data, int at) =>
        new(Bin.F32(data, at), Bin.F32(data, at + 4), Bin.F32(data, at + 8));

    /// <summary>A file with no baked shade, for tests.</summary>
    public byte[] Write()
    {
        var data = new byte[Header + Species.Count * NameSize + Instances.Count * RecordSize];
        BinaryPrimitives.WriteInt32LittleEndian(data, Species.Count);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(4), Instances.Count);
        data[8] = 2;
        for (int i = 0; i < Species.Count; i++)
        {
            int at = Header + i * NameSize;
            data[at] = (byte)Encoding.UTF8.GetBytes(Species[i], data.AsSpan(at + 1, NameSize - 1));
        }
        for (int i = 0; i < Instances.Count; i++)
        {
            int at = Header + Species.Count * NameSize + i * RecordSize;
            var one = Instances[i];
            double[] values = [one.Position.X, one.Position.Y, one.Position.Z, one.Scale, one.X.X, one.X.Y, one.X.Z, 0,
                one.Y.X, one.Y.Y, one.Y.Z];
            for (int v = 0; v < values.Length; v++)
                BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(at + v * 4), (float)values[v]);
            BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(at + 0x30), (ushort)one.Species);
        }
        return data;
    }
}

/// <summary>A twig of a <see cref="ShootTree"/>, before any scale.</summary>
/// <param name="Parent">The twig it grows from, or -1 at the root.</param>
/// <param name="Start">Where a root twig starts. Any other starts at its parent's end.</param>
public readonly record struct ShootBone(int Parent, Vec3 Start, Vec3 Direction, double Length);

/// <summary>A leaf, a leaf clump, or a flower, on a twig.</summary>
/// <param name="Along">Where on the twig: 0 its start, 1 its end.</param>
public readonly record struct ShootLeaf(int Bone, double Along, Vec3 Direction, Vec3 Normal, double Size);

/// <summary>A <c>Foliage/NodeTreeShootLeaf</c> or <c>NodeTreeShootBranch</c> file: twigs, and what grows on them.</summary>
public sealed class ShootTree
{
    const int BoneAt = 0x10, LeafAt = 0x190, FlowerAt = 0x310, Most = 32, FileSize = 0x490;

    public List<ShootBone> Bones { get; } = [];
    public List<ShootLeaf> Leaves { get; } = [];
    public List<ShootLeaf> Flowers { get; } = [];

    public static ShootTree Read(ReadOnlySpan<byte> data)
    {
        if (data.Length < FileSize || data[0] > Most || data[1] > Most || data[2] > Most || data[3] != 1)
            throw new ImportException("foliage shoot: not a layout this reads");
        var tree = new ShootTree();
        double longest = Bin.F32(data, 4);
        for (int i = 0; i < data[0]; i++)
        {
            int at = BoneAt + i * 12;
            // A root holds where it starts, with 0x80 above. Any other twig holds a bit for each twig below it.
            uint below = Bin.U32(data, at);
            bool root = below >> 24 == 0x80;
            int parent = root || below == 0 ? -1 : 31 - System.Numerics.BitOperations.LeadingZeroCount(below);
            if (parent >= i) throw new ImportException($"foliage shoot: twig {i} grows from twig {parent}");
            tree.Bones.Add(new ShootBone(parent, root ? Direction(data, at) : default, Direction(data, at + 4),
                data[at + 7] / 255.0 * longest));
        }
        tree.Hold(tree.Leaves, data, LeafAt, data[1], Bin.F32(data, 8));
        tree.Hold(tree.Flowers, data, FlowerAt, data[2], Bin.F32(data, 12));
        return tree;
    }

    void Hold(List<ShootLeaf> held, ReadOnlySpan<byte> data, int from, int count, double largest)
    {
        for (int i = 0; i < count; i++)
        {
            int at = from + i * 12;
            // A slot with no twig grows nothing: the placement files' shade bytes, one for each leaf, leave it out.
            if (data[at] == 0xFF) continue;
            if (data[at] >= Bones.Count) throw new ImportException($"foliage shoot: leaf {i} is on twig {data[at]}");
            held.Add(new ShootLeaf(data[at], data[at + 1] / 255.0, Direction(data, at + 4), Direction(data, at + 8),
                data[at + 7] / 255.0 * largest));
        }
    }

    static Vec3 Direction(ReadOnlySpan<byte> data, int at) =>
        new((data[at] - 127) / 127.0, (data[at + 1] - 127) / 127.0, (data[at + 2] - 127) / 127.0);
}
