using System.Text;

namespace OcarinaForge.Import;

/// <summary>
/// Writes an event flow of the project's own as the game's files are written: the same order of parts, name trees, text
/// pool and relocation table (<c>docs/formats/event-flows.md</c>, "Writing an event flow"). One flowchart to a file, no timeline.
/// </summary>
public static class EventFlowWriter
{
    public static byte[] Write(Flowchart chart) => new Work().File(chart.Name, chart);

    /// <summary>The nodes of a name dictionary, the root first: the bit each looks at, and where 0 and 1 lead.</summary>
    public static List<(int Bit, int Zero, int One)> Tree(IReadOnlyList<string> names)
    {
        var keys = names.Select(Encoding.UTF8.GetBytes).ToList();
        var nodes = new List<(int Bit, int Zero, int One)> { (-1, 0, 0) };
        // A bit is counted from the lowest of the last character; past the first character it is 0.
        static int Bit(byte[] key, int bit) => bit < 0 || bit >> 3 >= key.Length ? 0 : key[key.Length - 1 - (bit >> 3)] >> (bit & 7) & 1;
        int Follow(int node, int way) => way == 0 ? nodes[node].Zero : nodes[node].One;
        for (int i = 0; i < keys.Count; i++)
        {
            int at = 0, to = nodes[0].Zero;
            while (nodes[to].Bit > nodes[at].Bit) (at, to) = (to, Follow(to, Bit(keys[i], nodes[to].Bit)));
            byte[] near = to == 0 ? [] : keys[to - 1];
            int most = 8 * Math.Max(near.Length, keys[i].Length), differs = 0;
            while (differs < most && Bit(near, differs) == Bit(keys[i], differs)) differs++;
            if (differs == most) throw new ImportException($"the name {names[i]} is there twice");
            (at, to) = (0, nodes[0].Zero);
            while (nodes[to].Bit > nodes[at].Bit && nodes[to].Bit < differs) (at, to) = (to, Follow(to, Bit(keys[i], nodes[to].Bit)));
            int made = nodes.Count;
            nodes.Add(Bit(keys[i], differs) == 0 ? (differs, made, to) : (differs, to, made));
            nodes[at] = at == 0 || Bit(keys[i], nodes[at].Bit) == 0 ? (nodes[at].Bit, made, nodes[at].One) : (nodes[at].Bit, nodes[at].Zero, made);
        }
        return nodes;
    }

    sealed class Work
    {
        readonly List<byte> _data = [];
        readonly SortedSet<int> _pointers = [];
        readonly List<(int At, string Text)> _names = [];

        public byte[] File(string name, Flowchart chart)
        {
            int header = Room(0x48);
            Put(header, "BFEVFL\0\0"u8);
            U32(0x08, 0x400);
            Put(0x0C, [0xFF, 0xFE, 3, 0]);
            U16(0x20, 1);
            int charts = Room(8);
            Point(0x28, charts);
            Point(0x30, Dictionary([chart.Name]));
            Point(0x38, 0);
            Point(0x40, Dictionary([]));
            int at = Room(0x48);
            Point(charts, at);
            U16(0x16, at);
            Chart(at, chart);

            Align(8);
            int pool = Room(0x14);
            U32(at + 4, pool - at);
            Put(pool, "STR "u8);
            var texts = _names.Select(item => item.Text).Append(name).Where(text => text.Length > 0).Distinct(StringComparer.Ordinal)
                .OrderBy(text => text, Comparer<string>.Create(LowBitsFirst)).ToList();
            U32(pool + 0x10, texts.Count);
            var where = new Dictionary<string, int>(StringComparer.Ordinal) { [""] = Text("") };
            foreach (string text in texts) where[text] = Text(text);
            foreach (var (slot, text) in _names) Point(slot, where[text]);
            U32(0x10, where[name] + 2);

            Align(2);
            Relocations(_data.Count);
            U32(0x1C, _data.Count);
            return [.. _data];
        }

