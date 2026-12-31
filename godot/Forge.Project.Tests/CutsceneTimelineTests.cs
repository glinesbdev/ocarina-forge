using System.Text;
using System.Text.Json;
using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

/// <summary>Cutscenes made in Godot's Animation panel: what is kept of one, the game event written for it, and how it plays.</summary>
[Trait("Area", "Cutscenes")]
public sealed class CutsceneTimelineTests : IDisposable
{
    const string Bank = "Banc/Field/Field_Child_Static.bcett.byml", Host = "Event/EventFlow/" + CutsceneEvents.Flow + ".bfevfl", Who = "Npc_Test";

    readonly string _root = Path.Combine(Path.GetTempPath(), "forge-cutscene-timeline-" + Guid.NewGuid().ToString("N"));
    readonly string _project, _dump;

    public CutsceneTimelineTests()
    {
        _project = Path.Combine(_root, "project");
        Directory.CreateDirectory(_project);
        _dump = SyntheticDump.Write(Path.Combine(_root, "dump"));
        Game("GameData/GameDataList.Product.110.byml", BymlWriter.Dump(new Dictionary<string, object?> { ["Data"] = new Dictionary<string, object?> { ["Bool"] = new List<object?>(), ["Int"] = new List<object?>() } }));
        foreach (string table in new[] { "EventSetting", "GameAnalyzedEventInfo" })
            Game($"RSDB/{table}.Product.110.rstbl.byml", BymlWriter.Dump(new List<object?> { new Dictionary<string, object?> { ["__RowId"] = CutsceneEvents.Event } }));
        Game(Host, SyntheticEventFlow.Write(new EventFile(CutsceneEvents.Flow,
        [
            new Flowchart(CutsceneEvents.Flow, [new FlowActor("GameSystemActor", "", "", ["EventTalkWithSpeakerName"], [], [])],
                [new ActionEvent("Event5", -1, 0, "EventTalkWithSpeakerName", [new("IsWaitEnd", true), new("SpeakerActor", "x"), new("MessageId", "x")])],
                [new("CheckRestrictedDoor", 0, [])]),
        ], [])));
        Game("Mals/USen.Product.110.sarc", SarcArchive.Pack(new Dictionary<string, byte[]>
        {
            [CutsceneEvents.LineFile + ".msbt"] = SyntheticMsbt.Write([("Game", "x"u8.ToArray())]),
            [CutsceneEvents.NameFile + ".msbt"] = SyntheticMsbt.Write([("Npc_Test_Name", "x"u8.ToArray())]),
        }));
        Game($"Pack/Actor/{Who}.pack.zs", [1]);
        Game(Bank, BymlWriter.Dump(new Dictionary<string, object?> { ["Actors"] = new List<object?>(), ["AiGroups"] = new List<object?>() }));
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    void Game(string path, byte[] data)
    {
        string file = Path.Combine(DumpFolder.Open(_dump).Romfs, path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllBytes(file, data);
    }

    static CutView View(double x) => new(new CutPoint(x, 3, 8), new CutPoint(0, 1, 0), 40);

    static readonly CutTimeline Line = new("res://cutscenes/Meeting.tscn", 4,
        [new(0, View(0)), new(2, View(4)), new(2, View(-5)), new(4, View(-5))],
        [new CutLine("Saria", "Hello", 1, 1)],
        [
            new CutCue("place", 0, "Link", At: new CutPoint(1, 0, 2), Turn: 90),
            new CutCue("play", 1, "Saria", "Act_Cheer"), new CutCue("flag", 1.5, "", "Met_Saria", 1),
            new CutCue("moment", 2.5, "", "half way"), new CutCue("add", 3, "", "Count", 2),
        ],
        [new("Link", CutsceneCues.Link), new("Saria", Who, "Saria_1")]);

    static readonly Cutscene Meeting = new("Meeting", "Field_Child", true, true, [], Line);

    /// <summary>The steps of a flow from one of them on, a fork's branches in brackets.</summary>
    static string Walk(Flowchart chart, int at)
    {
        var said = new List<string>();
        while (at >= 0)
        {
            object? Value(ActionEvent step, string name) => step.Parameters.FirstOrDefault(item => item.Name == name)?.Value;
            switch (chart.Events[at])
            {
                case ActionEvent step:
                    string actor = chart.Actors[step.Actor].Name;
                    said.Add(step.Action switch
                    {
                        "EventWait" => $"wait {Value(step, "Frames")}",
                        "EventTalkWithSpeakerName" => $"talk {Value(step, "SpeakerActor")}",
                        "EventMoveToTargetPosCamera" => $"angle {Value(step, "TargetFovy")}{(Value(step, "MoveTime") is int and > 0 and var frames ? $" over {frames}" : "")}",
                        _ => $"{actor} {Value(step, "GameDataName") ?? Value(step, "ASName") ?? "goes"} {Value(step, "Value")}".Trim(),
                    });
                    at = step.Next;
                    break;
                case ForkEvent fork:
                    said.Add("[" + string.Join(" / ", fork.Branches.Select(branch => Walk(chart, branch))) + "]");
                    at = fork.Join;
                    break;
                case JoinEvent join: at = join.Next; break;
            }
        }
        return string.Join(", ", said);
    }

    [Fact]
    public void ItsEventDoesEverythingAtItsTimeAndBesideTheLines()
    {
        Assert.Empty(Cutscenes.ProblemsOf(Meeting, [Meeting]));
        Cutscenes.Save(_project, [Meeting]);
        var kept = Assert.Single(Cutscenes.Read(_project).Scenes);
        Assert.Equal(Line.Cues, kept.Timeline!.Cues);
        Assert.Equal(Line.Performers, kept.Timeline.Performers);
        var warnings = new List<string>();
        var result = CutsceneEvents.Collect(DumpFolder.Open(_dump), _project, warnings);
        Assert.Equal(3, warnings.Count);
        Assert.Contains(warnings, text => text.Contains("sets the flag Met_Saria, which neither the game nor this mod has"));
        ProjectFlags.Put(_project, new ProjectFlag("Met_Saria"));
        ProjectFlags.Put(_project, new ProjectFlag("Count"));
        warnings.Clear();
        CutsceneEvents.Collect(DumpFolder.Open(_dump), _project, warnings);
        Assert.Contains("gives the flag Count a number, and it is no number", Assert.Single(warnings, text => !text.Contains("start it again")));
        ProjectFlags.Put(_project, new ProjectFlag("Count", Number: true));
        warnings.Clear();
        result = CutsceneEvents.Collect(DumpFolder.Open(_dump), _project, warnings);
        Assert.Contains("start it again", Assert.Single(warnings));
        string key = CutsceneEvents.Key(_project, Meeting);
        // The event's row names the new file.
        var set = JsonDocument.Parse(result.Files.Single(file => file.Path.EndsWith("events0.json")).Data).RootElement.GetProperty("rows")[0].GetProperty("set");
        Assert.Equal(($"Work/Event/EventFlow/{key}.evfc", "Cutscene"), (set.GetProperty("FlowchartFileName").GetString(), set.GetProperty("EntryPointName").GetString()));
        Assert.False(JsonDocument.Parse(result.Files.Single(file => file.Path.EndsWith("events1.json")).Data).RootElement.GetProperty("rows")[0].TryGetProperty("set", out _));
        foreach (var (path, data) in result.Files.Where(file => file.Path.EndsWith(".json")))
        {
            var found = PatchCheck.Check(DumpFolder.Open(_dump), data);
            Assert.True(found.Refused.Count + found.Warnings.Count == 0, $"{path}: {string.Join(" ", found.Refused.Concat(found.Warnings))}");
        }

        var chart = Assert.Single(EventFlowReader.Read(result.Files.Single(file => file.Path == $"romfs/Event/EventFlow/{key}.bfevfl").Data).Flowcharts);
        Assert.Equal((key, "Cutscene"), (chart.Name, Assert.Single(chart.EntryPoints).Name));
        // It stands still at the line: what is due with it is done as its box opens, and what is due later comes after it.
        Assert.Equal($"GameDataActor {key}_Go False, angle 40, Player_Event goes, wait 30, {Who} Act_Cheer, GameDataActor {key}_Cue 1, "
            + $"talk {Who}, GameDataActor {key}_Cue 2, wait 15, GameDataActor Met_Saria True, "
            + $"wait 45, GameDataActor Count 2, wait 30, GameDataActor {key}_Cue 3", Walk(chart, chart.EntryPoints[0].Event));
        Assert.Contains(chart.Actors, actor => actor is { Name: Who, SubName: "Saria_1" } && actor.Actions.SequenceEqual(["EventPlayAS"]));
        Assert.Contains(chart.Actors, actor => actor.Name == "Player_Event" && actor.Parameters.Any(item => item is { Name: "ExceptionalBindType", Value: 4 }));

        // A line that the rest goes on beside has it in a branch.
        var beside = Meeting with { Timeline = Line with { Lines = [Line.Lines[0] with { Meanwhile = true }] } };
        Assert.NotEqual(key, CutsceneEvents.Key(_project, beside));
        Cutscenes.Save(_project, [beside]);
        result = CutsceneEvents.Collect(DumpFolder.Open(_dump), _project, warnings);
        key = CutsceneEvents.Key(_project, beside);
        chart = Assert.Single(EventFlowReader.Read(result.Files.Single(file => file.Path == $"romfs/Event/EventFlow/{key}.bfevfl").Data).Flowcharts);
        Assert.Equal($"GameDataActor {key}_Go False, angle 40, Player_Event goes, wait 30, GameDataActor {key}_Cue 1, "
            + $"[talk {Who} / {Who} Act_Cheer, wait 15, GameDataActor Met_Saria True], GameDataActor {key}_Cue 2, "
            + $"wait 30, GameDataActor Count 2, wait 30, GameDataActor {key}_Cue 3", Walk(chart, chart.EntryPoints[0].Event));
        // Two things at once are two actors' waits.
        Assert.Equal(2, chart.Events.OfType<ActionEvent>().Where(step => step.Action == "EventWait").Select(step => step.Actor).Distinct().Count());
    }

    /// <summary>Once the player has gone on, a line's own time is left out as far as nothing happens in it.</summary>
    [Fact]
    public void AfterALineItGoesOnWhereSomethingHappens()
    {
        static double On(double at, double seconds, List<CutKey> camera, params CutCue[] cues) => Assert.Single(CutsceneEvents.Lines(
            Meeting with { Timeline = Line with { Camera = camera, Cues = [.. cues], Lines = [new CutLine("", "a", at, seconds)] } })).On;
        List<CutKey> still = [new(0, View(0))], glide = [new(0, View(0)), new(2, View(0)), new(3, View(5))], cut = [new(0, View(0)), new(2, View(0)), new(2, View(5)), new(4, View(5))];
        Assert.Equal(3, On(1, 2, still));
        Assert.Equal(1.5, On(1, 2, still, new CutCue("flag", 1, Name: "a"), new CutCue("flag", 1.5, Name: "b"), new CutCue("flag", 1.7, Name: "c")));
        Assert.Equal(2, On(1, 2, glide));
        Assert.Equal(2.5, On(2.5, 1, glide)); // (in the middle of a move)
        Assert.Equal(2, On(1, 2, cut));
        Assert.Equal(3, On(2, 1, cut)); // (the cut is as its box opens)
        Assert.Equal(1.5, On(1, 0.5, cut));
    }

    [Fact]
    public void WhatTheEventDoesIsInItsKeyAndWhereTheCameraIsIsNot()
    {
        string key = CutsceneEvents.Key(_project, Meeting);
        Assert.Equal(key, CutsceneEvents.Key(_project, Meeting with { Timeline = Line with { Camera = [new(0, View(9)), new(4, View(2))] } }));
        // (its angle is the event's to set)
        Assert.NotEqual(key, CutsceneEvents.Key(_project, Meeting with { Timeline = Line with { Camera = [new(0, View(9) with { Fov = 41 }), new(4, View(2) with { Fov = 41 })] } }));
        Assert.NotEqual(key, CutsceneEvents.Key(_project, Meeting with { Timeline = Line with { Blend = 1 } }));
        Assert.Equal(key, CutsceneEvents.Key(_project, Meeting with { Timeline = Line with { Cues = [.. Line.Cues.Where(cue => cue.Kind != "moment")] } }));
        foreach (var cues in new List<CutCue>[] { [], [.. Line.Cues.Skip(1)], [Line.Cues[0] with { Turn = 5 }, .. Line.Cues.Skip(1)] })
            Assert.NotEqual(key, CutsceneEvents.Key(_project, Meeting with { Timeline = Line with { Cues = cues } }));
    }

    /// <summary>In an event the game keeps the camera's angle of its own, so the event has the cutscene's as steps.</summary>
    [Fact]
    public void TheCamerasAngleIsStepsOfItsEvent()
    {
        static CutKey Key(double time, double fov) => new(time, View(0) with { Fov = fov });
        static string Told(Cutscene scene) => string.Join(", ", CutsceneEvents.Angles(scene).Select(cue =>
            $"{FormattableString.Invariant($"{Math.Round(cue.Time * 30, 1)}: {cue.Amount}")}{(cue.Value > 0 ? $" over {cue.Value}" : "")}{(CutsceneCues.IsCut(cue) ? " cut" : "")}"));
        static string Of(List<CutKey> camera, double blend = 0, params CutLine[] lines) =>
            Told(Meeting with { Timeline = Line with { Camera = camera, Blend = blend, Lines = [.. lines], Cues = [] } });
        List<CutKey> zoom = [Key(0, 60), Key(1, 60), Key(3, 30), Key(4, 30)];

        Assert.Equal("0: 40", Told(Meeting));
        Assert.Equal("0: 60, 30: 30 over 60", Of(zoom));
        Assert.Equal("0: 70, 90: 40 cut", Of([Key(0, 70), Key(3, 70), Key(3, 40), Key(4, 40)]));
        Assert.Equal([3.0], CutsceneEvents.AngleCuts(Meeting with { Timeline = Line with { Camera = [Key(0, 70), Key(3, 70), Key(3, 40), Key(4, 40)] } }));
        Assert.Equal("0: 70", Of([Key(0, 70), Key(3, 70), new(3, View(9) with { Fov = 70 }), Key(4, 70)])); // (a cut of one angle is the script's alone)
        Assert.Equal("0: 70, 0: 60 over 45, 44.7: 30 cut, 45: 50 over 75", Of([Key(0, 70), Key(1.49, 60), Key(1.49, 30), Key(4, 50)]));
        // The first view comes over from the game's.
        Assert.Equal("0: 60 over 30, 30: 30 over 60", Of(zoom, blend: 1));
        // The box of a line stops it on the way, and it goes on when the player has. Beside another line it only has two parts.
        Assert.Equal("0: 60, 30: 45 over 30, 61: 30 over 29", Of(zoom, 0, new CutLine("", "a", 2, 1)));
        Assert.Equal("0: 60, 30: 37.5 over 45, 75: 30 over 15", Of(zoom, 0, new CutLine("", "a", 1.5, 1, Meanwhile: true)));
        // One that is not even is as many even ones as it takes to be near it.
        double Eased(double time) => 60 - 30 * (time / 4) * (time / 4) * (3 - 2 * (time / 4));
        var eased = CutsceneEvents.Angles(Meeting with { Timeline = Line with { Camera = [.. Enumerable.Range(0, 121).Select(i => Key(i / 30.0, Eased(i / 30.0)))], Lines = [], Cues = [] } });
        Assert.InRange(eased.Count, 5, 20);
        Assert.Equal((60, 30), (eased[0].Amount, eased[^1].Amount));
        for (int i = 1; i < eased.Count; i++)
        {
            Assert.Equal(i == 1 ? 0 : Math.Round(eased[i - 1].Time * 30) + eased[i - 1].Value, Math.Round(eased[i].Time * 30));
            Assert.Equal(Eased(eased[i].Time + eased[i].Value / 30.0), eased[i].Amount, 2);
        }
        // Shots have it too, though they have no timeline.
        CutView wide = View(0) with { Fov = 60 }, close = View(0) with { Fov = 30 };
        var shots = Meeting with { Timeline = null, Shots = [new(2, wide, wide, "even", 0, []), new(2, close, null, "even", 0, [new CutLine("", "a", 1, 1)])] };
        Assert.Equal("0: 60, 60: 30 cut", Told(shots));

        // In the event: the first angle before all else, a cut with its count for the script, and the zoom after the box.
        var scene = Meeting with { Timeline = Line with { Camera = [Key(0, 70), Key(1, 70), Key(2, 60), Key(2, 40), Key(4, 40)], Lines = [new CutLine("", "a", 1, 0.5)], Cues = [] } };
        Cutscenes.Save(_project, [scene]);
        var result = CutsceneEvents.Collect(DumpFolder.Open(_dump), _project, []);
        string key = CutsceneEvents.Key(_project, scene);
        var chart = Assert.Single(EventFlowReader.Read(result.Files.Single(file => file.Path == $"romfs/Event/EventFlow/{key}.bfevfl").Data).Flowcharts);
        Assert.Equal($"GameDataActor {key}_Go False, angle 70, wait 30, GameDataActor {key}_Cue 1, talk Npc_Hylia_MN_0XX_Default, GameDataActor {key}_Cue 2, "
            + $"wait 1, angle 60 over 29, wait 29, GameDataActor {key}_Cut 1, angle 40, wait 60, GameDataActor {key}_Cue 3", Walk(chart, chart.EntryPoints[0].Event));
        Assert.Equal("int", result.Flags[Murmur3.Hash32(key + "_Cut")]);
        Assert.Contains($"cue: \"{key}_Cue\", cuts: {{ flag: \"{key}_Cut\", at: [2] }} }}", File.ReadAllText(Path.Combine(ModScripts.Path(_project), Cutscenes.Generated)));
    }

    [Fact]
    public void WhatIsWrongIsSaidWithItsTime()
    {
        List<string> Wrong(CutTimeline timeline) => [.. Cutscenes.ProblemsOf(Meeting with { Timeline = timeline }, []).Select(item => item.Text)];
        Assert.Contains(Wrong(Line with { Camera = [] }), text => text.Contains("Key the camera"));
        Assert.Contains(Wrong(Line with { Seconds = 0 }), text => text.Contains("length"));
        foreach (var (cue, says) in new[]
        {
            (new CutCue("play", 1, "Nobody", "x"), "no performer is called Nobody"), (new CutCue("play", 1, "Saria"), "choose the animation"),
            (new CutCue("walk", 1, "Saria", Amount: 1), "say where"), (new CutCue("turn", 1, "Saria"), "at whom"), (new CutCue("flag", 1), "choose the flag"),
            (new CutCue("mood", 1, "Link"), "Link's face"), (new CutCue("shake", 1), "power"), (new CutCue("own-sound", 1, "", "a.mp3"), ".ogg"),
            (new CutCue("flag", 9, "", "x"), "after the cutscene's end"), (new CutCue("?", 1), "does not know"),
        })
            Assert.Contains(says, Assert.Single(Wrong(Line with { Cues = [cue] })));
        Assert.Contains(Cutscenes.NotesOf(Meeting with { Timeline = Line with { Performers = [new("A", Who), new("B", Who)], Cues = [] } }), note => note.Contains("A and B are both"));
        Assert.Equal(2, Cutscenes.ViewAt(Meeting, 1)!.At.X, 6);
        Assert.Equal(-5, Cutscenes.ViewAt(Meeting, 2)!.At.X, 6);
        Assert.Equal("Hello", Cutscenes.LineAt(Meeting, 1.5)!.Text);
    }

    [Fact]
    public void EveryKindOfCueHasItsStepOrItsScript()
    {
        foreach (var kind in CutsceneCues.All)
            foreach (string who in new[] { "Link", "Saria" })
            {
                var cue = new CutCue(kind.Id, 1, who, kind.Id == "put" ? "{link:position}" : "Saria", 1, 1, new CutPoint(1, 2, 3), Live: kind.Id == "put" ? "{link:position}" : "");
                Assert.Equal(kind.Script ? 0 : 1, CutsceneCues.StepsOf(cue, Line).Count);
                Assert.NotEmpty(CutsceneCues.Describe(cue));
            }
        var made = new CutPerformer("My ghost", Who, "", Made: true);
        var step = Assert.Single(CutsceneCues.StepsOf(new CutCue("hide", 0, "My ghost"), Line with { Performers = [made] }));
        Assert.Equal((Who, "My_ghost", true), (step.Actor, step.Instance, step.Made));
        Assert.Contains(CutsceneCues.ActorOf(Who, "My_ghost", true, []).Parameters, item => item is { Name: "EventMemberCreateMethod", Value: 1 });
    }

    static object? Value(CutsceneCues.Step step, string name) => step.Parameters.Single(item => item.Name == name).Value;

    [Fact]
    public void SomeoneIsPutBesideAnotherWhereverThatOneIs()
    {
        CutsceneCues.Step Put(CutPoint at, string faces, double turned = 0, string who = "Saria", string by = "{link:position}") =>
            Assert.Single(CutsceneCues.StepsOf(new CutCue("put", 1, who, by, At: at, Turn: turned, Live: faces), Line));
        // Two metres ahead of Link and facing him is half a turn from the way he faces.
        var step = Put(new(0, 0, 2), "{link:position}");
        Assert.Equal((Who, "Saria_1", "EventWarpToTargetActor", "Player_Event", 1), (step.Actor, step.Instance, step.Action, Value(step, "ActorName"), Value(step, "OffsetBase")));
        Assert.Equal([0f, 0f, 2f], (float[])Value(step, "PositionOffset")!);
        Assert.Equal(180, Math.Abs((float)Value(step, "YAngle")!));
        Assert.Equal(-90f, Value(Put(new(1, 0, 0), "{link:position}"), "YAngle"));
        Assert.Equal(30f, Value(Put(new(1, 0, 0), "{link:direction}", 30), "YAngle"));
        step = Put(new(0, 0, 1), "{Saria:direction}", who: "Link", by: "{Saria:position}");
        Assert.Equal(("Player_Event", "EventPlayerWarpToTargetActor", Who, "Saria_1"), (step.Actor, step.Action, Value(step, "ActorName"), Value(step, "InstanceName")));
        // What he faces is a place far ahead of him, which an actor of its own keeps.
        var turns = CutsceneCues.StepsOf(new CutCue("turn", 1, "Saria", "{link:direction}"), Line);
        Assert.Equal([("Dm_Locator", "EventWarpToTargetActor"), (Who, "EventNPCTurnToTarget")], turns.Select(item => (item.Actor, item.Action)));
        Assert.Equal((3, "Dm_Locator", turns[0].Instance), (Value(turns[1], "Target"), Value(turns[1], "ActorName"), Value(turns[1], "InstanceName")));
        // Link himself need not be a performer.
        var alone = Line with { Performers = [Line.Performers[1]] };
        Assert.Equal(2, Value(Assert.Single(CutsceneCues.StepsOf(new CutCue("look", 1, "Saria", "{link:position}"), alone)), "Target"));
        foreach (var (cue, says) in new[]
        {
            (new CutCue("put", 1, "Saria", "Link", At: new(0, 0, 1), Live: "{link:position}"), "say beside whom: {link:position}, {Saria:position}"),
            (new CutCue("put", 1, "Saria", "{link:direction}", At: new(0, 0, 1), Live: "{link:position}"), "say beside whom"),
            (new CutCue("put", 1, "Saria", "{link:position}", At: new(0, 0, 1), Live: "{saria:direction}"), "is Link's too"),
            (new CutCue("put", 1, "Saria", "{link:position}", At: new(0, 1, 0), Live: "{link:position}"), "it stands where"),
            (new CutCue("turn", 1, "Saria", "{zelda:position}"), "{zelda:position} is not known here"), (new CutCue("turn", 1, "Saria", "{saria:position}"), "the same performer"),
            (new CutCue("number", 1, "", "Count", Live: "{link:sword}"), "{link:sword} is not known here: use {link:rupees}"), (new CutCue("add", 1, "", "Count", Live: "{link:rupees}"), "you write only"),
        })
            Assert.Contains(says, Assert.Single(Cutscenes.ProblemsOf(Meeting with { Timeline = Line with { Cues = [cue] } }, []).Select(item => item.Text)));
        Assert.Contains("{link:position} is not known here: a line can show {link:rupees}",
            Assert.Single(Cutscenes.ProblemsOf(Meeting with { Timeline = Line with { Lines = [new("", "At {link:position}", 1, 1)] } }, [])).Text);
    }

    [Fact]
    public void AroundLinkThePlacesAreFromHim()
    {
        // In the scene he faces +x: what is at +x of him is ahead, and the camera and all that is put anywhere go with him.
        var around = Line with
        {
            Around = new CutAround(new CutPoint(10, 1, 5), 90), Lines = [],
            Cues = [new("place", 0, "Saria", At: new(12, 1, 5), Turn: 270), new("look", 1, "Link", At: new(10, 2, 8))],
        };
        var place = Assert.Single(CutsceneCues.StepsOf(around.Cues[0], around));
        Assert.Equal(("Dm_Locator", "ForgeStart"), (Value(place, "ActorName"), Value(place, "InstanceName")));
        Assert.Equal([0f, 0f, 2f], (float[])Value(place, "PositionOffset")!);
        Assert.Equal(180f, Value(place, "YAngle"));
        var scene = Meeting with { Timeline = around };
        Cutscenes.Save(_project, [scene]);
        var result = CutsceneEvents.Collect(DumpFolder.Open(_dump), _project, []);
        string key = CutsceneEvents.Key(_project, scene);
        var chart = Assert.Single(EventFlowReader.Read(result.Files.Single(file => file.Path == $"romfs/Event/EventFlow/{key}.bfevfl").Data).Flowcharts);
        // First of all, but for the camera's angle, his place is kept; a point he looks at is kept by one more.
        var steps = chart.Events.OfType<ActionEvent>().ToList();
        Assert.Equal(["EventWarpToTargetActor", "EventWarpToTargetActor", "EventWait", "EventWarpToTargetActor", "EventTriggerPlayerLookAtObject"], steps.Skip(2).Take(5).Select(step => step.Action));
        Assert.Equal("ForgeStart", chart.Actors[steps[2].Actor].SubName);
        Assert.Equal("Player_Event", steps[2].Parameters.Single(item => item.Name == "ActorName").Value);
        Assert.Equal([-3f, 1f, 0f], (float[])steps[5].Parameters.Single(item => item.Name == "PositionOffset").Value!);
        // An actor that steps only name is one of the event's too.
        Assert.Contains(chart.Actors, actor => actor.Name == "Player_Event");
        Assert.Contains("nobody can walk", Assert.Single(Cutscenes.ProblemsOf(scene with { Timeline = around with { Cues = [new("walk", 0, "Saria", Amount: 1, At: new(1, 1, 1))] } }, [])).Text);
        Assert.Contains("add Link", Assert.Single(Cutscenes.ProblemsOf(scene with { Timeline = around with { Around = new(null, 0) } }, [])).Text);
    }

    [Fact]
    public void NumbersOfTheGamesReachLinesAndFlags()
    {
        ProjectFlags.Put(_project, new ProjectFlag("Count", Number: true));
        var scene = Meeting with { Timeline = Line with { Lines = [new("Saria", "You have {link:rupees}, {friend}!".Replace("{friend}", "friend"), 1, 1)], Cues = [new("number", 3, "", "Count", Live: "{link:magic}")] } };
        Cutscenes.Save(_project, [scene]);
        string key = CutsceneEvents.Key(_project, scene);
        Assert.Equal([("link:magic", key + "_magic"), ("link:rupees", key + "_rupees")], CutsceneEvents.Live(_project, scene));
        var warnings = new List<string>();
        var result = CutsceneEvents.Collect(DumpFolder.Open(_dump), _project, warnings);
        Assert.Single(warnings);
        Assert.Equal([key + "_Go", key + "_Cue", key + "_magic", key + "_rupees"], JsonDocument.Parse(result.Files.Single(file => file.Path.EndsWith("flags.json")).Data).RootElement
            .GetProperty("flags").EnumerateArray().Select(flag => flag.GetProperty("name").GetString()));
        string lines = System.Text.Encoding.UTF8.GetString(result.Files.Single(file => file.Path.EndsWith("lines.json")).Data);
        // (24 letters, the name, no index, 0)
        Assert.Contains("You have {tag:2.1:1800" + Convert.ToHexString(System.Text.Encoding.ASCII.GetBytes(key + "_rupees")).ToLowerInvariant() + "ffff00}, friend!", lines);
        var chart = Assert.Single(EventFlowReader.Read(result.Files.Single(file => file.Path == $"romfs/Event/EventFlow/{key}.bfevfl").Data).Flowcharts);
        var copy = chart.Events.OfType<ActionEvent>().Single(step => step.Action == "EventTriggerCopyGameDataInt");
        Assert.Equal((key + "_magic", "Count"), (copy.Parameters.Single(item => item.Name == "SrcGameDataName").Value, copy.Parameters.Single(item => item.Name == "DstGameDataName").Value));
    }

    [LongshotFact]
    public void LiveValuesAreReadAsItBeginsInLongshotsFakeGame()
    {
        string program = LongshotFactAttribute.Program();
        // Link is at the origin of the scene and faces +z; the camera is 4 m ahead of him.
        var around = Meeting with
        {
            Name = "Around", Map = "", Timeline = Line with
            {
                Camera = [new(0, new CutView(new(0, 2, 4), new(0, 1, 0)))], Lines = [new("", "Rupees: {link:rupees}", 0, 4)],
                Cues = [new("number", 0.5, "", "Count", Live: "{link:hearts}")], Around = new CutAround(new(0, 0, 0), 0),
            },
        };
        var evented = around with { Name = "Evented", Map = "test-field" };
        Cutscenes.Save(_project, [around, evented]);
        File.WriteAllText(Path.Combine(ModScripts.Path(_project), "mine.ts"), """
            import { cutscenes } from "./cutscenes.generated.ts";
            import { flagChanged } from "longshot/game";
            import log from "longshot/log";
            flagChanged.on(async (e) => { if (e.value) log.info(`answer ${await cutscenes.play(["", "around", "evented"][e.value]!)}`); }, { flag: "Go" });

            """);
        File.AppendAllText(Path.Combine(ModScripts.Path(_project), "main.ts"), "import \"./mine.ts\";\n");
        ModScripts.AddNeeded(_project);
        var check = ScriptCheck.Run(program, _project, "local/test");
        Assert.True(check.Ran && check.Problems.Count == 0, string.Join('\n', check.Problems.Select(item => $"{item.File}:{item.Line} {item.Text}")));
        string key = CutsceneEvents.Key(_project, evented);
        FakeGame.Run(program, _project, $$"""
            const KEY = "{{key}}";
            const start = async (game, which) => {
              game.enterMap("test-field").setPlayer({ position: { x: 100, y: 5, z: 50 }, life: 14, maxLife: 20, rupees: 73 });
              game.setActor("Player", { type: "Player", position: { x: 100, y: 5, z: 50 }, rotation: { yaw: 90, pitch: 0, roll: 0 } });
              game.camera.set({ position: { x: 9, y: 9, z: 9 }, target: { x: 0, y: 0, z: 0 }, fov: 50 });
              for (const flag of ["Go", "Count", "_Go", "_Cue", "_rupees", "_hearts"]) game.setFlag(flag.startsWith("_") ? KEY + flag : flag, 0);
              await game.frames(5);
              game.setFlag("Go", which); await game.frames(5);
            };
            const at = (game) => ["x", "y", "z"].map((k) => Math.round(game.camera.view.position[k] * 100) / 100);
            export default {
              "around Link, with his numbers": async (game, assert) => {
                await start(game, 1);
                assert.deepEqual(at(game), [104, 7, 50]); // (he faces +x here)
                assert.ok(game.ui.nodes().some((n) => n.text === "Rupees: 73"));
                await game.frames(60);
                assert.equal(game.flag("Count"), 3); // (three and a half hearts)
                assert.deepEqual(game.faults, []);
              },
              "its event finds them in flags": async (game, assert) => {
                await start(game, 2);
                assert.deepEqual([game.flag(KEY + "_Go"), game.flag(KEY + "_rupees"), game.flag(KEY + "_hearts")], [1, 73, 3]);
                assert.deepEqual(game.faults, []);
              },
            };
            """);
    }

    [Fact]
    public void TheSoundsToChooseFromAreThoseTheGamesEventsPlay()
    {
        ActionEvent Step(int actor, string action, string name, string value) => new("Step", -1, actor, action, [new(name, value)]);
        foreach (string scene in new[] { "Dm_A_0010", "Dm_B_0020", "Dm_C_0030" })
            Game($"Event/EventFlow/{scene}.bfevfl", SyntheticEventFlow.Write(new EventFile(scene,
            [
                new Flowchart(scene, [new FlowActor("SoundSystemActor", "", "", ["EventSoundStartSound", "EventTriggerStartBgmSimple"], [], []), new FlowActor(Who, "", "", ["EventTriggerEmitXLink"], [], [])],
                    [
                        Step(0, "EventSoundStartSound", "SLinkKey", "Thunder"), Step(0, "EventTriggerStartBgmSimple", "BGMName", $"BGM_{scene}"),
                        Step(0, "EventSoundStartSound", "SLinkKey", ""), Step(1, "EventTriggerEmitXLink", "SLinkKey", "Hers"),
                    ], [new("Start", 0, [])]),
            ], [])));
        var sounds = EventSounds.Read(DumpFolder.Open(_dump));
        Assert.Equal(["BGM_Dm_A_0010", "BGM_Dm_B_0020", "BGM_Dm_C_0030", "Thunder"], sounds.Select(sound => sound.Name));
        Assert.Equal([true, true, true, false], sounds.Select(sound => sound.Music));
        Assert.Equal("Dm_A_0010, Dm_B_0020 and 1 more", sounds[3].Where);
    }

    /// <summary>A file of sound links as the game's is laid out, as far as Forge reads it.</summary>
    /// <param name="users">A sound is said as its name, and its file is SE_ and that, or as <c>name=file</c>.</param>
    internal static byte[] SoundLinks(params (string User, string[] Sounds)[] users)
    {
        var sorted = users.OrderBy(user => SoundBanks.Crc32(Encoding.UTF8.GetBytes(user.User))).ToList();
        var text = new List<byte> { 0 };
        var body = new List<uint>();
        var starts = new List<int>();
        var assets = new List<uint>();
        foreach (var (_, sounds) in sorted)
        {
            starts.Add(body.Count * 4);
            body.AddRange([0, 0, (uint)sounds.Length]);
            foreach (string[] parts in sounds.Select(sound => sound.Split('=')))
            {
                string sound = parts[0];
                // (its asset has two values: a number, and its file's name)
                body.AddRange([(uint)text.Count, 0, 0, 1, uint.MaxValue, 7, SoundBanks.Crc32(Encoding.UTF8.GetBytes(sound)), 0, (uint)(assets.Count * 4)]);
                text.AddRange([.. Encoding.UTF8.GetBytes(sound), 0]);
                assets.AddRange([0b101, 0, 0x01000002, 0x01000000 | (uint)text.Count]);
                text.AddRange([.. Encoding.UTF8.GetBytes(parts.Length > 1 ? parts[1] : "SE_" + sound), 0]);
            }
        }
        int about = 0x60 + 12 * sorted.Count, first = about + 4 + 4 * assets.Count;
        var data = new byte[first + 4 * body.Count + text.Count];
        "XLNK"u8.CopyTo(data);
        void Put(int at, uint value) => System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(at), value);
        Put(0x48, (uint)sorted.Count);
        Put(0x58, (uint)(first + 4 * body.Count));
        Put(about, 4);
        for (int i = 0; i < assets.Count; i++) Put(about + 4 + 4 * i, assets[i]);
        for (int i = 0; i < sorted.Count; i++)
        {
            Put(0x60 + 4 * i, SoundBanks.Crc32(Encoding.UTF8.GetBytes(sorted[i].User)));
            Put(0x60 + 4 * sorted.Count + 8 * i, (uint)(first + starts[i]));
        }
        for (int i = 0; i < body.Count; i++) Put(first + 4 * i, body[i]);
        text.CopyTo(data, first + 4 * body.Count);
        return data;
    }

    /// <summary>A sound file of silence but for its first frame.</summary>
    internal static byte[] Wave(double seconds, bool loops = false)
    {
        int samples = (int)(seconds * 1000);
        var data = new byte[0x60 + 8 * ((samples + 13) / 14)];
        "BWAV"u8.CopyTo(data);
        void Put(int at, uint value) => System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(at), value);
        data[0x0E] = 1;
        data[0x10] = 1;
        Put(0x14, 1000);
        Put(0x18, (uint)samples);
        Put(0x20, 2048); // (the first factor of the first pair is 1: a sample goes on from the one before)
        Put(0x40, 0x60);
        Put(0x4C, loops ? 10 : uint.MaxValue);
        data[0x60] = 3; // (shifted by 3: 8 for each step)
        data[0x61] = 0x1F;
        return data;
    }

