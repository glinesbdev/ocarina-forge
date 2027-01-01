using System.Security.Cryptography;
using System.Text;

namespace OcarinaForge.Import;

/// <summary>An input of a logic node: a constant, or what another node gives (<see cref="From"/>, by its output's place).</summary>
/// <param name="Value">A whole number, a yes or no, a decimal or a text. A fed input keeps its class's own beside its source.</param>
/// <param name="Output">The place among the source's outputs of this input's type.</param>
public sealed record LogicInput(string Name, object Value, int From = -1, int Output = 0)
{
    /// <summary>What feeds it when it takes several values, as <c>OperateAND</c> does. Empty for one that takes one.</summary>
    public IReadOnlyList<(int From, int Output)> Sources { get; init; } = [];

    /// <summary>A constant that is said for this node. One that is not is what the class has by itself, and the game marks it so.</summary>
    public bool Told { get; init; }

    /// <summary>Every value it takes from another node.</summary>
    internal IEnumerable<(int From, int Output)> Taken => Sources.Count > 0 ? Sources : From >= 0 ? [(From, Output)] : [];
}

/// <summary>A node of a logic module: a class of the game's code, by name, with what it takes and gives.</summary>
/// <param name="Texts">Its text constants (name and value).</param>
/// <param name="Outputs">The names of the values it gives: yes or no, or with <c>int:</c> or <c>float:</c> before the name a number.</param>
public sealed record LogicNode(string Class, IReadOnlyList<(string Name, string Value)> Texts, IReadOnlyList<LogicInput> Inputs,
    IReadOnlyList<string> Outputs);

/// <summary>
/// Writes a map's logic module (<c>Logic/&lt;name&gt;.logic.module.ainb</c>) from nothing: small ones, of nodes that take and
/// give plain values and have no blackboard, commands or attachments. The layout is in <c>docs/formats/behaviour-and-logic.md</c>, "A logic
/// module written from nothing".
/// </summary>
public static class LogicModuleWriter
{
    const int Header = 0x74, NodeSize = 0x3C, BodySize = 0xA4, Blackboard = 0x38, Types = 6;
    static readonly int[] ConstantSize = [12, 12, 12, 12, 20, 12];

    /// <summary>A module that asks a placed <c>EventRequestActor</c> for its event while an on/off flag is on.</summary>
    /// <param name="instance">The placement's <c>Id</c> in the logic group that names this module.</param>
    public static byte[] FlagAsksForEvent(string name, string instance, string flag) => Write(name + ".logic.module",
    [
        RequestActor(instance, new LogicInput("EventRequestTrigger", false, From: 1)),
        FlagIsOn(flag),
    ]);

    public static LogicNode RequestActor(string instance, LogicInput trigger) => new("ActorLogicEventRequestActor",
        [("InstanceName", instance)],
        [trigger, new("Logic_Create", true), new("Logic_Delete", false), new("RespawnTrigger", false)],
        ["Dead", "EventBool", "EventBoolEX1", "EventBoolEX2", "EventFinish", "Logic_Alive"]);

    public static LogicNode FlagIsOn(string flag) => new("HoldGameDataGetBoolSimple", [],
        [new("GameDataArrayIndex", -1), new("GameDataNameBool", flag)], ["Bool"]);

    static int TypeOf(object value) => value switch
    {
        int => 0, bool => 1, float => 2, string => 3, _ => throw new ArgumentException($"a logic input is not a {value.GetType().Name}"),
    };

    static int TypeOfOutput(string output) => output.Split(':') switch { ["int", _] => 0, ["float", _] => 2, _ => 1 };

