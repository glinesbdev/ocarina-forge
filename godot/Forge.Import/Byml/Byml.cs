using System.Buffers.Binary;
using System.Text;

namespace OcarinaForge.Import;

/// <summary>BYML version 7, little endian (<c>YB</c>) or big endian (<c>BY</c>). Hash maps are kept.</summary>
public static class Byml
{
    public static object? Load(ReadOnlySpan<byte> data)
    {
        bool big = data.Length >= 16 && data[0] == (byte)'B' && data[1] == (byte)'Y';
        if (data.Length < 16 || (!big && (data[0] != (byte)'Y' || data[1] != (byte)'B')))
            throw new ImportException("not a BYML (expected magic YB or BY)");
        var bytes = data.ToArray();
        var reader = new Reader(bytes, big);
        int keysAt = (int)reader.U32(4);
        int stringsAt = (int)reader.U32(8);
        int rootAt = (int)reader.U32(12);
        reader.Keys = keysAt != 0 ? reader.Table(keysAt) : new List<string>();
        reader.Strings = stringsAt != 0 ? reader.Table(stringsAt) : new List<string>();
        if (rootAt == 0) return null;
        return reader.Node(bytes[rootAt], rootAt);
    }

    sealed class Reader
    {
        readonly byte[] _data;
        readonly bool _big;
        public List<string> Keys = new();
        public List<string> Strings = new();

        public Reader(byte[] data, bool big)
        {
            _data = data;
            _big = big;
        }

        public uint U32(int at) => _big ? BinaryPrimitives.ReadUInt32BigEndian(_data.AsSpan(at)) : Bin.U32(_data, at);
        ulong U64(int at) => _big ? BinaryPrimitives.ReadUInt64BigEndian(_data.AsSpan(at)) : Bin.U64(_data, at);

        /// <summary>A node's entry count, and a dictionary entry's key index.</summary>
        int U24(int at) => _big
            ? (_data[at] << 16) | (_data[at + 1] << 8) | _data[at + 2]
            : _data[at] | (_data[at + 1] << 8) | (_data[at + 2] << 16);

        public List<string> Table(int at)
        {
            int count = U24(at + 1);
            var offsets = new int[count + 1];
            for (int i = 0; i <= count; i++) offsets[i] = (int)U32(at + 4 + 4 * i);
            var result = new List<string>(count);
            for (int i = 0; i < count; i++)
            {
                int start = at + offsets[i];
                int end = start;
                while (end < _data.Length && _data[end] != 0) end++;
                result.Add(Encoding.UTF8.GetString(_data, start, end - start));
            }
            return result;
        }

        public object? Value(int kind, uint raw)
        {
            if (kind is 0xC0 or 0xC1 or 0x20 or 0x21) return Node(kind, (int)raw);
            if (kind == 0xA0) return Strings[(int)raw];
            if (kind == 0xA1)
            {
                int size = (int)U32((int)raw);
                var blob = new byte[size];
                Buffer.BlockCopy(_data, (int)raw + 4, blob, 0, size);
                return blob;
            }
            if (kind == 0xD0) return raw != 0;
            if (kind == 0xD1) return unchecked((int)raw);
            if (kind == 0xD2) return BitConverter.UInt32BitsToSingle(raw);
            if (kind == 0xD3) return new BymlU32(raw);
            if (kind == 0xD4) return new BymlS64(unchecked((long)U64((int)raw)));
            if (kind == 0xD5) return new BymlU64(U64((int)raw));
            if (kind == 0xD6) return new BymlF64(BitConverter.Int64BitsToDouble(unchecked((long)U64((int)raw))));
            if (kind == 0xFF) return null;
            throw new ImportException($"unknown BYML type 0x{kind:X}");
        }

