using System.Text;

namespace OcarinaForge.Project;

public static partial class ModParts
{
    static readonly IModPart[] Audio = [new MusicPart()];
}

/// <summary>The author's music in place of the game's streams, which Forge's content module declares.</summary>
sealed class MusicPart : IModPart
{
    public const string Folder = "music";
    const long MostBytes = 16L << 20;

    public ModTurn Turn => ModTurn.AfterTalk;
    public bool Any(string projectDir) => Files(projectDir).Any();
    public void Add(ModBuild mod)
    {
        var songs = Songs(mod.Dump, mod.ProjectDir);
        // (for an older Longshot ModOverlay says it, of the music and the textures together)
        if (songs.Count == 0 || !mod.Current) return;
        string shown = $"{ModOverlay.Folder}/{Folder}";
        if (mod.Manifest.Textures)
        {
            mod.Warnings.Add($"{shown}: not exported. Longshot does not let one mod hold both textures and a "
                + "content module: export the music as a mod of its own.");
            return;
        }
        bool own = mod.Manifest.Own is not null || mod.Files.Any(file => file.Path == ModOverlay.ContentModule);
        mod.Files.AddRange(songs.Select(song => (Name(song), File.ReadAllBytes(song))));
        // (not NeedsContentAs: the files are in the mod, for the author's own module to declare)
        if (own)
        {
            mod.Warnings.Add($"{shown}: the files are copied, but with your own manifest or {ModOverlay.ContentModule} "
                + "your content module has to declare them with sound().");
            return;
        }
        var module = new StringBuilder("// Written by Ocarina Forge from the files of mod/music.\n")
            .Append("import { sound } from \"longshot/content\";\n\n");
        foreach (string song in songs)
            module.Append($"sound({{ replace: \"{Path.GetFileNameWithoutExtension(song)}\", file: \"{Name(song)}\" }});\n");
        mod.Files.Add((ModOverlay.ContentModule, new UTF8Encoding(false).GetBytes(module.ToString())));
        mod.Manifest = mod.Manifest with { Content = ModOverlay.ContentModule };
    }

    /// <summary>The files of <c>mod/music</c> the mod can hold, in the order of their names.</summary>
    public static List<string> Songs(DumpFolder dump, string projectDir) =>
        [.. Files(projectDir).Where(file => Problem(dump, Name(file), file) is null)];

    /// <summary>Why a file in <c>mod/music</c> cannot be in the mod, or null when it can.</summary>
    /// <param name="path">Its path in the mod.</param>
    public static string? Problem(DumpFolder dump, string path, string file)
    {
        string stream = Path.GetFileNameWithoutExtension(path);
        if (path.Split('/').Length != 2 || Path.GetExtension(path).ToLowerInvariant() is not (".ogg" or ".wav"))
            return "Music is music/<stream>.ogg or .wav.";
        if (!dump.Exists($"Sound/Resource/Stream/{stream}.bwav"))
            return $"The game has no stream called {stream}: its streams are the files of Sound/Resource/Stream.";
        return new FileInfo(file).Length > MostBytes ? "A sound is at most 16 MB." : null;
    }

    static string Name(string file) => $"{Folder}/{Path.GetFileName(file)}";

    static IEnumerable<string> Files(string projectDir)
    {
        // (by its exact name, as ModOverlay goes by: Windows would take Music for it)
        var root = new DirectoryInfo(ModOverlay.Path(projectDir));
        var folder = root.Exists ? root.EnumerateDirectories().FirstOrDefault(found => found.Name == Folder) : null;
        return folder is null ? [] : folder.EnumerateFiles().Select(file => file.FullName)
            .Where(file => !Path.GetFileName(file).StartsWith('.')).Order(StringComparer.Ordinal);
    }
}