    public static byte[] Write(string name, IReadOnlyList<LogicNode> nodes)
    {
        var data = new List<byte>(new byte[Header]);
        var pool = new List<byte>();
        var strings = new Dictionary<string, uint>(StringComparer.Ordinal);
        uint S(string text)
        {
            if (strings.TryGetValue(text, out uint known)) return known;
            uint at = (uint)pool.Count;
            pool.AddRange(Encoding.UTF8.GetBytes(text));
            pool.Add(0);
            return strings[text] = at;
        }
        int Alloc(int size)
        {
            int at = data.Count;
            data.AddRange(new byte[size]);
            return at;
        }
        void W32(int at, uint value) { for (int i = 0; i < 4; i++) data[at + i] = (byte)(value >> (8 * i)); }
        void W16(int at, int value) { data[at] = (byte)value; data[at + 1] = (byte)(value >> 8); }
        void Text(int at, string text) => W32(at, S(text));

        for (int i = 0; i < 4; i++) data[i] = "AIB "u8[i];
        W32(4, AinbFile.Version);
        Text(8, name);
        W32(0x10, (uint)nodes.Count);
        W32(0x14, (uint)nodes.Count); // (every node of a logic module is one that is asked)
        Text(0x60, "Logic");
        W32(0x64, 1);

        // The nodes, each with the nodes that are asked before it.
        var before = new List<int>();
        int records = Alloc(NodeSize * nodes.Count);
        for (int i = 0; i < nodes.Count; i++)
        {
            int at = records + NodeSize * i;
            // (one for each value taken: a node that feeds two inputs is there twice, as in the game's files)
            var sources = nodes[i].Inputs.SelectMany(input => input.Taken).Select(source => source.From).ToList();
            W16(at + 2, i);
            data[at + 6] = 1;
            Text(at + 8, nodes[i].Class);
            W32(at + 0x0C, Murmur3.Hash32(nodes[i].Class));
            // (the game makes room for the sources of inputs that take several by this; with 0 it stops at the node)
            W16(at + 0x1C, nodes[i].Inputs.Sum(input => input.Sources.Count));
            W16(at + 0x24, sources.Count == 0 ? 0 : before.Count);
            W16(at + 0x26, sources.Count);
            before.AddRange(sources);
            byte[] id = SHA256.HashData(Encoding.UTF8.GetBytes($"{name}/{i}"));
            for (int k = 0; k < 16; k++) data[at + 0x2C + k] = id[k];
        }
        W32(0x20, (uint)Alloc(Blackboard));

        // The bodies: where each node's values are in the lists after them, and its links.
        int[] constants = new int[Types], ins = new int[Types], outs = new int[Types];
        for (int i = 0; i < nodes.Count; i++)
        {
            var fed = nodes[i].Inputs.Where(input => input.Taken.Any()).ToList();
            int body = Alloc(BodySize + 12 * fed.Count);
            W32(records + NodeSize * i + 0x14, (uint)body);
            for (int type = 0; type < Types; type++)
            {
                Range(body + 8 * type, constants, type, type == 3 ? nodes[i].Texts.Count : 0);
                Range(body + 0x30 + 16 * type, ins, type, nodes[i].Inputs.Count(input => TypeOf(input.Value) == type));
                Range(body + 0x38 + 16 * type, outs, type, nodes[i].Outputs.Count(output => TypeOfOutput(output) == type));
            }
            for (int kind = 0; kind < 10; kind++)
            {
                data[body + 0x90 + 2 * kind] = (byte)(kind == 0 ? fed.Count : 0);
                data[body + 0x91 + 2 * kind] = (byte)(kind == 0 ? 0 : fed.Count);
            }
            for (int k = 0; k < fed.Count; k++)
            {
                int entry = body + BodySize + 4 * fed.Count + 8 * k;
                W32(body + BodySize + 4 * k, (uint)entry);
                W32(entry, (uint)fed[k].Taken.First().From);
                Text(entry + 4, fed[k].Name);
            }
        }
        void Range(int at, int[] totals, int type, int count)
        {
            W32(at, (uint)totals[type]);
            W32(at + 4, (uint)count);
            totals[type] += count;
        }

        // The constants, then what is taken and given: each a list a type, behind a table of where the lists begin.
        var several = new List<(int From, int Output)>();
        // (an output that another node takes is marked)
        var taken = nodes.SelectMany(node => node.Inputs)
            .SelectMany(input => input.Taken.Select(source => (TypeOf(input.Value), source.From, source.Output))).ToHashSet();
        int table = Alloc(4 * Types);
        foreach (int at in new[] { 0x2C, 0x3C, 0x40 }) W32(at, (uint)table);
        for (int type = 0; type < Types; type++)
        {
            W32(table + 4 * type, (uint)data.Count);
            if (type != 3) continue;
            foreach (var (label, value) in nodes.SelectMany(node => node.Texts))
            {
                int at = Alloc(ConstantSize[type]);
                Text(at, label);
                Text(at + 8, value);
            }
        }
        table = Alloc(8 * Types);
        W32(0x34, (uint)table);
        for (int type = 0; type < Types; type++)
        {
            W32(table + 8 * type, (uint)data.Count);
            foreach (var input in nodes.SelectMany(node => node.Inputs).Where(input => TypeOf(input.Value) == type))
            {
                int at = Alloc(16);
                Text(at, input.Name);
                if (input.Sources.Count > 0)
                {
                    W16(at + 4, -100 - several.Count);
                    W16(at + 6, input.Sources.Count);
                    several.AddRange(input.Sources);
                    continue;
                }
                W16(at + 4, input.From);
                W16(at + 6, input.Output);
                if (input.From < 0) W32(at + 8, type == 3 || input.Told ? 0x00800000u : 0x01800000u);
                if (input.Value is string text) Text(at + 12, text);
                else W32(at + 12, input.Value switch
                {
                    int number => unchecked((uint)number), float number => BitConverter.SingleToUInt32Bits(number), _ => (bool)input.Value ? 1u : 0u,
                });
            }
            W32(table + 8 * type + 4, (uint)data.Count);
            for (int i = 0; i < nodes.Count; i++)
            {
                int place = 0;
                foreach (string output in nodes[i].Outputs.Where(item => TypeOfOutput(item) == type))
                    W32(Alloc(4), S(output[(output.IndexOf(':') + 1)..]) | (taken.Contains((type, i, place++)) ? 0x80000000u : 0));
            }
        }

        // The sources of the inputs that take several, then what these modules have nothing in, such as updates of a node that stays.
        W32(0x38, (uint)data.Count);
        foreach (var (from, output) in several)
        {
            int at = Alloc(8);
            W16(at, from);
            W16(at + 2, output);
        }
        foreach (int at in new[] { 0x30, 0x4C, 0x50 }) W32(at, (uint)data.Count);
        foreach (int node in before) W16(Alloc(4), node);
        W32(0x5C, (uint)Alloc(4)); // modules
        W32(0x68, (uint)Alloc(4)); // entry strings
        int hash = Alloc(8);
        W32(0x70, (uint)hash);
        W32(hash, Murmur3.Hash32(name));
        int replaced = Alloc(8);
        W32(0x48, (uint)replaced);
        W32(replaced + 4, uint.MaxValue);
        W32(0x6C, (uint)Alloc(4));
        W32(0x28, (uint)Alloc(4));
        W32(0x24, (uint)data.Count);
        return [.. data, .. pool];
    }
}
