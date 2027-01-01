using System.Text;

namespace OcarinaForge.Import;

/// <summary>A command: a named place a behaviour tree can be started at.</summary>
public sealed record AinbCommand(string Name, int Root);

/// <summary>A constant of a node. User-defined ones carry their class and no value.</summary>
public sealed record AinbParam(string Type, string Name, uint Flags, object? Value, string Class = "");

/// <summary>A node's input: a constant, or the output of another node (<see cref="From"/> is its index, -1 for none).</summary>
public sealed record AinbInput(string Type, string Name, int From, int Output, uint Flags, object? Value)
{
    /// <summary>Bound to a blackboard entry (flag bit 31 with the entry's index in the low bits).</summary>
    public bool OnBlackboard => (Flags & 0xC2000000) == 0x80000000;

    /// <summary>Fed by an expression.</summary>
    public bool FromExpression => (Flags & 0xC2000000) == 0xC2000000;

    /// <summary>The outputs that feed it when it takes several values (<see cref="From"/> is then -100 or less). Else empty.</summary>
    public IReadOnlyList<(int From, int Output)> Sources { get; init; } = [];
}

/// <summary>A link from a node to another. Type 2 is a child; the other types are conditions, resident updates and so on.</summary>
public sealed record AinbLink(int Type, int To, string Name);

/// <summary>One node. A node of kind 0 is a class of the game's code, named; the others are built in.</summary>
public sealed record AinbNode(int Index, int Kind, string Name, int Flags, IReadOnlyList<AinbParam> Params,
    IReadOnlyList<AinbInput> Inputs, IReadOnlyList<(string Type, string Name)> Outputs, IReadOnlyList<AinbLink> Links)
{
    /// <summary>The name to show: the class of the game's code, or what a built-in node is.</summary>
    public string Title => Name.Length > 0 ? Name : AinbFile.BuiltIn(Kind);

    public IEnumerable<int> Children => Links.Where(link => link.Type == 2).Select(link => link.To);
}

public sealed record AinbBlackboardEntry(string Type, string Name, object? Value);

/// <summary>
/// A behaviour tree of the game (AINB version 0x408), read: its commands, nodes with their constants and links, and
/// the blackboard. Read only. The layout is the one Longshot's <c>docs/dev/reference/behaviour-trees.md</c> gives,
/// checked against the game's own files. Every read is bounded, and a file that is not one this reads is refused.
/// </summary>
public sealed class AinbFile
{
    public const uint Version = 0x408;
    const int Header = 0x74, CommandSize = 0x18, NodeSize = 0x3C, BodySize = 0xA4, Types = 6, LinkTypes = 10, Slots = 7;

    static readonly string[] ParamTypes = ["int", "bool", "float", "string", "vec3", "userdefined"];
    static readonly int[] ImmSize = [12, 12, 12, 12, 20, 12];
    static readonly int[] InSize = [16, 16, 16, 16, 24, 20];
    static readonly int[] OutSize = [4, 4, 4, 4, 4, 8];
    static readonly string[] SlotName = ["string", "int", "", "float", "bool", "vec3", "userdefined"];
    static readonly int[] SlotSize = [4, 4, 4, 4, 4, 12, 0];
    static readonly int[] SlotType = [3, 0, -1, 2, 1, 4, -1];

    public string Name { get; private set; } = "";
    public string Category { get; private set; } = "";
    public IReadOnlyList<AinbCommand> Commands { get; private set; } = [];
    public IReadOnlyList<AinbNode> Nodes { get; private set; } = [];
    public IReadOnlyList<AinbBlackboardEntry> Blackboard { get; private set; } = [];

    byte[] _b = [];
    int _pool;

    /// <summary>Where each constant's value sits in the file, by node, kind (param or input) and name: the first of a name.</summary>
    readonly Dictionary<(int Node, string Kind, string Name), (int At, int Type, uint Flags)> _where = [];

    /// <summary>What a built-in node kind is called.</summary>
    public static string BuiltIn(int kind) => kind switch
    {
        0 => "(class)", 1 => "Selector by number", 2 => "Sequence (in order)", 3 => "Simultaneous (all at once)",
        4 => "Selector by decimal", 5 => "Selector by text", 6 => "Random selector", 7 => "Selector by yes or no",
        8 => "Fork", 9 => "Join", 10 => "Alert", 20 => "Expression",
        _ => $"Built-in {kind}",
    };

