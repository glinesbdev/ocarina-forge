using OcarinaForge.Import;
using Xunit;
using static OcarinaForge.Project.LongshotPackage;
using static OcarinaForge.Project.Tests.SyntheticDoors;

namespace OcarinaForge.Project.Tests;

/// <summary>The doors of dungeons: which kind each is, what it is built of, where the pieces stand, and its logic.</summary>
[Trait("Area", "Maps")]
public sealed class DungeonDoorsTests : IDisposable
{
    const string Static = "Banc/Zz/Zz_Room_Static.bcett.byml", Dynamic = "Banc/Zz/Zz_Room_Dynamic.bcett.byml", OpensOne = "Forge_Zz_One", OpensTwo = "Forge_Zz_Two";

    /// <summary>One of the made-up game's own doors, which links to a lock, and a plain one.</summary>
    const ulong GameLocked = 0x77, GamePlain = 0x78;

    readonly TempFolder _root = new("forge-doors");
    readonly DumpFolder _dump;
    readonly Dictionary<string, BankChanges> _changes = new(StringComparer.Ordinal);
    readonly Dictionary<string, List<PlacementAddition>> _added = new(StringComparer.Ordinal);
    readonly List<(ulong Hash, string Actor)> _solid = [];
    readonly List<string> _warnings = [];

    public DungeonDoorsTests()
    {
        string dump = SyntheticDump.Write(Path.Combine(_root.Path, "dump"));
        SyntheticSwitches.Add(dump);
        SyntheticDoors.Add(dump);
        SyntheticSwitches.Put(dump, Static, BymlWriter.Dump(new Dictionary<string, object?>
        {
            ["Actors"] = new List<object?>
            {
                new Dictionary<string, object?> { ["Hash"] = new BymlU64(GameLocked), ["Gyaml"] = Gate, ["Links"] = new List<object?> { new Dictionary<string, object?> { ["Dst"] = new BymlU64(0x79), ["Src"] = new BymlU64(GameLocked) } } },
                new Dictionary<string, object?> { ["Hash"] = new BymlU64(GamePlain), ["Gyaml"] = Gate }, new Dictionary<string, object?> { ["Hash"] = new BymlU64(0x79), ["Gyaml"] = Lock },
            },
        }));
        SyntheticSwitches.Put(dump, Dynamic, BymlWriter.Dump(new Dictionary<string, object?> { ["Actors"] = new List<object?>() }));
        _dump = DumpFolder.Open(dump);
    }

    public void Dispose() => _root.Dispose();

    static DoorTie Door(string actor, DoorLock held = DoorLock.None, string[]? front = null, string[]? behind = null, ulong hash = 0x4000000000000001, string bank = Static) =>
        new($"Actors/{actor}", bank, hash, actor) { Lock = held, Front = front ?? [], Behind = behind ?? [] };

    List<(string Path, byte[] Data)> Export(params DoorTie[] doors) => Export([new(OpensOne), new(OpensTwo)], [0, 0, 0], doors);

    List<(string Path, byte[] Data)> Export(ProjectFlag[] flags, float[] turn, params DoorTie[] doors)
    {
        _changes.Clear();
        _added.Clear();
        _solid.Clear();
        _warnings.Clear();
        foreach (var door in doors)
        {
            if (!_added.TryGetValue(door.Bank, out var list)) _added[door.Bank] = list = [];
            list.Add(new PlacementAddition(door.Hash, door.Actor, [10, 1, 20], turn, [1, 1, 1]));
        }
        return DungeonDoorExport.Add(_dump, "local/zz", doors, flags, new Dictionary<uint, string>(), flag => flag == OpensOne, new HashSet<string> { OpensTwo }, _added,
            bank => _changes.TryGetValue(bank, out var found) ? found : _changes[bank] = new BankChanges(), (_, placed, _) => _solid.Add((placed.Hash, placed.Gyaml)), _warnings);
    }

    PlacementAddition Of(string actor) => Assert.Single(_added[Static], placed => placed.Gyaml == actor);

