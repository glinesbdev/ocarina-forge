using System.Text;

namespace OcarinaForge.Project;

/// <summary>What an export of the mod can be asked for: the options of the "Longshot Mod" preset in Godot's Project > Export.</summary>
/// <param name="Id">The mod's ID, such as local/my-mod.</param>
/// <param name="Name">The name Longshot shows. Empty for the one made of the ID.</param>
/// <param name="Version">Three whole numbers, such as 0.1.0.</param>
/// <param name="RemoveActors">Takes the actors deleted from a map out of the game.</param>
/// <param name="MoveCollision">Moves the collision baked into a map along with its actor.</param>
/// <param name="CopyCollision">Gives copied and new actors collision baked into their map.</param>
/// <param name="GameFiles">Puts changed copies of game files in the mod for what patches cannot say.</param>
/// <param name="ShareNewMaps">Writes new maps without the game's files they can do without.</param>
public sealed record ExportOptions(string Id, string Name, string Version, bool RemoveActors, bool MoveCollision,
    bool CopyCollision, bool GameFiles, bool ShareNewMaps)
{
    public const string IdKey = "mod/id", NameKey = "mod/name", VersionKey = "mod/version", RemoveKey = "maps/remove_deleted_actors",
        MoveKey = "maps/move_baked_collision", CopyKey = "maps/copy_baked_collision", ShareKey = "maps/share_new_maps",
        FilesKey = "maps/use_game_files_where_patches_cannot";

    /// <summary>The name in the mod's manifest.</summary>
    public string ShownName => Name.Trim() is { Length: > 0 } name ? name : Words(Id);

    /// <summary>A mod's ID as a name: <c>my map mod</c> for <c>local/my-map-mod</c>.</summary>
    internal static string Words(string id) => id.Split('/')[^1].Replace('-', ' ');

    /// <summary>
    /// What the project is exported with. The project's preset has the say; without one, what <c>.ocarina/project.json</c>
    /// has. An id in the author's own <c>mod/mod.toml</c> is the mod's, whatever the preset has.
    /// </summary>
    public static ExportOptions Of(string projectDir) =>
        (ExportPreset.Read(projectDir) ?? Kept(projectDir, ManifestStore.LoadRequest(projectDir))).WithOwn(projectDir);

    /// <summary>The options as <c>.ocarina/project.json</c> has them, for a project without a preset.</summary>
    public static ExportOptions Kept(string projectDir, ProjectRequest request) => new(LongshotPackage.DefaultId(projectDir), "",
        LongshotManifest.FirstVersion, request.RemoveActors, request.MoveCollision, request.CopyCollision, request.RomFsFiles, request.ShareNewMaps);

    /// <summary>The ID an export gives the mod: the author's own, the preset's, or one made of the project's folder.</summary>
    public static string ModId(string projectDir) => OwnId(projectDir)
        ?? (ExportPreset.Read(projectDir)?.Id is { } id && LongshotPackage.ValidId(id) ? id : LongshotPackage.DefaultId(projectDir));

    /// <summary>What the player reads as the mod's name: that of the author's own <c>mod/mod.toml</c>, else the preset's.</summary>
    public static string ModName(string projectDir) => OwnManifest.Of(projectDir)?.Name ?? Of(projectDir).ShownName;

    public ExportOptions WithOwn(string projectDir) => OwnId(projectDir) is { } id ? this with { Id = id } : this;

    /// <summary>The ID in the author's own <c>mod/mod.toml</c>, or null when there is none to use.</summary>
    public static string? OwnId(string projectDir) =>
        OwnManifest.Of(projectDir)?.Id is { } id && LongshotPackage.ValidId(id) ? id : null;

    /// <summary>Puts the options in the project's request, which the export and an older Forge read.</summary>
    public void Into(ProjectRequest request)
    {
        request.RemoveActors = RemoveActors;
        request.MoveCollision = MoveCollision;
        request.CopyCollision = CopyCollision;
        request.RomFsFiles = GameFiles;
        request.ShareNewMaps = ShareNewMaps;
    }

    /// <summary>What is wrong with the ID or the version, in words, or null.</summary>
    public string? Problem() => !LongshotPackage.ValidId(Id) ? "Enter a mod ID such as local/my-map-mod."
        : Encoding.UTF8.GetByteCount(ShownName) > 128 || ShownName.Any(char.IsControl) ? "Enter a name of one line, with 128 letters at most."
        : !LongshotManifest.ValidVersion(Version) ? "Enter a version of three whole numbers, such as 0.1.0." : null;
}

