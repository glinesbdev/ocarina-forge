namespace OcarinaForge.Import;

/// <summary>A clip of an animation file without its curves.</summary>
/// <param name="Frames">Its length, at 60 a second.</param>
/// <param name="Bones">The bones it moves, by name.</param>
public sealed record ClipName(string Name, int Frames, bool Loop, IReadOnlyList<string> Bones);

/// <summary>
/// What clips an animation file has. <see cref="FskaReader"/> decodes every curve, which takes seconds for a file of a
/// whole people; a question like "can this body walk a bend" needs the names alone.
/// </summary>
public static class ClipNames
{
    const int Header = 80, Bone = 56;

    public static List<ClipName> Read(byte[] data)
    {
        if (data.Length < 0x68 || !data.AsSpan(0, 8).SequenceEqual("FRES    "u8) || Bin.U16(data, 0x0C) != 0xFEFF)
            throw new ImportException("not a little-endian Switch BFRES animation file");
        var found = new List<ClipName>();
        long array = (long)Bin.U64(data, 0x58);
        for (long at = array; at > 0 && at + Header <= data.Length && data.AsSpan((int)at, 4).SequenceEqual("FSKA"u8); at += Header)
        {
            string name = Bin.LengthString(data, (int)Bin.U64(data, (int)at + 8));
            long bones = (long)Bin.U64(data, (int)at + 0x28);
            int count = Bin.U16(data, (int)at + 0x4C);
            var moved = new List<string>(count);
            for (int i = 0; i < count && bones > 0 && bones + (i + 1L) * Bone <= data.Length; i++)
                moved.Add(Bin.LengthString(data, (int)Bin.U64(data, (int)(bones + (long)i * Bone))));
            if (name.Length > 0) found.Add(new ClipName(name, Math.Max(0, Bin.I32(data, (int)at + 0x40)), (Bin.U32(data, (int)at + 4) & 4) != 0, moved));
        }
        return found;
    }

    static readonly Dictionary<(string Dump, string File), IReadOnlyList<ClipName>> Known = [];

    /// <summary>The clips of an animation file by its name in <c>Model/</c>; none for one the dump has not. Kept for the session.</summary>
    public static IReadOnlyList<ClipName> Of(DumpFolder dump, string file)
    {
        lock (Known)
            if (Known.TryGetValue((dump.Root, file), out var known)) return known;
        IReadOnlyList<ClipName> clips = [];
        string path = $"Model/{file}.anim.bfres.zs";
        if (!dump.Exists(path)) path = path[..^3];
        if (dump.Exists(path))
            try { clips = Read(dump.Read(path)); }
            catch (ImportException) { }
        lock (Known) Known[(dump.Root, file)] = clips;
        return clips;
    }
}
