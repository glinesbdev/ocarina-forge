namespace OcarinaForge.Project;

/// <summary>
/// The author's own conversations, new to the game: what a character says and asks. Each is a file
/// <c>mod/talks/&lt;id&gt;.json</c>. An own actor names the one it has (<see cref="OwnActor.Talk"/>), and a script starts
/// one with what <see cref="Generated"/> exports.
/// </summary>
public static class OwnTalks
{
    public const string Folder = "talks", Suffix = ".json";

    /// <summary>The script that starts them, in <c>mod/src</c>.</summary>
    public const string Generated = "talks.generated.ts";

    public static string File(string projectDir, string id) => Path.Combine(ModOverlay.Path(projectDir), Folder, id + Suffix);

    /// <summary>The project's own conversations, by their ids.</summary>
    public static List<string> Ids(string projectDir)
    {
        string folder = Path.Combine(ModOverlay.Path(projectDir), Folder);
        if (!Directory.Exists(folder)) return [];
        return Directory.EnumerateFiles(folder, "*" + Suffix).Select(Path.GetFileNameWithoutExtension).OfType<string>()
            .Where(OwnIds.Valid).Order(StringComparer.Ordinal).ToList();
    }

    /// <summary>An id made of a name (<c>lost sword</c>: <c>LostSword</c>) that no conversation of the project has yet.</summary>
    public static string NewId(string projectDir, string name) => OwnIds.New(name, "Talk", id => System.IO.File.Exists(File(projectDir, id)));

    /// <summary>The file as a message names it.</summary>
    public static string Shown(string id) => $"{ModOverlay.Folder}/{Folder}/{id}{Suffix}";

    /// <summary>The conversation a file of the project is, by its path in <c>mod/</c>, or null.</summary>
    public static string? IdOf(string path) => path.Split('/') is [Folder, var name] && name.EndsWith(Suffix, StringComparison.Ordinal)
        && OwnIds.Valid(name[..^Suffix.Length]) ? name[..^Suffix.Length] : null;

    /// <exception cref="InvalidOperationException">There is none of that id, or its file cannot be read.</exception>
    public static OwnTalk Read(string projectDir, string id)
    {
        string file = File(projectDir, id);
        if (!System.IO.File.Exists(file)) throw new InvalidOperationException($"{Shown(id)} is not there any more.");
        return OwnTalk.Read(System.IO.File.ReadAllText(file), Shown(id));
    }

    /// <summary>Every conversation that can be read, by its id. What is wrong with another is said in <paramref name="warnings"/>.</summary>
    public static List<(string Id, OwnTalk Talk)> All(string projectDir, ICollection<string>? warnings = null)
    {
        var all = new List<(string, OwnTalk)>();
        foreach (string id in Ids(projectDir))
            try { all.Add((id, Read(projectDir, id))); }
            catch (InvalidOperationException ex) { warnings?.Add(ex.Message); }
        return all;
    }

    /// <summary>Writes a conversation, and the script that starts them.</summary>
    public static void Save(string projectDir, string id, OwnTalk talk) => Save(projectDir, id, talk.Write());

    public static void Save(string projectDir, string id, string text)
    {
        if (!OwnIds.Valid(id)) throw new InvalidOperationException($"\"{id}\" cannot be a conversation's name: letters and digits only, a letter first, at most {OwnIds.Longest}.");
        ModOverlay.Create(projectDir);
        Put(File(projectDir, id), text);
        OwnTalkScript.Refresh(projectDir);
    }

    internal static void Put(string file, string text)
    {
        if (System.IO.File.Exists(file) && System.IO.File.ReadAllText(file) == text) return;
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        RunJournal.Writing(file);
        System.IO.File.WriteAllText(file, text);
    }

    /// <summary>What names a conversation's own event, flags and texts in the game. It stays the same as the conversation changes.</summary>
    public static string Key(string projectDir, string id) => "ForgeTalk_" + OcarinaForge.Import.Murmur3.Hash32($"{LongshotPackage.DefaultId(projectDir)}/{id}").ToString("x8");
}
