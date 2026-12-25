using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

[Trait("Area", "Actors")]
public sealed class PropCollisionTests
{
    static Dictionary<string, object?> Map(params (string Key, object? Value)[] items) => items.ToDictionary(item => item.Key, item => item.Value);
    static Dictionary<string, object?> At(double x, double y, double z) => Map(("X", (float)x), ("Y", (float)y), ("Z", (float)z));
    static List<object?> List(params object?[] items) => [.. items];

    /// <summary>A made-up prop's pack: a controller set that names each shape, its first a body, the second one that feels hits.</summary>
    static SarcArchive Pack(params Dictionary<string, object?>[] shapes)
    {
        static string Work(string kind, string name) => $"Work/Phive/{kind}/{name}.phive__{kind}.gyml";
        static string Member(string kind, string name) => $"Phive/{kind}/{name}.phive__{kind}.bgyml";
        var files = new Dictionary<string, byte[]>
        {
            ["Actor/Obj_Zz.engine__actor__ActorParam.bgyml"] = BymlWriter.Dump(Map(("Components",
                Map(("PhysicsRef", "?Component/Physics/Obj_Zz.engine__component__PhysicsParam.bgyml"))))),
            ["Component/Physics/Obj_Zz.engine__component__PhysicsParam.bgyml"] =
                BymlWriter.Dump(Map(("ControllerSetPath", Work("ControllerSetParam", "Obj_Zz")))),
            [Member("RigidBodySensorParam", "Tgt")] = BymlWriter.Dump(Map(("ShapeName", "S1"))),
            [Member("ControllerSetParam", "Obj_Zz")] = BymlWriter.Dump(Map(
                ("RigidBodySensorNamePathAry", List(Map(("FilePath", Work("RigidBodySensorParam", "Tgt")), ("Name", "Tgt")))),
                ("ShapeNamePathAry", List([.. shapes.Select((_, i) => Map(("FilePath", Work("ShapeParam", $"Zz{i}")), ("Name", $"S{i}")))])))),
        };
        for (int i = 0; i < shapes.Length; i++) files[Member("ShapeParam", $"Zz{i}")] = BymlWriter.Dump(shapes[i]);
        return new SarcArchive(SarcArchive.Pack(files));
    }

    // (the game's box, 1 m a side on the ground, to a mesh 2 m wide, 1 m tall, half a metre deep, 1 m to the side)
    static readonly PropCollision.Fit Fit = PropCollision.Fit.Between(new Vec3(-0.5, 0, -0.5), new Vec3(0.5, 1, 0.5),
        new Vec3(0, 0, -0.25), new Vec3(2, 1, 0.25));

    static double Value(Dictionary<string, object> paths, int shape, string path) =>
        Convert.ToDouble(paths[$"ControllerSetPath/ShapeNamePathAry/{shape}/FilePath/{path}"]);

    [Fact]
    public void ABoxBecomesTheMeshsBox()
    {
        var notes = new List<string>();
        var paths = PropCollision.Paths(Pack(Map(
            ("AutoCalc", Map(("Center", At(0, 0.5, 0)), ("Min", At(-0.5, 0, -0.5)), ("Max", At(0.5, 1, 0.5)),
                ("Tensor", At(1 / 6.0, 1 / 6.0, 1 / 6.0)), ("Volume", 1f))),
            ("Box", List(Map(("HalfExtents", At(0.5, 0.5, 0.5)), ("OffsetTranslation", At(0, 0.5, 0))))))), "Obj_Zz", Fit, _ => false, notes);
        Assert.Equal((1, 0.5, 0.25), (Value(paths, 0, "Box/0/HalfExtents/X"), Value(paths, 0, "Box/0/HalfExtents/Y"), Value(paths, 0, "Box/0/HalfExtents/Z")));
        Assert.Equal((1, 0.5, 0), (Value(paths, 0, "Box/0/OffsetTranslation/X"), Value(paths, 0, "Box/0/OffsetTranslation/Y"), Value(paths, 0, "Box/0/OffsetTranslation/Z")));
        Assert.Equal((0, 2), (Value(paths, 0, "AutoCalc/Min/X"), Value(paths, 0, "AutoCalc/Max/X")));
        Assert.Equal(1, Value(paths, 0, "AutoCalc/Volume"), 5);
        // (a solid box's inertia, a unit of mass: a third of the other two half sides' squares)
        Assert.Equal((0.5 * 0.5 + 0.25 * 0.25) / 3, Value(paths, 0, "AutoCalc/Tensor/X"), 5);
        Assert.Equal((1 + 0.25 * 0.25) / 3, Value(paths, 0, "AutoCalc/Tensor/Y"), 5);
        Assert.Contains(notes, note => note.StartsWith("its collision is fitted to your mesh's size (1 of its shapes"));
    }

