using System.Buffers.Binary;

namespace OcarinaForge.Import;

/// <summary>
/// The game's long sounds, one a file (<c>Sound/Resource/Stream/&lt;name&gt;.bwav</c>): what one is like, and one made of the
/// author's own sound. The layout is in <c>docs/formats/sounds.md</c>, "A sound's file".
/// </summary>
public static class StreamFile
{
    public const string Folder = "Sound/Resource/Stream";

    /// <summary>The samples a second every one of the game's has.</summary>
    public const int Rate = 48000;

    internal const int First = 0x10, ChannelSize = 0x4C, Aligned = 0x40;

    public static string PathOf(string stream) => $"{Folder}/{stream}.bwav";

    /// <summary>What a file's header says.</summary>
    /// <param name="Kind">1 is the 4-bit kind nearly all are, 2 is Opus.</param>
    /// <param name="Crc">Of what the channels hold: the copies of the header in the archives have the same.</param>
    /// <param name="LoopStart">The sample it goes back to at its end, or null when it ends there.</param>
    public sealed record Header(int Kind, int Channels, int Rate, int Samples, uint Crc, int? LoopStart)
    {
        public double Seconds => (double)Samples / Rate;

        /// <summary>Why a sound of the author's cannot take its place, or null.</summary>
        public string? NotReplaced => Channels > 2 ? $"it has {Channels} channels, and Forge makes sounds of one or two"
            : Kind != 1 ? "it is kept in a way Forge does not write" + (Kind == 2 ? " (Opus)" : "") : null;
    }

    /// <param name="data">The file, or as much of its start as the header takes.</param>
    public static Header Read(ReadOnlySpan<byte> data)
    {
        if (data.Length < First + ChannelSize || !data[..4].SequenceEqual("BWAV"u8)) throw new ImportException("This is no sound file of the game's.");
        int rate = I32(data, First + 4), samples = I32(data, First + 8);
        if (rate <= 0 || samples < 0) throw new ImportException("The sound file has no length.");
        return new Header(U16(data, First), U16(data, 0x0E), rate, samples, (uint)I32(data, 8),
            I32(data, First + 0x3C) == -1 ? null : I32(data, First + 0x40));
    }

    /// <summary>The bytes of a file its header may take, for one with as many channels as any of the game's.</summary>
    public const int HeaderBytes = First + 16 * ChannelSize;

    /// <summary>Makes the file. The channels are worked on side by side.</summary>
    /// <param name="channels">One or two, as long as each other, at <see cref="Rate"/>.</param>
    /// <param name="loop">The sample it goes back to at its end, at the start of a frame (<see cref="DspAdpcm.FrameSamples"/>), or null.</param>
    public static byte[] Make(IReadOnlyList<short[]> channels, int? loop, CancellationToken stop = default)
    {
        int samples = channels[0].Length, count = channels.Count;
        if (samples == 0) throw new ArgumentException("The sound is empty.", nameof(channels));
        if (loop is { } back && (back < 0 || back >= samples || back % DspAdpcm.FrameSamples != 0))
            throw new ArgumentException("A loop starts at a whole frame of the sound.", nameof(loop));
        var made = new DspChannel[count];
        Parallel.For(0, count, c => made[c] = DspAdpcm.Encode(channels[c], loop, stop));
        int from = Align(First + count * ChannelSize), each = Align(made[0].Data.Length);
        var file = new byte[from + (count - 1) * each + made[^1].Data.Length];
        "BWAV"u8.CopyTo(file);
        Put16(file, 4, 0xFEFF);
        Put16(file, 6, 1);
        Put16(file, 0x0E, (ushort)count);
        uint crc = 0;
        for (int c = 0; c < count; c++)
        {
            int at = First + c * ChannelSize, to = from + c * each;
            Put16(file, at, 1);
            Put16(file, at + 2, (ushort)(count == 1 ? 2 : c)); // (in the middle, left, right)
            Put32(file, at + 4, Rate);
            Put32(file, at + 8, (uint)samples);
            Put32(file, at + 0x0C, (uint)samples);
            for (int i = 0; i < 16; i++) Put16(file, at + 0x10 + 2 * i, (ushort)made[c].Factors[i]);
            Put32(file, at + 0x30, (uint)to);
            Put32(file, at + 0x34, (uint)to);
            Put32(file, at + 0x38, 1);
            Put32(file, at + 0x3C, loop is null ? uint.MaxValue : (uint)samples);
            Put32(file, at + 0x40, (uint)(loop ?? 0));
            Put16(file, at + 0x44, made[c].LoopFrame);
            Put16(file, at + 0x46, (ushort)made[c].LoopOne);
            Put16(file, at + 0x48, (ushort)made[c].LoopTwo);
            made[c].Data.CopyTo(file, to);
            crc = Crc(made[c].Data, crc);
        }
        Put32(file, 8, crc);
        return file;
    }

    static readonly uint[] s_crc = [.. Enumerable.Range(0, 256).Select(value =>
    {
        uint crc = (uint)value;
        for (int bit = 0; bit < 8; bit++) crc = (crc & 1) != 0 ? crc >> 1 ^ 0xEDB88320 : crc >> 1;
        return crc;
    })];

    /// <summary>CRC-32 of these bytes behind those that gave <paramref name="before"/>.</summary>
    static uint Crc(ReadOnlySpan<byte> data, uint before)
    {
        uint crc = ~before;
        foreach (byte value in data) crc = crc >> 8 ^ s_crc[(byte)crc ^ value];
        return ~crc;
    }

    internal static int Align(int size) => (size + Aligned - 1) / Aligned * Aligned;
    internal static int U16(ReadOnlySpan<byte> data, int at) => BinaryPrimitives.ReadUInt16LittleEndian(data[at..]);
    internal static int I32(ReadOnlySpan<byte> data, int at) => BinaryPrimitives.ReadInt32LittleEndian(data[at..]);
    internal static void Put16(byte[] data, int at, ushort value) => BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(at), value);
    internal static void Put32(byte[] data, int at, uint value) => BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(at), value);
}
