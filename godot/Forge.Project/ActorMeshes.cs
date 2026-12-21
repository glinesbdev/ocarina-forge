using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>The author's own mesh on an actor (<see cref="ActorLook.Mesh"/>).</summary>
/// <param name="File">The OBJ's file name in the actor's look folder.</param>
/// <param name="Part">The part of the actor's model the mesh is written into (its material is the mesh's), or null for
/// the one <see cref="ActorMeshes.Choose"/> picks.</param>
/// <param name="Bone">The bone the mesh moves with, or null for the one picked.</param>
public sealed record ActorMesh(string File, string? Part = null, string? Bone = null);

/// <summary>
/// Where in an actor's model a mesh can go: a part (one of its shapes, with its material) and a bone that some of that
/// part's vertices ride on wholly. The mesh's vertices are copies of <see cref="Vertex"/> with their own places, so they
/// keep its bone index and weights and move with <see cref="Bone"/>.
/// </summary>
/// <param name="Depth">The bone's distance from the skeleton's root, in bones.</param>
/// <param name="Riders">How many of the part's vertices ride wholly on the bone.</param>
public sealed record MeshAnchor(string Part, int Shape, string Bone, int Depth, int Vertex, int Riders, int PartVertices);

/// <summary>
/// What an export ships for an actor's own mesh: Longshot copies the actor's model from the player's game to a model
/// name of the mod's (<c>alias</c>), the mod's asset patch makes the copy the mesh, and the actor names the copy
/// (<c>changeActor</c>: its ModelInfo and its ActorInfo row). Nothing of the game ships, and the game's own model is
/// unchanged, so every other actor that wears it looks as it did (seen in the game, 2026-12-20: pots made spheres).
/// </summary>
public sealed record BuiltMesh(string From, string To, string PatchPath, byte[] Patch, MeshAnchor Anchor, MeshGeometry Geometry,
    Dictionary<string, IReadOnlyDictionary<string, object>> Components, Dictionary<string, IReadOnlyDictionary<string, object>> Rows,
    List<string> Notes);

/// <summary>
/// An actor's own mesh, written into its game model (<see cref="BfresGeometryWriter"/>) as a rigid mesh: the whole mesh
/// moves with one bone, and the animations do not bend it. The model's other parts are drawn empty.
/// </summary>
public static class ActorMeshes
{
    /// <summary>The mesh's file in the actor's look folder: always an OBJ (a glTF is made one when it is chosen).</summary>
    public const string FileName = "mesh.obj";

    /// <summary>The model name of the mod's copy of an actor's model.</summary>
    public static string Project(string actor) => "Forge_" + actor;

    /// <summary>
    /// The places a mesh can go in the actor's model: every part and bone with vertices riding wholly on it, the bones of
    /// the body's middle first, then of the sides, each nearest the root first. Null when the dump has no model for the actor.
    /// </summary>
    public static (string Path, List<MeshAnchor> Anchors)? Anchors(DumpFolder dump, string actor)
    {
        if (ModelLocator.Find(dump, actor, []) is not { } resolved) return null;
        byte[] file = dump.Read(resolved.Path);
        var skeleton = resolved.Model.Skeleton;
        int Depth(int bone)
        {
            int depth = 0;
            for (int at = bone; at >= 0 && at < skeleton.Count && skeleton[at].Parent >= 0 && depth < skeleton.Count; depth++)
                at = skeleton[at].Parent;
            return depth;
        }
        var parts = resolved.Model.Parts.Where(part => part.Lod == 0).ToList();
        var anchors = new List<MeshAnchor>();
        var shapes = BfresGeometryWriter.Shapes(file);
        for (int s = 0; s < shapes.Count; s++)
        {
            var shape = shapes[s];
            var part = parts.FirstOrDefault(item => item.Name == shape.Name);
            // (a part drawn whole with one bone keeps its places in that bone's space: in a skinned model, where the
            // mesh is placed in the model's space, only the skinned parts are used)
            if (shape.SkinCount == 0 && shapes.Any(other => other.SkinCount >= 2)) continue;
            foreach (var (_, riders, first) in BfresGeometryWriter.OneBoneVertices(file, shape))
            {
                // (the bone's name through Forge's reading of the weights; the index the game reads is the vertex's own)
                string bone = part?.Weights is { } weights && first < weights.Count && weights[first].A < skeleton.Count
                    ? skeleton[weights[first].A].Name : skeleton.Count > 0 ? skeleton[0].Name : "";
                int depth = part?.Weights is { } w && first < w.Count ? Depth(w[first].A) : 0;
                anchors.Add(new MeshAnchor(shape.Name, s, bone, depth, first, riders, shape.VertexCount));
            }
        }
        // (a bone of the body's middle first, nearest the root: a mesh on a leg or an arm swings with it)
        return (resolved.Path, anchors.OrderBy(item => Side(item.Bone)).ThenBy(item => item.Depth)
            .ThenByDescending(item => item.Riders).ThenBy(item => item.Shape).ToList());
    }

    /// <summary>Whether a bone is of one side (<c>Leg_1_R</c>, <c>Arm_L</c>, <c>Wing_Open__2_R</c>): 1, else 0.</summary>
    static int Side(string bone) =>
        System.Text.RegularExpressions.Regex.IsMatch(bone, @"_[LR](_\d+)?\z") ? 1 : 0;

