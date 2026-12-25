using System.Buffers.Binary;

namespace OcarinaForge.Import;

/// <summary>One key of a curve: its frame, the value there, and how much the value rises a frame there, on both sides of it.</summary>
public readonly record struct CurveKey(float Frame, float Value, float Slope);

/// <summary>What of a camera has a value, in the order its file has them.</summary>
public enum CameraChannel
{
    Near, Far, Aspect,
    /// <summary>The picture's angle from top to bottom, in radians.</summary>
    Angle,
    X, Y, Z,
    /// <summary>
    /// The camera's turn in radians (about y, then x, then z), or the point it looks at when the shot aims
    /// (<see cref="CameraShot.Aims"/>).
    /// </summary>
    LookX, LookY, LookZ,
    /// <summary>How far a shot that aims leans, in radians.</summary>
    Lean,
}

/// <summary>One shot of a camera file. A channel without a curve holds its one value from start to end.</summary>
/// <param name="Name">The shot's name, without the <c>.camera</c> its file adds.</param>
/// <param name="Aims">It looks at a point, and not by angles.</param>
/// <param name="Keys">Each channel's keys, in the order of <see cref="CameraChannel"/>: one at frame 0 where it has no curve.</param>
public sealed record CameraShot(string Name, int Frames, bool Aims, bool Loops, IReadOnlyList<IReadOnlyList<CurveKey>> Keys)
{
    public IReadOnlyList<CurveKey> Of(CameraChannel channel) => Keys[(int)channel];

    public double At(CameraChannel channel, double frame) => At(Of(channel), frame);

    /// <summary>The value of a curve at a frame. Between two keys it is the cubic with their values and slopes.</summary>
    public static double At(IReadOnlyList<CurveKey> keys, double frame)
    {
        if (keys.Count == 0) return 0;
        if (keys.Count == 1 || frame <= keys[0].Frame) return keys[0].Value;
        int next = 1;
        while (next < keys.Count && keys[next].Frame < frame) next++;
        if (next == keys.Count) return keys[^1].Value;
        var (a, b) = (keys[next - 1], keys[next]);
        double span = b.Frame - a.Frame;
        if (span < 1e-6) return b.Value;
        double t = (frame - a.Frame) / span, t2 = t * t, t3 = t2 * t;
        return (2 * t3 - 3 * t2 + 1) * a.Value + (t3 - 2 * t2 + t) * a.Slope * span + (3 * t2 - 2 * t3) * b.Value + (t3 - t2) * b.Slope * span;
    }
}

/// <summary>
/// The game's camera files (<c>CameraAnimation/&lt;cutscene&gt;.camera.bfres.zs</c>): the camera of each shot of a cutscene. The
/// layout is in <c>docs/formats/cameras.md</c>. <see cref="Write"/> changes curves in a file and leaves every other byte as it is, so
/// that a patch against the game's file (<see cref="LsPatch"/>) holds the change and not the file.
/// </summary>
public static class CameraFile
{
    const int Scene = 0x60, Curve = 48, Values = 11, Sections = 16, SectionSize = 24, EntrySize = 8;
    const ushort Compact = 0x4000, Scaled = 0x0800, OwnFrames = 0x0400;
    const string Ending = ".camera";

    /// <summary>The most a changed key may be off by when it is kept in the few bits the game's curve has for it: metres, or radians.</summary>
    const double PlaceOff = 0.001, TurnOff = 0.0002;

    static bool IsPlace(CameraChannel channel, bool aims) => channel is CameraChannel.X or CameraChannel.Y or CameraChannel.Z
        || aims && channel is CameraChannel.LookX or CameraChannel.LookY or CameraChannel.LookZ;

    /// <summary>What is too small a difference to see in a channel: metres, or radians.</summary>
    public static double Least(CameraChannel channel, bool aims) => IsPlace(channel, aims) ? PlaceOff : TurnOff;

    public static List<CameraShot> Read(byte[] data) => [.. Shots(data).Select(shot => shot.Shot)];

