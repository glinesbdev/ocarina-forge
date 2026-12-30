using OcarinaForge.Import;

namespace OcarinaForge.Project;

public static partial class ModParts
{
    static readonly IModPart[] Audio = [new MusicPart(), new MapSounds(), new PlacedSoundsPart(), new ActorSoundsPart()];
}

/// <summary>
/// The author's music in place of the game's (<see cref="OwnMusic"/>): the sound's own file whole, as it is the author's,
/// and what the game's archives know of it, which is a patch of the game's file. Without that the game plays it with static
/// and too low, as it goes by the old sound's header. So none of it is a <c>sound()</c> of Longshot's, which has only the first.
/// </summary>
sealed class MusicPart : IModPart
{
    /// <summary>The folder of <c>mod/</c> whose files are each named for the sound of the game's they are played in place of.</summary>
    public const string Folder = "music";

    public ModTurn Turn => ModTurn.AfterTalk;
    public bool Any(string projectDir) => File.Exists(OwnMusic.Path(projectDir)) || OwnMusic.Files(projectDir).Any();

    public void Add(ModBuild mod)
    {
        // (for an older Longshot ModOverlay says it, of the music and the textures together)
        if (!mod.Current) return;
        var pieces = OwnMusic.All(mod.ProjectDir, mod.Warnings);
        pieces = [.. pieces.Where(piece => piece.Chosen || Problem(mod.Dump, $"{Folder}/{Path.GetFileName(piece.File)}") is null)];
        var own = OwnContent.Of(mod.Files, mod.Manifest);
        // A file the author's own module names has to be in the mod for it.
        foreach (var piece in pieces.Where(piece => !piece.Chosen))
            if (own is not null && ($"{Folder}/{Path.GetFileName(piece.File)}" is var path) && own.Says("sound", path)) mod.Files.Add((path, File.ReadAllBytes(piece.File)));
        if (pieces.Count == 0) return;
        if (mod.Copies is null)
        {
            mod.Warnings.Add($"Your music ({string.Join(", ", pieces.Select(piece => piece.Source).Distinct())}) is not exported, because Use game files "
                + "where patches cannot is off: the game also has to be told of each piece in a sound file of its own.");
            return;
        }
        var changed = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var piece in pieces)
        {
            if (own?.Says("sound", piece.Stream) == true)
            {
                mod.Warnings.Add($"{piece.Source}: your own {own.Path} has a sound() of {piece.Stream}, so Forge leaves that one to you. It is likely to crackle: the game goes by what "
                    + "its sound archive says of the old sound, which sound() does not change and Forge does. Take the sound() out to have Forge do it.");
                continue;
            }
            if (Why(mod, piece, out byte[] made) is { } why) mod.Warnings.Add($"{piece.Source}: not exported in place of {piece.Stream}: {why}.");
            else
            {
                foreach (var (archive, entry) in GameStreams.Archives(mod.Dump)[piece.Stream])
                    SoundArchive.Put(changed.TryGetValue(archive, out var data) ? data : changed[archive] = mod.Dump.Read(archive), entry, made);
                mod.Files.Add(($"romfs/{StreamFile.PathOf(piece.Stream)}", made));
                if (StreamFile.Read(made).LoopStart is null && GameStreams.Header(mod.Dump, piece.Stream) is { LoopStart: not null })
                    mod.Warnings.Add($"{piece.Source}: it is played once and then there is silence, where the game's {piece.Stream} goes on. "
                        + "Turn its loop on in Godot's Import tab, and press Reimport.");
            }
        }
        foreach (var (archive, data) in changed) mod.Copies.Add(new GameCopy($"romfs/{archive}", mod.Dump.Pack(archive, data), "what the game knows of your music"));
    }

    /// <summary>Why a piece cannot be in the mod, or null with the sound to put there.</summary>
    static string? Why(ModBuild mod, OwnPiece piece, out byte[] made)
    {
        made = [];
        if (GameStreams.NotReplaced(mod.Dump, piece.Stream) is { } why) return why;
        var header = GameStreams.Header(mod.Dump, piece.Stream)!;
        if (OwnMusic.Made(mod.ProjectDir, piece, header.Channels, header.LoopStart is not null) is not { } path)
            return File.Exists(piece.File) ? "Godot has not imported it as a sound yet. Open the project in Godot once" : "the file is not there";
        if (!File.Exists(path)) return OwnMusic.WhyNotMade(path);
        string file = $"romfs/{StreamFile.PathOf(piece.Stream)}";
        if (mod.Files.Any(other => other.Path == file || other.Path == file + ".lspatch")) return $"your {ModOverlay.Folder}/ folder has {file}";
        made = File.ReadAllBytes(path);
        return null;
    }

    /// <summary>Why a file in <c>mod/music</c> cannot be in the mod, or null when it can.</summary>
    /// <param name="path">Its path in the mod.</param>
    public static string? Problem(DumpFolder dump, string path)
    {
        string stream = Path.GetFileNameWithoutExtension(path);
        if (path.Split('/').Length != 2 || !OwnMusic.IsSound(path)) return "Music is music/<stream>.ogg, .wav or .mp3.";
        return dump.Exists(StreamFile.PathOf(stream)) ? null
            : $"The game has no stream called {stream}: its streams are the files of Sound/Resource/Stream.";
    }
}
