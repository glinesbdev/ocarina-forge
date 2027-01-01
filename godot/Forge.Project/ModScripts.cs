using System.Text.Json;
using System.Text.RegularExpressions;

namespace OcarinaForge.Project;

/// <summary>A starting point for a script of the mod, with what it needs the player to allow.</summary>
/// <param name="Id">A short name for the template.</param>
/// <param name="Title">What the Forge tab calls it.</param>
/// <param name="Permissions">The permissions its code uses, which the mod's manifest has to ask for.</param>
public sealed record ScriptTemplate(string Id, string Title, string Description, string File,
    IReadOnlyList<string> Permissions, string Text);

/// <summary>A permission a script mod can ask the player for, in the words the player is told.</summary>
public sealed record ScriptPermission(string Name, string Told);

/// <summary>
/// The scripts of a project's mod: TypeScript (or JavaScript) files in <c>mod/src</c>, which Longshot runs in the game
/// with no build step. The permissions they need are kept in <c>mod/.scripts.json</c>, which is not exported, and the
/// manifest of an export carries them.
/// </summary>
public static class ModScripts
{
    public const string Folder = "src";

    /// <summary>The module the game starts a script mod from.</summary>
    public const string Entry = "src/main.ts";

    public const string SettingsFile = ".scripts.json";

    internal static readonly string[] Extensions = [".ts", ".tsx", ".mts", ".js"];

    /// <summary>The permissions Forge offers (the ones its templates and most scripts need), with what the player reads.</summary>
    public static readonly IReadOnlyList<ScriptPermission> Catalog =
    [
        new("state.read", "Can see what happens in your game"),
        new("state.write", "Can change your game and what gets saved"),
        new("actors.read", "Can see the characters and enemies around you"),
        new("actors.write", "Can change the characters, enemies and things around you"),
        new("actors.spawn", "Can make characters, enemies and things appear"),
        new("actors.remove", "Can take away characters, enemies and things"),
        new("actors.sound", "Can have characters, enemies and things make their own sounds"),
        new("items.read", "Can see the items you find"),
        new("items.grant", "Can give you items"),
        new("input.read", "Can see the buttons you press"),
        new("input.write", "Can press buttons for you"),
        new("camera.write", "Can move the camera and pause the game"),
        new("storage", "Can keep its own data on this PC"),
        new("content.add", "Can add new items, characters and places"),
        new("content.read", "Can read the names and data of the game's actors"),
        new("audio", "Can play its own sounds"),
        new("navi", "Can have Navi call out"),
        new("ui.hud", "Can draw on your screen over the game"),
        new("gfx.world", "Can draw its own shapes and labels in the world"),
        new("ui.window", "Can open its own windows"),
        new("ui.pausemenu", "Can add pages and buttons to the game's pause menu"),
        new("ui.settings", "Can show its own page in the Mods tab"),
        new("map.draw", "Can draw its own markers on the map and the minimap, and show or hide the game's own map icons"),
        new("romfs.read", "Can read the game's own files on this PC (never with the network)"),
    ];

    public static string Path(string projectDir) => System.IO.Path.Combine(ModOverlay.Path(projectDir), Folder);

    /// <summary>A file directly in the folder, named with letters, digits, <c>_</c>, <c>-</c> and one dot.</summary>
    public static bool ValidName(string name) =>
        Regex.IsMatch(name, @"^[A-Za-z0-9][A-Za-z0-9_-]*(\.generated)?\.(ts|tsx|mts|js)$");

    /// <summary>The script files, by name, entry first.</summary>
    public static List<string> Files(string projectDir)
    {
        string folder = Path(projectDir);
        if (!Directory.Exists(folder)) return [];
        return [.. Directory.EnumerateFiles(folder)
            .Select(file => System.IO.Path.GetFileName(file))
            .Where(name => Extensions.Contains(System.IO.Path.GetExtension(name), StringComparer.OrdinalIgnoreCase))
            .OrderBy(name => name == System.IO.Path.GetFileName(Entry) ? 0 : 1)
            .ThenBy(name => name, StringComparer.Ordinal)];
    }

