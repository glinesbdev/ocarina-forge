using System.Text;
using System.Text.Json;
using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

/// <summary>
/// The blocks that change any property the game has for an actor or the world: what an actor has (read from its pack),
/// the live actions, and the load-time changes written as patches of the actor's data files.
/// </summary>
[Trait("Area", "Blocks")]
public sealed class BlockPropertiesTests : IDisposable
{
    const string Enemy = "Enemy_Test", Weak = "Enemy_Test_Weak", Town = "Npc_Town", Rock = "Obj_Rock";
    const string LifeFile = "Life/LifeParameters/Enemy_Test.game__life__LifeParameters.bgyml";
    const string AttackFile = "GameBalance/AttackParam/Enemy_Test.game__gamebalance__AttackParam.bgyml";
    const string DamageFile = "Life/DamageParameters/Enemy_Test.game__life__DamageParameters.bgyml";
    const string SightFile = "Component/PerceptionReceiverParam/Enemy_Test.game__component__PerceptionReceiverParam.bgyml";

    readonly string _root = Path.Combine(Path.GetTempPath(), "forge-properties-" + Guid.NewGuid().ToString("N"));
    readonly string _dump, _project;

    public BlockPropertiesTests()
    {
        _dump = SyntheticDump.Write(Path.Combine(_root, "dump"));
        _project = Path.Combine(_root, "project");
        Directory.CreateDirectory(Path.Combine(_project, "mod"));
        static byte[] Byml(Dictionary<string, object?> root) => BymlWriter.Dump(root);
        var rates = new BymlHash32 { [Murmur3.Hash32("Arrow")] = 1f, [Murmur3.Hash32("Bomb")] = 2f, [0x12345678u] = 1f };
        var enemyFiles = new Dictionary<string, byte[]>
        {
            [$"Actor/{Enemy}.engine__actor__ActorParam.bgyml"] = Byml(new()
            {
                ["Components"] = new Dictionary<string, object?>
                {
                    ["LifeRef"] = "?Component/LifeParam/Enemy_Test.game__component__LifeParam.bgyml",
                    ["GameParameterTableRef"] = "Work/GameParameter/Enemy_Test.engine__actor__GameParameterTable.gyml",
                    ["PerceptionReceiverRef"] = "Work/" + SightFile[..^".bgyml".Length] + ".gyml",
                    ["ModelInfoRef"] = "Work/Component/ModelInfo/Enemy_Test.engine__component__ModelInfo.gyml",
                },
            }),
            // The life component names its files, and its parent says whether it starts invincible ("None": it does not).
            ["Component/LifeParam/Enemy_Test.game__component__LifeParam.bgyml"] = Byml(new()
            {
                ["$parent"] = "Work/Component/LifeParam/Default.game__component__LifeParam.gyml",
                ["LifeParameters"] = "Work/" + LifeFile[..^".bgyml".Length] + ".gyml",
                ["DamageParameters"] = "Work/" + DamageFile[..^".bgyml".Length] + ".gyml",
            }),
            ["Component/LifeParam/Default.game__component__LifeParam.bgyml"] = Byml(new() { ["InitInvincibilityType"] = new BymlU32(3069107721u) }),
            [LifeFile] = Byml(new() { ["MaxLife"] = 6, ["LifeGameDataSyncParam"] = "" }),
            [DamageFile] = Byml(new() { ["ExternalDamageParameters"] = new Dictionary<string, object?> { ["DamageRates"] = rates } }),
            ["GameParameter/Enemy_Test.engine__actor__GameParameterTable.bgyml"] = Byml(new()
            {
                ["Components"] = new Dictionary<string, object?> { ["gamebalance_AttackParam"] = "Work/" + AttackFile[..^".bgyml".Length] + ".gyml" },
            }),
            [AttackFile] = Byml(new() { ["BaseAttackPower"] = 3, ["BaseAttackPowerMeleeWeapon"] = 0 }),
            [SightFile] = Byml(new()
            {
                ["SightParam"] = new Dictionary<string, object?> { ["DiscoverHorizontalRange"] = 14f, ["AlertHorizontalRange"] = 12f },
                ["HearingParam"] = new Dictionary<string, object?> { ["Range"] = 30f },
            }),
        };
        Pack($"Pack/Actor/{Enemy}.pack", enemyFiles);
        // The weak one shares the attack file: a change of it reaches both.
        Pack($"Pack/Actor/{Weak}.pack", new Dictionary<string, byte[]>
        {
            [$"Actor/{Weak}.engine__actor__ActorParam.bgyml"] = Byml(new()
            {
                ["Components"] = new Dictionary<string, object?>
                {
                    ["GameParameterTableRef"] = "Work/GameParameter/Enemy_Test.engine__actor__GameParameterTable.gyml",
                },
            }),
            ["GameParameter/Enemy_Test.engine__actor__GameParameterTable.bgyml"] = enemyFiles["GameParameter/Enemy_Test.engine__actor__GameParameterTable.bgyml"],
            [AttackFile] = enemyFiles[AttackFile],
        });
        // A town character: its life component is the shared one of the resident pack, and it starts invincible.
        Pack($"Pack/Actor/{Town}.pack", new Dictionary<string, byte[]>
        {
            [$"Actor/{Town}.engine__actor__ActorParam.bgyml"] = Byml(new()
            {
                ["Components"] = new Dictionary<string, object?>
                {
                    ["LifeRef"] = "Work/Component/LifeParam/NpcCommon.game__component__LifeParam.gyml",
                    ["ModelInfoRef"] = "Work/Component/ModelInfo/Npc_Town.engine__component__ModelInfo.gyml",
                },
            }),
        });
        Pack("Pack/ResidentCommon.pack", new Dictionary<string, byte[]>
        {
            ["Component/LifeParam/NpcCommon.game__component__LifeParam.bgyml"] = Byml(new() { ["InitInvincibilityType"] = new BymlU32(438106750u) }),
        });
        Pack($"Pack/Actor/{Rock}.pack", new Dictionary<string, byte[]>
        {
            [$"Actor/{Rock}.engine__actor__ActorParam.bgyml"] = Byml(new() { ["Components"] = new Dictionary<string, object?>() }),
        });
        string table = Path.Combine(_dump, "romfs", "RSDB", "GameActorInfo.Product.111.rstbl.byml");
        Directory.CreateDirectory(Path.GetDirectoryName(table)!);
        File.WriteAllBytes(table, BymlWriter.Dump(new List<object?>
        {
            new Dictionary<string, object?> { ["__RowId"] = Enemy, ["MaxLife"] = 6 },
            new Dictionary<string, object?> { ["__RowId"] = Town, ["MaxLife"] = 100 },
        }));
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    void Pack(string path, Dictionary<string, byte[]> files)
    {
        string file = Path.Combine(_dump, "romfs", path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllBytes(file, SarcArchive.Pack(files));
    }

    [Fact]
    public void ARuleForAHitOnWhatCannotBeHurtNamesTheAnimationToWaitFor()
    {
        Pack("Pack/Actor/Obj_Target.pack", new() { ["AI/T.root.ainb"] = SyntheticAinb.Write("OneShotASPlay", "ASCommand", "Damage"), ["AI/bad.ainb"] = [1, 2] });
        var dump = DumpFolder.Open(_dump);
        Assert.Equal(["Damage"], PlayedAnimations.Of(dump, "Obj_Target"));
        Assert.Empty(PlayedAnimations.Of(dump, "Obj_None"));
        Assert.Equal(["Damage", "DamageRoar"], PlayedAnimations.OfAHit(["DamageRoar", "Wait", "Damage"]));

        var town = ActorFacter.Read(dump, Town);
        Assert.Contains("\"which animation\" is Damage", PlayedAnimations.NeverHurt(town, "hit", ["Damage", "Wait"]));
        Assert.DoesNotContain("which animation", PlayedAnimations.NeverHurt(town, "hit", ["Wait"]));
        Assert.DoesNotContain("which animation", PlayedAnimations.NeverHurt(town, "died", ["Damage"]));
        Assert.Contains("has no life to lose", PlayedAnimations.NeverHurt(ActorFacter.Read(dump, Rock), "hit", []));
        Assert.Null(PlayedAnimations.NeverHurt(ActorFacter.Read(dump, Enemy), "hit", ["Damage"]));
        Assert.Null(PlayedAnimations.NeverHurt(town, "blocks", ["Damage"]));
    }

    [Fact]
    public void AnActorHasOnlyWhatItsDataGivesItAndATownCharacterHasNoHealth()
    {
        var dump = DumpFolder.Open(_dump);
        var enemy = ActorFacter.Read(dump, Enemy);
        Assert.True(enemy.TakesDamage);
        Assert.Equal((6, 3, 14f, 30f), (enemy.MaxLife, enemy.AttackPower, enemy.Sight, enemy.Hearing));
        Assert.Equal((LifeFile, AttackFile, DamageFile, SightFile), (enemy.LifeFile, enemy.AttackFile, enemy.DamageFile, enemy.PerceptionFile));
        // Only the named weapons are offered; a key whose name is not known is not.
        Assert.Equal(new Dictionary<string, float> { ["Arrow"] = 1f, ["Bomb"] = 2f }, enemy.DamageRates);
        Assert.True(enemy.HasModel);
        foreach (string property in new[] { "health", "shown", "max-health", "attack", "sight", "hearing" })
            Assert.Null(BlockProperties.Missing(enemy, property));
        Assert.Null(BlockProperties.Missing(enemy, "damage-from", "Bomb"));
        Assert.Contains("no damage rate for Hookshot", BlockProperties.Missing(enemy, "damage-from", "Hookshot"));

        // The character's life component is found in the shared pack, and it starts invincible: no health at all.
        var town = ActorFacter.Read(dump, Town);
        Assert.True(town.HasLife);
        Assert.True(town.StartsInvincible);
        Assert.False(town.TakesDamage);
        Assert.Contains("starts invincible", BlockProperties.Missing(town, "health"));
        Assert.Contains("starts invincible", BlockProperties.Missing(town, "max-health"));
        Assert.Null(BlockProperties.Missing(town, "shown"));

        var rock = ActorFacter.Read(dump, Rock);
        Assert.Contains("no life component", BlockProperties.Missing(rock, "health"));
        Assert.Contains("no model", BlockProperties.Missing(rock, "shown"));
        Assert.Contains("no attack file", BlockProperties.Missing(rock, "attack"));
        Assert.Contains("no actor Nobody", BlockProperties.Missing(ActorFacter.Read(dump, "Nobody"), "health"));
    }

    [Fact]
    public void ALoadTimeChangeIsAPatchOfTheActorsFileAndTheBuildOutputNamesWhatItReaches()
    {
        Blocks.Save(_project, [], [],
        [
            new(Enemy, "max-health", "set", "10"), new(Enemy, "attack", "mul", "2"), new(Enemy, "sight", "add", "1"),
            new(Enemy, "damage-from", "set", "0", "Bomb"), new(Town, "max-health", "set", "4"), new(Enemy, "hearing", "set", "-3"),
        ]);
        var warnings = new List<string>();
        var copies = new List<GameCopy>();
        var files = BlockTunings.Collect(DumpFolder.Open(_dump), _project, warnings, copies).ToDictionary(file => file.Path, file => Ops(file.Data));

        Assert.Equal("set MaxLife 10", Assert.Single(files[$"patches/blocks/{LifeFile}.json"]));
        Assert.Equal("set BaseAttackPower 6", Assert.Single(files[$"patches/blocks/{AttackFile}.json"]));
        Assert.Equal(["set SightParam/AlertHorizontalRange 13.0", "set SightParam/DiscoverHorizontalRange 15.0"],
            files[$"patches/blocks/{SightFile}.json"].Order(StringComparer.Ordinal));
        Assert.Equal($"set ExternalDamageParameters/DamageRates/0x{Murmur3.Hash32("Bomb"):x8} 0.0", Assert.Single(files[$"patches/blocks/{DamageFile}.json"]));
        // The most health is in the game's actor table too: its row is patched beside the life file.
        Assert.Equal("set Enemy_Test MaxLife 10", Assert.Single(files["patches/blocks/RSDB/GameActorInfo.Product.111.rstbl.byml.json"]));
        Assert.Empty(copies);

        // The town character's change and an amount out of range are left out, with the reason.
        Assert.Contains(warnings, warning => warning.Contains("Npc_Town's most health") && warning.Contains("starts invincible"));
        Assert.Contains(warnings, warning => warning.Contains("hearing range") && warning.Contains("0 to 500"));
        // The build output says what changed, from what to what, and that the shared attack file reaches the weak one too.
        string said = Assert.Single(warnings, warning => warning.StartsWith("Blocks: load-time changes", StringComparison.Ordinal));
        Assert.Contains("MaxLife 6 → 10", said);
        Assert.Contains("BaseAttackPower 3 → 6", said);
        Assert.Contains("Bomb 2 → 0", said);
        Assert.Contains($"{AttackFile} is in 2 actors' packs ({Enemy}, {Weak})", said);
        Assert.DoesNotContain($"{LifeFile} is in", said);
    }

    static List<string> Ops(byte[] data)
    {
        using var document = JsonDocument.Parse(data);
        var root = document.RootElement;
        var list = root.TryGetProperty("ops", out var ops) ? ops : root.GetProperty("rows");
        return list.EnumerateArray().Select(op => string.Join(" ", new[]
        {
            op.GetProperty("op").GetString(), op.TryGetProperty("key", out var key) ? key.GetString() : null,
            op.GetProperty("path").GetString(), op.GetProperty("value").ToString(),
        }.Where(part => part is not null))).ToList();
    }

    [Fact]
    public void ALoadTimeChangeSaysWhatIsWrongAndIsKeptInTheFileAndInUndo()
    {
        Assert.Empty(BlockProperties.ProblemsOf(Blocks.NewTuning()));
        Assert.Contains(BlockProperties.ProblemsOf(new ActorTuning("", "attack", "set", "1")), item => item.Contains("Name the actor"));
        Assert.Contains(BlockProperties.ProblemsOf(new ActorTuning(Enemy, "health", "set", "1")), item => item.Contains("Choose what"));
        Assert.Contains(BlockProperties.ProblemsOf(new ActorTuning(Enemy, "damage-from", "add", "1", "Bomb")), item => item.Contains("cannot be changed that way"));
        Assert.Contains(BlockProperties.ProblemsOf(new ActorTuning(Enemy, "damage-from", "set", "1", "Laser")), item => item.Contains("Choose the weapon"));
        Assert.Contains(BlockProperties.ProblemsOf(new ActorTuning(Enemy, "attack", "set", "1.5")), item => item.Contains("whole number"));
        Assert.Contains(BlockProperties.ProblemsOf(new ActorTuning(Enemy, "attack", "mul", "200")), item => item.Contains("0 to 100"));
        Assert.Empty(BlockProperties.ProblemsOf(new ActorTuning(Enemy, "attack", "mul", "1.5")));
        Assert.Equal("From the game's start, Enemy_Test's damage taken from Bomb: set to 0",
            BlockProperties.Describe(new ActorTuning(Enemy, "damage-from", "set", "0", "Bomb")));

        ActorTuning[] tunings = [new(Enemy, "attack", "add", "2", Name: "Stronger")];
        Blocks.Save(_project, [], [], tunings);
        Assert.Equal(tunings, Blocks.Read(_project).AllTunings);
        // A save that does not name them keeps them, and undo's text carries them.
        Blocks.Save(_project, [Blocks.NewRow("Flag_A")], []);
        Assert.Equal(tunings, Blocks.Read(_project).AllTunings);
        Assert.Equal(tunings, Blocks.DeserializeTunings(Blocks.Serialize([], [], tunings)));
        Assert.Equal(Blocks.Format, Blocks.Read(_project).Format);
    }

    static BlockRow Of(BlockTrigger when, params BlockAction[] then) => new(when, new ValueCondition("any", "0"), [], [.. then]);

    [Fact]
    public void EachOptionHasItsOwnStatusTheDoorOfTimeIsLeftOutAndTheExportSaysWhatIsUnconfirmed()
    {
        var map = new BlockTrigger("map", "");
        BlockAction World(string id) => new("world", Name: id, Op: "on");
        BlockAction Link(string what, string op, string n) => new("link", Name: what, Number: n, Op: op);
        BlockAction Actor(string what, string op, string n) => new("actor", what, "Enemy_Octorok", n, op);

        // World states: one seen working, one a run showed failing (not offered, and a row with it is not complete), the rest not run.
        Assert.Equal(RowBadge.Proven, Blocks.BadgeOf(Of(map, World("openForest"))));
        var door = Of(map, World("openDoorOfTime"));
        Assert.Equal(RowBadge.Error, Blocks.BadgeOf(door));
        Assert.Contains(Blocks.ProblemsOf(door), problem => problem.Contains("is left out") && problem.Contains("stays shut"));
        Assert.DoesNotContain(BlockProperties.OfferedWorldStates, state => state.Id == "openDoorOfTime");
        Assert.Equal(BlockProperties.WorldStates.Length - 1, BlockProperties.OfferedWorldStates.Length);
        var gate = Of(map, World("kakarikoGate"));
        Assert.Equal(RowBadge.Preview, Blocks.BadgeOf(gate));
        Assert.Contains(Blocks.Unconfirmed(gate), said => said.StartsWith("the world: the Kakariko guard", StringComparison.Ordinal));
        Assert.EndsWith("(not run in a game yet)", BlockProperties.World("kakarikoGate")!.Listed);
        Assert.Equal("the Kokiri Forest's exit is open", BlockProperties.World("openForest")!.Listed);

        // Link's hearts: a set was run, a set to 0 too (with v4.0.0's player.kill), and an increase.
        Assert.Equal(RowBadge.Proven, Blocks.BadgeOf(Of(map, Link("hearts", "set", "3"))));
        var zero = Of(map, Link("hearts", "set", "0"));
        Assert.Equal(RowBadge.Proven, Blocks.BadgeOf(zero));
        Assert.Contains("#3143", Blocks.StatusesOf(zero).First(item => item.What == "set Link's hearts to 0").Note);
        Assert.Equal(RowBadge.Proven, Blocks.BadgeOf(Of(map, Link("hearts", "add", "1"))));
        Assert.Equal(RowBadge.Proven, Blocks.BadgeOf(Of(map, Link("rupees", "sub", "1"))));

        // An actor's health: 0 (a defeat) was run; another value, and hiding, were not.
        Assert.Equal(RowBadge.Proven, Blocks.BadgeOf(Of(map, Actor("health", "set", "0"))));
        Assert.Equal(RowBadge.Preview, Blocks.BadgeOf(Of(map, Actor("health", "set", "2"))));
        Assert.Equal(RowBadge.Preview, Blocks.BadgeOf(Of(map, Actor("shown", "off", ""))));
        // The least proven option decides: a proven row with one unconfirmed action is Preview, and says which.
        var mixed = Of(map, World("openForest"), Actor("shown", "off", "")) with { Name = "Mixed" };
        Assert.Equal(RowBadge.Preview, Blocks.BadgeOf(mixed));
        Assert.Equal("change an actor's shown", Assert.Single(Blocks.Unconfirmed(mixed)).Split(':')[0]);

        // The export names each complete rule that uses what is unconfirmed, and leaves out the proven and the incomplete.
        var proven = Of(map, World("openForest")) with { Name = "Open" };
        Blocks.Save(_project, [proven, mixed, door with { Name = "Door" }], [new DamageBlock("dealt", "Enemy_Keese", "", "2", "", "", "", "Hits")]);
        var warnings = new List<string>();
        Blocks.ExportWarnings(_project, warnings);
        string line = Assert.Single(warnings);
        Assert.Contains("\"Mixed\" (change an actor's shown)", line);
        Assert.Contains("\"Hits\" (only hits to Enemy_Keese)", line);
        Assert.DoesNotContain("Open", line);
        Assert.DoesNotContain("Door", line);
    }

    [Fact]
    public void AnActorsHealthOrShownAndAWorldStateAreLiveActions()
    {
        var hurt = new BlockAction("actor", "health", Enemy, "2", "sub");
        var hide = new BlockAction("actor", "shown", Town, "", "off");
        var open = new BlockAction("world", "", "openForest", "", "on");
        var rows = new List<BlockRow> { Of(new BlockTrigger("map", "KokiriForest_Child"), hurt, hide, open) };
        var code = Blocks.Compile(rows);
        Assert.All(code.Problems, list => Assert.Empty(list));
        Assert.Contains("changeActors(\"every Enemy_Test here\", () => actors.list({ file: \"Enemy_Test\", limit: 1024 }), \"sub\", 2);", code.Whole());
        Assert.Contains("showActors(\"every Npc_Town here\", () => actors.list({ file: \"Npc_Town\", limit: 1024 }), false);", code.Whole());
        Assert.Contains("setWorld(\"openForest\", true);", code.Whole());
        Assert.Contains("import actors from \"longshot/actors\";", code.Whole());
        Assert.Contains("import world from \"longshot/world\";", code.Whole());
        Assert.Contains("for (const a of list())", code.Whole());
        Assert.Contains("type Actors = ReturnType<typeof actors.list>;", code.Whole());
        // Every actor of a file needs no helper to find them: neither the key nor the near one is written.
        Assert.DoesNotContain("function actorsByKey", code.Whole());
        Assert.DoesNotContain("function actorsNear", code.Whole());
        // A lethal hit not taken (an actor just made is not ready for it) is given again until it falls.
        Assert.Contains("function defeat(", code.Whole());
        Assert.Contains("if (defeat(a, file)) defeated++; else refused++;", code.Whole());
        Assert.Contains("did not fall after", code.Whole());
        Assert.Equal(RowBadge.Preview, Blocks.BadgeOf(rows[0]));
        // A world state alone imports no actors.
        Assert.DoesNotContain("longshot/actors", Blocks.Compile([Of(new BlockTrigger("map", ""), open)]).Whole());

        Assert.Contains(Blocks.ProblemsOf(Of(new BlockTrigger("map", ""), hurt with { Name = "bad name" })), item => item.Contains("actor's file"));
        Assert.Contains(Blocks.ProblemsOf(Of(new BlockTrigger("map", ""), hurt with { Number = "0" })), item => item.Contains("Health"));
        Assert.Contains(Blocks.ProblemsOf(Of(new BlockTrigger("map", ""), hurt with { Text = "speed" })), item => item.Contains("what of the actor"));
        Assert.Contains(Blocks.ProblemsOf(Of(new BlockTrigger("map", ""), hide with { Op = "add" })), item => item.Contains("how its shown changes"));
        Assert.Contains(Blocks.ProblemsOf(Of(new BlockTrigger("map", ""), open with { Name = "openSky" })), item => item.Contains("world's state"));
    }

    /// <summary>
    /// Which actors an actor change changes: every one of a file (as before), the event's own actor, who dealt the hit, the
    /// one of a file nearest Link, or each within some metres of him. A target fits only the triggers that have it; each
    /// was seen in a game run (Proven).
    /// </summary>
    [Fact]
    public void AnActorChangeCanTakeTheEventsActorWhoDealtItTheNearestOrThoseNearLink()
    {
        Assert.Equal(["every", "event", "nearest", "near"], Blocks.TargetsFor("died"));
        Assert.Equal(["every", "event", "dealer", "nearest", "near"], Blocks.TargetsFor("blocks"));
        Assert.Equal(["every", "dealer", "nearest", "near"], Blocks.TargetsFor("link-hit"));
        Assert.Equal(["every", "nearest", "near"], Blocks.TargetsFor("map"));

        // When a Wolfos blocks a hit: take 5 of its own health, and 3 of who dealt it (never Link: the helper leaves him out).
        var own = new BlockAction("actor", "health", "", "5", "sub", Which: "event");
        var dealer = new BlockAction("actor", "health", "", "3", "sub", Which: "dealer");
        var blocks = Of(new BlockTrigger("blocks", "Enemy_Wolfos"), own, dealer);
        Assert.Empty(Blocks.ProblemsOf(blocks));
        Assert.Contains("decrease the health of the event's actor by 5", Blocks.Describe(blocks));
        Assert.Contains("decrease the health of who dealt the hit by 3", Blocks.Describe(blocks));
        string code = Blocks.Compile([blocks]).Whole();
        Assert.Contains(", () => actorsByKey(e.key, \"\"), \"sub\", 5);", code);
        Assert.Contains("changeActors(\"who dealt the hit\", () => actorsByKey(e.ownerKey ?? e.sourceKey, \"\"), \"sub\", 3);", code);
        // (the label is a JSON string, its apostrophe written as an escape: the same text at run time)
        Assert.Contains("changeActors(\"the event", code);
        Assert.Contains("function actorsByKey(", code);
        Assert.Contains("a.type !== \"Player\"", code);
        Assert.DoesNotContain("function actorsNear", code);
        Assert.DoesNotContain("import player", code);
        Assert.Equal(RowBadge.Proven, Blocks.BadgeOf(blocks));
        Assert.Contains(Blocks.StatusesOf(blocks), item => item.What == "change the event's actor" && item.Status == BlockStatus.Proven);
        // A file given to the event's actor only lets that file be changed; a bad one is a problem.
        Assert.Contains("the event's actor (only Enemy_Wolfos)", Blocks.TargetWords(own with { Name = "Enemy_Wolfos" }));
        Assert.Contains(Blocks.ProblemsOf(Of(new BlockTrigger("blocks", ""), own with { Name = "Enemy Wolfos" })), item => item.Contains("letters, digits and _"));
        // The event's actor comes with an actor event, not with a map or Link's own hit.
        Assert.Contains(Blocks.ProblemsOf(Of(new BlockTrigger("map", ""), own)), item => item.Contains("comes with another trigger"));
        Assert.Contains(Blocks.ProblemsOf(Of(new BlockTrigger("link-hit", ""), own)), item => item.Contains("comes with another trigger"));
        Assert.Empty(Blocks.ProblemsOf(Of(new BlockTrigger("link-hit", ""), dealer)));

        // The nearest Octorok to Link, and each Keese within 3 metres: a file is needed, and a distance for "near".
        var nearest = new BlockAction("actor", "health", "Enemy_Octorok", "1", "sub", Which: "nearest");
        var near = new BlockAction("actor", "shown", "Enemy_Keese", "", "off", Which: "near", Within: "3");
        var map = Of(new BlockTrigger("map", ""), nearest, near);
        Assert.Empty(Blocks.ProblemsOf(map));
        Assert.Contains("decrease the health of the Enemy_Octorok nearest Link by 1", Blocks.Describe(map));
        Assert.Contains("hide each Enemy_Keese within 3 metres of Link", Blocks.Describe(map));
        string nearCode = Blocks.Compile([map]).Whole();
        Assert.Contains("() => actorsNear(\"Enemy_Octorok\", 1000, true)", nearCode);
        Assert.Contains("() => actorsNear(\"Enemy_Keese\", 3, false)", nearCode);
        Assert.Contains("function actorsNear(", nearCode);
        Assert.Contains("import player from \"longshot/player\";", nearCode);
        Assert.Contains(Blocks.ProblemsOf(Of(new BlockTrigger("map", ""), nearest with { Name = "" })), item => item.Contains("the actor's file"));
        Assert.Contains(Blocks.ProblemsOf(Of(new BlockTrigger("map", ""), near with { Within = "" })), item => item.Contains("Metres"));
        Assert.Contains(Blocks.ProblemsOf(Of(new BlockTrigger("map", ""), near with { Within = "5000" })), item => item.Contains("from 0.5 to 1000"));

        // Every actor of a file reads and compiles as it always did, and an older file (no Which) is every.
        var every = new BlockAction("actor", "health", "Enemy_Octorok", "1", "sub");
        Assert.Equal("every Enemy_Octorok here", Blocks.TargetWords(every));
        Assert.Null(Blocks.TargetStatus(every));
        Assert.Equal(RowBadge.Proven, Blocks.BadgeOf(Of(new BlockTrigger("map", ""), every)));
    }

    /// <summary>The targets in Longshot's fake game: only the nearest Octorok, only the Keese within 3 metres, and the event's
    /// own Leever (not the one already there) change; the code passes Longshot's check.</summary>
    [LongshotFact]
    public void TheTargetsChangeOnlyTheirActorsInTheFakeGame()
    {
        string program = LongshotFactAttribute.Program();
        var rows = new List<BlockRow>
        {
            Of(new BlockTrigger("map", "test-field"),
                new BlockAction("actor", "health", "Enemy_Octorok", "1", "sub", Which: "nearest"),
                new BlockAction("actor", "health", "Enemy_Keese", "1", "sub", Which: "near", Within: "3")),
            Of(new BlockTrigger("actor", "Enemy_Leever"), new BlockAction("actor", "health", "", "1", "sub", Which: "event")),
        };
        Blocks.Save(_project, rows, []);
        var result = ScriptCheck.Run(program, _project, "local/test");
        Assert.True(result.Ran && result.Ok, string.Join("; ", result.Problems.Select(item => $"{item.File}:{item.Line} {item.Text}")));

        string mod = Path.Combine(_project, "fake-targets");
        Directory.CreateDirectory(Path.Combine(mod, "src"));
        Directory.CreateDirectory(Path.Combine(mod, "test"));
        foreach (string file in Directory.EnumerateFiles(ModScripts.Path(_project)))
            File.Copy(file, Path.Combine(mod, "src", Path.GetFileName(file)));
        File.WriteAllBytes(Path.Combine(mod, LongshotManifest.Toml), LongshotManifest.New(LongshotManifest.Toml, "local/test", "Test",
            new ModManifest(Entry: ModScripts.Entry, ScriptPermissions: ModScripts.Permissions(_project))));
        File.WriteAllText(Path.Combine(mod, "test", "targets.test.ts"), """
            export default {
              "targets": { fake: true, run: async (game, assert) => {
                game.setPlayer({ life: 12, maxLife: 12, position: { x: 0, y: 0, z: 0 } });
                game.setActor("o1", { type: "Enemy_Octorok", file: "Enemy_Octorok", life: 4, maxLife: 4, position: { x: 1, y: 0, z: 0 } });
                game.setActor("o2", { type: "Enemy_Octorok", file: "Enemy_Octorok", life: 4, maxLife: 4, position: { x: 5, y: 0, z: 0 } });
                game.setActor("k1", { type: "Enemy_Keese", file: "Enemy_Keese", life: 3, maxLife: 3, position: { x: 2, y: 0, z: 0 } });
                game.setActor("k2", { type: "Enemy_Keese", file: "Enemy_Keese", life: 3, maxLife: 3, position: { x: 10, y: 0, z: 0 } });
                game.setActor("l1", { type: "Enemy_Leever", file: "Enemy_Leever", life: 5, maxLife: 5, position: { x: 20, y: 0, z: 0 } });
                await game.frames(2);
                game.enterMap("test-field");
                await game.frames(10);
                const of = (key) => game.actorWrites.filter((w) => w.key === key);
                const all = () => JSON.stringify(game.actorWrites);
                assert.equal(of("o1").at(-1)?.life, 3, all());
                assert.equal(of("o2").length, 0, all());
                assert.equal(of("k1").at(-1)?.life, 2, all());
                assert.equal(of("k2").length, 0, all());
                // A second Leever appears: the rule changes it, and not the first one.
                const before = of("l1").length;
                game.setActor("l2", { type: "Enemy_Leever", file: "Enemy_Leever", life: 5, maxLife: 5, position: { x: 21, y: 0, z: 0 } });
                await game.frames(10);
                assert.equal(of("l2").at(-1)?.life, 4, all());
                assert.equal(of("l1").length, before, all());
              } },
            };
            """);
        var start = new System.Diagnostics.ProcessStartInfo(program) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (string argument in new[] { "mod", "test", mod }) start.ArgumentList.Add(argument);
        start.Environment["LONGSHOT_CACHE"] = Path.Combine(_project, "fake-cache");
        using var process = System.Diagnostics.Process.Start(start)!;
        var errors = process.StandardError.ReadToEndAsync();
        string output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        Assert.True(process.ExitCode == 0, output + errors.Result);
    }

    [LongshotFact]
    public void TheLiveActionsPassLongshotsCheckAndChangeOnlyTheActorsOfTheirFileInTheFakeGame()
    {
        string program = LongshotFactAttribute.Program();
        var rows = new List<BlockRow>
        {
            Of(new BlockTrigger("map", "test-field"), new BlockAction("actor", "health", "Enemy_Octorok", "2", "sub"),
                new BlockAction("actor", "health", "Enemy_Stalfos", "50", "set"), new BlockAction("actor", "shown", "Npc_Kokiri", "", "off"),
                new BlockAction("world", "", "openForest", "", "on"), new BlockAction("actor", "health", "Enemy_Keese", "0", "set"),
                new BlockAction("actor", "health", "Enemy_Tektite", "5", "sub"),
                new BlockAction("link", Name: "hearts", Number: "0", Op: "set")),
            // A rule for an actor the game makes later, as Link comes near: it waits for the actor, not the map.
            Of(new BlockTrigger("actor", "Enemy_Leever"), new BlockAction("actor", "health", "Enemy_Leever", "1", "set"), Blocks.Log("{actor:file} {actor:key}")),
        };
        string text = Blocks.Compile(rows).Whole();
        Assert.Contains("actors.spawned.on((e) => {", text);
        Assert.Contains("}, { file: \"Enemy_Leever\" });", text);
        Assert.Contains("log.info(`${e.file} ${e.key}`);", text);
        Assert.Equal("When Enemy_Leever appears", Blocks.NameOf(rows[1]));
        Assert.Contains(Blocks.ProblemsOf(rows[1] with { When = new BlockTrigger("actor", "") }), item => item.Contains("Name the actor's file"));
        Assert.Contains("try { killed = kill.call(player); } catch { killed = null; }", Blocks.Compile(rows).Whole());
        Assert.DoesNotContain("kill.call", Blocks.Compile([rows[1]]).Whole());
        Blocks.Save(_project, rows, []);
        var result = ScriptCheck.Run(program, _project, "local/test");
        Assert.True(result.Ran && result.Ok, string.Join("; ", result.Problems.Select(item => $"{item.File}:{item.Line} {item.Text}")));
        Assert.Contains("actors.write", ModScripts.Permissions(_project));
        Assert.Contains("state.write", ModScripts.Permissions(_project));

        // The fake game: two Octoroks (a decrease of 2: 3 to 1, 4 to 2), a Tektite (a decrease past 0 is a defeat), a Stalfos (a set stops at its most), a character
        // hidden, and an Octorok of another file left alone. (The world's state is the fake game's to refuse.)
        string mod = Path.Combine(_project, "fake");
        Directory.CreateDirectory(Path.Combine(mod, "src"));
        Directory.CreateDirectory(Path.Combine(mod, "test"));
        foreach (string file in Directory.EnumerateFiles(ModScripts.Path(_project)))
            File.Copy(file, Path.Combine(mod, "src", Path.GetFileName(file)));
        File.WriteAllBytes(Path.Combine(mod, LongshotManifest.Toml), LongshotManifest.New(LongshotManifest.Toml, "local/test", "Test",
            new ModManifest(Entry: ModScripts.Entry, ScriptPermissions: ModScripts.Permissions(_project))));
        File.WriteAllText(Path.Combine(mod, "test", "blocks.test.ts"), """
            import player from "longshot/player";
            export default {
              "actors": { fake: true, run: async (game, assert) => {
                game.setPlayer({ life: 12, maxLife: 12, position: { x: 0, y: 0, z: 0 } });
                game.setActor("o1", { type: "Enemy_Octorok", file: "Enemy_Octorok", life: 3, maxLife: 4, position: { x: 1, y: 0, z: 0 } });
                game.setActor("o2", { type: "Enemy_Octorok", file: "Enemy_Octorok", life: 4, maxLife: 4, position: { x: 2, y: 0, z: 0 } });
                game.setActor("o3", { type: "Enemy_Octorok", file: "Enemy_Octorok_Rock", life: 4, maxLife: 4, position: { x: 3, y: 0, z: 0 } });
                game.setActor("s1", { type: "Enemy_Stalfos", file: "Enemy_Stalfos", life: 5, maxLife: 18, position: { x: 4, y: 0, z: 0 } });
                game.setActor("n1", { type: "NpcCommon", file: "Npc_Kokiri", position: { x: 5, y: 0, z: 0 }, visible: true });
                game.setActor("k1", { type: "Enemy_Keese", file: "Enemy_Keese", life: 2, maxLife: 2, position: { x: 6, y: 0, z: 0 } });
                game.setActor("t1", { type: "Enemy_Tektite", file: "Enemy_Tektite", life: 2, maxLife: 2, position: { x: 8, y: 0, z: 0 } });
                await game.frames(2);
                game.enterMap("test-field");
                await game.frames(10);
                const writes = game.actorWrites;
                const of = (key) => writes.filter((w) => w.key === key);
                assert.equal(of("o1").at(-1)?.life, 1, JSON.stringify(writes));
                assert.equal(of("o2").at(-1)?.life, 2, JSON.stringify(writes));
                assert.equal(of("s1").at(-1)?.life, 18, JSON.stringify(writes));
                assert.equal(of("o3").length, 0, JSON.stringify(writes));
                assert.equal(of("n1").at(-1)?.visible, false, JSON.stringify(writes));
                // The Leever is made after the map: the rule hears it appear and changes it.
                game.setActor("l1", { type: "Enemy_Leever", file: "Enemy_Leever", life: 5, maxLife: 5, position: { x: 7, y: 0, z: 0 } });
                await game.frames(10);
                assert.equal(game.actorWrites.filter((w) => w.key === "l1").at(-1)?.life, 1, JSON.stringify(game.actorWrites));
                // Every run of the change says what it did.
                const said = game.logs.map((l) => l.text);
                assert.ok(said.includes("Changed the health of 2: every Enemy_Octorok here."), JSON.stringify(said));
                assert.ok(said.includes("Changed the health of 1: every Enemy_Leever here."), JSON.stringify(said));
                // Set to 0 is a lethal hit through the game's damage path (actors.damage), never a write of the life.
                assert.equal(JSON.stringify(of("k1")), JSON.stringify([{ key: "k1", damage: 65535 }]), JSON.stringify(writes));
                // A decrease past 0 (2 - 5) is a defeat too, through the same damage path.
                assert.equal(JSON.stringify(of("t1")), JSON.stringify([{ key: "t1", damage: 65535 }]), JSON.stringify(writes));
                // Link's hearts set to 0: player.kill(), so the life is not written and no warning says it had to be.
                assert.ok(!game.logs.some((l) => l.text.includes("Cannot change Link") || l.text.includes("Link was not defeated")),
                  JSON.stringify(game.logs.map((l) => l.text)));
                assert.equal(player.state()?.life, 0);
              } },
            };
            """);
        var start = new System.Diagnostics.ProcessStartInfo(program) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (string argument in new[] { "mod", "test", mod }) start.ArgumentList.Add(argument);
        start.Environment["LONGSHOT_CACHE"] = Path.Combine(_project, "fake-cache");
        using var process = System.Diagnostics.Process.Start(start)!;
        var errors = process.StandardError.ReadToEndAsync();
        string output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        Assert.True(process.ExitCode == 0, output + errors.Result);
    }
}