        void Chart(int at, Flowchart chart)
        {
            Put(at, "EVFL"u8);
            U16(at + 0x10, chart.Actors.Count);
            U16(at + 0x12, chart.Actors.Sum(actor => actor.Actions.Count));
            U16(at + 0x14, chart.Actors.Sum(actor => actor.Queries.Count));
            U16(at + 0x16, chart.Events.Count);
            U16(at + 0x18, chart.EntryPoints.Count);
            Name(at + 0x20, chart.Name);
            int actors = Table(at + 0x28, chart.Actors.Count, 0x38), events = Table(at + 0x30, chart.Events.Count, 0x30);
            Point(at + 0x38, Dictionary([.. chart.EntryPoints.Select(entry => entry.Name)]));
            int entries = Table(at + 0x40, chart.EntryPoints.Count, 0x20);
            for (int i = 0; i < chart.Events.Count; i++) Event(events + 0x30 * i, chart, chart.Events[i]);
            for (int i = 0; i < chart.Actors.Count; i++)
            {
                var actor = chart.Actors[i];
                int to = actors + 0x38 * i;
                Name(to, actor.Name);
                Name(to + 0x08, actor.SubName);
                Name(to + 0x10, actor.Argument);
                Point(to + 0x18, 0);
                Point(to + 0x20, 0);
                Parameters(to + 0x28, actor.Parameters);
                Names(to + 0x18, actor.Actions);
                Names(to + 0x20, actor.Queries);
                U16(to + 0x30, actor.Actions.Count);
                U16(to + 0x32, actor.Queries.Count);
                // The entry point whose variable names the actor, and a count that is 1 in the game's.
                U16(to + 0x34, actor.Argument.Length == 0 ? 0xFFFF
                    : chart.EntryPoints.ToList().FindIndex(entry => entry.Variables.Any(variable => variable.Name == actor.Argument)));
                U16(to + 0x36, 1);
            }
            for (int i = 0; i < chart.EntryPoints.Count; i++)
            {
                Entry(entries + 0x20 * i, chart, chart.EntryPoints[i]);
                Room(0x18);
            }
        }

        void Entry(int at, Flowchart chart, FlowEntryPoint entry)
        {
            var calls = Calls(chart, entry.Event);
            Point(at, 0);
            Point(at + 0x10, 0);
            U16(at + 0x18, calls.Count);
            U16(at + 0x1A, entry.Variables.Count);
            U16(at + 0x1C, entry.Event);
            if (calls.Count > 0)
            {
                int list = Table(at, calls.Count, 2);
                for (int i = 0; i < calls.Count; i++) U16(list + 2 * i, calls[i]);
            }
            Align(8);
            if (entry.Variables.Count == 0) return;
            Point(at + 0x08, Dictionary([.. entry.Variables.Select(variable => variable.Name)]));
            int variables = Table(at + 0x10, entry.Variables.Count, 0x10);
            for (int i = 0; i < entry.Variables.Count; i++)
            {
                int to = variables + 0x10 * i;
                var (type, count) = Kind(entry.Variables[i].Value);
                if (entry.Variables[i].Value is Array) throw new ImportException("cannot write an entry point's list");
                Value(to, entry.Variables[i].Value);
                U16(to + 8, count);
                _data[to + 10] = type;
            }
        }

        /// <summary>The calls of other flows an entry point can reach, by number, in the order it comes to them.</summary>
        static List<int> Calls(Flowchart chart, int first)
        {
            var seen = new HashSet<int>();
            var calls = new List<int>();
            var next = new Stack<int>([first]);
            while (next.TryPop(out int at))
            {
                if (at < 0 || !seen.Add(at)) continue;
                if (chart.Events[at] is SubFlowEvent or SubFlowSwitchEvent) calls.Add(at);
                foreach (int to in (chart.Events[at] switch
                {
                    ActionEvent item => [item.Next],
                    JoinEvent item => [item.Next],
                    SubFlowEvent item => [item.Next],
                    ForkEvent item => [.. item.Branches, item.Join],
                    SwitchEvent item => item.Cases.Select(way => way.Next),
                    SubFlowSwitchEvent item => item.Cases.Select(way => way.Next),
                    _ => Enumerable.Empty<int>(),
                }).Reverse()) next.Push(to);
            }
            return calls;
        }

