using System.Buffers.Binary;
using System.Numerics;
using System.Text;

namespace OcarinaForge.Import;

/// <summary>MurmurHash3 x86 32 with seed 0. The game data list keys each flag by this hash of its name.</summary>
public static class Murmur3
{
    public static uint Hash32(string text) => Hash32(Encoding.UTF8.GetBytes(text));

    public static uint Hash32(ReadOnlySpan<byte> data)
    {
        uint hash = 0;
        int at = 0;
        for (; at + 4 <= data.Length; at += 4)
        {
            hash ^= Mix(BinaryPrimitives.ReadUInt32LittleEndian(data[at..]));
            hash = unchecked(BitOperations.RotateLeft(hash, 13) * 5 + 0xE6546B64);
        }
        uint tail = 0;
        for (int i = data.Length - 1; i >= at; i--) tail = (tail << 8) | data[i];
        if (at < data.Length) hash ^= Mix(tail);
        hash ^= (uint)data.Length;
        hash ^= hash >> 16;
        hash = unchecked(hash * 0x85EBCA6B);
        hash ^= hash >> 13;
        hash = unchecked(hash * 0xC2B2AE35);
        return hash ^ (hash >> 16);

        static uint Mix(uint block) => unchecked(BitOperations.RotateLeft(block * 0xCC9E2D51, 15) * 0x1B873593);
    }
}
