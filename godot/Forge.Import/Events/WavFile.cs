using System.Buffers.Binary;

namespace OcarinaForge.Import;

/// <summary>A .wav file, which is one of the two kinds of sound that a mod's scripts can play.</summary>
public static class WavFile
{
    /// <summary>Whether its samples are plain numbers, which Longshot reads. A packed one (ADPCM and the like) it does not.</summary>
    public static bool IsPlain(ReadOnlySpan<byte> data)
    {
        if (data.Length < 12 || !data[..4].SequenceEqual("RIFF"u8) || !data[8..12].SequenceEqual("WAVE"u8)) return false;
        for (int at = 12; at + 8 <= data.Length;)
        {
            int size = BinaryPrimitives.ReadInt32LittleEndian(data[(at + 4)..]);
            if (size < 0) return false;
            if (data[at..(at + 4)].SequenceEqual("fmt "u8))
            {
                if (size < 16 || at + 8 + size > data.Length) return false;
                var format = data.Slice(at + 8, size);
                int kind = BinaryPrimitives.ReadUInt16LittleEndian(format), bits = BinaryPrimitives.ReadUInt16LittleEndian(format[14..]);
                // (the long form says its kind further on)
                if (kind == 0xFFFE && size >= 26) kind = BinaryPrimitives.ReadUInt16LittleEndian(format[24..]);
                return kind == 1 ? bits is 8 or 16 or 24 or 32 : kind == 3 && bits == 32;
            }
            if (size > data.Length - at - 8) return false;
            at += 8 + size + (size & 1);
        }
        return false;
    }

    /// <summary>The sound with 16 bits a sample.</summary>
    public static byte[] Make(OwnSound sound)
    {
        int channels = sound.Channels.Count, size = 2 * channels * sound.Samples;
        if (size == 0) throw new ImportException("The sound is empty.");
        var data = new byte[44 + size];
        var file = data.AsSpan();
        "RIFF"u8.CopyTo(file);
        BinaryPrimitives.WriteInt32LittleEndian(file[4..], 36 + size);
        "WAVEfmt "u8.CopyTo(file[8..]);
        BinaryPrimitives.WriteInt32LittleEndian(file[16..], 16);
        BinaryPrimitives.WriteInt16LittleEndian(file[20..], 1);
        BinaryPrimitives.WriteInt16LittleEndian(file[22..], (short)channels);
        BinaryPrimitives.WriteInt32LittleEndian(file[24..], sound.Rate);
        BinaryPrimitives.WriteInt32LittleEndian(file[28..], sound.Rate * 2 * channels);
        BinaryPrimitives.WriteInt16LittleEndian(file[32..], (short)(2 * channels));
        BinaryPrimitives.WriteInt16LittleEndian(file[34..], 16);
        "data"u8.CopyTo(file[36..]);
        BinaryPrimitives.WriteInt32LittleEndian(file[40..], size);
        for (int i = 0, at = 44; i < sound.Samples; i++)
            for (int c = 0; c < channels; c++, at += 2)
                BinaryPrimitives.WriteInt16LittleEndian(file[at..], (short)Math.Clamp(MathF.Round(sound.Channels[c][i] * 32767), short.MinValue, short.MaxValue));
        return data;
    }
}
