using OcarinaForge.Import;
using OcarinaForge.Import.Tests;
using Xunit;

namespace OcarinaForge.Project.Tests;

[Trait("Area", "Maps")]
public sealed class PrefabWaterTests : IDisposable
{
    const string Well = "Banc/Well/Well_Static.bcett.byml";
    const string Pool = "Zz01_Pool_Child";
    const string PoolBank = "Banc/Market/Zz01_Pool_Child_Static.bcett.byml";
    static readonly byte[] Tail = [5, 1, 2, 44];
    /// <summary>A neighbour's pool, inside the room's box and under none of its water planes.</summary>
    static readonly float[] Neighbour = [5.5f, 99.5f, 14.5f];

    readonly string _root = Path.Combine(Path.GetTempPath(), "forge-water-" + Guid.NewGuid().ToString("N"));
    readonly string _dump;

    public PrefabWaterTests()
    {
        _dump = SyntheticDump.Write(Path.Combine(_root, "dump"));
        Game("RSDB/GameBancInfo.Product.111.rstbl.byml", BymlWriter.Dump(new List<object?>
        {
            new Dictionary<string, object?> { ["__RowId"] = "Market_Child", ["BancMain"] = "Work/Banc/Scene/Market/Market_Child.bcett.json" },
            new Dictionary<string, object?> { ["__RowId"] = "Well", ["BancMain"] = "Work/Banc/Scene/Well/Well.bcett.json" },
        }));
        Game("RSDB/ActorInfo.Product.111.rstbl.byml", BymlWriter.Dump(new List<object?>
        {
            new Dictionary<string, object?>
            {
                ["__RowId"] = "Land_Room",
                ["ModelAabbMin"] = new Dictionary<string, object?> { ["X"] = -4f, ["Y"] = -2f, ["Z"] = -4f },
                ["ModelAabbMax"] = new Dictionary<string, object?> { ["X"] = 4f, ["Y"] = 4f, ["Z"] = 4f },
            },
        }));
        Game("Banc/Market/Market_Child_Static.bcett.byml", BymlWriter.Dump(new Dictionary<string, object?>
        {
            ["Actors"] = new List<object?>(),
        }));
        Game("Banc/GameBancParam/Market_Child.game__banc__GameBancParam.bgyml", BymlWriter.Dump(
            new Dictionary<string, object?>
            {
                ["Banc"] = new Dictionary<string, object?> { ["Main"] = "Work/Banc/Scene/Market/Market_Child.bcett.json" },
                ["EnvSetName"] = "Master_Field",
                ["VolumeStatsMode"] = 1277310799,
            }));
        Game(Well, BymlWriter.Dump(new Dictionary<string, object?>
        {
            ["Actors"] = new List<object?>
            {
                new Dictionary<string, object?>
                {
                    ["Gyaml"] = "Land_Room", ["Hash"] = new BymlU64(0x11),
                    ["Translate"] = new List<object?> { 10f, 100f, 10f },
                },
                new Dictionary<string, object?>
                {
                    ["Gyaml"] = "Obj_WaterPlane", ["Hash"] = new BymlU64(0x12),
                    ["Translate"] = new List<object?> { 11f, 99f, 9f },
                },
            },
        }));
        // The Market's collision has water of its own; the Well's has a pool by the room, of a water body, and a
        // box far away; and a neighbour's pool inside the room's box, one box under no plane of the room's and one
        // naming another plane.
        Game("Phive/StaticCompoundBody/Market/Market_Child.Nin_Ounce_NVN2.bphsc", CompoundFixture.WithWater(
            CompoundFixture.File(new CompoundFixture.Actor(0x51, [1, 2, 3])),
            new WaterBox(0, [330, 100, 50], [0, 0, 0], [45, 97, 46], 0x1c, 0x4fcf, 0)));
        Game("Phive/StaticCompoundBody/Well/Well.Nin_Ounce_NVN2.bphsc", CompoundFixture.WithWater(
            CompoundFixture.File(new CompoundFixture.Actor(0x61, [1, 2, 3])),
            new WaterBox(0x22e4, [4, 2.8f, 4], [0, 0, 0], [10, 99.9f, 10], 0x1c, 0, 0xee15, Index: 0),
            new WaterBox(0, [4, 3, 4], [0, 0.5f, 0], [11, 99f, 9], 0x1c, 0x12, 0),
            new WaterBox(0, [10, 10, 10], [0, 0, 0], [200, 99.9f, 200], 0x1c, 0x99, 0),
            new WaterBox(0, [2, 3, 2], [0, 0, 0], Neighbour, 0x1c, 0, 0),
            new WaterBox(0, [2, 3, 2], [0, 0, 0], [7, 99.5f, 7], 0x1c, 0x13, 0)));
        // The Well has volume stats, as a map with water does; a blank map takes none of them.
        Game("Phive/VolumeStats/Well/Well.bpvsts.zs",
            VolumeStatsFile.Create((-250, -250, -250), (2, 2, 2), (48, 6, 7), Tail).Write());
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    DumpFolder Open(bool blank = true) =>
        DumpFolder.Open(_dump).WithNewMaps([new NewMapSource(Pool, "Market_Child", blank)]);

    static List<StampedPart> Placed(DumpFolder dump, double dx, double dy, double dz, string target = PoolBank,
        bool plane = true)
    {
        var placements = new PrefabPlacements(dump);
        return new[] { (0x11ul, "Land_Room"), (0x12ul, "Obj_WaterPlane") }.Take(plane ? 2 : 1).Select(item =>
        {
            var source = placements.Find(Well, item.Item1, item.Item2, out _)!;
            return new StampedPart("res://maps/pool.tscn", "Room", item.Item2, Well, source, target, item.Item1 + 0x100,
                [(float)(source.X + dx), (float)(source.Y + dy), (float)(source.Z + dz)]);
        }).ToList();
    }

    [Fact]
    public void ABlankMapTakesThePrefabsWaterMovedWithIt()
    {
        var dump = Open();
        var warnings = new List<string>();

        var water = Assert.Single(PrefabWaters.Of(dump, Placed(dump, 2.5, -1, 0.25), warnings));

        Assert.Equal(("Room", "Well", Pool), (water.Prefab, water.Source, water.Map));
        Assert.Equal([2.5, -1, 0.25], water.Offset.Select(value => Math.Round(value, 3)));
        Assert.Equal([0x12ul], water.Planes!.Select(plane => plane.Hash));
        Assert.Empty(warnings);
    }

    [Fact]
    public void ABlankMapTakesThePrefabsWaterBoxesInsteadOfItsSources()
    {
        var dump = Open();
        var warnings = new List<string>();
        var waters = PrefabWaters.Of(dump, Placed(dump, 0.5, -1, 2), warnings);
        string compound = "Phive/StaticCompoundBody/Market/Zz01_Pool_Child.Nin_Ounce_NVN2.bphsc";
        // The blank map's collision as the export has it: the Market's water is gone with its pieces.
        Assert.Empty(CompoundWater.Read(dump.Read(compound))!);
        var files = new List<(string Path, byte[] Data)> { ("romfs/" + compound, dump.Stored(compound)) };

        PrefabWaters.AddBoxes(dump, waters, files, warnings);

        var boxes = CompoundWater.Read(files[0].Data)!;
        Assert.Equal(2, boxes.Count);
        // Moved exactly as far as the prefab, at the level they had, out of their water body.
        Assert.Equal([10.5f, 98.9f, 12f], boxes[0].Position);
        Assert.Equal((0, 0ul, 0ul), (boxes[0].Group, boxes[0].GroupHash, boxes[0].Hash));
        // The box that named the water plane names its copy.
        Assert.Equal(0x12ul + 0x100, boxes[1].Hash);
        Assert.Contains(warnings, warning => warning.Contains("water boxes of Room (2)"));
    }

    [Fact]
    public void APrefabBringingWaterTwiceIsNamedOnce()
    {
        var dump = Open();
        var warnings = new List<string>();
        var water = Assert.Single(PrefabWaters.Of(dump, Placed(dump, 0.5, -1, 2), warnings));
        string compound = "Phive/StaticCompoundBody/Market/Zz01_Pool_Child.Nin_Ounce_NVN2.bphsc";
        var files = new List<(string Path, byte[] Data)> { ("romfs/" + compound, dump.Stored(compound)) };
        // The same prefab's water from a second of its parts' files, elsewhere so that none of it is the first's.
        var waters = new[] { water, water with { Offset = [water.Offset[0], water.Offset[1], water.Offset[2] + 100] } };

        PrefabWaters.AddBoxes(dump, waters, files, warnings);

        Assert.Equal(4, CompoundWater.Read(files[0].Data)!.Count);
        string told = Assert.Single(warnings, warning => warning.Contains("water boxes of"));
        Assert.Contains("water boxes of Room (4) are", told);
    }

    [Fact]
    public void WaterThatACarriedGroupMovesStaysInItsBody()
    {
        // The pool's box is of the water body 0xee15, the placement group that lowers it, which came with the prefab.
        var dump = Open();
        var warnings = new List<string>();
        var waters = PrefabWaters.Of(dump, Placed(dump, 0.5, -1, 2), warnings);
        string compound = "Phive/StaticCompoundBody/Market/Zz01_Pool_Child.Nin_Ounce_NVN2.bphsc";
        var files = new List<(string Path, byte[] Data)> { ("romfs/" + compound, dump.Stored(compound)) };
        var group = new LongshotPackage.PlacementGroupAddition(0xf00d, new Dictionary<string, object?>
            {
                ["GroupID"] = 8935, ["Trans"] = new List<object?> { 1.5f, 99f, 12f },
                ["Rot"] = new List<object?> { 0f, -0f, 1.5707964f },
            }, [], [0x112], 0, LongshotPackage.GroupHeader.List, 0, false, "Well", 0xee15, [0.5, -1, 2]);
        // One moved by another amount is another copy, and not this one's.
        var other = group with { Guid = 0xbeef, Offset = [9, 0, 0] };

        PrefabWaters.AddBoxes(dump, waters, files, warnings, [(PoolBank, other), (PoolBank, group)]);

        var boxes = CompoundWater.Read(files[0].Data)!;
        Assert.Equal(((ushort)8935, 0xf00dul), (boxes[0].Group, boxes[0].GroupHash));
        Assert.Equal([10.5f, 98.9f, 12f], boxes[0].Position);
        Assert.Equal(0, boxes[1].Group);
        var body = Assert.Single(CompoundWater.Bodies(files[0].Data), item => item.Hash == 0xf00d);
        Assert.Equal((ushort)8935, body.Group);
        Assert.Equal([1.5f, 99f, 12f], body.Position);
        Assert.DoesNotContain(CompoundWater.Bodies(files[0].Data), item => item.Hash == 0xbeef);
        Assert.Contains(warnings, warning => warning.Contains("1 of their water bodies move"));
    }

    [Fact]
    public void APrefabBringsOnlyTheWaterOfItsOwnPlanes()
    {
        // The room's box takes in a neighbour's pool, which it has no water plane of: the pool stays behind.
        var dump = Open();
        var warnings = new List<string>();
        var waters = PrefabWaters.Of(dump, Placed(dump, 0, 0, 0), warnings);
        Assert.Equal([0x12ul], Assert.Single(waters).Planes!.Select(plane => plane.Hash));
        string compound = "Phive/StaticCompoundBody/Market/Zz01_Pool_Child.Nin_Ounce_NVN2.bphsc";
        var files = new List<(string Path, byte[] Data)> { ("romfs/" + compound, dump.Stored(compound)) };

        PrefabWaters.AddBoxes(dump, waters, files, warnings);

        var boxes = CompoundWater.Read(files[0].Data)!;
        Assert.Equal([0ul, 0x112ul], boxes.Select(box => box.Hash));
        Assert.DoesNotContain(boxes, box => box.Position.SequenceEqual(Neighbour));
    }

    [Fact]
    public void APrefabWithoutAWaterPlaneBringsNoWater()
    {
        var dump = Open();
        var warnings = new List<string>();
        var waters = PrefabWaters.Of(dump, Placed(dump, 0, 0, 0, plane: false), warnings);
        Assert.Empty(Assert.Single(waters).Planes!);
        string compound = "Phive/StaticCompoundBody/Market/Zz01_Pool_Child.Nin_Ounce_NVN2.bphsc";
        var files = new List<(string Path, byte[] Data)> { ("romfs/" + compound, dump.Stored(compound)) };

        PrefabWaters.AddBoxes(dump, waters, files, warnings);

        Assert.Empty(CompoundWater.Read(files[0].Data)!);
    }

    [Fact]
    public void ATurnedPrefabOrACopyKeepsNoWater()
    {
        var dump = Open();
        var warnings = new List<string>();
        var parts = Placed(dump, 0, 0, 0);
        // Turned: its two parts moved by different amounts.
        parts[1] = parts[1] with { Position = [parts[1].Position[0] + 3, parts[1].Position[1], parts[1].Position[2] - 1] };
        Assert.Empty(PrefabWaters.Of(dump, parts, warnings));
        Assert.Contains(warnings, warning => warning.Contains("turned"));
        // One that had no water loses none.
        var dry = new List<string>();
        Assert.Empty(PrefabWaters.Of(dump, [parts[0], parts[1] with { Source = parts[0].Source }], dry));
        Assert.Empty(dry);

        var copy = Open(blank: false);
        var waters = PrefabWaters.Of(copy, Placed(copy, 0, 0, 0), warnings);
        string compound = "Phive/StaticCompoundBody/Market/Zz01_Pool_Child.Nin_Ounce_NVN2.bphsc";
        var files = new List<(string Path, byte[] Data)> { ("romfs/" + compound, copy.Stored(compound)) };
        PrefabWaters.AddBoxes(copy, waters, files, warnings);
        Assert.Equal(copy.Stored(compound), files[0].Data);
        Assert.Contains(warnings, warning => warning.Contains("only a blank map takes a prefab's water"));
    }

    [Fact]
    public void APrefabInAGameMapIsLeftAlone()
    {
        var dump = Open();
        var warnings = new List<string>();
        Assert.Empty(PrefabWaters.Of(dump, Placed(dump, 0, 0, 0, "Banc/Market/Market_Child_Static.bcett.byml"), warnings));
    }

    [Fact]
    public void FindsTheMapOfAPlacementFile()
    {
        Assert.Equal("BottomOfTheWell", PrefabWaters.MapOf("Banc/BottomOfTheWell/BottomOfTheWell_Static.bcett.byml.zs"));
        Assert.Equal("Market_Child", PrefabWaters.MapOf("Banc/Market/Market_Child_Dynamic.bcett.byml"));
    }

    void Game(string path, byte[] data)
    {
        string file = Path.Combine(_dump, "romfs", path.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllBytes(file, data);
    }
}