    /// <summary>True when the mod has the module the game starts from.</summary>
    public static bool HasEntry(string projectDir) =>
        File.Exists(System.IO.Path.Combine(ModOverlay.Path(projectDir), Entry));

    /// <summary>
    /// The module the game starts this mod from: <see cref="Entry"/>, or what a manifest of the user's own names, which is
    /// null when it names none.
    /// </summary>
    public static string? EntryOf(string projectDir) => OwnManifest.Of(projectDir) is { Problem: null } own ? own.Entry : Entry;

    // ---- permissions and settings ----

    static string SettingsPath(string projectDir) => System.IO.Path.Combine(ModOverlay.Path(projectDir), SettingsFile);

    /// <summary>The permissions the mod's scripts ask for, as the user ticked them.</summary>
    public static List<string> Permissions(string projectDir) => Read(projectDir, "permissions");

    /// <summary>The Longshot program the Forge tab checks with, or empty.</summary>
    public static string Program(string projectDir) => Read(projectDir, "program").FirstOrDefault() ?? "";

    public static void SetPermissions(string projectDir, IEnumerable<string> permissions) =>
        Write(projectDir, "permissions", permissions.Distinct().Order(StringComparer.Ordinal).ToList());

    public static void SetProgram(string projectDir, string program) =>
        Write(projectDir, "program", program.Length == 0 ? [] : [program]);