    internal static Dictionary<string, object?> Row(string id, bool sounds, string user = "") => new()
    {
        ["__RowId"] = id, ["EventXLinkSetting"] = new Dictionary<string, object?> { ["IsCreateSLink"] = sounds, ["SLinkUserName"] = user },
        ["EventSoundSetting"] = "Work/Event/GameEventSoundSetting/IgonreStartProc.game__event__GameEventSoundSetting.gyml",
    };

    [Fact]
    public void ItBorrowsTheEventsSoundsAndNamesItsMusicAndPutsLinkIntoTheEvent()
    {
        Game("SLink2/slink2.Product.110.bslnk", SoundLinks(("Event_Dm_A", ["Sword_Get", "Env"]), ("Event_Dm_B", ["Env", "Thunder", "Rain"]), ("Player", ["Step"])));
        Game("RSDB/EventSetting.Product.110.rstbl.byml", BymlWriter.Dump(new List<object?>
        {
            Row("Dm_A", true), Row("Dm_A_Silent", false), Row("Dm_C", true, "Dm_B"), Row(CutsceneEvents.Event, false),
        }));
        Game("RSDB/GameAnalyzedEventInfo.Product.110.rstbl.byml", BymlWriter.Dump(new List<object?>
        {
            new Dictionary<string, object?> { ["__RowId"] = CutsceneEvents.Event, ["SubFlowList"] = new List<object?> { "InitTalk" } },
        }));
        Game($"Event/EventFlow/{CutsceneEvents.BeginFlow}.bfevfl", SyntheticEventFlow.Write(new EventFile(CutsceneEvents.BeginFlow,
            [new Flowchart(CutsceneEvents.BeginFlow, [], [new JoinEvent("End", -1)], [new(CutsceneEvents.BeginEntry, 0, [])])], [])));
        Game("Sound/Resource/Stream/SE_Rain.bwav", Wave(100, loops: true));
        Game("Sound/Resource/Stream/SE_Thunder.bwav", Wave(3));
        var banks = EventSounds.Banks(DumpFolder.Open(_dump))!;
        Assert.Equal(["Dm_A", "Dm_B"], banks.Keys.Order());
        Assert.Equal(["Env", "Rain", "Thunder"], banks["Dm_B"].Keys.Order());
        Assert.Equal(("SE_Rain", ""), (banks["Dm_B"]["Rain"], banks["Dm_B"]["Env"]));

        var scene = Meeting with { Timeline = Line with { Cues =
        [
            new CutCue("sound", 0.5, "", "Sword_Get"), new CutCue("sound", 1, "", "Rain"), new CutCue("sound", 2, "", "Thunder"),
            new CutCue("music", 2, "", "BGM_A"), new CutCue("sound", 3.8, "", "Step"),
        ] } };
        Cutscenes.Save(_project, [scene]);
        var warnings = new List<string>();
        var result = CutsceneEvents.Collect(DumpFolder.Open(_dump), _project, warnings);
        Assert.Contains(warnings, text => text.Contains("the sound Sword_Get is not played") && text.Contains("than Rain, Thunder"));
        Assert.Contains(warnings, text => text.Contains("the sound Step is not played") && text.Contains("none of the game's events"));
        Assert.Contains("The sound Step starts as the cutscene ends", string.Join(' ', Cutscenes.NotesOf(scene)));
        JsonElement Set(int table) => JsonDocument.Parse(result.Files.Single(file => file.Path.EndsWith($"events{table}.json")).Data).RootElement.GetProperty("rows")[0].GetProperty("set");
        Assert.True(Set(0).GetProperty("EventXLinkSetting/IsCreateSLink").GetBoolean());
        Assert.Equal("Dm_B", Set(0).GetProperty("EventXLinkSetting/SLinkUserName").GetString());
        Assert.Equal((CutsceneEvents.BeginFlow, "BGM_A"), (Set(1).GetProperty("SubFlowList/-").GetString(), Set(1).GetProperty("BgmNameList")[0].GetString()));
        foreach (var (path, data) in result.Files.Where(file => file.Path.EndsWith(".json")))
        {
            var found = PatchCheck.Check(DumpFolder.Open(_dump), data);
            Assert.True(found.Refused.Count + found.Warnings.Count == 0, $"{path}: {string.Join(" ", found.Refused.Concat(found.Warnings))}");
        }

        // It is open until the thunder of 3 s that starts at 2 s is over, not only for the scene's 4 s. Rain ends with it.
        Assert.EndsWith("IgnoreDuckingOnFlowchart.game__event__GameEventSoundSetting.gyml", Set(0).GetProperty("EventSoundSetting").GetString());
        Assert.Equal(5 * 30, EventFlowReader.Read(result.Files.Single(file => file.Path.EndsWith(".bfevfl")).Data).Flowcharts[0].Events.OfType<ActionEvent>()
            .Where(step => step.Action == "EventWait").Sum(step => (int)step.Parameters.Single(item => item.Name == "Frames").Value!));
        var wave = EventSounds.Wave(DumpFolder.Open(_dump), "SE_Thunder")!;
        Assert.Equal((3.0, false, true), (wave.Seconds, wave.Loops, wave.CanBeHeard));
        var (samples, stereo) = wave.Decode();
        Assert.Equal((6000, false), (samples.Length, stereo));
        Assert.Equal([8, 0, 0], [BitConverter.ToInt16(samples, 0), BitConverter.ToInt16(samples, 2), BitConverter.ToInt16(samples, 100)]);

        // Link comes in right after the request is taken back and the camera has its angle, before anything is asked of him.
        var chart = Assert.Single(EventFlowReader.Read(result.Files.Single(file => file.Path.EndsWith(".bfevfl")).Data).Flowcharts);
        var angle = Assert.IsType<ActionEvent>(chart.Events[Assert.IsType<ActionEvent>(chart.Events[0]).Next]);
        Assert.Equal("EventMoveToTargetPosCamera", angle.Action);
        var call = Assert.IsType<SubFlowEvent>(chart.Events[angle.Next]);
        Assert.Equal((CutsceneEvents.BeginFlow, CutsceneEvents.BeginEntry), (call.Flowchart, call.Entry));
        Assert.True(call.Next > 0);
        Assert.Contains(chart.Actors, actor => actor.Name == CutsceneCues.LinkActor);
    }