    [Fact]
    public void ADoorsOwnFilesSayWhichKindItIs()
    {
        var kinds = Actors.ToDictionary(actor => actor, actor => DungeonDoors.Of(_dump, actor)!);
        Assert.Equal([DoorBuild.Gate, DoorBuild.LargeGate, DoorBuild.JabuGate, DoorBuild.Hinged, DoorBuild.LargeHinged, DoorBuild.Boss, DoorBuild.Other], Actors.Select(actor => kinds[actor].Build));
        Assert.Null(DungeonDoors.Of(_dump, SyntheticSwitches.Gate));
        Assert.Equal([DoorLock.None, DoorLock.SmallKey], kinds[Gate].Locks);
        Assert.Equal([DoorLock.None], kinds[Jabu].Locks);
        Assert.Equal((DoorLock.BossKey, false, true), (kinds[Boss].Begins, kinds[Boss].Front, kinds[Boss].Behind));
        Assert.Equal((DoorLock.None, false, false), (kinds[Hinged].Begins, kinds[Hinged].Front, kinds[Hinged].Behind));
        Assert.False(kinds[Cell].Offered);
        Assert.All(kinds.Where(pair => pair.Key is not (Gate or Large)), pair => Assert.NotEmpty(pair.Value.Why));
    }

    /// <summary>Every kind with every lock and every choice of bars it can have: its pieces are its module's, and a module of its own is whole.</summary>
    [Fact]
    public void EveryLockAndEveryChoiceOfBarsIsBuilt()
    {
        int count = 0;
        foreach (string actor in Actors.Where(actor => actor != Cell))
            foreach (var held in DungeonDoors.Of(_dump, actor)!.Locks)
                foreach (string[] front in new string[][] { [], [OpensOne] })
                    foreach (string[] behind in new string[][] { [], [OpensTwo], [OpensOne, OpensTwo] })
                    {
                        var kind = DungeonDoors.Of(_dump, actor)!;
                        if ((front.Length > 0 && !kind.Front) || (behind.Length > 0 && !kind.Behind) || (front.Length > 0 && behind.Length > 0 && DungeonDoors.OneSide(kind, held))) continue;
                        count++;
                        var files = Export(Door(actor, held, front, behind));
                        Assert.Empty(_warnings);
                        var change = _changes[Static];
                        var group = Assert.Single(change.Groups);
                        var references = ((List<object?>)group.Group["References"]!).Cast<Dictionary<string, object?>>().ToDictionary(member => (string)member["Id"]!, member => ((BymlU64)member["Reference"]!).Value);
                        Assert.Contains(0x4000000000000001UL, references.Values);
                        Assert.All(references.Values, hash => Assert.Contains(_added[Static], placed => placed.Hash == hash));
                        Assert.Equal(["SimultaneousGroups", "FarDeleteGroups"], change.Lists.Select(list => list.Key));
                        Assert.All(change.Lists, list => Assert.Equal(references.Values.Order(), list.Members.Order()));
                        // The door links to every other piece, those with no logic too.
                        Assert.Equal(_added[Static].Skip(1).Select(placed => placed.Hash), DungeonDoors.Targets(Of(actor).Extra!["Links"]));
                        int bars = _added[Static].Count(placed => placed.Gyaml.Contains("SwitchShutter")), locks = _added[Static].Count(placed => DungeonDoors.IsLock(placed.Gyaml));
                        Assert.Equal((front.Length > 0 ? 1 : 0) + (behind.Length > 0 ? 1 : 0), _added[Static].Skip(1).Count(placed => placed.Gyaml.Contains("SwitchShutter")));
                        Assert.Equal(held == DoorLock.None ? 0 : held == DoorLock.BossKey || front.Length + behind.Length > 0 ? 1 : 2, locks);

                        bool own = front.Length + behind.Length > 0 || actor == Boss;
                        Assert.Equal(own ? 1 : 0, files.Count);
                        if (!own)
                        {
                            Assert.Equal($"Logic/Module/{group.Module[..group.Module.LastIndexOf('_')]}/{group.Module}.logic.module.ain", group.Group["Logic"]);
                            continue;
                        }
                        Assert.Equal($"Logic/Module/ForgeDoor/{group.Module}.logic.module.ain", group.Group["Logic"]);
                        Assert.Equal($"romfs/Logic/{group.Module}.logic.module.ainb", files[0].Path);
                        var module = AinbFile.Read(files[0].Data);
                        Assert.Equal(references.Keys.Order(), module.Nodes.SelectMany(node => node.Params).Where(param => param.Name == "InstanceName").Select(param => (string)param.Value!).Order());
                        Assert.Equal(front.Concat(behind).Distinct().Order(), module.Nodes.Where(node => node.Name == "HoldGameDataGetBoolSimple").Select(node => (string)node.Inputs[1].Value!).Distinct().Order());
                        // Nothing asks for a value that no one gives, and nothing known is asked for.
                        Assert.All(module.Nodes, node => Assert.Equal(0, node.Kind));
                        Assert.All(module.Nodes.SelectMany(node => node.Inputs).Where(input => input.Name is "BoolMulti" or "Bool"), input => Assert.True(input.From != -1));
                        Assert.DoesNotContain(module.Nodes, node => node.Name == "HoldGeneralDelayBool");
                    }
        Assert.Equal(6 + 4 + 6 + 4 + 6 + 2 + 2 + 3 + 3, count);
    }

