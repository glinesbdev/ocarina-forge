using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace OcarinaForge.Project;

public static class LongshotPackage
{
    static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    // Keep each JSON file below Longshot's 10,000-operation and 1 MiB limits.
    const int PlacementsPerFile = 1800, FileBytes = 900_000;
    const string IdPart = @"[a-z0-9](?:[._-]?[a-z0-9])*";
    /// <summary>Lists the patch files Forge wrote into a mod folder, so a later export replaces those and nothing else.</summary>
    public const string Marker = ".ocarina-forge.json";

    /// <param name="AddsField">The placement has no such field yet.</param>
    /// <param name="Index">
    /// The placement's place in its file's <c>Actors</c> list, which current Longshot needs to add a field.
    /// </param>
    public sealed record PlacementEdit(ulong Hash, string Field, float[] Value, bool AddsField = false, int Index = -1);

    /// <param name="Parameters">The actor's own settings, its <c>Dynamic</c> values.</param>
    public sealed record PlacementAddition(ulong Hash, string Gyaml, float[] Translate, float[] Rotate, float[] Scale,
        IReadOnlyDictionary<string, object?>? Parameters = null);

    public enum ValueChange { Set, Add, Remove }

    /// <summary>A value inside a placement, by its path below it, such as <c>Dynamic/IconType</c>.</summary>
    /// <param name="Index">The placement's place in its file's <c>Actors</c> list, needed to add or remove a value.</param>
    public sealed record ValueEdit(ulong Hash, string Path, ValueChange Change, object? Value = null, int Index = -1);

    /// <summary>A placement made to follow a rail of its file, or linked to another placement of it.</summary>
    public sealed record PlacementLink(ulong Hash, ulong To, bool Rail);

    /// <param name="Rail">The whole rail: its <c>Points</c> and other values, without its hash.</param>
    /// <param name="Replaces">The rail is one of the game's, changed.</param>
    public sealed record RailEdit(ulong Hash, IReadOnlyDictionary<string, object?> Rail, bool Replaces);