    static IEnumerable<(CameraShot Shot, int At)> Shots(byte[] data)
    {
        if (data.Length < 0xF0 || !data.AsSpan(0, 8).SequenceEqual("FRES    "u8) || Bin.U16(data, 0x0C) != 0xFEFF)
            throw new ImportException("not a camera file");
        // (49 of the game's files have no shot: they hold a file of another kind)
        int first = Pointer(data, 0x98);
        for (int scene = first; first > 0 && scene + Scene <= data.Length && data.AsSpan(scene, 4).SequenceEqual("FSCN"u8); scene += Scene)
        {
            int at = Pointer(data, scene + 0x18);
            if (at == 0) continue;
            if (at + 0x40 > data.Length || !data.AsSpan(at, 4).SequenceEqual("FCAM"u8)) throw new ImportException("a shot has no camera");
            string name = Bin.LengthString(data, Pointer(data, scene + 0x08));
            int flags = Bin.U16(data, at + 4), values = Pointer(data, at + 0x18);
            if (values == 0 || values + 4 * Values > data.Length) throw new ImportException($"{name} has no values");
            var keys = new IReadOnlyList<CurveKey>[Values];
            for (int i = 0; i < Values; i++) keys[i] = [new CurveKey(0, Bin.F32(data, values + 4 * i), 0)];
            foreach (int curve in Curves(data, at))
            {
                int target = Bin.I32(data, curve + 20);
                if (target % 4 != 0 || target is < 0 or >= 4 * Values) throw new ImportException($"{name} has a curve of something Forge does not know");
                keys[target / 4] = Coded.Read(data, curve).Keys;
            }
            yield return (new CameraShot(name.EndsWith(Ending, StringComparison.Ordinal) ? name[..^Ending.Length] : name,
                Bin.I32(data, at + 0x30), (flags & 0x100) == 0, (flags & 4) != 0, keys), at);
        }
    }

    static IEnumerable<int> Curves(byte[] data, int shot) =>
        Enumerable.Range(0, data[shot + 0x3A]).Select(i => Pointer(data, shot + 0x10) + Curve * i);

    static int Pointer(ReadOnlySpan<byte> data, int at)
    {
        ulong to = Bin.U64(data, at);
        return to < (ulong)data.Length ? (int)to : throw new ImportException("a pointer goes out of the camera file");
    }

    /// <summary>A curve as its file has it: 48 bytes that point to its frames and its keys, in 8 or 16 bits or as floats.</summary>
    sealed record Coded(int At, int Flags, int FramesAt, int KeysAt, float FrameScale, float Scale, float Offset, float SlopeScale, float SlopeOffset, List<CurveKey> Keys)
    {
        public int FrameBytes => (Flags & 3) == 1 ? 2 : 1;
        public int KeyBytes => ((Flags >> 2) & 3) switch { 0 => 4, 1 => 2, _ => 1 };

        public static Coded Read(byte[] data, int at)
        {
            int flags = Bin.U16(data, at + 16), count = Bin.U16(data, at + 18);
            // (every curve of every camera of the game's is so)
            if ((flags & Compact) == 0 || ((flags >> 4) & 15) != 0 || (flags & 3) is not (1 or 2) || ((flags >> 2) & 3) == 3 || count == 0)
                throw new ImportException("a camera's curve is of a kind Forge does not read");
            var made = new Coded(at, flags, Pointer(data, at), Pointer(data, at + 8), (flags & OwnFrames) != 0 ? Bin.F32(data, at + 32) : (flags & 3) == 1 ? 1 / 32f : 1,
                Bin.F32(data, at + 36), Bin.F32(data, at + 40), 1, 0, new List<CurveKey>(count));
            bool floats = made.KeyBytes == 4;
            if (!floats) made = made with { SlopeScale = Bin.F32(data, made.KeysAt), SlopeOffset = Bin.F32(data, made.KeysAt + 4), KeysAt = made.KeysAt + 8 };
            if (made.FramesAt + count * made.FrameBytes > data.Length || made.KeysAt + 2 * count * made.KeyBytes > data.Length)
                throw new ImportException("a camera's curve goes out of its file");
            for (int i = 0; i < count; i++)
            {
                float frame = Part(made.FramesAt + i * made.FrameBytes, made.FrameBytes) * made.FrameScale;
                int key = made.KeysAt + 2 * i * made.KeyBytes;
                float value = Part(key, made.KeyBytes), slope = Part(key + made.KeyBytes, made.KeyBytes);
                made.Keys.Add(floats ? new CurveKey(frame, value, slope)
                    : new CurveKey(frame, made.Offset + value * made.Scale, made.SlopeOffset + slope * made.SlopeScale));
            }
            return made;

            float Part(int from, int bytes) => bytes switch { 4 => Bin.F32(data, from), 2 => Bin.U16(data, from), _ => data[from] };
        }

