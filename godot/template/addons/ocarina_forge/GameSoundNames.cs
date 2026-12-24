using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// The sounds and music the game's events play (<see cref="EventSounds"/>), for a search box: read once in the background,
/// away from the editor's thread, and kept for the session.
/// </summary>
public static class GameSoundNames
{
    static volatile List<EventSound>? s_known;
    static string s_for = "";
    static volatile bool s_reading;

    /// <summary>Starts reading the names, once for each dump.</summary>
    public static void Request(string dumpPath)
    {
        if (dumpPath.Length == 0 || s_reading || s_for == dumpPath) return;
        s_reading = true;
        s_for = dumpPath;
        s_known = null;
        Task.Run(() =>
        {
            try { s_known = EventSounds.Read(DumpFolder.Open(dumpPath)); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ImportException or InvalidOperationException) { s_known = []; }
            finally { s_reading = false; }
        });
    }

    /// <summary>What is known now; empty while they are read.</summary>
    public static IEnumerable<EventSound> Of(bool music) => s_known?.Where(sound => sound.Music == music) ?? [];

    public static string ScenesOf(string name) => string.Join(' ', s_known?.Where(sound => sound.Name == name).SelectMany(sound => sound.Scenes.Append(sound.File)) ?? []);

    public static EventSound? Find(string name, bool music) => Of(music).FirstOrDefault(sound => sound.Name == name);

    /// <summary>A sound to hear in the editor, made of the dump's file and kept nowhere. Null, with why, when it cannot be.</summary>
    public static AudioStreamWav? Hear(string name, bool music, out string why)
    {
        why = s_reading ? "The list of sounds is still being read. Try again in a moment." : $"The game's file for \"{name}\" is not known, so it cannot be heard here.";
        if (Find(name, music) is not { File.Length: > 0 } sound) return null;
        if (EventSounds.Wave(DumpFolder.Open(s_for), sound.File) is not { CanBeHeard: true } wave) { why = $"{sound.File} is of a kind Forge does not play."; return null; }
        var (samples, stereo) = wave.Decode();
        return new AudioStreamWav { Format = AudioStreamWav.FormatEnum.Format16Bits, MixRate = wave.Rate, Stereo = stereo, Data = samples };
    }
}