    static List<string> Read(string projectDir, string key)
    {
        try
        {
            string file = SettingsPath(projectDir);
            if (!File.Exists(file)) return [];
            using var document = JsonDocument.Parse(File.ReadAllText(file));
            return document.RootElement.TryGetProperty(key, out var list) && list.ValueKind == JsonValueKind.Array
                ? [.. list.EnumerateArray().Where(item => item.ValueKind == JsonValueKind.String).Select(item => item.GetString()!)]
                : [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    static readonly string[] Keys = ["added", "declined", "permissions", "program"];

    static void Write(string projectDir, string key, List<string> values)
    {
        string file = SettingsPath(projectDir);
        var all = new SortedDictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (string name in Keys) all[name] = Read(projectDir, name);
        all[key] = values;
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(file)!);
        RunJournal.Writing(file);
        File.WriteAllText(file, JsonSerializer.Serialize(all, new JsonSerializerOptions { WriteIndented = true }));
    }

    // ---- permissions that follow the code ----

    /// <summary>A permission added because a script needs it, and the first script that does.</summary>
    public sealed record AddedPermission(string Permission, string File);

    /// <summary>What the latest automatic addition added, for the note in the Forge tab (with an undo).</summary>
    public static List<AddedPermission> Added(string projectDir) =>
        [.. Read(projectDir, "added").Select(item => item.Split('|', 2)).Where(parts => parts.Length == 2)
            .Select(parts => new AddedPermission(parts[0], parts[1]))];

    /// <summary>Permissions the player took back with Undo: not added again by themselves until they ask for it.</summary>
    public static List<string> Declined(string projectDir) => Read(projectDir, "declined");

    /// <summary>The permissions the scripts need, each with the first script (entry first) whose code points to it.</summary>
    public static List<AddedPermission> NeededBy(string projectDir)
    {
        var found = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string name in Files(projectDir))
            foreach (string permission in Detect(File.ReadAllText(System.IO.Path.Combine(Path(projectDir), name))))
                found.TryAdd(permission, name);
        return [.. found.OrderBy(pair => pair.Key, StringComparer.Ordinal).Select(pair => new AddedPermission(pair.Key, pair.Value))];
    }

    /// <summary>
    /// Ticks the permissions the scripts clearly need and the mod has not ticked, and remembers them for the note.
    /// Only adds: a permission ticked by hand stays ticked even when no script uses it (see <see cref="Unused"/>), and
    /// one the player took back stays off until they ask for it. This declares what the mod asks for; the player's
    /// grant in the game (<c>profile.json</c>, <c>trust.json</c>) is not touched.
    /// </summary>
    /// <returns>What was added now.</returns>
    public static List<AddedPermission> AddNeeded(string projectDir, IEnumerable<string>? alsoNeeded = null, string alsoFile = "")
    {
        var ticked = Permissions(projectDir);
        var declined = Declined(projectDir);
        var needed = NeededBy(projectDir);
        foreach (string permission in alsoNeeded ?? [])
            if (!needed.Any(item => item.Permission == permission)) needed.Add(new AddedPermission(permission, alsoFile));
        var added = needed.Where(item => !ticked.Contains(item.Permission) && !declined.Contains(item.Permission)
            && Catalog.Any(known => known.Name == item.Permission)).ToList();
        if (added.Count == 0) return added;
        SetPermissions(projectDir, ticked.Concat(added.Select(item => item.Permission)));
        // The note is about the latest addition, so that Undo takes back that one and not everything since the start.
        Write(projectDir, "added", [.. added.Select(item => $"{item.Permission}|{item.File}")]);
        return added;
    }

    /// <summary>Ticked permissions that no script's code points to: kept, and shown as unused.</summary>
    public static List<string> Unused(string projectDir)
    {
        var needed = NeededBy(projectDir).Select(item => item.Permission).ToHashSet();
        return [.. Permissions(projectDir).Where(item => !needed.Contains(item))];
    }

    /// <summary>The note's Undo: unticks what was added by itself and does not add it again until asked.</summary>
    public static void UndoAdded(string projectDir)
    {
        var added = Added(projectDir).Select(item => item.Permission).Distinct().ToList();
        if (added.Count == 0) return;
        SetPermissions(projectDir, Permissions(projectDir).Where(item => !added.Contains(item)));
        Write(projectDir, "declined", [.. Declined(projectDir).Concat(added).Distinct().Order(StringComparer.Ordinal)]);
        Write(projectDir, "added", []);
    }

    /// <summary>
    /// A box the player unticked or ticked: a needed permission they untick is declined (not added again by itself),
    /// and one they tick is not declined any more.
    /// </summary>
    public static void SetTicked(string projectDir, IEnumerable<string> ticked)
    {
        var now = ticked.ToHashSet();
        var needed = NeededBy(projectDir).Select(item => item.Permission);
        var declined = Declined(projectDir).Concat(needed.Where(item => !now.Contains(item))).Where(item => !now.Contains(item))
            .Distinct().Order(StringComparer.Ordinal).ToList();
        SetPermissions(projectDir, now);
        if (!declined.SequenceEqual(Declined(projectDir))) Write(projectDir, "declined", declined);
    }

    /// <summary>The note was read: it is not shown again.</summary>
    public static void ClearAdded(string projectDir)
    {
        if (Read(projectDir, "added").Count > 0) Write(projectDir, "added", []);
    }

    /// <summary>The player asked for the code's permissions (the "Add what the code needs" button): nothing stays declined.</summary>
    public static void ForgetDeclined(string projectDir)
    {
        if (Declined(projectDir).Count > 0) Write(projectDir, "declined", []);
    }

    // ---- reading what a script needs ----

    static readonly (string Module, string[] Always, (string Pattern, string Permission)[] Calls)[] Needs =
    [
        ("longshot/game", ["state.read"],
            [(@"\b(flags\.set|textShown)\b", "state.write"), (@"\bpause\s*\(", "camera.write")]),
        ("longshot/player", ["state.read"], [(@"\bplayer\.(set|setPosition|setAge|provideStat)\b", "state.write"), (@"\bplayer\.(actor|target)\s*\(", "actors.read")]),
        ("longshot/world", ["state.read"], [(@"\b(travel|setState)\b", "state.write")]),
        ("longshot/rules", ["state.write"], []),
        ("longshot/actors", ["actors.read"],
            [(@"\b(damage|setLife|setPosition|setRotation|setVelocity|setVisible|light|attach|detach|answer)\s*\(", "actors.write"),
             (@"\b(spawn)\s*\(", "actors.spawn"), (@"\bactors\.playSound\s*\(", "actors.sound"), (@"\b(despawn)\s*\(", "actors.remove")]),
        ("longshot/behaviour", ["actors.read"], [(@"\.actor\.(set\w+|damage)\s*\(", "actors.write")]),
        ("longshot/items", ["items.read"], [(@"\b(grant|pending|remove)\s*\(", "items.grant"),
            (@"\b(setEquipment|clearEquipment|setEquipmentWorn|setAccessoryWorn)\s*\(", "state.write")]),
        // (reading is anything but what pad does to the buttons itself)
        ("longshot/input", [], [(@"import\s+(?!\{\s*pad\s*\})[^;]*?from\s+[""']longshot/input|\bpad\.(?!(press|rumble|intercept)\b)", "input.read"),
            (@"\b(press|rumble|intercept)\s*\(", "input.write")]),
        ("longshot/camera", ["camera.write"], []),
        ("longshot/storage", ["storage"], []),
        ("longshot/ui", [], [(@"\bsurface:\s*[""']hud[""']", "ui.hud"), (@"\bnotify\s*\(", "ui.hud"), (@"\bshowActionPrompt\s*\(", "ui.hud"), (@"\bhideGameHud\s*\(", "camera.write"), (@"\bsetHudVisibility\s*\(", "ui.hud"),
            (@"<Window\b|\bsurface:\s*[""']window[""']", "ui.window"), (@"\bcreatePausePage\s*\(|\bsurface:\s*[""']pause[""']", "ui.pausemenu"),
            (@"\bsurface:\s*[""'](settings|debug)[""']", "ui.settings"), (@"<World\b|\bsurface:\s*[""']world[""']", "gfx.world"),
            (@"\bsurface:\s*[""']map[""']", "ui.hud")]),
        ("longshot/map", ["map.draw"], []),
        // (a script that only reads the game's names adds nothing)
        ("longshot/content", [], [(@"import\s+(?!\{\s*read(\s+as\s+\w+)?\s*\})[^;]*?from\s+[""']longshot/content", "content.add"),
            (@"import\s+(?!type\b)[^;]*?\bread\b[^;]*?from\s+[""']longshot/content|\bread\.", "content.read")]),
        ("longshot/audio", ["audio"], []),
        ("longshot/navi", [], [(@"\bsay\s*\(", "navi")]),
        ("longshot/gfx", ["gfx.world"], []),
        ("longshot/romfs", ["romfs.read"], []),
    ];

    /// <summary>
    /// The permissions the code's imports and calls point to. A guess from the text: Longshot's own check is the judge,
    /// and a permission the code does not use is not asked for twice.
    /// </summary>
    public static List<string> Detect(string code)
    {
        var found = new SortedSet<string>(StringComparer.Ordinal);
        code = WithoutCameraMoves(code);
        foreach (var (module, always, calls) in Needs)
        {
            if (!Regex.IsMatch(code, $"from\\s+[\"']{Regex.Escape(module)}[\"']")) continue;
            foreach (string permission in always) found.Add(permission);
            foreach (var (pattern, permission) in calls)
                if (Regex.IsMatch(code, pattern)) found.Add(permission);
        }
        // A scripted behaviour reads Link's position through the player module, which needs state.read.
        return [.. found];
    }

    /// <summary>
    /// The code without <c>setPosition</c> on what <c>camera.override</c> gave: the camera's call has the name of an
    /// actor's, and needs only what the camera's module always does.
    /// </summary>
    static string WithoutCameraMoves(string code)
    {
        const string Move = @"\s*[?!]?\.\s*setPosition\b";
        const string Override = @"\bcamera\s*\.\s*override\s*\([^()]*\)";
        var names = new HashSet<string>(StringComparer.Ordinal);
        string held = Override;
        // (a name can be given on to another: const mine = view)
        for (int before = -1; before != names.Count;)
        {
            before = names.Count;
            foreach (Match match in Regex.Matches(code, $@"\b(\w+)\s*(?::[^=;\n]+)?=\s*(?:{held})\s*(?:[;,)\n]|$)")) names.Add(match.Groups[1].Value);
            if (names.Count > 0) held = $@"{Override}|\b(?:{string.Join('|', names)})\b";
        }
        return Regex.Replace(code, $"(?:{held}){Move}", "");
    }

    /// <summary>What the scripts of the project need, over all of its files.</summary>
    public static List<string> DetectAll(string projectDir) =>
        [.. Files(projectDir).SelectMany(name => Detect(File.ReadAllText(System.IO.Path.Combine(Path(projectDir), name))))
            .Distinct().Order(StringComparer.Ordinal)];

    // ---- new scripts ----

    /// <summary>A name for a new script: the one given, with a number when a script has it.</summary>
    public static string FreeName(string projectDir, string name)
    {
        string stem = System.IO.Path.GetFileNameWithoutExtension(name), ending = System.IO.Path.GetExtension(name);
        for (int n = 2; File.Exists(System.IO.Path.Combine(Path(projectDir), name)); n++) name = $"{stem}-{n}{ending}";
        return name;
    }

    /// <summary>Writes a script from a template and ticks the permissions it needs. The file must not be there.</summary>
    public static string Create(string projectDir, ScriptTemplate template, string name)
    {
        if (!ValidName(name))
            throw new InvalidOperationException(
                $"\"{name}\" is not a file name for a script: letters, digits, _ and -, then .ts (or .tsx, .mts, .js).");
        string file = System.IO.Path.Combine(Path(projectDir), name);
        if (File.Exists(file)) throw new InvalidOperationException($"{name} is already there.");
        ModOverlay.Create(projectDir);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(file)!);
        RunJournal.Writing(file);
        File.WriteAllText(file, template.Text);
        AddNeeded(projectDir, template.Permissions, name);
        // The game runs the entry module and what it imports, so a script beside it has to be imported.
        if (name != System.IO.Path.GetFileName(Entry) && HasEntry(projectDir)) Import(projectDir, name);
        return file;
    }

