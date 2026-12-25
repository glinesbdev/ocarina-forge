using System.Text;

namespace OcarinaForge.Import;

/// <summary>Little-endian BFEVFL. The layout is recorded in <c>docs/formats/event-flows.md</c>.</summary>
public static class EventFlowReader
{
    const int ActorSize = 0x38, EventSize = 0x30, EntrySize = 0x20, ClipSize = 0x18;

    public static EventFile Read(byte[] data)
    {
        var file = new Cursor(data);
        if (data.Length < 0x48 || !data.AsSpan(0, 8).SequenceEqual("BFEVFL\0\0"u8))
            throw new ImportException("not an event flow");
        if (data[0x0C] != 0xFF || data[0x0D] != 0xFE) throw new ImportException("only little-endian event flows are supported");
        string name = file.Terminated((int)Bin.U32(data, 0x10));
        var flowcharts = file.Table(file.Pointer(0x28), file.U16(0x20), 8)
            .Select(slot => ReadFlowchart(file, file.Pointer(slot))).ToList();
        var timelines = file.Table(file.Pointer(0x38), file.U16(0x22), 8)
            .Select(slot => ReadTimeline(file, file.Pointer(slot))).ToList();
        return new EventFile(name, flowcharts, timelines);
    }

    static Flowchart ReadFlowchart(Cursor file, int at)
    {
        file.Magic(at, "EVFL"u8);
        int actorCount = file.U16(at + 0x10), eventCount = file.U16(at + 0x16), entryCount = file.U16(at + 0x18);
        var actors = file.Table(file.Pointer(at + 0x28), actorCount, ActorSize).Select(item => ReadActor(file, item)).ToList();
        var events = file.Table(file.Pointer(at + 0x30), eventCount, EventSize)
            .Select(item => ReadEvent(file, item, actors, eventCount)).ToList();
        var entryNames = file.Names(file.Pointer(at + 0x38), entryCount);
        var entries = file.Table(file.Pointer(at + 0x40), entryCount, EntrySize).Select((item, index) =>
        {
            int count = file.U16(item + 0x1A);
            var names = file.Names(file.Pointer(item + 0x08), count);
            var variables = file.Table(file.Pointer(item + 0x10), count, 0x10)
                .Select((definition, i) => new FlowParameter(names[i], ReadVariable(file, definition))).ToList();
            int first = file.U16(item + 0x1C);
            if (first >= eventCount) throw new ImportException($"entry point {entryNames[index]} starts outside the flow");
            return new FlowEntryPoint(entryNames[index], first, variables);
        }).ToList();
        return new Flowchart(file.String(at + 0x20), actors, events, entries);
    }

    static FlowActor ReadActor(Cursor file, int at)
    {
        int actions = file.U16(at + 0x30), queries = file.U16(at + 0x32);
        return new FlowActor(file.String(at), file.String(at + 0x08), file.String(at + 0x10),
            file.Table(file.Pointer(at + 0x18), actions, 8).Select(file.String).ToList(),
            file.Table(file.Pointer(at + 0x20), queries, 8).Select(file.String).ToList(),
            ReadParameters(file, file.Pointer(at + 0x28)));
    }

