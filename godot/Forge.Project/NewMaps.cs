using System.Globalization;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace OcarinaForge.Project;

/// <summary>A map of the user's in <c>.ocarina/project.json</c>, made from one of the game's.</summary>
public sealed class NewMapEntry
{
    /// <summary>Its name in the game's map table, which every file of it carries, such as <c>Zz01_ForgeWoods_Adult</c>.</summary>
    [JsonPropertyName("name")]
    public string Name { get; set; } = "";

    /// <summary>What the user called it.</summary>
    [JsonPropertyName("label")]
    public string Label { get; set; } = "";

    /// <summary>The game's map it is made from.</summary>
    [JsonPropertyName("from")]
    public string From { get; set; } = "";

    /// <summary><c>copy</c> for a copy of the map, or <c>blank</c> for a map with only what the user places.</summary>
    [JsonPropertyName("kind")]
    public string Kind { get; set; } = NewMaps.Copy;

    /// <summary>
    /// The dungeon it belongs to, by the name of one of the game's dungeon files (see <see cref="NewMaps.Dungeons"/>),
    /// or null to keep its source map's. Its small keys, map, compass and boss key count toward that dungeon.
    /// </summary>
    [JsonPropertyName("dungeon")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Dungeon { get; set; }

    /// <summary>
    /// The map is a place of its own, named on the Game texts page (<see cref="NewMapSource.Place"/>), rather than its
    /// source's. Left out when false.
    /// </summary>
    [JsonPropertyName("place")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Place { get; set; }

    [JsonIgnore]
    public bool Blank => Kind == NewMaps.BlankKind;

    /// <summary>Its own place's name, <see cref="NewMapSource.PlaceName"/>, used whether or not it is on.</summary>
    [JsonIgnore]
    public string PlaceName => NewMapSource.PlaceOfName(Name);

    public NewMapSource Source() => new(Name, From, Blank, Dungeon, Place);
}

/// <summary>A game map with no terrain, which a blank map can be made from.</summary>
/// <param name="Look">What it looks like, for the user to choose by: its sky, light, fog and sound stay.</param>
public sealed record MapShell(string From, string Look);

/// <summary>
/// New maps: a copy of one of the game's maps, or a blank map made from a map that has no terrain. The game knows a
/// map by a row of its map table, and a save records its map by the row's place in that table, which is sorted. A new
/// map's name therefore sorts after every map the game has and every new map made before it, so that no save made
/// earlier finds another map in its place. <c>docs/features/new-maps.md</c>, "New maps", has the rest.
/// </summary>
public static class NewMaps
{
    public const string Copy = "copy", BlankKind = "blank";

    /// <summary>Every new map's name starts with this, which sorts after every map of the game's.</summary>
    public const string Prefix = "Zz";

    /// <summary>
    /// The maps a blank map can be made from: their parameter files, with their parents, name no terrain (checked on
    /// the dump, 2026-12-09). Not the Dream World stages, which are entered by sleeping in a bed.
    /// </summary>
    public static readonly IReadOnlyList<MapShell> Shells =
    [
        new("Market_Child", "Town, outdoors, by day (the Market as a child)"),
        new("Market_Adult", "Ruined town, outdoors, dark (the Market as an adult)"),
        new("ForestTemple", "Forest Temple, indoors"),
        new("WaterTemple", "Water Temple, indoors"),
        new("ShadowTemple", "Shadow Temple, indoors"),
        new("InsideTheDekuTree", "Inside the Deku Tree"),
        new("InsideJabuJabuBelly", "Inside Jabu-Jabu's Belly"),
        new("GanonCastle", "Ganon's Castle, indoors"),
        new("InsideGanonCastle", "Inside Ganon's Castle"),
    ];

    /// <summary>
    /// Whether a copy can be made of the map: not a Dream World stage (a boss or enemy stage, its hub or its rooms),
    /// which is entered by sleeping in a bed and is black through a door, and not a cutscene's.
    /// </summary>
    public static bool Copyable(string map) => !map.EndsWith("Stage", StringComparison.Ordinal)
        && map is not ("EnemyMuseum" or "BossRushIntervalRoom") && !map.StartsWith("Demo_", StringComparison.Ordinal)
        && !map.StartsWith(Prefix, StringComparison.Ordinal);

    /// <summary>The project's dump, serving the project's new maps too.</summary>
    public static DumpFolder Open(ProjectRequest request) =>
        DumpFolder.Open(request.Dump).WithNewMaps(request.NewMaps.Select(entry => entry.Source()));

    /// <summary>
    /// The project's new maps by the names the game has them under, each with words to show beside it
    /// (<c>Forge Woods · child · yours</c>), for a list that also holds the game's maps.
    /// </summary>
    public static IReadOnlyList<(string Name, string Note)> Named(ProjectRequest request) =>
        [.. request.NewMaps.Select(entry =>
        {
            string age = entry.Name.EndsWith("_Child", StringComparison.Ordinal) ? " · child"
                : entry.Name.EndsWith("_Adult", StringComparison.Ordinal) ? " · adult" : "";
            return (entry.Name, $"{(entry.Label.Length > 0 ? entry.Label : entry.Name)}{age} · yours");
        })];

    /// <summary>The shells the dump has.</summary>
    public static IReadOnlyList<MapShell> ShellsIn(DumpFolder dump)
    {
        var maps = GameMapTable.Names(dump).ToHashSet(StringComparer.Ordinal);
        return [.. Shells.Where(shell => maps.Contains(shell.From))];
    }

    /// <summary>
    /// The name a new map gets: <c>Zz</c>, a number one more than the project's last new map's, the label in letters
    /// and digits, and the source's age (<c>_Child</c> or <c>_Adult</c>) when it has one, as map names do.
    /// </summary>
    /// <param name="deleted">The names of new maps deleted from the project, whose numbers stay used.</param>
    public static string NameFor(string label, string from, IEnumerable<NewMapEntry> existing,
        IEnumerable<string>? deleted = null)
    {
        int number = existing.Select(entry => entry.Name).Concat(deleted ?? [])
            .Select(name => Regex.Match(name, @"\AZz(\d+)_"))
            .Where(match => match.Success).Select(match => int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture))
            .DefaultIfEmpty(0).Max() + 1;
        // Child and Adult are left out of the label: the age is the map name's last part alone.
        var words = Regex.Matches(label, "[A-Za-z0-9]+").Select(match => match.Value)
            .Where(word => word is not ("Child" or "Adult" or "child" or "adult"))
            .Select(word => char.ToUpperInvariant(word[0]) + word[1..]);
        string stem = string.Concat(words);
        if (stem.Length == 0) throw new InvalidOperationException("Give the map a name with a letter or a digit in it.");
        if (stem.Length > 40) stem = stem[..40];
        string? age = from.Split('_').LastOrDefault(token => token is "Child" or "Adult");
        return $"{Prefix}{number:00}_{stem}" + (age is null ? "" : "_" + age);
    }

    /// <summary>
    /// Adds a new map to the project's request and returns it with its static placement file, which the import reads
    /// next. Throws when the map cannot be made.
    /// </summary>
    /// <param name="blank">A blank map, from one of <see cref="Shells"/>; otherwise a copy of the map.</param>
    public static (NewMapEntry Entry, string Bank) Add(string projectDir, string label, string from, bool blank)
    {
        var request = ManifestStore.LoadRequest(projectDir);
        var game = DumpFolder.Open(request.Dump);
        var maps = GameMapTable.Names(game).ToHashSet(StringComparer.Ordinal);
        if (!maps.Contains(from)) throw new InvalidOperationException($"The game has no map named {from}.");
        if (blank && !Shells.Any(shell => shell.From == from))
            throw new InvalidOperationException($"{from} has terrain, so a blank map cannot be made from it.");
        if (!blank && !Copyable(from))
            throw new InvalidOperationException($"{from} cannot be copied: it is a Dream World stage, a cutscene's "
                + "map, or a new map, none of which can be entered through an exit.");

        var entry = new NewMapEntry
        {
            Name = NameFor(label, from, request.NewMaps, request.DeletedNewMaps), Label = label.Trim(), From = from,
            Kind = blank ? BlankKind : Copy,
        };
        // The table is sorted and saves count its rows: a new map's row has to be the last.
        string? after = maps.Concat(request.NewMaps.Select(item => item.Name))
            .FirstOrDefault(name => string.CompareOrdinal(name, entry.Name) >= 0);
        if (after is not null)
            throw new InvalidOperationException($"{entry.Name} would sort before {after} in the game's map table, "
                + "which would make saves made in the maps after it load as another map.");

        var dump = game.WithNewMaps([.. request.NewMaps.Select(item => item.Source()), entry.Source()]);
        string bank = dump.NewMapBanks(entry.Source()).OrderByDescending(path => path.Contains("_Static.", StringComparison.Ordinal))
            .FirstOrDefault() ?? throw new InvalidOperationException($"{from} has no placement file to make a map from.");
        request.NewMaps.Add(entry);
        ManifestStore.SaveRequest(projectDir, request);
        return (entry, bank);
    }

    /// <summary>
    /// The dungeon the game counts for and has no map of: a new map that belongs to it has keys, a map, a compass and a boss key of its own.
    /// Seen in the game (2026-12-31): keys taken there open its doors, and no other dungeon's are fewer. There is one, so every new map that
    /// is its own, of any mod, shares it. Shown as <see cref="OwnDungeonWord"/>, never by this name.
    /// </summary>
    public const string OwnDungeon = "FinalBattleField", OwnDungeonWord = "Its own";

    /// <summary>What a list says under <see cref="OwnDungeonWord"/>.</summary>
    public const string OwnDungeonNote = "One map, or the maps of one dungeon, can have it, and only one mod at a time: another mod with its own dungeon would share these keys.";

    /// <summary>What a dungeon is called on screen.</summary>
    public static string DungeonWord(string dungeon) => dungeon == OwnDungeon ? OwnDungeonWord : dungeon;

    /// <summary>
    /// The dungeons a new map can belong to: the rows of the game's dungeon table whose keys count toward a dungeon
    /// (those with a <c>TargetGameData</c>), with their files, by name, such as <c>BottomOfTheWell</c>. Gerudo Fortress's
    /// is <c>GerudoFortress_Adult</c>.
    /// </summary>
    public static IReadOnlyList<string> Dungeons(DumpFolder dump) =>
        [.. DungeonTable.WithKeys(dump).Where(name => dump.Exists(NewMapSource.DungeonFile(name)))];

    /// <summary>
    /// The dungeon a game map belongs to: the name of the dungeon file its parameter file names, looked up through
    /// its parents (<c>$parent</c>) as the game does, or null when it belongs to none.
    /// </summary>
    public static string? DungeonOf(DumpFolder dump, string map)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        string? current = map;
        while (current is not null && seen.Add(current))
        {
            string path = $"Banc/GameBancParam/{current}.game__banc__GameBancParam.bgyml";
            if (!dump.Exists(path) || dump.ReadByml(path) is not Dictionary<string, object?> param) return null;
            if (param.GetValueOrDefault("DungeonParam") is string named)
                return named[(named.LastIndexOf('/') + 1)..].Split('.')[0];
            // A parent is named as Work/Banc/GameBancParam/<map>.game__banc__GameBancParam.gyml.
            current = param.GetValueOrDefault("$parent") is string parent
                ? parent[(parent.LastIndexOf('/') + 1)..].Split('.')[0] : null;
        }
        return null;
    }

