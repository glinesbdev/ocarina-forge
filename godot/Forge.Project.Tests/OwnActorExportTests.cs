using System.Text.Json.Nodes;
using OcarinaForge.Import;
using Xunit;
using static OcarinaForge.Project.Tests.SyntheticActors;

namespace OcarinaForge.Project.Tests;

/// <summary>What a copy of a game actor can have of its own, and how the mod says it.</summary>
[Trait("Area", "Actors")]
public sealed class OwnActorExportTests : IDisposable
{
    const string Mod = "local/test";

    readonly TempFolder _root = new("forge-own-actor-export");
    readonly DumpFolder _dump;
    readonly List<string> _warnings = [];
    readonly List<(string Path, byte[] Data)> _files = [];

    string Project => Path.Combine(_root.Path, "project");

    public OwnActorExportTests()
    {
        string dump = SyntheticDump.Write(Path.Combine(_root.Path, "dump"));
        Write(dump);
        Directory.CreateDirectory(Project);
        _dump = DumpFolder.Open(dump);
    }

    public void Dispose() => _root.Dispose();

    void Make(string id, string from, params (string Key, JsonNode? Value)[] values)
    {
        OwnActors.Set(Project, id, OwnActors.From, from);
        foreach (var (key, value) in values) OwnActors.Set(Project, id, key, value);
    }

    string Module(params (string Id, string Row)[] talks) => OwnActorExport.Module(_dump, Project, Mod, OwnActorExport.Usable(_dump, Project, _warnings),
        talks.ToDictionary(talk => talk.Id, talk => talk.Row), _files, _warnings);

    static string Named(string id, string from) => OwnActors.GameName(Mod, new OwnActor(id, from));

    [Fact]
    public void KnowsWhatACopyCanHaveOfItsOwn()
    {
        var girl = OwnActorFacter.Read(_dump, Girl);
        Assert.Equal((null, "Zuzu", OwnActorNaming.Character, 60), (girl.Problem, girl.Name, girl.Named, girl.Range));
        Assert.Equal((null, null, null), (girl.Health, girl.Attack, girl.DropItems));
        Assert.Equal(["DefaultSchedule", "ConditionalSchedule/0"], girl.Schedules!);
        // It goes through the ground, and its pack has a body that does not.
        Assert.Equal(("Component/Physics/Girl.engine__component__PhysicsParam.bgyml", null), (girl.Floor, girl.Falls));

        var wolf = OwnActorFacter.Read(_dump, Wolf);
        Assert.Equal((null, "Zolf", OwnActorNaming.Enemy), (wolf.Problem, wolf.Name, wolf.Named));
        Assert.Equal((24, 8, 2), (wolf.Health, wolf.Attack, wolf.DropItems));
        Assert.Null(wolf.Schedules);
        Assert.Contains("no actor Enemy_None", OwnActorFacter.Read(_dump, "Enemy_None").Problem);
        Assert.Equal([Pale], OwnActorFacter.Looks(_dump, Wolf).Same);
        Assert.Equal([Basket], OwnActorFacter.HandActors(_dump));
    }

    [Fact]
    public void ACharacterHasItsNameItsTalkAndItsFeetOnTheGround()
    {
        Make("Robin", Girl, (OwnActors.Name, "Robin \"R\""), (OwnActors.Talk, "Lost"), (OwnActorEdits.RangeKey, 100));
        string module = Module(("Lost", "Test_Lost"));
        Assert.Empty(_warnings);
        Assert.Contains("import { actor as ownActor } from \"longshot/content\";", module);
        Assert.Contains($"ownActor({{ id: \"Robin\", from: \"{Girl}\", name: ", module);
        Assert.Contains("range: 100", module);
        Assert.Contains("\"DefaultSchedule/EventEntry\": [{", module);
        Assert.Contains("\"ConditionalSchedule/0/EventEntry\": [{", module);
        Assert.Contains("Work/Event/EventSetting/Test_Lost.engine__event__EventSettingParam.gyml", module);
        Assert.Contains("add: [{ ref: \"PhysicsRef\", file: \"Component/Physics/Girl.engine__component__PhysicsParam.bgyml\" }]", module);
        // Longshot names the copy itself.
        Assert.DoesNotContain("ActorName", module);
    }

