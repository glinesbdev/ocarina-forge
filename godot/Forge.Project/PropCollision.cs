using System.Globalization;
using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>
/// The collision of a prop whose model is the author's mesh. A prop's physics names its shapes in its own pack
/// (<c>PhysicsRef</c>, its <c>ControllerSetPath</c>, <c>ShapeNamePathAry</c>, a <c>phive__ShapeParam</c> each): boxes,
/// balls, capsules, cylinders and hulls as plain numbers, or a mesh baked in a file (<c>PhshMesh</c>). The plain ones are
/// stretched and moved as the game's model box is to become the mesh's, so the prop keeps the shapes it has (a pot's
/// hull, the larger balls that feel hits) at the mesh's size. A baked mesh stays the game's. Longshot gives the actor its
/// own copy of each file a path goes through, so no other actor that shares a shape changes.
/// </summary>
public static class PropCollision
{
    /// <summary>A stretch along the model's axes, then a move.</summary>
    public readonly record struct Fit(double[] Scale, double[] Move)
    {
        /// <summary>From the game's box to the mesh's. An axis the game's box has no size on is only moved.</summary>
        public static Fit Between(Vec3 fromMin, Vec3 fromMax, Vec3 toMin, Vec3 toMax)
        {
            double[] a = Of(fromMin), b = Of(fromMax), c = Of(toMin), d = Of(toMax);
            var scale = new double[3];
            var move = new double[3];
            for (int i = 0; i < 3; i++)
            {
                double had = b[i] - a[i];
                scale[i] = had < 0.01 ? 1 : Math.Max(d[i] - c[i], Thinnest) / had;
                move[i] = (c[i] + d[i]) / 2 - scale[i] * (a[i] + b[i]) / 2;
            }
            return new Fit(scale, move);
        }

        /// <summary>Whether it changes nothing worth writing (a hundredth of the size, half a centimetre).</summary>
        public bool Same => Scale.All(s => Math.Abs(s - 1) < 0.01) && Move.All(m => Math.Abs(m) < 0.005);
    }

    /// <summary>The thinnest a shape is made (2 cm): a flat mesh's is not flat.</summary>
    const double Thinnest = 0.02;

    /// <summary>The most values set for one actor: Longshot takes 10,000 changes, and 1 MiB, a patch.</summary>
    public const int Most = 4000;

    static readonly string[] Axes = ["X", "Y", "Z"];

    /// <summary>The kinds of shape whose numbers are in the file.</summary>
    static readonly string[] Plain = ["Box", "Sphere", "Capsule", "Cylinder", "Polytope"];

    /// <summary>
    /// The paths of the actor's <c>Physics</c> component and their values (<c>changeActor</c>'s <c>components</c>) that fit
    /// its shapes, and what is left as it was, in <paramref name="notes"/>. Empty when there is nothing to change.
    /// </summary>
    /// <param name="turned">Whether a bone, by name, is turned, moved or scaled at rest, so that a shape following it is not
    /// in the model's space.</param>
    public static Dictionary<string, object> Paths(SarcArchive pack, string actor, Fit fit, Func<string, bool> turned, List<string> notes)
    {
        var paths = new Dictionary<string, object>(StringComparer.Ordinal);
        if (fit.Same) return paths;
        if (!ActorBehaviour.Components(pack, actor).TryGetValue("PhysicsRef", out var reference)
            || File(pack, reference)?.GetValueOrDefault("ControllerSetPath") is not string { Length: > 0 } setPath
            || File(pack, setPath) is not { } set)
        {
            notes.Add("it has no collision of its own to fit");
            return paths;
        }
        if (set.GetValueOrDefault("ShapeNamePathAry") is not List<object?> { Count: > 0 } shapes)
        {
            notes.Add("its collision is another file's it shares, so it stays the game's");
            return paths;
        }
        var sensors = Bodies(pack, set, "RigidBodySensorNamePathAry").Values.ToHashSet(StringComparer.Ordinal);
        var bones = Followed(pack, set);
        int baked = 0, moving = 0, fitted = 0, large = 0;
        for (int s = 0; s < shapes.Count; s++)
        {
            if (shapes[s] is not Dictionary<string, object?> entry || entry.GetValueOrDefault("FilePath") is not string { Length: > 0 } path
                || File(pack, path) is not { } shape) continue;
            // (the pieces it breaks into are the game's broken model's)
            if (shape.GetValueOrDefault("EnableBreakableShapeCompound") is true) continue;
            string name = entry.GetValueOrDefault("Name") as string ?? "";
            if (shape.GetValueOrDefault("PhshMesh") is List<object?> { Count: > 0 }
                || shape.GetValueOrDefault("HeightField") is List<object?> { Count: > 0 }) baked++;
            if (!Plain.Any(kind => shape.GetValueOrDefault(kind) is List<object?> { Count: > 0 })) continue;
            var following = new[] { shape.GetValueOrDefault("TrackingBoneName") as string, bones.GetValueOrDefault(name) };
            if (following.Any(bone => bone is { Length: > 0 } && turned(bone))) { moving++; continue; }
            var values = new Dictionary<string, object>(StringComparer.Ordinal);
            Shape(values, $"ControllerSetPath/ShapeNamePathAry/{s}/FilePath", shape, fit, sensors.Contains(name));
            if (paths.Count + values.Count > Most) { large++; continue; }
            foreach (var (at, value) in values) paths[at] = value;
            fitted++;
        }
        if (fitted > 0) notes.Add($"its collision is fitted to your mesh's size ({fitted} of its shapes, each kept the kind it is)");
        if (baked > 0)
            notes.Add($"{(fitted > 0 ? "some of its collision" : "its collision")} is a baked mesh of the game's, which stays as it was: "
                + "Link touches the game's shape there, not yours");
        if (moving > 0) notes.Add($"{moving} of its shapes follow a moving bone and stay the game's");
        if (large > 0) notes.Add($"{large} of its shapes have too many points to fit and stay the game's");
        return paths;
    }