    /// <summary>
    /// Sets the dungeon a new map belongs to (null: its source's), in the project's settings. The next export writes
    /// it into the map's parameter file. Throws when the project has no such new map or the game no such dungeon.
    /// </summary>
    public static NewMapEntry SetDungeon(string projectDir, string name, string? dungeon)
    {
        var request = ManifestStore.LoadRequest(projectDir);
        var entry = request.NewMaps.FirstOrDefault(item => item.Name == name)
            ?? throw new InvalidOperationException($"The project has no new map named {name}.");
        if (dungeon is { Length: 0 }) dungeon = null;
        if (dungeon is not null && !Dungeons(DumpFolder.Open(request.Dump)).Contains(dungeon, StringComparer.Ordinal))
            throw new InvalidOperationException($"The game has no dungeon named {dungeon}.");
        entry.Dungeon = dungeon;
        ManifestStore.SaveRequest(projectDir, request);
        return entry;
    }

    /// <summary>
    /// Makes the new maps of a place (both ages of one, which share it) a place of their own, or their source's again.
    /// Returns the maps changed. The Game texts page calls it when the place's name is given or taken back.
    /// </summary>
    public static List<NewMapEntry> SetPlace(string projectDir, string place, bool own)
    {
        var request = ManifestStore.LoadRequest(projectDir);
        var changed = request.NewMaps.Where(entry => entry.PlaceName == place && entry.Place != own).ToList();
        if (changed.Count == 0) return changed;
        foreach (var entry in changed) entry.Place = own;
        ManifestStore.SaveRequest(projectDir, request);
        return changed;
    }