    /// <summary>The bars open as the flags say, asked of the nodes the way the game asks them.</summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void BarsAreDownUntilEveryFlagIsOn(bool one, bool two)
    {
        foreach (var door in new[] { Door(Gate, behind: [OpensOne, OpensTwo]), Door(Gate, DoorLock.SmallKey, behind: [OpensOne, OpensTwo]), Door(Boss, DoorLock.BossKey, behind: [OpensOne, OpensTwo]), Door(Boss, behind: [OpensOne, OpensTwo]) })
        {
            var module = AinbFile.Read(Assert.Single(Export(door)).Data);
            var bars = Assert.Single(module.Nodes, node => node.Params.Any(param => param.Value is string id && id.Contains("Lattice")));
            Assert.Equal(one && two, Ask(bars.Inputs.Single(input => input.Name == "Open")));
            var frame = module.Nodes.Single(node => node.Name == "ActorLogicSwitchShutter");
            Assert.Equal(!(one && two), Ask(frame.Inputs.Single(input => input.Name == (door.Lock == DoorLock.SmallKey ? "LockMinusZ" : "LockPlusZ"))));

            bool Ask(AinbInput input) => input.Sources.Count > 0 ? throw new InvalidOperationException() : input.From < 0 ? (bool)input.Value! : Gives(module.Nodes[input.From], input.Output);
            bool Gives(AinbNode node, int output)
            {
                var many = node.Inputs.FirstOrDefault(input => input.Name == "BoolMulti");
                var values = many is null ? [] : many.Sources.Count > 0 ? many.Sources.Select(source => Gives(module.Nodes[source.From], source.Output)).ToList() : [Ask(many)];
                bool Side(bool value) => node.Outputs[output].Name == "True" ? value : !value;
                return node.Name switch
                {
                    "HoldGameDataGetBoolSimple" => (string)node.Inputs[1].Value! == OpensOne ? one : two, "OperateInvertBool" => !Ask(node.Inputs[0]), "OperateAND" => Side(values.All(value => value)),
                    "OperateOR" => Side(values.Any(value => value)),
                    // (the door says of itself what it is told)
                    "ActorLogicSwitchShutter" => Ask(node.Inputs.Single(input => input.Name == node.Outputs[output].Name)), _ => throw new InvalidOperationException(node.Name),
                };
            }
        }
    }

    [Fact]
    public void ThePiecesTurnWithTheDoor()
    {
        // A quarter turn: what is behind (+z) a door that is not turned is now at +x.
        Export([new(OpensOne)], [0, MathF.PI / 2, 0], Door(Gate, front: [OpensOne]));
        Near([10 - 0.44f, 1, 20], Of(Bars).Translate);
        Near([0, -MathF.PI / 2, 0], Of(Bars).Rotate);
        Near([10, 1, 20], Of("PushAirWall_DoorFront").Translate);
        var cameras = _added[Static].Where(placed => placed.Gyaml == "DestinationAnchor").ToDictionary(placed => (string)placed.Extra!["Name"]!, placed => placed.Translate);
        Near([12, 1, 20], cameras["CameraPlusZ"]);
        Near([8, 1, 20], cameras["CameraMinusZ"]);

        // Its hinge is the door's own point, so the rest is beside it.
        Export([], [0, MathF.PI / 2, 0], Door(Hinged, DoorLock.SmallKey));
        Assert.Equal("DungeonDoor", Of(Hinged).Extra!["Name"]);
        Assert.Equal("Common_Dungeon_OpenDungeonDoorSingleChainLockMoveToPlusZ", Of(Hinged).Parameters!["OpenChainEvent"]);
        Near([10, 1, 20.725f], Of("PushAirWall_DoorFront").Translate);
        var locks = _added[Static].Where(placed => placed.Gyaml == Lock).OrderBy(placed => placed.Translate[0]).ToList();
        Near([9.9f, 1, 20.725f], locks[0].Translate);
        Near([10.1f, 1, 20.725f], locks[1].Translate);
        Near([0, -MathF.PI / 2, 0], locks[0].Rotate);
        Near([0, MathF.PI / 2, 0], locks[1].Rotate);

        // Half a turn, written as the game does: the pieces that are turned round are not turned at all.
        Export([], [MathF.PI, 0, MathF.PI], Door(Gate, DoorLock.SmallKey));
        Assert.Contains(_added[Static], placed => placed.Gyaml == Lock && placed.Rotate.All(angle => Math.Abs(angle) < 1e-5));
    }

