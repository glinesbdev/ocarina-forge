using System.Text;

namespace OcarinaForge.Import;

/// <summary>Builds the game's kinds of sound files from made-up tones, for the unit tests.</summary>
public static class SyntheticSounds
{
    /// <summary>A tone, softer and louder in turn, as samples of 16 bits.</summary>
    public static short[] Tone(int samples, double hertz, double loud = 0.5, int rate = StreamFile.Rate) =>
        [.. Enumerable.Range(0, samples).Select(i => (short)(32767 * Wave(i, hertz, loud, rate)))];

    public static double Wave(int sample, double hertz, double loud = 0.5, int rate = StreamFile.Rate) =>
        loud * Math.Sin(2 * Math.PI * hertz * sample / rate) * (0.7 + 0.3 * Math.Sin(2 * Math.PI * 3 * sample / rate));

    /// <summary>A sound of the game's: 0.4 s of a tone, a channel each.</summary>
    public static byte[] Stream(int channels = 2, bool loops = true, double hertz = 220, int samples = 19200) =>
        StreamFile.Make([.. Enumerable.Range(0, channels).Select(c => Tone(samples, hertz * (c + 1)))], loops ? 0 : null);

    /// <summary>
    /// An archive with the headers of some sounds, in the given order.
    /// </summary>
    /// <param name="sounds">Each with its own file, and how many of its first samples the archive holds.</param>
    public static byte[] Archive(params (string Name, byte[] Stream, int Held)[] sounds)
    {
        var data = new List<byte>("BARS"u8.ToArray());
        U32(0); U32(0x0102FEFF); U32((uint)sounds.Length);
        foreach (var sound in sounds) U32(SoundBanks.Crc32(Encoding.UTF8.GetBytes(sound.Name)));
        int list = data.Count;
        foreach (var _ in sounds) { U32(0); U32(0); }
        for (int i = 0; i < sounds.Length; i++)
        {
            var (name, stream, held) = sounds[i];
            Align();
            Set(list + 8 * i, data.Count);
            // What is said of the sound: here nothing but its name, 8 bytes behind the place that says where.
            var about = new byte[0x24 + 8];
            "AMTA"u8.CopyTo(about);
            about[0x24] = 8;
            data.AddRange(about);
            data.AddRange(Encoding.UTF8.GetBytes(name));
            data.Add(0);
            Align();
            int at = data.Count, channels = StreamFile.U16(stream, 0x0E), header = StreamFile.First + channels * StreamFile.ChannelSize;
            Set(list + 8 * i + 4, at);
            data.AddRange(stream.Take(header));
            Align();
            if (held > 0) data[at + 0x0C] = 1;
            for (int c = 0; c < channels; c++)
            {
                int own = StreamFile.First + c * StreamFile.ChannelSize;
                Set(at + own + 0x0C, held);
                Set(at + own + 0x34, data.Count - at);
                if (held == 0) continue;
                data.AddRange(stream.Skip(StreamFile.I32(stream, own + 0x30)).Take(DspAdpcm.Size(held)));
                Align();
            }
        }
        Set(4, data.Count);
        return [.. data];

        void U32(uint value) => data.AddRange(BitConverter.GetBytes(value));
        void Set(int at, int value) { for (int i = 0; i < 4; i++) data[at + i] = (byte)(value >> 8 * i); }
        void Align() { while (data.Count % 0x40 != 0) data.Add(0); }
    }

    /// <summary>What a sound file's samples are, a channel each, as a player makes them.</summary>
    public static short[][] Played(byte[] file)
    {
        var (samples, stereo) = new SoundWave(file).Decode();
        int channels = stereo ? 2 : 1;
        return [.. Enumerable.Range(0, channels).Select(c => Enumerable.Range(0, samples.Length / 2 / channels)
            .Select(i => BitConverter.ToInt16(samples, 2 * (i * channels + c))).ToArray())];
    }

    /// <summary>The same file as the game reads it: by the header an archive has, but for the two values that are about the archive.</summary>
    public static byte[] ByArchive(byte[] stream, byte[] archive, string name)
    {
        var entry = new SoundArchive(archive).Entries.Single(entry => entry.Name == name);
        var read = (byte[])stream.Clone();
        archive.AsSpan(entry.At, StreamFile.First + StreamFile.U16(stream, 0x0E) * StreamFile.ChannelSize).CopyTo(read);
        return read;
    }

    /// <summary>How close one is to the other, in decibels: more is closer.</summary>
    public static double Decibels(short[] wanted, short[] had)
    {
        double loud = 0, off = 0;
        for (int i = 0; i < wanted.Length; i++)
        {
            loud += (double)wanted[i] * wanted[i];
            off += Math.Pow(wanted[i] - had[i], 2);
        }
        return off == 0 ? double.PositiveInfinity : 10 * Math.Log10(loud / off);
    }
}