/// <summary>
/// The project's "Longshot Mod" preset, one of those Godot keeps in <c>export_presets.cfg</c>. Forge reads it without Godot,
/// and writes it once, for a project from before there was one.
/// </summary>
public static class ExportPreset
{
    /// <summary>The name of the platform, which says that a preset is Forge's, and of the preset Forge makes.</summary>
    public const string Platform = "Longshot Mod";

    public const string File = "export_presets.cfg";

    /// <summary>
    /// The export path of a preset whose mod goes in Longshot's mods folder. Where that is differs from computer to
    /// computer, so it is not in the preset. Godot wants every preset to have a path.
    /// </summary>
    public const string AnyPath = LongshotManifest.Toml;

    /// <summary>Says that the preset was made, so that one the author deletes stays deleted. (An older Forge keeps the file.)</summary>
    public const string Made = ".ocarina/export-preset";

    public static string PathOf(string projectDir) => System.IO.Path.Combine(projectDir, File);

    /// <summary>The options of the project's first Longshot Mod preset, or null when it has none.</summary>
    public static ExportOptions? Read(string projectDir)
    {
        string file = PathOf(projectDir);
        return System.IO.File.Exists(file) ? Parse(System.IO.File.ReadAllText(file)) : null;
    }

    static ExportOptions? Parse(string text)
    {
        var sections = Sections(text);
        for (int at = 0; sections.TryGetValue($"preset.{at}", out var preset); at++)
        {
            if (Word(preset, "platform", "") != Platform) continue;
            var values = sections.GetValueOrDefault($"preset.{at}.options") ?? [];
            // (a value that is not there is as it is in a new preset: Godot does the same)
            var plain = new ProjectRequest();
            bool On(string key, bool otherwise) => values.TryGetValue(key, out string? value) ? value == "true" : otherwise;
            return new ExportOptions(Word(values, ExportOptions.IdKey, "").Trim(), Word(values, ExportOptions.NameKey, ""),
                Word(values, ExportOptions.VersionKey, LongshotManifest.FirstVersion).Trim(), On(ExportOptions.RemoveKey, plain.RemoveActors),
                On(ExportOptions.MoveKey, plain.MoveCollision), On(ExportOptions.CopyKey, plain.CopyCollision),
                On(ExportOptions.FilesKey, plain.RomFsFiles), On(ExportOptions.ShareKey, plain.ShareNewMaps));
        }
        return null;
    }

