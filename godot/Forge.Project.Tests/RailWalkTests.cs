using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

[Trait("Area", "Actors")]
public sealed class RailWalkTests
{
    static readonly Dictionary<string, object?> Stop = new()
    {
        ["Dynamic"] = new Dictionary<string, object?> { ["WaitFrame"] = 60f, ["WaitASKeyName"] = "Act_Look" },
    };

    [Fact]
    public void GoesRoundAClosedRailAndWaitsWhereAPointSays()
    {
        var walk = new RailWalk([new(1, [0, 0, 0]), new(2, [4, 0, 0], Extra: Stop), new(3, [4, 0, 4])], true, 2);
        // Two seconds a side, two waiting at the second point, and the way back is the diagonal.
        Assert.Equal(2 + 2 + 2 + MathF.Sqrt(32) / 2, walk.Duration, 3);
        Near(walk.At(1), 2, 0, 0, -1);
        Assert.Equal((1f, 0f), (walk.At(1).DirectionX, walk.At(1).DirectionZ));
        Near(walk.At(3), 4, 0, 0, 1);
        // While it waits it faces the way it goes next.
        Assert.Equal((0f, 1f), (walk.At(3).DirectionX, walk.At(3).DirectionZ));
        Near(walk.At(5), 4, 0, 2, -1);
        Near(walk.At(walk.Duration + 1), 2, 0, 0, -1);
        Assert.Equal("Act_Look", RailWalk.WaitAnimation(new RailPoint(2, [0, 0, 0], Extra: Stop)));
        Assert.Equal(2, RailWalk.WaitSeconds(new RailPoint(2, [0, 0, 0], Extra: Stop)));
    }

    [Fact]
    public void WalksAnOpenRailToItsEndAndBack()
    {
        var walk = new RailWalk([new(1, [0, 0, 0]), new(2, [0, 1, 6]), new(3, [0, 1, 6.5f], Extra: Stop)], false, 1);
        float length = MathF.Sqrt(37) + 0.5f;
        Assert.Equal(2 * length + 2, walk.Duration, 3);
        var turning = walk.At(length + 1);
        Near(turning, 0, 1, 6.5f, 2);
        var back = walk.At(length + 2 + 0.25f);
        Near(back, 0, 1, 6.25f, -1);
        Assert.Equal(-1, back.DirectionZ);
        Assert.Throws<InvalidOperationException>(() => new RailWalk([new(1, [0, 0, 0])], false, 1));
        Assert.Throws<InvalidOperationException>(() => new RailWalk([new(1, [0, 0, 0]), new(2, [1, 0, 0])], false, 0));
    }