    [Fact]
    public void ATurnedBoxStretchesAlongTheModelsAxes()
    {
        // (a quarter turn about y: its own x is the model's depth)
        var paths = PropCollision.Paths(Pack(Map(("Box", List(Map(("HalfExtents", At(0.5, 0.5, 0.5)),
            ("OffsetRotation", At(0, 90, 0)), ("OffsetTranslation", At(0, 0.5, 0))))))), "Obj_Zz", Fit, _ => false, []);
        Assert.Equal(0.25, Value(paths, 0, "Box/0/HalfExtents/X"), 5);
        Assert.Equal(1, Value(paths, 0, "Box/0/HalfExtents/Z"), 5);
    }

    [Fact]
    public void AHullsPointsMoveWithItAndABallThatFeelsHitsCoversTheMesh()
    {
        var hull = Map(("Polytope", List(Map(("Vertices", List(At(-0.5, 0, -0.5), At(0.5, 1, 0.5), At(0.5, 0, -0.5), At(-0.5, 0, 0.5)))))));
        var ball = Map(("Sphere", List(Map(("Center", At(0, 0.5, 0)), ("Radius", 0.6f)))));
        var paths = PropCollision.Paths(Pack(hull, ball, ball), "Obj_Zz", Fit, _ => false, []);
        // (a hull with no offset is moved by its own points)
        Assert.Equal((0, 0, -0.25), (Value(paths, 0, "Polytope/0/Vertices/0/X"), Value(paths, 0, "Polytope/0/Vertices/0/Y"), Value(paths, 0, "Polytope/0/Vertices/0/Z")));
        Assert.Equal((2, 1, 0.25), (Value(paths, 0, "Polytope/0/Vertices/1/X"), Value(paths, 0, "Polytope/0/Vertices/1/Y"), Value(paths, 0, "Polytope/0/Vertices/1/Z")));
        Assert.Equal(1.2, Value(paths, 1, "Sphere/0/Radius"), 5);
        Assert.Equal(0.6, Value(paths, 2, "Sphere/0/Radius"), 5);
        Assert.Equal(1, Value(paths, 1, "Sphere/0/Center/X"), 5);
    }

    [Fact]
    public void ACapsulesWholeLengthIsStretched()
    {
        // (1 m tall over all, made 2 m: its round ends keep their radius)
        var tall = PropCollision.Fit.Between(new Vec3(-0.5, 0, -0.5), new Vec3(0.5, 1, 0.5), new Vec3(-0.5, 0, -0.5), new Vec3(0.5, 2, 0.5));
        var paths = PropCollision.Paths(Pack(Map(("Capsule", List(Map(("CenterA", At(0, 0.2, 0)), ("CenterB", At(0, 0.8, 0)), ("Radius", 0.2f)))))),
            "Obj_Zz", tall, _ => false, []);
        Assert.Equal(0.2, Value(paths, 0, "Capsule/0/Radius"), 5);
        Assert.Equal(0.2, Value(paths, 0, "Capsule/0/CenterA/Y"), 5);
        Assert.Equal(1.8, Value(paths, 0, "Capsule/0/CenterB/Y"), 5);
    }

    [Fact]
    public void WhatCannotBeFittedStaysTheGamesAndIsSaid()
    {
        var baked = Map(("PhshMesh", List(Map(("PhshMeshPath", "Work/Phive/Shape/Dcc/Zz.phsh")))));
        var pieces = Map(("EnableBreakableShapeCompound", true), ("Box", List(Map(("HalfExtents", At(1, 1, 1))))));
        var lid = Map(("TrackingBoneName", "Lid"), ("Box", List(Map(("HalfExtents", At(1, 1, 1))))));
        var notes = new List<string>();
        Assert.Empty(PropCollision.Paths(Pack(baked, pieces, lid), "Obj_Zz", Fit, bone => bone == "Lid", notes));
        Assert.Contains(notes, note => note.StartsWith("its collision is a baked mesh of the game's"));
        Assert.Contains(notes, note => note.StartsWith("1 of its shapes follow a moving bone"));

        // (a shape of more points than a patch holds is left whole, not in part)
        notes.Clear();
        var huge = Map(("Polytope", List(Map(("Vertices", List([.. Enumerable.Range(0, PropCollision.Most).Select(i => (object?)At(i, 0, 0))]))))));
        Assert.Empty(PropCollision.Paths(Pack(huge), "Obj_Zz", Fit, _ => false, notes));
        Assert.Contains(notes, note => note.Contains("too many points"));

        // (a mesh of the game's size changes nothing)
        var same = PropCollision.Fit.Between(new Vec3(0, 0, 0), new Vec3(1, 1, 1), new Vec3(0, 0, 0), new Vec3(1, 1, 1));
        Assert.Empty(PropCollision.Paths(Pack(Map(("Box", List(Map(("HalfExtents", At(1, 1, 1))))))), "Obj_Zz", same, _ => false, []));
    }
}
