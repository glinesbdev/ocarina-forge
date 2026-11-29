using System.Text;

namespace OcarinaForge.Import;

/// <summary>Builds a small event flow from invented names, for the synthetic dump and the unit tests.</summary>
public static class SyntheticEventFlow
{
    public static byte[] Write(EventFile file)
    {
        var data = new List<byte>(new byte[0x48]);
        var strings = new List<(int At, string Text)>();
        Put(0, "BFEVFL\0\0"u8.ToArray());
        U16(0x0C, 0xFEFF);
        U16(0x20, file.Flowcharts.Count);
        U16(0x22, file.Timelines.Count);
        int charts = Table(0x28, file.Flowcharts.Count, 8);
        int timelines = Table(0x38, file.Timelines.Count, 8);
        for (int i = 0; i < file.Flowcharts.Count; i++) Chart(charts + 8 * i, file.Flowcharts[i]);
        for (int i = 0; i < file.Timelines.Count; i++) WriteTimeline(timelines + 8 * i, file.Timelines[i]);

        var pool = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (string text in strings.Select(item => item.Text).Append(file.Name).Distinct(StringComparer.Ordinal))
        {
            byte[] bytes = Encoding.UTF8.GetBytes(text);
            int at = Alloc(2 + bytes.Length + 1);
            U16(at, bytes.Length);
            Put(at + 2, bytes);
            pool[text] = at;
        }
        foreach (var (at, text) in strings) U64(at, pool[text]);
        U32(0x10, (uint)(pool[file.Name] + 2));
        U32(0x1C, (uint)data.Count);
        return data.ToArray();

        void Chart(int slot, Flowchart chart)
        {
            int at = Alloc(0x48);
            U64(slot, at);
            Put(at, "EVFL"u8.ToArray());
            U16(at + 0x10, chart.Actors.Count);
            U16(at + 0x16, chart.Events.Count);
            U16(at + 0x18, chart.EntryPoints.Count);
            String(at + 0x20, chart.Name);
            Actors(at + 0x28, chart.Actors);
            int events = Table(at + 0x30, chart.Events.Count, 0x30);
            for (int i = 0; i < chart.Events.Count; i++) Event(events + 0x30 * i, chart, chart.Events[i]);
            Dictionary(at + 0x38, chart.EntryPoints.Select(entry => entry.Name).ToList());
            int entries = Table(at + 0x40, chart.EntryPoints.Count, 0x20);
            for (int i = 0; i < chart.EntryPoints.Count; i++)
            {
                var entry = chart.EntryPoints[i];
                int item = entries + 0x20 * i;
                Dictionary(item + 0x08, entry.Variables.Select(variable => variable.Name).ToList());
                int variables = Table(item + 0x10, entry.Variables.Count, 0x10);
                for (int j = 0; j < entry.Variables.Count; j++) Variable(variables + 0x10 * j, entry.Variables[j].Value);
                U16(item + 0x1A, entry.Variables.Count);
                U16(item + 0x1C, entry.Event);
            }
        }

        void Actors(int pointer, IReadOnlyList<FlowActor> actors)
        {
            int table = Table(pointer, actors.Count, 0x38);
            for (int i = 0; i < actors.Count; i++)
            {
                var actor = actors[i];
                int at = table + 0x38 * i;
                String(at, actor.Name);
                String(at + 0x08, actor.SubName);
                String(at + 0x10, actor.Argument);
                Names(at + 0x18, actor.Actions);
                Names(at + 0x20, actor.Queries);
                Parameters(at + 0x28, actor.Parameters);
                U16(at + 0x30, actor.Actions.Count);
                U16(at + 0x32, actor.Queries.Count);
            }
        }

        void Event(int at, Flowchart chart, FlowEvent item)
        {
            String(at, item.Name);
            switch (item)
            {
                case ActionEvent action:
                    Kind(0);
                    U16(at + 0x0A, action.Next);
                    U16(at + 0x0C, action.Actor);
                    U16(at + 0x0E, chart.Actors[action.Actor].Actions.ToList().IndexOf(action.Action));
                    Parameters(at + 0x10, action.Parameters);
                    break;
                case SwitchEvent query:
                    Kind(1);
                    U16(at + 0x0C, query.Actor);
                    U16(at + 0x0E, chart.Actors[query.Actor].Queries.ToList().IndexOf(query.Query));
                    Parameters(at + 0x10, query.Parameters);
                    Cases(query.Cases);
                    break;
                case ForkEvent fork:
                    Kind(2);
                    U16(at + 0x0A, fork.Branches.Count);
                    U16(at + 0x0C, fork.Join);
                    int branches = Table(at + 0x10, fork.Branches.Count, 2);
                    for (int i = 0; i < fork.Branches.Count; i++) U16(branches + 2 * i, fork.Branches[i]);
                    break;
                case JoinEvent join:
                    Kind(3);
                    U16(at + 0x0A, join.Next);
                    break;
                case SubFlowEvent call:
                    Kind(4);
                    U16(at + 0x0A, call.Next);
                    Parameters(at + 0x10, call.Parameters);
                    String(at + 0x18, call.Flowchart);
                    String(at + 0x20, call.Entry);
                    break;
                case SubFlowSwitchEvent call:
                    Kind(5);
                    Parameters(at + 0x10, call.Parameters);
                    Cases(call.Cases);
                    String(at + 0x20, call.Flowchart);
                    String(at + 0x28, call.Entry);
                    break;
                case ReturnEvent end:
                    Kind(6);
                    U32(at + 0x0C, end.Value);
                    break;
            }

            void Kind(byte kind) => data[at + 8] = kind;
            void Cases(IReadOnlyList<SwitchCase> cases)
            {
                U16(at + 0x0A, cases.Count);
                int table = Table(at + 0x18, cases.Count, 8);
                for (int i = 0; i < cases.Count; i++)
                {
                    U32(table + 8 * i, cases[i].Value);
                    U16(table + 8 * i + 4, cases[i].Next);
                }
            }
        }

        void WriteTimeline(int slot, Timeline timeline)
        {
            int at = Alloc(0x60);
            U64(slot, at);
            Put(at, "TLIN"u8.ToArray());
            F32(at + 0x10, timeline.Duration);
            U16(at + 0x14, timeline.Actors.Count);
            U16(at + 0x18, timeline.Clips.Count);
            U16(at + 0x1A, timeline.OneShots.Count);
            U16(at + 0x1C, timeline.SubTimelines.Count);
            U16(at + 0x1E, timeline.Cuts.Count);
            String(at + 0x20, timeline.Name);
            Actors(at + 0x28, timeline.Actors);
            int Action(int actor, string name) => timeline.Actors[actor].Actions.ToList().IndexOf(name);
            int clips = Table(at + 0x30, timeline.Clips.Count, 0x18);
            for (int i = 0; i < timeline.Clips.Count; i++)
            {
                var clip = timeline.Clips[i];
                int item = clips + 0x18 * i;
                F32(item, clip.Start);
                F32(item + 4, clip.Duration);
                U16(item + 8, clip.Actor);
                U16(item + 10, Action(clip.Actor, clip.Action));
                Parameters(item + 0x10, clip.Parameters);
            }
            int shots = Table(at + 0x38, timeline.OneShots.Count, 0x18);
            for (int i = 0; i < timeline.OneShots.Count; i++)
            {
                var shot = timeline.OneShots[i];
                int item = shots + 0x18 * i;
                F32(item, shot.Time);
                U16(item + 4, shot.Actor);
                U16(item + 6, Action(shot.Actor, shot.Action));
                Parameters(item + 0x10, shot.Parameters);
            }
            Names(at + 0x48, timeline.SubTimelines);
            int cuts = Table(at + 0x50, timeline.Cuts.Count, 0x18);
            for (int i = 0; i < timeline.Cuts.Count; i++)
            {
                int item = cuts + 0x18 * i;
                F32(item, timeline.Cuts[i].Start);
                String(item + 8, timeline.Cuts[i].Name);
                Parameters(item + 0x10, timeline.Cuts[i].Parameters);
            }
        }

        void Names(int pointer, IReadOnlyList<string> names)
        {
            int table = Table(pointer, names.Count, 8);
            for (int i = 0; i < names.Count; i++) String(table + 8 * i, names[i]);
        }

        void Dictionary(int pointer, IReadOnlyList<string> keys)
        {
            if (keys.Count == 0) return;
            int at = Alloc(8 + 16 * (keys.Count + 1));
            U64(pointer, at);
            Put(at, "DIC "u8.ToArray());
            U32(at + 4, (uint)keys.Count);
            for (int i = 0; i < keys.Count; i++) String(at + 8 + 16 * (i + 1) + 8, keys[i]);
        }

        void Parameters(int pointer, IReadOnlyList<FlowParameter> parameters)
        {
            if (parameters.Count == 0) return;
            int at = Alloc(0x10 + 8 * parameters.Count);
            U64(pointer, at);
            data[at] = 1;
            U16(at + 2, parameters.Count);
            Dictionary(at + 8, parameters.Select(parameter => parameter.Name).ToList());
            for (int i = 0; i < parameters.Count; i++) Item(at + 0x10 + 8 * i, parameters[i].Value);
        }

        void Item(int pointer, object value)
        {
            (byte type, int count, int width) = value switch
            {
                FlowArgument => ((byte)0, 1, 8),
                int => ((byte)2, 1, 4),
                bool => ((byte)3, 1, 4),
                float => ((byte)4, 1, 4),
                string => ((byte)5, 1, 8),
                int[] a => ((byte)7, a.Length, 4),
                bool[] a => ((byte)8, a.Length, 4),
                float[] a => ((byte)9, a.Length, 4),
                string[] a => ((byte)10, a.Length, 8),
                FlowActorReference => ((byte)12, 2, 8),
                _ => throw new ImportException($"cannot write {value.GetType().Name}"),
            };
            int at = Alloc(0x10 + count * width), body = at + 0x10;
            U64(pointer, at);
            data[at] = type;
            U16(at + 2, count);
            switch (value)
            {
                case FlowArgument argument: String(body, argument.Name); break;
                case string text: String(body, text); break;
                case FlowActorReference actor: String(body, actor.Name); String(body + 8, actor.SubName); break;
                case string[] texts: for (int i = 0; i < texts.Length; i++) String(body + 8 * i, texts[i]); break;
                case Array array: for (int i = 0; i < array.Length; i++) Scalar(body + 4 * i, array.GetValue(i)!); break;
                default: Scalar(body, value); break;
            }
        }

        void Variable(int at, object value)
        {
            if (value is Array array)
            {
                int body = Table(at, array.Length, 4);
                for (int i = 0; i < array.Length; i++) Scalar(body + 4 * i, array.GetValue(i)!);
                U16(at + 8, array.Length);
            }
            else Scalar(at, value);
            data[at + 10] = value switch
            {
                int => 2, bool => 3, float => 4, int[] => 7, bool[] => 8, float[] => 9,
                _ => throw new ImportException($"cannot write {value.GetType().Name}"),
            };
        }

        void Scalar(int at, object value)
        {
            switch (value)
            {
                case int number: U32(at, unchecked((uint)number)); break;
                case bool flag: U32(at, flag ? 0x80000001u : 0); break;
                case float number: F32(at, number); break;
                default: throw new ImportException($"cannot write {value.GetType().Name}");
            }
        }

        int Alloc(int size)
        {
            while (data.Count % 8 != 0) data.Add(0);
            int at = data.Count;
            data.AddRange(new byte[size]);
            return at;
        }

        int Table(int pointer, int count, int size)
        {
            if (count == 0) return 0;
            int at = Alloc(count * size);
            U64(pointer, at);
            return at;
        }

        void Put(int at, byte[] bytes)
        {
            for (int i = 0; i < bytes.Length; i++) data[at + i] = bytes[i];
        }

        // A next index of -1 is stored as 0xFFFF.
        void U16(int at, int value) => Put(at, BitConverter.GetBytes(unchecked((ushort)value)));
        void U32(int at, uint value) => Put(at, BitConverter.GetBytes(value));
        void U64(int at, long value) => Put(at, BitConverter.GetBytes(value));
        void F32(int at, float value) => Put(at, BitConverter.GetBytes(value));
        void String(int at, string text) => strings.Add((at, text));
    }

