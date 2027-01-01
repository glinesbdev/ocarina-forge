using System.Text;
using System.Text.RegularExpressions;

namespace OcarinaForge.Project;

/// <summary>
/// Where the project uses an actor or a prop of the author's own, whose id is its folder's name: the scenes that place it, and the
/// files that name it. A renamed folder takes its placements along, and those of a deleted one are given back or taken out.
/// </summary>
public static class OwnActorPlaces
{
    static readonly string[] Named = [".json", ".ts", ".tsx", ".js", ".mts", ".toml"];

    /// <summary>The scenes of the project that hold this one, below the project's folder, with how often each does.</summary>
    public static SortedDictionary<string, int> Scenes(string projectDir, string scene)
    {
        var found = new SortedDictionary<string, int>(StringComparer.Ordinal);
        string quoted = $"path=\"{scene}\"";
        foreach (string file in Files(projectDir, [".tscn"], ""))
        {
            string text = File.ReadAllText(file);
            if (!text.Contains(quoted, StringComparison.Ordinal)) continue;
            var parts = Sections(text);
            var ids = Resources(parts, scene);
            int count = parts.Count(part => Instance(part) is { } id && ids.Contains(id));
            if (count > 0) found[Below(projectDir, file)] = count;
        }
        return found;
    }

    /// <summary>The project's scenes in Godot's text form, below its folder.</summary>
    public static IEnumerable<string> TextScenes(string projectDir) => Files(projectDir, [".tscn"], "").Select(file => Below(projectDir, file));

    /// <summary>The project's scenes in Godot's binary form, below its folder (a map's <c>Actors.scn</c>). Only Godot can read those.</summary>
    public static IEnumerable<string> Binary(string projectDir) => Files(projectDir, [".scn"], "").Select(file => Below(projectDir, file));

    /// <summary>
    /// What names an actor by its id, alone or after a colon, or by its name in the game: the files of the mod, the event
    /// scripts, the labels over it, and the mod's blocks.
    /// </summary>
    public static List<string> Names(string projectDir, string id)
    {
        var named = new Regex($@"([""'`]):?{Regex.Escape(id)}\1|_M[0-9a-f]{{8}}_{Regex.Escape(id)}(?![A-Za-z0-9])", RegexOptions.CultureInvariant);
        return [.. new[] { ModOverlay.Folder, "events" }.SelectMany(folder => Files(projectDir, Named, folder))
            // (what Forge writes itself is written anew with what it is made of)
            .Where(file => !Path.GetFileName(file).Contains(".generated.", StringComparison.Ordinal) && named.IsMatch(File.ReadAllText(file)))
            .Select(file => Below(projectDir, file)).Order(StringComparer.Ordinal), .. OwnScreens.LabelsOver(projectDir, id), .. Blocks.NamesOwn(projectDir, id) ? new[] { "a rule in Blocks" } : []];
    }

    /// <summary>Has the mod's blocks follow an actor to its new id. Returns what to say of it, or an empty text when no rule names it.</summary>
    /// <param name="wrong">Whether it says what is left for the author to do.</param>
    public static string Follow(string projectDir, string from, string to, out bool wrong)
    {
        wrong = false;
        try
        {
            if (Blocks.RenameOwn(projectDir, from, to) is not { } sync) return "";
            wrong = !sync.Written;
            return "Your blocks say the new name." + (wrong ? " " + sync.Message : "");
        }
        catch (InvalidOperationException ex)
        {
            wrong = Blocks.NamesOwn(projectDir, from);
            return wrong ? $"Your blocks still have the old name: {ex.Message}" : "";
        }
    }

    /// <summary>
    /// Gives the scenes of the project another scene in place of one. Returns how many placements it was.
    /// </summary>
    /// <param name="same">It is the same scene under another name, so it keeps the id Godot knows it by.</param>
    /// <param name="not">Scenes left alone (<c>res://</c>): those the editor has open and writes itself.</param>
    public static int Repoint(string projectDir, string scene, string to, bool same, IReadOnlySet<string> not) => Change(projectDir, scene, not, text =>
        string.Concat(Sections(text).Select(part => IsResource(part, scene)
            ? (same ? part : Regex.Replace(part, @" uid=""[^""]*""", "")).Replace($"path=\"{scene}\"", $"path=\"{to}\"", StringComparison.Ordinal) : part)));