    /// <summary>The new maps' places, each with the place of the map it is made from (null when that has none).</summary>
    public static IReadOnlyList<(string Place, string? From, IReadOnlyList<NewMapEntry> Maps)> Places(DumpFolder dump,
        ProjectRequest request) =>
        [.. request.NewMaps.GroupBy(entry => entry.PlaceName, StringComparer.Ordinal)
            .OrderBy(group => group.Key, StringComparer.Ordinal)
            .Select(group => (group.Key, NewMapSource.PlaceOf(dump, group.First().From),
                (IReadOnlyList<NewMapEntry>)[.. group]))];

    /// <summary>
    /// The new map that can be deleted: the newest, whose row is the map table's last. Deleting another would move the
    /// rows after it, and saves made in those maps would load as the map before them. Null when there is none.
    /// </summary>
    public static NewMapEntry? Deletable(ProjectRequest request) =>
        request.NewMaps.OrderBy(entry => entry.Name, StringComparer.Ordinal).LastOrDefault();

    /// <summary>What deleting a new map removes, and what of the project still names it.</summary>
    /// <param name="Files">The project files that are the map's: its scenes and event scripts, by <c>res://</c> path.</param>
    /// <param name="Banks">Its placement files in the project's chosen maps.</param>
    /// <param name="Mentions">Other files of the project that still name it, such as a map with an exit to it.</param>
    public sealed record Deletion(NewMapEntry Entry, IReadOnlyList<string> Files, IReadOnlyList<string> Banks,
        IReadOnlyList<string> Mentions);

