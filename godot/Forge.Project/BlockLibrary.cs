using System.Text.Json;
using System.Text.Json.Nodes;

namespace OcarinaForge.Project;

/// <summary>
/// The user's own library of functions made of blocks, kept for them and not for one mod (<c>blocks-library.json</c> beside the
/// builder's settings). A function is copied both ways, with the functions it runs: the mod never needs the library, and a
/// change in one place does not change the other.
/// </summary>
public static class BlockLibrary
{
    /// <summary>Names another file as the library (the tests').</summary>
    public const string Variable = "OCARINA_FORGE_BLOCK_LIBRARY";

    public static string DefaultPath => Environment.GetEnvironmentVariable(Variable) is { Length: > 0 } set ? set
        : System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.DoNotVerify),
            "OcarinaForge", "blocks-library.json");

    /// <summary>The library's functions, by name; none when there is no library yet.</summary>
    public static List<BlockRow> Read(string? path = null) =>
        [.. Blocks.FunctionsOf(Blocks.ReadFile(path ?? DefaultPath, "Your library of functions").Rows)
            .OrderBy(row => row.When.Arg, StringComparer.OrdinalIgnoreCase)];

    /// <summary>Keeps a function of the mod and those it runs, in place of the library's of the same names. Gives the names kept.</summary>
    public static List<string> Keep(IReadOnlyList<BlockRow> rows, string name, string? path = null)
    {
        var function = Blocks.FunctionOf(rows, name) ?? throw new InvalidOperationException($"There is no function called {name}.");
        if (Blocks.AllProblems(rows)[rows.ToList().IndexOf(function)].Count > 0)
            throw new InvalidOperationException($"{name} is not complete: fix what its card says, then keep it.");
        List<BlockRow> kept = [function, .. Blocks.FunctionsRun(function.Then, rows)];
        var library = Read(path);
        library.RemoveAll(row => Blocks.FunctionOf(kept, row.When.Arg) is not null);
        Write([.. library, .. kept], path);
        return [.. kept.Select(row => row.When.Arg.Trim())];
    }

    /// <summary>
    /// The functions to add to a mod for it to have one of the library's: that one and those it runs, without those the mod
    /// has already. Refused when the mod has another function of one of the names.
    /// </summary>
    public static List<BlockRow> ToAdd(IReadOnlyList<BlockRow> rows, string name, string? path = null)
    {
        var library = Read(path);
        var function = Blocks.FunctionOf(library, name) ?? throw new InvalidOperationException($"Your library has no function called {name}.");
        var add = new List<BlockRow>();
        foreach (var row in new[] { function }.Concat(Blocks.FunctionsRun(function.Then, library)))
        {
            if (Blocks.FunctionOf(rows, row.When.Arg) is not { } there) { add.Add(row); continue; }
            if (Blocks.Serialize([there]) != Blocks.Serialize([row]))
                throw new InvalidOperationException($"This mod has another function called {there.When.Arg.Trim()}: rename it first, then add {name}.");
        }
        if (add.Count == 0) throw new InvalidOperationException($"This mod has {name} already.");
        return add;
    }

    /// <summary>Takes a function out of the library. The mods that have it keep theirs.</summary>
    public static void Remove(string name, string? path = null)
    {
        var library = Read(path);
        var function = Blocks.FunctionOf(library, name) ?? throw new InvalidOperationException($"Your library has no function called {name}.");
        if (library.FirstOrDefault(row => row != function && Blocks.FunctionsRun(row.Then, library).Contains(function)) is { } user)
            throw new InvalidOperationException($"{user.When.Arg.Trim()} in your library runs {name}: take that one out first.");
        library.Remove(function);
        Write(library, path);
    }

    static void Write(List<BlockRow> functions, string? path)
    {
        string file = path ?? DefaultPath;
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(file))!);
        var node = JsonNode.Parse(Blocks.Serialize(functions))!;
        var made = new JsonObject { ["format"] = Blocks.Format, ["rows"] = node["rows"]!.DeepClone() };
        // (written whole beside it, then put in its place, so a write that stops half way loses nothing)
        string next = file + ".new";
        File.WriteAllText(next, made.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        File.Move(next, file, overwrite: true);
    }
}
