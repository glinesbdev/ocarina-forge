using OcarinaForge.Import;
using Xunit;
using static OcarinaForge.Project.LongshotPackage;
using static OcarinaForge.Project.Tests.SyntheticSwitches;

namespace OcarinaForge.Project.Tests;

/// <summary>Switches and doors: what each kind of actor can be, and the module and group a tied one gets.</summary>
[Trait("Area", "Maps")]
public sealed class SwitchTiesTests : IDisposable
{
    const string Static = "Banc/Zz/Zz_Room_Static.bcett.byml", Dynamic = "Banc/Zz/Zz_Room_Dynamic.bcett.byml";

    readonly TempFolder _root = new("forge-ties");
    readonly DumpFolder _dump;
    readonly Dictionary<string, BankChanges> _changes = new(StringComparer.Ordinal);
    readonly List<string> _warnings = [];

    public SwitchTiesTests()
    {
        string dump = SyntheticDump.Write(Path.Combine(_root.Path, "dump"));
        Add(dump);
        // (one placement of the game's in a logic group of its own)
        Bank(Static, new() { ["Actors"] = new List<object?>(), ["AiGroups"] = new List<object?> { new Dictionary<string, object?>
        {
            ["Hash"] = new BymlU64(9), ["Logic"] = "Logic/Module/Zz_All/Zz_All_0001.logic.module.ain",
            ["References"] = new List<object?> { new Dictionary<string, object?> { ["Id"] = "One", ["Path"] = "One", ["Reference"] = new BymlU64(0x77) } },
        } } });
        Bank(Dynamic, new() { ["Actors"] = new List<object?>() });
        _dump = DumpFolder.Open(dump);

        void Bank(string path, Dictionary<string, object?> root)
        {
            string file = Path.Combine(dump, "romfs", path);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllBytes(file, BymlWriter.Dump(root));
        }
    }

    public void Dispose() => _root.Dispose();

    List<(string Path, byte[] Data)> Export(IReadOnlyList<ProjectFlag> flags, params SwitchTie[] ties) => SwitchTies.Add(_dump, "local/zz", ties, flags,
        new Dictionary<uint, string>(), _ => false, bank => _changes.TryGetValue(bank, out var found) ? found : _changes[bank] = new BankChanges(), _warnings);

    static SwitchTie Tie(string actor, ulong hash, string bank = Static) => new($"Actors/{actor}", bank, hash, actor);

    static AinbFile Module((string Path, byte[] Data) file) => AinbFile.Read(file.Data);

    [Fact]
    public void AnActorsOwnFilesNameItsClass()
    {
        foreach (var (actor, name) in Classes) Assert.Equal(name, ActorLogic.ClassOf(_dump, actor));
        Assert.Equal("ActorLogicBootUpActorIsFirstOn", ActorLogic.ClassOf(_dump, Child));
        Assert.Null(ActorLogic.ClassOf(_dump, "Obj_Not_There"));
        Assert.Null(ActorLogic.ClassOf(_dump, "../Obj"));
    }

    [Fact]
    public void AClassTakesAndGivesWhatTheGamesModulesSay()
    {
        var chest = ActorLogic.Shapes(_dump)["ActorLogicTreasureBox"];
        Assert.True(ActorLogic.Ready(_dump));
        Assert.True(chest is { Plain: true, Appears: true });
        Assert.Equal(["isRepeatContents", "isSpawnAct", "Logic_Create", "Logic_Delete", "RespawnTrigger", "SealAttentionSender", "Unlock"], chest.Inputs.Select(input => input.Name));
        // The first node says or is fed three of them; what the class has by itself is in the second.
        Assert.Equal(true, chest.Input("Unlock")!.Default);
        Assert.Equal(false, chest.Input("isSpawnAct")!.Default);
        Assert.Equal(3, chest.Output("OpenState"));

        var counter = ActorLogic.Shapes(_dump)["ActorLogicEnemyCounter"];
        Assert.Null(counter.Input("MaxNum")!.Default);
        Assert.Equal((0, 0, -1), (counter.Output("EnemyRemain"), counter.Output("AllDestroyed"), counter.Output("Open")));
        Assert.False(ActorLogic.Shapes(_dump)["ActorLogicShutter"].Appears);
    }

