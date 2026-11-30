using System.Buffers.Binary;
using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Import.Tests;

public sealed class BakedCollisionTests
{
    [Fact]
    public void FindsThePlacementsWithABodyInTheirMapsFile()
    {
        string root = Path.Combine(Path.GetTempPath(), "forge-bake-" + Guid.NewGuid().ToString("N"));
        try
        {
            string dump = SyntheticDump.Write(root);
            Write("Town/Town_Child.Nin_Ounce_NVN2.bphsc", (0u, 0x11UL), (uint.MaxValue, 0x12UL));
            Write("Town/Town_Adult.Nin_Ounce_NVN2.bphsc", (0u, 0x13UL));
            Write("Field/Field_Child_X1_Z2.Nin_Ounce_NVN2.bphsc", (3u, 0x14UL));
            var folder = DumpFolder.Open(dump);
            // A row without a body has no collision, and the other age's file is another map's.
            Assert.Equal([0x11UL],
                BakedCollision.Placements(folder, "Banc/Town/Town_Child_Dynamic.bcett.byml.zs"));
            Assert.Equal([0x14UL],
                BakedCollision.Placements(folder, "Banc/Field/Field_Child_Static.bcett.byml.zs"));
            Assert.Empty(BakedCollision.Placements(folder, "Banc/Cave/Cave_Child_Static.bcett.byml.zs"));

            void Write(string path, params (uint First, ulong Hash)[] rows)
            {
                var data = new byte[0x30 + rows.Length * 0x20];
                "Phive\0"u8.CopyTo(data);
                BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(0x10), 0x30);
                BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(0x14), (uint)data.Length);
                for (int i = 0; i < rows.Length; i++)
                {
                    BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(0x30 + i * 0x20), rows[i].First);
                    BinaryPrimitives.WriteUInt64LittleEndian(data.AsSpan(0x38 + i * 0x20), rows[i].Hash);
                }
                string file = Path.Combine(dump, "romfs", "Phive", "StaticCompoundBody", path);
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                File.WriteAllBytes(file, data);
            }
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }
}