    /// <summary>What deleting the map would do, before anything is changed. Throws when it cannot be deleted.</summary>
    public static Deletion PlanDelete(string projectDir, string name)
    {
        var request = ManifestStore.LoadRequest(projectDir);
        var entry = request.NewMaps.FirstOrDefault(item => item.Name == name)
            ?? throw new InvalidOperationException($"The project has no new map named {name}.");
        if (Deletable(request) is { } last && last.Name != name)
            throw new InvalidOperationException($"Only the newest new map, {last.Name}, can be deleted. Deleting "
                + $"{name} would move the maps after it in the game's map table, so saves made in them would load as "
                + "another map.");
        var manifest = ManifestStore.Load(projectDir);
        var files = (manifest?.Files ?? []).Where(pair => pair.Value.Sources.Any(source => Names(source, name)))
            .Select(pair => pair.Key).Order(StringComparer.Ordinal).ToList();
        var banks = request.SelectedBancs.Where(bank => Names(bank, name)).ToList();
        var own = files.Select(path => Path.GetFullPath(ProjectPaths.Disk(projectDir, path)))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        return new Deletion(entry, files, banks, Mentions(projectDir, name, own));
    }

    /// <summary>
    /// Deletes the newest new map from the project: its scenes and event scripts (copied first to
    /// <c>.ocarina/backups/delete-&lt;name&gt;-&lt;time&gt;/</c>, with the project's settings and manifest as they
    /// were), its placement files from the chosen maps, and its entry. Its number is kept, so that no later map is
    /// named as it was. The next export leaves it out, and takes out of the mod folder the files an earlier export wrote
    /// for it. Returns what was done, and the backup folder.
    /// </summary>
    public static (Deletion Done, string Backup) Delete(string projectDir, string name)
    {
        var plan = PlanDelete(projectDir, name);
        string run = $"delete-{name}-{DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)}";
        string backup = Path.Combine(projectDir, Backups.Folder, run);
        var disk = plan.Files.Select(path => ProjectPaths.Disk(projectDir, path))
            .Concat([Path.Combine(projectDir, ProjectPaths.Request), Path.Combine(projectDir, ProjectPaths.Manifest)])
            .Where(File.Exists).ToList();
        foreach (string source in disk)
        {
            string target = Path.Combine(backup, Path.GetRelativePath(Path.GetFullPath(projectDir), Path.GetFullPath(source)));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(source, target, overwrite: true);
        }

        var request = ManifestStore.LoadRequest(projectDir);
        request.NewMaps.RemoveAll(item => item.Name == name);
        if (!request.DeletedNewMaps.Contains(name)) request.DeletedNewMaps.Add(name);
        request.SelectedBancs.RemoveAll(bank => Names(bank, name));
        if (Names(request.Banc, name)) request.Banc = request.SelectedBancs.FirstOrDefault() ?? FieldLoader.DefaultBanc;
        ManifestStore.SaveRequest(projectDir, request);
        if (ManifestStore.Load(projectDir) is { } manifest)
        {
            foreach (string path in plan.Files) manifest.Files.Remove(path);
            if (Names(manifest.Banc, name)) manifest.Banc = request.Banc;
            ManifestStore.Save(projectDir, manifest);
        }

        foreach (string path in plan.Files)
        {
            string file = ProjectPaths.Disk(projectDir, path);
            // Godot's own files beside it: its id, and how it is imported.
            foreach (string each in new[] { file, file + ".uid", file + ".import" })
                if (File.Exists(each)) File.Delete(each);
        }
        // The folder of the map's scenes, maps/<age>/<map>/, once empty.
        foreach (string folder in plan.Files.Where(path => path.StartsWith("res://maps/", StringComparison.Ordinal)
                     && path.Count(c => c == '/') == 5)
                     .Select(path => Path.GetDirectoryName(ProjectPaths.Disk(projectDir, path))!).Distinct())
            if (Directory.Exists(folder) && !Directory.EnumerateFileSystemEntries(folder).Any()) Directory.Delete(folder);
        return (plan, backup);
    }