    [Fact]
    public void AShotThatTurnsWithSomeoneTheCutsceneTurnsIsTold()
    {
        // The shot up to 3 s turns with the child, who is turned to Link then: the next play begins with them turned.
        CutView view = new(new(0, 2, 4), new(0, 1, 0), 40);
        CutFrame With(double turns) => new("With", "", [[0, 0, 0, 0, 0, 0, 0, 1, 1, turns, 0]], new CutTarget("Child"));
        CutTimeline Of(double turns, CutCue[] cues, bool made = false, double from = 0, string who = "Npc_Child") => Line with
        {
            Lines = [], Cues = [.. cues], Performers = [new("Child", who, Made: made)], People = [new("Child", new(0, 0, 0), 0)],
            Camera = [new(0, view, from > 0 ? "" : "Arm"), new(from, view, "Arm"), new(4, view, "Arm")],
            Frames = [With(turns), new("Arm", "With", [[0, 0, 1, 2, 0, 0, 0, 1, 0, 0, 0]])],
        };
        CutCue turned = new("turn", 3, "Child", "{link:position}");

        string note = Assert.Single(CutFrame.Swung(Of(1, [turned])));
        Assert.Contains("The shot at 0 s turns with Child, and the cutscene turns them at 3 s.", note);
        Assert.Contains("Turn Weight of 0 (it is under With now)", note);
        Assert.Single(CutFrame.Swung(Of(0.5, [new("walk", 2, "Child", At: new(1, 0, 0)), turned])));

        Assert.Empty(CutFrame.Swung(Of(0, [turned]))); // it only goes with them
        Assert.Empty(CutFrame.Swung(Of(1, [])));
        Assert.Empty(CutFrame.Swung(Of(1, [new("look", 3, "Child", "Link")]))); // (their head only)
        Assert.Empty(CutFrame.Swung(Of(1, [turned], from: 3))); // they are turned by then, each time
        Assert.Empty(CutFrame.Swung(Of(1, [new("place", 0, "Child", At: new(0, 0, 0)), turned]))); // they start alike each time
        Assert.Empty(CutFrame.Swung(Of(1, [turned], made: true)));
        Assert.Empty(CutFrame.Swung(Of(1, [turned], who: CutsceneCues.Link)));
    }