    [Fact]
    public void EachKindOfActorIsWhatItsClassAllows()
    {
        Assert.Equal((SwitchKind.Once, true, false), Turns(Step));
        Assert.Equal((SwitchKind.Timed, true, false), Turns(Timed));
        Assert.Equal((SwitchKind.Once, false, true), Turns(Enemy));
        Assert.Equal((SwitchKind.Once, true, false), Turns(Counter));
        Assert.Equal((SwitchKind.Once, true, false), Turns(Torch));
        Assert.True(Use(Torch).Lights);
        Assert.True(Use(Counter).Counts);
        Assert.Equal(["Open"], Use(Gate).Reacts!.Inputs);
        Assert.False(Use(Gate).Reacts!.Appears);
        Assert.Null(Use(Gate).Turns);
        Assert.Equal(["Logic_Create", "isSpawnAct"], Use(Chest).Reacts!.Inputs);
        Assert.True(Use(Chest).Reacts!.Appears);
        Assert.Contains("wall of fire", Why(Wall));
        Assert.Contains("door of a dungeon", Why(Locked));
        Assert.Contains("no logic of its own", Why(Bare));

        SwitchUse Use(string actor) => SwitchUses.Of(_dump, actor, out _)!;
        (SwitchKind, bool, bool) Turns(string actor) => (Use(actor).Turns!.Kind, Use(actor).Turns!.Seen, Use(actor).Turns!.ComesBack);
        string Why(string actor)
        {
            Assert.Null(SwitchUses.Of(_dump, actor, out string why));
            return why;
        }
    }

    [Fact]
    public void ASwitchTurnsItsFlagOnAndIsPressedAlreadyWhileItIs()
    {
        var file = Assert.Single(Export([new("Zz_Floor", Kept: true)], Tie(Step, 5) with { TurnsOn = "Zz_Floor" }));
        Assert.Empty(_warnings);
        var nodes = Module(file).Nodes;
        Assert.Equal(["HoldGameDataGetBoolSimple", "ActorLogicBootUpActorIsFirstOn", "TriggerGameDataSetBoolTrue"], nodes.Select(node => node.Name));
        Assert.Equal((0, 0), (Input(nodes[1], "BootUp").From, Input(nodes[1], "BootUp").Output));
        Assert.Equal((1, 4), (Input(nodes[2], "IsDrive").From, Input(nodes[2], "IsDrive").Output)); // (OnState)
        Assert.Equal("Zz_Floor", Input(nodes[2], "GameDataNameBool").Value);

        // Its group: the one placement, by the name the module has for it, in the file it stands in.
        var group = Assert.Single(_changes[Static].Groups);
        string name = Path.GetFileName(file.Path)[..^".ainb".Length];
        Assert.Matches(@"\Aromfs/Logic/ForgeTie_[0-9a-f]{8}\.logic\.module\.ainb\z", file.Path);
        Assert.Equal($"Logic/Module/ForgeTie/{name}.ain", group.Group["Logic"]);
        Assert.False(group.Creates);
        Assert.True(group.Hash >> 62 == 3);
        var member = (Dictionary<string, object?>)Assert.Single((List<object?>)group.Group["References"]!)!;
        Assert.Equal(new BymlU64(5), member["Reference"]);
        Assert.Equal(member["Id"], nodes[1].Params.Single(param => param.Name == "InstanceName").Value);
        Assert.Empty(_changes[Static].Lists);
    }

    [Fact]
    public void ASwitchOfAFlagThatResetsIsNotPressedByTheValueFromBefore()
    {
        var nodes = Module(Assert.Single(Export([new("Zz_Floor", Resets: true)], Tie(Step, 5) with { TurnsOn = "Zz_Floor" }))).Nodes;
        Assert.Equal(["ActorLogicBootUpActorIsFirstOn", "TriggerGameDataSetBoolTrue"], nodes.Select(node => node.Name));
        Assert.Equal((-1, false), (Input(nodes[0], "BootUp").From, Input(nodes[0], "BootUp").Value));
    }