    [Fact]
    public void ReadsWhetherAnActorsScheduleWalksItsRail()
    {
        string root = Path.Combine(Path.GetTempPath(), "forge-walk-" + Guid.NewGuid().ToString("N"));
        try
        {
            string dump = SyntheticDump.Write(root);
            uint wander = Murmur3.Hash32("Wander1"), other = Murmur3.Hash32("Action1");
            // The actor names no schedule of its own: the one it builds on does.
            Actor("Npc_Walker", parent: "Work/Actor/Npc_Base.engine__actor__ActorParam.gyml",
                basePart: ("Npc_Base", "?Component/AIScheduleParam/Walker.game__component__AIScheduleParam.bgyml"));
            Schedule("Walker", [Action(wander, "Walk_Slowly")], []);
            Actor("Npc_Day", reference: "?Component/AIScheduleParam/Day.game__component__AIScheduleParam.bgyml");
            Schedule("Day", [Action(other)], [Action(wander)]);
            Actor("Npc_Still", reference: "Work/Component/AIScheduleParam/Still.game__component__AIScheduleParam.gyml");
            Schedule("Still", [Action(other)], []);
            Actor("Obj_Spike");
            var folder = DumpFolder.Open(dump);
            Assert.Equal(new ActorSchedule(RailWalking.Usually, "Walk_Slowly"),
                ActorSchedule.Read(folder, "Npc_Walker"));
            Assert.Equal(RailWalking.Sometimes, ActorSchedule.Read(folder, "Npc_Day").Walking);
            Assert.Equal(RailWalking.Never, ActorSchedule.Read(folder, "Npc_Still").Walking);
            Assert.Equal(RailWalking.NoSchedule, ActorSchedule.Read(folder, "Obj_Spike").Walking);
            Assert.Equal(RailWalking.NoSchedule, ActorSchedule.Read(folder, "Obj_None").Walking);

            // The project's edited copy of a schedule counts, as it goes into the mod.
            const string still = "Component/AIScheduleParam/Still.game__component__AIScheduleParam.bgyml";
            Assert.Equal(still, ActorSchedule.FileOf(folder, "Npc_Still"));
            Assert.Null(ActorSchedule.FileOf(folder, "Obj_Spike"));
            string project = Path.Combine(root, "project");
            Assert.Contains(still, new ProjectSchedules(folder, project).HowToWalk("Npc_Still"));
            string copy = DataEdits.Create(folder, ModOverlay.Path(project), still);
            Assert.Equal(RailWalking.Never, new ProjectSchedules(folder, project).Read("Npc_Still").Walking);
            string text = File.ReadAllText(copy), edited = text.Replace(other.ToString(), wander.ToString());
            Assert.NotEqual(text, edited);
            File.WriteAllText(copy, edited);
            Assert.Equal(RailWalking.Usually, new ProjectSchedules(folder, project).Read("Npc_Still").Walking);
            Assert.Equal(RailWalking.Never, ActorSchedule.Read(folder, "Npc_Still").Walking);
            // An export leaves out a copy of another version of the file, and a file it cannot read.
            File.WriteAllText(copy, edited.Replace("\"source\": \"", "\"source\": \"0"));
            Assert.Equal(RailWalking.Never, new ProjectSchedules(folder, project).Read("Npc_Still").Walking);
            File.WriteAllText(copy, "{");
            Assert.Equal(RailWalking.Never, new ProjectSchedules(folder, project).Read("Npc_Still").Walking);

            // So does an edited pack file that names another schedule.
            const string param = "Pack/Actor/Npc_Still.pack.zs/Actor/Npc_Still.engine__actor__ActorParam.bgyml";
            string named = DataEdits.Create(folder, ModOverlay.Path(project), param);
            File.WriteAllText(named, File.ReadAllText(named).Replace("Still.game__component__AIScheduleParam",
                "Walker.game__component__AIScheduleParam"));
            Assert.Equal(RailWalking.Usually, new ProjectSchedules(folder, project).Read("Npc_Still").Walking);

            void Actor(string name, string? reference = null, string? parent = null,
                (string Name, string Reference)? basePart = null)
            {
                var files = new Dictionary<string, byte[]> { [Member(name)] = Parameters(reference, parent) };
                if (basePart is { } built) files[Member(built.Name)] = Parameters(built.Reference, null);
                Write($"Pack/Actor/{name}.pack.zs", SarcArchive.Pack(files));
            }

            void Schedule(string name, List<object?> usual, List<object?> story) => Write(
                $"Component/AIScheduleParam/{name}.game__component__AIScheduleParam.bgyml",
                BymlWriter.Dump(new Dictionary<string, object?>
                {
                    ["DefaultSchedule"] = new Dictionary<string, object?> { ["ActionSchedule"] = usual },
                    ["ConditionalSchedule"] = story.Count == 0 ? new List<object?>() : new List<object?>
                        { new Dictionary<string, object?> { ["ActionSchedule"] = story } },
                }));

            void Write(string path, byte[] data)
            {
                string file = Path.Combine(dump, "romfs", path);
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                File.WriteAllBytes(file, data);
            }
        }
        finally
        {
            Directory.Delete(root, true);
        }

        static string Member(string actor) => $"Actor/{actor}.engine__actor__ActorParam.bgyml";

        static byte[] Parameters(string? reference, string? parent)
        {
            var document = new Dictionary<string, object?> { ["Components"] = new Dictionary<string, object?>() };
            if (reference is not null)
                ((Dictionary<string, object?>)document["Components"]!)["AIScheduleRef"] = reference;
            if (parent is not null) document["$parent"] = parent;
            return BymlWriter.Dump(document);
        }

        static object Action(uint type, string? gait = null)
        {
            var action = new Dictionary<string, object?> { ["ActionType"] = new BymlU32(type) };
            if (gait is not null) action["Setting"] = new Dictionary<string, object?> { ["MovingAS"] = gait };
            return action;
        }
    }

    static void Near(RailWalk.State state, float x, float y, float z, int waiting)
    {
        Assert.Equal(x, state.X, 2);
        Assert.Equal(y, state.Y, 2);
        Assert.Equal(z, state.Z, 2);
        Assert.Equal(waiting, state.WaitingAt);
    }
}