        public object Node(int kind, int at)
        {
            int count = U24(at + 1);
            if (kind == 0xC0)
            {
                int vals = at + 4 + ((count + 3) & ~3);
                var list = new List<object?>(count);
                for (int i = 0; i < count; i++)
                    list.Add(Value(_data[at + 4 + i], U32(vals + 4 * i)));
                return list;
            }
            if (kind == 0xC1)
            {
                var dict = new Dictionary<string, object?>(count);
                for (int i = 0; i < count; i++)
                {
                    int pos = at + 4 + 8 * i;
                    int key = U24(pos);
                    dict[Keys[key]] = Value(_data[pos + 3], U32(pos + 4));
                }
                return dict;
            }
            if (kind is 0x20 or 0x21)
            {
                bool wide = kind == 0x21;
                int stride = wide ? 12 : 8;
                int typesAt = at + 4 + stride * count;
                if (wide)
                {
                    var map = new BymlHash64();
                    for (int i = 0; i < count; i++)
                    {
                        int pos = at + 4 + stride * i;
                        map[U64(pos)] = Value(_data[typesAt + i], U32(pos + stride - 4));
                    }
                    return map;
                }
                var narrow = new BymlHash32();
                for (int i = 0; i < count; i++)
                {
                    int pos = at + 4 + stride * i;
                    narrow[U32(pos)] = Value(_data[typesAt + i], U32(pos + stride - 4));
                }
                return narrow;
            }
            throw new ImportException($"unknown BYML container 0x{kind:X}");
        }
    }
}

public readonly record struct BymlU32(uint Value);
public readonly record struct BymlS64(long Value);
public readonly record struct BymlU64(ulong Value);
public readonly record struct BymlF64(double Value);

public sealed class BymlHash32 : Dictionary<uint, object?> { }
public sealed class BymlHash64 : Dictionary<ulong, object?> { }

/// <summary>
/// Writes BYML, little-endian unless asked. Equal containers and equal wide values are written once and referred to
/// again, as the game's own files do.
/// </summary>
public static class BymlWriter
{
    /// <summary>The version a file was written as, so a changed copy of it can keep it.</summary>
    public static int Version(ReadOnlySpan<byte> data) => data.Length < 4 ? 7
        : data[0] == (byte)'B' ? BinaryPrimitives.ReadUInt16BigEndian(data[2..])
        : BinaryPrimitives.ReadUInt16LittleEndian(data[2..]);

    /// <summary>Whether a file is big-endian, as the game's list of flags is, so a changed copy of it can be.</summary>
    public static bool IsBigEndian(ReadOnlySpan<byte> data) => data.Length > 1 && data[0] == (byte)'B';

    public static byte[] Dump(object? root, int version = 7, bool bigEndian = false)
    {
        var keys = new HashSet<string>();
        var strings = new HashSet<string>();
        Collect(root, keys, strings);
        var output = new List<byte>(256);
        output.AddRange(new byte[16]);
        int keysAt = 0;
        Dictionary<string, int> keyIndex = new();
        if (keys.Count > 0)
        {
            keysAt = output.Count;
            var (table, index) = StringTable(keys, bigEndian);
            keyIndex = index;
            output.AddRange(table);
        }
        int stringsAt = 0;
        Dictionary<string, int> stringIndex = new();
        if (strings.Count > 0)
        {
            stringsAt = output.Count;
            var (table, index) = StringTable(strings, bigEndian);
            stringIndex = index;
            output.AddRange(table);
        }
        var state = new State(output, keyIndex, stringIndex, bigEndian);
        int rootAt = root is null ? 0 : Container(root, state);
        while (output.Count % 4 != 0) output.Add(0);
        var bytes = output.ToArray();
        bytes[0] = (byte)(bigEndian ? 'B' : 'Y');
        bytes[1] = (byte)(bigEndian ? 'Y' : 'B');
        Put(bytes.AsSpan(2), checked((ushort)version), 2, bigEndian);
        Put(bytes.AsSpan(4), (ulong)keysAt, 4, bigEndian);
        Put(bytes.AsSpan(8), (ulong)stringsAt, 4, bigEndian);
        Put(bytes.AsSpan(12), (ulong)rootAt, 4, bigEndian);
        return bytes;
    }

    /// <summary>The low <paramref name="width"/> bytes of a number, in the file's byte order.</summary>
    static void Put(Span<byte> at, ulong number, int width, bool big)
    {
        for (int i = 0; i < width; i++) at[big ? width - 1 - i : i] = (byte)(number >> (8 * i));
    }

    static byte[] Bytes(ulong number, int width, bool big)
    {
        var bytes = new byte[width];
        Put(bytes, number, width, big);
        return bytes;
    }

    sealed record State(List<byte> Output, Dictionary<string, int> Keys, Dictionary<string, int> Strings, bool Big)
    {
        /// <summary>Where each value already written is, by its identity.</summary>
        public Dictionary<int, int> Written { get; } = [];

        /// <summary>A number for each different value, by its description.</summary>
        public Dictionary<string, int> Identities { get; } = new(StringComparer.Ordinal);

        /// <summary>The identity of each container already described.</summary>
        public Dictionary<object, int> Containers { get; } = new(ReferenceEqualityComparer.Instance);
    }

