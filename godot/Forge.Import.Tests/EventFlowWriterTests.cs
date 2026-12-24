using System.Buffers.Binary;
using System.Text;
using System.Text.Json;
using Xunit;

namespace OcarinaForge.Import.Tests;

public class EventFlowWriterTests
{
    [Fact]
    public void AWrittenFlowReadsBackAsItWas()
    {
        var chart = new Flowchart("Mine",
            [
                new FlowActor("Npc_A", "", "", ["EventPlayAS"], [], [new("EventMemberCreateMethod", 0), new("UseEventAS", "使用しない")]),
                new FlowActor("GameSystemActor", "Other", "", ["EventWait"], ["EventQueryIsGameDataBool"], []),
            ],
            [
                new SwitchEvent("Event0", 1, "EventQueryIsGameDataBool", [new("GameDataName", "Go")], [new(0, 1), new(1, 4)]),
                new ForkEvent("Event1", 2, [3, 5]),
                new JoinEvent("Event2", 4),
                new ActionEvent("Event3", -1, 0, "EventPlayAS", [new("ASName", "Wait"), new("Frame", -1f), new("Position", new[] { 1f, 2.5f, -3f }), new("On", true)]),
                new SubFlowEvent("Event4", -1, "InitTalk", "Start", [new("Way", 2)]),
                new ActionEvent("Event5", -1, 1, "EventWait", []),
            ],
            [new FlowEntryPoint("Cutscene", 0, []), new FlowEntryPoint("Other", 4, [])]);
        byte[] data = EventFlowWriter.Write(chart);
        var read = EventFlowReader.Read(data);
        Assert.Equal("Mine", read.Name);
        // (records hold lists, which compare by reference)
        static string Text(Flowchart one) => JsonSerializer.Serialize(one.Actors) + JsonSerializer.Serialize(one.Events.Cast<object>()) + JsonSerializer.Serialize(one.EntryPoints);
        Assert.Equal(Text(chart), Text(Assert.Single(read.Flowcharts)));
        Assert.Empty(read.Timelines);
        // The header's own size is the file's, and the relocation table ends it.
        Assert.Equal(data.Length, BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(0x1C)));
        Assert.True(data.AsSpan(BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(0x18)), 4).SequenceEqual("RELT"u8));
    }

    [Fact]
    public void ANameIsFoundByItsBits()
    {
        string[] names = ["Event0", "Event1", "Event10", "Cutscene", "A", "Aa"];
        var tree = EventFlowWriter.Tree(names);
        Assert.Equal(names.Length + 1, tree.Count);
        foreach (var (name, i) in names.Select((name, i) => (name, i)))
        {
            byte[] key = Encoding.UTF8.GetBytes(name);
            int at = 0, to = tree[0].Zero;
            while (tree[to].Bit > tree[at].Bit)
            {
                int bit = tree[to].Bit;
                (at, to) = (to, (bit >> 3 < key.Length ? key[key.Length - 1 - (bit >> 3)] >> (bit & 7) & 1 : 0) == 0 ? tree[to].Zero : tree[to].One);
            }
            Assert.Equal(i + 1, to);
        }
        Assert.Throws<ImportException>(() => EventFlowWriter.Tree(["a", "a"]));
    }

    /// <summary>A state file of two states: one of a sequence of two clips, one of a clip.</summary>
    static byte[] States()
    {
        var texts = new MemoryStream();
        int Text(string text) { int at = (int)texts.Position; texts.Write(Encoding.UTF8.GetBytes(text + "\0")); return at; }
        int none = Text(""), cheer = Text("Cheer"), wait = Text("Wait"), start = Text("Act_Cheer_St"), loop = Text("Act_Cheer_Wait"), idle = Text("Act_Idle");
        const int states = 0x80, nodes = states + 2 * 0x30, bodies = nodes + 4 * 0x24, list = bodies + 0x40, pool = list + 0x80;
        byte[] data = [.. new byte[pool], .. texts.ToArray()];
        void Put(int at, int value) => BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(at), value);
        "ASB "u8.CopyTo(data);
        Put(4, 0x41B); Put(0x0C, 2); Put(0x14, 4); Put(0x18, nodes); Put(0x3C, pool);
        Put(states, cheer); Put(states + 0x2C, 0); Put(states + 0x30, wait); Put(states + 0x30 + 0x2C, 3);
        Put(nodes, 9); Put(nodes + 8, list); // (a sequence: its list is 8 into its body)
        Put(list + 8, 2); Put(list + 0x10, list + 0x20); Put(list + 0x14, list + 0x24); Put(list + 0x20, 1); Put(list + 0x24, 2);
        foreach (var (i, clip) in new[] { (1, start), (2, loop), (3, idle) }) { Put(nodes + 0x24 * i, 3); Put(nodes + 0x24 * i + 8, bodies + 0x10 * i); Put(bodies + 0x10 * i + 4, clip); }
        _ = none;
        return data;
    }

    [Fact]
    public void AStateLeadsToItsClips()
    {
        var states = AnimationStates.Read(States());
        Assert.Equal(["Cheer: Act_Cheer_St Act_Cheer_Wait", "Wait: Act_Idle"], states.Select(state => $"{state.Name}: {string.Join(' ', state.Clips)}"));
        Assert.Equal("Act_Cheer_St", AnimationStates.Shown(states[0], _ => true));
        Assert.Equal("Act_Cheer_Wait", AnimationStates.Shown(states[0], clip => clip.EndsWith("Wait")));
        Assert.Equal("Act_Idle", AnimationStates.Shown(states[1], _ => true));
        Assert.Null(AnimationStates.Shown(states[1], _ => false));
        Assert.Throws<ImportException>(() => AnimationStates.Read(new byte[0x100]));
    }
}