    /// <summary>The game has a locked gate with bars on one side: for the other side the whole door is turned.</summary>
    [Fact]
    public void ALockedGateIsTurnedToHaveItsBarsBehind()
    {
        Export(Door(Gate, DoorLock.SmallKey, front: [OpensOne]));
        Near([0, 0, 0], Of(Gate).Rotate);
        Near([10, 1, 19.65f], Of(Bars).Translate);
        Assert.DoesNotContain(_solid, item => item.Actor == Gate);
        Export(Door(Gate, DoorLock.SmallKey, behind: [OpensOne]));
        Assert.Equal(MathF.PI, Math.Abs(Of(Gate).Rotate[1]) + Math.Abs(Of(Gate).Rotate[0]), 1e-4);
        Near([10, 1, 20.35f], Of(Bars).Translate);
        Assert.Contains(_solid, item => item.Actor == Gate);

        // Both: those behind, and the author is told.
        Export(Door(Gate, DoorLock.SmallKey, front: [OpensOne], behind: [OpensTwo]));
        Near([10, 1, 20.35f], Of(Bars).Translate);
        Assert.Contains("one side alone", Assert.Single(_warnings));
    }

    [Fact]
    public void ASecondExportWritesTheSame()
    {
        DoorTie[] doors = [Door(Gate, DoorLock.SmallKey, behind: [OpensOne]), Door(Gate, front: [OpensOne], hash: 0x4000000000000002), Door(Hinged, DoorLock.SmallKey, hash: 0x4000000000000003)];
        var first = Export(doors);
        var hashes = _added[Static].Select(placed => placed.Hash).ToList();
        var groups = _changes[Static].Groups.Select(group => (group.Hash, group.Module)).ToList();
        Assert.Equal(hashes.Count, hashes.Distinct().Count());
        // (a door more, and the others keep their numbers)
        var second = Export([Door(Large, hash: 0x4000000000000004), .. doors]);
        Assert.Equal(hashes.Order(), _added[Static].Select(placed => placed.Hash).Intersect(hashes).Order());
        Assert.Equal(groups, _changes[Static].Groups.Select(group => (group.Hash, group.Module)).Where(groups.Contains));
        Assert.Equal(first.Select(file => (file.Path, Convert.ToHexString(file.Data))), second.Select(file => (file.Path, Convert.ToHexString(file.Data))));
    }

    [Fact]
    public void WhatCannotBeIsSaidAndTheDoorStillOpens()
    {
        Export(Door(Gate, front: ["Forge_Zz_Gone"]));
        Assert.Contains("The project has no flag Forge_Zz_Gone", Assert.Single(_warnings));
        Assert.Equal("DungeonSwitchShutterSet_3e0e", Assert.Single(_changes[Static].Groups).Module);
        Export(Door(Hinged, front: [OpensOne]));
        Assert.Contains("bars in front are not exported", Assert.Single(_warnings));
        Assert.Equal("DungeonDoorSingleSet_3701", Assert.Single(_changes[Static].Groups).Module);

        Export(Door(Cell));
        Assert.Contains("does not open", Assert.Single(_warnings));
        Assert.Empty(_changes[Static].Groups);
        Export(Door(Gate, bank: Dynamic));
        Assert.Contains("no static file", Assert.Single(_warnings));

        // A flag of its own that nothing turns on. (One the mod's scripts name, or a switch turns on, is no matter.)
        Export([new("Forge_Zz_Never")], [0, 0, 0], Door(Gate, front: ["Forge_Zz_Never"]));
        Assert.Contains("nothing in this mod turns that flag on", Assert.Single(_warnings));
    }

