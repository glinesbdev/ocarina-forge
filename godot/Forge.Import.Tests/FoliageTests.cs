using Xunit;

namespace OcarinaForge.Import.Tests;

public class FoliageTests
{
    const uint Root = 0x807F7F7F;

    static void Near(Vec3 expected, Vec3 actual)
    {
        Assert.Equal(expected.X, actual.X, 3);
        Assert.Equal(expected.Y, actual.Y, 3);
        Assert.Equal(expected.Z, actual.Z, 3);
    }

    static void WithDump(Action<DumpFolder, string> check)
    {
        string root = Path.Combine(Path.GetTempPath(), "of-foliage-" + Guid.NewGuid().ToString("N"));
        try
        {
            SyntheticDump.Write(root);
            check(DumpFolder.Open(root), root);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void APlacementFileReadsBack()
    {
        var file = new FoliagePlacementFile { Species = { "Work/A.gyml", "Work/B.gyml" } };
        file.Instances.Add(new FoliageInstance(1, new Vec3(1, 2, 3), 0.75, new Vec3(0, 0, 1), new Vec3(0, 1, 0)));
        // The baked shade after the records is passed over.
        var back = FoliagePlacementFile.Read([.. file.Write(), 1, 2, 3, 4]);
        Assert.Equal(file.Species, back.Species);
        Assert.Equal(file.Instances, back.Instances);
    }

    [Fact]
    public void ABrokenPlacementFileIsRefused()
    {
        var file = new FoliagePlacementFile { Species = { "Work/A.gyml" } };
        file.Instances.Add(new FoliageInstance(1, default, 1, new Vec3(1, 0, 0), new Vec3(0, 1, 0)));
        byte[] data = file.Write();
        Assert.Throws<ImportException>(() => FoliagePlacementFile.Read(data));
        Assert.Throws<ImportException>(() => FoliagePlacementFile.Read(data.AsSpan(0, data.Length - 8)));
        Assert.Throws<ImportException>(() => FoliagePlacementFile.Read(new byte[8]));
    }

    [Fact]
    public void ATwigGrowsFromTheLastOneBelowIt()
    {
        // The second root starts 1 m along +X. Bits 0 and 1 are twig 2's ancestors.
        var tree = ShootTree.Read(SyntheticDump.ShootTreeBytes(2, 0.5f,
            [(Root, 127, 254, 127, 255), (0b1, 254, 127, 127, 51), (0b11, 127, 254, 127, 255), (0x807F7FFE, 127, 0, 127, 255)],
            [(2, 127, 254, 127, 255, 254, 127, 127), (255, 127, 254, 127, 51, 254, 127, 127)]));
        Assert.Equal([-1, 0, 1, -1], tree.Bones.Select(bone => bone.Parent));
        Assert.Equal(0.4, tree.Bones[1].Length, 5);
        Near(new Vec3(1, 0, 0), tree.Bones[3].Start);
        Near(default, tree.Bones[0].Start);
        // The second leaf is on no twig, so it is none.
        var leaf = Assert.Single(tree.Leaves);
        Assert.Equal((2, 0.5), (leaf.Bone, Math.Round(leaf.Size, 5)));
        Assert.Throws<ImportException>(() => ShootTree.Read(
            SyntheticDump.ShootTreeBytes(1, 1, [(0b10, 127, 254, 127, 255)], [])));
    }

    [Fact]
    public void AMapsLeavesAreBuiltInTheirBranchesSpace() => WithDump((dump, _) =>
    {
        var notes = new List<string>();
        var foliage = FoliageLeaves.Load(dump, FieldLoader.FindBanc(dump)!, notes)!;
        Assert.Empty(notes);
        var kind = Assert.Single(foliage.Species);
        Assert.Equal("Test_Branch", kind.Name);
        Assert.Equal([(0, -1), (1, 0)], kind.Cells().Select(cell => cell.Cell));
        Assert.Equal(["Test_Leaf"], foliage.Textures.Keys);
        Assert.Equal(["leaves", "twigs"], kind.Parts.Select(part => part.Name));
        // Twigs are scaled by 0.5 x 2: 2 m up, then 127/255 of 2 m along +X. The clump is 0.5 x 2 of its 1 m, and its
        // leaf 0.5 x 3 of 1 m, lying along the clump's +X, which is the branch's +X here.
        double reach = 2 * 127 / 255.0;
        var leaf = kind.Parts[0];
        Assert.Equal(4, leaf.Positions.Count);
        Near(new Vec3(reach, 2, 0), Middle(leaf.Positions[0], leaf.Positions[1]));
        Near(new Vec3(reach + 1.5, 2, 0), Middle(leaf.Positions[2], leaf.Positions[3]));
        // A square card, facing the clump's up, with the picture's foot at the twig.
        Assert.Equal(1.5, Math.Abs(leaf.Positions[1].Z - leaf.Positions[0].Z), 3);
        Assert.All(leaf.Normals!, normal => Near(new Vec3(0, 1, 0), normal));
        Assert.Equal(1, leaf.Uvs![0].V);
        Assert.Equal(0, leaf.Uvs[2].V);
        Assert.Contains("Foliage/NodeTreeShootLeaf/Test_Leaf.foliage.flnt", foliage.Sources);

        static Vec3 Middle(Vec3 a, Vec3 b) => new((a.X + b.X) / 2, (a.Y + b.Y) / 2, (a.Z + b.Z) / 2);
    });

    /// <summary>Puts one plant beside the dump's branches: a stalk 2 m up with a flower at its end that looks up.</summary>
    static void AddPlant(string root, uint? shape)
    {
        void Put(string path, byte[] data)
        {
            string disk = Path.Combine(root, "romfs", "Foliage", path);
            Directory.CreateDirectory(Path.GetDirectoryName(disk)!);
            File.WriteAllBytes(disk, data);
        }
        var placed = new FoliagePlacementFile { Species = { "Work/Foliage/ResShootLeaf/Test_Plant.game__foliage__ResShootLeaf.gyml" } };
        placed.Instances.Add(new FoliageInstance(0, new Vec3(5, 6, 7), 1, new Vec3(1, 0, 0), new Vec3(0, 1, 0)));
        Put("Placement/Scene/HyruleField/HyruleField_Child.Ornament.flnt", placed.Write());
        Put("ResShootLeaf/Test_Plant.game__foliage__ResShootLeaf.bgyml", BymlWriter.Dump(new Dictionary<string, object?>
        {
            ["BoneLengthScale"] = 1f, ["RootSizeScale"] = 2f, ["FlowerScale"] = 0.5f,
            ["Flower"] = "Work/Foliage/ResFlower/Test_Plant.game__foliage__ResFlower.gyml",
            ["ResNodeTree"] = "Work/Foliage/ResNodeTreeShootLeaf/Test_Plant.foliage.game__foliage__ResNodeTreeShootLeaf.gyml",
        }));
        var flower = new Dictionary<string, object?> { ["FlowerWidth"] = 0.5f, ["FlowerHeight"] = 0.25f, ["RootOfsY"] = -0.1f };
        if (shape is { } type) flower["ShapeType"] = new BymlU32(type);
        Put("ResFlower/Test_Plant.game__foliage__ResFlower.bgyml", BymlWriter.Dump(flower));
        Put("NodeTreeShootLeaf/Test_Plant.foliage.flnt", SyntheticDump.ShootTreeBytes(1, 1,
            [(Root, 127, 254, 127, 255)], [], (0, 127, 254, 127, 255, 127, 127, 254)));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(FoliageLeaves.LongFlower)]
    public void AMapsPlantsHaveTheirStalksAndFlowers(uint? shape) => WithDump((dump, root) =>
    {
        Assert.Equal(FoliageLeaves.LongFlower, Murmur3.Hash32("Long"));
        AddPlant(root, shape);
        var notes = new List<string>();
        var foliage = FoliageLeaves.Load(dump, FieldLoader.FindBanc(dump)!, notes)!;
        Assert.Empty(notes);
        Assert.Equal(["Test_Branch", "Test_Plant"], foliage.Species.Select(kind => kind.Name));
        var plant = foliage.Species[1];
        Assert.Equal(new Vec3(5, 6, 7), Assert.Single(plant.Instances).Position);
        Assert.Equal(["twigs", "flowers"], plant.Parts.Select(part => part.Name));
        // The flower is 1 x 2 x 0.5 = 1 m in size: 0.5 m wide and 0.25 m along its stem, 0.1 m below the stalk's end.
        var flower = plant.Parts[1];
        Assert.Equal("mask", flower.Alpha);
        Assert.Equal((1.9, 2.15), (Math.Round(flower.Positions.Min(at => at.Y), 3), Math.Round(flower.Positions.Max(at => at.Y), 3)));
        Assert.Equal(0.5, flower.Positions.Max(at => at.X) - flower.Positions.Min(at => at.X), 3);
        Assert.Equal(0.5, flower.Positions.Max(at => at.Z) - flower.Positions.Min(at => at.Z), 3);
        // A long one has its picture upright on two cards. An open one has it across, its middle at the stem.
        Assert.Equal(shape is null ? 5 : 8, flower.Positions.Count);
        if (shape is null) Assert.Equal((0.5, 0.5), (flower.Uvs![0].U, flower.Uvs[0].V));
        else Assert.All(flower.Positions.Zip(flower.Uvs!), at => Assert.Equal(at.First.Y > 2, at.Second.V == 0));
        Faces(plant.Parts);
        Assert.Contains("Foliage/ResFlower/Test_Plant.game__foliage__ResFlower.bgyml", foliage.Sources);
    });

    /// <summary>The widest a plant's one stalk is, at its foot and at its end. It is 1 long, before a scale of 2.</summary>
    static (double Foot, double End) Stalk(params (string Key, float Value)[] thinning)
    {
        var plant = new Dictionary<string, object?> { ["BoneWidthScale"] = 0.2f, ["BoneLengthScale"] = 1f, ["RootSizeScale"] = 2f };
        foreach (var (key, value) in thinning) plant[key] = value;
        var tree = ShootTree.Read(SyntheticDump.ShootTreeBytes(1, 1, [(Root, 127, 254, 127, 255)], []));
        var stalk = Assert.Single(FoliageLeaves.BuildPlant(plant, tree, null, "", "", ""));
        double Radius(bool foot) => Math.Round(stalk.Positions.Where(at => at.Y < 1 == foot)
            .Max(at => Math.Sqrt(at.X * at.X + at.Z * at.Z)), 3);
        return (Radius(true), Radius(false));
    }

    [Fact]
    public void AStalkThinsAsItsPlantSays()
    {
        Assert.Equal((0.2, 0.148), Stalk());
        Assert.Equal((0.2, 0.05), Stalk(("BoneThinningRate", 0.25f), ("BoneThinningLen", 0.5f), ("BoneThinningRange", 0.5f)));
        // Thin long before its end, so from its foot, as a violet's.
        Assert.Equal((0.01, 0.01), Stalk(("BoneThinningRate", 0.05f), ("BoneThinningLen", 0.1f), ("BoneThinningRange", 0.1f)));
    }

    [Fact]
    public void AMapWithPlantsAndNoTreesHasFoliage() => WithDump((dump, root) =>
    {
        AddPlant(root, null);
        File.Delete(Path.Combine(root, "romfs", "Foliage", "Placement", "Scene", "HyruleField", "HyruleField_Child.LowTree.flnt"));
        Assert.Equal("Test_Plant", Assert.Single(FoliageLeaves.Load(dump, FieldLoader.FindBanc(dump)!, [])!.Species).Name);
    });

    [Fact]
    public void FacesAndNormalsAgree() => WithDump((dump, _) =>
        Faces(FoliageLeaves.Load(dump, FieldLoader.FindBanc(dump)!, [])!.Species[0].Parts));

    static void Faces(List<ImportedPart> parts)
    {
        foreach (var part in parts)
            for (int i = 0; i < part.Indices.Count; i += 3)
            {
                Vec3 a = part.Positions[part.Indices[i]], b = part.Positions[part.Indices[i + 1]], c = part.Positions[part.Indices[i + 2]];
                var u = new Vec3(b.X - a.X, b.Y - a.Y, b.Z - a.Z);
                var v = new Vec3(c.X - a.X, c.Y - a.Y, c.Z - a.Z);
                var n = part.Normals![part.Indices[i]];
                Assert.True((u.Y * v.Z - u.Z * v.Y) * n.X + (u.Z * v.X - u.X * v.Z) * n.Y + (u.X * v.Y - u.Y * v.X) * n.Z > 0, part.Name);
            }
    }

    [Fact]
    public void AKindThatCannotBeReadIsNotedAndAMapWithNoneHasNoLeaves() => WithDump((dump, root) =>
    {
        File.Delete(Path.Combine(root, "romfs", "Foliage", "NodeTreeShootLeaf", "Test_Leaf.foliage.flnt"));
        var notes = new List<string>();
        Assert.Null(FoliageLeaves.Load(dump, FieldLoader.DefaultBanc, notes));
        Assert.Contains("Test_Branch", Assert.Single(notes));
        Assert.Null(FoliageLeaves.Load(dump, "Banc/Market/Market_Child_Static.bcett.byml.zs", notes));
        Assert.Single(notes);
    });

    [Fact]
    public void TheViewersCacheKeepsLeaves() => WithDump((dump, root) =>
    {
        var field = FieldLoader.Load(dump);
        string path = Path.Combine(root, "cache.ofm");
        ImportCache.Save(path, field);
        var back = ImportCache.TryLoad(path)!.Foliage!;
        var kind = Assert.Single(back.Species);
        Assert.Equal(field.Foliage!.Species[0].Instances, kind.Instances);
        Assert.Equal(field.Foliage.Species[0].Parts[0].Indices, kind.Parts[0].Indices);
        Assert.Equal("mask", kind.Parts[0].Alpha);
        Assert.Equal(["Test_Leaf"], back.Textures.Keys);
    });
}