    static FlowEvent ReadEvent(Cursor file, int at, List<FlowActor> actors, int eventCount)
    {
        string name = file.String(at);
        switch (file.Byte(at + 8))
        {
            case 0:
            {
                int actor = file.U16(at + 0x0C);
                return new ActionEvent(name, Next(file.U16(at + 0x0A)), actor,
                    Call(actor, file.U16(at + 0x0E), item => item.Actions), Parameters(0x10));
            }
            case 1:
            {
                int actor = file.U16(at + 0x0C);
                return new SwitchEvent(name, actor, Call(actor, file.U16(at + 0x0E), item => item.Queries), Parameters(0x10),
                    Cases(file.Pointer(at + 0x18), file.U16(at + 0x0A)));
            }
            case 2:
                return new ForkEvent(name, Index(file.U16(at + 0x0C)),
                    file.Table(file.Pointer(at + 0x10), file.U16(at + 0x0A), 2).Select(slot => Index(file.U16(slot))).ToList());
            case 3:
                return new JoinEvent(name, Next(file.U16(at + 0x0A)));
            case 4:
                return new SubFlowEvent(name, Next(file.U16(at + 0x0A)), file.String(at + 0x18), file.String(at + 0x20),
                    Parameters(0x10));
            case 5:
                // Each case is a u32 value then a u32 event index.
                return new SubFlowSwitchEvent(name, file.String(at + 0x20), file.String(at + 0x28), Parameters(0x10),
                    Cases(file.Pointer(at + 0x18), file.U16(at + 0x0A)));
            case 6:
                return new ReturnEvent(name, file.U32(at + 0x0C));
            case var other:
                throw new ImportException($"event {name} has unknown type {other}");
        }

        int Index(int value) => value < eventCount ? value
            : throw new ImportException($"event {name} points outside the flow");
        int Next(int value) => value == 0xFFFF ? -1 : Index(value);
        IReadOnlyList<FlowParameter> Parameters(int offset) => ReadParameters(file, file.Pointer(at + offset));
        List<SwitchCase> Cases(int table, int count) => file.Table(table, count, 8)
            .Select(item => new SwitchCase(file.U32(item), Next(file.U16(item + 4)))).ToList();
        string Call(int actor, int call, Func<FlowActor, IReadOnlyList<string>> list)
        {
            if (actor >= actors.Count || call >= list(actors[actor]).Count)
                throw new ImportException($"event {name} names a missing actor call");
            return list(actors[actor])[call];
        }
    }

    static Timeline ReadTimeline(Cursor file, int at)
    {
        file.Magic(at, "TLIN"u8);
        var actors = file.Table(file.Pointer(at + 0x28), file.U16(at + 0x14), ActorSize)
            .Select(item => ReadActor(file, item)).ToList();
        string Action(int actor, int action) => actor < actors.Count && action < actors[actor].Actions.Count
            ? actors[actor].Actions[action] : throw new ImportException("a timeline names a missing actor call");
        var clips = file.Table(file.Pointer(at + 0x30), file.U16(at + 0x18), ClipSize).Select(item =>
        {
            int actor = file.U16(item + 8);
            return new TimelineClip(file.Float(item), file.Float(item + 4), actor, Action(actor, file.U16(item + 10)),
                ReadParameters(file, file.Pointer(item + 0x10)));
        }).ToList();
        var oneShots = file.Table(file.Pointer(at + 0x38), file.U16(at + 0x1A), ClipSize).Select(item =>
        {
            int actor = file.U16(item + 4);
            return new TimelineOneShot(file.Float(item), actor, Action(actor, file.U16(item + 6)),
                ReadParameters(file, file.Pointer(item + 0x10)));
        }).ToList();
        var subTimelines = file.Table(file.Pointer(at + 0x48), file.U16(at + 0x1C), 8).Select(file.String).ToList();
        var cuts = file.Table(file.Pointer(at + 0x50), file.U16(at + 0x1E), ClipSize).Select(item =>
            new TimelineCut(file.Float(item), file.String(item + 8), ReadParameters(file, file.Pointer(item + 0x10)))).ToList();
        return new Timeline(file.String(at + 0x20), file.Float(at + 0x10), actors, clips, oneShots, cuts, subTimelines);
    }

    /// <summary>A parameter container: type 1, a count, a name dictionary, then a pointer per item.</summary>
    static IReadOnlyList<FlowParameter> ReadParameters(Cursor file, int at)
    {
        if (at == 0) return [];
        if (file.Byte(at) != 1) throw new ImportException("a parameter list is not a container");
        int count = file.U16(at + 2);
        var names = file.Names(file.Pointer(at + 8), count);
        return file.Table(at + 0x10, count, 8)
            .Select((slot, index) => new FlowParameter(names[index], ReadItem(file, file.Pointer(slot), names[index]))).ToList();
    }

