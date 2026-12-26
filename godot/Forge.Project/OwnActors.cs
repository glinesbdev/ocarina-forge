using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>A character, an enemy or an object of the author's own, made from one of the game's (<see cref="OwnActors"/>).</summary>
/// <param name="Id">Its id: its folder's name, and its id in the mod.</param>
/// <param name="From">The game's actor it is a copy of.</param>
/// <param name="Name">What the player reads as its name, or empty for the name of the one it is made from.</param>
/// <param name="Talk">The conversation of the mod's own it has, by its name, or empty for the one it is made from has.</param>
public sealed record OwnActor(string Id, string From, string Name = "", string Talk = "");

/// <summary>
/// The author's own actors, new to the game: a character, an enemy, a pot. Each is a folder <c>res://actors/&lt;id&gt;/</c>
/// with <c>actor.json</c>, which says what it is made from and what is different, and a scene to place in maps like any
/// actor. An export declares each with Longshot's <c>actor()</c>, which makes the copy on the player's PC.
/// </summary>
public static class OwnActors
{
    public const string Folder = "actors", File = "actor.json";

    /// <summary>The keys of <see cref="File"/> that <see cref="Read"/> knows. A feature may keep more of its own beside them.</summary>
    public const string From = "from", Name = "name", Talk = "talk";

    static readonly JsonSerializerOptions Indented = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public static string Scene(string id) => $"res://{Folder}/{id}/{id}.tscn";

    /// <summary>The actor a scene is of, or null.</summary>
    public static string? IdOf(string scene)
    {
        string[] parts = scene.Split('/');
        return parts is ["res:", "", Folder, var id, _] && OwnIds.Valid(id) && scene == Scene(id) ? id : null;
    }

    /// <summary>
    /// The actor's name in the game, as Longshot names a copy: the first word of what it is made from, the mod's word and
    /// its id (<c>Npc_M00ea1cb1_Robin</c>).
    /// </summary>
    public static string GameName(string modId, OwnActor actor)
    {
        int at = actor.From.IndexOf('_');
        return $"{(at > 0 ? actor.From[..at] : "Mod")}_{GroundPickups.Word(modId)}_{actor.Id}";
    }

    public static string Disk(string projectDir, string id, string file) => Path.Combine(projectDir, Folder, id, file);

    /// <summary>The project's own actors, by their ids: the folders with an <c>actor.json</c>.</summary>
    public static List<string> Ids(string projectDir)
    {
        string folder = Path.Combine(projectDir, Folder);
        if (!Directory.Exists(folder)) return [];
        return Directory.EnumerateDirectories(folder).Select(Path.GetFileName).OfType<string>()
            .Where(id => OwnIds.Valid(id) && System.IO.File.Exists(Disk(projectDir, id, File))).Order(StringComparer.Ordinal).ToList();
    }

    /// <summary>An id made of a name (<c>pale wolf</c>: <c>PaleWolf</c>) that no actor of the project has yet.</summary>
    public static string NewId(string projectDir, string name) =>
        OwnIds.New(name, "Actor", id => Directory.Exists(Path.Combine(projectDir, Folder, id)));

    /// <exception cref="InvalidDataException">Its file could not be read, or does not say what it is made from.</exception>
    public static OwnActor Read(string projectDir, string id)
    {
        var root = Root(projectDir, id);
        string Text(string key) => root[key] is JsonValue value && value.TryGetValue<string>(out var text) ? text.Trim() : "";
        string from = Text(From);
        if (from.Length == 0) throw new InvalidDataException($"{Folder}/{id}/{File} does not say which of the game's actors it is made from (\"{From}\").");
        return new OwnActor(id, from, Text(Name), Text(Talk));
    }

    /// <summary>Every own actor of the project that can be read. What is wrong with another is said in <paramref name="warnings"/>.</summary>
    public static List<OwnActor> All(string projectDir, ICollection<string>? warnings = null)
    {
        var all = new List<OwnActor>();
        foreach (string id in Ids(projectDir))
            try { all.Add(Read(projectDir, id)); }
            catch (InvalidDataException ex) { warnings?.Add(ex.Message); }
        return all;
    }

    /// <summary>Everything an actor's file says, also what <see cref="Read"/> does not know. Empty for a file that is not there.</summary>
    /// <exception cref="InvalidDataException">The file could not be read.</exception>
    public static JsonObject Root(string projectDir, string id)
    {
        string file = Disk(projectDir, id, File);
        if (!System.IO.File.Exists(file)) return [];
        try
        {
            return JsonNode.Parse(System.IO.File.ReadAllText(file)) as JsonObject
                ?? throw new InvalidDataException($"{Folder}/{id}/{File} is not an actor's file.");
        }
        catch (JsonException ex) { throw new InvalidDataException($"{Folder}/{id}/{File} could not be read: {ex.Message}"); }
    }

    /// <summary>Writes one key of an actor's file and leaves the others as they are. Null, or an empty text, takes it out.</summary>
    /// <exception cref="InvalidDataException">The file is there and could not be read, so it is left as it is.</exception>
    public static void Set(string projectDir, string id, string key, JsonNode? value)
    {
        var root = Root(projectDir, id);
        if (value is null || (value is JsonValue single && single.TryGetValue<string>(out var text) && text.Trim().Length == 0)) root.Remove(key);
        else root[key] = value;
        string file = Disk(projectDir, id, File), written = root.ToJsonString(Indented) + "\n";
        if (System.IO.File.Exists(file) && System.IO.File.ReadAllText(file) == written) return;
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        RunJournal.Writing(file);
        System.IO.File.WriteAllText(file, written);
    }
}
