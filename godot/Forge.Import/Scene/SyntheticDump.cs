namespace OcarinaForge.Import;

/// <summary>A tiny dump with no Nintendo assets, used by the headless self-test and the unit tests.</summary>
public static class SyntheticDump
{
    public static string Write(string root)
    {
        string romfs = Path.Combine(root, "romfs");
        Directory.CreateDirectory(Path.Combine(romfs, "Banc", "HyruleField"));
        Directory.CreateDirectory(Path.Combine(romfs, "Banc", "GameBancParam"));
        Directory.CreateDirectory(Path.Combine(romfs, "Model"));
        Directory.CreateDirectory(Path.Combine(romfs, "Tex"));
        Directory.CreateDirectory(Path.Combine(romfs, "TerrainArc", "Field"));
        File.WriteAllBytes(Path.Combine(romfs, "Model", "Obj_Tree.Obj_Tree.bfres"), TreeBytes());
        File.WriteAllBytes(Path.Combine(romfs, "Tex", "Bark_Alb.bntx"), Bark());
        File.WriteAllBytes(Path.Combine(romfs, "Banc", "HyruleField", "HyruleField_Child_Static.bcett.byml"), Banc(new (double, double, double, double)[]
        {
            (1.5, 10, -3, 0),
            (8, 10, 4, Math.PI / 2),
        }));
        File.WriteAllBytes(Path.Combine(romfs, "Banc", "HyruleField", "HyruleField_Child_Dynamic.bcett.byml"), Banc(new[]
        {
            (20.0, 10.0, 0.0, 0.0),
        }));
        File.WriteAllBytes(
            Path.Combine(romfs, "Banc", "GameBancParam", "HyruleField_Child.game__banc__GameBancParam.bgyml"),
            BymlWriter.Dump(new Dictionary<string, object?>
            {
                ["TerrainSceneName"] = "Field",
                ["TerrainScenePosition"] = new Dictionary<string, object?> { ["X"] = 0f, ["Y"] = 0f, ["Z"] = 0f },
            }));
        File.WriteAllBytes(Path.Combine(romfs, "TerrainArc", "Field.tscb"), Tscb());
        Directory.CreateDirectory(Path.Combine(romfs, "Event", "EventFlow"));
        var events = SyntheticEventFlow.Sample();
        foreach (var file in new[] { events.Flow, events.Timeline })
            File.WriteAllBytes(Path.Combine(romfs, "Event", "EventFlow", file.Name + ".bfevfl"), SyntheticEventFlow.Write(file));
        Directory.CreateDirectory(Path.Combine(romfs, "Mals"));
        File.WriteAllBytes(Path.Combine(romfs, "Mals", "USen.Product.110.sarc"), SarcArchive.Pack(new Dictionary<string, byte[]>
        {
            ["ActorMsg/Tree.msbt"] = SyntheticMsbt.Write([("Name", "A \"quiet\" tree"u8.ToArray())]),
        }));
        File.WriteAllBytes(Path.Combine(romfs, "TerrainArc", "Field", "ground.hght"), Height());
        WriteFoliage(romfs);
        return root;
    }

    /// <summary>
    /// Two leaf clumps for the child Hyrule Field: a branch of a 2 m trunk with a twig, holding one clump of one leaf.
    /// </summary>
    static void WriteFoliage(string romfs)
    {
        void Put(string path, byte[] data)
        {
            string disk = Path.Combine(romfs, path);
            Directory.CreateDirectory(Path.GetDirectoryName(disk)!);
            File.WriteAllBytes(disk, data);
        }
        const string branch = "Work/Foliage/ResShootBranch/Test_Branch.game__foliage__ResShootBranch.gyml";
        var placed = new FoliagePlacementFile { Species = { branch } };
        placed.Instances.Add(new FoliageInstance(0, new Vec3(1.5, 14, -3), 1, new Vec3(1, 0, 0), new Vec3(0, 1, 0)));
        placed.Instances.Add(new FoliageInstance(0, new Vec3(200, 14, 4), 0.5, new Vec3(0, 0, 1), new Vec3(0, 1, 0)));
        Put("Foliage/Placement/Scene/HyruleField/HyruleField_Child.LowTree.flnt", placed.Write());
        Put("Foliage/ResShootBranch/Test_Branch.game__foliage__ResShootBranch.bgyml", BymlWriter.Dump(new Dictionary<string, object?>
        {
            ["BoneLengthScale"] = 0.5f, ["RootSizeScale"] = 2f, ["SizeScale"] = 0.5f, ["BoneWidthScale"] = 0.03f,
            ["BoneTexName"] = "Work/Foliage/ResTexName/Missing.game__foliage__ResTexName.gyml",
            ["ResNodeTree"] = "Work/Foliage/ResNodeTreeShootBranch/Test_Branch.foliage.game__foliage__ResNodeTreeShootBranch.gyml",
            ["ShootLeafList"] = new List<object?> { "Work/Foliage/ResShootLeaf/Test_Leaf.game__foliage__ResShootLeaf.gyml" },
        }));
        Put("Foliage/ResShootLeaf/Test_Leaf.game__foliage__ResShootLeaf.bgyml", BymlWriter.Dump(new Dictionary<string, object?>
        {
            ["LeafSizeScale"] = 0.5f, ["LeafAspect"] = 0.5f, ["RootSizeScale"] = 3f,
            ["LeafTexName"] = "Work/Foliage/ResTexName/Test_Leaf.game__foliage__ResTexName.gyml",
            ["ResNodeTree"] = "Work/Foliage/ResNodeTreeShootLeaf/Test_Leaf.foliage.game__foliage__ResNodeTreeShootLeaf.gyml",
        }));
        // A trunk straight up, and a twig from its end along +X that holds a clump standing straight up.
        Put("Foliage/NodeTreeShootBranch/Test_Branch.foliage.flnt", ShootTreeBytes(2, 1,
            [(0x807F7F7F, 127, 254, 127, 255), (1, 254, 127, 127, 127)],
            [(1, 127, 254, 127, 255, 127, 127, 254)]));
        // A clump of one leaf along +X on a stalk of no length.
        Put("Foliage/NodeTreeShootLeaf/Test_Leaf.foliage.flnt", ShootTreeBytes(1, 1,
            [(0x807F7F7F, 127, 254, 127, 0)], [(0, 254, 127, 127, 255, 127, 254, 127)]));
        Put("Foliage/ResTexArray/ShootLeaf.game__foliage__ResTexArray.bgyml", BymlWriter.Dump(new Dictionary<string, object?>
        {
            ["TexList"] = new List<object?> { "Work/Foliage/ResTexName/Test_Leaf.game__foliage__ResTexName.gyml" },
        }));
        Put("Tex/Foliage_ShootLeaf_Alb.bntx", BntxReader.WriteLinear("Foliage_ShootLeaf_Alb", 8, 8, 0x2006, new byte[64]));
    }

