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
}
