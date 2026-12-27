using Godot;
using Godot.Collections;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// "Longshot Mod" in Godot's Project > Export: the export of the mod, with Forge's options as the options of a preset
/// (<see cref="ExportPreset"/> reads the same preset without Godot). Godot's other settings of a preset are about the files
/// of a game made with Godot, and change nothing here.
/// </summary>
[Tool]
internal partial class LongshotPlatform : EditorExportPlatformExtension
{
    /// <summary>
    /// Longshot's mods folder on this computer. Godot keeps an option that is secret in <c>.godot</c> and not in
    /// <c>export_presets.cfg</c>, which goes with the project to others.
    /// </summary>
    public const string ModsKey = "longshot/mods_folder";

    const string CollisionPatch = "The mod holds a patch of that map's collision file, not the file. Needs Longshot v4.2.0 or later.";

    /// <summary>What each option does.</summary>
    static readonly (string Key, string Tip)[] Tips =
    [
        (ExportOptions.IdKey, "The mod's ID, as owner/name. The mod's folder has the name."),
        (ExportOptions.NameKey, "The name Longshot shows. When it is empty, the one in the ID."),
        (ExportOptions.VersionKey, "Three whole numbers, such as 0.1.0."),
        (ExportOptions.RemoveKey, "An actor deleted from a map is taken out of the game by the mod."),
        (ExportOptions.MoveKey, $"A moved actor takes along the collision built into its map. {CollisionPatch}"),
        (ExportOptions.CopyKey, "A copied or newly placed actor gets collision built into its map, like the actor it copies or the game's own "
            + $"placement of it, from another map if need be. {CollisionPatch}"),
        (ExportOptions.FilesKey, "For a change Longshot has no typed patch for, Forge changes the game's file. The mod holds a patch of it where "
            + "Longshot takes one, and otherwise the whole file: do not share a mod that has one. The export names each."),
        (ExportOptions.ShareKey, "New maps hold none of the game's files: Longshot makes them from each player's own game. "
            + "Needs Longshot v4.2.0 or later."),
        (ModsKey, "The folder Longshot loads mods from: in newer builds the profile's, named mods. It is kept on this computer only."),
    ];

    /// <summary>Where the last export went, and what it says it did.</summary>
    public string Output { get; private set; } = "";
    public string Summary { get; private set; } = "";
    /// <summary>Whether there was anything to put in the mod.</summary>
    public bool Wrote { get; private set; }
    /// <summary>How many of its notes say that something is not in the mod.</summary>
    public int Missing { get; private set; }

    /// <summary>What the last export did to the files in the mod's folder; null for a package, or when nothing was written.</summary>
    public LongshotPackage.FileCount? Files { get; private set; }

    static string Project => ProjectSettings.GlobalizePath("res://");

    public static string Tip(string option) => Tips.FirstOrDefault(tip => tip.Key == option).Tip ?? "";

    public static bool IsOurs(EditorExportPreset? preset) => preset?.Has(ExportOptions.IdKey) == true;

    public override string _GetName() => ExportPreset.Platform;
    public override string _GetOsName() => "Longshot";
    public override Texture2D? _GetLogo() => ForgeUi.Icon("PackedScene");
    public override string[] _GetPlatformFeatures() => ["longshot"];
    public override string[] _GetPresetFeatures(EditorExportPreset preset) => [];

    /// <summary>The manifest of a mod in the mods folder, or a package.</summary>
    public override string[] _GetBinaryExtensions(EditorExportPreset preset) => ["toml", "lsmod"];