    public static AinbFile Read(byte[] data)
    {
        if (data.Length < Header || data[0] != 'A' || data[1] != 'I' || data[2] != 'B' || data[3] != ' ')
            throw new ImportException("not an AINB file");
        if (data.Length > 16 << 20) throw new ImportException("AINB file is too large");
        var file = new AinbFile { _b = data };
        if (file.U32(4) != Version) throw new ImportException($"AINB version {file.U32(4):x} is not read");
        file._pool = (int)file.U32(0x24);
        if (file._pool >= data.Length || data[^1] != 0) throw new ImportException("AINB string pool is not at the file's end");
        int commands = (int)file.U32(0x0C), nodes = (int)file.U32(0x10);
        if (commands > 4096 || nodes > 65535) throw new ImportException("AINB counts are past the file");
        int nodesAt = Header + CommandSize * commands;
        if (!file.Fits(nodesAt, (long)NodeSize * nodes)) throw new ImportException("AINB nodes are past the file");
        file.Name = file.Text(file.U32(8));
        file.Category = file.Text(file.U32(0x60));
        file.Commands = [.. Enumerable.Range(0, commands).Select(c =>
            new AinbCommand(file.Text(file.U32(Header + CommandSize * c)), file.U16(Header + CommandSize * c + 0x14)))];
        file.Nodes = [.. Enumerable.Range(0, nodes).Select(i => file.ReadNode(nodesAt, i))];
        file.Blackboard = file.ReadBlackboard();
        return file;
    }

    // ---- bounded reads ----

    bool Fits(long at, long length) => at >= 0 && length >= 0 && at + length <= _b.Length;
    uint U32(long at) => Fits(at, 4) ? BitConverter.ToUInt32(_b, (int)at) : 0;
    int U16(long at) => Fits(at, 2) ? BitConverter.ToUInt16(_b, (int)at) : 0;
    float F32(long at) => Fits(at, 4) ? BitConverter.ToSingle(_b, (int)at) : 0;

    /// <summary>The string at an offset into the pool, or empty when there is none.</summary>
    string Text(uint offset)
    {
        long at = (long)_pool + offset;
        if (at >= _b.Length) return "";
        int end = Array.IndexOf(_b, (byte)0, (int)at);
        return end < 0 ? "" : Encoding.UTF8.GetString(_b, (int)at, end - (int)at);
    }

    object? Value(int type, long at) => type switch
    {
        0 => (int)U32(at),
        1 => U32(at) != 0,
        2 => F32(at),
        3 => Text(U32(at)),
        4 => new[] { F32(at), F32(at + 4), F32(at + 8) },
        _ => null,
    };

    // ---- nodes ----

    AinbNode ReadNode(int nodesAt, int index)
    {
        int node = nodesAt + NodeSize * index;
        int body = (int)U32(node + 0x14);
        var found = new AinbNode(index, U16(node), Text(U32(node + 8)), _b[node + 6], [], [], [], []);
        if (!Fits(body, BodySize)) return found;

        var parameters = new List<AinbParam>();
        int immediates = (int)U32(0x2C);
        for (int t = 0; t < Types; t++)
        {
            var (first, count) = Pair(body, 8 * t);
            for (int k = 0; k < count; k++)
            {
                long entry = Table(immediates, t, first + k, ImmSize[t]);
                if (entry < 0) continue;
                parameters.Add(t == 5
                    ? new AinbParam(ParamTypes[t], Text(U32(entry)), U32(entry + 8), null, Text(U32(entry + 4)))
                    : new AinbParam(ParamTypes[t], Text(U32(entry)), U32(entry + 4), Value(t, entry + 8)));
                if (t != 5) _where.TryAdd((index, "param", Text(U32(entry))), ((int)entry + 8, t, U32(entry + 4)));
            }
        }

        var inputs = new List<AinbInput>();
        var outputs = new List<(string, string)>();
        int io = (int)U32(0x34);
        for (int t = 0; t < Types; t++)
        {
            var (first, count) = Pair(body, 0x30 + 16 * t);
            for (int k = 0; k < count; k++)
            {
                long entry = Table(io, 2 * t, first + k, InSize[t]);
                if (entry < 0) continue;
                long source = t == 5 ? entry + 8 : entry + 4;
                inputs.Add(new AinbInput(ParamTypes[t], Text(U32(entry)), (short)U16(source), (short)U16(source + 2),
                    U32(source + 4), t == 5 ? null : Value(t, entry + 12)) { Sources = Several((short)U16(source), U16(source + 2)) });
                // An input another node feeds, or one bound to the blackboard or an expression, has no value of its own.
                if (t != 5 && (short)U16(source) < 0 && (U32(source + 4) & 0x80000000) == 0)
                    _where.TryAdd((index, "input", Text(U32(entry))), ((int)entry + 12, t, U32(source + 4)));
            }
            var (ofirst, ocount) = Pair(body, 0x30 + 16 * t + 8);
            for (int k = 0; k < ocount; k++)
            {
                long entry = Table(io, 2 * t + 1, ofirst + k, OutSize[t]);
                if (entry >= 0) outputs.Add((ParamTypes[t], Text(U32(entry) & 0x7FFFFFFF)));
            }
        }

        var links = new List<AinbLink>();
        for (int type = 0; type < LinkTypes; type++)
        {
            int count = _b[body + 0x90 + 2 * type], first = _b[body + 0x91 + 2 * type];
            for (int k = 0; k < count; k++)
            {
                long entry = U32(body + BodySize + 4L * (first + k));
                if (!Fits(entry, 8)) continue;
                links.Add(new AinbLink(type, (int)U32(entry), type == 3 ? "" : Text(U32(entry + 4))));
            }
        }
        return found with { Params = parameters, Inputs = inputs, Outputs = outputs, Links = links };
    }

