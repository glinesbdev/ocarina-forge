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
/// <param name="Influences">The bones a vertex of the part can move with (its skin count): a skinned mesh keeps that many.</param>
/// <param name="PartBones">How many bones the part's vertices move with: a skinned mesh's weights are kept to those.</param>
public sealed record MeshAnchor(string Part, int Shape, string Bone, int Depth, int Vertex, int Riders, int PartVertices,
    int Influences = 0, int PartBones = 0);

/// <summary>
/// What an export ships for an actor's own mesh: Longshot copies the actor's model from the player's game to a model
/// name of the mod's (<c>alias</c>), the mod's asset patch makes the copy the mesh, and the actor names the copy
/// (<c>changeActor</c>: its ModelInfo and its ActorInfo row). Nothing of the game ships, and the game's own model is
/// unchanged, so every other actor that wears it looks as it did (seen in the game, 2026-12-20: pots made spheres).
/// </summary>
/// <param name="Companions">Other game files copied to the mod's model name: the ones the game finds by the model's name
/// (<see cref="ActorMeshes.Companions"/>).</param>
public sealed record BuiltMesh(string From, string To, string PatchPath, byte[] Patch, MeshAnchor Anchor, MeshGeometry Geometry,
    Dictionary<string, IReadOnlyDictionary<string, object>> Components, Dictionary<string, IReadOnlyDictionary<string, object>> Rows,
    List<string> Notes, IReadOnlyList<(string From, string To)> Companions);

