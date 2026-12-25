using System.Buffers.Binary;
using System.Text;

namespace OcarinaForge.Import;

/// <summary>
/// What the game's sound links (<c>SLink2/slink2.*.bslnk</c>, magic <c>XLNK</c>) give each user: the names it can play a
/// sound by. A user is a character, an object, a piece of music or an event (<c>Event_</c> and the event's name). Only the
/// names and their files are read; the layout is in <c>docs/formats/sounds.md</c>, "Which sounds an event knows".
/// </summary>
public sealed class SoundBanks
{
    const int Users = 0x48, Names = 0x58, List = 0x60, KeyHash = 6, Asset = 8;

    readonly byte[] _data;
    readonly int _names, _assets;
    readonly Dictionary<uint, (int From, int To)> _users = [];

    public SoundBanks(byte[] data)
    {
        _data = data;
        if (data.Length < List || !data.AsSpan(0, 4).SequenceEqual("XLNK"u8)) throw new ImportException("This is no file of sound links.");
        long users = U32(Users), names = (long)U32(Names) | (long)U32(Names + 4) << 32;
        if (List + users * 12 > data.Length || names > data.Length) throw new ImportException("The file of sound links is cut off.");
        _names = (int)names;
        // Behind the users is the list of what an asset can say, which begins with its size, and then what each says.
        long about = List + users * 12;
        _assets = (int)Math.Min(names, about + (about + 4 <= names ? U32((int)about) : 0));
        var starts = Enumerable.Range(0, (int)users).Select(at => (Hash: U32(List + 4 * at), At: (long)U32(List + 4 * (int)users + 8 * at))).OrderBy(user => user.At).ToList();
        for (int i = 0; i < starts.Count; i++)
        {
            long end = i + 1 < starts.Count ? starts[i + 1].At : names;
            if (starts[i].At > end || end > names) throw new ImportException("The file of sound links has a user outside it.");
            _users[starts[i].Hash] = ((int)starts[i].At, (int)end);
        }
    }

    /// <summary>
    /// The names a user can play a sound by, each with the texts its asset holds, of which one is its file. A name that
    /// chooses among others has none. Null when there is no such user.
    /// </summary>
    public Dictionary<string, List<string>>? Of(string user)
    {
        if (!_users.TryGetValue(Crc32(Encoding.UTF8.GetBytes(user)), out var range)) return null;
        var found = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        // An entry of a user's list of calls has its name's place in the names, and six words on that name's CRC-32.
        for (int at = range.From; at + 4 * KeyHash + 4 <= range.To; at += 4)
        {
            if (Text(U32(at)) is not { Length: > 0 } name || Crc32(name) != U32(at + 4 * KeyHash)) continue;
            string key = Encoding.UTF8.GetString(name);
            if (!found.TryGetValue(key, out var texts)) found[key] = texts = [];
            if (at + 4 * Asset + 4 <= range.To) texts.AddRange(Says(U32(at + 4 * Asset)));
        }
        return found;
    }

    /// <summary>The texts of an asset: 64 bits say which values it has, and a value's low 24 bits may be a text's place.</summary>
    IEnumerable<string> Says(uint asset)
    {
        long at = _assets + (long)asset;
        if (at + 8 > _names) yield break;
        int count = System.Numerics.BitOperations.PopCount(U32((int)at)) + System.Numerics.BitOperations.PopCount(U32((int)at + 4));
        for (int i = 0; i < count && at + 12 + 4 * i <= _names; i++)
            if (Text(U32((int)at + 8 + 4 * i) & 0xFFFFFF) is { Length: > 0 } text) yield return Encoding.UTF8.GetString(text);
    }

    byte[]? Text(uint place)
    {
        long at = _names + (long)place;
        if (at <= _names || at >= _data.Length || _data[at - 1] != 0) return null;
        var text = _data.AsSpan((int)at);
        int length = text.IndexOf((byte)0);
        return length < 0 ? null : text[..length].ToArray();
    }

    uint U32(int at) => BinaryPrimitives.ReadUInt32LittleEndian(_data.AsSpan(at));

    public static uint Crc32(ReadOnlySpan<byte> data)
    {
        uint crc = uint.MaxValue;
        foreach (byte value in data)
        {
            crc ^= value;
            for (int bit = 0; bit < 8; bit++) crc = (crc & 1) != 0 ? crc >> 1 ^ 0xEDB88320 : crc >> 1;
        }
        return ~crc;
    }
}
