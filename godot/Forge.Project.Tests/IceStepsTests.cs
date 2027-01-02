using System.Buffers.Binary;
using System.Text;
using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

/// <summary>Plain steps for young Link where a mod puts ice under him, on a made-up command file and made-up collision.</summary>
[Trait("Area", "Maps")]
public sealed class IceStepsTests
{
    /// <summary>A command file with a clip node for each name, and one node of another kind first.</summary>
    static byte[] Commands(params string[] clips)
    {
        const int nodes = 0x40, size = 0x24;
        int bodies = nodes + size * (clips.Length + 1), names = bodies + 0x10 * clips.Length;
        var text = new List<byte> { 0 };
        byte[] data = new byte[names];
        "ASB "u8.CopyTo(data);
        Put(0x14, clips.Length + 1);
        Put(0x18, nodes);
        Put(0x3C, names);
        for (int i = 0; i < clips.Length; i++)
        {
            int node = nodes + size * (i + 1), body = bodies + 0x10 * i;
            BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(node), 3);
            Put(node + 8, body);
            Put(body + 4, text.Count);
            text.AddRange([.. Encoding.UTF8.GetBytes(clips[i]), 0]);
        }
        return [.. data, .. text];

        void Put(int at, int value) => BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(at), value);
    }

    static List<string> Clips(byte[] data)
    {
        int count = BitConverter.ToInt32(data, 0x14), names = BitConverter.ToInt32(data, 0x3C);
        return [.. Enumerable.Range(1, count - 1).Select(i =>
        {
            int at = names + BitConverter.ToInt32(data, BitConverter.ToInt32(data, 0x40 + 0x24 * i + 8) + 4);
            return Encoding.UTF8.GetString(data, at, Array.IndexOf(data, (byte)0, at) - at);
        })];
    }

    [Fact]
    public void AStepOnIceHeHasNoClipForBecomesHisPlainOne()
    {
        var has = new HashSet<string> { "Move_Run_Ed_FootL", "Move_Run", "Move_Walk", "Move_Turn", "Move_Turn_Ice", "Wait" };
        string[] asked = ["Move_Run", "Move_Walk", "Move_Run_Ed_FootL", "Move_Turn", "Move_Run_Ice", "Move_Run_Ice_Ed_L", "Move_Walk_To_Ice", "Move_Turn_Ice", "Move_Nowhere_Ice", "Wait", "Move_Run_Icebox"];
        byte[] file = Commands(asked);
        var (data, changed) = IceSteps.Changed(file, has);
        Assert.Equal(3, changed);
        Assert.Equal(["Move_Run", "Move_Walk", "Move_Run_Ed_FootL", "Move_Turn", "Move_Run", "Move_Run_Ed_FootL", "Move_Walk", "Move_Turn_Ice", "Move_Nowhere_Ice", "Wait", "Move_Run_Icebox"], Clips(data));
        Assert.Equal(file.Length, data.Length);
        // Done once, there is nothing left to do.
        Assert.Equal(0, IceSteps.Changed(data, has).Changed);
        Assert.Throws<ImportException>(() => IceSteps.Changed([1, 2, 3], has));
    }

    [Fact]
    public void IceIsToldByTheCollisionsMaterials()
    {
        byte[] data = new byte[0xC600];
        "Phive"u8.CopyTo(data);
        uint[] materials = [0x07, 0x0F, 0x05, 0x2D, 0x0F];
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(0x20), 0xC540);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(0xC510 + 24), materials.Length);
        for (int i = 0; i < materials.Length; i++) BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(0xC540 + 0x10 * i), materials[i]);
        Assert.Equal(3, IceSteps.Count(data));
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(0xC510 + 24), 1000);
        Assert.Equal(0, IceSteps.Count(data));
        Assert.Equal(0, IceSteps.Count([1, 2]));
    }
}
