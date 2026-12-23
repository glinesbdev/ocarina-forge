using System.Buffers.Binary;
using System.Text;
using Xunit;

namespace OcarinaForge.Import.Tests;

public sealed class MaterialTintTests
{
    const ulong AlbedoSelect = 0x904FFCDCAE9E4A32, Graph = 0x0D8A1BD2BF2C9D42, OperandB = 0x462AA54FB388EA9E,
        Color1 = 0xE647277D46E8C1D8,
        SurfaceGraph = 0x7F4CB29D66246452;

    /// <summary>
    /// A made-up material at 0x100 with one on/off setting, these text settings, and two parameters: some other one,
    /// and <c>ns_param_color1</c>. With <paramref name="inOrder"/> its settings are in the order of the names, so it
    /// has no list of which one each value is for.
    /// </summary>
    static byte[] Material((ulong Name, string Value)[] settings, float r, float g, float b, bool inOrder = false)
    {
        const int material = 0x100, info = 0x200, shader = 0x300, names = 0x400, bits = 0x600, strings = 0x700,
            parameters = 0x800, values = 0x900, text = 0xA00;
        var data = new byte[0x1000];
        void Pointer(int at, int to) => BinaryPrimitives.WriteUInt64LittleEndian(data.AsSpan(at), (ulong)to);
        void Short(int at, int value) => BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(at), (ushort)value);
        void Key(int at, ulong name) => BinaryPrimitives.WriteUInt64LittleEndian(data.AsSpan(at), name);
        Pointer(material + 0x10, info);
        Pointer(material + 0x58, values);
        Pointer(info, shader);
        Pointer(info + 0x28, bits);
        Pointer(info + 0x30, strings);
        int indices = strings + settings.Length * 8;
        if (!inOrder) Pointer(info + 0x38, indices);
        Short(info + 0x46, 1);
        Short(info + 0x48, settings.Length + 1);
        Pointer(shader + 0x20, parameters);
        Pointer(shader + 0x40, names);
        Short(shader + 0x4A, 2);
        // The names in the file: the on/off setting's, then the others' in an order of their own.
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(names + 4), settings.Length + 1);
        Key(names + 8 + 16 + 8, 1);
        for (int i = 0; i < settings.Length; i++)
        {
            int slot = inOrder ? i + 1 : settings.Length - i;
            Key(names + 8 + 16 * (slot + 1) + 8, settings[i].Name);
            if (!inOrder) Short(indices + 2 * (i + 1), slot);
            int at = text + i * 0x20;
            Pointer(strings + i * 8, at);
            Short(at, settings[i].Value.Length);
            Encoding.ASCII.GetBytes(settings[i].Value).CopyTo(data, at + 2);
        }
        Key(parameters + 8, 2);
        Short(parameters + 18, 12);
        Key(parameters + 24 + 8, Color1);
        Short(parameters + 24 + 16, 16);
        Short(parameters + 24 + 18, 15);
        foreach (var (value, i) in new[] { r, g, b, 1f }.Select((value, i) => (value, i)))
            BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(values + 16 + i * 4), value);
        return data;
    }

    [Theory]
    [InlineData("4260383445")]
    [InlineData("1967602002")]
    [InlineData("2819834584")]
    [InlineData("2930859018")]
    [InlineData("241563724")]
    [InlineData("1953008850")]
    [InlineData("176268057")]
    [InlineData("1308668942")]
    public void ReadsTheColourOfTheLowerPictureOfTwo(string graph)
    {
        var data = Material([(AlbedoSelect, "200"), (Graph, graph)], 0.5f, 0.25f, 0.125f);
        Assert.Equal((new Vec3(0.5, 0.25, 0.125), false), MaterialTint.Read(data, 0x100));
        var white = Material([(AlbedoSelect, "200"), (Graph, graph)], 1, 1, 1);
        Assert.Equal((null, false), MaterialTint.Read(white, 0x100));
    }

    [Fact]
    public void KnowsAPictureTintedByItsVertices()
    {
        var data = Material([(AlbedoSelect, "200"), (Graph, "4056943199"), (OperandB, "300")], 0.5f, 0.25f, 0.125f);
        Assert.Equal((null, true), MaterialTint.Read(data, 0x100));
        var painted = Material([(AlbedoSelect, "200"), (Graph, "3861358452")], 1, 1, 1);
        Assert.Equal((null, true), MaterialTint.Read(painted, 0x100));
        var plaster = Material([(AlbedoSelect, "200"), (SurfaceGraph, "1408049530"), (OperandB, "300")], 1, 1, 1);
        Assert.Equal((null, true), MaterialTint.Read(plaster, 0x100));
    }

    [Fact]
    public void ReadsAMaterialWithoutAnIndexList()
    {
        var data = Material([(AlbedoSelect, "200"), (Graph, "4056943199"), (OperandB, "300")], 1, 1, 1, inOrder: true);
        Assert.Equal((null, true), MaterialTint.Read(data, 0x100));
        // Fewer settings than names and no list: which ones they are is not known.
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(0x200 + 0x48), 3);
        Assert.Equal(default, MaterialTint.Read(data, 0x100));
    }

    [Fact]
    public void LeavesAFormulaItDoesNotKnow()
    {
        Assert.Equal(default, MaterialTint.Read(Material([(AlbedoSelect, "200"), (Graph, "2486371964")], 0.5f, 0.2f, 0.1f), 0x100));
        Assert.Equal(default, MaterialTint.Read(Material([(Graph, "4260383445")], 0.5f, 0.2f, 0.1f), 0x100));
        // Too short for what it points to.
        Assert.Equal(default, MaterialTint.Read(Material([(AlbedoSelect, "200"), (Graph, "4260383445")], 0.5f, 0.2f, 0.1f)[..0x910], 0x100));
    }
}