    [LongshotFact]
    public void WhatFollowsOrLooksAtSomeoneGoesByWhereTheyAreInTheGame()
    {
        string program = LongshotFactAttribute.Program();
        // The scene has Saria at its origin, facing +z. In the game she is elsewhere, and there are two of her kind.
        CutView ahead = new(new(0, 2, 4), new(0, 1, 0), 40), still = new(new(0, 0, 0), new(0, 0, -5), 40);
        var live = Line with
        {
            Lines = [], Cues = [], Performers = [new("Saria", Who, "Saria_1")], People = [new("Saria", new(0, 0, 0), 0, new(50, 0, 0))],
            Camera = [new(0, ahead, "With"), new(2, ahead, "With"), new(2, still, "Eye"), new(4, still, "Eye")],
            Frames =
            [
                new("With", "", [[0, 0, 0, 0, 0, 0, 0, 1, 1, 1, 0]], new CutTarget("Saria")),
                new("Eye", "", [[0, 60, 5, 10, 0, 0, 0, 1, 0, 0, 1]], Look: new CutTarget("Saria", "Head", 1.5)),
            ],
        };
        var follows = Meeting with { Name = "Follows", Map = "", Timeline = live };
        // One in another's space, half way over, and one that looks at a node of the scene that goes with her.
        var nested = Meeting with
        {
            Name = "Nested", Map = "", Timeline = live with
            {
                Camera = [new(0, still, "Arm"), new(4, still, "Arm")],
                Frames =
                [
                    live.Frames![0],
                    new("Arm", "With", [[0, 0, 1, 6, 0, 0, 0, 1, 0.5, 0, 1]], new CutTarget(In: "With", Keys: [[0, 0, 3, 6, 0]]), new CutTarget(In: "With", Keys: [[0, 0, 2, 0, 0]])),
                ],
            },
        };
        // One that goes with her, but is turned a quarter by itself and not as she is.
        var steady = Meeting with
        {
            Name = "Steady", Map = "", Timeline = live with
            {
                Camera = [new(0, ahead, "With"), new(4, ahead, "With")],
                Frames = [new("With", "", [[0, 0, 0, 0, 0, Math.Sqrt(0.5), 0, Math.Sqrt(0.5), 1, 0, 0]], new CutTarget("Saria"))],
            },
        };
        Assert.Empty(Cutscenes.ProblemsOf(follows, [follows]));
        Cutscenes.Save(_project, [follows, nested, steady]);
        Assert.Equal(System.Text.Json.JsonSerializer.Serialize(live), System.Text.Json.JsonSerializer.Serialize(Cutscenes.Read(_project).Scenes[0].Timeline));
        File.WriteAllText(Path.Combine(ModScripts.Path(_project), "mine.ts"), """
            import { cutscenes } from "./cutscenes.generated.ts";
            import { flagChanged } from "longshot/game";
            import log from "longshot/log";
            import actors from "longshot/actors";
            flagChanged.on(async (e) => { if (e.value) log.info(`answer ${await cutscenes.play(["", "follows", "nested", "steady"][e.value]!)}`); }, { flag: "Go" });
            // Her head is 2 m up, and a metre ahead of a spine that is turned to her left.
            flagChanged.on(() => {
              for (const one of actors.list({ file: "Npc_Test" })) {
                actors.poseBone(one.actor, { bone: "Spine_2", translation: { x: 0, y: 2, z: 0 }, rotation: { yaw: 90, pitch: 0, roll: 0 } });
                actors.poseBone(one.actor, { bone: "Head", translation: { x: 0, y: 0, z: 1 } });
              }
            }, { flag: "Nod" });

            """);
        File.AppendAllText(Path.Combine(ModScripts.Path(_project), "main.ts"), "import \"./mine.ts\";\n");
        ModScripts.AddNeeded(_project);
        Assert.Contains("actors.read", ModScripts.Permissions(_project));
        ModScripts.SetPermissions(_project, [.. ModScripts.Permissions(_project), "actors.pose"]);
        var check = ScriptCheck.Run(program, _project, "local/test");
        Assert.True(check.Ran && check.Problems.Count == 0, string.Join('\n', check.Problems.Select(item => $"{item.File}:{item.Line} {item.Text}")));
        FakeGame.Run(program, _project, """
            const here = (x, z, yaw) => ({ file: "Npc_Test", type: "NpcCommon", position: { x, y: 1, z }, rotation: { yaw, pitch: 0, roll: 0 } });
            const start = async (game, which, there = true) => {
              game.enterMap("test-field").setPlayer({ position: { x: 0, y: 0, z: 0 }, life: 12, maxLife: 12 });
              if (there) game.setActor("far", here(300, 0, 0)).setActor("saria", here(60, 0, 90));
              game.camera.set({ position: { x: 9, y: 9, z: 9 }, target: { x: 0, y: 0, z: 0 }, fov: 50 });
              for (const flag of ["Go", "Nod"]) game.setFlag(flag, 0);
              await game.frames(5);
              game.setFlag("Go", which); await game.frames(5);
            };
            const of = (p) => ["x", "y", "z"].map((k) => Math.round(p[k] * 100) / 100 + 0);
            const at = (game) => of(game.camera.view.position);
            // Which way the camera looks, and which way that point is from it.
            const toward = (game, x, y, z) => {
              const { position: p, target: t } = game.camera.view, a = [t.x - p.x, t.y - p.y, t.z - p.z], b = [x - p.x, y - p.y, z - p.z];
              return a.reduce((sum, one, i) => sum + one * b[i], 0) / Math.hypot(...a) / Math.hypot(...b);
            };
            export default {
              "in front of her, wherever she is": async (game, assert) => {
                await start(game, 1);
                assert.deepEqual([at(game), of(game.camera.view.target)], [[64, 3, 0], [60, 2, 0]]); // (she faces +x here)
                game.setActor("saria", here(70, 8, 180)); await game.frames(3);
                assert.deepEqual(at(game), [70, 3, 4]);
                game.setActor("far", here(51, 0, 0)); await game.frames(3);
                assert.deepEqual(at(game), [70, 3, 4]); // (it stays with the one it began with)
                assert.deepEqual(game.faults, []);
              },
              "a look goes to her head as it is": async (game, assert) => {
                await start(game, 1); await game.frames(130);
                assert.deepEqual(at(game), [60, 5, 10]);
                assert.ok(toward(game, 60, 1, 0) > 0.9999); // (the fake game's bones are all at her feet)
                game.setFlag("Nod", 1); await game.frames(60);
                assert.ok(toward(game, 60, 3, -1) > 0.9999, `it looks at ${of(game.camera.view.target)}`);
                assert.deepEqual(game.faults, []);
              },
              "without her it is as the scene has it": async (game, assert) => {
                await start(game, 1, false);
                assert.deepEqual(at(game), [0, 2, 4]);
                await game.frames(130);
                assert.ok(toward(game, 0, 1.5, 0) > 0.9999);
                game.setActor("saria", here(60, 0, 90)); await game.frames(5);
                assert.deepEqual(game.faults, []);
              },
              "played again after she was turned": async (game, assert) => {
                for (const [which, first, again] of [[1, [64, 3, 0], [60, 3, 4]], [3, [64, 3, 0], [64, 3, 0]]]) {
                  await start(game, which);
                  assert.deepEqual(at(game), first);
                  await game.frames(300);
                  game.setActor("saria", here(60, 0, 0)).setFlag("Go", 0); await game.frames(5);
                  game.setFlag("Go", which); await game.frames(5);
                  assert.deepEqual(at(game), again); // (one that turns with her is swung round, one that does not is not)
                  await game.frames(300);
                }
                assert.deepEqual(game.faults, []);
              },
              "one within another": async (game, assert) => {
                await start(game, 2);
                assert.deepEqual(at(game), [66, 3, 0]);
                assert.ok(toward(game, 60, 3, 0) > 0.9999);
                assert.deepEqual(game.faults, []);
              },
            };
            """);
    }