    static object ReadItem(Cursor file, int at, string name)
    {
        int type = file.Byte(at), count = file.U16(at + 2), value = at + 0x10;
        T[] Array<T>(int size, Func<int, T> read) => file.Table(value, count, size).Select(read).ToArray();
        return type switch
        {
            0 => new FlowArgument(file.String(value)),
            2 => file.Int(value),
            3 => file.U32(value) != 0,
            4 => file.Float(value),
            5 => file.String(value),
            7 => Array(4, file.Int),
            8 => Array(4, item => file.U32(item) != 0),
            9 => Array(4, file.Float),
            10 => Array(8, file.String),
            12 => new FlowActorReference(file.String(value), file.String(value + 8)),
            _ => throw new ImportException($"parameter {name} has unknown type {type}"),
        };
    }

    /// <summary>An entry point variable: eight bytes of value or a pointer to the array, a count, and the type.</summary>
    static object ReadVariable(Cursor file, int at)
    {
        int count = file.U16(at + 8), type = file.Byte(at + 10);
        T[] Array<T>(Func<int, T> read) => file.Table(file.Pointer(at), count, 4).Select(read).ToArray();
        return type switch
        {
            2 => file.Int(at),
            3 => file.U32(at) != 0,
            4 => file.Float(at),
            7 => Array(file.Int),
            8 => Array(item => file.U32(item) != 0),
            9 => Array(file.Float),
            _ => throw new ImportException($"an entry point variable has unknown type {type}"),
        };
    }

    /// <summary>Bounds-checked reads. Pointers are eight bytes from the start of the file; zero is none.</summary>
    sealed class Cursor(byte[] data)
    {
        int Check(int at, int size) => at >= 0 && (long)at + size <= data.Length ? at
            : throw new ImportException($"event flow offset 0x{at:X} is outside the file");

        public byte Byte(int at) => data[Check(at, 1)];
        public int U16(int at) => Bin.U16(data, Check(at, 2));
        public uint U32(int at) => Bin.U32(data, Check(at, 4));
        public int Int(int at) => Bin.I32(data, Check(at, 4));
        public float Float(int at) => Bin.F32(data, Check(at, 4));

        public int Pointer(int at)
        {
            ulong value = Bin.U64(data, Check(at, 8));
            return value < (ulong)data.Length ? (int)value
                : throw new ImportException($"event flow pointer at 0x{at:X} is outside the file");
        }

        public void Magic(int at, ReadOnlySpan<byte> magic)
        {
            if (!data.AsSpan(Check(at, 4), 4).SequenceEqual(magic))
                throw new ImportException($"event flow section at 0x{at:X} has the wrong magic");
        }

        public IEnumerable<int> Table(int at, int count, int size)
        {
            if (count == 0) return [];
            if (at == 0) throw new ImportException("an event flow table is missing");
            Check(at, checked(count * size));
            return Enumerable.Range(0, count).Select(index => at + index * size);
        }

        /// <summary>The string whose pointer is at <paramref name="at"/>: a u16 length, then UTF-8.</summary>
        public string String(int at)
        {
            int text = Pointer(at);
            if (text == 0) return "";
            int length = U16(text);
            return Encoding.UTF8.GetString(data, Check(text + 2, length), length);
        }

        /// <summary>A name in the header, stored as a pointer to the characters.</summary>
        public string Terminated(int at) => Bin.CString(data, Check(at, 1), 512);

        /// <summary>The keys of a <c>DIC </c> block. The first of its entries is the root and has no key.</summary>
        public string[] Names(int at, int count)
        {
            if (count == 0) return [];
            Magic(at, "DIC "u8);
            if (U32(at + 4) != count) throw new ImportException("an event flow dictionary has the wrong size");
            return Table(at + 8 + 16, count, 16).Select(entry => String(entry + 8)).ToArray();
        }
    }
}