    [Fact]
    public void ABuildingsDoorIsLeftToItsBuilding()
    {
        var door = Door(Gate, DoorLock.SmallKey);
        _changes.Clear();
        _added[Static] = [new PlacementAddition(door.Hash, Gate, [0, 0, 0], [0, 0, 0], [1, 1, 1])];
        var change = _changes[Static] = new BankChanges();
        change.Groups.Add(new GroupAddition(5, "Zz_0001", new Dictionary<string, object?> { ["References"] = new List<object?> { new Dictionary<string, object?> { ["Reference"] = new BymlU64(door.Hash) } } }, true));
        Assert.Empty(DungeonDoorExport.Add(_dump, "local/zz", [door], [], new Dictionary<uint, string>(), _ => false, new HashSet<string>(), _added, _ => change, (_, _, _) => { }, _warnings));
        Assert.Single(change.Groups);
        Assert.Single(_added[Static]);
    }

    [Fact]
    public void ACopyOfTheGamesDoorBeginsWithItsLock()
    {
        Assert.Equal(DoorLock.SmallKey, DungeonDoors.LockOf(_dump, [Dynamic, Static], Gate, GameLocked));
        Assert.Equal(DoorLock.None, DungeonDoors.LockOf(_dump, [Static], Gate, GamePlain));
        Assert.Equal(DoorLock.BossKey, DungeonDoors.LockOf(_dump, [Static], Boss, GameLocked));
        Assert.Null(DungeonDoors.LockOf(_dump, [Static], Gate, 5));
        Assert.Null(DungeonDoors.LockOf(_dump, [Static], "Obj_Zz_Bare", GameLocked));
        Assert.All(new[] { DoorLock.None, DoorLock.SmallKey, DoorLock.BossKey }, held => Assert.Equal(held, DungeonDoors.LockNamed(DungeonDoors.Word(held))));
        Assert.Null(DungeonDoors.LockNamed(""));
    }

    [Fact]
    public void ADoorIsAPreviewUntilOneLikeItWasOpenedInTheGame()
    {
        bool Seen(string actor, DoorLock held, int front = 0, int behind = 0) => DungeonDoors.Seen(actor, DungeonDoors.Of(_dump, actor)!, held, front, behind);
        Assert.All(new[] { SyntheticDoors.Gate, SyntheticDoors.Hinged }, actor => Assert.True(Seen(actor, DoorLock.None) && Seen(actor, DoorLock.SmallKey)));
        Assert.True(Seen(SyntheticDoors.Gate, DoorLock.None, front: 1) && Seen(SyntheticDoors.Gate, DoorLock.None, behind: 1) && Seen(SyntheticDoors.Gate, DoorLock.SmallKey, behind: 2));
        Assert.False(Seen(SyntheticDoors.Gate, DoorLock.None, 1, 1));
        Assert.True(Seen(SyntheticDoors.Boss, DoorLock.BossKey) && Seen(SyntheticDoors.Boss, DoorLock.BossKey, behind: 1));
        Assert.False(Seen(SyntheticDoors.Boss, DoorLock.None));
        Assert.All(new[] { SyntheticDoors.Large, SyntheticDoors.LargeHinged, SyntheticDoors.Jabu }, actor => Assert.False(Seen(actor, DoorLock.None)));
    }

    static void Near(float[] wanted, float[] had)
    {
        for (int i = 0; i < 3; i++) Assert.Equal(wanted[i], had[i], 1e-3);
    }

    [Theory]
    [InlineData("Obj_Well_SwitchShutter_A_01", true)]
    [InlineData("Obj_DoorChainLock_A_02", true)]
    [InlineData("Obj_SwitchShutter_A_06", true)]
    [InlineData("Obj_ShadowTemple_Door_A_01", true)]
    [InlineData("Obj_SwitchShutter_A_02", true)]
    // (not one of those that were played with)
    [InlineData("Obj_FireTemple_SwitchShutter_A_02", false)]
    [InlineData("Obj_SwitchShutter_A_03", false)]
    public void OnlyTheDoorsThatWereOpenedInTheGameAreKnownToWorkWithNoBakedCollision(string actor, bool works) =>
        Assert.Equal(works, SwitchUses.WorksBare(actor));
}