    (int, int)[] Several(int from, int count)
    {
        long at = U32(0x38) + 8L * (-100 - from);
        return from > -100 || !Fits(at, 8L * count) ? []
            : [.. Enumerable.Range(0, count).Select(k => (U16(at + 8 * k), U16(at + 8 * k + 2)))];
    }

    (int First, int Count) Pair(int body, int at)
    {
        uint first = U32(body + at), count = U32(body + at + 4);
        return ((int)Math.Min(first, int.MaxValue), count > 65535 ? 0 : (int)count);
    }

    /// <summary>The offset of entry <paramref name="k"/> of array <paramref name="array"/> in a table of offsets, or -1.</summary>
    long Table(int tableAt, int array, int k, int size)
    {
        long start = U32(tableAt + 4L * array);
        long at = start + (long)size * k;
        return at != 0 && Fits(at, size) ? at : -1;
    }

    List<AinbBlackboardEntry> ReadBlackboard()
    {
        var found = new List<AinbBlackboardEntry>();
        int g = (int)U32(0x20);
        if (!Fits(g, 8 * Slots)) return found;
        int total = Enumerable.Range(0, Slots).Sum(slot => U16(g + 8 * slot));
        for (int slot = 0; slot < Slots; slot++)
        {
            int count = U16(g + 8 * slot), first = U16(g + 8 * slot + 2), values = U16(g + 8 * slot + 4);
            for (int k = 0; k < count; k++)
            {
                string name = Text(U32(g + 0x38 + 8L * (first + k)) & 0x3FFFFF);
                object? value = SlotSize[slot] == 0 || SlotType[slot] < 0 ? null
                    : Value(SlotType[slot], g + 0x38 + 8L * total + values + (long)SlotSize[slot] * k);
                found.Add(new AinbBlackboardEntry(SlotName[slot], name, value));
            }
        }
        return found;
    }

    /// <summary>
    /// A copy of the file with one constant changed where it already is: the same bytes in the same places and the same
    /// length, only the value's own bytes differ. A text can only be changed to one the file already holds (a new string
    /// would make the file longer).
    /// </summary>
    /// <param name="kind"><c>param</c>, or <c>input</c> for an input that no node, blackboard entry or expression feeds.</param>
    /// <param name="value">An int, bool, float, string or three floats, as the constant's type reads it.</param>
    public byte[] WithConstant(int node, string kind, string name, object value)
    {
        if (!_where.TryGetValue((node, kind, name), out var place))
            throw new ImportException($"node {node} has no constant {name} of its own to change");
        if (kind == "param" && (place.Flags & 0x80000000) != 0)
            throw new ImportException($"{name} of node {node} is bound to the blackboard or an expression");
        var copy = (byte[])_b.Clone();
        void Put(int at, uint word) => BitConverter.GetBytes(word).CopyTo(copy, at);
        switch (place.Type, value)
        {
            case (0, int whole): Put(place.At, (uint)whole); break;
            case (1, bool flag): Put(place.At, flag ? 1u : 0u); break;
            case (2, float number): Put(place.At, BitConverter.SingleToUInt32Bits(number)); break;
            case (4, float[] { Length: 3 } vector):
                for (int i = 0; i < 3; i++) Put(place.At + 4 * i, BitConverter.SingleToUInt32Bits(vector[i]));
                break;
            case (3, string text):
                // The pool is a run of strings: find this one's start.
                int found = -1;
                for (int at = _pool; at < _b.Length;)
                {
                    int end = Array.IndexOf(_b, (byte)0, at);
                    if (end < 0) break;
                    if (Encoding.UTF8.GetString(_b, at, end - at) == text) { found = at - _pool; break; }
                    at = end + 1;
                }
                if (found < 0) throw new ImportException($"\"{text}\" is not a text this file holds, and a new one would make it longer");
                Put(place.At, (uint)found);
                break;
            default:
                throw new ImportException($"{name} of node {node} is a {ParamTypes[place.Type]}, not a {value.GetType().Name}");
        }
        return copy;
    }

    /// <summary>
    /// The nodes a command reaches through child links, in reading order (each before its children, the children in
    /// order), with the depth of each. A node reached twice is listed once.
    /// </summary>
    public List<(AinbNode Node, int Depth)> Walk(int root)
    {
        var order = new List<(AinbNode, int)>();
        var seen = new HashSet<int>();
        var open = new Stack<(int, int)>();
        open.Push((root, 0));
        while (open.TryPop(out var item))
        {
            var (at, depth) = item;
            if (at < 0 || at >= Nodes.Count || !seen.Add(at)) continue;
            order.Add((Nodes[at], depth));
            var children = Nodes[at].Children.ToList();
            for (int i = children.Count - 1; i >= 0; i--) open.Push((children[i], depth + 1));
        }
        return order;
    }
}
