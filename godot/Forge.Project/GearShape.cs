using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>
/// The shape the author gave a sword or a shield: a scene in the item's folder (<see cref="File"/>), with a node for the sword and one
/// for its sheath, or one for the shield. What is under each is one mesh with one picture in the mod, which the editor makes of the scene
/// (<see cref="Made"/>) when it is saved and at each export. The folder is Forge's: Godot does not look into it.
/// </summary>
public static class GearShape
{
    public const string File = "shape.tscn", Made = "made";

    /// <summary>The nodes of the scene that are the thing, and the names of their files.</summary>
    public const string Sword = "Sword", Sheath = "Sheath", Shield = "Shield";

    /// <summary>The pictures made with a mesh: its colours, how rough it is, and where it is metal.</summary>
    public const string Colour = "colour", Rough = "rough", Metal = "metal";

    /// <summary>The look of a shape in maps and in the editor, beside what goes in the mod: Godot's own file.</summary>
    public const string Shown = "shown.res";

    /// <summary>Where the far end of the scene's reach was when it was last read, so that a number changed in the Inspector since is not taken back.</summary>
    const string ReachFile = "reach.txt";

    public static string Scene(string id) => $"res://{OwnItems.Folder}/{id}/{File}";

    /// <summary>The item of the project whose shape a scene is, or null.</summary>
    public static string? IdOf(string scene) => scene.StartsWith("res://", StringComparison.Ordinal) && scene[6..].Split('/') is [OwnItems.Folder, var id, File] && OwnIds.Valid(id) ? id : null;

    public static bool Has(string projectDir, string id) => System.IO.File.Exists(OwnItems.Disk(projectDir, id, File));

    public static IReadOnlyList<string> Parts(GearKind kind) => kind switch { GearKind.Sword => [Sword, Sheath], GearKind.Shield => [Shield], _ => [] };

    public static string MeshFile(string projectDir, string id, string part) => OwnItems.Disk(projectDir, id, Path.Combine(Made, $"{part.ToLowerInvariant()}.lsmesh"));

    public static string PictureFile(string projectDir, string id, string part, string picture) => OwnItems.Disk(projectDir, id, Path.Combine(Made, $"{part.ToLowerInvariant()}_{picture}.png"));

    /// <summary>What was made of a part, or null for one with nothing under it, or of a shape whose scene is gone.</summary>
    public static MeshGeometry? Mesh(string projectDir, string id, string part)
    {
        string file = MeshFile(projectDir, id, part);
        if (!Has(projectDir, id) || !System.IO.File.Exists(file)) return null;
        try { return StaticMesh.Read(System.IO.File.ReadAllBytes(file)).Mesh; }
        catch (ImportException) { return null; }
    }

    /// <summary>Keeps what the scene is now. A part with nothing under it is null, and an older one's files are gone then: none of them is ever in a mod.</summary>
    public static void Keep(string projectDir, string id, IReadOnlyDictionary<string, (byte[] Mesh, IReadOnlyDictionary<string, byte[]> Pictures)?> parts)
    {
        string folder = OwnItems.Disk(projectDir, id, Made);
        var files = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        foreach (var (part, made) in parts)
            if (made is { } is_)
            {
                files[MeshFile(projectDir, id, part)] = is_.Mesh;
                foreach (var (picture, png) in is_.Pictures) files[PictureFile(projectDir, id, part, picture)] = png;
            }
        if (files.Count > 0) Hidden(folder);
        if (Directory.Exists(folder))
            foreach (string old in Directory.EnumerateFiles(folder).ToList())
                if (!files.ContainsKey(Path.Combine(folder, Path.GetFileName(old))) && Path.GetExtension(old) is ".lsmesh" or ".png") Change(old, null);
        foreach (var (file, data) in files)
            if (!System.IO.File.Exists(file) || !System.IO.File.ReadAllBytes(file).AsSpan().SequenceEqual(data)) Change(file, data);

        static void Change(string file, byte[]? data)
        {
            RunJournal.Writing(file);
            if (data is null) System.IO.File.Delete(file);
            else System.IO.File.WriteAllBytes(file, data);
        }
    }

    /// <summary>Makes the folder, which Godot does not look into: it would import what is in it, and show it as if it were the author's.</summary>
    public static void Hidden(string folder)
    {
        Directory.CreateDirectory(folder);
        string mark = Path.Combine(folder, ".gdignore");
        if (!System.IO.File.Exists(mark)) System.IO.File.WriteAllBytes(mark, []);
    }

    /// <summary>What <see cref="KeepReach"/> kept, or null.</summary>
    public static double? LastReach(string projectDir, string id) => OwnItems.Disk(projectDir, id, Path.Combine(Made, ReachFile)) is var file && System.IO.File.Exists(file)
        && double.TryParse(System.IO.File.ReadAllText(file), System.Globalization.CultureInfo.InvariantCulture, out double reach) ? reach : null;

    /// <summary>Keeps where the scene's reach ends now. The file is written each time, and is as new as what was made of the scene (<see cref="Stale"/>).</summary>
    public static void KeepReach(string projectDir, string id, double? reach)
    {
        Hidden(OwnItems.Disk(projectDir, id, Made));
        System.IO.File.WriteAllText(OwnItems.Disk(projectDir, id, Path.Combine(Made, ReachFile)), reach?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "");
    }

