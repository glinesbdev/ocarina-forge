using System.Text.Json.Nodes;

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

    static readonly OwnFolders Files = new(Folder, File, "Actor", "an actor's");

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
    public static string GameName(string modId, OwnActor actor) => OwnFolders.GameName(modId, actor.From, actor.Id);

    public static string Disk(string projectDir, string id, string file) => Files.Disk(projectDir, id, file);

    /// <summary>The project's own actors, by their ids: the folders with an <c>actor.json</c>.</summary>
    public static List<string> Ids(string projectDir) => Files.Ids(projectDir);

    /// <summary>An id made of a name (<c>pale wolf</c>: <c>PaleWolf</c>) that no actor of the project has yet.</summary>
    public static string NewId(string projectDir, string name) => Files.NewId(projectDir, name);

    /// <exception cref="InvalidDataException">Its file could not be read, or does not say what it is made from.</exception>
    public static OwnActor Read(string projectDir, string id)
    {
        var root = Root(projectDir, id);
        string from = OwnFolders.Text(root, From);
        if (from.Length == 0) throw new InvalidDataException($"{Files.Shown(id)} does not say which of the game's actors it is made from (\"{From}\").");
        return new OwnActor(id, from, OwnFolders.Text(root, Name), OwnFolders.Text(root, Talk));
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
    public static JsonObject Root(string projectDir, string id) => Files.Root(projectDir, id);

    /// <summary>Writes one key of an actor's file and leaves the others as they are. Null, or an empty text, takes it out.</summary>
    /// <exception cref="InvalidDataException">The file is there and could not be read, so it is left as it is.</exception>
    public static void Set(string projectDir, string id, string key, JsonNode? value) => Files.Set(projectDir, id, key, value);
}