    /// <summary>A day is a change of the schedule's file, which Longshot takes from one of the two.</summary>
    [Fact]
    public void ACharacterWithADayTalksByLongshotAndHasTheWalkItIsLent()
    {
        Make("Robin", Girl, (OwnActors.Talk, "Lost"));
        string module = OwnActorExport.Module(_dump, Project, Mod, OwnActorExport.Usable(_dump, Project, _warnings), new Dictionary<string, string> { ["Lost"] = "Test_Lost" },
            _files, _warnings, days: new Dictionary<string, string?> { ["Robin"] = "M12345678_Walk12345678" });
        Assert.Contains("talk: \"Test_Lost\"", module);
        Assert.Contains("animations: [{ made: \"M12345678_Walk12345678\" }]", module);
        Assert.DoesNotContain("EventEntry", module);
    }

    /// <summary>What is in braces is a control tag to Longshot, which refuses one it does not know, and with it every actor.</summary>
    [Fact]
    public void ANameWithBracesIsReadAsItIsWritten()
    {
        Make("Robin", Girl, (OwnActors.Name, "{Robin}\tR"));
        Make("SnowFang", Wolf, (OwnActors.Name, "Snow {Fang}"));
        string module = Module();
        Assert.Contains("name: \"{{Robin}} R\"", module);
        Assert.Contains("text: \"Snow {{Fang}}\"", module);
    }

    [Fact]
    public void AConversationTheModDoesNotHaveIsSaidAndTheOriginalsStays()
    {
        Make("Robin", Girl, (OwnActors.Talk, "Gone"));
        Assert.DoesNotContain("EventEntry", Module(("Lost", "Test_Lost")));
        Assert.Contains(_warnings, warning => warning.Contains("no conversation Gone") && warning.Contains($"says what {Girl} says"));
        // One that keeps its name has it from the game's text.
        Assert.Contains($"rows: {{ ActorInfo: {{ \"ActorName\": \"{Girl}\" }} }}", Module());
    }

    /// <summary>The parts of an export meet here: the conversation's names the row, and the actor's starts it.</summary>
    [Fact]
    public void AnActorSaysAConversationOfTheModsOwn()
    {
        string root = Path.Combine(_root.Path, "both"), dump = SyntheticDump.Write(root);
        SyntheticTalks.Add(dump);
        // (both have a table of actors, and this one's is packed)
        foreach (string table in new[] { "ActorInfo", "GameActorInfo" }) File.Delete(Path.Combine(dump, "romfs", "RSDB", table + ".Product.110.rstbl.byml"));
        Write(dump);
        Make("Robin", Girl, (OwnActors.Talk, "Hello"));
        OwnTalks.Save(Project, "Hello", new OwnTalk { Steps = [new TalkStep { Id = 1, Do = TalkDo.Say, Text = "Hello." }] });
        var mod = new ModBuild(DumpFolder.Open(dump), Project, Mod, current: true, [], []);
        foreach (var part in ModParts.All([]).Where(part => part is OwnTalkExport || part.GetType().Name == "OwnActorPart")) part.Add(mod);
        string row = mod.Talks["Hello"], module = Text(ModOverlay.ContentModule);
        Assert.Contains($"\"key\": \"{row}\"", string.Concat(mod.Files.Where(file => file.Path.EndsWith("events0.json", StringComparison.Ordinal)).Select(file => Text(file.Path))));
        Assert.Contains($"Work/Event/EventSetting/{row}.engine__event__EventSettingParam.gyml", module);
        Assert.DoesNotContain(mod.Warnings, warning => warning.Contains("Robin", StringComparison.Ordinal));

        string Text(string path) => System.Text.Encoding.UTF8.GetString(mod.Files.Single(file => file.Path == path).Data);
    }