        void Event(int at, Flowchart chart, FlowEvent item)
        {
            Name(at, item.Name);
            void Kind(byte kind, int a, int b = 0, int c = 0)
            {
                _data[at + 8] = kind;
                U16(at + 0x0A, a);
                U16(at + 0x0C, b);
                U16(at + 0x0E, c);
            }
            static int Verb(IReadOnlyList<string> all, string name) => all.ToList().IndexOf(name) is >= 0 and var found ? found
                : throw new ImportException($"the actor has no {name}");
            switch (item)
            {
                case ActionEvent action:
                    Kind(0, action.Next, action.Actor, Verb(chart.Actors[action.Actor].Actions, action.Action));
                    Parameters(at + 0x10, action.Parameters);
                    break;
                case SwitchEvent query:
                    Kind(1, query.Cases.Count, query.Actor, Verb(chart.Actors[query.Actor].Queries, query.Query));
                    Cases(query.Cases);
                    Parameters(at + 0x10, query.Parameters);
                    break;
                case ForkEvent fork:
                    Kind(2, fork.Branches.Count, fork.Join);
                    int branches = Table(at + 0x10, fork.Branches.Count, 2);
                    for (int i = 0; i < fork.Branches.Count; i++) U16(branches + 2 * i, fork.Branches[i]);
                    break;
                case JoinEvent join:
                    Kind(3, join.Next);
                    break;
                case SubFlowEvent call:
                    Kind(4, call.Next);
                    Parameters(at + 0x10, call.Parameters);
                    Name(at + 0x18, call.Flowchart);
                    Name(at + 0x20, call.Entry);
                    break;
                case SubFlowSwitchEvent call:
                    Kind(5, call.Cases.Count);
                    Cases(call.Cases);
                    Parameters(at + 0x10, call.Parameters);
                    Name(at + 0x20, call.Flowchart);
                    Name(at + 0x28, call.Entry);
                    break;
                case ReturnEvent end:
                    Kind(6, 0);
                    U32(at + 0x0C, unchecked((int)end.Value));
                    break;
            }

            void Cases(IReadOnlyList<SwitchCase> cases)
            {
                int table = Table(at + 0x18, cases.Count, 8);
                for (int i = 0; i < cases.Count; i++)
                {
                    U32(table + 8 * i, unchecked((int)cases[i].Value));
                    U16(table + 8 * i + 4, cases[i].Next);
                }
            }
        }

        void Parameters(int slot, IReadOnlyList<FlowParameter> parameters)
        {
            if (parameters.Count == 0) return;
            int at = Table(slot, 1, 0x10 + 8 * parameters.Count);
            _data[at] = 1;
            U16(at + 2, parameters.Count);
            Point(at + 8, Dictionary([.. parameters.Select(parameter => parameter.Name)]));
            for (int i = 0; i < parameters.Count; i++)
            {
                object value = parameters[i].Value;
                var (type, count) = Kind(value);
                int item = Table(at + 0x10 + 8 * i, 1, 0x10);
                _data[item] = type;
                U16(item + 2, count);
                object[] all = value switch
                {
                    FlowActorReference actor => [actor.Name, actor.SubName],
                    FlowArgument argument => [argument.Name],
                    Array array => [.. array.Cast<object>()],
                    _ => [value],
                };
                int values = Room(all.Length * (all[0] is string ? 8 : 4), 1);
                for (int k = 0; k < all.Length; k++)
                    if (all[k] is not string) Value(values + 4 * k, all[k]);
                // An item's texts stand behind it, not in the pool.
                for (int k = 0; k < all.Length; k++)
                    if (all[k] is string text) Point(values + 8 * k, Text(text));
            }
        }

        static (byte Type, int Count) Kind(object value) => value switch
        {
            FlowArgument => (0, 1),
            int => (2, 1),
            bool => (3, 1),
            float => (4, 1),
            string => (5, 1),
            int[] all => (7, all.Length),
            bool[] all => (8, all.Length),
            float[] all => (9, all.Length),
            string[] all => (10, all.Length),
            FlowActorReference => (12, 2),
            _ => throw new ImportException($"cannot write {value.GetType().Name}"),
        };

