using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>
/// The look a project gives one of the game's actors (the Character tab's Look section): another game model
/// (<see cref="Model"/>, Longshot's <c>modelOf</c>), the mod's PNGs in place of textures of its own model
/// (<see cref="Skin"/>, Longshot's <c>skin</c>), or the author's own mesh in place of its model (<see cref="Mesh"/>). One of
/// the three: setting one clears the others.
/// </summary>
/// <param name="Skin">Texture name to the PNG's file name in the actor's image folder.</param>
/// <param name="FromGame">Texture name to the SHA-256 of the PNG as it was saved from the game's texture: a picture that
/// began as the game's. Unchanged, it is the game's own and is left out; changed, it is still not to share.</param>
/// <param name="Mesh">The author's own mesh in place of the actor's model (<see cref="ActorMeshes"/>), or null.</param>
public sealed record ActorLook(string? Model, IReadOnlyDictionary<string, string> Skin, IReadOnlyDictionary<string, string> FromGame,
    ActorMesh? Mesh = null)
{
    public static readonly ActorLook None = new(null, new Dictionary<string, string>(), new Dictionary<string, string>());

    public bool IsEmpty => Model is null && Skin.Count == 0 && Mesh is null;
}

/// <summary>Whether a game model can be given to an actor (<see cref="ActorLooks.Fit"/>).</summary>
/// <param name="Found">The dump has a model of that name.</param>
/// <param name="Moved">Bones the actor's animations move that the model's skeleton lacks.</param>
/// <param name="Named">Bones the actor's components name that the model's skeleton lacks.</param>
public sealed record ModelFit(string Model, bool Found, IReadOnlyList<string> Moved, IReadOnlyList<string> Named)
{
    public bool Fits => Found && Moved.Count == 0 && Named.Count == 0;

    /// <summary>Why it does not fit an actor of the game's, and what comes of it, or empty.</summary>
    public string Why(string actor) => Lacks(actor)
        + (Found && !Fits ? $" Longshot leaves such a model out, and {actor}'s other changes (your clips) with it." : "");

    /// <summary>Why it does not fit, as a sentence, or empty.</summary>
    public string Lacks(string actor)
    {
        if (!Found) return $"The dump has no model for {Model}: give an actor's name (Enemy_Octorok) or a model's (Octorok).";
        if (Fits) return "";
        var parts = new List<string>();
        if (Moved.Count > 0) parts.Add($"{Moved.Count} that {actor}'s animations move ({List(Moved)})");
        if (Named.Count > 0) parts.Add($"{Named.Count} that its components name ({List(Named)})");
        return $"{Model}'s skeleton lacks bones {actor} uses: {string.Join(", and ", parts)}.";
    }

    static string List(IReadOnlyList<string> bones) => string.Join(", ", bones.Take(5)) + (bones.Count > 5 ? ", ..." : "");
}

/// <summary>
/// The project's looks, <c>res://looks/&lt;actor&gt;.json</c> (names and the user's choices, nothing of the game's) with
/// the actor's PNGs in <c>res://looks/&lt;actor&gt;/</c>. An export gives each actor its look with <c>changeActor</c>
/// (<see cref="ActorChanges"/>) and copies the PNGs into the mod's <c>skins/&lt;actor&gt;/</c>.
/// </summary>
public static class ActorLooks
{
    /// <summary>The project folder of the looks, below <c>res://</c>.</summary>
    public const string Folder = "looks";

    /// <summary>The mod's folder of the pictures.</summary>
    public const string ModFolder = "skins";

    /// <summary>Longshot's limits on a skin: textures an actor, and pixels a side.</summary>
    public const int MostTextures = 32, MostSide = 4096;

    static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    public static bool ValidName(string actor) => Regex.IsMatch(actor, @"\A[A-Za-z0-9_\-]{1,120}\z");

    public static string File(string projectDir, string actor) => Path.Combine(projectDir, Folder, actor + ".json");

    public static string Images(string projectDir, string actor) => Path.Combine(projectDir, Folder, actor);

    /// <summary>Where the picture of a texture goes in the mod.</summary>
    public static string ModFile(string actor, string texture) => $"{ModFolder}/{actor}/{ProjectPaths.Safe(texture)}.png";

    /// <summary>The actors the project gives a look, by their names.</summary>
    public static List<string> Actors(string projectDir)
    {
        string folder = Path.Combine(projectDir, Folder);
        if (!Directory.Exists(folder)) return [];
        return Directory.EnumerateFiles(folder, "*.json").Select(Path.GetFileNameWithoutExtension)
            .OfType<string>().Where(name => ValidName(name) && name != LinkLooks.Name).Order(StringComparer.Ordinal).ToList();
    }

