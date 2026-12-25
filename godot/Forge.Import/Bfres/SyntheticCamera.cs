using System.Text;

namespace OcarinaForge.Import;

/// <summary>
/// A small camera file in the game's layout, with no game content, for tests. Each shot has the values it is given, and
/// curves in 16 bits, in 8 bits or as floats.
/// </summary>
public static class SyntheticCamera
{
    /// <param name="Bits">8 or 16 for keys in so many bits, 32 for floats.</param>
    public sealed record Curve(CameraChannel Channel, int Bits, CurveKey[] Keys);
    public sealed record Shot(string Name, int Frames, bool Aims, float[] Values, Curve[] Curves);

    public static byte[] Write(params Shot[] shots) => Write(false, shots);

    /// <param name="holds">It holds another file too, as some of the game's do, in a section of its own behind the names.</param>
    public static byte[] Write(bool holds, params Shot[] shots)
    {
        var file = new List<byte>(new byte[0xF0 + 0x60 * shots.Length]);
        var pointers = new List<(int At, int Structs, int Offsets, int Between)>();
        var names = new List<(int At, string Name)>();
        "FRES    "u8.ToArray().Select((value, i) => (value, i)).ToList().ForEach(item => file[item.i] = item.value);
        (file[0x0A], file[0x0C], file[0x0D]) = (10, 0xFF, 0xFE);
        Put(0x98, BitConverter.GetBytes((ulong)(shots.Length > 0 ? 0xF0 : 0)));
        for (int i = 0; i < shots.Length; i++)
        {
            var shot = shots[i];
            int scene = 0xF0 + 0x60 * i, camera = Room(0x40);
            Text(scene, "FSCN");
            Text(camera, "FCAM");
            names.Add((scene + 8, shot.Name + ".camera"));
            names.Add((camera + 8, "Demo"));
            Link(scene + 0x18, camera);
            Put(camera + 4, BitConverter.GetBytes((ushort)(0x400 | (shot.Aims ? 0 : 0x100))));
            Put(camera + 0x30, BitConverter.GetBytes(shot.Frames));
            file[camera + 0x3A] = (byte)shot.Curves.Length;
            if (shot.Curves.Length > 0)
            {
                int curves = Room(48 * shot.Curves.Length);
                Link(camera + 0x10, curves);
                pointers.Add((curves, shot.Curves.Length, 2, 4));
                for (int c = 0; c < shot.Curves.Length; c++) Fill(curves + 48 * c, shot.Curves[c], shot.Frames);
            }
            int values = Room(44);
            Link(camera + 0x18, values);
            for (int v = 0; v < 11; v++) Put(values + 4 * v, BitConverter.GetBytes(shot.Values[v]));
        }
        foreach (var (at, name) in names)
        {
            int text = Room(3 + name.Length);
            Put(text, BitConverter.GetBytes((ushort)name.Length));
            Text(text + 2, name);
            Link(at, text);
        }
        int end = file.Count, held = end;
        if (holds)
        {
            held = Room(64);
            Put(0xB8, BitConverter.GetBytes((ulong)held));
        }
        int last = file.Count, table = Room(0);
        Put(0x18, BitConverter.GetBytes(table));
        file.AddRange("_RLT"u8.ToArray());
        file.AddRange(BitConverter.GetBytes(table));
        file.AddRange(BitConverter.GetBytes(2L));
        // Two sections: the file's data, and what else it holds, or nothing.
        foreach (var (at, size, first, count) in new[] { (0, end, 0, pointers.Count), (held, last - held, pointers.Count, holds ? 1 : 0) })
        {
            file.AddRange(BitConverter.GetBytes(0L));
            foreach (int value in new[] { at, size, first, count }) file.AddRange(BitConverter.GetBytes(value));
        }
        foreach (var (at, structs, offsets, between) in holds ? [.. pointers, (0xB8, 1, 1, 0)] : pointers)
        {
            file.AddRange(BitConverter.GetBytes(at));
            file.AddRange(BitConverter.GetBytes((ushort)structs));
            file.AddRange([(byte)offsets, (byte)between]);
        }
        Put(0x1C, BitConverter.GetBytes(file.Count));
        return [.. file];

        int Room(int bytes)
        {
            while (file.Count % 8 != 0) file.Add(0);
            int at = file.Count;
            file.AddRange(new byte[bytes]);
            return at;
        }
        void Put(int at, byte[] bytes) { for (int i = 0; i < bytes.Length; i++) file[at + i] = bytes[i]; }
        void Text(int at, string text) => Put(at, Encoding.ASCII.GetBytes(text));
        void Link(int at, int to)
        {
            Put(at, BitConverter.GetBytes((ulong)to));
            pointers.Add((at, 1, 1, 0));
        }
        void Fill(int at, Curve curve, int length)
        {
            var keys = curve.Keys;
            int size = curve.Bits / 8;
            bool floats = curve.Bits == 32, small = !floats && keys.All(key => key.Frame % 1 == 0 && key.Frame < 256);
            int frames = Room(keys.Length * (small ? 1 : 2));
            for (int i = 0; i < keys.Length; i++) Put(frames + i * (small ? 1 : 2), small ? [(byte)keys[i].Frame] : BitConverter.GetBytes((ushort)(keys[i].Frame * 32)));
            int values = Room((floats ? 0 : 8) + 2 * size * keys.Length);
            Put(at, BitConverter.GetBytes((ulong)frames));
            Put(at + 8, BitConverter.GetBytes((ulong)values));
            Put(at + 16, BitConverter.GetBytes((ushort)(0x4000 | (floats ? 0 : 0x800) | (small ? 2 : 1) | (floats ? 0 : curve.Bits == 16 ? 4 : 8))));
            Put(at + 18, BitConverter.GetBytes((ushort)keys.Length));
            Put(at + 20, BitConverter.GetBytes(4 * (int)curve.Channel));
            Put(at + 28, BitConverter.GetBytes((float)length));
            float most = curve.Bits == 16 ? 65535 : 255;
            var (low, step) = Range(keys.Select(key => key.Value));
            var (flat, rise) = Range(keys.Select(key => key.Slope));
            if (!floats)
            {
                Put(at + 36, BitConverter.GetBytes(step));
                Put(at + 40, BitConverter.GetBytes(low));
                Put(values, BitConverter.GetBytes(rise));
                Put(values + 4, BitConverter.GetBytes(flat));
                values += 8;
            }
            for (int i = 0; i < keys.Length; i++)
            {
                Put(values + 2 * i * size, Coded(keys[i].Value, low, step));
                Put(values + (2 * i + 1) * size, Coded(keys[i].Slope, flat, rise));
            }

            (float Low, float Step) Range(IEnumerable<float> of) => (of.Min(), (of.Max() - of.Min()) / most);
            byte[] Coded(float value, float from, float by)
            {
                if (floats) return BitConverter.GetBytes(value);
                int raw = by == 0 ? 0 : (int)Math.Round((value - from) / by);
                return size == 2 ? BitConverter.GetBytes((ushort)raw) : [(byte)raw];
            }
        }
    }
}
