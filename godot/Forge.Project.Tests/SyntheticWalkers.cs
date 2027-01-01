using System.Buffers.Binary;
using System.Text;
using OcarinaForge.Import;

namespace OcarinaForge.Project.Tests;

/// <summary>
/// Characters of a made-up game that can and cannot walk where a day sends them: a boy with every clip of a walk and of a run
/// (<c>Npc_Zz_Boy</c>), a girl of the same bones with the straight walk only (<c>Npc_Zz_Lass</c>), a statue without any
/// (<c>Npc_Zz_Still</c>), and a doll with the boy's clips whose walk is an empty place (<c>Npc_Zz_Doll</c>). The boy's day has
/// hours, and the girl is in a step of the story.
/// </summary>
static class SyntheticWalkers
{
    public const string Boy = "Npc_Zz_Boy", Lass = "Npc_Zz_Lass", Still = "Npc_Zz_Still", Doll = "Npc_Zz_Doll";

    /// <summary>The clips of setting off, stopping, bends and slopes the game's own walks have.</summary>
    static readonly string[] Steps =
    [
        "U45", "D45", "Curve_L90", "Curve_R90",
        .. new[] { "L0", "L90", "L135", "L180", "R0", "R90", "R135", "R180" }.Select(side => $"St_{side}"),
        .. new[] { "000", "025", "050", "075" }.SelectMany(at => new[] { "", "_L90", "_L180", "_R90", "_R180" }.Select(side => $"Ed_{at}{side}")),
    ];

    /// <summary>Adds them to a dump.</summary>
    /// <param name="model">The bytes of their model.</param>
    public static void Write(string dump, byte[]? model = null)
    {
        Put(dump, "Model/Walker.Walker.bfres", model ?? SyntheticDump.TreeBytes());
        string[] stands = ["Act_Point", "Rest_Doze", "Sleep_Lie"];
        Put(dump, "Model/Npc_Zz_Boy_Animation.anim.bfres.zs", ZstdFrames.Compress(Clips(0, ["Def_Move_Walk", "Def_Move_Run", "Def_Move_RunToWalk_L_Cba", .. Steps.Select(step => $"Def_Move_Walk_{step}_Cba"), .. stands])));
        // A longer arm, a body too far from the girl's to lend her anything.
        Put(dump, "Model/Npc_Ab_Giant_Animation.anim.bfres.zs", ZstdFrames.Compress(Clips(3, ["Def_Move_Walk", .. Steps.Select(step => $"Def_Move_Walk_{step}_Cba")])));
        Put(dump, "Model/Npc_Zz_Lass_Animation.anim.bfres.zs", ZstdFrames.Compress(Clips(0.01f, ["Def_Move_Walk", .. stands])));
        Put(dump, "Model/Npc_Zz_Still_Animation.anim.bfres.zs", ZstdFrames.Compress(Clips(0, stands)));
        Put(dump, "AS/Boy.root.asb.zs", ZstdFrames.Compress(States(("Walk", "Def_Move_Walk"), ("Stop", "Def_Move_RunToWalk_L"), ("Rest_Sleep", "Rest_Doze"), ("Act_Wave", "Act_Point"), ("Act_None", "Act_Gone"), ("Talk", "Act_Point"))));
        Put(dump, "AS/Still.root.asb.zs", ZstdFrames.Compress(States(("Sleep", "Sleep_Lie"))));
        Put(dump, "AS/Doll.root.asb.zs", ZstdFrames.Compress(States(("Walk", ""), ("Stop", ""), ("Act_Wave", "Act_Point"))));
        Pack(dump, Doll, "Doll", new(), clips: Boy, brain: "Npc_Blocker.brain.root");
        Pack(dump, Boy, "Boy", new() { ["DefaultSchedule"] = new Dictionary<string, object?> { ["ActionSchedule"] = new List<object?> { Part("Action1", 12, 30), Part("Wander1", 6, 0), Part("GoBackHome", 18, 0) } } });
        Pack(dump, Lass, "Boy", new()
        {
            ["DefaultSchedule"] = new Dictionary<string, object?>(),
            ["ConditionalSchedule"] = new List<object?> { new Dictionary<string, object?> { ["ConditionFlag"] = "Any" } },
        });
        Pack(dump, Still, "Still", null);
        Put(dump, "RSDB/Challenge.Product.110.rstbl.byml.zs", ZstdFrames.Compress(BymlWriter.Dump(new List<object?>
        {
            new Dictionary<string, object?>
            {
                ["__RowId"] = "Zz", ["Steps"] = new List<object?>
                {
                    new Dictionary<string, object?> { ["Participants"] = new List<object?>
                    {
                        new Dictionary<string, object?> { ["ActorName"] = Lass, ["Schedule"] = "Work/Zz.gyml" },
                        new Dictionary<string, object?> { ["ActorName"] = Boy },
                    } },
                },
            },
        })));
    }

    static Dictionary<string, object?> Part(string does, int hour, int minutes) => new()
    {
        ["ActionTimeDivision"] = new BymlU32(Murmur3.Hash32("Free")), ["ActionType"] = new BymlU32(Murmur3.Hash32(does)), ["StartTime"] = hour, ["StartTime_Minutes"] = minutes,
    };

