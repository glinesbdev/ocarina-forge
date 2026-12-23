using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Import.Tests;

public sealed class SkinningTests
{
    [Fact]
    public void BoneIndicesPastTwoHundredAndFiftyFiveAreSixteenBit()
    {
        // 286, 295, 3, 270, little-endian: a model with more than 256 palette slots.
        byte[] buffer = [0x1E, 0x01, 0x27, 0x01, 0x03, 0x00, 0x0E, 0x01];
        var four = new int[4];
        Assert.True(BfresReader.VertexIndices(buffer, 0x0315, 0, four));
        Assert.Equal(new[] { 286, 295, 3, 270 }, four);
        var two = new int[2];
        Assert.True(BfresReader.VertexIndices(buffer, 0x0312, 4, two));
        Assert.Equal(new[] { 3, 270 }, two);
        Assert.Equal(286, BfresReader.PaletteSlot(buffer, 0x030A, 0));
        Assert.Throws<ImportException>(() => BfresReader.VertexIndices(buffer, 0x0315, 4, new int[4]));
    }

    [Fact]
    public void AShapeTableThatThePaletteSatisfiesDecidesTheMapping()
    {
        var model = Rig();
        // The one-influence index is below the rigid count, which the scored "rigid half" reading would move to bone 2.
        model.Skeleton[1].Rigid = 0;
        model.MatrixPalette = [1, 2];
        model.SmoothMatrices = 1;
        model.RigidMatrices = 1;
        var skin = new VertexSkin(0, 0, 0, 0, 1, 0, 0, 0);
        model.Parts.Add(new ImportedPart
        {
            Name = "Ring",
            SkinCount = 1,
            ShapeBones = [1],
            Positions = [new(0, 0, 0), new(0.2, 0, 0), new(0, 0.2, 0)],
            Weights = [skin, skin, skin],
        });
        model.Clips.Add(Clip("Wait", Track("Hand", 2, 1, new ImportedPoseKey { Py = 2 })));
        SkinBinder.Apply(model);
        Assert.Equal("palette", model.SkinMapping);
        Assert.All(model.Parts[0].Weights!, weight => Assert.Equal(1, weight.A));
    }

    [Fact]
    public void ModelsOfOneFileKeepTheirOwnTracks()
    {
        var clip = Clip("Grow", Track("Hand", 2, 1, new ImportedPoseKey { Py = 2 }));
        var first = Rig();
        first.Skeleton[0].BindSx = first.Skeleton[0].BindSy = first.Skeleton[0].BindSz = 2;
        first.Skeleton[0].Sx = first.Skeleton[0].Sy = first.Skeleton[0].Sz = 2;
        first.Skeleton[2].ScaleCompensate = true;
        first.Clips.Add(clip.CopyForRig());
        SkinBinder.Apply(first);
        Assert.Equal(0.5, first.Clips[0].Bones[0].Keys[0].Sx, 4);
        Assert.Equal(1, clip.Bones[0].Keys[0].Sx, 4);
        Assert.False(clip.KeysCompensated);
    }

    [Fact]
    public void ACompensatedBoneWithoutATrackFollowsItsParentsScale()
    {
        var model = Rig();
        model.Skeleton[2].ScaleCompensate = true;
        var parent = Track("Root", 0, 2, new ImportedPoseKey());
        model.Clips.Add(Clip("Grow", parent));
        model.Clips.Add(Clip("Still", Track("Root", 0, 1, new ImportedPoseKey())));
        SkinBinder.Apply(model);
        var child = Assert.Single(model.Clips[0].Bones, track => track.Bone == "Hand");
        var key = Assert.Single(child.Keys);
        Assert.Equal(0.5, key.Sx, 4);
        Assert.Equal(2, key.Py, 4);
        Assert.DoesNotContain(model.Clips[1].Bones, track => track.Bone == "Hand");

        // Clips that arrive later are worked out from the same rest pose.
        model.Clips.Add(Clip("Later", Track("Root", 0, 4, new ImportedPoseKey())));
        SkinBinder.Apply(model);
        Assert.Equal(0.25, Assert.Single(model.Clips[2].Bones, track => track.Bone == "Hand").Keys[0].Sx, 4);
    }

    [Fact]
    public void ModelsOfOneFileShareItsKeys()
    {
        var clip = Clip("Grow", Track("Root", 0, 2, new ImportedPoseKey()), Track("Hand", 2, 1, new ImportedPoseKey { Py = 2 }));
        var models = new[] { Rig(), Rig() };
        foreach (var model in models)
        {
            model.Skeleton[2].ScaleCompensate = true;
            model.Clips.Add(clip.CopyForRig());
            SkinBinder.Apply(model);
            for (int bone = 0; bone < 2; bone++)
                Assert.Same(clip.Bones[bone].Keys, model.Clips[0].Bones[bone].RawKeys);
            Assert.Same(clip.Bones[0].Keys, model.Clips[0].Bones[0].Keys);
            Assert.Equal(0.5, Assert.Single(model.Clips[0].Bones[1].Keys).Sx, 4);
        }
        Assert.Equal(1, clip.Bones[1].Keys[0].Sx, 4);
    }

    [Fact]
    public void ASettledModelKeepsWhatIsDrawn()
    {
        var model = Rig();
        var skin = new VertexSkin(0, 0, 0, 0, 1, 0, 0, 0);
        // A shape's levels share their colours.
        List<Vec4> colours = [new(1, 0, 0, 0), new(1, 0, 0, 0), new(1, 0, 0, 0)];
        foreach (int lod in new[] { 0, 1, 2 })
            model.Parts.Add(new ImportedPart
            {
                Name = "Body", Lod = lod, SkinCount = 2, MixColours = colours, Indices = [0, 1, 2],
                Positions = [new(0, 0, 0), new(1, 0, 0), new(0, 1, 0)], Weights = [skin, skin, skin],
            });
        SkinBinder.Apply(model);
        model.Settle();
        Assert.Equal([3, 3, 0], model.Parts.Select(part => part.Positions.Count));
        Assert.Equal([3, 3, 0], model.Parts.Select(part => part.Indices.Count));
        Assert.Equal([3, 3, 0], model.Parts.Select(part => part.Weights?.Count ?? 0));
        Assert.Equal([3, 3, 0], model.Parts.Select(part => part.MixColours?.Count ?? 0));
        Assert.All(model.Parts, part => Assert.Null(part.RawWeights ?? (object?)part.LocalPositions));
        SkinBinder.Apply(model);

        model.Clips.Add(Clip("Later", Track("Hand", 2, 1, new ImportedPoseKey())));
        Assert.Throws<InvalidOperationException>(() => SkinBinder.Apply(model));
    }

    static ImportedModel Rig() => new()
    {
        Name = "Rig",
        Skeleton =
        [
            new() { Name = "Root" },
            new() { Name = "Decoy", Parent = 0, Px = 4 },
            new() { Name = "Hand", Parent = 0, Py = 2 },
        ],
    };

    static ImportedBoneTrack Track(string bone, int index, float scale, ImportedPoseKey at) => new()
    {
        Bone = bone,
        Index = index,
        Keys = [new() { Px = at.Px, Py = at.Py, Pz = at.Pz, Rw = 1, Sx = scale, Sy = scale, Sz = scale }],
    };

    static ImportedClip Clip(string name, params ImportedBoneTrack[] tracks) =>
        new() { Name = name, FrameCount = 1, Bones = tracks.ToList() };
}