    /// <summary>Takes every placement of a scene out of the project's scenes, with what the author put under it. Returns how many.</summary>
    public static int TakeOut(string projectDir, string scene, IReadOnlySet<string> not) => Change(projectDir, scene, not, text => Without(text, scene));

    static int Change(string projectDir, string scene, IReadOnlySet<string> not, Func<string, string> change)
    {
        int changed = 0;
        foreach (var (name, count) in Scenes(projectDir, scene))
        {
            if (not.Contains("res://" + name)) continue;
            string file = Path.Combine(projectDir, name);
            string text = change(File.ReadAllText(file));
            RunJournal.Writing(file);
            File.WriteAllText(file, text);
            changed += count;
        }
        return changed;
    }

    /// <summary>A scene's text without the nodes that are instances of another scene, and what is under them.</summary>
    internal static string Without(string text, string scene)
    {
        var parts = Sections(text);
        var ids = Resources(parts, scene);
        var gone = new List<string>();
        var kept = new StringBuilder();
        foreach (string part in parts)
        {
            if (IsResource(part, scene)) continue;
            if (part.StartsWith("[node ", StringComparison.Ordinal))
            {
                string? parent = Attribute(part, "parent"), name = Attribute(part, "name");
                // (a node before its children, as Godot writes them)
                if (parent is not null && Under(parent)) continue;
                if (Instance(part) is { } id && ids.Contains(id))
                {
                    if (parent is not null) gone.Add(parent == "." ? name! : $"{parent}/{name}");
                    continue;
                }
            }
            else if (part.StartsWith("[editable ", StringComparison.Ordinal) && Attribute(part, "path") is { } path && Under(path)) continue;
            else if (part.StartsWith("[connection ", StringComparison.Ordinal)
                && (Under(Attribute(part, "from") ?? "") || Under(Attribute(part, "to") ?? ""))) continue;
            kept.Append(part);
        }
        return kept.ToString();

        bool Under(string path) => gone.Any(root => path == root || path.StartsWith(root + "/", StringComparison.Ordinal));
    }

    /// <summary>The parts of a scene's text, each from its heading in brackets to the next. A text within quotes may hold brackets too.</summary>
    static List<string> Sections(string text)
    {
        var parts = new List<string>();
        int start = 0;
        bool quoted = false;
        for (int at = 0; at < text.Length; at++)
        {
            char c = text[at];
            if (quoted && c == '\\') { at++; continue; }
            if (c == '"') quoted = !quoted;
            else if (c == '[' && !quoted && at > start && text[at - 1] == '\n')
            {
                parts.Add(text[start..at]);
                start = at;
            }
        }
        parts.Add(text[start..]);
        return parts;
    }

    static bool IsResource(string part, string scene) => part.StartsWith("[ext_resource ", StringComparison.Ordinal)
        && Heading(part).Contains($"path=\"{scene}\"", StringComparison.Ordinal);

    static HashSet<string> Resources(IEnumerable<string> parts, string scene) =>
        parts.Where(part => IsResource(part, scene)).Select(part => Attribute(part, "id")).OfType<string>().ToHashSet(StringComparer.Ordinal);

    static string? Instance(string part) => part.StartsWith("[node ", StringComparison.Ordinal)
        && Regex.Match(Heading(part), @" instance=ExtResource\(""([^""]*)""\)") is { Success: true } found ? found.Groups[1].Value : null;

    static string? Attribute(string part, string name) =>
        Regex.Match(Heading(part), $@"[ \[]{name}=""((?:[^""\\]|\\.)*)""") is { Success: true } found ? found.Groups[1].Value : null;

