using System.Text;
using System.Text.Json;

namespace OcarinaForge.Project;

/// <summary>The Longshot builder found on this PC.</summary>
/// <param name="Program">Its path.</param>
/// <param name="Where">Where Forge found it, in words: the setting, the launcher's version folder, Downloads.</param>
public sealed record BuilderLocation(string Program, string Where);

/// <summary>
/// Longshot's builder, <c>longshot-builder</c>: the program that builds the game from a <c>.nup</c>, exports its RomFS
/// (<c>extract-romfs</c>), and checks mods (<c>mod check</c>). Longshot's docs say where it is: the Longshot Launcher
/// installs one per version in its data folder, <c>versions/&lt;version&gt;/Longshot.exe</c> (the release's
/// <c>longshot-builder-&lt;version&gt;-windows-x64.exe</c> under the launcher's name), and the same file is on
/// Longshot's releases for the command line. Forge looks there. It runs only a builder, and always with a command
/// first, since the program also plays the game when it is started without one.
/// </summary>
public static class LongshotBuilder
{
    /// <summary>The setting Longshot's builder reads for where its own program is; Forge reads it for the same.</summary>
    public const string EnvName = "LONGSHOT_BUILDER_EXE";

    const string LauncherFolder = "LongshotLauncher", ReleaseFile = "longshot_release.json";

    /// <summary>
    /// Why this program is not run, or null. A program that is the game, or that Forge cannot tell is a builder, would
    /// start the game: <c>longshot.exe</c> beside its <c>romfs</c> folder, <c>longshot-game.exe</c>, a launcher.
    /// </summary>
    public static string? Refusal(string program)
    {
        if (string.IsNullOrWhiteSpace(program)) return "Set the Longshot builder (longshot-builder.exe) to use it.";
        if (!File.Exists(program)) return "That file is not there.";
        string name = Path.GetFileNameWithoutExtension(program);
        string? folder = Path.GetDirectoryName(Path.GetFullPath(program));
        bool gameFolder = folder is not null && Directory.Exists(Path.Combine(folder, "romfs"));
        // A launcher's version folder holds the builder under the program's own name, Longshot.exe, with its release file.
        bool launcherBuilder = name.Equals("Longshot", StringComparison.OrdinalIgnoreCase)
            && folder is not null && File.Exists(Path.Combine(folder, ReleaseFile));
        bool named = name.StartsWith("longshot-builder", StringComparison.OrdinalIgnoreCase);
        if ((!named && !launcherBuilder) || gameFolder)
            return $"{Path.GetFileName(program)} is not the Longshot builder, and may start the game, so it is not run. "
                + "Use longshot-builder.exe, or the Longshot.exe in a launcher's versions folder.";
        return null;
    }

    /// <summary>Whether the program's file holds the name of a command, so that it is not run with one it lacks.</summary>
    public static bool Has(string program, string command)
    {
        byte[] needle = Encoding.ASCII.GetBytes(command);
        try
        {
            using var stream = File.OpenRead(program);
            var buffer = new byte[1 << 20];
            int kept = 0;
            while (true)
            {
                int read = stream.Read(buffer, kept, buffer.Length - kept);
                if (read <= 0) return false;
                int length = kept + read;
                if (buffer.AsSpan(0, length).IndexOf(needle) >= 0) return true;
                // The end of this block may hold the start of the name.
                kept = Math.Min(needle.Length - 1, length);
                buffer.AsSpan(length - kept, kept).CopyTo(buffer);
            }
        }
        catch (IOException)
        {
            return false;
        }
    }

    /// <summary>The places Forge looks, for the message when none holds a builder.</summary>
    public static List<string> Places(string? localAppData = null, string? downloads = null)
    {
        var places = new List<string> { $"the {EnvName} setting" };
        foreach (string home in Homes(localAppData ?? Local()))
            places.Add(Path.Combine(home, "versions", "<version>", "Longshot.exe"));
        string? folder = downloads ?? DownloadsFolder();
        if (folder is not null) places.Add(Path.Combine(folder, "longshot-builder-<version>-windows-x64.exe"));
        return places;
    }

    /// <summary>The builder found, the newest launcher version first, or null.</summary>
    /// <param name="configured">A path the user gave; used when it is a builder.</param>
    /// <param name="accept">A further test of a builder, such as that it has a command; null takes any.</param>
    public static BuilderLocation? Find(string? configured = null, string? localAppData = null, string? downloads = null,
        string? environment = null, Func<string, bool>? accept = null)
    {
        foreach (var (path, where) in Candidates(configured, localAppData ?? Local(), downloads ?? DownloadsFolder(),
            environment ?? Environment.GetEnvironmentVariable(EnvName)))
            if (Refusal(path) is null && (accept is null || accept(path))) return new BuilderLocation(path, where);
        return null;
    }

    static IEnumerable<(string Path, string Where)> Candidates(string? configured, string local, string? downloads,
        string? environment)
    {
        if (!string.IsNullOrWhiteSpace(configured)) yield return (configured, "your setting");
        if (!string.IsNullOrWhiteSpace(environment)) yield return (environment, $"the {EnvName} setting");
        foreach (string home in Homes(local))
        {
            string versions = Path.Combine(home, "versions");
            if (!Directory.Exists(versions)) continue;
            foreach (string folder in Directory.EnumerateDirectories(versions)
                .OrderByDescending(item => Directory.GetLastWriteTimeUtc(item)))
                yield return (Path.Combine(folder, OperatingSystem.IsWindows() ? "Longshot.exe" : "Longshot"),
                    $"the Longshot Launcher's version {Path.GetFileName(folder)}");
        }
        if (downloads is not null && Directory.Exists(downloads))
            foreach (string file in Directory.EnumerateFiles(downloads, "longshot-builder-*")
                .Where(item => !item.EndsWith(".json", StringComparison.OrdinalIgnoreCase)
                    && !item.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(item => File.GetLastWriteTimeUtc(item)))
                yield return (file, "your Downloads folder");
    }

    /// <summary>
    /// The launcher's data folders: where it installs by default, and the one it was told to use instead (its
    /// <c>launcher-settings.json</c> names it as <c>dataFolder</c>; the default folder keeps that file).
    /// </summary>
    static List<string> Homes(string local)
    {
        var homes = new List<string>();
        string home = Path.Combine(local, LauncherFolder);
        if (Directory.Exists(home)) homes.Add(home);
        try
        {
            string settings = Path.Combine(home, "launcher-settings.json");
            if (File.Exists(settings))
            {
                using var document = JsonDocument.Parse(File.ReadAllText(settings));
                if (document.RootElement.TryGetProperty("dataFolder", out var moved) && moved.GetString() is { Length: > 0 } folder
                    && Directory.Exists(folder) && !homes.Contains(folder, StringComparer.OrdinalIgnoreCase))
                    homes.Insert(0, folder);
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { }
        return homes;
    }

    static string Local() => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

    static string? DownloadsFolder()
    {
        string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return profile.Length == 0 ? null : Path.Combine(profile, "Downloads");
    }
}
