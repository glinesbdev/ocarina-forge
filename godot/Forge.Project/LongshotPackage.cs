using System.IO.Compression;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace OcarinaForge.Project;

public static class LongshotPackage
{
    static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    // Keep each JSON file below Longshot's 10,000-operation and 1 MiB limits.
    const int PlacementsPerFile = 1800;
    const string IdPart = @"[a-z0-9](?:[._-]?[a-z0-9])*";

    public sealed record PlacementEdit(ulong Hash, string Field, float[] Value, bool AddsField = false);

    public sealed record PlacementAddition(ulong Hash, string Gyaml, float[] Translate, float[] Rotate, float[] Scale);

    public static bool ValidId(string id)
    {
        var parts = id.Split('/');
        return parts.Length == 2 && parts[0] is not ("longshot" or "system")
            && parts.All(part => part.Length <= 64 && Regex.IsMatch(part, @"\A" + IdPart + @"\z", RegexOptions.CultureInvariant));
    }

    public static string DefaultId(string projectDir)
    {
        string name = Path.GetFileName(Path.TrimEndingDirectorySeparator(projectDir)).ToLowerInvariant();
        string slug = Regex.Replace(name, "[^a-z0-9]+", "-").Trim('-');
        if (slug.Length > 64) slug = slug[..64].TrimEnd('-');
        return "local/" + (slug.Length == 0 ? "ocarina-forge" : slug);
    }

    public static bool Write(string output, string id, string name,
        IReadOnlyDictionary<string, List<PlacementEdit>> banks,
        IReadOnlyDictionary<string, List<PlacementAddition>>? additions = null)
    {
        if (!ValidId(id)) throw new ArgumentException("Use a Longshot mod ID such as local/my-map-mod.");
        if (!Path.GetExtension(output).Equals(".lsmod", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("The mod package must use the .lsmod extension.");
        var changed = banks.Where(pair => pair.Value.Count > 0).Select(pair => pair.Key)
            .Union(additions?.Where(pair => pair.Value.Count > 0).Select(pair => pair.Key) ?? [])
            .Order(StringComparer.Ordinal).ToArray();
        if (changed.Length == 0) return false;
        if (changed.Any(target => !IsBankPath(target))) throw new ArgumentException("Invalid placement bank path.");

        output = Path.GetFullPath(output);
        string staging = Path.Combine(Path.GetDirectoryName(output)!, $".forge-{Guid.NewGuid():N}.tmp");
        try
        {
            using (var file = File.Open(staging, FileMode.CreateNew))
            using (var archive = new ZipArchive(file, ZipArchiveMode.Create))
            {
                Add("mod.json", new { id, name, version = "0.1.0" });
                foreach (string target in changed)
                {
                    var edits = (banks.GetValueOrDefault(target) ?? []).OrderBy(edit => edit.Hash)
                        .ThenBy(edit => edit.Field, StringComparer.Ordinal).Select(edit => (object)new
                        {
                            op = edit.AddsField ? "add" : "set",
                            hash = $"0x{edit.Hash:x16}",
                            path = edit.Field,
                            value = edit.Value,
                        });
                    var newPlacements = (additions?.GetValueOrDefault(target) ?? []).OrderBy(edit => edit.Hash)
                        .Select(edit => (object)new
                        {
                            op = "add",
                            hash = $"0x{edit.Hash:x16}",
                            value = new { edit.Gyaml, edit.Translate, edit.Rotate, edit.Scale },
                        });
                    int part = 0;
                    foreach (var batch in edits.Concat(newPlacements).Chunk(PlacementsPerFile))
                    {
                        string suffix = part == 0 ? "" : $".{part}";
                        part++;
                        Add($"patches/{target}{suffix}.json", new
                        {
                            target,
                            placements = batch,
                        });
                    }
                }
                archive.CreateEntry("romfs/");

                void Add<T>(string path, T value)
                {
                    using var entry = archive.CreateEntry(path).Open();
                    JsonSerializer.Serialize(entry, value, Json);
                }
            }
            File.Move(staging, output, overwrite: true);
            return true;
        }
        finally
        {
            File.Delete(staging);
        }
    }

    public static bool IsBankPath(string path) => path.StartsWith("Banc/", StringComparison.Ordinal)
        && (path.EndsWith(".bcett.byml.zs", StringComparison.Ordinal) || path.EndsWith(".bcett.byml", StringComparison.Ordinal))
        && path.Split('/').All(part => part.Length > 0 && part is not ("." or "..")
            && part.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_'));
}
