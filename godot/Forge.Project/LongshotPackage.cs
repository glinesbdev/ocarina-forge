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
    /// <summary>Lists the patch files Forge wrote into a mod folder, so a later export replaces those and nothing else.</summary>
    public const string Marker = ".ocarina-forge.json";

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

    /// <summary>The folder Longshot reads an installed mod from: <c>mods/&lt;owner&gt;/&lt;name&gt;</c>.</summary>
    public static string ModFolder(string modsDir, string id) =>
        Path.Combine([Path.GetFullPath(modsDir), .. id.Split('/')]);

    /// <summary>The <c>mods</c> folder of the game folder that holds the dump, when there is one.</summary>
    public static string? FindModsFolder(string dump)
    {
        if (string.IsNullOrWhiteSpace(dump)) return null;
        string root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(dump));
        if (Path.GetFileName(root).Equals("romfs", StringComparison.OrdinalIgnoreCase))
            root = Path.GetDirectoryName(root) ?? root;
        string mods = Path.Combine(root, "mods");
        return Directory.Exists(mods) ? mods : null;
    }

    /// <summary>Writes the mod as a folder Longshot loads in place. Returns false when there is nothing to write.</summary>
    /// <param name="patches">Patches made elsewhere, such as the changed text, by their path in the mod.</param>
    public static bool WriteFolder(string modsDir, string id, string name,
        IReadOnlyDictionary<string, List<PlacementEdit>> banks,
        IReadOnlyDictionary<string, List<PlacementAddition>>? additions = null,
        IReadOnlyList<(string Path, byte[] Data)>? patches = null)
    {
        if (!ValidId(id)) throw new ArgumentException("Use a Longshot mod ID such as local/my-map-mod.");
        // Longshot refuses a nested mod folder that does not end in its ID, so the ID goes directly under mods.
        modsDir = Path.TrimEndingDirectorySeparator(Path.GetFullPath(modsDir));
        if (!Path.GetFileName(modsDir).Equals("mods", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException($"Choose Longshot's mods folder. This folder is not named mods: {modsDir}");
        var files = Files(id, name, banks, additions, patches);
        if (files.Count == 0) return false;

        string folder = ModFolder(modsDir, id);
        string marker = Path.Combine(folder, Marker);
        if (!File.Exists(marker) && Directory.Exists(folder) && Directory.EnumerateFileSystemEntries(folder).Any())
            throw new InvalidOperationException(
                $"{folder} holds a mod that Forge did not export. Move or delete that folder, or use another mod ID.");
        string[] previous = File.Exists(marker)
            ? JsonSerializer.Deserialize<string[]>(File.ReadAllBytes(marker)) ?? [] : [];
        string[] current = files.Select(file => file.Path).Where(path => path != "mod.json").ToArray();

        Directory.CreateDirectory(folder);
        // Record both sets first, so an interrupted export can still be replaced.
        Replace(marker, JsonSerializer.SerializeToUtf8Bytes(previous.Union(current).ToArray(), Json));
        // Longshot applies a folder mod's patches only when the folder also has romfs.
        Directory.CreateDirectory(Path.Combine(folder, "romfs"));
        foreach (var (path, data) in files)
        {
            string target = Path.Combine(folder, path);
            // The manifest is the user's to edit once it exists.
            if (path == "mod.json" && File.Exists(target)) continue;
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            Replace(target, data);
        }
        string patchRoot = Path.Combine(folder, "patches") + Path.DirectorySeparatorChar;
        foreach (string stale in previous.Except(current))
        {
            string target = Path.GetFullPath(Path.Combine(folder, stale));
            if (target.StartsWith(patchRoot, StringComparison.Ordinal) && File.Exists(target)) File.Delete(target);
        }
        Replace(marker, JsonSerializer.SerializeToUtf8Bytes(current, Json));
        return true;

        static void Replace(string path, byte[] data)
        {
            string staging = path + ".forge-tmp";
            File.WriteAllBytes(staging, data);
            File.Move(staging, path, overwrite: true);
        }
    }

    /// <summary>Writes the same mod as one <c>.lsmod</c> file. Returns false when there is nothing to write.</summary>
    public static bool Write(string output, string id, string name,
        IReadOnlyDictionary<string, List<PlacementEdit>> banks,
        IReadOnlyDictionary<string, List<PlacementAddition>>? additions = null,
        IReadOnlyList<(string Path, byte[] Data)>? patches = null)
    {
        if (!ValidId(id)) throw new ArgumentException("Use a Longshot mod ID such as local/my-map-mod.");
        if (!Path.GetExtension(output).Equals(".lsmod", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("The mod package must use the .lsmod extension.");
        var files = Files(id, name, banks, additions, patches);
        if (files.Count == 0) return false;

        output = Path.GetFullPath(output);
        string staging = Path.Combine(Path.GetDirectoryName(output)!, $".forge-{Guid.NewGuid():N}.tmp");
        try
        {
            using (var file = File.Open(staging, FileMode.CreateNew))
            using (var archive = new ZipArchive(file, ZipArchiveMode.Create))
            {
                foreach (var (path, data) in files)
                {
                    using var entry = archive.CreateEntry(path).Open();
                    entry.Write(data);
                }
                archive.CreateEntry("romfs/");
            }
            File.Move(staging, output, overwrite: true);
            return true;
        }
        finally
        {
            File.Delete(staging);
        }
    }

    /// <summary>The manifest and patch files of a mod, or nothing when no bank changed.</summary>
    static List<(string Path, byte[] Data)> Files(string id, string name,
        IReadOnlyDictionary<string, List<PlacementEdit>> banks,
        IReadOnlyDictionary<string, List<PlacementAddition>>? additions,
        IReadOnlyList<(string Path, byte[] Data)>? patches)
    {
        var files = new List<(string Path, byte[] Data)>();
        var changed = banks.Where(pair => pair.Value.Count > 0).Select(pair => pair.Key)
            .Union(additions?.Where(pair => pair.Value.Count > 0).Select(pair => pair.Key) ?? [])
            .Order(StringComparer.Ordinal).ToArray();
        if (changed.Length == 0 && patches is not { Count: > 0 }) return files;
        if (changed.Any(target => !IsBankPath(target))) throw new ArgumentException("Invalid placement bank path.");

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
        files.AddRange(patches ?? []);
        return files;

        void Add<T>(string path, T value) => files.Add((path, JsonSerializer.SerializeToUtf8Bytes(value, Json)));
    }

    public static bool IsBankPath(string path) => path.StartsWith("Banc/", StringComparison.Ordinal)
        && (path.EndsWith(".bcett.byml.zs", StringComparison.Ordinal) || path.EndsWith(".bcett.byml", StringComparison.Ordinal))
        && path.Split('/').All(part => part.Length > 0 && part is not ("." or "..")
            && part.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_'));
}