    /// <summary>A new preset has what the project was exported with before.</summary>
    public override Array<Dictionary> _GetExportOptions()
    {
        var request = Request() ?? new ProjectRequest();
        var now = ExportOptions.Kept(Project, request);
        return
        [
            Option(ExportOptions.IdKey, now.Id), Option(ExportOptions.NameKey, now.Name, PropertyHint.PlaceholderText, "As in the ID"),
            Option(ExportOptions.VersionKey, now.Version),
            Option(ExportOptions.RemoveKey, now.RemoveActors),
            Option(ExportOptions.MoveKey, now.MoveCollision),
            Option(ExportOptions.CopyKey, now.CopyCollision),
            Option(ExportOptions.FilesKey, now.GameFiles),
            Option(ExportOptions.ShareKey, now.ShareNewMaps),
            Option(ModsKey, request.ModsFolder, PropertyHint.GlobalDir, "", PropertyUsageFlags.Default | PropertyUsageFlags.Secret),
        ];
    }

    static Dictionary Option(string name, Variant value, PropertyHint hint = PropertyHint.None, string words = "",
        PropertyUsageFlags usage = PropertyUsageFlags.Default) => new()
    {
        ["name"] = name, ["type"] = (int)value.VariantType, ["hint"] = (int)hint, ["hint_string"] = words, ["usage"] = (int)usage,
        ["default_value"] = value,
    };

    public static ExportOptions Options(EditorExportPreset preset)
    {
        string Text(string key) => preset.Get(key).AsString().Trim();
        bool On(string key) => preset.Get(key).AsBool();
        return new ExportOptions(Text(ExportOptions.IdKey), Text(ExportOptions.NameKey), Text(ExportOptions.VersionKey),
            On(ExportOptions.RemoveKey), On(ExportOptions.MoveKey), On(ExportOptions.CopyKey), On(ExportOptions.FilesKey),
            On(ExportOptions.ShareKey)).WithOwn(Project);
    }

