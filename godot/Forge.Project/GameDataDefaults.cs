using System.Globalization;
using System.Text.Json;

namespace OcarinaForge.Project;

/// <summary>
/// Writes the starting value of every bool, int, and enum game data flag and the tokens of every flag expression,
/// by the hash of its name, for converted scripts to read.
/// </summary>
public static class GameDataDefaults
{
    const string OutputVersion = "game-data-2";
    public const string ResPath = EventScripts.Folder + "/gamedata.json";

    sealed record Document(Dictionary<string, bool> Bool, Dictionary<string, int> Int,
        Dictionary<string, EnumFlag> Enum, Dictionary<string, List<long[]>> Expression);

    /// <summary>An enum flag's starting value and every value it can take, in order, all as name hashes.</summary>
    sealed record EnumFlag(long Value, long[] Order);

    public static Dictionary<string, ManifestEntry> Export(DumpFolder dump, ManifestDocument? existing,
        string projectDir, List<string> warnings)
    {
        var files = new Dictionary<string, ManifestEntry>(StringComparer.Ordinal);
        string? source = Newest(dump);
        if (source is null)
        {
            warnings.Add("the dump has no GameData/GameDataList, so game flags have no starting values");
            return files;
        }
        string hash = SourceHash.Of(dump, [source], OutputVersion);
        files[ResPath] = new ManifestEntry { Kind = "game-data", Sources = [source], Hash = hash };
        if (ManifestStore.Current(existing, ResPath, hash, projectDir)) return files;

        if (dump.ReadByml(source) is not Dictionary<string, object?> root
            || root.GetValueOrDefault("Data") is not Dictionary<string, object?> data)
            throw new ImportException($"{source} has no Data");
        var document = new Document(
            Section(data, "Bool", row => row.GetValueOrDefault("DefaultValue") is true),
            Section(data, "Int", row => row.GetValueOrDefault("DefaultValue") is int number ? number : 0),
            Section(data, "Enum", row => new EnumFlag(Number(row.GetValueOrDefault("DefaultValue")),
                List(row, "Values").Select(Number).ToArray())),
            Section(data, "BoolExp", row => List(row, "Values").OfType<List<object?>>()
                .Select(token => token.Select(Number).ToArray()).ToList()));
        string path = ProjectPaths.Disk(projectDir, ResPath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        RunJournal.Writing(path);
        File.WriteAllText(path, JsonSerializer.Serialize(document,
            new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase }));
        return files;
    }

    /// <summary><c>GameDataList.Product.&lt;version&gt;.byml</c> with the highest version.</summary>
    /// <summary>The newest list of the game's flags, or null when the dump has none.</summary>
    public static string? Newest(DumpFolder dump) => dump.Files("GameData", "GameDataList.Product.*.byml*")
        .Select(path => (Path: path, Parts: System.IO.Path.GetFileName(path).Split('.')))
        .Where(item => item.Parts.Length > 3 && int.TryParse(item.Parts[2], out _))
        .OrderBy(item => int.Parse(item.Parts[2], CultureInfo.InvariantCulture))
        .Select(item => item.Path).LastOrDefault();

    static List<object?> List(Dictionary<string, object?> row, string name) =>
        row.GetValueOrDefault(name) as List<object?> ?? [];

    static long Number(object? value) => value switch
    {
        int number => number,
        long number => number,
        BymlU32 number => number.Value,
        BymlS64 number => number.Value,
        BymlU64 number => unchecked((long)number.Value),
        _ => 0,
    };

    static Dictionary<string, T> Section<T>(Dictionary<string, object?> data, string name,
        Func<Dictionary<string, object?>, T> read)
    {
        var values = new Dictionary<string, T>(StringComparer.Ordinal);
        if (data.GetValueOrDefault(name) is not List<object?> rows) return values;
        foreach (var row in rows.OfType<Dictionary<string, object?>>())
        {
            if (row.GetValueOrDefault("Hash") is BymlU32 key)
                values[key.Value.ToString(CultureInfo.InvariantCulture)] = read(row);
        }
        return values;
    }
}