    /// <summary>The anchor of that part and bone, else of that bone, else the first (nearest the root).</summary>
    public static MeshAnchor? Choose(IReadOnlyList<MeshAnchor> anchors, string? part, string? bone) =>
        anchors.FirstOrDefault(item => item.Part == part && item.Bone == bone)
        ?? (bone is null ? null : anchors.FirstOrDefault(item => item.Bone == bone))
        ?? (part is null ? null : anchors.FirstOrDefault(item => item.Part == part))
        ?? anchors.FirstOrDefault();

    /// <summary>
    /// Gives the actor the OBJ as its own model, copied into its look folder: read first, so a file that is not a mesh is
    /// refused. Another model or pictures it had are no longer used.
    /// </summary>
    public static (string Saved, MeshGeometry Geometry) Set(string projectDir, string actor, string obj)
    {
        if (!ActorLooks.ValidName(actor)) throw new InvalidOperationException($"{actor} is not an actor's name.");
        var geometry = ObjMesh.Read(File.ReadAllText(obj));
        string target = Path.Combine(ActorLooks.Images(projectDir, actor), FileName);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        if (!string.Equals(Path.GetFullPath(obj), Path.GetFullPath(target), StringComparison.OrdinalIgnoreCase))
            File.Copy(obj, target, overwrite: true);
        var had = ActorLooks.Read(projectDir, actor).Mesh;
        ActorLooks.Write(projectDir, actor, ActorLook.None with { Mesh = new ActorMesh(FileName, had?.Part, had?.Bone) });
        return (target, geometry);
    }

    /// <summary>Chooses the part and bone of the actor's mesh.</summary>
    public static void SetAnchor(string projectDir, string actor, string? part, string? bone)
    {
        var look = ActorLooks.Read(projectDir, actor);
        if (look.Mesh is not { } mesh) return;
        ActorLooks.Write(projectDir, actor, look with { Mesh = mesh with { Part = part, Bone = bone } });
    }

    /// <summary>The actor's mesh in its model, as the export ships it. Throws when it cannot be.</summary>
    public static BuiltMesh Build(DumpFolder dump, string projectDir, string actor, ActorMesh mesh)
    {
        string obj = Path.Combine(ActorLooks.Images(projectDir, actor), mesh.File);
        if (!File.Exists(obj)) throw new ImportException($"{ActorLooks.Folder}/{actor}/{mesh.File} is not there");
        var geometry = ObjMesh.Read(File.ReadAllText(obj));
        if (Anchors(dump, actor) is not var (path, anchors)) throw new ImportException($"the dump has no model for {actor}");
        if (Choose(anchors, mesh.Part, mesh.Bone) is not { } anchor)
            throw new ImportException($"{actor}'s model has no part with vertices on a single bone to copy the mesh's from");
        var notes = new List<string>();
        if (mesh.Part is not null && mesh.Bone is not null && (anchor.Part != mesh.Part || anchor.Bone != mesh.Bone))
            notes.Add($"its model has no {mesh.Part} on {mesh.Bone} any more, so the mesh goes in {anchor.Part} on {anchor.Bone}");

        // (the names the actor finds its model by, and the copy's: another model name, the same file name in it)
        string name = Path.GetFileName(path);
        int dot = name.IndexOf('.');
        if (dot <= 0) throw new ImportException($"{path} is not named as the game's models are");
        string project = name[..dot];
        var info = ActorLooks.ModelInfo(dump, actor);
        if (info?.GetValueOrDefault("ModelProjectName") is not string named || named != project)
            throw new ImportException($"{actor}'s ModelInfo does not name {project}, the model Forge found for it");
        string copy = Project(actor);
        string to = $"{Path.GetDirectoryName(path)!.Replace('\\', '/')}/{copy}{name[dot..]}";

        byte[] original = dump.Read(path);
        var shape = BfresGeometryWriter.Shapes(original)[anchor.Shape];
        byte[] written = BfresGeometryWriter.Write(original, shape, geometry.Vertices, geometry.Indices, anchor.Vertex);
        // (the other parts drawn empty: their vertices are left as they are, for a part sharing them or the game's cloth)
        var shapes = BfresGeometryWriter.Shapes(written);
        for (int s = 0; s < shapes.Count; s++)
            if (s != anchor.Shape) written = BfresGeometryWriter.Empty(written, shapes[s]);
        if (shapes.Count > 1) notes.Add($"its model's other {shapes.Count - 1} parts are not drawn");

        var components = new Dictionary<string, IReadOnlyDictionary<string, object>>(StringComparer.Ordinal)
        {
            ["ModelInfo"] = new Dictionary<string, object>(StringComparer.Ordinal) { ["ModelProjectName"] = copy },
        };
        var rows = new Dictionary<string, IReadOnlyDictionary<string, object>>(StringComparer.Ordinal);
        if (ActorLooks.Row(dump, "ActorInfo", actor) is { } row)
        {
            // (only the fields the row has: Longshot sets a row's fields where it has them)
            var fields = new Dictionary<string, object>(StringComparer.Ordinal);
            if (row.ContainsKey("ModelProjectName")) fields["ModelProjectName"] = copy;
            foreach (var (key, corner) in new[] { ("ModelAabbMin", geometry.Min), ("ModelAabbMax", geometry.Max) })
                if (row.GetValueOrDefault(key) is Dictionary<string, object?> box)
                    foreach (var (axis, value) in new[] { ("X", corner.X), ("Y", corner.Y), ("Z", corner.Z) })
                        if (box.ContainsKey(axis)) fields[$"{key}/{axis}"] = Math.Round(value, 4);
            if (fields.Count > 0) rows["ActorInfo"] = fields;
        }
        return new BuiltMesh(path, to, $"romfs/{to}.lspatch", LsPatch.Make(original, written), anchor, geometry,
            components, rows, notes);
    }
}