    static ProjectRequest? Request()
    {
        try { return ManifestStore.LoadRequest(Project); }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or System.Text.Json.JsonException) { return null; }
    }

    // ---- What the export window says before an export

    /// <summary>Beside an option: why what it has is not used, or cannot be.</summary>
    public override string _GetExportOptionWarning(EditorExportPreset preset, StringName option)
    {
        string own = OwnManifest.Shown;
        switch (option.ToString())
        {
            case ExportOptions.IdKey:
                return ExportOptions.OwnId(Project) is { } id ? $"Not used: your own {own} has the mod's ID, {id}." : "";
            case ExportOptions.NameKey or ExportOptions.VersionKey:
                return OwnManifest.Of(Project) is not null ? $"Not used: your own {own} is the mod's, with its name and version." : "";
            case ModsKey:
                return NoFolder(preset) ?? "";
            default:
                return "";
        }
    }

    /// <summary>Why the preset's own mods folder cannot be exported to, or null.</summary>
    static string? NoFolder(EditorExportPreset preset)
    {
        try
        {
            string folder = ExportPath.Mods(Project, preset.Get(ModsKey).AsString());
            return Directory.Exists(Path.GetDirectoryName(folder)) ? null : $"This folder is not on this computer: {folder}";
        }
        catch (InvalidOperationException problem) { return problem.Message; }
    }

    public override bool _HasValidExportConfiguration(EditorExportPreset preset, bool debug)
    {
        if (Options(preset).Problem() is { } problem)
        {
            SetConfigError(problem);
            return false;
        }
        // (no reason to stop: another folder can be chosen as the export begins)
        SetConfigError(NoFolder(preset) ?? "");
        return true;
    }

    /// <summary>Godot asks this at every change of a preset, so nothing large is read for it.</summary>
    public override bool _HasValidProjectConfiguration(EditorExportPreset preset)
    {
        if (Unready() is not { } problem) return true;
        SetConfigError(GetConfigError() is { Length: > 0 } said ? $"{said}\n{problem}" : problem);
        return false;
    }

    static string? Unready() => Request() is not { } request ? "Forge did not make this project, so there is no mod to export."
        : request.ModelsOnly ? "This project holds models only, so there is no mod to export."
        : !Directory.Exists(request.Dump) ? $"The game's files are needed to export, and the dump folder is not there: {request.Dump}. "
            + "Enter it in the OcarinaForge dock and press Reimport from dump." : null;

    /// <summary>What would stop an export to this path, or null.</summary>
    public static string? Problem(EditorExportPreset preset, string path)
    {
        if ((Unready() ?? Options(preset).Problem()) is { } problem) return problem;
        try { ExportPath.Output(Project, path, preset.Get(ModsKey).AsString()); }
        catch (InvalidOperationException wrong) { return wrong.Message; }
        return null;
    }

    // ---- The export

    public override Error _ExportProject(EditorExportPreset preset, bool debug, string path, EditorExportPlatform.DebugFlags flags)
    {
        (Output, Summary, Wrote, Missing, Files) = ("", "", false, 0, null);
        try
        {
            // First, whatever comes of the export: a path chosen in the window is in the preset by now.
            bool chosen = LongshotExportWindow.Take(preset, path);
            // Exporting changes how scenes load, which must not happen while loading threads are at work.
            if (OcarinaPlugin.Current?.WhyNoExport() is { } wait) return Fail(wait);
            var options = Options(preset);
            if (options.Problem() is { } problem) return Fail(problem);
            string output = ExportPath.Output(Project, path, preset.Get(ModsKey).AsString());
            EditorInterface.Singleton.SaveAllScenes();
            OcarinaPlugin.AboutToExport();
            var result = LongshotExport.Export(Project, output, options);
            Tell(result);
            if (chosen) LongshotExportWindow.Remember(preset, path, output, options);
            return Error.Ok;
        }
        catch (Exception ex)
        {
            // (what is not said in words is a mistake of Forge's, and where it is has to be known)
            if (ex is not (InvalidOperationException or ArgumentException or IOException or UnauthorizedAccessException)) GD.PushError(ex.ToString());
            return Fail(ex.Message);
        }
    }

    Error Fail(string why)
    {
        Summary = why;
        AddMessage(ExportMessageType.Error, "Longshot Mod", why);
        return Error.Failed;
    }

    /// <summary>The export's notes in Godot's report, which puts them in the Output panel too. What is not in the mod comes first.</summary>
    void Tell(LongshotExport.Result result)
    {
        var missing = ExportNotes.Missing(result.Warnings);
        (Output, Wrote, Missing, Files) = (result.Output, result.Wrote, missing.Count, result.Files);
        Summary = result.Wrote
            ? $"Exported {result.Changes} map changes across {result.Banks} banks, {result.TextLines} text lines in {result.Languages} languages, "
                + $"and {result.ModFiles} files from the mod folder.\n{(result.Files is null ? "" : $"{result.Files}\n")}{result.Output}\nTurn the mod on in Longshot if it is off."
            : "No changes to export." + (Directory.Exists(result.Output) ? $"\nThe mod folder was left as it is: {result.Output}" : "");
        AddMessage(ExportMessageType.Info, "Longshot Mod", Summary);
        foreach (string note in missing) AddMessage(ExportMessageType.Warning, "Not in the mod, or not working in it", note);
        foreach (string note in result.Warnings.Except(missing)) AddMessage(ExportMessageType.Warning, "Note", note);
    }

    // Godot would write its own package of the project's files, the game's among them.
    public override Error _ExportPack(EditorExportPreset preset, bool debug, string path, EditorExportPlatform.DebugFlags flags) => NoPack();
    public override Error _ExportZip(EditorExportPreset preset, bool debug, string path, EditorExportPlatform.DebugFlags flags) => NoPack();
    public override Error _ExportPackPatch(EditorExportPreset preset, bool debug, string path, string[] patches, EditorExportPlatform.DebugFlags flags) => NoPack();
    public override Error _ExportZipPatch(EditorExportPreset preset, bool debug, string path, string[] patches, EditorExportPlatform.DebugFlags flags) => NoPack();

    Error NoPack() => Fail("A Longshot mod is not a PCK or ZIP of Godot's. Use Export Project..., and a file name that ends in .lsmod for a mod in one file.");
}