        /// <summary>
        /// These keys in the bits this curve has, or null when they do not fit in them: a value out of its range, or one that
        /// would be seen to be off. A key that is as it was is the same bytes.
        /// </summary>
        public (byte[] Frames, byte[] Keys)? Fit(byte[] data, IReadOnlyList<CurveKey> keys, double least)
        {
            var frames = new byte[keys.Count * FrameBytes];
            var coded = new byte[2 * keys.Count * KeyBytes];
            int same = 0;
            for (int i = 0; i < keys.Count; i++)
            {
                var key = keys[i];
                while (same < Keys.Count && Keys[same].Frame < key.Frame) same++;
                // (a corner is two keys on one frame, of one value and two slopes)
                if (same + 1 < Keys.Count && Keys[same] != key && Keys[same + 1].Frame == key.Frame) same++;
                if (same < Keys.Count && Keys[same] == key)
                {
                    data.AsSpan(FramesAt + same * FrameBytes, FrameBytes).CopyTo(frames.AsSpan(i * FrameBytes));
                    data.AsSpan(KeysAt + 2 * same * KeyBytes, 2 * KeyBytes).CopyTo(coded.AsSpan(2 * i * KeyBytes));
                    continue;
                }
                double span = Math.Max(i > 0 ? key.Frame - keys[i - 1].Frame : 0, i + 1 < keys.Count ? keys[i + 1].Frame - key.Frame : 0);
                if (!Put(frames, i * FrameBytes, FrameBytes, key.Frame, FrameScale, 0, 1 / 60.0)
                    || !Put(coded, 2 * i * KeyBytes, KeyBytes, key.Value, Scale, Offset, least)
                    // (a slope off by this much moves the curve between two keys by a seventh of it for each frame between them)
                    || !Put(coded, (2 * i + 1) * KeyBytes, KeyBytes, key.Slope, SlopeScale, SlopeOffset, 7 * least / Math.Max(1, span))) return null;
            }
            return (frames, coded);

            static bool Put(byte[] to, int at, int bytes, float value, float scale, float offset, double off)
            {
                if (bytes == 4) { BinaryPrimitives.WriteSingleLittleEndian(to.AsSpan(at), value); return true; }
                double raw = scale == 0 ? 0 : Math.Round((value - (double)offset) / scale);
                if (raw < 0 || raw > (bytes == 2 ? ushort.MaxValue : byte.MaxValue) || Math.Abs(offset + raw * scale - value) > off) return false;
                if (bytes == 2) BinaryPrimitives.WriteUInt16LittleEndian(to.AsSpan(at), (ushort)raw); else to[at] = (byte)raw;
                return true;
            }
        }
    }