    /// <summary>
    /// Gives a project its preset, with what it was exported with until now: once, and only when it has none. The project's
    /// other presets stay as they are, to the byte. True when one was made.
    /// </summary>
    public static bool MakeOnce(string projectDir)
    {
        string mark = ProjectPaths.Disk(projectDir, Made), file = PathOf(projectDir);
        if (System.IO.File.Exists(mark)) return false;
        string text = System.IO.File.Exists(file) ? System.IO.File.ReadAllText(file) : "";
        bool make = Parse(text) is null;
        if (make)
        {
            var options = ExportOptions.Kept(projectDir, ManifestStore.LoadRequest(projectDir));
            RunJournal.Writing(file);
            System.IO.File.WriteAllText(file, With(text, options));
        }
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(mark)!);
        RunJournal.Writing(mark);
        System.IO.File.WriteAllText(mark, "");
        return make;
    }

    /// <summary>The file with one more preset, as Godot writes it.</summary>
    public static string With(string text, ExportOptions options)
    {
        var sections = Sections(text);
        int at = 0;
        while (sections.ContainsKey($"preset.{at}")) at++;
        var taken = Enumerable.Range(0, at).Select(other => Word(sections[$"preset.{other}"], "name", "")).ToHashSet(StringComparer.Ordinal);
        string name = Platform;
        for (int number = 2; taken.Contains(name); number++) name = $"{Platform} {number}";
        string line = text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        string[] lines =
        [
            $"[preset.{at}]", "",
            $"name={Quote(name)}", $"platform={Quote(Platform)}", "dedicated_server=false", "custom_features=\"\"",
            "export_filter=\"all_resources\"", "include_filter=\"\"", "exclude_filter=\"\"", $"export_path={Quote(AnyPath)}", "",
            $"[preset.{at}.options]", "",
            $"{ExportOptions.IdKey}={Quote(options.Id)}", $"{ExportOptions.NameKey}={Quote(options.Name)}",
            $"{ExportOptions.VersionKey}={Quote(options.Version)}", $"{ExportOptions.RemoveKey}={Bool(options.RemoveActors)}",
            $"{ExportOptions.MoveKey}={Bool(options.MoveCollision)}", $"{ExportOptions.CopyKey}={Bool(options.CopyCollision)}",
            $"{ExportOptions.FilesKey}={Bool(options.GameFiles)}", $"{ExportOptions.ShareKey}={Bool(options.ShareNewMaps)}",
        ];
        string before = text.Length == 0 || text.EndsWith('\n') ? text : text + line;
        return before + (before.Length == 0 ? "" : line) + string.Join(line, lines) + line;

        static string Bool(bool value) => value ? "true" : "false";
    }

    static string Quote(string text) => $"\"{text.Replace("\\", "\\\\").Replace("\"", "\\\"")}\"";

    static string Word(Dictionary<string, string> section, string key, string otherwise)
    {
        if (!section.TryGetValue(key, out string? value) || value.Length < 2 || value[0] != '"' || value[^1] != '"') return otherwise;
        var text = new StringBuilder();
        for (int i = 1; i < value.Length - 1; i++)
        {
            if (value[i] != '\\' || i + 1 >= value.Length - 1) { text.Append(value[i]); continue; }
            text.Append(value[++i] switch { 'n' => '\n', 't' => '\t', 'r' => '\r', var other => other });
        }
        return text.ToString();
    }

    /// <summary>
    /// The sections of one of Godot's settings files, each with its values as they are written. A value can go over many
    /// lines, and those of other platforms do: a script in one can have lines that look like a section.
    /// </summary>
    static Dictionary<string, Dictionary<string, string>> Sections(string text)
    {
        var sections = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
        var section = sections[""] = new Dictionary<string, string>(StringComparer.Ordinal);
        int at = text.StartsWith('\uFEFF') ? 1 : 0;
        while (at < text.Length)
        {
            if (char.IsWhiteSpace(text[at])) { at++; continue; }
            int end = text.IndexOf('\n', at);
            if (end < 0) end = text.Length;
            if (text[at] == ';') { at = end; continue; }
            if (text[at] == '[')
            {
                string name = text[at..end].Trim();
                name = name[1..(name.LastIndexOf(']') is var close and > 0 ? close : name.Length)];
                if (!sections.TryGetValue(name, out section!)) section = sections[name] = new Dictionary<string, string>(StringComparer.Ordinal);
                at = end;
                continue;
            }
            int equals = text.IndexOf('=', at, end - at);
            if (equals < 0) { at = end; continue; }
            int stop = ValueEnd(text, equals + 1);
            section[text[at..equals].Trim().Trim('"')] = text[(equals + 1)..stop].Trim();
            at = stop;
        }
        return sections;
    }

    /// <summary>Where a value ends: at the end of its line, unless a text or a list in it is still open there.</summary>
    static int ValueEnd(string text, int at)
    {
        int depth = 0;
        for (bool quoted = false; at < text.Length; at++)
        {
            char c = text[at];
            if (quoted)
            {
                if (c == '\\') at++;
                else if (c == '"') quoted = false;
            }
            else if (c == '"') quoted = true;
            else if (c is '(' or '[' or '{') depth++;
            else if (c is ')' or ']' or '}') depth--;
            else if (c == '\n' && depth <= 0) return at;
        }
        return Math.Min(at, text.Length);
    }
}
