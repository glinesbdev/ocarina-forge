using System.Text;
using System.Text.Json;
using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

/// <summary>
/// The blocks that change any property the game has for an actor or the world: what an actor has (read from its pack),
/// the live actions, and the load-time changes written as patches of the actor's data files.
/// </summary>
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

        // Link's hearts: a set was run; a set to 0 needs a Longshot release with player.kill; an increase was not run.
        Assert.Equal(RowBadge.Proven, Blocks.BadgeOf(Of(map, Link("hearts", "set", "3"))));
        var zero = Of(map, Link("hearts", "set", "0"));
        Assert.Equal(RowBadge.Preview, Blocks.BadgeOf(zero));
        Assert.Contains(Blocks.Unconfirmed(zero), said => said.Contains("#3143"));
        Assert.Equal(RowBadge.Proven, Blocks.BadgeOf(Of(map, Link("hearts", "add", "1"))));
        Assert.Equal(RowBadge.Preview, Blocks.BadgeOf(Of(map, Link("rupees", "sub", "1"))));

        // An actor's health: 0 (a defeat) was run; another value, and hiding, were not.
        Assert.Equal(RowBadge.Proven, Blocks.BadgeOf(Of(map, Actor("health", "set", "0"))));
        Assert.Equal(RowBadge.Preview, Blocks.BadgeOf(Of(map, Actor("health", "set", "2"))));
        Assert.Equal(RowBadge.Preview, Blocks.BadgeOf(Of(map, Actor("shown", "off", ""))));
        // The least proven option decides: a proven row with one unconfirmed action is Preview, and says which.
        var mixed = Of(map, World("openForest"), Link("rupees", "add", "5")) with { Name = "Mixed" };
        Assert.Equal(RowBadge.Preview, Blocks.BadgeOf(mixed));
        Assert.Equal(["increase by Link's rupees: In Longshot's docs (writes.md); not run in a game yet."], Blocks.Unconfirmed(mixed));

        // The export names each complete rule that uses what is unconfirmed, and leaves out the proven and the incomplete.
        var proven = Of(map, World("openForest")) with { Name = "Open" };
        Blocks.Save(_project, [proven, mixed, door with { Name = "Door" }], [new DamageBlock("dealt", "Enemy_Keese", "", "2", "", "", "", "Hits")]);
        var warnings = new List<string>();
        Blocks.ExportWarnings(_project, warnings);
        string line = Assert.Single(warnings);
        Assert.Contains("\"Mixed\" (increase by Link's rupees)", line);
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
        Assert.Contains("changeActors(\"Enemy_Test\", \"sub\", 2);", code.Text);
        Assert.Contains("showActors(\"Npc_Town\", false);", code.Text);
        Assert.Contains("setWorld(\"openForest\", true);", code.Text);
        Assert.Contains("import actors from \"longshot/actors\";", code.Text);
        Assert.Contains("import world from \"longshot/world\";", code.Text);
        Assert.Contains("actors.list({ file, limit: 1024 })", code.Text);
        // A lethal hit not taken (an actor just made is not ready for it) is given again until it falls.
        Assert.Contains("function defeat(", code.Text);
        Assert.Contains("if (defeat(a, file)) defeated++; else refused++;", code.Text);
        Assert.Contains("did not fall after", code.Text);
        Assert.Equal("Enemy_Test.health -= 2", Blocks.CodeLine(hurt));
        Assert.Equal("Npc_Town.shown = false", Blocks.CodeLine(hide));
        Assert.Equal("world.openForest = true", Blocks.CodeLine(open));
        Assert.Equal(RowBadge.Preview, Blocks.BadgeOf(rows[0]));
        // A world state alone imports no actors.
        Assert.DoesNotContain("longshot/actors", Blocks.Compile([Of(new BlockTrigger("map", ""), open)]).Text);

        Assert.Contains(Blocks.ProblemsOf(Of(new BlockTrigger("map", ""), hurt with { Name = "bad name" })), item => item.Contains("actor's file"));
        Assert.Contains(Blocks.ProblemsOf(Of(new BlockTrigger("map", ""), hurt with { Number = "0" })), item => item.Contains("Health"));
        Assert.Contains(Blocks.ProblemsOf(Of(new BlockTrigger("map", ""), hurt with { Text = "speed" })), item => item.Contains("what of the actor"));
        Assert.Contains(Blocks.ProblemsOf(Of(new BlockTrigger("map", ""), hide with { Op = "add" })), item => item.Contains("how its shown changes"));
        Assert.Contains(Blocks.ProblemsOf(Of(new BlockTrigger("map", ""), open with { Name = "openSky" })), item => item.Contains("world's state"));
    }

    static string? Builder() => new[]
    {
        Environment.GetEnvironmentVariable("LONGSHOT_BUILDER"),
        @"C:\Users\gline\src\longshot-mod-api-next\target\x86_64-pc-windows-gnullvm\release\longshot-builder.exe",
    }.FirstOrDefault(path => !string.IsNullOrEmpty(path) && File.Exists(path));

    [Fact]
    public void TheLiveActionsPassLongshotsCheckAndChangeOnlyTheActorsOfTheirFileInTheFakeGame()
    {
        if (Builder() is not { } program) return;
        var rows = new List<BlockRow>
        {
            Of(new BlockTrigger("map", "test-field"), new BlockAction("actor", "health", "Enemy_Octorok", "2", "sub"),
                new BlockAction("actor", "health", "Enemy_Stalfos", "50", "set"), new BlockAction("actor", "shown", "Npc_Kokiri", "", "off"),
                new BlockAction("world", "", "openForest", "", "on"), new BlockAction("actor", "health", "Enemy_Keese", "0", "set"),
                new BlockAction("actor", "health", "Enemy_Tektite", "5", "sub"),
                new BlockAction("link", Name: "hearts", Number: "0", Op: "set")),
            // A rule for an actor the game makes later, as Link comes near: it waits for the actor, not the map.
            Of(new BlockTrigger("actor", "Enemy_Leever"), new BlockAction("actor", "health", "Enemy_Leever", "1", "set"), Blocks.Log("{file} {key}")),
        };
        string text = Blocks.Compile(rows).Text;
        Assert.Contains("actors.spawned.on((e) => {", text);
        Assert.Contains("}, { file: \"Enemy_Leever\" });", text);
        Assert.Contains("log.info(`${e.file} ${e.key}`);", text);
        Assert.Equal("When Enemy_Leever appears", Blocks.NameOf(rows[1]));
        Assert.Contains(Blocks.ProblemsOf(rows[1] with { When = new BlockTrigger("actor", "") }), item => item.Contains("Name the actor's file"));
        Assert.Contains("try { killed = kill.call(player); } catch { killed = null; }", Blocks.Compile(rows).Text);
        Assert.DoesNotContain("kill.call", Blocks.Compile([rows[1]]).Text);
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
                assert.ok(said.includes("Changed the health of 2 Enemy_Octorok."), JSON.stringify(said));
                assert.ok(said.includes("Changed the health of 1 Enemy_Leever."), JSON.stringify(said));
                // Set to 0 is a lethal hit through the game's damage path (actors.damage), never a write of the life. The fake
                // game has no damage path (has("actors.damage") is false), so the log says so and nothing is written.
                assert.equal(of("k1").length, 0, JSON.stringify(writes));
                assert.ok(game.logs.some((l) => l.text.includes("Cannot change Enemy_Keese") && l.text.includes("actors.damage")),
                  JSON.stringify(game.logs.map((l) => l.text)));
                // A decrease past 0 (2 - 5) is a defeat too, through the same damage path: never a write of the life.
                assert.equal(of("t1").length, 0, JSON.stringify(writes));
                assert.ok(game.logs.some((l) => l.text.includes("Cannot change Enemy_Tektite") && l.text.includes("actors.damage")),
                  JSON.stringify(game.logs.map((l) => l.text)));
                // Link's hearts set to 0: player.kill() where Longshot has it; this fake game has none, so the log says so and
                // the life of 0 is written (the game keeps him at a quarter heart).
                assert.ok(game.logs.some((l) => l.text.includes("Cannot change Link") && l.text.includes("player.kill")), JSON.stringify(game.logs.map((l) => l.text)));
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
