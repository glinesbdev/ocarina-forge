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
    /// <param name="SrtHash">
    /// The placement's <c>SRTHash</c>, written when the map's baked collision has a row for it that holds the same.
    /// </param>
    /// <param name="Extra">The placement's other values, such as its <c>Links</c> and <c>Presence</c>.</param>
    public sealed record PlacementAddition(ulong Hash, string Gyaml, float[] Translate, float[] Rotate, float[] Scale,
        IReadOnlyDictionary<string, object?>? Parameters = null, uint? SrtHash = null,
        IReadOnlyDictionary<string, object?>? Extra = null);

    /// <summary>A logic group a mod adds to a map's file.</summary>
    /// <param name="Module">Its logic module's name, to speak of it by.</param>
    /// <param name="Group">The whole group: its <c>Hash</c>, <c>Logic</c>, <c>References</c>, and other values.</param>
    /// <param name="Creates">The file has no list of groups yet.</param>
    public sealed record GroupAddition(ulong Hash, string Module, IReadOnlyDictionary<string, object?> Group,
        bool Creates = false);

    /// <summary>
    /// A list of placements a mod adds to a map's file, to <c>SimultaneousGroups</c> or <c>FarDeleteGroups</c>.
    /// </summary>
    /// <param name="Creates">The file has no such list of lists yet.</param>
    public sealed record ListAddition(string Key, IReadOnlyList<ulong> Members, bool Creates = false);

    /// <summary>What a map's file has of <c>PhiveHeader/PlacementGroups</c> before a group is added to it.</summary>
    public enum GroupHeader { List, NoList, None }

    /// <summary>
    /// A placement group a mod adds to a map's file, to <c>PhiveHeader/PlacementGroups</c>: placements the game moves or
    /// keeps together, such as the Well's water that lowers when its flag is set. Its rows of <c>PlgGdTable</c> are the
    /// game flags that drive it.
    /// </summary>
    /// <param name="Guid">Its <c>GroupGUID</c>, which its members' <c>Phive/Placement</c> and its rows name.</param>
    /// <param name="Group">The whole entry.</param>
    /// <param name="Index">Its place in the file's list once added. A list item is added at its place, not at the end,
    /// so that the values whose type JSON cannot say (a <c>ParentGroupGUID</c> of 0) can be set by their path.</param>
    /// <param name="Header">What the file has of the list before it.</param>
    /// <param name="RowIndex">The place of its first row in the file's <c>PlgGdTable</c> once added.</param>
    /// <param name="CreatesRows">The file has no <c>PlgGdTable</c> before its rows.</param>
    /// <param name="Source">The map it was copied from, such as <c>BottomOfTheWell</c>, or empty.</param>
    /// <param name="SourceGuid">Its <c>GroupGUID</c> there, which the map's water boxes name for the water it moves.</param>
    /// <param name="Offset">How far it was moved from there, in metres.</param>
    public sealed record PlacementGroupAddition(ulong Guid, IReadOnlyDictionary<string, object?> Group,
        IReadOnlyList<IReadOnlyDictionary<string, object?>> Rows, IReadOnlyList<ulong> Members, int Index,
        GroupHeader Header, int RowIndex, bool CreatesRows, string Source = "", ulong SourceGuid = 0,
        double[]? Offset = null);

    public enum ValueChange { Set, Add, Remove }

    /// <summary>A value inside a placement, by its path below it, such as <c>Dynamic/IconType</c>.</summary>
    /// <param name="Index">The placement's place in its file's <c>Actors</c> list, needed to add or remove a value.</param>
    public sealed record ValueEdit(ulong Hash, string Path, ValueChange Change, object? Value = null, int Index = -1);

    /// <summary>A placement made to follow a rail of its file, or linked to another placement of it.</summary>
    public sealed record PlacementLink(ulong Hash, ulong To, bool Rail);

    /// <param name="Rail">The whole rail: its <c>Points</c> and other values, without its hash.</param>
    /// <param name="Replaces">The rail is one of the game's, changed.</param>
    public sealed record RailEdit(ulong Hash, IReadOnlyDictionary<string, object?> Rail, bool Replaces);

    /// <summary>
    /// An actor taken out of the game that has collision baked into its map. Removing it would leave that collision
    /// behind, so the mod gives it a condition that is never met, and the game leaves out both.
    /// </summary>
    /// <param name="Index">The placement's place in its file's <c>Actors</c> list.</param>
    /// <param name="Conditional">The game already gives the placement a condition, which the mod replaces.</param>
    /// <param name="FlagList">The game's list of flags, which gains the one that is never set.</param>
    public sealed record HiddenPlacement(ulong Hash, int Index, bool Conditional, string FlagList);

    /// <summary>What a mod changes in a map's file besides moving and adding actors.</summary>
    public sealed class BankChanges
    {
        public List<ulong> Removals { get; } = [];
        public List<HiddenPlacement> Hidden { get; } = [];
        public List<ValueEdit> Values { get; } = [];
        public List<PlacementLink> Links { get; } = [];
        public List<RailEdit> Rails { get; } = [];
        public List<GroupAddition> Groups { get; } = [];
        public List<ListAddition> Lists { get; } = [];
        public List<PlacementGroupAddition> PlacementGroups { get; } = [];
        public int Count => Removals.Count + Hidden.Count + Values.Count + Links.Count + Rails.Count + Groups.Count
            + Lists.Count + PlacementGroups.Count;
        public bool Any => Count > 0;
    }

    public static bool ValidId(string id)
    {
        var parts = id.Split('/');
        return parts.Length == 2 && parts[0] is not ("longshot" or "system")
            && parts.All(part => part.Length <= 64 && Regex.IsMatch(part, @"\A" + IdPart + @"\z", RegexOptions.CultureInvariant));
    }

    /// <summary>
    /// An ID made of the project's folder. It also names the flags and events Forge makes for a project, some of which are in
    /// saves, so it does not follow the ID the mod is exported under: that is <see cref="ExportOptions.ModId"/>.
    /// </summary>
    public static string DefaultId(string projectDir)
    {
        string name = Path.GetFileName(Path.TrimEndingDirectorySeparator(projectDir)).ToLowerInvariant();
        string slug = Regex.Replace(name, "[^a-z0-9]+", "-").Trim('-');
        if (slug.Length > 64) slug = slug[..64].TrimEnd('-');
        return "local/" + (slug.Length == 0 ? "ocarina-forge" : slug);
    }

    /// <summary>
    /// The folder a mod goes in. A current Longshot's profile can list a mod added by hand only as <c>mods/&lt;name&gt;</c>,
    /// so one deeper would load but could not be switched on. Builds from before profiles take
    /// <c>mods/&lt;owner&gt;/&lt;name&gt;</c>.
    /// </summary>
    public static string ModFolder(string modsDir, string id) => LongshotManifest.For(modsDir) == LongshotManifest.Toml
        ? Path.Combine(Path.GetFullPath(modsDir), id.Split('/')[^1])
        : OwnerFolder(modsDir, id);

    static string OwnerFolder(string modsDir, string id) =>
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

    /// <summary>What an export did to the files in the mod's folder.</summary>
    public sealed class FileCount
    {
        /// <summary>The files that were new or had other bytes.</summary>
        public int Written { get; internal set; }
        /// <summary>The files left alone, as they were already what the export makes.</summary>
        public int Same { get; internal set; }
        /// <summary>The files of an earlier export the mod no longer has.</summary>
        public int Removed { get; internal set; }

        /// <summary>The count, as a sentence.</summary>
        public override string ToString()
        {
            string removed = Removed == 0 ? "" : $"{Removed} no longer needed {(Removed == 1 ? "was" : "were")} removed";
            if (Written == 0) return Removed == 0 ? $"Nothing changed: all {Same} files were up to date." : $"No file was written, and {removed}.";
            return $"{Written} of {Written + Same} files {(Written == 1 ? "was" : "were")} new or changed{(removed.Length == 0 ? "" : ", and " + removed)}.";
        }
    }

    /// <summary>
    /// Writes the mod as a folder Longshot loads in place. A file that already has the right bytes is not written again.
    /// Returns false when there is nothing to write.
    /// </summary>
    /// <param name="patches">Patches made elsewhere, such as the changed text, by their path in the mod.</param>
    /// <param name="notes">Gets a line for anything the user should know about the manifest.</param>
    /// <param name="version">The version in the manifest Forge writes.</param>
    /// <param name="count">Gets how many files were written, left alone and removed.</param>
    public static bool WriteFolder(string modsDir, string id, string name,
        IReadOnlyDictionary<string, List<PlacementEdit>> banks,
        IReadOnlyDictionary<string, List<PlacementAddition>>? additions = null,
        IReadOnlyList<(string Path, byte[] Data)>? patches = null, ICollection<string>? notes = null,
        IReadOnlyDictionary<string, BankChanges>? changes = null, ModManifest? manifest = null,
        string version = LongshotManifest.FirstVersion, FileCount? count = null)
    {
        if (!ValidId(id)) throw new ArgumentException("Use a Longshot mod ID such as local/my-map-mod.");
        count ??= new FileCount();
        // Longshot refuses a nested mod folder that does not end in its ID, so a mod goes directly under mods.
        modsDir = Path.TrimEndingDirectorySeparator(Path.GetFullPath(modsDir));
        if (!Path.GetFileName(modsDir).Equals("mods", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException($"Choose Longshot's mods folder. This folder is not named mods: {modsDir}");
        string format = LongshotManifest.For(modsDir);
        var files = Files(format, id, name, banks, additions, changes, patches, notes, manifest, version);
        if (files.Count == 0) return false;
        if (manifest is not null) manifest = Asking(manifest, format, files);

        string folder = ModFolder(modsDir, id);
        MoveEarlier(OwnerFolder(modsDir, id), folder, notes);
        string marker = Path.Combine(folder, Marker);
        if (!File.Exists(marker) && Directory.Exists(folder) && Directory.EnumerateFileSystemEntries(folder).Any())
            throw new InvalidOperationException(
                $"{folder} holds a mod that Forge did not export. Move or delete that folder, or use another mod ID.");
        // Two IDs can share a name, and so a folder. (The author's own manifest has the mod's ID, whatever it is exported as.)
        string real = manifest?.IdOr(id) ?? id;
        if (File.Exists(marker) && FolderId(folder) is { } held && held != id && held != real)
            throw new InvalidOperationException(
                $"{folder} holds the mod {held}. Use a mod ID with another name, or move that folder.");
        string[] previous = File.Exists(marker)
            ? JsonSerializer.Deserialize<string[]>(File.ReadAllBytes(marker)) ?? [] : [];
        string[] current = files.Select(file => file.Path).Where(path => path != format).ToArray();
        string? written = previous.FirstOrDefault(entry => entry.StartsWith(ManifestEntry, StringComparison.Ordinal));
        previous = previous.Where(entry => !entry.StartsWith(ManifestEntry, StringComparison.Ordinal)).ToArray();

        Directory.CreateDirectory(folder);
        // A RomFS file the user put in the exported mod themselves is not Forge's to replace or to remove.
        var kept = files.Where(file => file.Path.StartsWith("romfs/", StringComparison.Ordinal)
                && !previous.Contains(file.Path) && File.Exists(Path.Combine(folder, file.Path))
                && !File.ReadAllBytes(Path.Combine(folder, file.Path)).AsSpan().SequenceEqual(file.Data))
            .Select(file => file.Path).ToHashSet(StringComparer.Ordinal);
        foreach (string path in kept.Order(StringComparer.Ordinal))
            notes?.Add($"{Path.Combine(folder, path)} is not a file Forge wrote, so it was left as it is.");
        current = current.Where(path => !kept.Contains(path)).ToArray();
        // Record both sets first, so an interrupted export can still be replaced.
        Record(previous.Union(current), written);
        // Longshot applies a folder mod's patches only when the folder also has romfs.
        Directory.CreateDirectory(Path.Combine(folder, "romfs"));
        foreach (var (path, data) in files.Where(file => !kept.Contains(file.Path)))
        {
            if (path == format)
            {
                string own = Path.Combine(folder, format);
                byte[]? had = File.Exists(own) ? File.ReadAllBytes(own) : null;
                written = WriteManifest(folder, format, data, written, manifest, notes);
                if (File.Exists(own)) Tell(had is null || !File.ReadAllBytes(own).AsSpan().SequenceEqual(had));
                continue;
            }
            string target = Path.Combine(folder, path);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            Tell(Replace(target, data));
        }
        string inside = Path.GetFullPath(folder) + Path.DirectorySeparatorChar;
        foreach (string stale in previous.Except(current))
        {
            // Only a file Forge wrote is on the list, and none outside the mod is touched.
            string target = Path.GetFullPath(Path.Combine(folder, stale));
            if (!target.StartsWith(inside, StringComparison.Ordinal) || !File.Exists(target)
                || stale is LongshotManifest.Toml or LongshotManifest.Json or Marker) continue;
            File.Delete(target);
            count.Removed++;
            // A folder left empty would still say the mod has such files.
            for (string? parent = Path.GetDirectoryName(target);
                parent is not null && parent.StartsWith(inside, StringComparison.Ordinal)
                    && !parent.Equals(inside + "romfs", StringComparison.Ordinal)
                    && !Directory.EnumerateFileSystemEntries(parent).Any();
                parent = Path.GetDirectoryName(parent)) Directory.Delete(parent);
        }
        // The content module an earlier export wrote for tree changes (it started with this line) is gone with them.
        string oldModule = Path.Combine(folder, ModOverlay.ContentModule.Replace('/', Path.DirectorySeparatorChar));
        if (!current.Contains(ModOverlay.ContentModule) && File.Exists(oldModule)
            && File.ReadLines(oldModule).FirstOrDefault() == "// Written by Ocarina Forge from the files of mod/characters.")
        {
            File.Delete(oldModule);
            count.Removed++;
            notes?.Add($"{oldModule} was written by an earlier export for changes to actors, so it is removed.");
        }
        Record(current, written);
        foreach (string other in Twins(modsDir, folder, real))
            notes?.Add($"{other} is an earlier export of this mod, and {folder} is used now. Delete the earlier folder: "
                + "Longshot takes only one of two mods with the same ID.");
        if (Unlisted(modsDir, folder))
            notes?.Add($"{id} is new to this profile. Some Longshot builds, 816d23549 among them, do not save a switch "
                + "made in the game for a mod the profile does not list yet: if the mod is off again after a restart, "
                + "switch it on from the launcher.");
        return true;

        void Tell(bool changed)
        {
            if (changed) count.Written++;
            else count.Same++;
        }

        void Record(IEnumerable<string> paths, string? manifestHash) => Replace(marker,
            JsonSerializer.SerializeToUtf8Bytes(
                manifestHash is null ? paths.ToArray() : paths.Append(manifestHash).ToArray(), Json));
    }

    /// <summary>The other folders beside a mod's that Forge exported under the same ID.</summary>
    static IEnumerable<string> Twins(string modsDir, string folder, string id) => Directory.EnumerateDirectories(modsDir)
        .Where(other => !other.Equals(folder, StringComparison.OrdinalIgnoreCase) && File.Exists(Path.Combine(other, Marker)) && FolderId(other) == id)
        .Order(StringComparer.Ordinal);

    /// <summary>Moves a mod an earlier export put two folders deep to where it can be switched on.</summary>
    static void MoveEarlier(string earlier, string folder, ICollection<string>? notes)
    {
        if (earlier == folder || !File.Exists(Path.Combine(earlier, Marker))) return;
        if (Directory.Exists(folder))
        {
            notes?.Add($"{earlier} is an earlier export of this mod, and {folder} is used now. Delete the earlier "
                + "folder: Longshot takes only one of two mods with the same ID.");
            return;
        }
        Directory.Move(earlier, folder);
        string owner = Path.GetDirectoryName(earlier)!;
        if (!Directory.EnumerateFileSystemEntries(owner).Any()) Directory.Delete(owner);
        notes?.Add($"Moved the mod from {earlier} to {folder}, where a current Longshot can switch it on.");
    }

    /// <summary>The ID a mod folder's manifest names, or null when there is none to read.</summary>
    static string? FolderId(string folder)
    {
        foreach (var (name, pattern) in new[]
        {
            (LongshotManifest.Toml, @"(?m)^\s*id\s*=\s*[""']([^""']+)[""']"),
            (LongshotManifest.Json, @"""id""\s*:\s*""([^""]+)"""),
        })
        {
            string file = Path.Combine(folder, name);
            if (File.Exists(file) && Regex.Match(File.ReadAllText(file), pattern) is { Success: true } found)
                return found.Groups[1].Value;
        }
        return null;
    }

    /// <summary>Whether the mods folder is a profile's and its list does not name this mod's folder.</summary>
    static bool Unlisted(string modsDir, string folder)
    {
        string list = Path.Combine(Path.GetDirectoryName(modsDir)!, "profile.json");
        if (!File.Exists(list)) return false;
        try
        {
            using var profile = JsonDocument.Parse(File.ReadAllBytes(list));
            string path = "mods/" + Path.GetFileName(folder);
            return !(profile.RootElement.TryGetProperty("mods", out var mods) && mods.ValueKind == JsonValueKind.Array
                && mods.EnumerateArray().Any(mod => mod.ValueKind == JsonValueKind.Object
                    && mod.TryGetProperty("path", out var named) && named.ValueKind == JsonValueKind.String
                    && named.GetString() == path));
        }
        catch (JsonException)
        {
            return false;
        }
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
            // An earlier export named Forge's content module for tree changes, which no longer exists.
            if (needs?.Content is null && LongshotManifest.WithoutForgeContent(had, ModOverlay.ContentModule) is { } cleaned)
            {
                Replace(file, cleaned);
                notes?.Add($"{file} named {ModOverlay.ContentModule} and the content.add permission, which an earlier "
                    + "export wrote for changes to actors. Both are taken out.");
                return written;
            }
            if (!had.AsSpan().SequenceEqual(data) && needs is not null
                && (needs.Own is not null || needs.Permissions.Count > 0 || needs.Longshot is { Words.Length: > 0 }))
                notes?.Add($"{file} was edited, so Forge left it. " + (needs.Own is not null
                    ? $"Your {format} in the project's mod folder is not copied over it{Lacks(needs)}."
                    : "It needs " + string.Join(", and ", new[]
                    {
                        needs.Permissions.Count == 0 ? "" : $"permissions {string.Join(", ", needs.Permissions)}",
                        needs.Content is null ? "" : $"content = \"{needs.Content}\"",
                        needs.Longshot?.Words ?? "",
                    }.Where(text => text.Length > 0)) + "."));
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

    /// <summary>What Forge's parts would have had put in the mod's copy of the author's own manifest.</summary>
    static string Lacks(ModManifest needs)
    {
        var added = new List<string>();
        needs.OwnRead?.With(needs, added);
        return added.Count == 0 ? "" : $", and Forge's parts need it to have {string.Join("; ", added)}";
    }

    const string ManifestEntry = "manifest:";

    static string Fingerprint(byte[] data) =>
        ManifestEntry + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(data)).ToLowerInvariant();

    /// <summary>
    /// Puts these bytes in a file, by way of another so that it is never half written. One that has them already is left
    /// alone, its time with it, so that Longshot and backups see only what changed.
    /// </summary>
    /// <returns>Whether the file was written.</returns>
    static bool Replace(string path, byte[] data)
    {
        if (new FileInfo(path) is { Exists: true } had && had.Length == data.Length && File.ReadAllBytes(path).AsSpan().SequenceEqual(data)) return false;
        string staging = path + ".forge-tmp";
        File.WriteAllBytes(staging, data);
        File.Move(staging, path, overwrite: true);
        return true;
    }

    /// <summary>Writes the same mod as one <c>.lsmod</c> file. Returns false when there is nothing to write.</summary>
    public static bool Write(string output, string id, string name,
        IReadOnlyDictionary<string, List<PlacementEdit>> banks,
        IReadOnlyDictionary<string, List<PlacementAddition>>? additions = null,
        IReadOnlyList<(string Path, byte[] Data)>? patches = null, ICollection<string>? notes = null,
        IReadOnlyDictionary<string, BankChanges>? changes = null, ModManifest? manifest = null,
        string version = LongshotManifest.FirstVersion)
    {
        if (!ValidId(id)) throw new ArgumentException("Use a Longshot mod ID such as local/my-map-mod.");
        if (!Path.GetExtension(output).Equals(".lsmod", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("The mod package must use the .lsmod extension.");
        // Only current builds are known to apply a package's patches, so a package is made for them.
        var files = Files(LongshotManifest.Toml, id, name, banks, additions, changes, patches, notes, manifest, version);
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
        IReadOnlyList<(string Path, byte[] Data)>? patches, ICollection<string>? notes, ModManifest? manifest, string version)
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
        int fields = 0, parameters = 0, links = 0, rails = 0, groups = 0, hidden = 0, positionHidden = 0, walls = 0;
        var flagLists = new SortedSet<string>(StringComparer.Ordinal);
        // A flag nothing sets, named for this mod.
        string never = $"Forge.{id.Replace('/', '.')}.NeverSet";
        foreach (string target in changed)
        {
            var other = changes?.GetValueOrDefault(target) ?? new BankChanges();
            var removed = other.Removals.ToHashSet();
            // Builds from before profiles are not known to leave out the collision of a hidden actor.
            var hide = byPosition ? other.Hidden.DistinctBy(item => item.Hash).OrderBy(item => item.Hash).ToArray() : [];
            if (!byPosition)
            {
                foreach (var item in other.Hidden) removed.Add(item.Hash);
                walls += other.Hidden.Count;
            }
            // An actor the mod takes out keeps no other change.
            var gone = removed.Concat(hide.Select(item => item.Hash)).ToHashSet();
            var positioned = new List<JsonNode>();
            var main = new List<JsonNode>();
            var later = new List<JsonNode>();
            var newRails = new List<JsonNode[]>();
            foreach (var item in hide)
            {
                if (item.Conditional)
                {
                    main.Add(Operation(("op", "set"), ("hash", Hex(item.Hash)), ("path", "Presence/FlagName"),
                        ("value", never)));
                    main.Add(Operation(("op", "set"), ("hash", Hex(item.Hash)), ("path", "Presence/IsNegation"),
                        ("value", false)));
                }
                else
                {
                    var presence = new JsonObject
                    {
                        ["FlagName"] = never, ["IsCheckLazy"] = false, ["IsNegation"] = false,
                    };
                    positioned.Add(Operation(("op", "add"), ("path", $"Actors/{Position(item.Index)}/Presence"),
                        ("value", presence)));
                    positionHidden++;
                }
                flagLists.Add(item.FlagList);
                hidden++;
            }

            foreach (var edit in (banks.GetValueOrDefault(target) ?? []).Where(edit => !gone.Contains(edit.Hash))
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
            foreach (var edit in other.Values.Where(edit => !gone.Contains(edit.Hash))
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
                if (placement.SrtHash is { } srt) value["SRTHash"] = srt;
                if (placement.Parameters is { Count: > 0 } own)
                {
                    value["Dynamic"] = PatchValues.Json(own);
                    Retype(placement.Hash, "Dynamic", own);
                }
                foreach (var (key, item) in placement.Extra ?? new Dictionary<string, object?>())
                {
                    value[key] = PatchValues.Json(item);
                    Retype(placement.Hash, key, item);
                }
                main.Add(Operation(("op", "add"), ("hash", Hex(placement.Hash)), ("value", value)));
            }
            var grouped = new List<JsonNode>();
            if (format == LongshotManifest.Json)
            {
                links += other.Links.Count;
                rails += other.Rails.Count;
                groups += other.Groups.Count + other.PlacementGroups.Count;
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
                foreach (var link in other.Links.Where(link => !gone.Contains(link.Hash))
                    .OrderBy(link => link.Hash).ThenBy(link => link.To))
                    later.Add(Operation(("op", "set"), ("hash", Hex(link.Hash)),
                        (link.Rail ? "rail" : "link", Hex(link.To))));
                // No patch is for groups, so they go in as items of the file's list.
                foreach (var group in other.Groups.OrderByDescending(group => group.Creates).ThenBy(group => group.Hash))
                    grouped.Add(group.Creates
                        ? Operation(("op", "add"), ("path", "AiGroups"),
                            ("value", new JsonArray(PatchValues.Json(group.Group))))
                        : Operation(("op", "add"), ("path", "AiGroups/-"), ("value", PatchValues.Json(group.Group))));
                foreach (var list in other.Lists.OrderByDescending(list => list.Creates)
                    .ThenBy(list => list.Key, StringComparer.Ordinal).ThenBy(list => list.Members.FirstOrDefault()))
                {
                    var members = new JsonArray(list.Members.Select(member => (JsonNode?)JsonValue.Create(member))
                        .ToArray());
                    grouped.Add(list.Creates
                        ? Operation(("op", "add"), ("path", list.Key), ("value", new JsonArray(members)))
                        : Operation(("op", "add"), ("path", $"{list.Key}/-"), ("value", members)));
                }
                // In the order they were made: the first in a file makes the lists it lacks.
                foreach (var group in other.PlacementGroups)
                {
                    string at = $"PhiveHeader/PlacementGroups/{group.Index}";
                    grouped.Add(group.Header switch
                    {
                        GroupHeader.None => Operation(("op", "add"), ("path", "PhiveHeader"), ("value", new JsonObject
                        {
                            ["PlacementGroups"] = new JsonArray(PatchValues.Json(group.Group)),
                        })),
                        GroupHeader.NoList => Operation(("op", "add"), ("path", "PhiveHeader/PlacementGroups"),
                            ("value", new JsonArray(PatchValues.Json(group.Group)))),
                        _ => Operation(("op", "add"), ("path", at), ("value", PatchValues.Json(group.Group))),
                    });
                    Typed(at, group.Group);
                    for (int row = 0; row < group.Rows.Count; row++)
                    {
                        string place = $"PlgGdTable/{group.RowIndex + row}";
                        grouped.Add(group.CreatesRows && row == 0
                            ? Operation(("op", "add"), ("path", "PlgGdTable"),
                                ("value", new JsonArray(PatchValues.Json(group.Rows[row]))))
                            : Operation(("op", "add"), ("path", place), ("value", PatchValues.Json(group.Rows[row]))));
                        Typed(place, group.Rows[row]);
                    }
                }

                void Typed(string path, object? value)
                {
                    foreach (var found in PatchValues.Retypes(path, value))
                        grouped.Add(Operation(("op", "set"), ("path", found.Path),
                            ("value", PatchValues.Json(found.Value)), ("type", found.Type)));
                }
            }

            Add(".0rails", "rails", newRails);
            Add(".fields", "ops", positioned.Select(Single));
            Add(".groups", "ops", grouped.Select(Single));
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

        int part = 0;
        foreach (string list in flagLists)
        {
            var flags = new JsonObject
            {
                ["target"] = list,
                ["flags"] = new JsonArray(Operation(("op", "add"), ("name", never), ("kind", "bool"))),
            };
            files.Add(($"patches/forge-hidden{(part++ == 0 ? "" : $".{part}")}.json",
                JsonSerializer.SerializeToUtf8Bytes(flags, Json)));
        }

        const string moved = " A mod that removes actors from the same map, higher in the list, would move it to "
            + "another actor.";
        if (hidden > 0)
            notes?.Add($"{hidden} deleted actor{(hidden == 1 ? " has" : "s have")} collision baked into the map, so "
                + $"the mod hides {(hidden == 1 ? "it" : "them")} instead of removing "
                + $"{(hidden == 1 ? "it" : "them")}, which takes the collision away too."
                + (positionHidden > 0 ? " Hiding goes by the actor's position in the map's list." + moved : ""));
        if (walls > 0)
            notes?.Add($"{walls} removed actor{(walls == 1 ? " has" : "s have")} collision baked into the map, which "
                + "stays: the player will hit an invisible wall there. Export to a profile's mods folder of a current build "
                + "to hide such actors instead.");
        if (fields > 0)
            notes?.Add($"{fields} scale or rotation value{(fields == 1 ? " is" : "s are")} added by the "
                + "actor's position in the map's list, because this Longshot cannot add one by the actor's ID." + moved);
        if (parameters > 0)
            notes?.Add($"{parameters} actor setting{(parameters == 1 ? " is" : "s are")} added or removed by the "
                + "actor's position in the map's list, because Longshot cannot do that by the actor's ID." + moved);
        if (links + rails > 0)
            notes?.Add($"{links} actor links and {rails} rails are not exported: the Longshot that reads this "
                + "mods folder has no patch for them. Export to a profile's mods folder of a current build.");
        if (groups > 0)
            notes?.Add($"{groups} logic group{(groups == 1 ? " is" : "s are")} not exported: Forge adds them only to a "
                + "mod for a current Longshot build.");

        if (files.Count == 0 && patches is not { Count: > 0 } && manifest?.Own is null) return files;
        manifest = Asking(manifest, format, files.Concat(patches ?? []));
        if (manifest.OwnRead is { Problem: null } theirs)
        {
            var added = new List<string>();
            theirs.With(new(Longshot: manifest.Longshot), added);
            if (added.Count > 0) notes?.Add($"{OwnManifest.Shown}: the mod's copy also says which Longshot it needs: {string.Join("; ", added)}. Your own file is not changed.");
            if (theirs.Older(manifest.Longshot!) is { } older)
                notes?.Add($"{OwnManifest.Shown} says {older}. Forge leaves it as you wrote it, so an older Longshot starts the mod without what it cannot do.");
        }
        files.Insert(0, (format, manifest.OwnRead?.With(manifest) ?? manifest.Own ?? LongshotManifest.New(format, id, name, manifest, version)));
        files.AddRange(patches ?? []);
        OwnEvents.JoinGroups(files);
        return files;

        static int Position(int index) => index >= 0 ? index
            : throw new ArgumentException("A placement that gains or loses a value has no position in its file.");
    }

    /// <summary>The manifest with what the mod's files need of Longshot, which one from before <c>mod.toml</c> is not asked.</summary>
    static ModManifest Asking(ModManifest? manifest, string format, IEnumerable<(string Path, byte[] Data)> files) =>
        (manifest ?? new()) with { Longshot = format == LongshotManifest.Toml ? LongshotNeeds.Of(files, manifest?.Requires) : LongshotNeeds.None };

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