    /// <summary>A flow and a timeline that use each kind of step and parameter.</summary>
    public static (EventFile Flow, EventFile Timeline) Sample(string flowName = "Sample_Talk", string timelineName = "Sample_Demo")
    {
        FlowParameter[] every =
        [
            new("Count", -2), new("IsWaitEnd", true), new("Frames", 1.5f), new("MessageId", "ActorMsg/Tree:Name"),
            new("Ints", new[] { 1, 2 }), new("Flags", new[] { true, false }), new("Position", new[] { 1f, -2.5f, 0f }),
            new("Words", new[] { "a \"b\"\\\n{c}\u2028" }), new("Speed", new FlowArgument("Speed")),
            new("Target", new FlowActorReference("Tree", "Old")), new("ASName", "Wait"),
        ];
        var actor = new FlowActor("Tree", "", "", ["EventTalk"], ["EventQueryRandomChoice2"], [new("IsWorld", false)]);
        FlowEvent[] events =
        [
            new ForkEvent("Fork", 3, [1, 2]),
            new ActionEvent("Say", 3, 0, "EventTalk", every),
            new SwitchEvent("Choose", 0, "EventQueryRandomChoice2", [], [new(0, 3), new(1, -1)]),
            new JoinEvent("Join", 4),
            new SubFlowEvent("Call", 5, "", "Helper", [new("Speed", 2f)]),
            new SubFlowSwitchEvent("Check", flowName, "Helper", [], [new(0xBDBF5BF0, -1)]),
            new ReturnEvent("Done", 0xBDBF5BF0),
        ];
        var chart = new Flowchart(flowName, [actor], events,
            [new("Talk.Start", 0, [new("Speed", 1f), new("Seen", false)]), new("Helper", 6, [])]);
        var timeline = new Timeline(timelineName, 60f, [actor],
            [new(0f, 30f, 0, "EventTalk", every)], [new(10f, 0, "EventTalk", [])], [new(0f, "Cut1", [])], ["Other_Demo"]);
        return (new EventFile(flowName, [chart], []), new EventFile(timelineName, [], [timeline]));
    }
}