    /// <summary>A shoot tree file. A twig is its first word, its direction, and its length; a leaf or flower also has a normal.</summary>
    public static byte[] ShootTreeBytes(float longest, float largest, (uint Below, byte X, byte Y, byte Z, byte Length)[] bones,
        (byte Bone, byte X, byte Y, byte Z, byte Size, byte Nx, byte Ny, byte Nz)[] leaves,
        params (byte Bone, byte X, byte Y, byte Z, byte Size, byte Nx, byte Ny, byte Nz)[] flowers)
    {
        var data = new byte[0x490];
        data[0] = (byte)bones.Length;
        data[1] = (byte)leaves.Length;
        data[2] = (byte)flowers.Length;
        data[3] = 1;
        WriteF(data, 4, longest);
        WriteF(data, 8, largest);
        WriteF(data, 12, largest);
        for (int i = 0; i < bones.Length; i++)
        {
            WriteU(data, 0x10 + i * 12, bones[i].Below);
            new[] { bones[i].X, bones[i].Y, bones[i].Z, bones[i].Length }.CopyTo(data, 0x14 + i * 12);
        }
        foreach (var (held, from) in new[] { (leaves, 0x190), (flowers, 0x310) })
            for (int i = 0; i < held.Length; i++)
            {
                var leaf = held[i];
                new byte[] { leaf.Bone, 255, 0, 0, leaf.X, leaf.Y, leaf.Z, leaf.Size, leaf.Nx, leaf.Ny, leaf.Nz }
                    .CopyTo(data, from + i * 12);
            }
        return data;
    }

    public static byte[] TreeBytes()
    {
        using var stream = typeof(SyntheticDump).Assembly.GetManifestResourceStream("v10-tree.bfres");
        if (stream is null) throw new ImportException("embedded v10-tree.bfres is missing");
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return memory.ToArray();
    }

    public static byte[] Bark()
    {
        var blocks = new byte[64];
        for (int i = 0; i < blocks.Length; i++) blocks[i] = (byte)(0xA0 + (i & 0x0F));
        return BntxReader.WriteLinear("Bark_Alb", 8, 8, 0x2006, blocks);
    }

    static byte[] Banc((double X, double Y, double Z, double Yaw)[] actors)
    {
        var list = new List<object?>();
        for (int i = 0; i < actors.Length; i++)
        {
            var actor = actors[i];
            list.Add(new Dictionary<string, object?>
            {
                ["Gyaml"] = "Obj_Tree",
                ["Hash"] = new BymlU64((ulong)(0x11 + i)),
                ["Translate"] = new List<object?> { (float)actor.X, (float)actor.Y, (float)actor.Z },
                ["Rotate"] = new List<object?> { 0f, (float)actor.Yaw, 0f },
                ["Scale"] = new List<object?> { 1f, 2f, 1f },
                ["Name"] = "oak",
            });
        }
        return BymlWriter.Dump(new Dictionary<string, object?> { ["Actors"] = list });
    }

    static byte[] Tscb()
    {
        var blob = new byte[0x120];
        blob[0] = (byte)'T'; blob[1] = (byte)'S'; blob[2] = (byte)'C'; blob[3] = (byte)'B';
        WriteF(blob, 0x10, 1f);
        WriteF(blob, 0x14, 100f);
        WriteU(blob, 0x38, 1);
        int tile = 0x90;
        WriteU(blob, 0x78, (uint)(tile - 0x78));
        WriteF(blob, tile, 0f);
        WriteF(blob, tile + 4, 0f);
        WriteF(blob, tile + 8, 256f);
        int name = tile + 0x70;
        var raw = "ground"u8;
        raw.CopyTo(blob.AsSpan(name));
        WriteU(blob, tile + 0x60, (uint)(name - (tile + 0x60)));
        return blob;
    }

    static byte[] Height()
    {
        int count = TerrainMesh.Size * TerrainMesh.Size;
        var samples = new byte[count * 4];
        var word = BitConverter.GetBytes(0.5f);
        for (int i = 0; i < count; i++) word.CopyTo(samples, i * 4);
        var payload = new byte[0x40 + samples.Length];
        WriteU(payload, 0x2C, 0x40 - 0x2C);
        WriteU(payload, 0x30, (uint)samples.Length);
        samples.CopyTo(payload, 0x40);
        return payload;
    }

    static void WriteU(byte[] data, int at, uint value) => System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(at), value);
    static void WriteF(byte[] data, int at, float value) => System.Buffers.Binary.BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(at), value);
}
