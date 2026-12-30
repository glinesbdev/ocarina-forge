using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>The author's own mesh on an actor (<see cref="ActorLook.Mesh"/>).</summary>
/// <param name="File">The OBJ's file name in the actor's look folder.</param>
/// <param name="Part">The part of the actor's model the mesh is written into (its material is the mesh's), or null for
/// the one <see cref="ActorMeshes.Choose"/> picks.</param>
/// <param name="Bone">The bone the mesh moves with, or null for the one picked.</param>
/// <param name="Texture">The PNG (in the actor's look folder) that paints the mesh, by its texture coordinates, or null
/// for the part's own textures.</param>
/// <param name="GameCollision">Whether a prop keeps the game's collision as it is, in place of one fitted to the mesh
/// (<see cref="PropCollision"/>). A character's is never changed.</param>
public sealed record ActorMesh(string File, string? Part = null, string? Bone = null, string? Texture = null, bool GameCollision = false);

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
    List<string> Notes, IReadOnlyList<(string From, string To)> Companions, IReadOnlyList<(string Path, byte[] Data)> Textures);

/// <summary>The mod's pictures on a copy of an actor's model (<see cref="ActorMeshes.Repaint"/>): the copy's name, the asset patch
/// that makes it, the game files Longshot copies for it, and the pictures.</summary>
public sealed record RepaintedModel(string Project, string PatchPath, byte[] Patch, IReadOnlyList<(string From, string To)> Aliases,
    IReadOnlyList<(string Path, byte[] Data)> Textures);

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
    /// refused. Another model or pictures it had are no longer used. <paramref name="png"/>, when given (a glTF's
    /// picture), becomes the mesh's picture; else the mesh keeps the one it had.
    /// </summary>
    public static (string Saved, MeshGeometry Geometry) Set(string projectDir, string actor, string obj, string? png = null)
    {
        if (!ActorLooks.ValidName(actor)) throw new InvalidOperationException($"{actor} is not an actor's name.");
        var geometry = ObjMesh.Read(File.ReadAllText(obj));
        string target = Path.Combine(ActorLooks.Images(projectDir, actor), FileName);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        if (!string.Equals(Path.GetFullPath(obj), Path.GetFullPath(target), StringComparison.OrdinalIgnoreCase))
            File.Copy(obj, target, overwrite: true);
        var had = ActorLooks.Read(projectDir, actor).Mesh;
        ActorLooks.Write(projectDir, actor, ActorLook.None with
        {
            Mesh = new ActorMesh(FileName, had?.Part, had?.Bone, had?.Texture, had?.GameCollision ?? false),
        });
        if (png is not null) SetTexture(projectDir, actor, png);
        return (target, geometry);
    }

    /// <summary>
    /// The maps of a material besides its picture, and what each is made when the mesh is painted: flat, as the game's
    /// maps of that use are read (a normal map from red and alpha, the others from red), so the part's own bumps,
    /// shading and gloss, laid out for its own texture coordinates, do not show through on the mesh.
    /// </summary>
    static readonly (string Suffix, byte[]? Flat)[] Maps =
    [
        ("_Alb", null), ("_Nrm", [128, 128, 255, 128]), ("_Rgh", [200, 200, 200, 255]), ("_AO", [255, 255, 255, 255]),
        ("_Thc", [128, 128, 128, 255]), ("_Mtl", [0, 0, 0, 255]), ("_Emm", [0, 0, 0, 255]),
    ];

    /// <summary>
    /// The model with the part's own textures named anew (in place, each name its length: <see cref="BfresStrings"/>),
    /// and the textures of those names (<c>romfs/Tex/&lt;name&gt;.bntx.zs</c>, <see cref="BntxWriter"/>): the picture as
    /// its albedo, its other maps flat. Each texture keeps the channels and colour space the game's of its name has.
    /// What cannot be painted is said in <paramref name="notes"/> and leaves the model as it was.
    /// </summary>
    static byte[] Paint(DumpFolder dump, ImportedModel model, MeshAnchor anchor, string png, string seed, byte[] written,
        List<(string Path, byte[] Data)> textures, List<string> notes)
    {
        var part = model.Parts.FirstOrDefault(item => item.Name == anchor.Part && item.Lod == 0)
            ?? model.Parts.FirstOrDefault(item => item.Name == anchor.Part);
        string? albedo = part?.Binds.Select(bind => bind.Texture).FirstOrDefault(texture => texture.EndsWith("_Alb", StringComparison.Ordinal));
        if (part is null || albedo is null)
        {
            notes.Add($"{anchor.Part} names no _Alb texture, so your picture is left out");
            return written;
        }
        (byte[] Rgba, int Width, int Height) picture;
        try { picture = PngImage.Decode(File.ReadAllBytes(png), BntxWriter.MostSide); }
        catch (Exception e) when (e is ImportException or IOException)
        {
            notes.Add($"your picture is left out: {Path.GetFileName(png)}: {e.Message}");
            return written;
        }
        string stem = albedo[..^"_Alb".Length];
        var renames = new Dictionary<string, string>(StringComparer.Ordinal);
        var made = new List<(string Name, byte[] Flat)>();
        foreach (string texture in part.Binds.Select(bind => bind.Texture).Distinct())
        {
            if (!texture.StartsWith(stem, StringComparison.Ordinal)) continue;
            var map = Maps.FirstOrDefault(item => texture[stem.Length..] == item.Suffix);
            if (map.Suffix is null) continue;
            if (NewName(texture, seed) is not { } name)
            {
                if (map.Flat is null)
                {
                    notes.Add($"{texture} is too short a name to give your picture one of its length, so your picture is left out");
                    return written;
                }
                continue;
            }
            renames[texture] = name;
            made.Add((texture, map.Flat ?? []));
        }
        var (painted, renamed) = BfresStrings.Rename(written, renames);
        if (!renamed.Contains(albedo))
        {
            notes.Add($"{albedo} is not in its model's string table, so your picture is left out");
            return written;
        }
        foreach (var (texture, flat) in made.Where(item => renamed.Contains(item.Name)))
        {
            var (channels, srgb) = GameChannels(dump, texture, flat.Length == 0);
            byte[] bntx = flat.Length == 0
                ? BntxWriter.Write(renames[texture], srgb, channels, picture.Rgba, picture.Width, picture.Height)
                : BntxWriter.Write(renames[texture], srgb, channels, Enumerable.Repeat(flat, 16).SelectMany(pixel => pixel).ToArray(), 4, 4);
            textures.Add(($"romfs/Tex/{renames[texture]}.bntx.zs", ZstdFrames.Compress(bntx)));
        }
        int side = Math.Max(picture.Width, picture.Height);
        notes.Add($"your picture paints it ({picture.Width} by {picture.Height}{(side > BntxWriter.MostStored ? $", halved to at most {BntxWriter.MostStored} a side" : "")}), "
            + $"and {string.Join(", ", made.Where(item => item.Flat.Length > 0 && renamed.Contains(item.Name)).Select(item => item.Name[stem.Length..].TrimStart('_')))} are made flat; "
            + "the textures are uncompressed RGBA, larger than the game's");
        return painted;
    }

    /// <summary>
    /// The mod's pictures on a copy of the actor's own model, as an own mesh is shipped: what Longshot's <c>skin</c>
    /// makes, under names known here, so every pack that has the actor's files can be made to name it
    /// (<see cref="ActorFamily"/>). Throws when it cannot be.
    /// </summary>
    public static RepaintedModel Repaint(DumpFolder dump, string actor, IReadOnlyList<(string Texture, byte[] Png)> pictures, string seed)
    {
        if (ModelLocator.Find(dump, actor, []) is not { } resolved) throw new ImportException($"the dump has no model for {actor}");
        var (project, to) = CopyNames(dump, actor, resolved.Path);
        var renames = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (texture, _) in pictures)
            renames[texture] = NewName(texture, $"{seed}/{actor}")
                ?? throw new ImportException($"{texture} is too short a name to give your picture one of its length");
        byte[] original = dump.Read(resolved.Path);
        var (written, renamed) = BfresStrings.Rename(original, renames);
        if (renames.Keys.FirstOrDefault(name => !renamed.Contains(name)) is { } missing)
            throw new ImportException($"{missing} is not in its model's string table");
        written = BfresStrings.OwnFileName(written, Project(actor)) ?? throw new ImportException("its model's own name cannot be changed");
        var textures = new List<(string Path, byte[] Data)>();
        foreach (var (texture, png) in pictures)
        {
            var picture = PngImage.Decode(png, BntxWriter.MostSide);
            var (channels, srgb) = GameChannels(dump, texture, texture.EndsWith("_Alb", StringComparison.Ordinal));
            textures.Add(($"romfs/Tex/{renames[texture]}.bntx.zs",
                ZstdFrames.Compress(BntxWriter.Write(renames[texture], srgb, channels, picture.Rgba, picture.Width, picture.Height))));
        }
        return new RepaintedModel(Project(actor), $"romfs/{to}.lspatch", LsPatch.Make(original, written),
            [(resolved.Path, to), .. Companions(dump, resolved.Path, project, Project(actor))], textures);
    }

    /// <summary>The model project the actor finds its model by, and the path of the copy: another project, the same file name in it.</summary>
    static (string Project, string To) CopyNames(DumpFolder dump, string actor, string path)
    {
        string name = Path.GetFileName(path);
        int dot = name.IndexOf('.');
        if (dot <= 0) throw new ImportException($"{path} is not named as the game's models are");
        string project = name[..dot];
        if (ActorLooks.ModelInfo(dump, actor)?.GetValueOrDefault("ModelProjectName") is not string named || named != project)
            throw new ImportException($"{actor}'s ModelInfo does not name {project}, the model Forge found for it");
        return (project, $"{Path.GetDirectoryName(path)!.Replace('\\', '/')}/{Project(actor)}{name[dot..]}");
    }

    /// <summary>A name for a texture of the same length as the game's (so it changes in place), the mod's own; null when too short.</summary>
    public static string? NewName(string texture, string seed)
    {
        const string prefix = "Forge_";
        if (texture.Length < prefix.Length + 8) return null;
        string hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(seed + "\n" + texture)));
        while (prefix.Length + hash.Length < texture.Length) hash += hash;
        return (prefix + hash)[..texture.Length];
    }

    /// <summary>The channels a game texture is read from and whether its colour is sRGB, from the game's file of its name.</summary>
    static (byte[] Channels, bool Srgb) GameChannels(DumpFolder dump, string texture, bool picture)
    {
        try
        {
            byte[] file = dump.Read($"Tex/{texture}.bntx.zs");
            int brti = (int)BitConverter.ToUInt64(file, (int)BitConverter.ToUInt64(file, 0x28));
            byte[] channels = file.AsSpan(brti + 0x58, 4).ToArray();
            if (channels.All(c => c <= 5)) return (channels, (BitConverter.ToUInt32(file, brti + 0x1C) & 0xFF) == 0x06);
        }
        catch (Exception e) when (e is ImportException or IOException or ArgumentException or IndexOutOfRangeException) { }
        return (BntxWriter.AsItIs, picture);
    }

    /// <summary>The file name the mesh's picture is kept under in the actor's look folder.</summary>
    public const string TextureName = "mesh.png";

    /// <summary>
    /// Paints the actor's mesh with the PNG (read first: a file that is not one Forge reads is refused), copied into its
    /// look folder; null gives it back its part's own textures. Returns the picture's size.
    /// </summary>
    public static (int Width, int Height) SetTexture(string projectDir, string actor, string? png)
    {
        var look = ActorLooks.Read(projectDir, actor);
        if (look.Mesh is not { } mesh) throw new InvalidOperationException($"{actor} wears no mesh of yours to paint.");
        if (png is null)
        {
            ActorLooks.Write(projectDir, actor, look with { Mesh = mesh with { Texture = null } });
            return (0, 0);
        }
        var (_, width, height) = PngImage.Decode(File.ReadAllBytes(png), BntxWriter.MostSide);
        if (GameIcons.Is(png)) throw new InvalidOperationException($"{Path.GetFileName(png)}: {GameIcons.NotYours}.");
        string target = Path.Combine(ActorLooks.Images(projectDir, actor), TextureName);
        if (!string.Equals(Path.GetFullPath(png), Path.GetFullPath(target), StringComparison.OrdinalIgnoreCase))
            File.Copy(png, target, overwrite: true);
        ActorLooks.Write(projectDir, actor, look with { Mesh = mesh with { Texture = TextureName } });
        return (width, height);
    }

    /// <summary>Whether the actor's mesh file has bone weights (a <c>vw</c> line): it bends with the actor's animations.</summary>
    public static bool Skinned(string projectDir, string actor, ActorMesh mesh)
    {
        string obj = Path.Combine(ActorLooks.Images(projectDir, actor), mesh.File);
        return File.Exists(obj) && File.ReadLines(obj).Any(line => line.StartsWith("vw", StringComparison.Ordinal));
    }

    /// <summary>Whether a prop with the author's mesh keeps the game's collision, or has it fitted to the mesh.</summary>
    public static void SetCollision(string projectDir, string actor, bool game)
    {
        var look = ActorLooks.Read(projectDir, actor);
        if (look.Mesh is not { } mesh) return;
        ActorLooks.Write(projectDir, actor, look with { Mesh = mesh with { GameCollision = game } });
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

    /// <summary>
    /// A rigid mesh's vertices as the part stores them. A part of two or more bones a vertex keeps its vertices in the
    /// model's space; one drawn whole with a bone, or with one bone a vertex, keeps them in that bone's.
    /// </summary>
    static IReadOnlyList<WriteVertex> Placed(ImportedModel model, MeshAnchor anchor, IReadOnlyList<WriteVertex> vertices)
    {
        if (anchor.Influences >= 2) return vertices;
        int bone = model.Skeleton.FindIndex(item => item.Name == anchor.Bone);
        // (a vertex of one bone with no matrix of its own is drawn where it is stored)
        if (bone < 0 || (anchor.Influences == 1 && model.Skeleton[bone].Rigid < 0)) return vertices;
        var world = SkinBinder.RestWorlds(model)[bone];
        if (AtRoot(world)) return vertices;
        var into = BindPose.Invert(world);
        var (atX, atY, atZ) = BindPose.Apply(into, 0, 0, 0);
        return vertices.Select(vertex =>
        {
            var (x, y, z) = BindPose.Apply(into, vertex.Position.X, vertex.Position.Y, vertex.Position.Z);
            var (tx, ty, tz) = BindPose.Apply(into, vertex.Tangent.X, vertex.Tangent.Y, vertex.Tangent.Z);
            (tx, ty, tz) = (tx - atX, ty - atY, tz - atZ);
            double length = Math.Sqrt(tx * tx + ty * ty + tz * tz);
            return vertex with
            {
                Position = new Vec3(x, y, z), Normal = BindPose.TransformNormal(into, vertex.Normal) ?? vertex.Normal,
                Tangent = length < 1e-9 ? vertex.Tangent : new Vec3(tx / length, ty / length, tz / length),
            };
        }).ToList();
    }

    /// <summary>Whether a bone at rest is where the model is: not moved, turned or scaled.</summary>
    static bool AtRoot(double[] world)
    {
        for (int i = 0; i < 12; i++)
            if (Math.Abs(world[i] - (i % 5 == 0 ? 1 : 0)) > 1e-5) return false;
        return true;
    }

    /// <summary>A prop's collision fitted to the mesh, from the box its game model fills.</summary>
    static Dictionary<string, object> Collision(DumpFolder dump, ImportedModel model, string actor, MeshGeometry geometry, List<string> notes)
    {
        string path = $"Pack/Actor/{actor}.pack.zs";
        var points = model.Parts.Where(part => part.Lod == 0).SelectMany(part => part.Positions).ToList();
        if (points.Count == 0 || !dump.Exists(path)) return [];
        var worlds = SkinBinder.RestWorlds(model);
        bool Turned(string bone) => model.Skeleton.FindIndex(item => item.Name == bone) is var at and >= 0 && !AtRoot(worlds[at]);
        var fit = PropCollision.Fit.Between(
            new Vec3(points.Min(p => p.X), points.Min(p => p.Y), points.Min(p => p.Z)),
            new Vec3(points.Max(p => p.X), points.Max(p => p.Y), points.Max(p => p.Z)), geometry.Min, geometry.Max);
        var paths = PropCollision.Paths(new SarcArchive(dump.Read(path)), actor, fit, Turned, notes);
        if (paths.Count > 0 && PropCollision.Baked(dump).Contains(actor))
            notes.Add("the game's maps hold baked collision for it too, which stays the game's size: Link may still touch the old shape");
        return paths;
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
        if (anchors.Count == 0 && BfresGeometryWriter.Shapes(dump.Read(path)).Count == 0)
            throw new ImportException($"{actor}'s model keeps its geometry only in packed meshlets, which Forge cannot write a mesh into");
        if (ChooseFor(anchors, mesh, skinned, notes) is not { } anchor)
            throw new ImportException($"{actor}'s model has no part with vertices on a single bone to copy the mesh's from");
        // (a skinned mesh's vertices with no bone of the skeleton move with the bone chosen in its part, else the part's
        // first, nearest the root: the part's first bone with vertices on it alone was a wrist on Fado's body, 2026-12-22)
        string home = mesh.Part == anchor.Part && mesh.Bone is not null ? mesh.Bone : "";
        if (skinned) geometry = Skin(resolved.Model, anchor, home, geometry, notes);
        if (!skinned && mesh.Part is not null && mesh.Bone is not null && (anchor.Part != mesh.Part || anchor.Bone != mesh.Bone))
            notes.Add($"its model has no {mesh.Part} on {mesh.Bone} any more, so the mesh goes in {anchor.Part} on {anchor.Bone}");

        // (the names the actor finds its model by, and the copy's: another model name, the same file name in it)
        string copy = Project(actor);
        var (project, to) = CopyNames(dump, actor, path);

        byte[] original = dump.Read(path);
        var shape = BfresGeometryWriter.Shapes(original)[anchor.Shape];
        byte[] written = BfresGeometryWriter.Write(original, shape, skinned ? geometry.Vertices : Placed(resolved.Model, anchor, geometry.Vertices),
            geometry.Indices, anchor.Vertex);
        bool prop = !CharacterIndex.IsCharacter(actor);
        if (!skinned)
            notes.Add($"it moves with {anchor.Bone} only" + (prop ? "" : " (a glTF rigged to the actor's skeleton bends with it)"));
        // (the other parts drawn empty: their vertices are left as they are, for a part sharing them or the game's cloth)
        var shapes = BfresGeometryWriter.Shapes(written);
        for (int s = 0; s < shapes.Count; s++)
            if (s != anchor.Shape) written = BfresGeometryWriter.Empty(written, shapes[s]);
        if (shapes.Count > 1) notes.Add($"its model's other {shapes.Count - 1} parts are not drawn");
        var textures = new List<(string Path, byte[] Data)>();
        if (mesh.Texture is not null)
            written = Paint(dump, resolved.Model, anchor, Path.Combine(ActorLooks.Images(projectDir, actor), mesh.Texture),
                $"{Path.GetFileName(Path.GetFullPath(projectDir).TrimEnd('\\', '/'))}/{actor}", written, textures, notes);

        // (the name the copy keeps in itself too: with the game's, it is taken for the game's model where that is loaded)
        if (BfresStrings.OwnFileName(written, copy) is { } own) written = own;
        else notes.Add("its model's own name could not be changed, so where the game's model is loaded too the game's may be drawn");

        var components = new Dictionary<string, IReadOnlyDictionary<string, object>>(StringComparer.Ordinal)
        {
            ["ModelInfo"] = new Dictionary<string, object>(StringComparer.Ordinal) { ["ModelProjectName"] = copy },
        };
        if (prop && mesh.GameCollision) notes.Add("its collision stays the game's, as you chose");
        else if (prop && Collision(dump, resolved.Model, actor, geometry, notes) is { Count: > 0 } physics) components["Physics"] = physics;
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
            components, rows, notes, Companions(dump, path, project, copy), textures);
    }
}