/// <summary>
/// An actor's own mesh, written into its game model (<see cref="BfresGeometryWriter"/>). A mesh without bone weights is
/// rigid: the whole mesh moves with one bone, and the animations do not bend it. A mesh with them (<see cref="MeshGeometry.Bones"/>,
/// from a glTF rigged to the actor's skeleton) is skinned: each vertex moves with its bones, found by name in the game's
/// skeleton. The model's other parts are drawn empty.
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
    public static (string Path, List<MeshAnchor> Anchors)? Anchors(DumpFolder dump, string actor) =>
        Locate(dump, actor) is var (resolved, anchors) ? (resolved.Path, anchors) : null;

    static (ResolvedModel Resolved, List<MeshAnchor> Anchors)? Locate(DumpFolder dump, string actor)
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
                anchors.Add(new MeshAnchor(shape.Name, s, bone, depth, first, riders, shape.VertexCount, shape.SkinCount,
                    part?.ShapeBones.Count ?? 0));
            }
        }
        // (a bone of the body's middle first, nearest the root: a mesh on a leg or an arm swings with it)
        return (resolved, anchors.OrderBy(item => Side(item.Bone)).ThenBy(item => item.Depth)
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
    /// The part and bone the actor's mesh goes in. A skinned mesh goes, unless a part that bends is chosen, in the part
    /// that moves with the most bones: its weights are kept to those. A chosen part whose vertices move with one bone each
    /// (as one picked for a rigid mesh) cannot hold its weights, so it is passed over, with a note.
    /// </summary>
    public static MeshAnchor? ChooseFor(IReadOnlyList<MeshAnchor> anchors, ActorMesh mesh, bool skinned, List<string> notes)
    {
        if (!skinned) return Choose(anchors, mesh.Part, mesh.Bone);
        var bending = anchors.OrderByDescending(item => item.Influences >= 2 ? item.PartBones : -1).ToList();
        string? part = mesh.Part;
        if (part is not null && !anchors.Any(item => item.Part == part && item.Influences >= 2))
        {
            var chosen = Choose(bending, null, null);
            if (chosen is not null) notes.Add($"{part} cannot bend (each of its vertices moves with one bone), so the skinned mesh goes in {chosen.Part}");
            part = null;
        }
        return Choose(bending, part, part is null ? null : mesh.Bone);
    }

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

    /// <summary>Whether the actor's mesh file has bone weights (a <c>vw</c> line): it bends with the actor's animations.</summary>
    public static bool Skinned(string projectDir, string actor, ActorMesh mesh)
    {
        string obj = Path.Combine(ActorLooks.Images(projectDir, actor), mesh.File);
        return File.Exists(obj) && File.ReadLines(obj).Any(line => line.StartsWith("vw", StringComparison.Ordinal));
    }

    /// <summary>Chooses the part and bone of the actor's mesh.</summary>
    public static void SetAnchor(string projectDir, string actor, string? part, string? bone)
    {
        var look = ActorLooks.Read(projectDir, actor);
        if (look.Mesh is not { } mesh) return;
        ActorLooks.Write(projectDir, actor, look with { Mesh = mesh with { Part = part, Bone = bone } });
    }

    /// <summary>
    /// The mesh's vertices given the bones they move with, as the game stores them: each bone named in the mesh found in the
    /// skeleton (by its own name, or the name Godot gives it), then kept to the bones the part already moves with (a bone
    /// that is not one of them gives its weight to its nearest parent that is), the heaviest the part's skin count, each by
    /// its smooth-matrix slot (the index a skinned vertex stores, as Fado's, Malon's and the Octorok's models all show:
    /// research, 2026-12-21). A vertex with no bone found moves with
    /// <paramref name="homeBone"/> (the bone chosen for the mesh), or its nearest parent the part moves with.
    /// </summary>
    static MeshGeometry Skin(ImportedModel model, MeshAnchor anchor, string homeBone, MeshGeometry geometry, List<string> notes)
    {
        var skeleton = model.Skeleton;
        var byName = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int b = 0; b < skeleton.Count; b++) byName.TryAdd(skeleton[b].Name, b);
        var godot = ActorAnimations.GodotBoneNames(skeleton.Select(bone => bone.Name));
        for (int b = 0; b < godot.Count; b++) byName.TryAdd(godot[b], b);
        var folded = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, b) in byName) folded.TryAdd(name, b);
        var part = model.Parts.FirstOrDefault(item => item.Lod == 0 && item.Name == anchor.Part);
        var allowed = (part?.ShapeBones ?? []).Where(b => b >= 0 && b < skeleton.Count && skeleton[b].Smooth >= 0).ToHashSet();
        int home = byName.TryGetValue(homeBone, out int found) ? found : -1;
        int Kept(int bone)
        {
            for (int at = bone, steps = 0; at >= 0 && at < skeleton.Count && steps <= skeleton.Count; at = skeleton[at].Parent, steps++)
                if (allowed.Contains(at)) return at;
            return -1;
        }
        if (home < 0 || Kept(home) < 0) home = allowed.Count > 0 ? allowed.Min() : -1;
        else home = Kept(home);
        if (home < 0) throw new ImportException($"{anchor.Part} moves with no bone a skinned mesh can use");

        var unknown = new SortedSet<string>(StringComparer.Ordinal);
        var moved = new SortedSet<string>(StringComparer.Ordinal);
        int alone = 0, cut = 0;
        var vertices = new WriteVertex[geometry.Vertices.Count];
        var cache = new Dictionary<IReadOnlyList<(string Bone, double Weight)>, List<(int Slot, double Weight)>>(ReferenceEqualityComparer.Instance);
        for (int v = 0; v < vertices.Length; v++)
        {
            var weights = geometry.Bones![v];
            if (!cache.TryGetValue(weights, out var skin))
            {
                var sums = new Dictionary<int, double>();
                foreach (var (name, weight) in weights)
                {
                    if (!byName.TryGetValue(name, out int bone) && !folded.TryGetValue(name, out bone)) { unknown.Add(name); continue; }
                    int kept = Kept(bone);
                    if (kept < 0) { unknown.Add(name); continue; }
                    if (kept != bone) moved.Add($"{skeleton[bone].Name} to {skeleton[kept].Name}");
                    sums[kept] = sums.GetValueOrDefault(kept) + weight;
                }
                if (sums.Count == 0) { sums[home] = 1; alone++; }
                if (sums.Count > anchor.Influences) cut++;
                skin = sums.OrderByDescending(pair => pair.Value).Take(Math.Max(anchor.Influences, 1))
                    .Select(pair => (skeleton[pair.Key].Smooth, pair.Value)).ToList();
                cache[weights] = skin;
            }
            vertices[v] = geometry.Vertices[v] with { Skin = skin };
        }
        int bones = vertices.SelectMany(vertex => vertex.Skin!).Select(item => item.Slot).Distinct().Count();
        notes.Add($"it is skinned: it moves with {bones} of the {allowed.Count} bones {anchor.Part} moves with");
        if (unknown.Count > 0)
            notes.Add($"{unknown.Count} of its bones are not in the actor's skeleton ({string.Join(", ", unknown.Take(6))}{(unknown.Count > 6 ? ", ..." : "")}): their weights are left out");
        if (moved.Count > 0)
            notes.Add($"{moved.Count} of its bones are not ones {anchor.Part} moves with, so their weights go to a parent ({string.Join(", ", moved.Take(4))}{(moved.Count > 4 ? ", ..." : "")})");
        if (alone > 0) notes.Add($"{alone} of its weightings name no bone found, so those vertices move with {skeleton[home].Name}");
        if (cut > 0) notes.Add($"{cut} of its weightings have more than {anchor.Influences} bones, the most {anchor.Part} keeps: the lightest are left out");
        return geometry with { Vertices = vertices };
    }

    /// <summary>
    /// The ActorInfo row's model box for the mesh: the game's box grown to hold the mesh, never made smaller. The game
    /// reads the box for more than drawing: Fado's talk check (<c>Attention/ClientParam/Npc_Kokiri_Fado_Child_Talk</c>, a
    /// fan from Link with the model's own area, <c>ForceEditModeArea</c> false) found nothing to talk to with his box made
    /// a stick figure's (bottom 21 cm above the ground, 15 cm deep: a game run, 2026-12-21). Only the corners and axes the
    /// row has are set, and only those the mesh moves out; none when the row has no box.
    /// </summary>
    public static Dictionary<string, object> Bounds(IReadOnlyDictionary<string, object?> row, MeshGeometry geometry)
    {
        var fields = new Dictionary<string, object>(StringComparer.Ordinal);
        foreach (var (key, corner, outward) in new[] { ("ModelAabbMin", geometry.Min, -1), ("ModelAabbMax", geometry.Max, 1) })
        {
            if (row.GetValueOrDefault(key) is not IReadOnlyDictionary<string, object?> box) continue;
            foreach (var (axis, mesh) in new[] { ("X", corner.X), ("Y", corner.Y), ("Z", corner.Z) })
            {
                if (!box.TryGetValue(axis, out object? had)) continue;
                double game = had is IConvertible number ? number.ToDouble(System.Globalization.CultureInfo.InvariantCulture) : double.NaN;
                double value = double.IsFinite(game) ? (outward > 0 ? Math.Max(game, mesh) : Math.Min(game, mesh)) : mesh;
                if (double.IsFinite(game) && value == game) continue;
                fields[$"{key}/{axis}"] = Math.Round(value, 4);
            }
        }
        return fields;
    }

    /// <summary>
    /// The game files named after a model project that the copy needs under its own name: the model's own animation file
    /// (<c>Model/&lt;project&gt;.anim.bfres.zs</c>, Fado's holds his first pose), which the game finds by the model's name
    /// and not through a file the actor's pack names. Each is copied as it is, when the dump has it.
    /// </summary>
    public static List<(string From, string To)> Companions(DumpFolder dump, string modelPath, string project, string copy)
    {
        string folder = Path.GetDirectoryName(modelPath)!.Replace('\\', '/');
        var found = new List<(string From, string To)>();
        foreach (string suffix in new[] { ".anim.bfres.zs" })
        {
            string from = $"{folder}/{project}{suffix}";
            if (dump.Exists(from)) found.Add((from, $"{folder}/{copy}{suffix}"));
        }
        return found;
    }

    /// <summary>The actor's mesh in its model, as the export ships it. Throws when it cannot be.</summary>
    public static BuiltMesh Build(DumpFolder dump, string projectDir, string actor, ActorMesh mesh)
    {
        string obj = Path.Combine(ActorLooks.Images(projectDir, actor), mesh.File);
        if (!File.Exists(obj)) throw new ImportException($"{ActorLooks.Folder}/{actor}/{mesh.File} is not there");
        var geometry = ObjMesh.Read(File.ReadAllText(obj));
        if (Locate(dump, actor) is not var (resolved, anchors)) throw new ImportException($"the dump has no model for {actor}");
        string path = resolved.Path;
        // (a skinned mesh goes, unless chosen, in the part that moves with the most bones: its weights are kept to those)
        bool skinned = geometry.Bones is not null;
        var notes = new List<string>();
        if (ChooseFor(anchors, mesh, skinned, notes) is not { } anchor)
            throw new ImportException($"{actor}'s model has no part with vertices on a single bone to copy the mesh's from");
        if (skinned) geometry = Skin(resolved.Model, anchor, mesh.Bone ?? anchor.Bone, geometry, notes);
        if (!skinned && mesh.Part is not null && mesh.Bone is not null && (anchor.Part != mesh.Part || anchor.Bone != mesh.Bone))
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
        if (!skinned) notes.Add($"it moves with {anchor.Bone} only (a glTF rigged to the actor's skeleton bends with it)");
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
            foreach (var (key, value) in Bounds(row, geometry)) fields[key] = value;
            if (fields.Count > 0) rows["ActorInfo"] = fields;
        }
        return new BuiltMesh(path, to, $"romfs/{to}.lspatch", LsPatch.Make(original, written), anchor, geometry,
            components, rows, notes, Companions(dump, path, project, copy));
    }
}
