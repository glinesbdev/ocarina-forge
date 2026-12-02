using System.Text;

namespace OcarinaForge.Import;

/// <summary>
/// A small behaviour tree in the game's AINB layout, with no game content, for tests. Two nodes: <c>Seq</c>, a built-in
/// sequence kind with a class-less name, one child link to <c>Leaf</c>, an int constant, a string constant and a float
/// input; <c>Leaf</c> has a string input. One command, <c>Root</c>, and a blackboard of an int and a float.
/// </summary>
public static class SyntheticAinb
{
    const int Command = 0x74, Nodes = 0x8C, Blackboard = 0x104, Body0 = 0x154, Body1 = 0x1FC, Link = 0x2A0,
        Imm = 0x2A8, Io = 0x2D8, Pool = 0x328, BodySize = 0xA4;

    public static byte[] Write(string nodeKindName = "Seq", string stringParameter = "BoneName", string stringValue = "Head")
    {
        var bytes = new byte[Pool];
        var pool = new List<byte>();
        var strings = new Dictionary<string, uint>();
        uint S(string text)
        {
            if (strings.TryGetValue(text, out uint known)) return known;
            uint at = (uint)pool.Count;
            pool.AddRange(Encoding.UTF8.GetBytes(text));
            pool.Add(0);
            return strings[text] = at;
        }
        void W32(int at, uint value) => BitConverter.GetBytes(value).CopyTo(bytes, at);
        void W16(int at, ushort value) => BitConverter.GetBytes(value).CopyTo(bytes, at);

        "AIB "u8.CopyTo(bytes);
        W32(4, AinbFile.Version);
        W32(8, S("Test"));
        W32(0x0C, 1);
        W32(0x10, 2);
        W32(0x20, Blackboard);
        W32(0x24, Pool);
        W32(0x2C, Imm);
        W32(0x34, Io);
        W32(0x60, S("AI"));
        W32(Command, S("Root"));
        W16(Command + 0x14, 0);
        foreach (var (i, name, body) in new[] { (0, nodeKindName, Body0), (1, "Leaf", Body1) })
        {
            int node = Nodes + 0x3C * i;
            W16(node + 2, (ushort)i);
            W32(node + 8, S(name));
            W32(node + 0x14, (uint)body);
        }
        // The blackboard: slot 1 (int) one entry from 0, values at 0; slot 3 (float) one entry from 1, values at 4.
        W16(Blackboard + 8, 1);
        W16(Blackboard + 8 + 2, 0);
        W16(Blackboard + 8 + 4, 0);
        W16(Blackboard + 24, 1);
        W16(Blackboard + 24 + 2, 1);
        W16(Blackboard + 24 + 4, 4);
        W32(Blackboard + 0x38, S("Hp"));
        W32(Blackboard + 0x38 + 8, S("Rate"));
        W32(Blackboard + 0x38 + 16, 7);
        W32(Blackboard + 0x38 + 20, BitConverter.SingleToUInt32Bits(0.5f));
        // Node 0's body: immediate int (0, 1), immediate string (0, 1), float input (0, 1), one child link.
        W32(Body0 + 4, 1);
        W32(Body0 + 24 + 4, 1);
        W32(Body0 + 0x30 + 32 + 4, 1);
        bytes[Body0 + 0x94] = 1;
        bytes[Body0 + 0x95] = 0;
        W32(Body0 + BodySize, Link);
        W32(Link, 1);
        W32(Link + 4, S("Child"));
        // Node 1's body: string input (0, 1).
        W32(Body1 + 0x30 + 48 + 4, 1);
        // Immediate parameters: an int array at Imm + 24, a string array after it, the others empty after both.
        int immInt = Imm + 24, immString = Imm + 36, immEnd = Imm + 48;
        for (int k = 0; k < 6; k++) W32(Imm + 4 * k, (uint)(k == 0 ? immInt : k == 3 ? immString : immEnd));
        W32(immInt, S("Count"));
        W32(immInt + 8, 3);
        W32(immString, S(stringParameter));
        W32(immString + 8, S(stringValue));
        // Inputs and outputs: a float input array at Io + 48, a string input array after it.
        int inFloat = Io + 48, inString = Io + 64, ioEnd = Io + 80;
        for (int j = 0; j < 12; j++) W32(Io + 4 * j, (uint)(j == 4 ? inFloat : j == 6 ? inString : ioEnd));
        W32(inFloat, S("Speed"));
        W16(inFloat + 4, 0xFFFF);
        W16(inFloat + 6, 0xFFFF);
        W32(inFloat + 12, BitConverter.SingleToUInt32Bits(1.5f));
        W32(inString, S("AttachBoneName"));
        W16(inString + 4, 0);
        W32(inString + 12, S("Hand"));
        return [.. bytes, .. pool];
    }
}