    /// <summary>What a mod changes in a map's file besides moving and adding actors.</summary>
    public sealed class BankChanges
    {
        public List<ulong> Removals { get; } = [];
        public List<ValueEdit> Values { get; } = [];
        public List<PlacementLink> Links { get; } = [];
        public List<RailEdit> Rails { get; } = [];
        public bool Any => Removals.Count + Values.Count + Links.Count + Rails.Count > 0;
    }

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
    /// <param name="notes">Gets a line for anything the user should know about the manifest.</param>
    public static bool WriteFolder(string modsDir, string id, string name,
        IReadOnlyDictionary<string, List<PlacementEdit>> banks,
        IReadOnlyDictionary<string, List<PlacementAddition>>? additions = null,
        IReadOnlyList<(string Path, byte[] Data)>? patches = null, ICollection<string>? notes = null,
        IReadOnlyDictionary<string, BankChanges>? changes = null, ModManifest? manifest = null)
    {
        if (!ValidId(id)) throw new ArgumentException("Use a Longshot mod ID such as local/my-map-mod.");
        // Longshot refuses a nested mod folder that does not end in its ID, so the ID goes directly under mods.
        modsDir = Path.TrimEndingDirectorySeparator(Path.GetFullPath(modsDir));
        if (!Path.GetFileName(modsDir).Equals("mods", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException($"Choose Longshot's mods folder. This folder is not named mods: {modsDir}");
        string format = LongshotManifest.For(modsDir);
        var files = Files(format, id, name, banks, additions, changes, patches, notes, manifest);
        if (files.Count == 0) return false;

        string folder = ModFolder(modsDir, id);
        string marker = Path.Combine(folder, Marker);
        if (!File.Exists(marker) && Directory.Exists(folder) && Directory.EnumerateFileSystemEntries(folder).Any())
            throw new InvalidOperationException(
                $"{folder} holds a mod that Forge did not export. Move or delete that folder, or use another mod ID.");
        string[] previous = File.Exists(marker)
            ? JsonSerializer.Deserialize<string[]>(File.ReadAllBytes(marker)) ?? [] : [];
        string[] current = files.Select(file => file.Path).Where(path => path != format).ToArray();
        string? written = previous.FirstOrDefault(entry => entry.StartsWith(ManifestEntry, StringComparison.Ordinal));
        previous = previous.Where(entry => !entry.StartsWith(ManifestEntry, StringComparison.Ordinal)).ToArray();

        Directory.CreateDirectory(folder);
        // Record both sets first, so an interrupted export can still be replaced.
        Record(previous.Union(current), written);
        // Longshot applies a folder mod's patches only when the folder also has romfs.
        Directory.CreateDirectory(Path.Combine(folder, "romfs"));
        foreach (var (path, data) in files)
        {
            if (path == format)
            {
                written = WriteManifest(folder, format, data, written, manifest, notes);
                continue;
            }
            string target = Path.Combine(folder, path);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            Replace(target, data);
        }
        string inside = Path.GetFullPath(folder) + Path.DirectorySeparatorChar;
        foreach (string stale in previous.Except(current))
        {
            // Only a file Forge wrote is on the list, and none outside the mod is touched.
            string target = Path.GetFullPath(Path.Combine(folder, stale));
            if (!target.StartsWith(inside, StringComparison.Ordinal) || !File.Exists(target)
                || stale is LongshotManifest.Toml or LongshotManifest.Json or Marker) continue;
            File.Delete(target);
            // A folder left empty would still say the mod has such files.
            for (string? parent = Path.GetDirectoryName(target);
                parent is not null && parent.StartsWith(inside, StringComparison.Ordinal)
                    && !parent.Equals(inside + "romfs", StringComparison.Ordinal)
                    && !Directory.EnumerateFileSystemEntries(parent).Any();
                parent = Path.GetDirectoryName(parent)) Directory.Delete(parent);
        }
        Record(current, written);
        return true;

        void Record(IEnumerable<string> paths, string? manifestHash) => Replace(marker,
            JsonSerializer.SerializeToUtf8Bytes(
                manifestHash is null ? paths.ToArray() : paths.Append(manifestHash).ToArray(), Json));
    }

    /// <summary>
    /// Writes a mod's manifest. One that is there is replaced only while it is as Forge wrote it: an edited one is the
    /// user's, and keeps what they put in it.
    /// </summary>
    /// <param name="written">The marker's record of the manifest Forge last wrote, or null.</param>
    /// <returns>The record to keep.</returns>
    static string? WriteManifest(string folder, string format, byte[] data, string? written, ModManifest? needs,
        ICollection<string>? notes)
    {
        string toml = Path.Combine(folder, LongshotManifest.Toml), json = Path.Combine(folder, LongshotManifest.Json);
        string file = Path.Combine(folder, format);
        if (File.Exists(file))
        {
            byte[] had = File.ReadAllBytes(file);
            if (written == Fingerprint(had))
            {
                Replace(file, data);
                return Fingerprint(data);
            }
            if (!had.AsSpan().SequenceEqual(data) && needs is not null
                && (needs.Own is not null || needs.Permissions.Count > 0))
                notes?.Add($"{file} was edited, so Forge left it. " + (needs.Own is not null
                    ? $"Your {format} in the project's mod folder is not copied over it."
                    : $"It needs permissions {string.Join(", ", needs.Permissions)}"
                        + (needs.Content is null ? "." : $" and content = \"{needs.Content}\".")));
            return written;
        }
        if (format == LongshotManifest.Json)
        {
            if (File.Exists(toml))
            {
                notes?.Add($"{folder} has a mod.toml, which Longshot builds from before profiles do not read. "
                    + "Forge left it as it is, so that build shows the mod without its name.");
                return written;
            }
            Replace(json, data);
            return Fingerprint(data);
        }
        if (!File.Exists(json))
        {
            Replace(toml, data);
            return Fingerprint(data);
        }
        // An export from before Forge wrote mod.toml.
        if (LongshotManifest.FromJson(File.ReadAllBytes(json)) is not { } converted)
        {
            notes?.Add($"{json} cannot be read, so Forge did not turn it into a mod.toml. Longshot does not read "
                + "mod.json: it loads the changes without the mod's name, ID, and version.");
            return written;
        }
        Replace(toml, converted);
        // Kept under a name no build reads, since some refuse a mod holding both manifests.
        File.Move(json, json + ".bak", overwrite: true);
        notes?.Add($"{folder}: mod.json is now mod.toml, which this Longshot reads. The old file is mod.json.bak.");
        // The converted file holds what the user had, so it is theirs.
        return null;
    }

    const string ManifestEntry = "manifest:";

    static string Fingerprint(byte[] data) =>
        ManifestEntry + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(data)).ToLowerInvariant();

    static void Replace(string path, byte[] data)
    {
        string staging = path + ".forge-tmp";
        File.WriteAllBytes(staging, data);
        File.Move(staging, path, overwrite: true);
    }

    /// <summary>Writes the same mod as one <c>.lsmod</c> file. Returns false when there is nothing to write.</summary>
    public static bool Write(string output, string id, string name,
        IReadOnlyDictionary<string, List<PlacementEdit>> banks,
        IReadOnlyDictionary<string, List<PlacementAddition>>? additions = null,
        IReadOnlyList<(string Path, byte[] Data)>? patches = null, ICollection<string>? notes = null,
        IReadOnlyDictionary<string, BankChanges>? changes = null, ModManifest? manifest = null)
    {
        if (!ValidId(id)) throw new ArgumentException("Use a Longshot mod ID such as local/my-map-mod.");
        if (!Path.GetExtension(output).Equals(".lsmod", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("The mod package must use the .lsmod extension.");
        // Only current builds are known to apply a package's patches, so a package is made for them.
        var files = Files(LongshotManifest.Toml, id, name, banks, additions, changes, patches, notes, manifest);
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

    /// <summary>The manifest and patch files of a mod, or nothing when there is no change.</summary>
    /// <remarks>
    /// Longshot applies a mod's patches of one file in the order of their names. The names here put new rails first,
    /// then the values added by an actor's position, the other changes, what needs those, and removals last.
    /// </remarks>
    static List<(string Path, byte[] Data)> Files(string format, string id, string name,
        IReadOnlyDictionary<string, List<PlacementEdit>> banks,
        IReadOnlyDictionary<string, List<PlacementAddition>>? additions,
        IReadOnlyDictionary<string, BankChanges>? changes,
        IReadOnlyList<(string Path, byte[] Data)>? patches, ICollection<string>? notes, ModManifest? manifest)
    {
        var files = new List<(string Path, byte[] Data)>();
        var changed = banks.Where(pair => pair.Value.Count > 0).Select(pair => pair.Key)
            .Union(additions?.Where(pair => pair.Value.Count > 0).Select(pair => pair.Key) ?? [])
            .Union(changes?.Where(pair => pair.Value.Any).Select(pair => pair.Key) ?? [])
            .Order(StringComparer.Ordinal).ToArray();
        if (changed.Any(target => !IsBankPath(target))) throw new ArgumentException("Invalid placement bank path.");

        // Builds from before profiles add a field to a placement by its hash. Current ones only add whole
        // placements that way, and refuse the file otherwise, so a field is added by the placement's position.
        bool byPosition = format == LongshotManifest.Toml;
        int fields = 0, parameters = 0, links = 0, rails = 0;
        foreach (string target in changed)
        {
            var other = changes?.GetValueOrDefault(target) ?? new BankChanges();
            var removed = other.Removals.ToHashSet();
            var positioned = new List<JsonNode>();
            var main = new List<JsonNode>();
            var later = new List<JsonNode>();
            var newRails = new List<JsonNode[]>();

            foreach (var edit in (banks.GetValueOrDefault(target) ?? []).Where(edit => !removed.Contains(edit.Hash))
                .OrderBy(edit => edit.Hash).ThenBy(edit => edit.Field, StringComparer.Ordinal))
            {
                if (edit.AddsField && byPosition)
                {
                    positioned.Add(Operation(("op", "add"), ("path", $"Actors/{Position(edit.Index)}/{edit.Field}"),
                        ("value", PatchValues.Json(edit.Value))));
                    fields++;
                }
                else
                {
                    main.Add(Operation(("op", edit.AddsField ? "add" : "set"), ("hash", Hex(edit.Hash)),
                        ("path", edit.Field), ("value", JsonSerializer.SerializeToNode(edit.Value))));
                }
            }
            foreach (var edit in other.Values.Where(edit => !removed.Contains(edit.Hash))
                .OrderBy(edit => edit.Hash).ThenBy(edit => edit.Path, StringComparer.Ordinal))
            {
                string? type = PatchValues.NamedType(edit.Value);
                if (edit.Change == ValueChange.Set)
                {
                    var set = Operation(("op", "set"), ("hash", Hex(edit.Hash)), ("path", edit.Path),
                        ("value", PatchValues.Json(edit.Value)));
                    if (type is not null) set["type"] = type;
                    main.Add(set);
                    // A list or dictionary is replaced whole, with the types its JSON looks like.
                    if (type is null) Retype(edit.Hash, edit.Path, edit.Value);
                }
                else if (edit.Change == ValueChange.Remove)
                {
                    // No placement op takes a value out, so it goes by the placement's position.
                    positioned.Add(Operation(("op", "remove"), ("path", $"Actors/{Position(edit.Index)}/{edit.Path}")));
                    parameters++;
                }
                else if (byPosition)
                {
                    var add = Operation(("op", "add"), ("path", $"Actors/{Position(edit.Index)}/{edit.Path}"),
                        ("value", PatchValues.Json(edit.Value)));
                    if (type is not null) add["type"] = type;
                    positioned.Add(add);
                    if (type is null) Retype(edit.Hash, edit.Path, edit.Value);
                    parameters++;
                }
                else
                {
                    main.Add(Operation(("op", "add"), ("hash", Hex(edit.Hash)), ("path", edit.Path),
                        ("value", PatchValues.Json(edit.Value))));
                    Retype(edit.Hash, edit.Path, edit.Value);
                }
            }
            foreach (var placement in (additions?.GetValueOrDefault(target) ?? []).OrderBy(edit => edit.Hash))
            {
                var value = new JsonObject
                {
                    ["Gyaml"] = placement.Gyaml,
                    ["Translate"] = JsonSerializer.SerializeToNode(placement.Translate),
                    ["Rotate"] = JsonSerializer.SerializeToNode(placement.Rotate),
                    ["Scale"] = JsonSerializer.SerializeToNode(placement.Scale),
                };
                if (placement.Parameters is { Count: > 0 } own)
                {
                    value["Dynamic"] = PatchValues.Json(own);
                    Retype(placement.Hash, "Dynamic", own);
                }
                main.Add(Operation(("op", "add"), ("hash", Hex(placement.Hash)), ("value", value)));
            }
            if (format == LongshotManifest.Json)
            {
                links += other.Links.Count;
                rails += other.Rails.Count;
            }
            else
            {
                foreach (var rail in other.Rails.OrderBy(rail => rail.Hash))
                {
                    var group = new List<JsonNode>();
                    if (rail.Replaces) group.Add(Operation(("op", "remove"), ("hash", Hex(rail.Hash))));
                    group.Add(Operation(("op", "add"), ("hash", Hex(rail.Hash)), ("value", PatchValues.Json(rail.Rail))));
                    // Longshot types a new rail's points itself. Other large numbers in it need their type named.
                    group.AddRange(PatchValues.Retypes("", rail.Rail).Select(found => (JsonNode)Operation(
                        ("op", "set"), ("hash", Hex(rail.Hash)), ("path", found.Path[1..]),
                        ("value", PatchValues.Json(found.Value)), ("type", found.Type))));
                    newRails.Add([.. group]);
                }
                foreach (var link in other.Links.Where(link => !removed.Contains(link.Hash))
                    .OrderBy(link => link.Hash).ThenBy(link => link.To))
                    later.Add(Operation(("op", "set"), ("hash", Hex(link.Hash)),
                        (link.Rail ? "rail" : "link", Hex(link.To))));
            }

            Add(".0rails", "rails", newRails);
            Add(".fields", "ops", positioned.Select(Single));
            Add("", "placements", main.Select(Single));
            Add(".later", "placements", later.Select(Single));
            Add(".remove", "placements",
                removed.Order().Select(hash => Single(Operation(("op", "remove"), ("hash", Hex(hash))))));

            void Retype(ulong hash, string path, object? value)
            {
                foreach (var found in PatchValues.Retypes(path, value))
                    later.Add(Operation(("op", "set"), ("hash", Hex(hash)), ("path", found.Path),
                        ("value", PatchValues.Json(found.Value)), ("type", found.Type)));
            }

            void Add(string kind, string key, IEnumerable<JsonNode[]> groups)
            {
                int part = 0;
                foreach (var batch in Batches(groups))
                {
                    string suffix = part == 0 ? "" : $".{part}";
                    part++;
                    var file = new JsonObject { ["target"] = target, [key] = new JsonArray(batch.ToArray()) };
                    files.Add(($"patches/{target}{kind}{suffix}.json",
                        JsonSerializer.SerializeToUtf8Bytes(file, Json)));
                }
            }
        }

        const string moved = " A mod that removes actors from the same map, higher in the list, would move it to "
            + "another actor.";
        if (fields > 0)
            notes?.Add($"{fields} scale or rotation value{(fields == 1 ? " is" : "s are")} added by the "
                + "actor's position in the map's list, because this Longshot cannot add one by the actor's ID." + moved);
        if (parameters > 0)
            notes?.Add($"{parameters} actor parameter{(parameters == 1 ? " is" : "s are")} added or removed by the "
                + "actor's position in the map's list, because Longshot cannot do that by the actor's ID." + moved);
        if (links + rails > 0)
            notes?.Add($"{links} actor links and {rails} rails are not exported: the Longshot that reads this "
                + "mods folder has no patch for them. Export to a profile's mods folder of a current build.");

        if (files.Count == 0 && patches is not { Count: > 0 } && manifest?.Own is null) return files;
        files.Insert(0, (format, manifest?.Own ?? LongshotManifest.New(format, id, name, manifest)));
        files.AddRange(patches ?? []);
        return files;

        static int Position(int index) => index >= 0 ? index
            : throw new ArgumentException("A placement that gains or loses a value has no position in its file.");
    }

    static string Hex(ulong hash) => $"0x{hash:x16}";

    static JsonObject Operation(params (string Key, JsonNode? Value)[] fields) =>
        new(fields.Select(field => KeyValuePair.Create(field.Key, field.Value)));

    static JsonNode[] Single(JsonNode op) => [op];

    /// <summary>Splits ops into files within Longshot's limits. A group stays in one file.</summary>
    static IEnumerable<List<JsonNode>> Batches(IEnumerable<JsonNode[]> groups)
    {
        var batch = new List<JsonNode>();
        int bytes = 0;
        foreach (var group in groups)
        {
            // An op is written two levels deeper in its file than on its own.
            int size = group.Sum(op => JsonSerializer.SerializeToUtf8Bytes(op, Json) is var text
                ? text.Length + 4 * text.Count(c => c == (byte)'\n') + 8 : 0);
            if (batch.Count > 0 && (batch.Count + group.Length > PlacementsPerFile || bytes + size > FileBytes))
            {
                yield return batch;
                batch = [];
                bytes = 0;
            }
            batch.AddRange(group);
            bytes += size;
        }
        if (batch.Count > 0) yield return batch;
    }

    public static bool IsBankPath(string path) => path.StartsWith("Banc/", StringComparison.Ordinal)
        && (path.EndsWith(".bcett.byml.zs", StringComparison.Ordinal) || path.EndsWith(".bcett.byml", StringComparison.Ordinal))
        && path.Split('/').All(part => part.Length > 0 && part is not ("." or "..")
            && part.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_'));
}