    /// <summary>
    /// The file with other keys in some channels of its shots. A key that the game has too stays the bytes it was. What does
    /// not fit where the game has it is added behind the file's data, and the file points there.
    /// </summary>
    /// <param name="changes">All the keys a channel then has, by the shot's name and the channel.</param>
    public static byte[] Write(byte[] original, IReadOnlyDictionary<(string Shot, CameraChannel Channel), IReadOnlyList<CurveKey>> changes)
    {
        var data = (byte[])original.Clone();
        int table = Bin.I32(original, 0x18);
        if (table <= 0 || table + Sections > original.Length || !original.AsSpan(table, 4).SequenceEqual("_RLT"u8)) throw new ImportException("the camera file has no relocation table");
        var added = new List<byte>();
        var pointers = new List<(int At, int Structs, int Offsets, int Between)>();
        var shots = Shots(original).ToDictionary(item => item.Shot.Name, StringComparer.Ordinal);
        foreach (var of in changes.GroupBy(change => change.Key.Shot, StringComparer.Ordinal).OrderBy(group => group.Key, StringComparer.Ordinal))
        {
            if (!shots.TryGetValue(of.Key, out var found)) throw new ImportException($"the game's cutscene has no shot {of.Key}");
            var (shot, at) = found;
            var curves = Curves(original, at).ToDictionary(curve => (CameraChannel)(Bin.I32(original, curve + 20) / 4));
            var made = new List<byte[]>();
            foreach (var ((_, channel), given) in of.OrderBy(change => change.Key.Channel))
            {
                var keys = Checked(given, shot, channel);
                if (!curves.TryGetValue(channel, out int curve))
                {
                    if (keys.Count == 1) { BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(Pointer(original, at + 0x18) + 4 * (int)channel), keys[0].Value); continue; }
                    made.Add(Floats(keys, channel, shot.Frames));
                    continue;
                }
                // (one that holds still is the same value twice: the game has no curve of one key)
                if (keys.Count == 1) keys = [keys[0] with { Frame = 0, Slope = 0 }, keys[0] with { Frame = Math.Max(1, shot.Frames), Slope = 0 }];
                var coded = Coded.Read(original, curve);
                if (coded.Fit(original, keys, Least(channel, shot.Aims)) is not var (frames, values))
                {
                    Floats(keys, channel, shot.Frames).CopyTo(data, curve);
                    continue;
                }
                if (keys.Count == coded.Keys.Count)
                {
                    frames.CopyTo(data, coded.FramesAt);
                    values.CopyTo(data, coded.KeysAt);
                    continue;
                }
                BinaryPrimitives.WriteUInt64LittleEndian(data.AsSpan(curve), (ulong)Add(frames));
                BinaryPrimitives.WriteUInt64LittleEndian(data.AsSpan(curve + 8), (ulong)Add(coded.KeyBytes == 4 ? values : [.. original[(coded.KeysAt - 8)..coded.KeysAt], .. values]));
                BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(curve + 18), (ushort)keys.Count);
            }
            if (made.Count == 0) continue;
            // A channel that had no curve: the shot's curves are together, so all of them go where there is room for one more.
            var together = Curves(data, at).SelectMany(curve => data[curve..(curve + Curve)]).Concat(made.SelectMany(curve => curve)).ToArray();
            int moved = Add(together);
            BinaryPrimitives.WriteUInt64LittleEndian(data.AsSpan(at + 0x10), (ulong)moved);
            data[at + 0x3A] = (byte)(together.Length / Curve);
            pointers.Add((moved, together.Length / Curve, 2, Curve / 8 - 2));
            if (curves.Count == 0) pointers.Add((at + 0x10, 1, 1, 0));
        }
        return added.Count == 0 ? data : Close(data, table, added, pointers);

        int Add(byte[] bytes)
        {
            while ((table + added.Count) % 8 != 0) added.Add(0);
            int start = table + added.Count;
            added.AddRange(bytes);
            return start;
        }

        // A curve of floats, as some of the game's cameras have: its frames are in 32nds, or coarser when they would not fit.
        byte[] Floats(IReadOnlyList<CurveKey> keys, CameraChannel channel, int length)
        {
            float step = 1 / 32f;
            while (keys[^1].Frame / step > ushort.MaxValue) step *= 2;
            var frames = new byte[2 * keys.Count];
            var values = new byte[8 * keys.Count];
            for (int i = 0; i < keys.Count; i++)
            {
                BinaryPrimitives.WriteUInt16LittleEndian(frames.AsSpan(2 * i), (ushort)Math.Round(keys[i].Frame / step));
                BinaryPrimitives.WriteSingleLittleEndian(values.AsSpan(8 * i), keys[i].Value);
                BinaryPrimitives.WriteSingleLittleEndian(values.AsSpan(8 * i + 4), keys[i].Slope);
            }
            var curve = new byte[Curve];
            BinaryPrimitives.WriteUInt64LittleEndian(curve, (ulong)Add(frames));
            BinaryPrimitives.WriteUInt64LittleEndian(curve.AsSpan(8), (ulong)Add(values));
            BinaryPrimitives.WriteUInt16LittleEndian(curve.AsSpan(16), (ushort)(Compact | 1 | (step == 1 / 32f ? 0 : OwnFrames)));
            BinaryPrimitives.WriteUInt16LittleEndian(curve.AsSpan(18), (ushort)keys.Count);
            BinaryPrimitives.WriteInt32LittleEndian(curve.AsSpan(20), 4 * (int)channel);
            BinaryPrimitives.WriteSingleLittleEndian(curve.AsSpan(28), length);
            if (step != 1 / 32f) BinaryPrimitives.WriteSingleLittleEndian(curve.AsSpan(32), step);
            return curve;
        }
    }

    static IReadOnlyList<CurveKey> Checked(IReadOnlyList<CurveKey> keys, CameraShot shot, CameraChannel channel)
    {
        if (keys.Count is 0 or > ushort.MaxValue) throw new ImportException($"{shot.Name} has {keys.Count} keys for {channel}");
        for (int i = 0; i < keys.Count; i++)
            if (!float.IsFinite(keys[i].Value) || !float.IsFinite(keys[i].Slope) || keys[i].Frame < 0 || i > 0 && keys[i].Frame < keys[i - 1].Frame)
                throw new ImportException($"{shot.Name} has keys for {channel} that no camera can have");
        return keys;
    }

    /// <summary>The file with more data behind its own, and its relocation table (which has to know each new pointer) behind that.</summary>
    static byte[] Close(byte[] data, int table, List<byte> added, List<(int At, int Structs, int Offsets, int Between)> pointers)
    {
        int sections = Bin.I32(data, table + 8), entries = table + Sections + SectionSize * sections;
        if (sections is < 1 or > 16 || entries > data.Length) throw new ImportException("the camera file's relocation table is not one Forge knows");
        int end = table + added.Count;
        while ((table + added.Count) % 8 != 0) added.Add(0);
        int moved = table + added.Count, firstAt = table + Sections;
        int behind = Bin.I32(data, firstAt + 16) + Bin.I32(data, firstAt + 20);
        int[] full = [.. Enumerable.Range(0, sections).Where(i => Bin.I32(data, firstAt + SectionSize * i + 12) > 0)];
        int last = full.Length > 0 ? full.MaxBy(i => Bin.I32(data, firstAt + SectionSize * i + 8)) : 0;
        var made = new List<byte>(data.AsSpan(0, table).ToArray());
        made.AddRange(added);
        var head = data.AsSpan(table, Sections + SectionSize * sections).ToArray();
        BinaryPrimitives.WriteInt32LittleEndian(head.AsSpan(4), moved);
        for (int i = 0; i < sections; i++)
        {
            int section = Sections + SectionSize * i;
            // The file's data is the first section, and a file it holds is another behind it: what is last has the new data.
            if (i == last) BinaryPrimitives.WriteInt32LittleEndian(head.AsSpan(section + 12), end - Bin.I32(head, section + 8));
            if (i == 0) BinaryPrimitives.WriteInt32LittleEndian(head.AsSpan(section + 20), Bin.I32(head, section + 20) + pointers.Count);
            else if (Bin.I32(head, section + 16) >= behind) BinaryPrimitives.WriteInt32LittleEndian(head.AsSpan(section + 16), Bin.I32(head, section + 16) + pointers.Count);
        }
        made.AddRange(head);
        made.AddRange(data.AsSpan(entries, EntrySize * behind).ToArray());
        var entry = new byte[EntrySize];
        foreach (var (at, structs, offsets, between) in pointers)
        {
            BinaryPrimitives.WriteInt32LittleEndian(entry, at);
            BinaryPrimitives.WriteUInt16LittleEndian(entry.AsSpan(4), (ushort)structs);
            (entry[6], entry[7]) = ((byte)offsets, (byte)between);
            made.AddRange(entry);
        }
        made.AddRange(data.AsSpan(entries + EntrySize * behind).ToArray());
        byte[] file = [.. made];
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(0x18), moved);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(0x1C), file.Length);
        return file;
    }
}