    /// <summary>Whether a dump path is one of the new map's files: its name, then <c>_</c> or <c>.</c>.</summary>
    static bool Names(string path, string name)
    {
        string file = path[(path.LastIndexOf('/') + 1)..];
        return file.StartsWith(name + "_", StringComparison.Ordinal) || file.StartsWith(name + ".", StringComparison.Ordinal);
    }

    /// <summary>Folders of the project that hold no file the user writes a map's name into.</summary>
    static readonly string[] Skipped = [".godot", ".ocarina", "addons", "models", "textures", "materials"];

    static readonly HashSet<string> Searched = new(StringComparer.OrdinalIgnoreCase)
    {
        ".tscn", ".scn", ".tres", ".ts", ".js", ".cs", ".gd", ".json",
    };

    /// <summary>The project's files, other than the map's own, that hold its name.</summary>
    static List<string> Mentions(string projectDir, string name, HashSet<string> own)
    {
        var found = new List<string>();
        byte[] needle = System.Text.Encoding.UTF8.GetBytes(name);
        string root = Path.GetFullPath(projectDir);
        var folders = new Stack<string>([root]);
        while (folders.TryPop(out string? folder))
        {
            foreach (string sub in Directory.EnumerateDirectories(folder))
                if (folder != root || !Skipped.Contains(Path.GetFileName(sub), StringComparer.OrdinalIgnoreCase))
                    folders.Push(sub);
            foreach (string file in Directory.EnumerateFiles(folder))
            {
                if (!Searched.Contains(Path.GetExtension(file)) || own.Contains(Path.GetFullPath(file))) continue;
                if (File.ReadAllBytes(file).AsSpan().IndexOf(needle) >= 0)
                    found.Add("res://" + Path.GetRelativePath(root, file).Replace('\\', '/'));
            }
        }
        found.Sort(StringComparer.Ordinal);
        return found;
    }
}