    [LongshotFact]
    public void ItPlaysInLongshotsFakeGame()
    {
        string program = LongshotFactAttribute.Program();
        var inField = Meeting with { Map = "test-field" };
        var alone = inField with { Name = "Alone", Map = "" };
        var sound = alone with { Name = "Sound", Timeline = Line with { Cues = [new CutCue("own-sound", 0, "", "sounds/a.ogg")] } };
        Cutscenes.Save(_project, [inField, alone]);
        Assert.DoesNotContain("longshot/audio", File.ReadAllText(Path.Combine(ModScripts.Path(_project), Cutscenes.Generated)));
        // The view jumps to another angle at 2 s, which is the event's to do.
        var cut = inField with
        {
            Name = "Cut", Timeline = Line with { Lines = [], Camera = [new(0, View(0)), new(2, View(4)), new(2, View(-5) with { Fov = 20 }), new(4, View(-5) with { Fov = 20 })] },
        };
        Cutscenes.Save(_project, [inField, alone, sound, cut]);
        File.WriteAllText(Path.Combine(ModScripts.Path(_project), "mine.ts"), """
            import { cutscenes } from "./cutscenes.generated.ts";
            import { flagChanged } from "longshot/game";
            import log from "longshot/log";
            cutscenes.reached.on((e) => log.info(`reached ${e.moment} of ${e.cutscene}`));
            flagChanged.on(async (e) => {
              if (e.value) log.info(`answer ${await cutscenes.play(["", "meeting", "alone", "sound", "cut"][e.value]!)}`);
            }, { flag: "Go" });

            """);
        File.AppendAllText(Path.Combine(ModScripts.Path(_project), "main.ts"), "import \"./mine.ts\";\n");
        ModScripts.AddNeeded(_project);
        Assert.Contains("audio", ModScripts.Permissions(_project));
        var check = ScriptCheck.Run(program, _project, "local/test");
        Assert.True(check.Ran && check.Problems.Count == 0, string.Join('\n', check.Problems.Select(item => $"{item.File}:{item.Line} {item.Text}")));
        FakeGame.Run(program, _project, $$"""
            const GO = "{{CutsceneEvents.GoFlag(_project, inField)}}", CUE = "{{CutsceneEvents.CueFlag(_project, inField)}}";
            const CUT = "{{CutsceneEvents.Key(_project, cut)}}";
            const start = async (game, which, known = [GO, CUE]) => {
              game.enterMap("test-field").setPlayer({ position: { x: 0, y: 0, z: 0 }, life: 12, maxLife: 12 });
              game.camera.set({ position: { x: 9, y: 9, z: 9 }, target: { x: 0, y: 0, z: 0 }, fov: 50 });
              for (const flag of ["Go", "Met_Saria", ...known]) game.setFlag(flag, 0);
              game.setFlag("Count", 5);
              await game.frames(5);
              game.setFlag("Go", which); await game.frames(3);
            };
            const cue = async (game, n, frames) => { game.setFlag(CUE, n); await game.frames(frames); };
            const said = (game) => game.logs.map((l) => l.text).filter((t) => /^(answer|reached)/.test(t));
            const x = (game) => Math.round(game.camera.view.position.x * 10) / 10;
            export default {
              "with its event": async (game, assert) => {
                await start(game, 1);
                game.setState({ mode: "movie" }); game.setFlag(GO, 0); await game.frames(3);
                await cue(game, 1, 300);
                assert.equal(x(game), 2); // (half way through the glide, five seconds on)
                assert.deepEqual(said(game), []);
                await cue(game, 2, 30);
                assert.ok(x(game) > 2.8 && x(game) < 3.2, `half a second later it is at ${x(game)}`);
                await game.frames(90);
                assert.equal(x(game), -5);
                assert.deepEqual(said(game), ["reached half way of Meeting"]);
                await cue(game, 3, 3);
                assert.deepEqual(said(game).at(-1), "answer finished");
                assert.deepEqual([game.flag("Met_Saria"), game.flag("Count")], [0, 5]); // (those are the event's to set)
                assert.deepEqual(game.faults, []);
              },
              "a cut to another angle is as its event does it": async (game, assert) => {
                for (const [frames, stands] of [[60, 1.9], [200, 4]]) { // (the event is ahead, and behind)
                  await start(game, 4, [CUT + "_Go", CUT + "_Cue", CUT + "_Cut"]);
                  game.setState({ mode: "movie" }); game.setFlag(CUT + "_Go", 0); await game.frames(frames);
                  assert.ok(Math.abs(x(game) - stands) < 0.25, `after ${frames} frames it is at ${x(game)}`);
                  game.setFlag(CUT + "_Cut", 1); await game.frames(3);
                  assert.equal(x(game), -5);
                  game.setFlag(CUT + "_Cue", 1); await game.frames(3);
                  assert.deepEqual(said(game).at(-1), "answer finished");
                  game.setState({ mode: "play" }); await game.frames(5);
                }
                assert.deepEqual(game.faults, []);
              },
              "without one the script sets its flags": async (game, assert) => {
                await start(game, 2); await game.frames(100);
                assert.deepEqual([game.flag("Met_Saria"), game.flag("Count")], [1, 5]);
                await game.frames(180);
                assert.deepEqual([game.flag("Met_Saria"), game.flag("Count")], [1, 7]);
                assert.deepEqual(said(game), ["reached half way of Alone", "answer finished"]);
              },
              "a skipped one sets the rest": async (game, assert) => {
                await start(game, 2); await game.frames(5);
                game.input.setPad({ buttons: { plus: true } }); await game.frames(5);
                assert.deepEqual([game.flag("Met_Saria"), game.flag("Count"), said(game)], [1, 7, ["answer skipped"]]);
              },
              "a sound of the mod's own": async (game, assert) => {
                await start(game, 3); await game.frames(20);
                assert.deepEqual(game.faults, []);
              },
            };
            """);
    }
}