    /// <summary>The look of an actor, <see cref="ActorLook.None"/> when it has none. A file that cannot be read throws.</summary>
    public static ActorLook Read(string projectDir, string actor)
    {
        string file = File(projectDir, actor);
        if (!System.IO.File.Exists(file)) return ActorLook.None;
        JsonNode? root;
        try { root = JsonNode.Parse(System.IO.File.ReadAllText(file)); }
        catch (JsonException e) { throw new InvalidDataException($"{Folder}/{actor}.json could not be read: {e.Message}"); }
        return Parse(root);
    }

    /// <summary>A look as its file says it, which an actor of the author's own keeps in its own file (<see cref="OwnActorEdits"/>).</summary>
    internal static ActorLook Parse(JsonNode? root)
    {
        static Dictionary<string, string> Map(JsonNode? node) =>
            node is JsonObject map
                ? map.Where(pair => pair.Value is JsonValue value && value.TryGetValue<string>(out _))
                    .ToDictionary(pair => pair.Key, pair => pair.Value!.GetValue<string>(), StringComparer.Ordinal)
                : new Dictionary<string, string>(StringComparer.Ordinal);
        string? model = root?["model"] is JsonValue m && m.TryGetValue<string>(out var name) && name.Length > 0 ? name : null;
        static string? Text(JsonNode? node) => node is JsonValue value && value.TryGetValue<string>(out var text) && text.Length > 0 ? text : null;
        var mesh = root?["mesh"] is JsonObject meshNode && Text(meshNode["file"]) is { } meshFile
            ? new ActorMesh(meshFile, Text(meshNode["part"]), Text(meshNode["bone"]), Text(meshNode["texture"]),
                Text(meshNode["collision"]) == "game") : null;
        return new ActorLook(model, Map(root?["skin"]), Map(root?["fromGame"]), model is null ? mesh : null);
    }

    public static void Write(string projectDir, string actor, ActorLook look)
    {
        if (!ValidName(actor)) throw new InvalidOperationException($"{actor} is not an actor's name.");
        string file = File(projectDir, actor);
        if (look.IsEmpty)
        {
            if (System.IO.File.Exists(file)) System.IO.File.Delete(file);
            return;
        }
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        System.IO.File.WriteAllText(file, Json(look).ToJsonString(Indented) + "\n");
    }

    internal static JsonObject Json(ActorLook look)
    {
        var root = new JsonObject();
        if (look.Model is not null) root["model"] = look.Model;
        else if (look.Mesh is { } mesh)
        {
            var node = new JsonObject { ["file"] = mesh.File };
            if (mesh.Part is not null) node["part"] = mesh.Part;
            if (mesh.Bone is not null) node["bone"] = mesh.Bone;
            if (mesh.Texture is not null) node["texture"] = mesh.Texture;
            if (mesh.GameCollision) node["collision"] = "game";
            root["mesh"] = node;
        }
        else
        {
            root["skin"] = Object(look.Skin);
            var fromGame = look.FromGame.Where(pair => look.Skin.ContainsKey(pair.Key)).ToDictionary();
            if (fromGame.Count > 0) root["fromGame"] = Object(fromGame);
        }
        return root;
    }

    static JsonObject Object(IEnumerable<KeyValuePair<string, string>> pairs)
    {
        var map = new JsonObject();
        foreach (var (key, value) in pairs.OrderBy(pair => pair.Key, StringComparer.Ordinal)) map[key] = value;
        return map;
    }

    /// <summary>Gives the actor another game model in place of its own; the pictures it had are no longer used.</summary>
    public static void SetModel(string projectDir, string actor, string? model) =>
        Write(projectDir, actor, model is null || model.Trim().Length == 0 ? ActorLook.None
            : ActorLook.None with { Model = model.Trim() });

    /// <summary>
    /// Puts a PNG in place of a texture of the actor's own model: copied into the actor's image folder. With
    /// <paramref name="fromGame"/>, the PNG was just saved from the game's texture and is marked so.
    /// </summary>
    public static string SetSkin(string projectDir, string actor, string texture, string png, bool fromGame = false)
    {
        var look = Painted(Read(projectDir, actor), Images(projectDir, actor), texture, png, fromGame, out string target);
        Write(projectDir, actor, look);
        return target;
    }