    static readonly Dictionary<string, HashSet<string>> BakedProps = new(StringComparer.Ordinal);

    /// <summary>
    /// The props with a body in some map's own baked collision (<see cref="BakedCollision"/>): in the game's maps, every
    /// placement of such a prop has one and none of any other has. Read from every map once (some seconds).
    /// </summary>
    public static IReadOnlySet<string> Baked(DumpFolder dump)
    {
        lock (BakedProps)
        {
            if (BakedProps.TryGetValue(dump.Root, out var had)) return had;
            var found = new HashSet<string>(StringComparer.Ordinal);
            Parallel.ForEach(MapSelection.Discover(dump), new ParallelOptions { MaxDegreeOfParallelism = 4 }, map =>
            {
                try
                {
                    var solid = BakedCollision.Placements(dump, map.Banc);
                    var here = FieldLoader.ReadPlacements(dump, map.Banc)
                        .Where(actor => CharacterIndex.IsProp(actor.Gyaml) && solid.Contains(actor.Hash)).Select(actor => actor.Gyaml).ToList();
                    lock (found) found.UnionWith(here);
                }
                catch (Exception e) when (e is ImportException or IOException or InvalidDataException) { }
            });
            return BakedProps[dump.Root] = found;
        }
    }

    static Dictionary<string, object?>? File(SarcArchive pack, string reference) =>
        pack.TryRead(ActorBehaviour.Member(reference), out var bytes) ? Byml.Load(bytes) as Dictionary<string, object?> : null;

    /// <summary>The set's named files of one list, read.</summary>
    static IEnumerable<(string Name, Dictionary<string, object?> File)> Named(SarcArchive pack, Dictionary<string, object?> set, string list)
    {
        foreach (var item in set.GetValueOrDefault(list) as List<object?> ?? [])
            if (item is Dictionary<string, object?> entry && entry.GetValueOrDefault("FilePath") is string { Length: > 0 } path
                && File(pack, path) is { } file) yield return (entry.GetValueOrDefault("Name") as string ?? "", file);
    }