        void Value(int at, object value)
        {
            if (value is float number) Put(at, BitConverter.GetBytes(number));
            else U32(at, value is bool flag ? flag ? unchecked((int)0x80000001) : 0 : (int)value);
        }

        void Names(int slot, IReadOnlyList<string> names)
        {
            if (names.Count == 0) return;
            int table = Table(slot, names.Count, 8);
            for (int i = 0; i < names.Count; i++) Name(table + 8 * i, names[i]);
        }

        int Dictionary(IReadOnlyList<string> names)
        {
            int at = Room(8 + 16 * (names.Count + 1));
            Put(at, "DIC "u8);
            U32(at + 4, names.Count);
            var nodes = Tree(names);
            for (int i = 0; i < nodes.Count; i++)
            {
                U32(at + 8 + 16 * i, nodes[i].Bit);
                U16(at + 12 + 16 * i, nodes[i].Zero);
                U16(at + 14 + 16 * i, nodes[i].One);
                Name(at + 16 + 16 * i, i == 0 ? "" : names[i - 1]);
            }
            return at;
        }

        /// <summary>The order of the text pool: by the names read from their last bit to their first.</summary>
        static int LowBitsFirst(string one, string other)
        {
            byte[] a = Encoding.UTF8.GetBytes(one), b = Encoding.UTF8.GetBytes(other);
            for (int i = 1; i <= a.Length && i <= b.Length; i++)
                if (a[^i] != b[^i])
                {
                    int differs = a[^i] ^ b[^i];
                    return (a[^i] & differs & -differs) == 0 ? -1 : 1;
                }
            return a.Length.CompareTo(b.Length);
        }

        /// <summary>The table the game fixes pointers with: each entry is a place and which of the 32 words from there are pointers.</summary>
        void Relocations(int end)
        {
            int at = Room(0x28);
            Put(at, "RELT"u8);
            U32(0x18, at);
            U32(at + 4, at);
            U32(at + 8, 1);
            U32(at + 0x1C, end);
            int count = 0;
            for (int first = _pointers.Count > 0 ? _pointers.Min : -1; first >= 0;)
            {
                uint bits = 0;
                foreach (int pointer in _pointers.GetViewBetween(first, first + 31 * 8)) bits |= 1u << ((pointer - first) >> 3);
                int entry = Room(8, 1);
                U32(entry, first);
                U32(entry + 4, unchecked((int)bits));
                count++;
                var after = _pointers.GetViewBetween(first + 32 * 8, int.MaxValue);
                first = after.Count > 0 ? after.Min : -1;
            }
            U32(at + 0x24, count);
        }

        void Align(int to) { while (_data.Count % to != 0) _data.Add(0); }

        int Room(int size, int align = 8)
        {
            Align(align);
            int at = _data.Count;
            _data.AddRange(new byte[size]);
            return at;
        }

        int Table(int slot, int count, int size)
        {
            if (count == 0) { Point(slot, 0); return 0; }
            int at = Room(count * size);
            Point(slot, at);
            return at;
        }

        /// <summary>A u16 length, the text and a zero, from an even place.</summary>
        int Text(string text)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(text);
            if (bytes.Length > 0xFFF) throw new ImportException("a text of an event flow is too long");
            int at = Room(2 + bytes.Length + 1, 2);
            U16(at, bytes.Length);
            Put(at + 2, bytes);
            return at;
        }

        void Name(int slot, string text)
        {
            Point(slot, 0);
            _names.Add((slot, text));
        }

        void Point(int slot, int to)
        {
            _pointers.Add(slot);
            Put(slot, BitConverter.GetBytes((long)to));
        }

        void Put(int at, ReadOnlySpan<byte> bytes) { for (int i = 0; i < bytes.Length; i++) _data[at + i] = bytes[i]; }
        void U16(int at, int value) => Put(at, BitConverter.GetBytes(unchecked((ushort)value)));
        void U32(int at, int value) => Put(at, BitConverter.GetBytes(value));
    }
}