    static void Collect(object? value, HashSet<string> keys, HashSet<string> strings)
    {
        switch (value)
        {
            case BymlHash32 map:
                foreach (var item in map.Values) Collect(item, keys, strings);
                break;
            case BymlHash64 map:
                foreach (var item in map.Values) Collect(item, keys, strings);
                break;
            case Dictionary<string, object?> dict:
                foreach (var (key, item) in dict)
                {
                    keys.Add(key);
                    Collect(item, keys, strings);
                }
                break;
            case IList<object?> list:
                foreach (var item in list) Collect(item, keys, strings);
                break;
            case string text:
                strings.Add(text);
                break;
        }
    }

    static (byte[] Bytes, Dictionary<string, int> Index) StringTable(IEnumerable<string> names, bool big)
    {
        var ordered = names.OrderBy(text => Encoding.UTF8.GetBytes(text), ByteListComparer.Instance).ToList();
        int count = ordered.Count;
        int head = 4 + 4 * (count + 1);
        var blob = new List<byte>();
        var offsets = new int[count + 1];
        for (int i = 0; i < count; i++)
        {
            offsets[i] = head + blob.Count;
            blob.AddRange(Encoding.UTF8.GetBytes(ordered[i]));
            blob.Add(0);
        }
        offsets[count] = head + blob.Count;
        var output = new List<byte> { 0xC2 };
        output.AddRange(Bytes((ulong)count, 3, big));
        foreach (int offset in offsets) output.AddRange(Bytes((ulong)offset, 4, big));
        output.AddRange(blob);
        while (output.Count % 4 != 0) output.Add(0);
        var index = new Dictionary<string, int>(count);
        for (int i = 0; i < count; i++) index[ordered[i]] = i;
        return (output.ToArray(), index);
    }

    static int Kind(object? value) => value switch
    {
        null => 0xFF,
        bool => 0xD0,
        string => 0xA0,
        byte[] => 0xA1,
        BymlU32 or uint => 0xD3,
        BymlS64 or long => 0xD4,
        BymlU64 or ulong => 0xD5,
        BymlF64 or double => 0xD6,
        int => 0xD1,
        float => 0xD2,
        BymlHash64 => 0x21,
        BymlHash32 => 0x20,
        IList<object?> => 0xC0,
        Dictionary<string, object?> => 0xC1,
        _ => throw new ImportException($"can't store {value.GetType().Name} in BYML"),
    };

    static bool IsContainer(int kind) => kind is 0xC0 or 0xC1 or 0x20 or 0x21;

    static bool IsWide(int kind) => kind is 0xD4 or 0xD5 or 0xD6 or 0xA1;

    static void Align(List<byte> output, int boundary)
    {
        while (output.Count % boundary != 0) output.Add(0);
    }

    static uint Scalar(object? value, Dictionary<string, int> stringIndex) => value switch
    {
        string text => (uint)stringIndex[text],
        bool flag => flag ? 1u : 0u,
        int number => unchecked((uint)number),
        float number => BitConverter.SingleToUInt32Bits(number),
        BymlU32 number => number.Value,
        uint number => number,
        null => 0u,
        _ => throw new ImportException($"BYML scalar {value}"),
    };

    /// <summary>The 8 bytes of a number too wide to sit in its container.</summary>
    static ulong Bits(object value) => value switch
    {
        BymlS64 number => unchecked((ulong)number.Value),
        long number => unchecked((ulong)number),
        BymlU64 number => number.Value,
        ulong number => number,
        BymlF64 number => unchecked((ulong)BitConverter.DoubleToInt64Bits(number.Value)),
        double number => unchecked((ulong)BitConverter.DoubleToInt64Bits(number)),
        _ => throw new ImportException("not a relocated BYML value"),
    };