    static string Heading(string part) => part.IndexOf('\n') is var end and >= 0 ? part[..end] : part;

    static IEnumerable<string> Files(string projectDir, string[] kinds, string folder)
    {
        string root = Path.Combine(projectDir, folder);
        if (!Directory.Exists(root)) return [];
        // (Godot's cache, Forge's own folder and the add-ons place nothing)
        return Directory.EnumerateDirectories(root).Where(inner => Path.GetFileName(inner) is var name && name[0] != '.' && name is not ("addons" or "models" or "textures" or "materials"))
            .SelectMany(inner => Directory.EnumerateFiles(inner, "*", SearchOption.AllDirectories)).Concat(Directory.EnumerateFiles(root))
            .Where(file => kinds.Contains(Path.GetExtension(file), StringComparer.OrdinalIgnoreCase));
    }

    static string Below(string projectDir, string file) => Path.GetRelativePath(projectDir, file).Replace('\\', '/');

    /// <summary>
    /// The folders of these that hold their file under a name that is no id, each with an id made of its name. None of them is in the mod.
    /// </summary>
    public static List<(string Folder, string Id)> Misnamed(string projectDir, OwnFolders kind)
    {
        string root = Path.Combine(projectDir, kind.Folder);
        if (!Directory.Exists(root)) return [];
        return [.. Directory.EnumerateDirectories(root).Select(Path.GetFileName).OfType<string>()
            .Where(name => !OwnIds.Valid(name) && File.Exists(kind.Disk(projectDir, name, kind.File)))
            .Order(StringComparer.Ordinal).Select(name => (name, kind.NewId(projectDir, name)))];
    }

    /// <summary>
    /// The scene of an own actor or prop that is still named for the folder it had, or null. A renamed or duplicated folder
    /// holds one: the scene has the id for a name.
    /// </summary>
    public static string? FormerScene(string projectDir, OwnFolders kind, string id)
    {
        if (File.Exists(kind.Disk(projectDir, id, id + ".tscn"))) return null;
        return Directory.EnumerateFiles(Path.Combine(projectDir, kind.Folder, id), "*.tscn").Select(Path.GetFileName).Where(name => name != GearShape.File).ToList() is [{ } only] ? only : null;
    }

    /// <summary>
    /// Gives the scene of an own actor or prop its id for a name, with the file beside it that has the name too, and the
    /// placements in closed scenes go with it. Returns how many those were.
    /// </summary>
    public static int RenameScene(string projectDir, OwnFolders kind, string id, string former, IReadOnlySet<string> not)
    {
        string from = kind.Disk(projectDir, id, former), to = kind.Disk(projectDir, id, id + ".tscn");
        RunJournal.Writing(from);
        RunJournal.Writing(to);
        string text = File.ReadAllText(from), beside = Path.GetFileNameWithoutExtension(former) + kind.Beside;
        if (kind.Beside.Length > 0 && File.Exists(kind.Disk(projectDir, id, beside)))
        {
            File.Move(kind.Disk(projectDir, id, beside), kind.Disk(projectDir, id, id + kind.Beside), overwrite: true);
            // (by its path alone: a copy made outside the editor names the file of the one it is of, by its UID too)
            text = Regex.Replace(text, $@"(?m)^\[ext_resource [^\n]*path=""res://{kind.Folder}/[^/""]+/{Regex.Escape(beside)}""[^\n]*",
                line => Regex.Replace(Regex.Replace(line.Value, @" uid=""[^""]*""", ""), @"path=""[^""]*""", $"path=\"res://{kind.Folder}/{id}/{id}{kind.Beside}\""));
        }
        // (its root has the name too, which a new placement gets)
        var root = new Regex(@"(?<=^\[node name="")[^""]*(?="")", RegexOptions.Multiline);
        File.WriteAllText(to, root.Replace(text, id, 1));
        File.Delete(from);
        return Repoint(projectDir, $"res://{kind.Folder}/{id}/{former}", kind.Scene(id), same: true, not);
    }
}