    [Fact]
    public void AnEnemyHasItsHealthItsAttackAndItsDrops()
    {
        Make("SnowFang", Wolf, (OwnActors.Name, "Snow Fang"), (OwnActorEdits.HealthKey, 60), (OwnActorEdits.AttackKey, 16),
            (OwnActorEdits.DropsKey, Rupee), (OwnActorEdits.DropCountKey, 3));
        string[] lines = [.. Module().Split('\n').Where(line => line.StartsWith("ownActor", StringComparison.Ordinal))];
        Assert.Empty(_warnings);
        // The attack is found through a table, so a first copy has the table, and the actor is a copy of that one.
        Assert.Equal(3, lines.Length);
        Assert.StartsWith($"ownActor({{ id: \"SnowFangBase\", from: \"{Wolf}\", components: {{ GameParameterTable: {{ ", lines[0]);
        Assert.Contains("\"Components/gamebalance_AttackParam/BaseAttackPower\": 16", lines[0]);
        string first = Named("SnowFangBase", Wolf);
        Assert.StartsWith($"ownActor({{ id: \"SnowFang\", from: \"{first}\"", lines[1]);
        Assert.Contains($"?GameBalance/AttackParam/{first}.game__gamebalance__AttackParam.bgyml", lines[1]);
        // Its health is in its component and in its row.
        Assert.Contains("Life: { \"LifeParameters/MaxLife\": 60 }", lines[1]);
        Assert.Contains("GameActorInfo: { \"MaxLife\": 60 }", lines[1]);
        // One thing falls, always, and nothing else.
        const string items = "\"DropTableResourceList/0/SubTableList/0/Items/";
        Assert.Contains($"{items}0/DropProbability\": 100", lines[1]);
        Assert.Contains($"{items}1/DropProbability\": 0", lines[1]);
        Assert.Contains($"{items}0/DropCreateCount\": 3", lines[1]);
        Assert.Contains($"Work/Actor/{Rupee}.engine__actor__ActorParam.gyml", lines[1]);
        Assert.Equal($"ownActorText({{ file: \"ActorMsg/Enemy.msbt\", label: \"{Named("SnowFang", Wolf)}_Name\", text: \"Snow Fang\" }});", lines[2]);
    }

    /// <summary>
    /// Longshot adds a value only a file's parent has, but cannot go into a parent's list or group. A path through the
    /// parent's name gives the copy a parent of its own.
    /// </summary>
    [Fact]
    public void WhatOnlyAParentSaysCanBeChangedToo()
    {
        var cub = OwnActorFacter.Read(_dump, Cub);
        Assert.Equal((24, 8, 2), (cub.Health, cub.Attack, cub.DropItems));
        Make("Pup", Cub, (OwnActorEdits.HealthKey, 60), (OwnActorEdits.AttackKey, 16), (OwnActorEdits.DropsKey, Rupee), (OwnActorEdits.DropCountKey, 3));
        string[] lines = [.. Module().Split('\n').Where(line => line.StartsWith("ownActor", StringComparison.Ordinal))];
        Assert.Empty(_warnings);
        Assert.Contains("Life: { \"LifeParameters/MaxLife\": 60 }", lines[1]);
        const string attack = "\"$parent/Components/gamebalance_AttackParam", items = "\"DropTableResourceList/0/$parent/SubTableList/0/Items/";
        Assert.Contains($"{attack}\": \"Work/GameBalance/AttackParam/{Wolf}.game__gamebalance__AttackParam.gyml\"", lines[0]);
        Assert.Contains($"{attack}/BaseAttackPower\": 16", lines[0]);
        Assert.Contains($"{attack}\": \"?GameBalance/AttackParam/{Named("PupBase", Cub)}.game__gamebalance__AttackParam.bgyml\"", lines[1]);
        Assert.Contains($"{items}0/DropCreateCount\": 3", lines[1]);
        Assert.Contains($"{items}1/DropProbability\": 0", lines[1]);
    }

    [Fact]
    public void TheNameOfAVariantsCopyIsItsOwn()
    {
        // The game's variant has the name of the enemy it is a variant of.
        Make("Ghost", Pale, (OwnActors.Name, "Ghost"));
        Assert.Contains($"rows: {{ ActorInfo: {{ \"ActorName\": \"{Named("Ghost", Pale)}\" }} }}", Module());
        // Without a name of its own it keeps that one, which Longshot leaves alone.
        OwnActors.Set(Project, "Ghost", OwnActors.Name, null);
        Assert.DoesNotContain("ActorName", Module());
    }

    [Fact]
    public void OneBodyInOtherColoursTakesTheirsAndAnotherBodyIsAModel()
    {
        Make("Snow", Wolf, (OwnActorEdits.LookKey, OwnActorEdits.LookNode(ActorLook.None with { Model = Pale })));
        Make("Odd", Wolf, (OwnActorEdits.LookKey, OwnActorEdits.LookNode(ActorLook.None with { Model = Girl })));
        string module = Module();
        Assert.Contains($"add: [{{ ref: \"ModelInfoRef\", from: \"{Pale}\" }}]", module);
        Assert.Contains($"model: ownActorModel(\"{Girl}\")", module);
        Assert.Contains("modelOf as ownActorModel", module);
    }

