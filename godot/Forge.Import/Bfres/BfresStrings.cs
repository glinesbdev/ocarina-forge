using System.Buffers.Binary;
using System.Text;

namespace OcarinaForge.Import;

/// <summary>
/// Names in a model's string table changed in place: each a name of the same length, so no offset in the file moves.
/// A material names its textures by pointers to these strings, so a texture renamed is looked for by its new name
/// (<c>Tex/&lt;name&gt;.bntx</c>) by every material that names it.
/// </summary>
public static class BfresStrings
{
    /// <summary>The model with each old name's string made the new one; a name not in the table is left out of the result.</summary>
    public static (byte[] Model, List<string> Renamed) Rename(byte[] model, IReadOnlyDictionary<string, string> renames)
    {
        var table = Table(model);
        var copy = (byte[])model.Clone();
        var renamed = new List<string>();
        foreach (var (from, to) in renames)
        {
            if (from.Length != to.Length) throw new ImportException($"{to} is not as long as {from}, the name it takes the place of");
            if (to.Any(c => c is '\0' or > '~')) throw new ImportException($"{to} is not a plain name");
            byte[] old = Entry(from), made = Entry(to);
            bool found = false;
            for (int at = table.Start; at + old.Length <= table.End; at++)
            {
                if (!copy.AsSpan(at, old.Length).SequenceEqual(old)) continue;
                made.CopyTo(copy, at);
                found = true;
                at += old.Length - 1;
            }
            if (found) renamed.Add(from);
        }
        return (copy, renamed);
    }

    /// <summary>A string as the table keeps it: its length (16 bits), its bytes and a zero.</summary>
    static byte[] Entry(string text)
    {
        var bytes = Encoding.ASCII.GetBytes(text);
        var entry = new byte[2 + bytes.Length + 1];
        BinaryPrimitives.WriteUInt16LittleEndian(entry, (ushort)bytes.Length);
        bytes.CopyTo(entry, 2);
        return entry;
    }

    /// <summary>The string table's bytes: its block (<c>_STR</c>, as the game's models have), else the whole file.</summary>
    static (int Start, int End) Table(byte[] model)
    {
        if (model.Length < 0x20 || Encoding.ASCII.GetString(model, 0, 4) != "FRES") throw new ImportException("the model is not a BFRES");
        for (int at = 0; at + 16 <= model.Length; at += 4)
        {
            if (model[at] != (byte)'_' || model[at + 1] != (byte)'S' || model[at + 2] != (byte)'T' || model[at + 3] != (byte)'R') continue;
            long size = BinaryPrimitives.ReadInt64LittleEndian(model.AsSpan(at + 8));
            int end = size > 0 && at + size <= model.Length ? (int)(at + size) : model.Length;
            return (at, end);
        }
        // (a file with no such block, as a hand-made one: each string as the table keeps it, wherever it is)
        return (0, model.Length);
    }
}