    static void Import(string projectDir, string name) =>
        EditEntry(projectDir, text => text.Contains(ImportLine(name), StringComparison.Ordinal) ? text : ImportLine(name) + "\n" + text);

    /// <summary>
    /// Has the entry module import a script Forge wrote beside it (making a blank entry in a mod that has none), and ticks
    /// what the scripts need.
    /// </summary>
    internal static void AddImported(string projectDir, string name)
    {
        if (!HasEntry(projectDir)) Create(projectDir, Templates.First(item => item.Id == "blank"), System.IO.Path.GetFileName(Entry));
        Import(projectDir, name);
        AddNeeded(projectDir);
    }

    static string ImportLine(string name) => $"import \"./{name}\";";

    static void EditEntry(string projectDir, Func<string, string> change)
    {
        string entry = System.IO.Path.Combine(ModOverlay.Path(projectDir), Entry);
        string text = File.ReadAllText(entry), changed = change(text);
        if (changed == text) return;
        RunJournal.Writing(entry);
        File.WriteAllText(entry, changed);
    }

    /// <summary>Deletes a script, and the import of it in the entry module.</summary>
    public static void Delete(string projectDir, string name)
    {
        if (!ValidName(name)) throw new InvalidOperationException($"\"{name}\" is not a script of the mod.");
        string file = System.IO.Path.Combine(Path(projectDir), name);
        if (!File.Exists(file)) return;
        RunJournal.Writing(file);
        File.Delete(file);
        if (name != System.IO.Path.GetFileName(Entry) && HasEntry(projectDir))
            EditEntry(projectDir, text => string.Join('\n', text.Split('\n').Where(line => line.TrimEnd('\r').Trim() != ImportLine(name))));
    }

