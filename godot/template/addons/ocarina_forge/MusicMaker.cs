using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// Makes the author's sounds into the game's kind (<see cref="OwnMusic"/>). Godot reads the file, so whatever it plays can be
/// used, with the loop that is set in its Import tab.
/// </summary>
internal static class MusicMaker
{
    /// <summary>What an export does first: makes each sound that is not made yet, and forgets those no longer used.</summary>
    /// <remarks>Why one could not be made is kept beside where it would be, and the export says it (<see cref="OwnMusic.WhyNotMade"/>).</remarks>
    public static void Prepare(DumpFolder dump, string projectDir)
    {
        var used = new List<string>();
        foreach (var piece in OwnMusic.All(projectDir))
        {
            // (one that cannot be replaced, the export says)
            if (GameStreams.Header(dump, piece.Stream) is not { NotReplaced: null } header || OwnMusic.Made(projectDir, piece, header.Channels, header.LoopStart is not null) is not { } path) continue;
            used.Add(path);
            if (!System.IO.File.Exists(path)) Make(piece, path, header);
        }
        OwnMusic.Tidy(projectDir, used);
    }

    static void Make(OwnPiece piece, string path, StreamFile.Header header)
    {
        string? why;
        try
        {
            if (Read(piece, out why) is { } sound)
            {
                // (nobody could say of a file Godot does not import that it goes round, so it does where the game's does)
                if (!piece.Chosen && header.LoopStart is not null) sound = sound with { LoopStart = sound.LoopStart ?? 0 };
                OwnMusic.Make(path, sound, header.Channels);
            }
        }
        catch (Exception ex) when (ex is ImportException or IOException or UnauthorizedAccessException) { why = ex.Message.TrimEnd('.'); }
        if (why is not null) OwnMusic.Failed(path, why);
    }

    /// <summary>
    /// Makes one in the background as soon as it is chosen, so that the export has nothing to wait for. A sound that cannot
    /// be made is said by <paramref name="done"/>, on the editor's thread.
    /// </summary>
    public static void Later(DumpFolder dump, string projectDir, OwnPiece piece, Action<string?>? done = null)
    {
        if (GameStreams.Header(dump, piece.Stream) is not { NotReplaced: null } header) return;
        // Godot loads it here, and only its samples are worked on elsewhere.
        var stream = Load(piece, out string? why);
        Task.Run(() =>
        {
            using var held = stream;
            if (OwnMusic.Made(projectDir, piece, header.Channels) is not { } path || System.IO.File.Exists(path)) return null;
            if (stream is null) { OwnMusic.Failed(path, why!); return why; }
            try
            {
                if (Read(stream, out why) is { } sound) { OwnMusic.Make(path, sound, header.Channels); return null; }
            }
            catch (Exception ex) when (ex is ImportException or IOException or UnauthorizedAccessException) { why = ex.Message.TrimEnd('.'); }
            OwnMusic.Failed(path, why!);
            return why;
        }).ContinueWith(task => { if (done is not null) Callable.From(() => done(task.IsCompletedSuccessfully ? task.Result : null)).CallDeferred(); });
    }

    public static OwnSound? Read(OwnPiece piece, out string? why)
    {
        using var stream = Load(piece, out why);
        return stream is null ? null : Read(stream, out why);
    }

    /// <summary>The sound as Godot has it. A file of <c>mod/music</c> is read as it is, since Godot does not import it.</summary>
    static AudioStream? Load(OwnPiece piece, out string? why)
    {
        why = null;
        if (piece.Chosen)
        {
            if (ResourceLoader.Exists(piece.Source, nameof(AudioStream)) && ResourceLoader.Load<AudioStream>(piece.Source, cacheMode: ResourceLoader.CacheMode.Ignore) is { } imported) return imported;
            why = "Godot does not read it as a sound";
            return null;
        }
        AudioStream? read = Path.GetExtension(piece.File).ToLowerInvariant() switch
        {
            ".ogg" => IsOgg(piece.File) ? AudioStreamOggVorbis.LoadFromFile(piece.File) : null,
            ".mp3" => AudioStreamMP3.LoadFromFile(piece.File),
            _ => AudioStreamWav.LoadFromFile(piece.File),
        };
        if (read is null || read.GetLength() <= 0) why = "it is no sound Godot can read";
        return why is null ? read : null;
    }

    /// <summary>Godot says several errors in red of a file that only ends like one.</summary>
    static bool IsOgg(string file)
    {
        using var stream = System.IO.File.OpenRead(file);
        var start = new byte[64];
        int read = stream.ReadAtLeast(start, start.Length, throwOnEndOfStream: false);
        return start.AsSpan(0, read).IndexOf("vorbis"u8) >= 0;
    }