    /// <summary>One number for each different value, so that equal values are written once.</summary>
    static int Identity(object? value, State state)
    {
        int kind = Kind(value);
        if (IsContainer(kind) && state.Containers.TryGetValue(value!, out int known)) return known;
        var text = new StringBuilder().Append(kind).Append(':');
        switch (value)
        {
            case BymlHash32 map:
                foreach (var (key, item) in map.OrderBy(pair => pair.Key))
                    text.Append(key).Append('=').Append(Identity(item, state)).Append(',');
                break;
            case BymlHash64 map:
                foreach (var (key, item) in map.OrderBy(pair => pair.Key))
                    text.Append(key).Append('=').Append(Identity(item, state)).Append(',');
                break;
            case Dictionary<string, object?> dict:
                // A key's place in the table stands for it, so no key's text can be read as part of another.
                foreach (var (key, item) in dict.OrderBy(pair => state.Keys[pair.Key]))
                    text.Append(state.Keys[key]).Append('=').Append(Identity(item, state)).Append(',');
                break;
            case IList<object?> list:
                foreach (var item in list) text.Append(Identity(item, state)).Append(',');
                break;
            case byte[] blob:
                text.Append(Convert.ToHexString(blob));
                break;
            case null:
                break;
            case string or bool or int or float or BymlU32 or uint:
                text.Append(Scalar(value, state.Strings));
                break;
            default:
                text.Append(Bits(value));
                break;
        }
        string described = text.ToString();
        if (!state.Identities.TryGetValue(described, out int identity))
            state.Identities.Add(described, identity = state.Identities.Count);
        if (IsContainer(kind)) state.Containers[value!] = identity;
        return identity;
    }

    static int Wide(object value, State state)
    {
        int identity = Identity(value, state);
        if (state.Written.TryGetValue(identity, out int existing)) return existing;
        var output = state.Output;
        Align(output, value is byte[] ? 4 : 8);
        int at = output.Count;
        if (value is byte[] blob)
        {
            output.AddRange(Bytes((ulong)blob.Length, 4, state.Big));
            output.AddRange(blob);
        }
        else output.AddRange(Bytes(Bits(value), 8, state.Big));
        state.Written[identity] = at;
        return at;
    }

    static int Container(object value, State state)
    {
        int identity = Identity(value, state);
        if (state.Written.TryGetValue(identity, out int existing)) return existing;
        var output = state.Output;
        Align(output, 4);
        int at = output.Count;
        state.Written[identity] = at;
        int kind = Kind(value);
        // Each entry, and where its value's word is.
        var items = new List<(object? Item, int Slot)>();
        switch (value)
        {
            case BymlHash32 map:
                Hashes(map.Select(pair => ((ulong)pair.Key, pair.Value)), 4);
                break;
            case BymlHash64 map:
                Hashes(map.Select(pair => (pair.Key, pair.Value)), 8);
                break;
            case Dictionary<string, object?> dict:
                Head(dict.Count);
                foreach (var (key, item) in dict.OrderBy(pair => state.Keys[pair.Key]))
                {
                    Number((ulong)state.Keys[key], 3);
                    output.Add((byte)Kind(item));
                    Slot(item);
                }
                break;
            case IList<object?> list:
                Head(list.Count);
                foreach (var item in list) output.Add((byte)Kind(item));
                Align(output, 4);
                foreach (var item in list) Slot(item);
                break;
            default:
                throw new ImportException($"{value.GetType().Name} is not a BYML container");
        }
        foreach (var (item, slot) in items)
        {
            int type = Kind(item);
            int raw = IsContainer(type) ? Container(item!, state)
                : IsWide(type) ? Wide(item!, state)
                : unchecked((int)Scalar(item, state.Strings));
            var word = Bytes(unchecked((uint)raw), 4, state.Big);
            for (int i = 0; i < 4; i++) output[slot + i] = word[i];
        }
        return at;

        void Head(int count)
        {
            if (count > 0xFFFFFF) throw new ImportException("a BYML container has too many entries");
            output.Add((byte)kind);
            Number((ulong)count, 3);
        }

        void Number(ulong number, int width) => output.AddRange(Bytes(number, width, state.Big));

        void Slot(object? item)
        {
            items.Add((item, output.Count));
            Number(0, 4);
        }

        void Hashes(IEnumerable<(ulong Key, object? Item)> entries, int width)
        {
            var ordered = entries.OrderBy(pair => pair.Key).ToList();
            Head(ordered.Count);
            foreach (var (key, item) in ordered)
            {
                Number(key, width);
                Slot(item);
            }
            foreach (var (_, item) in ordered) output.Add((byte)Kind(item));
            Align(output, 4);
        }
    }

    sealed class ByteListComparer : IComparer<byte[]>
    {
        public static readonly ByteListComparer Instance = new();
        public int Compare(byte[]? x, byte[]? y)
        {
            x ??= Array.Empty<byte>();
            y ??= Array.Empty<byte>();
            int n = Math.Min(x.Length, y.Length);
            for (int i = 0; i < n; i++)
            {
                int diff = x[i] - y[i];
                if (diff != 0) return diff;
            }
            return x.Length - y.Length;
        }
    }
}