    static void Pack(string dump, string actor, string states, Dictionary<string, object?>? day, string? clips = null, string brain = ActorBehaviour.UsualBrain)
    {
        var components = new Dictionary<string, object?>
        {
            ["ModelInfoRef"] = $"?Component/ModelInfo/{actor}.engine__component__ModelInfo.bgyml",
            ["AnimationRef"] = $"?Component/AnimationParam/{actor}.engine__component__AnimationParam.bgyml",
            ["ASRef"] = $"?AS/{states}.root.asb",
            ["BSARef"] = $"?Component/BSAParam/{actor}.game__component__BSAParam.bgyml",
        };
        if (day is not null) components["AIScheduleRef"] = $"?Component/AIScheduleParam/{actor}.game__component__AIScheduleParam.bgyml";
        var files = new Dictionary<string, object?>
        {
            [$"Actor/{actor}.engine__actor__ActorParam.bgyml"] = new Dictionary<string, object?> { ["Components"] = components },
            [$"Component/ModelInfo/{actor}.engine__component__ModelInfo.bgyml"] = new Dictionary<string, object?> { ["ModelProjectName"] = "Walker", ["FmdbName"] = "Walker" },
            [$"Component/AnimationParam/{actor}.engine__component__AnimationParam.bgyml"] = new Dictionary<string, object?>
            {
                ["AnimationResources"] = new List<object?> { new Dictionary<string, object?> { ["ModelProjectName"] = $"{clips ?? actor}_Animation" } },
            },
            [$"Component/BSAParam/{actor}.game__component__BSAParam.bgyml"] = new Dictionary<string, object?> { ["$parent"] = "Work/Component/BSAParam/Zz.game__component__BSAParam.gyml" },
            ["Component/BSAParam/Zz.game__component__BSAParam.bgyml"] = new Dictionary<string, object?> { ["BrainAinPath"] = $"Work/AI/Root/{brain}.ain" },
        };
        if (day is not null) files[$"Component/AIScheduleParam/{actor}.game__component__AIScheduleParam.bgyml"] = day;
        Put(dump, $"Pack/Actor/{actor}.pack.zs", ZstdFrames.Compress(SarcArchive.Pack(files.ToDictionary(file => file.Key, file => BymlWriter.Dump(file.Value)))));
    }

    /// <summary>An animation file whose clips all move one bone, <c>Arm</c>, which begins at <paramref name="at"/>.</summary>
    static byte[] Clips(float at, IReadOnlyList<string> names)
    {
        const int header = 0x100, size = 80;
        int bone = header + size * names.Count + 0x40, curve = bone + 0x40, frames = curve + 0x40, keys = frames + 0x20, map = keys + 0x20, tree = map + 0x10, texts = tree + 0x20 + 16 * names.Count;
        var data = new byte[texts + 0x20 + names.Sum(name => name.Length + 4)];
        void U64(int to, int value) => BinaryPrimitives.WriteInt64LittleEndian(data.AsSpan(to), value);
        void U16(int to, int value) => BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(to), (ushort)value);
        void F32(int to, float value) => BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(to), value);
        int next = texts;
        int Text(string text)
        {
            int here = next;
            U16(here, text.Length);
            Encoding.ASCII.GetBytes(text).CopyTo(data.AsSpan(here + 2));
            next += (text.Length + 4) & ~1;
            return here;
        }
        "FRES    "u8.CopyTo(data);
        U16(0x0A, 10);
        U16(0x0C, 0xFEFF);
        U64(0x58, header);
        U64(0x60, tree);
        data[tree + 4] = (byte)names.Count;
        U64(bone, Text("Arm"));
        U64(bone + 8, curve);
        data[bone + 46] = 1;
        U64(curve, frames);
        U64(curve + 8, keys);
        U16(curve + 0x10, 1 << 4);
        U16(curve + 0x12, 2);
        data[curve + 0x14] = 0x10;
        F32(curve + 0x20, 1);
        F32(curve + 0x28, 10);
        F32(frames + 4, 10);
        F32(keys, at);
        F32(keys + 8, at);
        for (int i = 0; i < names.Count; i++)
        {
            int clip = header + size * i;
            "FSKA"u8.CopyTo(data.AsSpan(clip));
            int name = Text(names[i]);
            U64(clip + 8, name);
            U64(tree + 0x20 + 16 * i, name);
            U64(clip + 0x20, map);
            U64(clip + 0x28, bone);
            data[clip + 0x40] = 10;
            data[clip + 0x44] = 1;
            data[clip + 0x4C] = 1;
        }
        return data;
    }

    /// <summary>A state file whose states each play one clip, or hold nothing where no clip is named.</summary>
    static byte[] States(params (string Name, string Clip)[] states)
    {
        var texts = new MemoryStream();
        texts.WriteByte(0);
        int Text(string text) { int at = (int)texts.Position; texts.Write(Encoding.UTF8.GetBytes(text + "\0")); return at; }
        var named = states.Select(state => (Name: Text(state.Name), Clip: Text(state.Clip))).ToList();
        int nodes = 0x80 + states.Length * 0x30, bodies = nodes + states.Length * 0x24, pool = bodies + states.Length * 0x10;
        byte[] data = [.. new byte[pool], .. texts.ToArray()];
        void Put(int at, int value) => BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(at), value);
        "ASB "u8.CopyTo(data);
        Put(4, 0x41B); Put(0x0C, states.Length); Put(0x14, states.Length); Put(0x18, nodes); Put(0x3C, pool);
        for (int i = 0; i < states.Length; i++)
        {
            Put(0x80 + i * 0x30, named[i].Name); Put(0x80 + i * 0x30 + 0x2C, i);
            Put(nodes + i * 0x24, states[i].Clip.Length == 0 ? 13 : 3); Put(nodes + i * 0x24 + 8, bodies + i * 0x10); Put(bodies + i * 0x10 + 4, named[i].Clip);
        }
        return data;
    }

    static void Put(string dump, string path, byte[] data)
    {
        string file = Path.Combine(dump, "romfs", path.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllBytes(file, data);
    }
}
