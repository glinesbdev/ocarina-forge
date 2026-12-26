using System.Text.RegularExpressions;

namespace OcarinaForge.Project;

/// <summary>
/// The relative imports between the scripts of a project's mod, which follow a script that is renamed, moved or deleted: the
/// game stops the whole mod at an import it cannot find. Scripts are named by their path below <c>mod/</c>.
/// </summary>
public static class ScriptImports
{
    /// <summary>
    /// A comment, an import by a relative path (<c>from "./x.ts"</c>, <c>import "./x.ts"</c>, <c>import("./x.ts")</c>), or
    /// another text. Only the second counts, and the other two are passed over whole.
    /// </summary>
    static readonly Regex Import = new(@"//[^\n]*|/\*.*?\*/|\b(?:from|import)\s*(?:\(\s*)?([""'])(?<path>\.\.?/[^""'\n]+)\1"
        + @"|""(?:\\.|[^""\\\n])*""|'(?:\\.|[^'\\\n])*'|`(?:\\.|[^`\\])*`", RegexOptions.Singleline | RegexOptions.CultureInvariant);

    static readonly string[] Generated = [Blocks.Generated, Blocks.GeneratedHelpers, Cutscenes.Generated, Cutscenes.GeneratedPlayer];

    /// <summary>Whether Forge writes this script itself, so that its place and its text are not the author's.</summary>
    public static bool IsGenerated(string name) => Generated.Any(file => name == $"{ModScripts.Folder}/{file}");

    static string Disk(string projectDir, string name) => Path.Combine(ModOverlay.Path(projectDir), name);

    /// <summary>Every file of the mod that a script can import, by its path below <c>mod/</c>.</summary>
    static HashSet<string> Files(string projectDir)
    {
        string root = ModOverlay.Path(projectDir);
        return !Directory.Exists(root) ? [] : new DirectoryInfo(root).EnumerateDirectories()
            .Where(folder => !folder.Name.StartsWith('.') && !ModFiles.Hidden.Contains(folder.Name))
            .SelectMany(folder => folder.EnumerateFiles("*", SearchOption.AllDirectories)).Concat(new DirectoryInfo(root).EnumerateFiles())
            .Select(file => Path.GetRelativePath(root, file.FullName).Replace('\\', '/')).Where(name => !ModFiles.IsSideFile(name))
            .ToHashSet(StringComparer.Ordinal);
    }

    internal static bool IsScript(string name) => ModScripts.Extensions.Contains(Path.GetExtension(name));

    static IEnumerable<string> ImportsOf(string code) => Import.Matches(code).Select(found => found.Groups["path"]).Where(path => path.Success).Select(path => path.Value);

    /// <summary>The scripts that import a file, in the order of their names.</summary>
    public static List<string> ImportersOf(string projectDir, string name)
    {
        var files = Files(projectDir);
        files.Add(name); // (one that was just deleted, too)
        return [.. files.Where(file => file != name && IsScript(file) && ImportsOf(File.ReadAllText(Disk(projectDir, file)))
            .Any(import => OwnContent.Resolve(files.Contains, file, import) == name)).Order(StringComparer.Ordinal)];
    }

    /// <summary>The scripts the game runs: the entry module, the content module of the author's own, and all they import.</summary>
    public static HashSet<string> Running(string projectDir)
    {
        var files = Files(projectDir);
        var running = new HashSet<string>(StringComparer.Ordinal);
        var own = OwnManifest.Of(projectDir);
        var next = new Queue<string>(new[] { ModScripts.EntryOf(projectDir), own is { Problem: null } ? own.Content : ModOverlay.ContentModule }
            .OfType<string>().Where(files.Contains));
        while (next.TryDequeue(out string? name))
            if (running.Add(name) && IsScript(name))
                foreach (string import in ImportsOf(File.ReadAllText(Disk(projectDir, name))))
                    if (OwnContent.Resolve(files.Contains, name, import) is { } found) next.Enqueue(found);
        return running;
    }

