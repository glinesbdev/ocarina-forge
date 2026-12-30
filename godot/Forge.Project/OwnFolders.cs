using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace OcarinaForge.Project;

/// <summary>
/// Things of the author's own that are each a folder with one file of Forge's in it: <c>actors/PaleWolf/actor.json</c>,
/// <c>items/MoonDisc/item.json</c>. The folder's name is the thing's id. What else is in the folder belongs to it.
/// </summary>
/// <param name="Folder">The folder all of them are in, below the project's.</param>
/// <param name="File">The file each has.</param>
/// <param name="Start">What an id begins with whose name begins with no letter (<see cref="OwnIds.New"/>).</param>
/// <param name="Whose">What the file is, as a message says it: <c>an actor's</c>.</param>
/// <param name="Beside">The ending of another file that has the folder's name, as the scene has, or empty.</param>
public sealed record OwnFolders(string Folder, string File, string Start, string Whose, string Beside = "")
{
    static readonly JsonSerializerOptions Indented = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public string Disk(string projectDir, string id, string file) => Path.Combine(projectDir, Folder, id, file);

    /// <summary>The scene that stands for one in maps, for those that have one.</summary>
    public string Scene(string id) => $"res://{Folder}/{id}/{id}.tscn";

    /// <summary>The file as a message names it.</summary>
    public string Shown(string id) => $"{Folder}/{id}/{File}";

    /// <summary>Those of the project, by their ids.</summary>
    public List<string> Ids(string projectDir)
    {
        string folder = Path.Combine(projectDir, Folder);
        if (!Directory.Exists(folder)) return [];
        return Directory.EnumerateDirectories(folder).Select(Path.GetFileName).OfType<string>()
            .Where(id => OwnIds.Valid(id) && System.IO.File.Exists(Disk(projectDir, id, File))).Order(StringComparer.Ordinal).ToList();
    }

    /// <summary>An id made of a name (<c>pale wolf</c>: <c>PaleWolf</c>) that no folder of these has yet.</summary>
    public string NewId(string projectDir, string name) => OwnIds.New(name, Start, id => Directory.Exists(Path.Combine(projectDir, Folder, id)));

    /// <summary>Everything a file says, also what Forge does not know. Empty for a file that is not there.</summary>
    /// <exception cref="InvalidDataException">The file could not be read.</exception>
    public JsonObject Root(string projectDir, string id)
    {
        string file = Disk(projectDir, id, File);
        if (!System.IO.File.Exists(file)) return [];
        try
        {
            return JsonNode.Parse(System.IO.File.ReadAllText(file)) as JsonObject ?? throw new InvalidDataException($"{Shown(id)} is not {Whose} file.");
        }
        catch (JsonException ex) { throw new InvalidDataException($"{Shown(id)} could not be read: {ex.Message}"); }
    }

    /// <summary>Writes one key of a file and leaves the others as they are. Null, or an empty text, takes it out.</summary>
    /// <exception cref="InvalidDataException">The file is there and could not be read, so it is left as it is.</exception>
    public void Set(string projectDir, string id, string key, JsonNode? value)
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

    /// <summary>A key's text, trimmed, or empty for one that is not there or is no text.</summary>
    internal static string Text(JsonObject root, string key) => root[key] is JsonValue value && value.TryGetValue<string>(out var text) ? text.Trim() : "";

    /// <summary>
    /// The name of a copy in the game, as Longshot makes it: the first word of what it is made from, the mod's word and its id
    /// (<c>Npc_M00ea1cb1_Robin</c>, <c>Item_Mb5adcfb4_MoonDisc</c>).
    /// </summary>
    internal static string GameName(string modId, string from, string id)
    {
        int at = from.IndexOf('_');
        return $"{(at > 0 ? from[..at] : "Mod")}_{GroundPickups.Word(modId)}_{id}";
    }
}