    public static IReadOnlyList<ScriptTemplate> Templates { get; } =
    [
        new("blank", "A blank script", "An empty module that logs when it starts.", "main.ts", [],
            """
            // The game compiles this file itself when it loads: there is no build step.
            // Each export of the game's API is imported from "longshot/<module>"; log lines go to the game's log.
            import log from "longshot/log";

            log.info("my script started");

            """),
        new("map", "Do something when a map loads", "Runs each time a map finishes loading.", "on-map.ts", ["state.read"],
            """
            import { mapLoaded } from "longshot/game";
            import log from "longshot/log";

            // `e.map` is the game's own name of the map; `e.from` is the one that was left, or null.
            mapLoaded.on((e) => {
              log.info(`Loaded ${e.map}${e.from ? ` (from ${e.from})` : ""}`);
            });

            """),
        new("flag-watch", "React when a flag changes", "Runs when a flag of yours (or the game's) changes value.", "watch-flag.ts",
            ["state.read"],
            """
            import { flagChanged } from "longshot/game";
            import log from "longshot/log";

            // A flag as it is named in the Flags tab, or the game's own name for one.
            const FLAG = "My_Flag";

            // `previous` and `value` are 0 or 1 for an on/off flag.
            flagChanged.on((e) => {
              log.info(`${e.flag}: ${e.previous} -> ${e.value}`);
            }, { flag: FLAG });

            """),
        new("flag-set", "Set a flag when something happens", "Sets a flag in play, such as on entering a map.", "set-flag.ts",
            ["state.read", "state.write"],
            """
            import { flags, mapLoaded } from "longshot/game";

            const MAP = "The_Map_Name"; // the game's own name for the map
            const FLAG = "My_Flag";     // a flag of yours, or one of the game's

            mapLoaded.on((e) => {
              // `set` writes nothing outside play (it returns false), and not while an event or a load runs.
              if (e.map === MAP && flags.has(FLAG)) flags.set(FLAG, 1);
            });

            """),
        new("behaviour", "Change how a game character behaves", "A scripted behaviour for every actor of one type.",
            "behaviour.ts", ["state.read", "actors.read", "actors.write"],
            """
            import { attach, component } from "longshot/behaviour";
            import player from "longshot/player";

            // Every Octorok runs away from Link for three seconds after it is hurt. Change the type's name to use
            // another character; an actor's name is the one the game gives it (Enemy_Octorok, Npc_Hylia_Malon_Child).
            const flee = component("forge.Flee", {
              rate: "frame",                                   // onUpdate every frame; or n a second, up to 60
              state: () => ({ max: 0, left: 0 }),              // each actor's own state
              onSpawn(a, s) { s.max = a.maxLife ?? 0; },
              onDamaged(a, s, hit) { if (hit.life * 2 < s.max) s.left = 3; },
              onUpdate(a, s, dt) {
                if ((s.left -= dt) <= 0) return;
                const link = player.state()?.position;
                const at = a.position;
                if (link && at) a.actor.setVelocity({ x: at.x - link.x, y: 0, z: at.z - link.z });
              },
            });

            attach("Enemy_Octorok", flee);

            """),
        new("damage", "Change the damage a hit does", "Halves what one kind of enemy does to Link.", "damage.ts", ["state.write"],
            """
            import { damageTaken } from "longshot/rules";

            // scale 0.5 halves it. `where` narrows the rule: here, only what an Octorok throws or hits with.
            damageTaken.add({ scale: 0.5, where: { source: { owner: "Enemy_Octorok" } } });

            """),
    ];
}