    /// <summary>
    /// Changes the imports that reached files which have been renamed or moved, and those of a moved script itself, so that
    /// they reach what they did. The scripts Forge writes are left alone.
    /// </summary>
    /// <param name="moved">Where files are now, by where they were.</param>
    /// <returns>The scripts that were changed.</returns>
    public static List<string> Follow(string projectDir, IReadOnlyDictionary<string, string> moved)
    {
        var now = Files(projectDir);
        var was = moved.ToDictionary(pair => pair.Value, pair => pair.Key, StringComparer.Ordinal);
        var before = now.Where(name => !was.ContainsKey(name)).Concat(moved.Keys).ToHashSet(StringComparer.Ordinal);
        return Change(projectDir, now, (name, import) =>
        {
            if (OwnContent.Resolve(before.Contains, was.GetValueOrDefault(name, name), import) is not { } reached) return import;
            string target = moved.GetValueOrDefault(reached, reached);
            if (OwnContent.Resolve(now.Contains, name, import) == target) return import;
            // The way it was written stays: "./x", and "./x.js" for x.ts.
            string whole = OwnContent.Relative(name, target), written = Path.GetExtension(import);
            string same = written == Path.GetExtension(reached) ? whole : Path.ChangeExtension(whole, written.Length == 0 ? null : written);
            return OwnContent.Resolve(now.Contains, name, same) == target ? same : whole;
        });
    }

    /// <summary>
    /// Takes the lines out that only import a file which is gone. A script that uses something from it is left as it is, as
    /// what it uses would be missing too.
    /// </summary>
    /// <param name="gone">The files, and the folders with a <c>/</c> at their end.</param>
    /// <returns>The scripts that were changed, and those that still import something that is gone.</returns>
    public static (List<string> Changed, List<string> Broken) Forget(string projectDir, IReadOnlyCollection<string> gone)
    {
        var now = Files(projectDir);
        bool Gone(string file) => !now.Contains(file)
            && (gone.Contains(file) || IsScript(file) && gone.Any(folder => folder.EndsWith('/') && file.StartsWith(folder, StringComparison.Ordinal)));
        bool Lost(string name, string import) => OwnContent.Resolve(file => now.Contains(file) || Gone(file), name, import) is { } reached && Gone(reached);
        var changed = new List<string>();
        foreach (string name in now.Where(name => IsScript(name) && !IsGenerated(name)).Order(StringComparer.Ordinal))
        {
            string text = File.ReadAllText(Disk(projectDir, name));
            string kept = string.Join('\n', text.Split('\n').Where(line =>
                Regex.Match(line, @"^\s*import\s*([""'])(\.\.?/[^""']+)\1\s*;?\s*$") is not { Success: true } import || !Lost(name, import.Groups[2].Value)));
            if (kept == text) continue;
            RunJournal.Writing(Disk(projectDir, name));
            File.WriteAllText(Disk(projectDir, name), kept);
            changed.Add(name);
        }
        return (changed, [.. now.Where(name => IsScript(name) && ImportsOf(File.ReadAllText(Disk(projectDir, name))).Any(import => Lost(name, import)))
            .Order(StringComparer.Ordinal)]);
    }

    /// <param name="to">What an import of a script is to be, by the script and what it is.</param>
    static List<string> Change(string projectDir, IEnumerable<string> files, Func<string, string, string> to)
    {
        var changed = new List<string>();
        foreach (string name in files.Where(name => IsScript(name) && !IsGenerated(name)).Order(StringComparer.Ordinal))
        {
            string file = Disk(projectDir, name), text = File.ReadAllText(file);
            string now = Import.Replace(text, found =>
            {
                var path = found.Groups["path"];
                if (!path.Success) return found.Value;
                int at = path.Index - found.Index;
                return found.Value[..at] + to(name, path.Value) + found.Value[(at + path.Length)..];
            });
            if (now == text) continue;
            RunJournal.Writing(file);
            File.WriteAllText(file, now);
            changed.Add(name);
        }
        return changed;
    }
}