    /// <summary>Whether the scene was written after what was made of it, by an undo or another program.</summary>
    public static bool Stale(string projectDir, string id) => Has(projectDir, id) && OwnItems.Disk(projectDir, id, Path.Combine(Made, ReachFile)) is var made
        && (!System.IO.File.Exists(made) || System.IO.File.GetLastWriteTimeUtc(made) < System.IO.File.GetLastWriteTimeUtc(OwnItems.Disk(projectDir, id, File)));

    /// <summary>How far the middle of a shield can be from where the game turns it before that is said: none of the game's own is 4 cm off.</summary>
    const double Aside = 0.1;

    /// <summary>What looks wrong with a mesh for a thing in Link's hand, from his hand along +Z, and how to put it right; or null.</summary>
    /// <param name="middle">Where the middle of a shield is to be (<see cref="GearModel.Middle"/>), or null where the game's files are not there to say.</param>
    public static string? Odd(GearKind kind, string part, Vec3 min, Vec3 max, Vec3? middle = null)
    {
        double x = max.X - min.X, y = max.Y - min.Y, z = max.Z - min.Z, largest = Math.Max(x, Math.Max(y, z));
        if (largest is > 8 or < 0.05) return FormattableString.Invariant($"It is {largest:0.##} m in size: check the file's units, or scale the mesh.");
        if (kind == GearKind.Shield)
        {
            if (y > Math.Max(x, z) * 0.8) return "A shield's front looks along +Y (green), and this one is deepest that way: turn it.";
            if (middle is not { } about) return null;
            double off = Math.Sqrt(Math.Pow((min.X + max.X) / 2 - about.X, 2) + Math.Pow((min.Y + max.Y) / 2 - about.Y, 2) + Math.Pow((min.Z + max.Z) / 2 - about.Z, 2));
            return off <= Aside ? null : FormattableString.Invariant($"Its middle is {off:0.00} m from where the game turns a shield, so it sits askew on Link: move its middle to ({about.X:0.###}, {about.Y:0.###}, {about.Z:0.###}) in the scene.");
        }
        if (z < largest * 0.8) return $"A blade points along +Z (blue), and this one is longest along {(x >= y ? "X (red): turn it -90° about Y" : "Y (green): turn it 90° about X")}, and half around if the tip is at the wrong end then.";
        if (part == Sword && (min.Z > 0.1 || max.Z < 0.1)) return "Link's hand is at the mark, and the handle is not there: move the mesh along Z.";
        if (Math.Abs(min.X + max.X) / 2 > x || Math.Abs(min.Y + max.Y) / 2 > Math.Max(y, 0.1)) return "It is beside Link's hand, which is at the mark: move it there.";
        return null;
    }
}

/// <summary>What of the game's model of a sword, sheath or shield a shape of the author's takes the place of.</summary>
/// <param name="Shape">The name of the model's largest part: it draws the author's mesh, and the others draw nothing.</param>
/// <param name="Textures">The pictures its material has, which the author's are in place of.</param>
/// <param name="Tip">How far along +Z the model goes.</param>
/// <param name="Middle">What the game turns a shield about, on his arm and on his back. It is beside his hand, which is where the model begins.</param>
public sealed record GearModel(string Actor, string Shape, IReadOnlyList<string> Textures, double Tip, int Shapes, Vec3 Middle)
{
    /// <summary>The bone the whole of it hangs on.</summary>
    const string Bone = "Skl_Root";

    static readonly Dictionary<(string Dump, string Actor), GearModel?> Known = [];

    public static GearModel? Of(DumpFolder dump, string actor)
    {
        lock (Known)
            if (Known.TryGetValue((dump.Root, actor), out var known)) return known;
        GearModel? read = null;
        try
        {
            var model = ModelLocator.Find(dump, actor, [])?.Model;
            var near = model is null ? [] : Near(model);
            if (near.OrderByDescending(part => part.Indices.Count).ThenBy(part => part.Name, StringComparer.Ordinal).FirstOrDefault() is { } largest)
                read = new GearModel(actor, largest.Name, [.. largest.Binds.Select(bind => bind.Texture).Where(name => name.Length > 0 && !name.StartsWith("CmnTex_", StringComparison.Ordinal)).Distinct()],
                    near.Max(part => part.Positions.Max(at => at.Z)), near.Count, MiddleOf(model!));
        }
        catch (ImportException) { }
        lock (Known) Known[(dump.Root, actor)] = read;
        return read;
    }

    static List<ImportedPart> Near(ImportedModel model) => [.. model.Parts.Where(part => part.Lod == 0 && part.Positions.Count > 0)];

    /// <summary>Where a model's bone is, or the middle of what is seen of one without.</summary>
    public static Vec3 MiddleOf(ImportedModel model)
    {
        int bone = model.Skeleton.FindIndex(bone => bone.Name == Bone);
        if (bone >= 0)
        {
            var (x, y, z) = BindPose.Apply(BindPose.Worlds([.. model.Skeleton.Select(at => new BindPose.Bone(at.Parent, at.Px, at.Py, at.Pz, at.Rx, at.Ry, at.Rz, at.Rw, at.Sx, at.Sy, at.Sz, 0, at.Rigid))])[bone], 0, 0, 0);
            return new Vec3(x, y, z);
        }
        var all = Near(model).SelectMany(part => part.Positions).ToList();
        return all.Count == 0 ? new Vec3(0, 0, 0) : new Vec3(Half(at => at.X), Half(at => at.Y), Half(at => at.Z));

        double Half(Func<Vec3, double> of) => (all.Min(of) + all.Max(of)) / 2;
    }

    /// <summary>Whether its material can look like metal.</summary>
    public bool KnowsMetal => Textures.Any(name => ActorLooks.Kind(name) == "metal");
}
