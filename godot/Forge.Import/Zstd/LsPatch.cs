using System.Buffers.Binary;
using System.Security.Cryptography;

namespace OcarinaForge.Import;

/// <summary>
/// Longshot's asset patch (<c>.lspatch</c>, version 1): a file's changes against the game's file it was made from, of
/// their decompressed bytes. A head of 100 bytes (<c>LSPATCH\0</c>, the version, both lengths and SHA-256s, the body's
/// length), then one zstd frame made without a dictionary: <c>ops_len</c>, the ops, the added bytes. Each op is varints:
/// bytes added, bytes copied, and when it copies, the zigzag step from the last copy's end to where the copy starts.
/// Longshot's <c>docs/modding/lspatch.md</c> is the format.
/// </summary>
public static class LsPatch
{
    const int Head = 100, Block = 16;

    /// <summary>The patch that makes <paramref name="result"/> of <paramref name="original"/>.</summary>
    public static byte[] Make(byte[] original, byte[] result)
    {
        var ops = new MemoryStream();
        var added = new MemoryStream();
        // (each aligned block of the original by its bytes, the first of equal ones)
        var blocks = new Dictionary<(ulong, ulong), int>();
        for (int at = 0; at + Block <= original.Length; at += Block)
            blocks.TryAdd(Key(original, at), at);
        long lastEnd = 0;
        int pending = 0, i = 0;
        while (i + Block <= result.Length)
        {
            if (!blocks.TryGetValue(Key(result, i), out int from))
            {
                i++;
                continue;
            }
            // (the match grown backward into what is pending, then forward as far as the bytes agree)
            int back = 0;
            while (back < i - pending && from - back > 0 && original[from - back - 1] == result[i - back - 1]) back++;
            int start = i - back, source = from - back, length = back + Block;
            while (start + length < result.Length && source + length < original.Length
                   && original[source + length] == result[start + length]) length++;
            Op(start - pending, length, source);
            added.Write(result, pending, start - pending);
            pending = i = start + length;
        }
        if (pending < result.Length)
        {
            Op(result.Length - pending, 0, 0);
            added.Write(result, pending, result.Length - pending);
        }

        var body = new MemoryStream();
        Varint(body, (ulong)ops.Length);
        ops.WriteTo(body);
        added.WriteTo(body);
        byte[] frame = ZstdFrames.Compress(body.ToArray());
        var patch = new byte[Head + frame.Length];
        "LSPATCH\0"u8.CopyTo(patch);
        BinaryPrimitives.WriteUInt32LittleEndian(patch.AsSpan(8), 1);
        BinaryPrimitives.WriteUInt64LittleEndian(patch.AsSpan(12), (ulong)original.Length);
        BinaryPrimitives.WriteUInt64LittleEndian(patch.AsSpan(20), (ulong)result.Length);
        SHA256.HashData(original).CopyTo(patch, 28);
        SHA256.HashData(result).CopyTo(patch, 60);
        BinaryPrimitives.WriteUInt64LittleEndian(patch.AsSpan(92), (ulong)frame.Length);
        frame.CopyTo(patch, Head);
        return patch;

        void Op(int add, int copy, int source)
        {
            Varint(ops, (ulong)add);
            Varint(ops, (ulong)copy);
            if (copy == 0) return;
            long step = source - lastEnd;
            Varint(ops, (ulong)((step << 1) ^ (step >> 63)));
            lastEnd = source + copy;
        }
    }

    /// <summary>How many bytes of the result a patch holds itself, rather than copies from the original.</summary>
    public static int Added(byte[] patch)
    {
        byte[] body = ZstdFrames.Decompress(patch[Head..], null);
        int at = 0, shift = 0;
        ulong ops = 0;
        for (byte part = 0x80; (part & 0x80) != 0; shift += 7)
        {
            part = body[at++];
            ops |= (ulong)(part & 0x7f) << shift;
        }
        return body.Length - at - (int)ops;
    }

    /// <summary>The file a patch makes of <paramref name="original"/>, with every check Longshot makes; throws when one fails.</summary>
    public static byte[] Apply(byte[] original, byte[] patch)
    {
        if (patch.Length < Head || !patch.AsSpan(0, 8).SequenceEqual("LSPATCH\0"u8)
            || BinaryPrimitives.ReadUInt32LittleEndian(patch.AsSpan(8)) != 1)
            throw new ImportException("not an asset patch of version 1");
        ulong originalLength = BinaryPrimitives.ReadUInt64LittleEndian(patch.AsSpan(12));
        ulong resultLength = BinaryPrimitives.ReadUInt64LittleEndian(patch.AsSpan(20));
        if ((ulong)patch.Length != Head + BinaryPrimitives.ReadUInt64LittleEndian(patch.AsSpan(92)))
            throw new ImportException("the patch's length is not its head's");
        if ((ulong)original.Length != originalLength || !SHA256.HashData(original).AsSpan().SequenceEqual(patch.AsSpan(28, 32)))
            throw new ImportException("the patch was made from another version of the file");
        byte[] body = ZstdFrames.Decompress(patch[Head..], null);
        int at = 0;
        ulong opsLength = Read();
        int opsEnd = at + checked((int)opsLength), next = opsEnd;
        var result = new MemoryStream();
        long lastEnd = 0;
        while (at < opsEnd)
        {
            ulong add = Read(), copy = Read();
            if (add == 0 && copy == 0) throw new ImportException("an op that does nothing");
            result.Write(body, next, checked((int)add));
            next += (int)add;
            if (copy == 0) continue;
            ulong zig = Read();
            long from = lastEnd + ((long)(zig >> 1) ^ -(long)(zig & 1));
            if (from < 0 || from + (long)copy > original.Length) throw new ImportException("a copy past the original");
            result.Write(original, (int)from, (int)copy);
            lastEnd = from + (long)copy;
        }
        if (next != body.Length) throw new ImportException("added bytes are left over");
        byte[] made = result.ToArray();
        if ((ulong)made.Length != resultLength || !SHA256.HashData(made).AsSpan().SequenceEqual(patch.AsSpan(60, 32)))
            throw new ImportException("the patch is damaged");
        return made;

        ulong Read()
        {
            ulong value = 0;
            for (int shift = 0; ; shift += 7)
            {
                byte b = body[at++];
                value |= (ulong)(b & 0x7F) << shift;
                if (b < 0x80) return value;
            }
        }
    }

    static (ulong, ulong) Key(byte[] data, int at) =>
        (BinaryPrimitives.ReadUInt64LittleEndian(data.AsSpan(at)), BinaryPrimitives.ReadUInt64LittleEndian(data.AsSpan(at + 8)));

    static void Varint(Stream stream, ulong value)
    {
        while (value >= 0x80)
        {
            stream.WriteByte((byte)(value | 0x80));
            value >>= 7;
        }
        stream.WriteByte((byte)value);
    }
}