    /// <summary>A look with one more picture, copied into the folder of its pictures.</summary>
    internal static ActorLook Painted(ActorLook look, string folder, string texture, string png, bool fromGame, out string target)
    {
        var skin = new Dictionary<string, string>(look.Model is null ? look.Skin : new Dictionary<string, string>(), StringComparer.Ordinal);
        if (!skin.ContainsKey(texture) && skin.Count >= MostTextures)
            throw new InvalidOperationException($"Longshot takes at most {MostTextures} pictures an actor.");
        if (PngProblem(png) is { } problem) throw new InvalidOperationException($"{Path.GetFileName(png)}: {problem}.");
        string name = ProjectPaths.Safe(texture) + ".png";
        target = Path.Combine(folder, name);
        Directory.CreateDirectory(folder);
        if (!string.Equals(Path.GetFullPath(png), Path.GetFullPath(target), StringComparison.OrdinalIgnoreCase))
            System.IO.File.Copy(png, target, overwrite: true);
        skin[texture] = name;
        var marks = new Dictionary<string, string>(look.FromGame, StringComparer.Ordinal);
        if (fromGame) marks[texture] = Hash(target);
        else marks.Remove(texture);
        return new ActorLook(null, skin, marks);
    }

    /// <summary>Gives a texture back to the game's own picture. The PNG stays in the folder.</summary>
    public static void RemoveSkin(string projectDir, string actor, string texture)
    {
        var look = Read(projectDir, actor);
        if (look.Model is not null) return;
        var skin = look.Skin.Where(pair => pair.Key != texture).ToDictionary(StringComparer.Ordinal);
        Write(projectDir, actor, look with { Skin = skin });
    }

    /// <summary>What a texture holds, by the ending of its name.</summary>
    static readonly Dictionary<string, string> Kinds = new(StringComparer.Ordinal)
    {
        ["Alb"] = "colour", ["Nrm"] = "bumps", ["Rgh"] = "roughness", ["AO"] = "shading", ["Emm"] = "glow",
        ["Thc"] = "skin thickness", ["Mtl"] = "metal",
    };

    /// <summary>
    /// What a texture holds, in a word or two (<c>Mt_Body_Alb</c> is a colour), or null for an ending Forge has no word for.
    /// A number after it is one of a set (<c>Mt_Face_Alb.3</c>).
    /// </summary>
    public static string? Kind(string texture)
    {
        int dot = texture.LastIndexOf('.');
        string name = dot > 0 && dot + 1 < texture.Length && texture.AsSpan(dot + 1).IndexOfAnyExceptInRange('0', '9') < 0 ? texture[..dot] : texture;
        return Kinds.GetValueOrDefault(name[(name.LastIndexOf('_') + 1)..]);
    }

    /// <summary>
    /// The texture names a model's materials give, which a skin names (Longshot's <c>skin</c> keys): the colours first, as a
    /// picture on any other shows little or nothing of itself.
    /// </summary>
    public static List<string> Textures(ImportedModel model) =>
        model.Parts.SelectMany(part => part.Binds.Select(bind => bind.Texture).Append(part.Texture).Append(part.OverlayTexture))
            .Where(name => name.Length > 0 && !GroundPictures.Is(name)).Distinct(StringComparer.Ordinal)
            .OrderBy(name => Kind(name) != "colour").ThenBy(name => name, StringComparer.Ordinal).ToList();