    [Fact]
    public void WhatCannotBeIsLeftOutAndSaid()
    {
        Make("Robin", Girl, (OwnActorEdits.HealthKey, 5), (OwnActorEdits.AttackKey, 5), (OwnActorEdits.DropsKey, Rupee), (OwnActorEdits.RightKey, Basket));
        Make("Fang", Wolf, (OwnActorEdits.DropsKey, "Item_Bow"), (OwnActors.Talk, "Lost"), (OwnActorEdits.HealthKey, 0));
        Make("Nobody", "Enemy_None");
        string module = Module(("Lost", "Test_Lost"));
        foreach (string left in new[] { "LifeParameters", "BaseAttackPower", "DropProbability", "holds:", "EventEntry", "Nobody" }) Assert.DoesNotContain(left, module);
        foreach (string said in new[]
                 {
                     "actors/Robin/actor.json: its health is left out", "actors/Robin/actor.json: its attack power is left out", "actors/Robin/actor.json: what it drops is left out",
                     "actors/Robin/actor.json: what it holds in its right hand is left out", "only chests give Item_Bow", "actors/Fang/actor.json: its conversation is left out",
                     "actors/Fang/actor.json: \"health\" is no whole number from 1 to 9999", "Your actor Nobody is left out, wherever you placed it: the game has no actor Enemy_None",
                 })
            Assert.True(_warnings.Exists(warning => warning.Contains(said, StringComparison.Ordinal)), $"{said}\n{string.Join('\n', _warnings)}");
    }

    [Fact]
    public void PlacementsGetTheirNamesOnceTheRestIsDone()
    {
        var additions = new Dictionary<string, List<LongshotPackage.PlacementAddition>>
        {
            ["Banc/A"] = [new(1, Wolf, [0, 0, 0], [0, 0, 0], [1, 1, 1]), new(2, Wolf, [0, 0, 0], [0, 0, 0], [1, 1, 1])],
        };
        OwnActorExport.Rename(additions, new Dictionary<ulong, OwnActor> { [2] = new("Fang", Wolf) }, Mod);
        Assert.Equal([Wolf, Named("Fang", Wolf)], additions["Banc/A"].Select(added => added.Gyaml));
    }

    [Fact]
    public void TheModsOwnManifestSaysTheIdTheNamesAreMadeOf()
    {
        byte[] own = "id = \"local/mine\"\n"u8.ToArray();
        Assert.Equal("local/mine", new ModManifest(Own: own, OwnRead: new OwnManifest(own)).IdOr(Mod));
        Assert.Equal(Mod, new ModManifest().IdOr(Mod));
    }

    /// <summary>Longshot's own check of the module: its engine runs the declarations and refuses what it cannot make.</summary>
    [LongshotFact]
    public void LongshotTakesTheModule()
    {
        Make("Robin", Girl, (OwnActors.Name, "Robin"), (OwnActors.Talk, "Lost"), (OwnActorEdits.RangeKey, 100));
        Make("SnowFang", Wolf, (OwnActors.Name, "Snow Fang"), (OwnActorEdits.HealthKey, 60), (OwnActorEdits.AttackKey, 16), (OwnActorEdits.DropsKey, Rupee),
            (OwnActorEdits.LookKey, OwnActorEdits.LookNode(ActorLook.None with { Model = Pale })));
        Make("Pup", Cub, (OwnActorEdits.HealthKey, 60), (OwnActorEdits.AttackKey, 16), (OwnActorEdits.DropsKey, Rupee));
        string source = ModScripts.Path(Project);
        Directory.CreateDirectory(source);
        File.WriteAllText(Path.Combine(source, "main.ts"), "import \"./content.ts\";\n");
        File.WriteAllBytes(Path.Combine(ModOverlay.Path(Project), LongshotManifest.Toml), LongshotManifest.New(LongshotManifest.Toml, Mod, "Test",
            new ModManifest(Entry: ModScripts.Entry, ScriptPermissions: ["content.add"])));
        File.WriteAllText(Path.Combine(source, "content.ts"), Module(("Lost", "Test_Lost")));
        var check = ScriptCheck.Run(LongshotFactAttribute.Program(), Project, Mod);
        Assert.True(check.Ran && check.Ok, string.Join("; ", check.Problems.Select(item => $"{item.File}:{item.Line} {item.Text}")));
        Assert.Empty(_warnings);
    }
}
