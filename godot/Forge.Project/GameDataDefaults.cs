using System.Globalization;
using System.Text.Json;

namespace OcarinaForge.Project;

/// <summary>
/// Writes the starting value of every bool and int game data flag, by the hash of its name, for converted scripts
/// to read.
/// </summary>
public static class GameDataDefaults
{
    const string OutputVersion = "game-data-1";
    public const string ResPath = EventScripts.Folder + "/gamedata.json";

    sealed record Document(Dictionary<string, bool> Bool, Dictionary<string, int> Int);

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
            Section(data, "Bool", value => value is true),
            Section(data, "Int", value => value is int number ? number : 0));
        string path = ProjectPaths.Disk(projectDir, ResPath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(document,
            new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase }));
        return files;
    }

    /// <summary><c>GameDataList.Product.&lt;version&gt;.byml</c> with the highest version.</summary>
    static string? Newest(DumpFolder dump) => dump.Files("GameData", "GameDataList.Product.*.byml*")
        .Select(path => (Path: path, Parts: System.IO.Path.GetFileName(path).Split('.')))
        .Where(item => item.Parts.Length > 3 && int.TryParse(item.Parts[2], out _))
        .OrderBy(item => int.Parse(item.Parts[2], CultureInfo.InvariantCulture))
        .Select(item => item.Path).LastOrDefault();

    static Dictionary<string, T> Section<T>(Dictionary<string, object?> data, string name, Func<object?, T> read)
    {
        var values = new Dictionary<string, T>(StringComparer.Ordinal);
        if (data.GetValueOrDefault(name) is not List<object?> rows) return values;
        foreach (var row in rows.OfType<Dictionary<string, object?>>())
        {
            if (row.GetValueOrDefault("Hash") is BymlU32 key)
                values[key.Value.ToString(CultureInfo.InvariantCulture)] = read(row.GetValueOrDefault("DefaultValue"));
        }
        return values;
    }
}