    [Fact]
    public void ATimedSwitchTurnsItOffAgain()
    {
        var nodes = Module(Assert.Single(Export([new("Zz_Soon", Resets: true)], Tie(Timed, 5) with { TurnsOn = "Zz_Soon" }))).Nodes;
        Assert.Equal(["ActorLogicBootUpAndForceTrunOffControlActor", "TriggerGameDataSetBoolTrue", "TriggerGameDataSetBoolFalse"], nodes.Select(node => node.Name));
        Assert.Equal((3, 2), (Input(nodes[1], "IsDrive").Output, Input(nodes[2], "IsDrive").Output)); // (OnState, OffState)
    }

    [Fact]
    public void AGateWaitsForOneFlagOrForAllOfSeveral()
    {
        ProjectFlag[] flags = [new("A"), new("B"), new("C")];
        var files = Export(flags, Tie(Gate, 5) with { Waits = ["A"] }, Tie(Gate, 6) with { Path = "Actors/Second", Waits = ["A", "B", "C", "A"] },
            Tie(Step, 7) with { TurnsOn = "A" }, Tie(Step, 8) with { Path = "Actors/S2", TurnsOn = "B" }, Tie(Step, 9) with { Path = "Actors/S3", TurnsOn = "C" });
        Assert.Equal(5, files.Count);
        Assert.Empty(_warnings);
        var one = files.Select(file => Module(file).Nodes).Single(nodes => nodes.Count == 2 && nodes[1].Name == "ActorLogicShutter");
        Assert.Equal((0, 0), (Input(one[1], "Open").From, Input(one[1], "Open").Output));

        var all = files.Select(file => Module(file).Nodes).Single(nodes => nodes.Any(node => node.Name == "OperateAND"));
        Assert.Equal(["HoldGameDataGetBoolSimple", "HoldGameDataGetBoolSimple", "HoldGameDataGetBoolSimple", "OperateAND", "ActorLogicShutter"], all.Select(node => node.Name));
        Assert.Equal([(0, 0), (1, 0), (2, 0)], Input(all[3], "BoolMulti").Sources);
        Assert.Equal((3, 1), (Input(all[4], "Open").From, Input(all[4], "Open").Output)); // (True)
        Assert.Equal(5, _changes[Static].Groups.Select(group => group.Hash).Distinct().Count());
    }

    [Fact]
    public void AChestAppearsAndCanTurnAFlagOnToo()
    {
        var nodes = Module(Assert.Single(Export([new("Opened"), new("A")], Tie(Chest, 5) with { TurnsOn = "Opened", Waits = [GameBool] }))).Nodes;
        Assert.Empty(_warnings);
        Assert.Equal([(0, 0), (0, 0)], new[] { "Logic_Create", "isSpawnAct" }.Select(name => (Input(nodes[1], name).From, Input(nodes[1], name).Output)));
        Assert.Equal(true, Input(nodes[1], "Unlock").Value);
        Assert.Equal((1, 3), (Input(nodes[2], "IsDrive").From, Input(nodes[2], "IsDrive").Output)); // (OpenState)
    }

    [Fact]
    public void ATorchThatBurnsFromTheStartTurnsNothingOn()
    {
        var nodes = Module(Assert.Single(Export([new("Lit")], Tie(Torch, 5) with { TurnsOn = "Lit", Lit = true }))).Nodes;
        var only = Assert.Single(nodes);
        Assert.Equal([(-1, true, 0x00800000u), (-1, true, 0x00800000u)], new[] { "Burn", "ForceControl" }.Select(name => (Input(only, name).From, (bool)Input(only, name).Value!, Input(only, name).Flags)));
    }

