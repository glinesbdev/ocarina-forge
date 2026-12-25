using System.Buffers.Binary;

namespace OcarinaForge.Import;

/// <summary>
/// A sound file of the game's (<c>Sound/Resource/Stream/*.bwav</c>), read to know how long it is and to hear it in the
/// editor. The layout is in <c>docs/formats/sounds.md</c>, "Which sounds an event knows". Nothing of it is written to a project.
/// </summary>
public sealed class SoundWave
{
    const int Channel = 0x10, ChannelSize = 0x4C, FrameBytes = 8, FrameSamples = 14;

    readonly byte[] _data;
    readonly int _channels, _codec, _samples;

    public SoundWave(byte[] data)
    {
        _data = data;
        if (data.Length < Channel || !data.AsSpan(0, 4).SequenceEqual("BWAV"u8)) throw new ImportException("This is no sound file of the game's.");
        _channels = U16(0x0E);
        if (_channels == 0 || Channel + _channels * ChannelSize > data.Length) throw new ImportException("The sound file is cut off.");
        _codec = U16(Channel);
        Rate = (int)U32(Channel + 4);
        _samples = (int)U32(Channel + 8);
        Loops = U32(Channel + 0x3C) != uint.MaxValue;
        if (Rate <= 0 || _samples < 0) throw new ImportException("The sound file has no length.");
    }

    public int Rate { get; }
    public bool Loops { get; }
    public double Seconds => (double)_samples / Rate;

    /// <summary>Whether it can be made into samples: plain ones, and the 4-bit kind that nearly all are.</summary>
    public bool CanBeHeard => _codec is 0 or 1;

    /// <summary>16-bit samples, of its first channel, or of two in turn.</summary>
    public (byte[] Samples, bool Stereo) Decode()
    {
        if (!CanBeHeard) throw new ImportException($"Forge does not read sounds of kind {_codec}.");
        int channels = Math.Min(2, _channels);
        var made = new byte[_samples * 2 * channels];
        for (int c = 0; c < channels; c++)
        {
            int at = Channel + c * ChannelSize, from = (int)U32(at + 0x30), i = 0, one = 0, two = 0;
            void Put(int value) => BinaryPrimitives.WriteInt16LittleEndian(made.AsSpan(2 * (i++ * channels + c)), (short)value);
            if (_codec == 0)
            {
                while (i < _samples && from + 2 * i + 2 <= _data.Length) Put(BinaryPrimitives.ReadInt16LittleEndian(_data.AsSpan(from + 2 * i)));
                continue;
            }
            // Each 8 bytes: which two factors and how far to shift, then 14 samples of 4 bits, each told from the two before it.
            for (int frame = from; i < _samples && frame + FrameBytes <= _data.Length; frame += FrameBytes)
            {
                int scale = 1 << (_data[frame] & 15), pair = at + 0x10 + 4 * (_data[frame] >> 4 & 7);
                int first = BinaryPrimitives.ReadInt16LittleEndian(_data.AsSpan(pair)), second = BinaryPrimitives.ReadInt16LittleEndian(_data.AsSpan(pair + 2));
                for (int s = 0; s < FrameSamples && i < _samples; s++)
                {
                    int bits = _data[frame + 1 + s / 2] >> (s % 2 == 0 ? 4 : 0) & 15;
                    long value = (((long)(bits > 7 ? bits - 16 : bits) * scale << 11) + 1024 + (long)first * one + (long)second * two) >> 11;
                    (two, one) = (one, (int)Math.Clamp(value, short.MinValue, short.MaxValue));
                    Put(one);
                }
            }
        }
        return (made, channels == 2);
    }

    int U16(int at) => BinaryPrimitives.ReadUInt16LittleEndian(_data.AsSpan(at));
    uint U32(int at) => BinaryPrimitives.ReadUInt32LittleEndian(_data.AsSpan(at));
}
