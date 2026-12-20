using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>
/// The look a project gives one of the game's actors (the Character tab's Look section): another game model
/// (<see cref="Model"/>, Longshot's <c>modelOf</c>), or the mod's PNGs in place of textures of its own model
/// (<see cref="Skin"/>, Longshot's <c>skin</c>). Longshot takes one or the other, so setting one clears the other.
/// </summary>
/// <param name="Skin">Texture name to the PNG's file name in the actor's image folder.</param>
/// <param name="FromGame">Texture name to the SHA-256 of the PNG as it was saved from the game's texture: a picture that
/// began as the game's. Unchanged, it is the game's own and is left out; changed, it is still not to share.</param>
public sealed record ActorLook(string? Model, IReadOnlyDictionary<string, string> Skin, IReadOnlyDictionary<string, string> FromGame)
{
    public static readonly ActorLook None = new(null, new Dictionary<string, string>(), new Dictionary<string, string>());

    public bool IsEmpty => Model is null && Skin.Count == 0;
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
            .OfType<string>().Where(ValidName).Order(StringComparer.Ordinal).ToList();
    }

    /// <summary>The look of an actor, <see cref="ActorLook.None"/> when it has none. A file that cannot be read throws.</summary>
    public static ActorLook Read(string projectDir, string actor)
    {
        string file = File(projectDir, actor);
        if (!System.IO.File.Exists(file)) return ActorLook.None;
        JsonNode? root;
        try { root = JsonNode.Parse(System.IO.File.ReadAllText(file)); }
        catch (JsonException e) { throw new InvalidDataException($"{Folder}/{actor}.json could not be read: {e.Message}"); }
        static Dictionary<string, string> Map(JsonNode? node) =>
            node is JsonObject map
                ? map.Where(pair => pair.Value is JsonValue value && value.TryGetValue<string>(out _))
                    .ToDictionary(pair => pair.Key, pair => pair.Value!.GetValue<string>(), StringComparer.Ordinal)
                : new Dictionary<string, string>(StringComparer.Ordinal);
        string? model = root?["model"] is JsonValue m && m.TryGetValue<string>(out var name) && name.Length > 0 ? name : null;
        return new ActorLook(model, Map(root?["skin"]), Map(root?["fromGame"]));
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
        var root = new JsonObject();
        if (look.Model is not null) root["model"] = look.Model;
        else
        {
            root["skin"] = Object(look.Skin);
            var fromGame = look.FromGame.Where(pair => look.Skin.ContainsKey(pair.Key)).ToDictionary();
            if (fromGame.Count > 0) root["fromGame"] = Object(fromGame);
        }
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        System.IO.File.WriteAllText(file, root.ToJsonString(Indented) + "\n");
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
        var look = Read(projectDir, actor);
        var skin = new Dictionary<string, string>(look.Model is null ? look.Skin : new Dictionary<string, string>(), StringComparer.Ordinal);
        if (!skin.ContainsKey(texture) && skin.Count >= MostTextures)
            throw new InvalidOperationException($"Longshot takes at most {MostTextures} pictures an actor.");
        if (PngProblem(png) is { } problem) throw new InvalidOperationException($"{Path.GetFileName(png)}: {problem}.");
        string name = ProjectPaths.Safe(texture) + ".png";
        string target = Path.Combine(Images(projectDir, actor), name);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        if (!string.Equals(Path.GetFullPath(png), Path.GetFullPath(target), StringComparison.OrdinalIgnoreCase))
            System.IO.File.Copy(png, target, overwrite: true);
        skin[texture] = name;
        var marks = new Dictionary<string, string>(look.FromGame, StringComparer.Ordinal);
        if (fromGame) marks[texture] = Hash(target);
        else marks.Remove(texture);
        Write(projectDir, actor, new ActorLook(null, skin, marks));
        return target;
    }

    /// <summary>Gives a texture back to the game's own picture. The PNG stays in the folder.</summary>
    public static void RemoveSkin(string projectDir, string actor, string texture)
    {
        var look = Read(projectDir, actor);
        if (look.Model is not null) return;
        var skin = look.Skin.Where(pair => pair.Key != texture).ToDictionary(StringComparer.Ordinal);
        Write(projectDir, actor, look with { Skin = skin });
    }

    /// <summary>The texture names a model's materials give, which a skin names (Longshot's <c>skin</c> keys).</summary>
    public static List<string> Textures(ImportedModel model) =>
        model.Parts.SelectMany(part => part.Binds.Select(bind => bind.Texture).Append(part.Texture).Append(part.OverlayTexture))
            .Where(name => name.Length > 0).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();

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
        return null;
    }

    static string Hash(string file) => Convert.ToHexString(SHA256.HashData(System.IO.File.ReadAllBytes(file)));

    /// <summary>
    /// What the user should know of giving <paramref name="actor"/> the game model <paramref name="model"/>: that the
    /// dump has it, and the actor's bones its skeleton lacks (Longshot leaves the change out when a bone the actor uses is
    /// missing). Empty when nothing is in the way.
    /// </summary>
    public static List<string> CheckModel(DumpFolder dump, string actor, string model)
    {
        var said = new List<string>();
        var notes = new List<string>();
        var other = ModelLocator.Find(dump, model, notes);
        if (other is null)
        {
            said.Add($"the dump has no model for {model}: give an actor's name (Enemy_Octorok) or a model's (Octorok)");
            return said;
        }
        var own = ModelLocator.Find(dump, actor, notes);
        if (own is null || own.Model.Skeleton.Count == 0) return said;
        var has = other.Model.Skeleton.Select(bone => bone.Name).ToHashSet(StringComparer.Ordinal);
        var lacks = own.Model.Skeleton.Select(bone => bone.Name).Where(bone => !has.Contains(bone)).ToList();
        if (lacks.Count > 0)
            said.Add($"{model}'s skeleton lacks {lacks.Count} of {actor}'s {own.Model.Skeleton.Count} bones "
                + $"({string.Join(", ", lacks.Take(6))}{(lacks.Count > 6 ? ", ..." : "")}). Longshot leaves the model out when "
                + $"one of them is a bone {actor}'s animations or parts use, and its log says which");
        return said;
    }

    /// <summary>
    /// The mod's pictures and each actor's change, for an export. A look that cannot be in the game is left out, or the
    /// part of it that cannot, with the reason as a warning.
    /// </summary>
    public static (List<(string Path, byte[] Data)> Files, List<ActorChange> Changes) Collect(DumpFolder dump, string projectDir,
        List<string> warnings)
    {
        var files = new List<(string Path, byte[] Data)>();
        var changes = new List<ActorChange>();
        var given = new List<string>();
        var fromGame = new List<string>();
        foreach (string actor in Actors(projectDir))
        {
            string shown = $"{Folder}/{actor}.json";
            ActorLook look;
            try { look = Read(projectDir, actor); }
            catch (InvalidDataException e)
            {
                warnings.Add($"{e.Message} It is left out.");
                continue;
            }
            if (look.Model is { } model)
            {
                var problems = CheckModel(dump, actor, model);
                if (problems.Count > 0 && problems[0].StartsWith("the dump has no model", StringComparison.Ordinal))
                {
                    warnings.Add($"{shown}: {problems[0]}. It is left out.");
                    continue;
                }
                foreach (string problem in problems) warnings.Add($"{shown}: {problem}.");
                changes.Add(new ActorChange(actor, Model: model));
                given.Add(actor);
                continue;
            }
            var own = ModelLocator.Find(dump, actor, []);
            var names = own is null ? null : Textures(own.Model).ToHashSet(StringComparer.Ordinal);
            var skin = new List<(string Texture, string File)>();
            foreach (var (texture, name) in look.Skin.OrderBy(pair => pair.Key, StringComparer.Ordinal))
            {
                string png = Path.Combine(Images(projectDir, actor), name);
                string at = $"{shown}: {texture}";
                if (names is not null && !names.Contains(texture))
                {
                    warnings.Add($"{at} is left out: {actor}'s model has no texture of that name.");
                    continue;
                }
                if (PngProblem(png) is { } problem)
                {
                    warnings.Add($"{at} is left out: {Folder}/{actor}/{name}: {problem}.");
                    continue;
                }
                if (look.FromGame.TryGetValue(texture, out var saved))
                {
                    if (string.Equals(saved, Hash(png), StringComparison.OrdinalIgnoreCase))
                    {
                        warnings.Add($"{at} is left out: {Folder}/{actor}/{name} is the game's picture as it was saved, unchanged. "
                            + "Paint over it, then export again.");
                        continue;
                    }
                    fromGame.Add($"{actor}/{texture}");
                }
                string path = ModFile(actor, texture);
                files.Add((path, System.IO.File.ReadAllBytes(png)));
                skin.Add((texture, path));
            }
            if (skin.Count == 0) continue;
            changes.Add(new ActorChange(actor, Skin: skin));
            given.Add(actor);
        }
        if (given.Count > 0)
            warnings.Add($"The look of {string.Join(", ", given)} is on every one of those actors the game places, after the "
                + "game's next start.");
        if (fromGame.Count > 0)
            warnings.Add($"{string.Join(", ", fromGame)} began as the game's pictures painted over: do not share this mod.");
        return (files, changes);
    }
}
