namespace OcarinaForge.Project;

/// <summary>Where an export goes, of the path chosen for it in Godot's export window or on its command line.</summary>
public static class ExportPath
{
    public const string Package = ".lsmod";

    public const string NoFolder = "Choose Longshot's mods folder in the preset's Mods Folder. In newer builds it is the profile's.";

    /// <summary>
    /// The mods folder or the package file a chosen path stands for. A path may be Longshot's mods folder, a file in it,
    /// the folder of a mod in it, or the profile or game folder that has one.
    /// </summary>
    /// <param name="path">As chosen. From the project's folder when it is not a whole path. <see cref="ExportPreset.AnyPath"/> stands for <paramref name="modsFolder"/>.</param>
    /// <param name="modsFolder">The mods folder of this computer, or empty.</param>
    /// <exception cref="InvalidOperationException">The path is none of these, with what to do about it.</exception>
    public static string Output(string projectDir, string path, string modsFolder)
    {
        string whole = Whole(projectDir, path);
        if (IsAny(projectDir, path)) return Mods(projectDir, modsFolder);
        return IsPackage(whole) ? whole : Mods(projectDir, whole);
    }

    /// <summary>The path says no more than that the mod goes in the mods folder.</summary>
    public static bool IsAny(string projectDir, string path) => string.IsNullOrWhiteSpace(path)
        || Whole(projectDir, path).Equals(Whole(projectDir, ExportPreset.AnyPath), StringComparison.OrdinalIgnoreCase);

    public static bool IsPackage(string path) => Path.GetExtension(path).Equals(Package, StringComparison.OrdinalIgnoreCase);

    /// <summary>The path is in the project, and so the same on every computer.</summary>
    public static bool IsInside(string projectDir, string path)
    {
        string way = Path.GetRelativePath(Whole(projectDir, "."), Whole(projectDir, path));
        return !Path.IsPathRooted(way) && way != ".." && !way.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal);
    }

    /// <summary>The mods folder a chosen folder stands for.</summary>
    /// <exception cref="InvalidOperationException">There is none, with what to do about it.</exception>
    public static string Mods(string projectDir, string chosen)
    {
        if (string.IsNullOrWhiteSpace(chosen)) throw new InvalidOperationException(NoFolder);
        string folder = Whole(projectDir, chosen);
        if (!Directory.Exists(folder) && Path.GetExtension(folder).ToLowerInvariant() is ".toml" or ".json") folder = Path.GetDirectoryName(folder)!;
        if (IsMods(folder)) return folder;
        string inside = Path.Combine(folder, "mods");
        if (Directory.Exists(inside)) return inside;
        // The folder of a mod in it, or one inside that. (Any other folder below one named mods has nothing to do with it.)
        bool mod = false;
        for (string below = folder; Path.GetDirectoryName(below) is { } above; below = above)
        {
            mod |= File.Exists(Path.Combine(below, LongshotManifest.Toml)) || File.Exists(Path.Combine(below, LongshotManifest.Json));
            if (IsMods(above) && (mod || below == folder)) return above;
        }
        throw new InvalidOperationException($"Choose Longshot's mods folder. This folder is not named mods and has none in it: {folder}");
    }

    static bool IsMods(string folder) => Path.GetFileName(folder).Equals("mods", StringComparison.OrdinalIgnoreCase);

    static string Whole(string projectDir, string path) =>
        Path.TrimEndingDirectorySeparator(Path.GetFullPath(path.StartsWith("res://", StringComparison.Ordinal) ? path["res://".Length..] : path.Trim(), Path.GetFullPath(projectDir)));
}