    /// <summary>
    /// What is wrong with a PNG for Longshot's skin, or null: it reads PNGs of any colour type and depth, not interlaced,
    /// at most <see cref="MostSide"/> pixels a side.
    /// </summary>
    public static string? PngProblem(string png)
    {
        if (!System.IO.File.Exists(png)) return "the file is not there";
        Span<byte> head = stackalloc byte[29];
        using (var stream = System.IO.File.OpenRead(png))
            if (stream.ReadAtLeast(head, head.Length, throwOnEndOfStream: false) < head.Length) return "not a PNG image";
        if (!head[..8].SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }) || !head[12..16].SequenceEqual("IHDR"u8))
            return "not a PNG image (Longshot reads PNG only)";
        uint width = BinaryPrimitives.ReadUInt32BigEndian(head[16..]), height = BinaryPrimitives.ReadUInt32BigEndian(head[20..]);
        if (width == 0 || height == 0 || width > MostSide || height > MostSide)
            return $"it is {width}x{height}, and Longshot takes at most {MostSide} pixels a side";
        if (head[28] != 0) return "it is interlaced, which Longshot does not read: save it again without interlacing";
        return GameIcons.Is(png) ? GameIcons.NotYours : null;
    }

    static string Capital(string text) => text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text[1..];

    static string Hash(string file) => Convert.ToHexString(SHA256.HashData(System.IO.File.ReadAllBytes(file)));

    /// <summary>
    /// The bones <paramref name="actor"/> uses that Longshot checks a model's skeleton for, from the dump: the bones its
    /// animations move (each clip's tracks) and the bones its components name (any value under a key with <c>Bone</c> in
    /// it, through each component file's <c>$parent</c> chain), each only when the actor's own model has it (Longshot
    /// does not count a bone the game already does without). Null when the actor's own model is not known, as Longshot
    /// then lets any model through. Kept for the session, as reading every animation of an actor takes a second or two.
    /// </summary>
    public static (IReadOnlySet<string> Moved, IReadOnlySet<string> Named)? UsedBones(DumpFolder dump, string actor, CancellationToken cancel = default)
    {
        lock (Used)
            if (Used.TryGetValue((dump.Root, actor), out var known)) return known;
        var found = FindUsedBones(dump, actor, cancel);
        lock (Used) Used[(dump.Root, actor)] = found;
        return found;
    }

    static readonly Dictionary<(string Dump, string Actor), (IReadOnlySet<string> Moved, IReadOnlySet<string> Named)?> Used = [];

    static (IReadOnlySet<string> Moved, IReadOnlySet<string> Named)? FindUsedBones(DumpFolder dump, string actor, CancellationToken cancel)
    {
        var notes = new List<string>();
        var own = ModelLocator.Find(dump, actor, notes);
        if (own is null || own.Model.Skeleton.Count == 0) return null;
        new AnimationLocator(dump).Attach(actor, own, notes, cancel);
        var has = own.Model.Skeleton.Select(bone => bone.Name).ToHashSet(StringComparer.Ordinal);
        var moved = own.Model.Clips.SelectMany(clip => clip.Bones).Select(track => track.Bone)
            .Where(has.Contains).ToHashSet(StringComparer.Ordinal);
        var named = new HashSet<string>(StringComparer.Ordinal);
        string pack = $"Pack/Actor/{actor}.pack.zs";
        if (!dump.Exists(pack)) pack = pack[..^3];
        if (CharacterEdits.ValidName(actor) && dump.Exists(pack))
        {
            try
            {
                var files = new SarcArchive(dump.Read(pack));
                var seen = new HashSet<string>(StringComparer.Ordinal);
                foreach (string reference in ActorBehaviour.Components(files, actor).Values)
                    Bones(files, dump, reference, seen, named, 0);
            }
            catch (ImportException) { }
        }
        named.IntersectWith(has);
        return (moved, named);
    }

    /// <summary>
    /// The bones a component file names, and those of the parameter files it refers to (a physics component's helper
    /// bones are in <c>Phive/HelperBoneParam/...</c>: Malon's <c>Ph_Skirt</c>, which Longshot named in a game run).
    /// </summary>
    static void Bones(SarcArchive files, DumpFolder dump, string reference, HashSet<string> seen, HashSet<string> found, int depth)
    {
        if (depth > 4 || !seen.Add(ActorBehaviour.Member(reference))) return;
        Dictionary<string, object?>? parameters;
        try { parameters = ActorFacter.Load(files, dump, reference); }
        catch (Exception e) when (e is ImportException or IOException or InvalidDataException) { return; }
        Walk(parameters, false);

        void Walk(object? node, bool under)
        {
            switch (node)
            {
                case Dictionary<string, object?> map:
                    foreach (var (key, value) in map)
                        if (key != "$parent") Walk(value, under || key.Contains("Bone", StringComparison.Ordinal));
                    break;
                case List<object?> list:
                    foreach (var value in list) Walk(value, under);
                    break;
                case string { Length: > 0 } text when text.EndsWith("gyml", StringComparison.Ordinal):
                    Bones(files, dump, text, seen, found, depth + 1);
                    break;
                case string { Length: > 0 } text when under:
                    found.Add(text);
                    break;
            }
        }
    }

    /// <summary>
    /// Whether <paramref name="model"/> can be given to <paramref name="actor"/>: Longshot leaves the actor's change out
    /// (its look and its clips with it) when the model's skeleton lacks a bone the actor uses (<see cref="UsedBones"/>).
    /// </summary>
    /// <param name="used">The actor's <see cref="UsedBones"/>, when already read (a search over many models).</param>
    public static ModelFit Fit(DumpFolder dump, string actor, string model,
        (IReadOnlySet<string> Moved, IReadOnlySet<string> Named)? used = null)
    {
        if (SkeletonOf(dump, model) is not { } has) return new ModelFit(model, false, [], []);
        used ??= UsedBones(dump, actor);
        if (used is not { } bones) return new ModelFit(model, true, [], []);
        return new ModelFit(model, true,
            [.. bones.Moved.Where(bone => !has.Contains(bone)).Order(StringComparer.Ordinal)],
            // (a bone both move and name is said once, with the animations, as Longshot's log says it)
            [.. bones.Named.Where(bone => !has.Contains(bone) && !bones.Moved.Contains(bone)).Order(StringComparer.Ordinal)]);
    }

    /// <summary>
    /// The colour variation of <paramref name="source"/>'s model, for <paramref name="actor"/> given that model. A model
    /// is drawn with a material animation at a frame (its <c>ModelVariationAnims</c>: Npc_Kokiri_007_Child and _008 share
    /// one model, at frames 1 and 0), kept in three places: the ModelInfo component, the ActorInfo row
    /// (<c>ModelVariationFmabName</c>, <c>ModelVariationFmabFrame</c>) and the GameActorInfo row. Which one the game reads has
    /// not been seen, so each that differs is set; only at paths the actor already has, as Longshot sets a row's fields
    /// where the row has them (and a change it refuses takes the actor's whole change with it).
    /// </summary>
    /// <param name="copy">For an actor of the mod's own, a copy of <paramref name="actor"/>: Longshot adds to a copy's row what it lacks.</param>
    /// <returns>The components' and rows' paths and values, and what could not be carried.</returns>
    public static (Dictionary<string, IReadOnlyDictionary<string, object>> Components,
        Dictionary<string, IReadOnlyDictionary<string, object>> Rows, List<string> Notes) Variation(DumpFolder dump, string actor,
        string source, bool copy = false)
    {
        var components = new Dictionary<string, IReadOnlyDictionary<string, object>>(StringComparer.Ordinal);
        var rows = new Dictionary<string, IReadOnlyDictionary<string, object>>(StringComparer.Ordinal);
        var notes = new List<string>();
        if (ModelInfo(dump, source) is not { } from)
        {
            // (a model's name, not an actor's: its first frame, as the game draws a model without a variation)
            return (components, rows, notes);
        }
        var own = ModelInfo(dump, actor) ?? [];
        var paths = new Dictionary<string, object>(StringComparer.Ordinal);
        Anims(Variations(own), Variations(from), paths);
        if (paths.Count > 0) components["ModelInfo"] = paths;
        int ownCount = Variations(own).Count, fromCount = Variations(from).Count;
        if (fromCount > ownCount)
            notes.Add(ownCount == 0
                ? $"{actor} names no colour variation, so {source}'s colours do not come with its model: it is drawn in the "
                    + "model's first colours, which may not be the ones you saw on it"
                : $"{source}'s model has {fromCount} colour variations and {actor} names {ownCount}: only the first "
                    + $"{ownCount} are carried");
        else if (fromCount < ownCount)
            notes.Add($"{actor} keeps {ownCount - fromCount} colour variations of its own model, which {source}'s does not name: "
                + "look at it in the game");

        if (Row(dump, "GameActorInfo", actor) is { } gameOwn && Row(dump, "GameActorInfo", source) is { } gameFrom)
        {
            var row = new Dictionary<string, object>(StringComparer.Ordinal);
            Anims(Variations(gameOwn), Variations(gameFrom), row);
            if (row.Count > 0) rows["GameActorInfo"] = row;
        }
        if (Row(dump, "ActorInfo", actor) is { } infoOwn && Row(dump, "ActorInfo", source) is { } infoFrom)
        {
            var row = new Dictionary<string, object>(StringComparer.Ordinal);
            foreach (string key in new[] { "ModelVariationFmabName", "ModelVariationFmabFrame" })
            {
                object? want = Plain(infoFrom.GetValueOrDefault(key)), have = Plain(infoOwn.GetValueOrDefault(key));
                if (Equals(want, have) || want is null) continue;
                if (have is null && copy)
                {
                    // (a number the row did not have is a decimal one to Longshot only where it looks like one)
                    if (want is not 0d) row[key] = want is double frame ? frame - 0.00000001 : want;
                }
                else if (have is null)
                    notes.Add($"{actor}'s row of RSDB/ActorInfo has no {key} for {source}'s {want}, and Longshot sets only the "
                        + "fields a row has: if the game reads the colour from there, it stays as it was");
                else row[key] = want;
            }
            if (row.Count > 0) rows["ActorInfo"] = row;
        }
        return (components, rows, notes);
    }

    static List<Dictionary<string, object?>> Variations(Dictionary<string, object?> holder) =>
        (holder.GetValueOrDefault("ModelVariationAnims") as List<object?> ?? []).OfType<Dictionary<string, object?>>().ToList();

    /// <summary>The paths of <c>ModelVariationAnims</c> where <paramref name="from"/> differs, at the indices both have.</summary>
    static void Anims(List<Dictionary<string, object?>> own, List<Dictionary<string, object?>> from, Dictionary<string, object> paths)
    {
        for (int i = 0; i < Math.Min(own.Count, from.Count); i++)
            foreach (string key in new[] { "Fmab", "Frame" })
            {
                object? want = Plain(from[i].GetValueOrDefault(key)), have = Plain(own[i].GetValueOrDefault(key));
                if (want is not null && have is not null && !Equals(want, have)) paths[$"ModelVariationAnims/{i}/{key}"] = want;
            }
    }

    /// <summary>A BYML value as a JSON one: a text, or a number (a float as a double, so 1 and 1.0 compare equal).</summary>
    static object? Plain(object? value) => value switch
    {
        string text => text,
        float f => (double)f,
        double d => d,
        int i => (double)i,
        long l => (double)l,
        uint u => (double)u,
        BymlU32 u => (double)u.Value,
        _ => null,
    };

    /// <summary>The actor's ModelInfo component, through its <c>$parent</c> chain, or null.</summary>
    internal static Dictionary<string, object?>? ModelInfo(DumpFolder dump, string actor)
    {
        if (!ValidName(actor)) return null;
        string pack = $"Pack/Actor/{actor}.pack.zs";
        if (!dump.Exists(pack)) pack = pack[..^3];
        if (!dump.Exists(pack)) return null;
        try
        {
            var files = new SarcArchive(dump.Read(pack));
            return ActorBehaviour.Components(files, actor).TryGetValue("ModelInfoRef", out var reference)
                ? ActorFacter.Load(files, dump, reference) : null;
        }
        catch (ImportException) { return null; }
    }

    static readonly Dictionary<(string Dump, string Table), Dictionary<string, Dictionary<string, object?>>> Tables = [];

    /// <summary>The actor's row of an RSDB table (<c>ActorInfo</c>, <c>GameActorInfo</c>), or null; tables kept for the session.</summary>
    internal static Dictionary<string, object?>? Row(DumpFolder dump, string table, string actor) => Rows(dump, table).GetValueOrDefault(actor);

    /// <summary>All the rows of one, by their actors.</summary>
    internal static IReadOnlyDictionary<string, Dictionary<string, object?>> Rows(DumpFolder dump, string table)
    {
        Dictionary<string, Dictionary<string, object?>>? rows;
        lock (Tables) Tables.TryGetValue((dump.Root, table), out rows);
        if (rows is null)
        {
            rows = new Dictionary<string, Dictionary<string, object?>>(StringComparer.Ordinal);
            string? file = dump.Files("RSDB", table + ".*").Order(StringComparer.Ordinal).FirstOrDefault();
            if (file is not null && DataEdits.Find(dump, file) is { } found && Byml.Load(found.Data) is List<object?> list)
                foreach (var row in list.OfType<Dictionary<string, object?>>())
                    if (row.GetValueOrDefault("__RowId") is string id) rows[id] = row;
            lock (Tables) Tables[(dump.Root, table)] = rows;
        }
        return rows;
    }

    static readonly Dictionary<(string Dump, string Model), (string Path, HashSet<string> Bones, List<string> Textures)?> Skeletons = [];

    /// <summary>A game model's file, the bone names of its skeleton and its textures' names, null when the dump has none; kept for the session.</summary>
    static (string Path, HashSet<string> Bones, List<string> Textures)? Resolved(DumpFolder dump, string model)
    {
        lock (Skeletons)
            if (Skeletons.TryGetValue((dump.Root, model), out var known)) return known;
        var found = ModelLocator.Find(dump, model, []) is { } resolved
            ? (resolved.Path, resolved.Model.Skeleton.Select(bone => bone.Name).ToHashSet(StringComparer.Ordinal), Textures(resolved.Model))
            : ((string, HashSet<string>, List<string>)?)null;
        lock (Skeletons) Skeletons[(dump.Root, model)] = found;
        return found;
    }

    /// <summary>The names a ModelInfo gives a game model, by an actor's or model's name as <c>modelOf</c> takes it; null when the dump has none.</summary>
    internal static (string Project, string Fmdb)? ModelNames(DumpFolder dump, string model)
    {
        if (ModelInfo(dump, model) is { } info && info.GetValueOrDefault("ModelProjectName") is string named
            && info.GetValueOrDefault("FmdbName") is string fmdb) return (named, fmdb);
        const string end = ".bfres";
        string name = Path.GetFileName(Resolved(dump, model)?.Path ?? "");
        int dot = name.IndexOf('.'), stop = name.LastIndexOf(end, StringComparison.Ordinal);
        return dot > 0 && stop > dot ? (name[..dot], name[(dot + 1)..stop]) : null;
    }

    /// <summary>The bones of a game model, by an actor's or a model's name; null when the dump has none.</summary>
    internal static IReadOnlySet<string>? BonesOf(DumpFolder dump, string model) => SkeletonOf(dump, model);

    /// <summary>The textures of a game model a skin can name (<see cref="Textures"/>), by an actor's or a model's name.</summary>
    public static IReadOnlyList<string> TexturesOf(DumpFolder dump, string model) => Resolved(dump, model)?.Textures ?? [];

    static HashSet<string>? SkeletonOf(DumpFolder dump, string model) => Resolved(dump, model)?.Bones;

    /// <summary>
    /// Whether <paramref name="model"/> names the model <paramref name="actor"/> already wears (Kokiri 007's and 008's
    /// are one): given it, the actor looks different only by the colour variation it brings, if any.
    /// </summary>
    public static bool SameModel(DumpFolder dump, string actor, string model) =>
        Resolved(dump, actor)?.Path is { } own && string.Equals(own, Resolved(dump, model)?.Path, StringComparison.OrdinalIgnoreCase);

    /// <summary>The models of <paramref name="candidates"/> that fit <paramref name="actor"/>, in their order.</summary>
    /// <param name="progress">Called with how many were looked at.</param>
    public static List<string> Fitting(DumpFolder dump, string actor, IEnumerable<string> candidates, Action<int>? progress = null,
        CancellationToken cancel = default)
    {
        var used = UsedBones(dump, actor, cancel);
        var fits = new List<string>();
        int looked = 0;
        foreach (string candidate in candidates)
        {
            cancel.ThrowIfCancellationRequested();
            if (candidate != actor)
            {
                try { if (Fit(dump, actor, candidate, used) is { Fits: true }) fits.Add(candidate); }
                catch (Exception e) when (e is ImportException or IOException or InvalidDataException) { }
            }
            progress?.Invoke(++looked);
        }
        return fits;
    }

    /// <summary>
    /// The mod's pictures and each actor's change, for an export. A look that cannot be in the game is left out, or the
    /// part of it that cannot, with the reason as a warning.
    /// </summary>
    /// <param name="taken">The actors whose look another file of the project's says (<see cref="LinkLooks"/>).</param>
    public static (List<(string Path, byte[] Data)> Files, List<ActorChange> Changes) Collect(DumpFolder dump, string projectDir,
        List<string> warnings, IReadOnlySet<string>? taken = null)
    {
        var files = new List<(string Path, byte[] Data)>();
        var changes = new List<ActorChange>();
        var given = new List<string>();
        var fromGame = new List<string>();
        var meshes = new List<string>();
        foreach (string actor in Actors(projectDir))
        {
            string shown = $"{Folder}/{actor}.json";
            if (taken?.Contains(actor) == true)
            {
                warnings.Add($"{shown} is left out: {LinkLooks.Shown} says how {actor} looks.");
                continue;
            }
            ActorLook look;
            try { look = Read(projectDir, actor); }
            catch (InvalidDataException e)
            {
                warnings.Add($"{e.Message} It is left out.");
                continue;
            }
            if (look.Mesh is { } mesh)
            {
                try
                {
                    var built = ActorMeshes.Build(dump, projectDir, actor, mesh);
                    foreach (string note in built.Notes) warnings.Add($"{shown}: {Capital(note)}.");
                    files.Add((built.PatchPath, built.Patch));
                    files.AddRange(built.Textures);
                    changes.Add(new ActorChange(actor, Copied: built.Components, Rows: built.Rows.Count > 0 ? built.Rows : null,
                        Aliases: [(built.From, built.To), .. built.Companions],
                        Files: [built.PatchPath, .. built.Textures.Select(texture => texture.Path)]));
                    given.Add(actor);
                    meshes.Add(actor);
                }
                catch (Exception e) when (e is ImportException or IOException or InvalidDataException)
                {
                    warnings.Add($"{shown}: your mesh is left out: {e.Message}.");
                }
                continue;
            }
            if (look.Model is { } model)
            {
                // (a model Longshot would refuse takes the actor's whole change with it, clips too: a game run, 2026-12-19)
                var fit = Fit(dump, actor, model);
                if (!fit.Fits)
                {
                    warnings.Add($"{shown}: {fit.Why(actor)} So the model is left out of the export.");
                    continue;
                }
                // (with the colour variation of the actor the model was chosen by: modelOf alone keeps the actor's own, and
                // two characters of one model then look the same: a game run, 2026-12-19, Kokiri 007's model on 008)
                var (components, rows, notes) = Variation(dump, actor, model);
                foreach (string note in notes) warnings.Add($"{shown}: {note}.");
                changes.Add(new ActorChange(actor, Model: model, Components: components.Count > 0 ? components : null,
                    Rows: rows.Count > 0 ? rows : null));
                given.Add(actor);
                continue;
            }
            var skin = Pictures(dump, actor, look, Images(projectDir, actor), shown, $"{Folder}/{actor}", actor, files, fromGame, warnings);
            if (skin.Count == 0) continue;
            changes.Add(new ActorChange(actor, Skin: skin));
            given.Add(actor);
        }
        if (given.Count > 0)
            warnings.Add($"The look of {string.Join(", ", given)} is on every one of those actors the game places, after the "
                + "game's next start.");
        if (meshes.Count > 0)
            warnings.Add($"{string.Join(", ", meshes)} wear your own mesh. It needs a Longshot from 2026-12-18 on (nightly-1759, or "
                + "v4.2.0 and later), which applies an asset patch to the copy of a model Longshot makes.");
        if (fromGame.Count > 0)
            warnings.Add($"{string.Join(", ", fromGame)} began as the game's pictures painted over: do not share this mod.");
        return (files, changes);
    }

    /// <summary>
    /// The pictures of a look that can be in the game, by their textures, with their files put with the mod's. What cannot is
    /// said.
    /// </summary>
    /// <param name="actor">The game's actor whose model they are for.</param>
    /// <param name="shown">The file that names them, to speak of it.</param>
    /// <param name="shownFolder">Their folder, to speak of it.</param>
    /// <param name="id">Whose they are in the mod's folder of pictures.</param>
    /// <param name="fromGame">Gets those that began as the game's.</param>
    /// <param name="names">The textures there are, where they are not those of <paramref name="actor"/>'s model alone.</param>
    internal static List<(string Texture, string File)> Pictures(DumpFolder dump, string actor, ActorLook look, string folder, string shown,
        string shownFolder, string id, List<(string Path, byte[] Data)> files, List<string> fromGame, List<string> warnings,
        IReadOnlySet<string>? names = null)
    {
        names ??= Resolved(dump, actor)?.Textures.ToHashSet(StringComparer.Ordinal);
        var skin = new List<(string Texture, string File)>();
        foreach (var (texture, name) in look.Skin.OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            string png = Path.Combine(folder, name);
            string at = $"{shown}: {texture}";
            if (names is not null && !names.Contains(texture))
            {
                warnings.Add($"{at} is left out: {actor}'s model has no texture of that name.");
                continue;
            }
            if (PngProblem(png) is { } problem)
            {
                warnings.Add($"{at} is left out: {shownFolder}/{name}: {problem}.");
                continue;
            }
            if (look.FromGame.TryGetValue(texture, out var saved))
            {
                if (string.Equals(saved, Hash(png), StringComparison.OrdinalIgnoreCase))
                {
                    warnings.Add($"{at} is left out: {shownFolder}/{name} is the game's picture as it was saved, unchanged. "
                        + "Paint over it, then export again.");
                    continue;
                }
                fromGame.Add($"{id}/{texture}");
            }
            string path = ModFile(id, texture);
            files.Add((path, System.IO.File.ReadAllBytes(png)));
            skin.Add((texture, path));
        }
        return skin;
    }
}
