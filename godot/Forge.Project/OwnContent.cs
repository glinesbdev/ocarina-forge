using System.Text;
using System.Text.RegularExpressions;

namespace OcarinaForge.Project;

/// <summary>
/// The author's own content module, with the files it imports, as far as its text tells what it declares. Longshot takes one
/// <c>changeActor</c> an actor a mod, one <c>sound</c> a stream and one <c>alias</c> a path: where both modules have one,
/// the author's stays, and the export has to say so.
/// </summary>
public sealed class OwnContent
{
    readonly string _code;

    OwnContent(string path, string code) => (Path, _code) = (path, code);

    public string Path { get; }

    /// <summary>The author's module of a mod, or null when it has none.</summary>
    public static OwnContent? Of(IReadOnlyList<(string Path, byte[] Data)> files, ModManifest manifest) => manifest.Theirs is not { } path ? null
        : new OwnContent(path, string.Join('\n', Reached(files, path).Select(file => WithoutComments(file.Code))));

    public bool ChangesActors => Regex.IsMatch(_code, @"\bchangeActor\b");

    /// <summary>
    /// Whether the module changes this actor: it uses <c>changeActor</c>, and names the actor other than as what
    /// something is copied from. (A guess from the text: a name put together as the module runs is not seen.)
    /// </summary>
    public bool Changes(string actor) => ChangesActors
        && Regex.IsMatch(_code, $@"(?<!\b(?:from|model)\s*:\s*|\bmodelOf\s*\(\s*)([""'`]){Regex.Escape(actor)}\1");

    /// <summary>Whether the module uses one of Longshot's functions, and has this text.</summary>
    public bool Says(string function, string text) => Regex.IsMatch(_code, $@"\b{function}\b")
        && Regex.IsMatch(_code, $@"([""'`]){Regex.Escape(text)}\1");

    /// <summary>A script of the mod and those it imports by a relative path, each once.</summary>
    public static List<(string Path, string Code)> Reached(IReadOnlyList<(string Path, byte[] Data)> files, string start)
    {
        var reached = new List<(string Path, string Code)>();
        var next = new Queue<string>([start]);
        while (next.TryDequeue(out string? path))
        {
            if (reached.Any(file => file.Path == path) || files.LastOrDefault(file => file.Path == path).Data is not { } data) continue;
            string code = Encoding.UTF8.GetString(data);
            reached.Add((path, code));
            foreach (Match import in Regex.Matches(WithoutComments(code), @"\b(?:from|import)\s*([""'])(\.\.?/[^""'\n]+)\1"))
                if (Resolve(name => files.Any(file => file.Path == name), path, import.Groups[2].Value) is { } found) next.Enqueue(found);
        }
        return reached;
    }

    /// <summary>
    /// The file a relative import names. The older forms load too: <c>./x.js</c> can be ./x.ts or ./x.tsx, and <c>./x</c>
    /// any of the four (Longshot's <c>find_module</c>).
    /// </summary>
    internal static string? Resolve(Func<string, bool> has, string from, string import)
    {
        var parts = from.Split('/')[..^1].ToList();
        foreach (string part in import.Split('/'))
            if (part == ".." && parts.Count > 0) parts.RemoveAt(parts.Count - 1);
            else if (part is not ("." or ".." or "")) parts.Add(part);
        string path = string.Join('/', parts), stem = path[..^System.IO.Path.GetExtension(path).Length];
        string[] names = System.IO.Path.GetExtension(path) switch
        {
            ".js" => [path, stem + ".ts", stem + ".tsx"],
            ".mjs" => [path, stem + ".mts"],
            "" => [path, path + ".ts", path + ".tsx", path + ".js", path + ".mjs"],
            _ => [path],
        };
        return names.FirstOrDefault(has);
    }

    /// <summary>The import that reaches one file of the mod from another.</summary>
    public static string Import(string from, string to) => $"import \"{Relative(from, to)}\";";

    internal static string Relative(string from, string to)
    {
        string[] at = from.Split('/')[..^1], path = to.Split('/');
        int same = 0;
        while (same < at.Length && same < path.Length - 1 && at[same] == path[same]) same++;
        string up = string.Concat(Enumerable.Repeat("../", at.Length - same));
        return (up.Length == 0 ? "./" : up) + string.Join('/', path[same..]);
    }

    /// <summary>Code without its comments. (Texts are passed over first, as one can hold <c>//</c>.)</summary>
    static string WithoutComments(string code) => Regex.Replace(code,
        @"(""(?:\\.|[^""\\\n])*""|'(?:\\.|[^'\\\n])*'|`(?:\\.|[^`\\])*`)|//[^\n]*|/\*.*?\*/", found => found.Groups[1].Value, RegexOptions.Singleline);
}