    /// <summary>The sound's samples, at its own samples a second. Null, with why, when Godot does not say how many those are.</summary>
    public static OwnSound? Read(AudioStream stream, out string? why)
    {
        why = null;
        switch (stream)
        {
            case AudioStreamWav wav:
                int all = (int)Math.Round(wav.GetLength() * wav.MixRate);
                bool loops = wav.LoopMode != AudioStreamWav.LoopModeEnum.Disabled;
                // (the Import tab's -1, the end, comes out one sample before it)
                int end = loops && wav.LoopEnd > 0 && wav.LoopEnd < all - 1 ? wav.LoopEnd : all;
                if (wav.LoopMode is AudioStreamWav.LoopModeEnum.Pingpong or AudioStreamWav.LoopModeEnum.Backward)
                {
                    why = "it loops backward, which the game cannot. Choose Forward as its loop mode in the Import tab";
                    return null;
                }
                if (wav.Format is AudioStreamWav.FormatEnum.Format16Bits or AudioStreamWav.FormatEnum.Format8Bits)
                    return new OwnSound(Plain(wav, end), wav.MixRate, loops ? Math.Clamp(wav.LoopBegin, 0, Math.Max(0, end - 1)) : null);
                using (var once = (AudioStreamWav)wav.Duplicate())
                {
                    once.LoopMode = AudioStreamWav.LoopModeEnum.Disabled;
                    return new OwnSound(Mix(once, wav.MixRate, end), wav.MixRate, loops ? Math.Clamp(wav.LoopBegin, 0, Math.Max(0, end - 1)) : null);
                }
            case AudioStreamOggVorbis ogg:
                using (var vorbis = (AudioStreamOggVorbis)ogg.Duplicate())
                {
                    vorbis.Loop = false;
                    return Looped(vorbis, (int)Math.Round(ogg.PacketSequence.SamplingRate), ogg.Loop, ogg.LoopOffset);
                }
            case AudioStreamMP3 mp3:
                if (RateOf(mp3.Data) is not { } rate) { why = "Forge does not find how many samples a second it has"; return null; }
                using (var song = (AudioStreamMP3)mp3.Duplicate())
                {
                    song.Loop = false;
                    return Looped(song, rate, mp3.Loop, mp3.LoopOffset);
                }
            default:
                why = $"it is of a kind Forge does not make music of ({stream.GetClass()}). Use a .wav, .ogg or .mp3 file";
                return null;
        }
    }

    static OwnSound Looped(AudioStream stream, int rate, bool loops, double offset)
    {
        int samples = (int)Math.Round(stream.GetLength() * rate);
        return new OwnSound(Mix(stream, rate, samples), rate, loops ? Math.Clamp((int)Math.Round(offset * rate), 0, Math.Max(0, samples - 1)) : null);
    }

    static List<float[]> Plain(AudioStreamWav wav, int samples)
    {
        byte[] data = wav.Data;
        int channels = wav.Stereo ? 2 : 1, size = wav.Format == AudioStreamWav.FormatEnum.Format16Bits ? 2 : 1;
        samples = Math.Min(samples, data.Length / size / channels);
        var made = Enumerable.Range(0, channels).Select(_ => new float[samples]).ToList();
        for (int i = 0; i < samples; i++)
            for (int c = 0; c < channels; c++)
            {
                int at = i * channels + c;
                made[c][i] = size == 2 ? BitConverter.ToInt16(data, 2 * at) / 32768f : (sbyte)data[at] / 128f;
            }
        return made;
    }

    /// <summary>Plays the sound into memory, each of its samples once, as fast as it goes.</summary>
    static List<float[]> Mix(AudioStream stream, int rate, int samples)
    {
        // Godot puts two samples of silence before it, as it tells each from the two around it.
        const int late = 2;
        // Godot steps through a sound by its samples a second against the computer's, in a fraction that is cut off: a
        // little more than 1 is exactly 1 to it, and a little less would not be.
        float step = (float)((double)AudioServer.GetMixRate() / rate * (1 + 1.0 / (1 << 18)));
        var left = new float[samples];
        var right = new float[samples];
        bool one = true;
        using var playing = stream.InstantiatePlayback();
        playing.Start();
        for (int at = -late; at < samples;)
        {
            var mixed = playing.MixAudio(step, Math.Min(16384, samples - at));
            if (mixed.Length == 0) break;
            foreach (var frame in mixed)
            {
                if (at >= 0 && at < samples) { (left[at], right[at]) = (frame.X, frame.Y); one &= frame.X == frame.Y; }
                at++;
            }
        }
        playing.Stop();
        return one ? [left] : [left, right];
    }

    static readonly int[] s_mpegRates = [44100, 48000, 32000];

    /// <summary>The samples a second of an MP3, from the first two of its frames that follow on each other.</summary>
    static int? RateOf(byte[] data)
    {
        int start = 0;
        // (a tag before the sound says how long it is, in 7 bits a byte)
        if (data.Length > 10 && data[0] == 'I' && data[1] == 'D' && data[2] == '3')
            start = 10 + (data[6] << 21 | data[7] << 14 | data[8] << 7 | data[9]);
        for (int at = start; at + 4 < data.Length; at++)
        {
            if (Frame(at) is not { } first || Frame(at + first.Size) is not { } next || next.Rate != first.Rate) continue;
            return first.Rate;
        }
        return null;

        (int Rate, int Size)? Frame(int at)
        {
            if (at < 0 || at + 4 > data.Length || data[at] != 0xFF || (data[at + 1] & 0xE0) != 0xE0) return null;
            int version = data[at + 1] >> 3 & 3, layer = data[at + 1] >> 1 & 3, bits = data[at + 2] >> 4, rate = data[at + 2] >> 2 & 3;
            if (version == 1 || layer != 1 || bits is 0 or 15 || rate == 3) return null; // (layer 3 alone)
            int[] kilobits = version == 3 ? [0, 32, 40, 48, 56, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320] : [0, 8, 16, 24, 32, 40, 48, 56, 64, 80, 96, 112, 128, 144, 160];
            int hertz = s_mpegRates[rate] / (version == 3 ? 1 : version == 2 ? 2 : 4);
            return (hertz, (version == 3 ? 144 : 72) * kilobits[bits] * 1000 / hertz + (data[at + 2] >> 1 & 1));
        }
    }
}
