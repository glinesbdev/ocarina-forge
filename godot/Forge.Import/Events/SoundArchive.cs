using System.Text;

namespace OcarinaForge.Import;

/// <summary>
/// One of the game's sound archives (<c>Sound/Resource/*.bars.zs</c>, magic <c>BARS</c>), as far as it is about the long
/// sounds of <see cref="StreamFile"/>: the game reads how one is to be played from the copy of its header in here, and not
/// from the sound's own file. So a replaced sound needs both. The layout is in <c>docs/formats/sounds.md</c>, "The archives".
/// </summary>
public sealed class SoundArchive
{
    const int Count = 0x0C, List = 0x10, Name = 0x24;

    /// <param name="At">Where its copy begins.</param>
    /// <param name="Held">How many of its first samples the archive holds, 0 when it holds the header alone.</param>
    public sealed record Entry(string Name, int At, uint Crc, int Held);

    readonly byte[] _data;

    /// <summary>The sounds whose header it holds.</summary>
    public IReadOnlyList<Entry> Entries { get; }

    public SoundArchive(byte[] data)
    {
        _data = data;
        if (data.Length < List || !data.AsSpan(0, 4).SequenceEqual("BARS"u8)) throw new ImportException("This is no sound archive of the game's.");
        int count = StreamFile.I32(data, Count);
        if (count < 0 || List + 12L * count > data.Length) throw new ImportException("The sound archive is cut off.");
        var found = new List<Entry>();
        for (int i = 0; i < count; i++)
        {
            int about = StreamFile.I32(data, List + 4 * count + 8 * i), at = StreamFile.I32(data, List + 4 * count + 8 * i + 4);
            if (at == -1) continue;
            if (about < 0 || about + Name + 4 > data.Length || at < 0 || at + StreamFile.First + StreamFile.ChannelSize > data.Length
                || !data.AsSpan(about, 4).SequenceEqual("AMTA"u8) || !data.AsSpan(at, 4).SequenceEqual("BWAV"u8))
                throw new ImportException("The sound archive has a sound outside it.");
            long text = (long)about + Name + (uint)StreamFile.I32(data, about + Name);
            int length = text < data.Length ? data.AsSpan((int)text).IndexOf((byte)0) : -1;
            if (length <= 0) throw new ImportException("The sound archive has a sound with no name.");
            // (all of a sound may be in the archive, and then there is no file of its own that the game reads)
            found.Add(new Entry(Encoding.UTF8.GetString(data, (int)text, length), at, (uint)StreamFile.I32(data, at + 8), StreamFile.I32(data, at + StreamFile.First + 0x0C)));
        }
        Entries = found;
    }

    /// <summary>The archive with a sound's own header in place of its copy, and the sound's first samples where it holds those.</summary>
    /// <param name="stream">The new file of the sound (<see cref="StreamFile.Make"/>), with as many channels as the game's.</param>
    public static void Put(byte[] archive, Entry entry, byte[] stream)
    {
        int channels = StreamFile.U16(stream, 0x0E), at = entry.At;
        if (StreamFile.U16(archive, at + 0x0E) != channels) throw new ImportException($"{entry.Name} has another number of channels.");
        stream.AsSpan(8, 4).CopyTo(archive.AsSpan(at + 8));
        for (int c = 0; c < channels; c++)
        {
            int own = StreamFile.First + c * StreamFile.ChannelSize, copy = at + own;
            stream.AsSpan(own, 2).CopyTo(archive.AsSpan(copy));
            stream.AsSpan(own + 4, 8).CopyTo(archive.AsSpan(copy + 4));
            stream.AsSpan(own + 0x10, 0x24).CopyTo(archive.AsSpan(copy + 0x10));
            stream.AsSpan(own + 0x38, StreamFile.ChannelSize - 0x38).CopyTo(archive.AsSpan(copy + 0x38));
            // (how many samples are held at +0x0C, and where in the copy at +0x34, stay the archive's)
            if (entry.Held == 0) continue;
            int size = DspAdpcm.Size(entry.Held), from = StreamFile.I32(stream, own + 0x30), to = at + StreamFile.I32(archive, copy + 0x34);
            if (StreamFile.I32(stream, own + 8) < entry.Held || from + size > stream.Length || to + size > archive.Length)
                throw new ImportException($"{entry.Name} is shorter than what the game keeps of it at hand.");
            stream.AsSpan(from, size).CopyTo(archive.AsSpan(to));
        }
    }
}