    [Fact]
    public void ACounterCountsWhatItLinksToAndComesWithIt()
    {
        var nodes = Module(Assert.Single(Export([new("Clear")], Tie(Counter, 5) with { TurnsOn = "Clear", Counted = [6, 7] }))).Nodes;
        Assert.Equal((2, 0x00800000u), (Input(nodes[1], "MaxNum").Value, Input(nodes[1], "MaxNum").Flags));
        Assert.Equal(0, Input(nodes[1], "Finish").From);
        Assert.Equal((1, 0), (Input(nodes[2], "IsDrive").From, Input(nodes[2], "IsDrive").Output)); // (AllDestroyed, the first yes or no)
        Assert.Equal(["SimultaneousGroups", "FarDeleteGroups"], _changes[Static].Lists.Select(list => list.Key));
        Assert.All(_changes[Static].Lists, list => { Assert.Equal([5ul, 6, 7], list.Members); Assert.True(list.Creates); });

        Assert.Empty(Export([new("Clear")], Tie(Counter, 8) with { TurnsOn = "Clear" }));
        Assert.Contains("links to none", Assert.Single(_warnings));
    }

    [Theory]
    [InlineData(Step, 0x77, Static, "Mine", "", "cannot have two")]
    [InlineData(Step, 5, Dynamic, "Mine", "", "dynamic file")]
    [InlineData(Step, 5, Static, "Nowhere", "", "has no flag Nowhere")]
    [InlineData(Step, 5, Static, "Number", "", "no on/off flag")]
    [InlineData(Step, 5, Static, GameBool, "", "the game's own")]
    [InlineData(Step, 5, Static, "", "Mine", "waits for nothing")]
    [InlineData(Gate, 5, Static, "", GameInt, "no on/off flag")]
    [InlineData(Gate, 5, Static, "Mine", "", "turns nothing on")]
    [InlineData(Chest, 5, Static, "Mine", "Mine", "turns on itself")]
    [InlineData(Locked, 5, Static, "", "Mine", "door of a dungeon")]
    public void WhatCannotBeDoneIsSaidAndLeftOut(string actor, int hash, string bank, string turns, string waits, string why)
    {
        Assert.Empty(Export([new("Mine"), new("Number", Number: true)], Tie(actor, (ulong)hash, bank) with { TurnsOn = turns, Waits = waits.Length == 0 ? [] : [waits] }));
        Assert.Contains(why, Assert.Single(_warnings));
        Assert.DoesNotContain(_changes.Values, change => change.Groups.Count > 0);
    }

    [Fact]
    public void AFlagNobodyTurnsOnIsSaid()
    {
        Assert.Single(Export([new("Mine")], Tie(Gate, 5) with { Waits = ["Mine"] }));
        Assert.Contains("nothing in this mod turns that flag on", Assert.Single(_warnings));
    }

    [Fact]
    public void AFlagIsNamedAfterTheModAndTheNode()
    {
        Assert.Equal("MyMod_CellarSwitch", SwitchTies.NewName("local/my-mod", "CellarSwitch", _ => false));
        Assert.Equal("Zz_Obj_StepSwitch_A_01", SwitchTies.NewName("local/zz", "Obj_StepSwitch_A_01_4b2c1d0e9f887766", _ => false));
        Assert.Equal("Zz_Obj_StepSwitch_A_01_3", SwitchTies.NewName("local/zz", "Obj_StepSwitch_A_01", name => name is "Zz_Obj_StepSwitch_A_01" or "Zz_Obj_StepSwitch_A_01_2"));
    }

    static AinbInput Input(AinbNode node, string name) => node.Inputs.Single(input => input.Name == name);

    [Fact]
    public void AFlagIsNamedByWhatTurnsItOnAndNotByWhatListsIt()
    {
        string project = Path.Combine(_root.Path, "project"), mod = Path.Combine(project, ModOverlay.Folder);
        Assert.False(SwitchTies.NamedIn(project)("Zz_Gate"));
        Write("flags.json", "Zz_Gate");
        Write("src/kept-flags.generated.ts", "Zz_Gate");
        Write("src/game.d.ts", "Zz_Gate");
        Write("notes.txt", "Zz_Gate");
        Assert.False(SwitchTies.NamedIn(project)("Zz_Gate"));
        Write("src/deep/gate.ts", "flags.setBool(\"Zz_Gate\", true)");
        Write("talks/Hello.json", "Zz_Talk");
        var named = SwitchTies.NamedIn(project);
        Assert.True(named("Zz_Gate") && named("Zz_Talk") && !named("Zz_Wall"));

        void Write(string path, string text)
        {
            string file = Path.Combine(mod, path);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, text);
        }
    }
}