    /// <summary>The shape each body of a list is made of, by the body's name.</summary>
    static Dictionary<string, string> Bodies(SarcArchive pack, Dictionary<string, object?> set, string list)
    {
        var found = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (name, file) in Named(pack, set, list))
            if (file.GetValueOrDefault("ShapeName") is string { Length: > 0 } shape) found.TryAdd(name, shape);
        return found;
    }

    /// <summary>The bone a shape's body follows, by the shape's name, for the bodies that follow one.</summary>
    static Dictionary<string, string> Followed(SarcArchive pack, Dictionary<string, object?> set)
    {
        var found = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string kind in new[] { "Entity", "Sensor" })
        {
            var bodies = Bodies(pack, set, $"RigidBody{kind}NamePathAry");
            foreach (var (_, file) in Named(pack, set, $"Controller{kind}NamePathAry"))
                foreach (var item in file.GetValueOrDefault("RigidBodyControllerUnitAry") as List<object?> ?? [])
                    if (item is Dictionary<string, object?> unit && unit.GetValueOrDefault("TrackingBoneName") is string { Length: > 0 } bone
                        && unit.GetValueOrDefault("Name") is string body && bodies.TryGetValue(body, out var shape)) found.TryAdd(shape, bone);
        }
        return found;
    }

    static void Shape(Dictionary<string, object> paths, string at, Dictionary<string, object?> shape, Fit fit, bool sensor)
    {
        foreach (string kind in Plain)
            if (shape.GetValueOrDefault(kind) is List<object?> items)
                for (int i = 0; i < items.Count; i++)
                    if (items[i] is Dictionary<string, object?> item) Item(paths, $"{at}/{kind}/{i}", kind, item, fit, sensor);
        if (shape.GetValueOrDefault("AutoCalc") is Dictionary<string, object?> sums) Sums(paths, $"{at}/AutoCalc", sums, fit.Scale, fit.Move);
    }

    static void Item(Dictionary<string, object> paths, string at, string kind, Dictionary<string, object?> item, Fit fit, bool sensor)
    {
        // (a shape's own axes, turned by its rotation: each stretched by how much the model's stretch lengthens it)
        var turn = Turn(Read(item.GetValueOrDefault("OffsetRotation")) ?? [0, 0, 0]);
        var scale = Enumerable.Range(0, 3).Select(i =>
            Math.Sqrt(Enumerable.Range(0, 3).Sum(row => Math.Pow(fit.Scale[row] * turn[row, i], 2)))).ToArray();
        // (its place moves by its offset when it has one, else by its own points)
        double[] own = [0, 0, 0];
        if (Read(item.GetValueOrDefault("OffsetTranslation")) is { } offset)
            Set(paths, $"{at}/OffsetTranslation", Enumerable.Range(0, 3).Select(i => fit.Scale[i] * offset[i] + fit.Move[i]).ToArray());
        else
            own = Enumerable.Range(0, 3).Select(i => Enumerable.Range(0, 3).Sum(row => turn[row, i] * fit.Move[row])).ToArray();
        double[] Moved(double[] point) => Enumerable.Range(0, 3).Select(i => scale[i] * point[i] + own[i]).ToArray();

        double[]? a = Read(item.GetValueOrDefault("CenterA")), b = Read(item.GetValueOrDefault("CenterB"));
        double? radius = Number(item.GetValueOrDefault("Radius"));
        switch (kind)
        {
            case "Box":
                if (Read(item.GetValueOrDefault("Center")) is { } middle) Set(paths, $"{at}/Center", Moved(middle));
                if (Read(item.GetValueOrDefault("HalfExtents")) is { } half)
                {
                    var made = Enumerable.Range(0, 3).Select(i => Math.Max(half[i] * scale[i], Thinnest / 2)).ToArray();
                    Set(paths, $"{at}/HalfExtents", made);
                    // (its corners' rounding is within it)
                    if (Number(item.GetValueOrDefault("ConvexRadius")) is { } round && round > made.Min() / 2)
                        paths[$"{at}/ConvexRadius"] = Rounded(made.Min() / 2);
                }
                break;
            case "Sphere":
                if (Read(item.GetValueOrDefault("Center")) is { } centre) Set(paths, $"{at}/Center", Moved(centre));
                if (radius is { } ball) paths[$"{at}/Radius"] = Rounded(ball * Round(scale, sensor));
                break;
            case "Capsule" or "Cylinder" when a is not null && b is not null:
            {
                var axis = Enumerable.Range(0, 3).Select(i => b[i] - a[i]).ToArray();
                double length = Math.Sqrt(axis.Sum(v => v * v));
                int along = length < 1e-6 ? 1 : Enumerable.Range(0, 3).MaxBy(i => Math.Abs(axis[i]));
                double[] newA = Moved(a), newB = Moved(b);
                if (radius is { } wide)
                {
                    double made = wide * Round(scale.Where((_, i) => i != along).ToArray(), sensor);
                    paths[$"{at}/Radius"] = Rounded(made);
                    // (a capsule's round ends are past its points: its whole length is what is stretched)
                    if (kind == "Capsule" && length >= 1e-6)
                    {
                        double span = Math.Sqrt(Enumerable.Range(0, 3).Sum(i => Math.Pow(newB[i] - newA[i], 2)));
                        double inner = Math.Max(span + 2 * wide * scale[along] - 2 * made, 0);
                        for (int i = 0; i < 3; i++)
                        {
                            double mid = (newA[i] + newB[i]) / 2, step = (newB[i] - newA[i]) / span * inner / 2;
                            (newA[i], newB[i]) = (mid - step, mid + step);
                        }
                    }
                }
                Set(paths, $"{at}/CenterA", newA);
                Set(paths, $"{at}/CenterB", newB);
                break;
            }
            case "Polytope" when item.GetValueOrDefault("Vertices") is List<object?> points:
            {
                var read = points.Select(Read).ToList();
                if (read.Count == 0 || read.Any(point => point is null)) break;
                for (int v = 0; v < read.Count; v++) Set(paths, $"{at}/Vertices/{v}", Moved(read[v]!));
                if (item.GetValueOrDefault("AutoCalc") is Dictionary<string, object?> sums && Read(sums.GetValueOrDefault("Min")) is { } low)
                {
                    // (most of the game's are of the hull in its own space, some of the hull in its place)
                    double Off(double[] shift) => Enumerable.Range(0, 3).Sum(i => Math.Abs(read.Min(point => point![i]) + shift[i] - low[i]));
                    bool placed = Read(item.GetValueOrDefault("OffsetTranslation")) is { } at0 && Off(at0) < Off([0, 0, 0]);
                    if (placed) Sums(paths, $"{at}/AutoCalc", sums, fit.Scale, fit.Move);
                    else Sums(paths, $"{at}/AutoCalc", sums, scale, own);
                }
                break;
            }
        }
    }

    /// <summary>A round thing's stretch: as much as its room on average, or, for one that feels hits, enough to cover the mesh.</summary>
    static double Round(double[] scale, bool sensor) =>
        sensor ? scale.Max() : Math.Pow(scale.Aggregate(1.0, (product, s) => product * s), 1.0 / scale.Length);

    /// <summary>The sums the game keeps of a shape: its box, middle, volume and the volume's inertia, stretched with it.</summary>
    static void Sums(Dictionary<string, object> paths, string at, Dictionary<string, object?> sums, double[] scale, double[] move)
    {
        foreach (string corner in new[] { "Center", "Min", "Max" })
            if (Read(sums.GetValueOrDefault(corner)) is { } point)
                Set(paths, $"{at}/{corner}", Enumerable.Range(0, 3).Select(i => scale[i] * point[i] + move[i]).ToArray());
        double grown = scale[0] * scale[1] * scale[2];
        if (Number(sums.GetValueOrDefault("Volume")) is { } volume) paths[$"{at}/Volume"] = Rounded(volume * grown);
        if (Read(sums.GetValueOrDefault("Tensor")) is not { } tensor) return;
        // (the inertia about an axis is of the other two axes' spreads, each stretched by its square; the game's are a
        // unit of mass's for a shape's sums: a box of half sides 1, 1, 1 and volume 8 has 0.6667)
        double half = (tensor[0] + tensor[1] + tensor[2]) / 2;
        var spread = Enumerable.Range(0, 3).Select(i => Math.Max(half - tensor[i], 0) * scale[i] * scale[i]).ToArray();
        Set(paths, $"{at}/Tensor", [spread[1] + spread[2], spread[0] + spread[2], spread[0] + spread[1]]);
    }

    static void Set(Dictionary<string, object> paths, string at, double[] value)
    {
        for (int i = 0; i < 3; i++) paths[$"{at}/{Axes[i]}"] = Rounded(value[i]);
    }

    static double Rounded(double value) => Math.Round(value, 6) + 0.0;

    static double[] Of(Vec3 v) => [v.X, v.Y, v.Z];

    static double? Number(object? value) => value is float or double or int or long or uint
        ? Convert.ToDouble(value, CultureInfo.InvariantCulture) : null;

    static double[]? Read(object? value)
    {
        if (value is not Dictionary<string, object?> map) return null;
        var read = Axes.Select(axis => Number(map.GetValueOrDefault(axis))).ToArray();
        return read.All(part => part is not null) ? [.. read.Select(part => part!.Value)] : null;
    }

    /// <summary>A rotation about x, then y, then z, in degrees.</summary>
    static double[,] Turn(double[] degrees)
    {
        double x = degrees[0] * Math.PI / 180, y = degrees[1] * Math.PI / 180, z = degrees[2] * Math.PI / 180;
        double cx = Math.Cos(x), sx = Math.Sin(x), cy = Math.Cos(y), sy = Math.Sin(y), cz = Math.Cos(z), sz = Math.Sin(z);
        return new[,]
        {
            { cz * cy, cz * sy * sx - sz * cx, cz * sy * cx + sz * sx },
            { sz * cy, sz * sy * sx + cz * cx, sz * sy * cx - cz * sx },
            { -sy, cy * sx, cy * cx },
        };
    }
}
