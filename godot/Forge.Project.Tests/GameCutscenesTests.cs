using OcarinaForge.Import;
using Xunit;
using Changes = System.Collections.Generic.Dictionary<(string Shot, OcarinaForge.Import.CameraChannel Channel), OcarinaForge.Project.GameChannelChange>;

namespace OcarinaForge.Project.Tests;

[Trait("Area", "Cutscenes")]
public sealed class GameCutscenesTests : IDisposable
{
    internal const string Name = "Dm_Test_0010";
    readonly string _root = Path.Combine(Path.GetTempPath(), "forge-game-cutscenes-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_root, true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    /// <summary>A made-up cutscene of the game's: a shot that turns, one that looks at a point, and the first one again.</summary>
    internal static void Game(string dump)
    {
        void Put(string path, byte[] data)
        {
            string to = Path.Combine(dump, "romfs", path);
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            File.WriteAllBytes(to, data);
        }
        float[] values = [0.1f, 1000, 16 / 9f, 0.7f, 0, 2, 8, 0, 0, 0, 0];
        Put($"CameraAnimation/{Name}.camera.bfres.zs", SyntheticCamera.Write(
            new SyntheticCamera.Shot("C01-0", 60, false, values,
            [
                new(CameraChannel.X, 16, [new(0, 0, 0.1f), new(30, 3, 0.1f), new(60, 6, 0.1f)]),
                new(CameraChannel.LookY, 32, [new(0, 0, 0), new(20, 0.5f, 0), new(20, 0.5f, -0.02f), new(60, 0, 0)]),
            ]),
            // (enough keys for a patch to find them in the game's file)
            new SyntheticCamera.Shot("C02-0", 120, true, values, [new(CameraChannel.Y, 16, [.. Enumerable.Range(0, 61).Select(i => new CurveKey(2 * i, 2 + MathF.Sin(i * 0.7f), MathF.Cos(i * 1.3f) * 0.1f))])])));
        TimelineClip Shot(float start, float duration, string shot) => new(start, duration, 0, "EventMoveCameraAnimationInstructions", [new("SceneName", shot)]);
        FlowActor Who(string name, params FlowParameter[] parameters) => new(name, "", "", ["EventPlayASForTimeline", "EventMoveCameraAnimationInstructions", "EventStartVoice", "EventEventFadeInForTimeline"], [], parameters);
        Put($"Event/EventFlow/{Name}.bfevfl.zs", SyntheticEventFlow.Write(new EventFile(Name, [], [new Timeline(Name, 240,
            [
                Who("EventCameraActor"), Who("Obj_Tree", new("Position", new[] { 101f, 0f, -3f }), new FlowParameter("Rotation", new[] { 0f, 90f, 0f }), new FlowParameter("IsWorld", true)),
                Who("Player_Event", new FlowParameter("UseEventModelAnime", "Work/Model/Lost/Lost.fmdb")),
            ],
            [
                Shot(0, 61, "C01-0"), Shot(60, 120, "C02-0.camera"), Shot(180, 60, "C01-0"), Shot(230, 5, "C99-0"),
                new(0, 240, 2, "EventPlayASForTimeline", [new("ASName", "AS-C01-Player")]),
                new(30, 90, 0, "EventStartVoice", [new("Speaker", "Npc_Tree"), new("MessageId", $"EventFlowMsg/{Name}:Text_000")]),
                new(130, 20, 0, "EventStartVoice", [new("Speaker", "Npc_Tree"), new("MessageId", $"EventFlowMsg/{Name}:Text_001")]),
                new(0, 30, 0, "EventEventFadeInForTimeline", [new("Color", 1)]),
            ], [], [], [])])));
        Put($"Event/EventSetting/EventSettingComponent/GameEventBaseSetting/{Name}.game__event__GameEventBaseSetting.bgyml", BymlWriter.Dump(new Dictionary<string, object?>
        {
            ["EventBaseWorldPos"] = new Dictionary<string, object?> { ["X"] = 100f, ["Y"] = 0f, ["Z"] = 0f },
            ["MayaLocationParam"] = new Dictionary<string, object?> { ["BancParamName"] = "Work/Banc/GameBancParam/KokiriForest_Child.game__banc__GameBancParam.gyml" },
        }));
        Put("Mals/USen.Product.110.sarc", SarcArchive.Pack(new Dictionary<string, byte[]>
        {
            ["ActorMsg/Npc.msbt"] = SyntheticMsbt.Write([("Npc_Tree_Name", "A tree"u8.ToArray())]),
            [$"EventFlowMsg/{Name}.msbt"] = SyntheticMsbt.Write([("Text_000", "Who goes there?"u8.ToArray()), ("Text_001", ""u8.ToArray())]),
        }));
    }

    DumpFolder Dump()
    {
        string dump = SyntheticDump.Write(Path.Combine(_root, "dump"));
        Game(dump);
        return DumpFolder.Open(dump);
    }

    string Project() => Directory.CreateDirectory(Path.Combine(_root, "project")).FullName;

    static double At(IReadOnlyList<GameKnot> knots, double frame) => GameCutscenes.ValueAt(GameCutscenes.Beziers(knots), frame);

    [Fact]
    public void ACutsceneIsReadFromTheGamesFiles()
    {
        var dump = Dump();
        var listed = Assert.Single(GameCutscenes.List(dump));
        Assert.Equal((Name, "KokiriForest_Child", 4.0, 4), (listed.Name, listed.Map, listed.Seconds, listed.Shots));
        Assert.Contains("Obj_Tree", listed.Cast);

        var game = GameCutscenes.Read(dump, Name);
        Assert.Equal([100, 0, 0], game.Place);
        Assert.Equal([(0, "C01-0"), (60, "C02-0"), (180, "C01-0")], game.Cuts.Select(cut => ((int)cut.Start, cut.Shot)));
        // A place in the map's coordinates is one from the cutscene's own zero.
        var tree = Assert.Single(game.Cast);
        Assert.Equal(("Obj_Tree", 1.0, -3.0, 90.0), (tree.Actor, tree.At[0], tree.At[2], tree.Turned[1]));
        Assert.Equal((30, "Npc_Tree", $"EventFlowMsg/{Name}:Text_000"), ((int)game.Lines[0].Start, game.Lines[0].Speaker, game.Lines[0].Message));
        Assert.Equal((true, true), (Assert.Single(game.Fades).In, game.Fades[0].White));
        Assert.Contains(game.Notes, note => note.Contains("C99-0"));
        Assert.Contains(game.Notes, note => note.Contains("Player_Event"));
        Assert.Throws<ImportException>(() => GameCutscenes.Read(dump, "../" + Name));
    }

    [Fact]
    public void ATurnIsByTheGamesOrderOfTheAngles()
    {
        // (as the game has the paintings around a room: half a turn about x and z, and 60 degrees between them, is 120 about y)
        double[] one = new GamePerformer("", "", "", [1, 2, 3], [-180, 60, -180], [], []).Matrix(), other = new GamePerformer("", "", "", [1, 2, 3], [0, 120, 0], [], []).Matrix();
        Assert.All(one.Zip(other), pair => Assert.Equal(pair.Second, pair.First, 6));
    }

    [Fact]
    public void TheGamesKeysComeBackFromGodotAsTheyWere()
    {
        foreach (var shot in GameCutscenes.Read(Dump(), Name).Shots)
            foreach (var channel in GameCutscenes.Shown(shot.Aims))
            {
                var game = GameCutscenes.Knots(shot.Of(channel));
                Assert.Equal(shot.Of(channel).Select(key => (key.Frame, key.Value)).Distinct().Count(), game.Count);
                foreach (double start in new[] { 0.0, 60, 12345 })
                {
                    // (seconds and values in 32 bits, as Godot has them)
                    var back = GameCutscenes.Beziers(game).Select(key => new GameBezier(Math.Round((float)((start + key.Frame) / 60) * 60.0 - start, 4), (float)key.Value,
                        (float)(key.InFrame / 60) * 60.0, (float)key.InValue, (float)(key.OutFrame / 60) * 60.0, (float)key.OutValue)).ToList();
                    double least = CameraFile.Least(channel, shot.Aims);
                    Assert.Null(GameCutscenes.Diff(game, GameCutscenes.Knots(back, shot.Frames, least), least));
                }
            }
    }

    [Fact]
    public void ACornerKeepsBothOfItsSlopes()
    {
        var knots = GameCutscenes.Knots(GameCutscenes.Read(Dump(), Name).Shots[0].Of(CameraChannel.LookY));
        Assert.Equal([0, 20, 60], knots.Select(knot => knot.Frame));
        Assert.Equal((0, -0.02f), ((float)knots[1].In, (float)knots[1].Out));
        Assert.Equal(4, GameCutscenes.Keys(knots).Count);
    }

    [Fact]
    public void AKeyAddedGoesSmoothlyThroughAndNotPastWhereItTurns()
    {
        GameKnot[] knots = [new(0, 0, 0, 0), new(60, 6, 0, 0)];
        var between = GameCutscenes.With(knots, 30, 2);
        Assert.Equal((3, 0.1), (between.Count, Math.Round(between[1].In, 6)));
        var over = GameCutscenes.With(knots, 30, 9);
        Assert.Equal((0, 0), (over[1].In, over[1].Out));
        Assert.All(Enumerable.Range(0, 61), frame => Assert.InRange(At(over, frame), -1e-6, 9 + 1e-6));
        Assert.Equal(2, GameCutscenes.With(knots, 60, 1).Count);
    }

    [Fact]
    public void HandlesOfAnyLengthAreFollowedWithKeysBetween()
    {
        // (Godot lets a handle reach further or less far than the third of the way a game's key has)
        GameBezier[] keys = [new(0, 0, 0, 0, 25, 4), new(60, 6, -2, 0, 0, 0)];
        var knots = GameCutscenes.Knots(keys, 60, 0.001);
        Assert.True(knots.Count > 2);
        Assert.All(Enumerable.Range(0, 61), frame => Assert.Equal(GameCutscenes.ValueAt(keys, frame), At(knots, frame), 0.0035));
        Assert.Single(GameCutscenes.Fitted(_ => 4, 60, 0.001));
    }

    [Fact]
    public void WhatChangedIsKeptWithTheModAndNothingElse()
    {
        string project = Project();
        var game = GameCutscenes.Read(Dump(), Name);
        var knots = GameCutscenes.Knots(game.Shots[1].Of(CameraChannel.Y));
        var now = GameCutscenes.With([.. knots.Where(knot => knot.Frame != 40)], 80, 7);
        var change = GameCutscenes.Diff(knots, now, CameraFile.Least(CameraChannel.Y, true))!;
        // The game's other 59 keys are not in it.
        Assert.Equal((1, 1), (change.Set.Count, change.Gone.Count));
        Assert.Equal((80, 7.0, 40), (change.Set[0].Frame, change.Set[0].Value, change.Gone[0]));
        Assert.Equal(now.Select(knot => knot.Frame), GameCutscenes.Apply(knots, change).Select(knot => knot.Frame));

        Assert.Empty(GameCutscenes.Changed(project));
        Assert.False(GameCutscenes.WriteChanges(project, Name, new Changes()));
        var changes = new Changes { [("C02-0", CameraChannel.Y)] = change };
        Assert.True(GameCutscenes.WriteChanges(project, Name, changes));
        Assert.False(GameCutscenes.WriteChanges(project, Name, changes));
        Assert.Equal([Name], GameCutscenes.Changed(project));
        var read = Assert.Single(GameCutscenes.ReadChanges(project, Name));
        Assert.Equal(("C02-0", CameraChannel.Y), read.Key);
        Assert.Equal((change.Set[0], change.Gone[0]), (read.Value.Set[0], read.Value.Gone[0]));
        Assert.True(GameCutscenes.WriteChanges(project, Name, new Changes()));
        Assert.Empty(GameCutscenes.Changed(project));
    }

    [Fact]
    public void TheExportIsAPatchOfTheGamesFile()
    {
        var dump = Dump();
        string project = Project();
        GameCutscenes.WriteChanges(project, Name, new Changes { [("C02-0", CameraChannel.Y)] = new([new(80, 7, 0, 0)], []) });
        var warnings = new List<string>();
        var (path, patch) = Assert.Single(GameCutscenes.Collect(dump, project, [], warnings));
        Assert.Empty(warnings);
        Assert.Equal($"romfs/CameraAnimation/{Name}.camera.bfres.zs.lspatch", path);
        byte[] original = dump.Read(GameCutscenes.CameraPath(Name));
        var (was, made) = (CameraFile.Read(original), CameraFile.Read(LsPatch.Apply(original, patch)));
        Assert.Equal(7, made[1].At(CameraChannel.Y, 80), 3);
        Assert.Equal(was[1].At(CameraChannel.Y, 20), made[1].At(CameraChannel.Y, 20), 5);
        Assert.Equal(was[0].Keys, made[0].Keys);
    }

    [Fact]
    public void WhatCannotBeExportedIsLeftOutWithAWarning()
    {
        var dump = Dump();
        string project = Project();
        GameCutscenes.WriteChanges(project, Name, new Changes { [("C02-0", CameraChannel.Y)] = new([new(80, 7, 0, 0)], []) });
        // The author's own file of the same path wins.
        foreach (string own in new[] { GameCutscenes.PatchPath(Name), "romfs/" + GameCutscenes.CameraPath(Name) })
        {
            var said = new List<string>();
            Assert.Empty(GameCutscenes.Collect(dump, project, [own], said));
            Assert.Contains(Name, Assert.Single(said));
        }
        GameCutscenes.WriteChanges(project, Name, new Changes { [("C77-0", CameraChannel.Y)] = new([new(80, 7, 0, 0)], []) });
        GameCutscenes.WriteChanges(project, "Dm_Gone", new Changes { [("C01-0", CameraChannel.Y)] = new([new(80, 7, 0, 0)], []) });
        File.WriteAllText(Path.Combine(ModOverlay.Path(project), GameCutscenes.Folder, "Dm_Torn.json"), "{");
        var warnings = new List<string>();
        Assert.Empty(GameCutscenes.Collect(dump, project, [], warnings));
        Assert.Equal(3, warnings.Count);
    }
}
