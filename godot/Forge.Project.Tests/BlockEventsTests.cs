using OcarinaForge.Project;
using Xunit;

namespace OcarinaForge.Project.Tests;

/// <summary>The catalog of events: every trigger, its holes, and conditions on what it brings.</summary>
public sealed class BlockEventsTests : IDisposable
{
    readonly string _root = Path.Combine(Path.GetTempPath(), "forge-events-" + Guid.NewGuid().ToString("N"));
    readonly string _project;

    public BlockEventsTests()
    {
        _project = Path.Combine(_root, "project");
        Directory.CreateDirectory(Path.Combine(_project, "mod"));
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch (IOException) { }
    }

    static BlockRow Of(BlockTrigger when, params BlockAction[] then) => new(when, new ValueCondition("any", "0"), [], [.. then]);

    [Fact]
    public void EveryTriggerComesFromTheCatalogAndANewRuleOfEachIsComplete()
    {
        Assert.Equal(["flag", "map", "item", "equipment", "actor", "hit", "link-hit", "blocks", "link-blocks", "died", "function"], Blocks.TriggerKinds.Select(item => item.Kind));
        Assert.Equal(Blocks.Triggers, BlockEvents.All.Select(item => item.Block));
        foreach (var when in BlockEvents.All)
        {
            string arg = when.Arg switch { "flag" => "Shop_Flag", "actor" => "Enemy_Octorok", "function" => "heal Link", _ => "" };
            var row = Blocks.NewRow(when.Kind, arg, null);
            Assert.Empty(Blocks.ProblemsOf(row));
            Assert.All(System.Text.RegularExpressions.Regex.Matches(row.Then[0].Text, @"\{(\w+)\}"),
                hole => Assert.Contains(hole.Groups[1].Value, when.Holes));
        }
        Assert.Equal("When Enemy_Octorok is hit", Blocks.NameOf(Blocks.NewRow("hit", "Enemy_Octorok", null)));
        Assert.Equal("When an actor is hit", Blocks.NameOf(Blocks.NewRow("hit", "", null)));
        Assert.Equal("When Link is hit", Blocks.NameOf(Blocks.NewRow("link-hit", "", null)));
        Assert.Equal("When an actor is defeated", Blocks.NameOf(Blocks.NewRow("died", "", null)));
        // The triggers that were there keep their titles.
        Assert.Equal("When KokiriForest_Child loads", Blocks.NameOf(Blocks.NewRow("map", "KokiriForest_Child", null)));
        Assert.Equal("Shop_Flag", Blocks.NameOf(Blocks.NewRow("flag", "Shop_Flag", null)));
        Assert.Equal("New rule", Blocks.NameOf(Blocks.NewRow("flag", "", null)));
        // An actor's hit and Link's were run in a game (2026-12-04), a defeat too (2026-12-07); not all a hit brings.
        Assert.All(new[] { Blocks.ActorHit, Blocks.LinkHit, Blocks.ActorDefeated }, kind => Assert.Equal(BlockStatus.Proven, kind.Status));
        // What a hit brings, each on its own: its size, what hit, who dealt it, whose hit and what it was hit with were seen (the
        // last two with a Longshot with #3231, 2026-12-07); the life it left was not.
        var hit = Blocks.NewRow("hit", "Enemy_Tektite_Blue", null);
        Assert.Equal(["the log's {life}"], Blocks.StatusesOf(hit).Where(item => item.Status != BlockStatus.Proven).Select(item => item.What));
        Assert.Equal(RowBadge.Proven, Blocks.BadgeOf(hit with { Then = [BlockValues.Change("hearts", "", "sub", "1")] }));
        Assert.Equal(RowBadge.Proven, Blocks.BadgeOf(hit with { Then = [BlockValues.Change("hearts", "", "sub", "1")], And = [new BlockCondition("event.owner", "", "eq", "Player")] }));
        Assert.Equal(RowBadge.Preview, Blocks.BadgeOf(hit with { Then = [BlockValues.Change("hearts", "", "sub", "1")], And = [new BlockCondition("event.life", "", "eq", "0")] }));
        var whose = hit with { Then = [BlockValues.Change("hearts", "", "sub", "1")], And = [new BlockCondition("event.kind", "", "eq", "player")] };
        Assert.Equal(RowBadge.Proven, Blocks.BadgeOf(whose));
        Assert.Contains(Blocks.SubjectsFor("hit"), item => item.Id == "event.kind");
        Assert.Contains(Blocks.SubjectsFor("link-hit"), item => item.Id == "event.with");
    }

    [Fact]
    public void LinksSwordShieldAndTunicAreTestedByNameAndTheirChangesAreHeard()
    {
        var blocked = Blocks.NewRow("link-blocks", "", null) with
        {
            And = [new BlockCondition("shield", "", "eq", "Weapon_Shield_Mirror"), new BlockCondition("tunic", "", "ne", "none")],
            Then = [Blocks.Log("blocked with {shield}, {sword} in hand")],
        };
        Assert.Empty(Blocks.ProblemsOf(blocked));
        Assert.Equal(RowBadge.Preview, Blocks.BadgeOf(blocked));
        Assert.Contains("if Link's shield is Weapon_Shield_Mirror and Link's tunic is not none", Blocks.Describe(blocked));
        string text = Blocks.Compile([blocked]).Whole();
        Assert.Contains("import { flags } from \"longshot/game\";", text);
        Assert.Contains("if (worn(\"Shield\") === \"Weapon_Shield_Mirror\" && worn(\"Armor\") !== \"none\") {", text);
        Assert.Contains("`blocked with ${worn(\"Shield\")}, ${worn(\"Weapon\")} in hand`", text);
        Assert.DoesNotContain("function worn", Blocks.Compile([Blocks.NewRow("map", "", null)]).Whole());

        var change = Blocks.NewRow("equipment", "Weapon_Shield_Hylian", null) with
        {
            And = [new BlockCondition("event.slot", "", "eq", "shield"), new BlockCondition("event.was", "", "eq", "none")],
        };
        Assert.Empty(Blocks.ProblemsOf(change));
        Assert.Equal("When Link's equipment changes to Weapon_Shield_Hylian", Blocks.NameOf(change));
        text = Blocks.Compile([change]).Whole();
        Assert.Contains("items.equipmentChanged.on((e) => {", text);
        Assert.Contains("(e.item ?? \"none\") === \"Weapon_Shield_Hylian\" && e.slot === \"shield\" && (e.was ?? \"none\") === \"none\"", text);
        Assert.Equal(["items.read"], ModScripts.Detect(text));
        Assert.Equal("items.read", BlockEvents.AnyField("event.slot")!.Read.Permission);
        Assert.Equal("actors.read", BlockEvents.AnyField("event.amount")!.Read.Permission);

        // A mod's own copy has a name of its own, so any name goes; but not another slot's, nor none at all.
        string Say(string subject, string value) => string.Join(" ", Blocks.ProblemsOf(new BlockCondition(subject, "", "eq", value)));
        Assert.Empty(Say("shield", "Weapon_Mforge_Shield"));
        Assert.Contains("the Hylian Shield, which is never Link's sword", Say("sword", "Weapon_Shield_Hylian"));
        Assert.Contains("name the tunic, such as Armor_Adult_Goron, or none", Say("tunic", ""));
        foreach (string subject in new[] { "sword", "shield", "tunic" }) Assert.Empty(Blocks.ProblemsOf(Blocks.NewTest(subject)));
        Assert.Equal(["Weapon_Shield_Deku", "Weapon_Shield_Hylian", "Weapon_Shield_Mirror", "none"], BlockValues.EquipmentFor("shield")!.Select(item => item.Name));
        Assert.Equal(BlockValues.Equipment.Length + 1, BlockValues.EquipmentFor("event.now")!.Length);
        Assert.Null(BlockValues.EquipmentFor("map"));
        // The event's tests go with it when the trigger changes; Link's own stay.
        var moved = Blocks.WithTrigger(change with { And = [.. change.And, new BlockCondition("shield", "", "eq", "none")] }, "map");
        Assert.Equal(["shield"], moved.And.Select(test => test.Subject));
    }

    [Fact]
    public void WhatLinkBlockedWithIsOneConditionForAShieldOrNayrusLove()
    {
        // Only a flag and an item are named beside the choice: what Link wears is named after "is", in one box.
        Assert.Equal(["flag", "item"], Blocks.Subjects.Where(subject => subject.Arg.Length > 0).Select(subject => subject.Id).Order());
        BlockRow With(string value, string kind = "link-blocks") => Blocks.NewRow(kind, "", null) with
            { And = [new BlockCondition("event.blocker", "", "eq", value)], Then = [Blocks.Log("yes")] };
        Assert.Empty(Blocks.ProblemsOf(With("Weapon_Shield_Mirror")));
        Assert.Empty(Blocks.ProblemsOf(With("nayrusLove")));
        Assert.Empty(Blocks.ProblemsOf(With("Weapon_Mforge_Shield")));
        Assert.Contains(Blocks.ProblemsOf(With("Weapon_Sword_Master")), item => item.Contains("which is no shield"));
        Assert.Contains(Blocks.ProblemsOf(With("")), item => item.Contains("what he blocked with"));
        // Only Link's own block has it: an enemy's guard has no shield to name.
        Assert.Contains(Blocks.ProblemsOf(With("nayrusLove", "blocks")), item => item.Contains("comes with another trigger"));
        Assert.Equal(["Weapon_Shield_Deku", "Weapon_Shield_Hylian", "Weapon_Shield_Mirror", "nayrusLove"],
            BlockValues.EquipmentFor("event.blocker")!.Select(item => item.Name));
        Assert.Contains("if what he blocked with is Weapon_Shield_Mirror", Blocks.Describe(With("Weapon_Shield_Mirror")));
        string code = Blocks.Compile([With("Weapon_Shield_Mirror")]).Whole();
        Assert.Contains("  if ((e.nayrusLove ? \"nayrusLove\" : worn(\"Shield\")) === \"Weapon_Shield_Mirror\") {", code);
        Assert.Contains("function worn(", code);
        Assert.Equal(["actors.read", "state.read"], ModScripts.Detect(code).Where(item => item != "log").Order());
        // The log's hole alone brings the reader too.
        Assert.Contains("function worn(", Blocks.Compile([Blocks.NewRow("link-blocks", "", null) with { Then = [Blocks.Log("{blocker}")] }]).Whole());
        Assert.DoesNotContain("function worn(", Blocks.Compile([Blocks.NewRow("link-blocks", "", null)]).Whole());
        // Seen in the owner's game runs: a shield by its name, Nayru's Love, is not, and the log's hole.
        Assert.Equal(RowBadge.Proven, Blocks.BadgeOf(With("Weapon_Shield_Hylian")));
        Assert.Equal(RowBadge.Proven, Blocks.BadgeOf(With("nayrusLove")));
        Assert.Equal(RowBadge.Proven, Blocks.BadgeOf(With("Weapon_Shield_Hylian") with { And = [new BlockCondition("event.blocker", "", "ne", "Weapon_Shield_Hylian")] }));
        Assert.Equal(RowBadge.Proven, Blocks.BadgeOf(Blocks.NewRow("link-blocks", "", null) with { Then = [Blocks.Log("{blocker}")] }));
    }

    /// <summary>The generated script, run by Longshot's own engine in its fake game: what Link blocked with.</summary>
    [LongshotFact]
    public void WhatLinkBlockedWithIsToldInLongshotsFakeGame()
    {
        string program = LongshotFactAttribute.Program();
        BlockRow With(string value, string says) => Blocks.NewRow("link-blocks", "", null) with
            { And = [new BlockCondition("event.blocker", "", "eq", value)], Then = [Blocks.Log(says + " {blocker}")] };
        Blocks.Save(_project, [With("Weapon_Shield_Hylian", "hylian:"), With("Weapon_Shield_Mirror", "mirror:"), With("nayrusLove", "nayru:")], []);
        var check = ScriptCheck.Run(program, _project, "local/test");
        Assert.True(check.Ran && check.Ok, string.Join("; ", check.Problems.Select(item => $"{item.File}:{item.Line} {item.Text}")));
        RunInFakeGame(program, """
            export default {
              "tells what Link blocked with": { fake: true, run: async (game, assert) => {
                game.enterMap("test-field").setPlayer({ position: { x: 0, y: 0, z: 0 } }).setEquipment("shield", "Weapon_Shield_Hylian");
                await game.frames(3);
                const said = async (guard) => {
                  const from = game.logs.length;
                  game.guard({ target: "Player", ...guard });
                  await game.frames(3);
                  return game.logs.slice(from).map((l) => l.text);
                };
                assert.deepEqual(await said({}), ["hylian: Weapon_Shield_Hylian"]);
                assert.deepEqual(await said({ nayrusLove: true }), ["nayru: nayrusLove"]);
                game.setEquipment("shield", "Weapon_Shield_Mirror");
                await game.frames(3);
                assert.deepEqual(await said({}), ["mirror: Weapon_Shield_Mirror"]);
                game.setEquipment("shield", null);
                await game.frames(3);
                assert.deepEqual(await said({}), []);
              } },
            };
            """);
    }

    /// <summary>The generated script, run by Longshot's own engine in its fake game: what Link wears, read and heard.</summary>
    [LongshotFact]
    public void WhatLinkWearsIsReadAndHeardInLongshotsFakeGame()
    {
        string program = LongshotFactAttribute.Program();
        var rows = new List<BlockRow>
        {
            Blocks.NewRow("link-blocks", "", null) with
            {
                And = [new BlockCondition("shield", "", "eq", "Weapon_Shield_Hylian")],
                Then = [Blocks.Log("hylian: {sword} {shield} {tunic}")],
            },
            Blocks.NewRow("link-blocks", "", null) with
            {
                And = [new BlockCondition("shield", "", "ne", "Weapon_Shield_Hylian"), new BlockCondition("tunic", "", "eq", "none")],
                Then = [Blocks.Log("other: {shield}")],
            },
            Blocks.NewRow("equipment", "", null),
            Blocks.NewRow("equipment", "Weapon_Shield_Mirror", null) with { Then = [Blocks.Log("mirror")] },
            Blocks.NewRow("equipment", "none", null) with { And = [new BlockCondition("event.slot", "", "eq", "accessory")], Then = [Blocks.Log("mask off")] },
        };
        Blocks.Save(_project, rows, []);
        var check = ScriptCheck.Run(program, _project, "local/test");
        Assert.True(check.Ran && check.Ok, string.Join("; ", check.Problems.Select(item => $"{item.File}:{item.Line} {item.Text}")));

        RunInFakeGame(program, """
            export default {
              "reads and hears what Link wears": { fake: true, run: async (game, assert) => {
                game.enterMap("test-field").setPlayer({ position: { x: 0, y: 0, z: 0 } })
                  .setEquipment("weapon", "Weapon_Sword_Master").setEquipment("shield", "Weapon_Shield_Hylian")
                  .setEquipment("tunic", "Armor_Adult_Normal").setEquipment("accessory", "Armor_Child_Mask_Bunny");
                await game.frames(3);
                const said = async (what) => {
                  const from = game.logs.length;
                  what();
                  await game.frames(3);
                  return game.logs.slice(from).map((l) => l.text);
                };
                const blocks = () => game.guard({ target: "Player" });
                assert.deepEqual(await said(blocks), ["hylian: Weapon_Sword_Master Weapon_Shield_Hylian none"]);
                assert.deepEqual(await said(() => game.setEquipment("shield", "Weapon_Shield_Mirror")),
                  ["shield: Weapon_Shield_Hylian -> Weapon_Shield_Mirror", "mirror"]);
                assert.deepEqual(await said(blocks), ["other: Weapon_Shield_Mirror"]);
                assert.deepEqual(await said(() => game.setEquipment("shield", null)), ["shield: Weapon_Shield_Mirror -> none"]);
                assert.deepEqual(await said(blocks), ["other: none"]);
                assert.deepEqual(await said(() => game.setEquipment("tunic", "Armor_Adult_Zora")), ["tunic: none -> Armor_Adult_Zora"]);
                assert.deepEqual(await said(blocks), []);
                assert.deepEqual(await said(() => game.setEquipment("accessory", "Armor_Child_Mask_Bunny", { worn: false })),
                  ["accessory: Armor_Child_Mask_Bunny -> none", "mask off"]);
              } },
            };
            """);
    }

    /// <summary>The project's scripts as a mod, tested in Longshot's fake game by <paramref name="script"/>.</summary>
    void RunInFakeGame(string program, string script)
    {
        string mod = Path.Combine(_project, "fake-mod");
        Directory.CreateDirectory(Path.Combine(mod, "src"));
        Directory.CreateDirectory(Path.Combine(mod, "test"));
        foreach (string file in Directory.EnumerateFiles(ModScripts.Path(_project)))
            File.Copy(file, Path.Combine(mod, "src", Path.GetFileName(file)));
        File.WriteAllBytes(Path.Combine(mod, LongshotManifest.Toml), LongshotManifest.New(LongshotManifest.Toml, "local/test", "Test",
            new ModManifest(Entry: ModScripts.Entry, ScriptPermissions: ModScripts.Permissions(_project))));
        File.WriteAllText(Path.Combine(mod, "test", "worn.test.ts"), script);
        var start = new System.Diagnostics.ProcessStartInfo(program) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (string argument in new[] { "mod", "test", mod }) start.ArgumentList.Add(argument);
        start.Environment["LONGSHOT_CACHE"] = Path.Combine(_project, "fake-cache");
        using var process = System.Diagnostics.Process.Start(start)!;
        var errors = process.StandardError.ReadToEndAsync();
        string output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        Assert.True(process.ExitCode == 0, output + errors.Result);
    }

    static BlockRow On(string flag, params BlockAction[] then) => Blocks.NewRow(flag) with { Then = [.. then] };

    static BlockAction Rupees(string op, string number) => BlockValues.Change("rupees", "", op, number);

    static BlockRow Gets(string item, BlockAction then) => Blocks.NewRow("item", item, null) with { Then = [then] };

    [Fact]
    public void WhatARuleGivesIsShownAsPickedUp()
    {
        // Only an increase of his rupees: nothing is written, so neither the writer nor the order it needs is there.
        string alone = Blocks.Compile([On("A", Rupees("add", "10"))]).Whole();
        Assert.Contains("  giveRupees(10);", alone);
        Assert.DoesNotContain("changeLink", alone);
        Assert.DoesNotContain("afterRupees", alone);
        Assert.Contains("items.grant", ModScripts.Detect(alone));
        // A rule for an item he gets does not run for what it gives itself; one for another item still runs for a gift.
        Assert.Contains("if (!e.mod) {", Blocks.Compile([Gets("", Rupees("add", "5"))]).Whole());
        Assert.Contains("!e.mod", Blocks.Compile([Gets("Item_Bomb", new BlockAction("give-item", Name: "Item_Bomb", Number: "1"))]).Whole());
        Assert.DoesNotContain("e.mod", Blocks.Compile([Gets("Item_Bomb", Rupees("add", "5"))]).Whole());
        Assert.DoesNotContain("e.mod", Blocks.Compile([Gets("", Rupees("sub", "5"))]).Whole());
    }

    /// <summary>One window a gift, in the order the rules say, and none of the gifts runs the rule for an item Link gets.</summary>
    [LongshotFact]
    public void WhatARuleGivesIsShownInLongshotsFakeGame()
    {
        string program = LongshotFactAttribute.Program();
        Blocks.Save(_project,
        [
            On("Ten", Rupees("add", "10")), On("Blue", Rupees("add", "5")), On("Ordered", Rupees("add", "20"), Rupees("set", "7"), Rupees("add", "1")),
            On("Bombs", new BlockAction("give-item", Name: "Item_Bomb", Number: "3")),
            On("Tunic", BlockValues.Change("tunic", "Armor_Adult_Zora", "give", "")),
            Gets("", Rupees("add", "1")),
        ], []);
        var check = ScriptCheck.Run(program, _project, "local/test");
        Assert.True(check.Ran && check.Ok, string.Join("; ", check.Problems.Select(item => $"{item.File}:{item.Line} {item.Text}")));
        RunInFakeGame(program, """
            export default {
              "what is given is shown over Link": { fake: true, run: async (game, assert) => {
                for (const flag of ["Ten", "Blue", "Ordered", "Bombs", "Tunic"]) game.setFlag(flag, 0, { kind: "int" });
                game.enterMap("test-field", { age: "adult" }).setPlayer({ position: { x: 0, y: 0, z: 0 }, rupees: 100, maxRupees: 500 }).setHeld("Item_BombBag_Small", 1);
                await game.frames(4);
                let count = 0;
                const run = async (flag) => {
                  const from = game.pickUpWindows.length;
                  game.setFlag(flag, ++count, { kind: "int" });
                  await game.frames(200);
                  return game.pickUpWindows.slice(from).map((w) => w.item);
                };
                // One window however many, and the last rule does not run for the mod's own gifts.
                assert.deepEqual(await run("Ten"), ["Obj_Rupee_Green"]);
                assert.equal(game.player().rupees, 110);
                assert.deepEqual(await run("Blue"), ["Obj_Rupee_Blue"]);
                assert.equal(game.player().rupees, 115);
                assert.deepEqual(await run("Bombs"), ["Item_Bomb"]);
                assert.deepEqual(await run("Tunic"), ["Armor_Adult_Zora"]);
                assert.equal(game.flag("PlayerStatus.EquipArmor"), "Armor_Adult_Zora");
                // Increase, set, increase: made in that order, though a gift arrives some frames later.
                await run("Ordered");
                assert.equal(game.player().rupees, 8);
                // The game's own item: the last rule runs once.
                game.takeItem("Item_Bomb", 1);
                await game.frames(200);
                assert.equal(game.player().rupees, 9);
              } },
            };
            """);
    }

    static BlockRow Give(string flag, params (string Item, string Number)[] items) => Blocks.NewRow(flag) with
        { Then = [.. items.Select(item => new BlockAction("give-item", Name: item.Item, Number: item.Number))] };

    [Fact]
    public void AmmunitionLinksBagHasNoRoomForIsNotGiven()
    {
        // Only the bags of what the rules give, and none for what needs no bag.
        string sticks = Blocks.Compile([Give("A", ("Item_DekuStick", "1"))]).Whole();
        Assert.Contains("  Item_DekuStick: [[\"Item_StickBag_Small\", 10], [\"Item_StickBag_Medium\", 20], [\"Item_StickBag_Large\", 30]],", sticks);
        Assert.DoesNotContain("Item_NutBag", sticks);
        Assert.Contains("items.read", ModScripts.Detect(sticks));
        Assert.DoesNotContain("hasRoom", Blocks.Compile([Give("A", ("Item_Boomerang", "1"))]).Whole());
    }

    /// <summary>A full bag, room for one, and no bag at all.</summary>
    [LongshotFact]
    public void AFullBagTakesNoGiftInLongshotsFakeGame()
    {
        string program = LongshotFactAttribute.Program();
        Blocks.Save(_project, [Give("Stick", ("Item_DekuStick", "1")), Give("Two", ("Item_DekuStick", "1"), ("Item_DekuStick", "1")),
            Give("Arrow", ("Item_Arrow_Normal", "5")), Give("Boomerang", ("Item_Boomerang", "1"))], []);
        var check = ScriptCheck.Run(program, _project, "local/test");
        Assert.True(check.Ran && check.Ok, string.Join("; ", check.Problems.Select(item => $"{item.File}:{item.Line} {item.Text}")));
        RunInFakeGame(program, """
            import { held, pending } from "longshot/items";
            export default {
              "a full bag takes no gift": { fake: true, run: async (game, assert) => {
                for (const flag of ["Stick", "Two", "Arrow", "Boomerang"]) game.setFlag(flag, 0, { kind: "int" });
                game.enterMap("test-field").setPlayer({ position: { x: 0, y: 0, z: 0 } })
                  .setHeld("Item_StickBag_Small", 1).setHeld("Item_StickBag_Medium", 1).setHeld("Item_DekuStick", 20);
                game.setMost("Item_DekuStick", 20);
                game.setNoRoom("Item_Arrow_Normal");
                await game.frames(4);
                let count = 0;
                const run = async (flag) => {
                  const logs = game.logs.length, windows = game.pickUpWindows.length;
                  game.setFlag(flag, ++count, { kind: "int" });
                  await game.frames(200);
                  return [game.logs.slice(logs).map((l) => l.text), game.pickUpWindows.slice(windows).map((w) => w.item)];
                };
                // Full: not given, nothing left waiting.
                assert.deepEqual(await run("Stick"), [["Item_DekuStick was not given: Link's bag is full (20)."], []]);
                assert.equal(pending(), 0);
                // Room for one, and two asked for at once: one is given and shown.
                game.setHeld("Item_DekuStick", 19);
                assert.deepEqual(await run("Two"), [["Item_DekuStick was not given: Link's bag is full (20)."], ["Item_DekuStick"]]);
                assert.equal(held("Item_DekuStick"), 20);
                assert.equal(pending(), 0);
                // What came is no longer counted as on its way.
                game.setHeld("Item_DekuStick", 18);
                assert.deepEqual(await run("Two"), [[], ["Item_DekuStick", "Item_DekuStick"]]);
                // No bag at all, and an item that needs none.
                assert.deepEqual(await run("Arrow"), [["Item_Arrow_Normal was not given: Link has no bag for it."], []]);
                assert.equal(pending(), 0);
                assert.deepEqual(await run("Boomerang"), [[], ["Item_Boomerang"]]);
              } },
            };
            """);
    }

    [Fact]
    public void LinksEquipmentIsPutOnGivenOrTakenOff()
    {
        BlockRow Row(params BlockAction[] then) => Blocks.NewRow("map", "", null) with { Then = [.. then] };
        var wear = BlockValues.Change("shield", "Weapon_Shield_Hylian", "wear", "");
        Assert.Equal(new BlockAction("equip", "shield", "Weapon_Shield_Hylian", "", "wear"), wear);
        // Only what Link has: nothing in the script gives an item.
        string code = Blocks.Compile([Row(wear)]).Whole();
        Assert.Contains("putOn(\"shield\", \"Weapon_Shield_Hylian\");", code);
        Assert.DoesNotContain("grant", code);
        Assert.Equal(["items.read", "state.read", "state.write"], ModScripts.Detect(code).Where(item => item != "log"));
        Assert.Contains("put Weapon_Shield_Hylian on Link if he has it", Blocks.Describe(Row(wear)));
        // Given if he lacks it is a choice of its own, and asks for the permission to give items.
        var give = BlockValues.Change("boots", "Armor_Adult_HoverBoot", "give", "");
        code = Blocks.Compile([Row(give)]).Whole();
        Assert.Contains("giveAndPutOn(\"boots\", \"Armor_Adult_HoverBoot\");", code);
        Assert.Contains("items.grant", ModScripts.Detect(code));
        // Take off names nothing, and leaves out what it does not use.
        code = Blocks.Compile([Row(BlockValues.Change("tunic", "", "off", ""))]).Whole();
        Assert.Contains("takeOff(\"tunic\");", code);
        Assert.DoesNotContain("function putOn", code);
        // Another slot's item, no name, and "none" are problems; a mask cannot be given; a mod's own name is allowed.
        Assert.Contains(Blocks.ProblemsOf(Row(BlockValues.Change("sword", "Weapon_Shield_Deku", "wear", ""))), item => item.Contains("does not go there"));
        Assert.Contains(Blocks.ProblemsOf(Row(BlockValues.Change("sword", "", "wear", ""))), item => item.Contains("Weapon_Sword_Kokiri"));
        Assert.Contains(Blocks.ProblemsOf(Row(BlockValues.Change("tunic", "none", "wear", ""))), item => item.Contains("choose take off"));
        Assert.Contains(Blocks.ProblemsOf(Row(BlockValues.Change("mask", "Armor_Child_Mask_Bunny", "give", ""))), item => item.Contains("put on or take off"));
        Assert.Empty(Blocks.ProblemsOf(Row(BlockValues.Change("sword", "Weapon_Sword_M37444242_Big", "wear", ""))));
        Assert.DoesNotContain(BlockValues.WearableFor("shield"), item => item.Name == "none");
        // Proven is what the owner's game runs showed; the rest stays Preview.
        foreach (var seen in new[] { wear, give, BlockValues.Change("sword", "Weapon_Sword_BrokenGiant", "give", ""),
            BlockValues.Change("tunic", "Armor_Adult_Goron", "wear", ""), BlockValues.Change("tunic", "", "off", "") })
            Assert.Equal(RowBadge.Proven, Blocks.BadgeOf(Row(seen)));
        foreach (var unseen in new[] { BlockValues.Change("shield", "", "off", ""), BlockValues.Change("tunic", "Armor_Adult_Goron", "give", ""),
            BlockValues.Change("mask", "Armor_Child_Mask_Bunny", "wear", "") })
            Assert.Equal(RowBadge.Preview, Blocks.BadgeOf(Row(unseen)));
        Assert.Equal(RowBadge.Proven, Blocks.BadgeOf(Row(Blocks.Log("{shield}"))));
        Assert.Equal(RowBadge.Proven, Blocks.BadgeOf(Row(wear) with { And = [new BlockCondition("shield", "", "eq", "Weapon_Shield_Hylian")] }));
        Assert.Equal(RowBadge.Preview, Blocks.BadgeOf(Row(wear) with { And = [new BlockCondition("sword", "", "eq", "Weapon_Sword_Master")] }));
        Assert.Equal(RowBadge.Preview, Blocks.BadgeOf(Row(Blocks.Log("{sword}"))));
    }

    [LongshotFact]
    public void WhatLinkWearsIsChangedInLongshotsFakeGameAndGivenOnlyWhenAsked()
    {
        string program = LongshotFactAttribute.Program();
        BlockRow On(string flag, BlockAction then) => Blocks.NewRow("flag", flag, null) with { Then = [then] };
        Blocks.Save(_project,
        [
            On("Wear_Hylian", BlockValues.Change("shield", "Weapon_Shield_Hylian", "wear", "")),
            On("Wear_Zora", BlockValues.Change("tunic", "Armor_Adult_Zora", "wear", "")),
            On("Give_Zora", BlockValues.Change("tunic", "Armor_Adult_Zora", "give", "")),
            On("Give_Kokiri", BlockValues.Change("sword", "Weapon_Sword_Kokiri", "give", "")),
            On("Give_Hover", BlockValues.Change("boots", "Armor_Adult_HoverBoot", "give", "")),
            On("Wear_Keaton", BlockValues.Change("mask", "Armor_Child_Mask_Keaton", "wear", "")),
            On("Off_Shield", BlockValues.Change("shield", "", "off", "")),
            On("Off_Tunic", BlockValues.Change("tunic", "", "off", "")),
            On("Off_Mask", BlockValues.Change("mask", "", "off", "")),
            On("Off_Boots", BlockValues.Change("boots", "", "off", "")),
            On("Ask", Blocks.Log("one zora")) with { And = [new BlockCondition("item", "Armor_Adult_Zora", "eq", "1")] },
            On("Ask", Blocks.Log("one kokiri")) with { And = [new BlockCondition("item", "Weapon_Sword_Kokiri", "eq", "1")] },
        ], []);
        var check = ScriptCheck.Run(program, _project, "local/test");
        Assert.True(check.Ran && check.Ok, string.Join("; ", check.Problems.Select(item => $"{item.File}:{item.Line} {item.Text}")));
        RunInFakeGame(program, """
            const flags = ["Wear_Hylian", "Wear_Zora", "Give_Zora", "Give_Kokiri", "Give_Hover", "Wear_Keaton", "Off_Shield", "Off_Tunic", "Off_Mask", "Off_Boots", "Ask"];
            export default {
              "changes what Link wears": { fake: true, run: async (game, assert) => {
                for (const flag of flags) game.setFlag(flag, 0, { kind: "int" });
                game.enterMap("test-field", { age: "adult" }).setPlayer({ position: { x: 0, y: 0, z: 0 } })
                  .setHeld("Weapon_Shield_Hylian", 1).setHeld("Item_Mask_Keaton", 1);
                await game.frames(4);
                const wears = (slot) => game.flag(`PlayerStatus.Equip${slot}`) ?? "";
                let count = 0;
                const run = async (flag) => {
                  const from = game.logs.length;
                  game.setFlag(flag, ++count, { kind: "int" });
                  await game.frames(8);
                  return game.logs.slice(from).map((l) => l.text).join("; ");
                };
                // He has it: put on. He has not: nothing is worn, nothing is given, and the log says so.
                assert.equal(await run("Wear_Hylian"), "");
                assert.equal(wears("Shield"), "Weapon_Shield_Hylian");
                assert.ok((await run("Wear_Zora")).includes("Link does not have it"));
                assert.equal(wears("Armor"), "");
                assert.equal(await run("Ask"), "");
                // Given if he lacks it: once, however often the rule runs.
                await run("Give_Zora");
                assert.equal(wears("Armor"), "Armor_Adult_Zora");
                assert.equal(await run("Ask"), "one zora");
                await run("Off_Tunic");
                assert.equal(wears("Armor"), "");
                assert.equal(await run("Give_Zora"), "");
                assert.equal(wears("Armor"), "Armor_Adult_Zora");
                assert.equal(await run("Ask"), "one zora");
                // A child's sword is his to keep, but the adult does not put it on.
                assert.ok((await run("Give_Kokiri")).includes("his age"));
                assert.equal(await run("Ask"), "one zora; one kokiri");
                assert.equal(wears("Weapon"), "");
                // Boots and a mask are switched on; taken off, they stay on their button.
                await run("Give_Hover");
                assert.equal(wears("Boot"), "Armor_Adult_HoverBoot");
                assert.equal(await run("Off_Boots"), "");
                assert.equal(wears("Boot"), "Armor_Adult_HoverBoot");
                await run("Wear_Keaton");
                assert.equal(game.flag("PlayerStatus.IsActiveHeadArmor"), 1);
                assert.equal(await run("Off_Mask"), "");
                assert.equal(game.flag("PlayerStatus.IsActiveHeadArmor"), 0);
                assert.equal(wears("HeadArmor"), "Armor_Child_Mask_Keaton");
                await run("Off_Shield");
                assert.equal(wears("Shield"), "");
                assert.equal(await run("Off_Shield"), "");
                // Paused, a change waits for play.
                game.setState({ mode: "paused" });
                await run("Wear_Hylian");
                assert.equal(wears("Shield"), "");
                game.setState({ mode: "play" });
                await game.frames(4);
                assert.equal(wears("Shield"), "Weapon_Shield_Hylian");
              } },
            };
            """);
    }

    [Fact]
    public void WhoseHitAndWhatItWasHitWithArePickedFromTheirListsAndTestTheHitsNewFields()
    {
        var bombed = Blocks.NewRow("hit", "Enemy_Octorok", "Bombed") with
        {
            And = [new BlockCondition("event.kind", "", "eq", "player"), new BlockCondition("event.with", "", "eq", "bomb")],
        };
        Assert.Empty(Blocks.ProblemsOf(bombed));
        Assert.Equal(RowBadge.Preview, Blocks.BadgeOf(bombed));
        Assert.DoesNotContain(Blocks.Unconfirmed(bombed), item => item.StartsWith("what it was hit with:"));
        string code = Blocks.Compile([bombed]).Whole();
        Assert.Contains("  if (e.sourceKind === \"player\" && e.damageType === \"bomb\") {", code);
        Assert.Contains("if whose hit is player and what it was hit with is bomb", Blocks.Describe(bombed));
        Assert.Equal(["eq", "ne"], Blocks.OpsFor("event.with"));
        // A name not on the list is an error that names the list; a hole in the log reads the field.
        var sword = bombed with { And = [new BlockCondition("event.with", "", "eq", "sword")] };
        Assert.Contains(Blocks.ProblemsOf(sword), item => item.Contains("such as Weapon_Sword_Master or smallWeapon") && item.EndsWith("not sword."));
        Assert.Contains(Blocks.ProblemsOf(bombed with { And = [new BlockCondition("event.kind", "", "eq", "link")] }), item => item.Contains("one of player, other"));
        var logged = Blocks.NewRow("link-hit", "", null) with { Then = [Blocks.Log("hit with {with} by {kind}")] };
        Assert.Contains("log.info(`hit with ${e.damageType} by ${e.sourceKind}`);", Blocks.Compile([logged]).Whole());
        Assert.Equal(BlockStatus.Proven, Blocks.StatusesOf(logged).First(item => item.What == "the log's {with}").Status);
        // Each kind of damage Longshot has is on the list once, with what deals it.
        Assert.Equal(18, BlockEvents.HitWith.Select(item => item.Name).Distinct().Count());
        Assert.Equal("the Bow's arrows: fire and light arrows too", BlockEvents.HitWithNote("arrow"));
        Assert.Null(BlockEvents.HitWithNote("Arrow"));
    }

    static BlockRow HitBy(string with, string op = "eq") => Blocks.NewRow("hit", "", null) with
    {
        And = [new BlockCondition("event.with", "", op, with)], Then = [Blocks.Log((op == "ne" ? "not " : "") + with)],
    };

    /// <summary>The list has every item of Link's that deals damage, by the names the other blocks use, and each is told from the rest of its kind.</summary>
    [Fact]
    public void WhatAHitWasDealtWithCanBeAnItem()
    {
        // Each sword the equipment blocks know is one, so a sword added there has to be added here.
        foreach (var sword in BlockValues.Equipment.Where(item => item.Slot == "weapon")) Assert.Contains(BlockEvents.HitItems, item => item.Name == sword.Name);
        Assert.Equal(BlockEvents.HitItems.Length, BlockEvents.HitItems.Select(item => item.Code).Distinct().Count());
        foreach (var item in BlockEvents.HitItems)
        {
            Assert.NotNull(BlockEvents.HitWithNote(item.Kind));
            var row = HitBy(item.Name);
            Assert.Empty(Blocks.ProblemsOf(row));
            // (the Master Sword was run in a game by the owner)
            var status = item.Name == "Weapon_Sword_Master" ? BlockStatus.Proven : BlockStatus.Preview;
            Assert.Contains("hit with " + item.Name, Blocks.StatusesOf(row).Where(said => said.Status == status).Select(said => said.What));
            Assert.Contains("  if (" + "(" + item.Code + ")" + ") {", Blocks.Compile([row]).Text);
            Assert.Contains(BlockEvents.HitThings, thing => thing.Name == item.Name);
        }
        Assert.Contains("import { worn } from", Blocks.Compile([HitBy("Weapon_Sword_Master")]).Text);
        Assert.DoesNotContain("longshot/items", Blocks.Compile([HitBy("Weapon_Sword_Master")]).Whole());
        Assert.Contains("if (!(e.damageType === \"hammer\" && e.sourceKind === \"player\")) {", Blocks.Compile([HitBy("Item_Hammer", "ne")]).Text);
        // A sword of a mod's own may be small or large; a kind of damage is tested as it was.
        Assert.Contains("(e.damageType === \"smallWeapon\" || e.damageType === \"largeWeapon\") && e.sourceKind", Blocks.Compile([HitBy("Weapon_Sword_Mine")]).Text);
        Assert.Contains("  if (e.damageType === \"smallWeapon\") {", Blocks.Compile([HitBy("smallWeapon")]).Text);
        // On a damage rule: a bomb is named by what hit, a sword's rule is there while Link wears it.
        string Rule(string with, string from = "") => Blocks.Compile([], [new DamageBlock("dealt", "", from, "2", "", "", "", With: with)]).Whole();
        Assert.Contains("damageDealt.add({\n  scale: 2,\n  where: { sourceKind: \"player\", source: { type: \"Item_Bombchu\" }, damageType: \"bomb\" },\n});", Rule("Item_Bombchu"));
        Assert.Contains("onlyWhile(() => worn(\"Weapon\") === \"Weapon_Sword_Biggoron\", () => damageDealt.add({\n  scale: 2,\n  where: { sourceKind: \"player\", damageType: \"largeWeapon\" },\n}));",
            Rule("Weapon_Sword_Biggoron"));
        Assert.DoesNotContain("onlyWhile", Rule("Item_Hammer", "Player"));
        var not = new DamageBlock("taken", "", "Enemy_Octorok", "2", "", "", "", With: "Item_Bomb");
        Assert.Contains(Blocks.ProblemsOf(not), item => item.Contains("that is Link's"));
        Assert.Equal(RowBadge.Preview, Blocks.BadgeOf(not with { From = "" }));
        Assert.NotEmpty(Blocks.ProblemsOf(not with { From = "", With = "Weapon_Sword_Mine" }));
    }

    [LongshotFact]
    public void TheItemAHitWasDealtWithIsToldInLongshotsFakeGame()
    {
        string program = LongshotFactAttribute.Program();
        var rows = BlockEvents.HitItems.Select(item => HitBy(item.Name)).Append(HitBy("Weapon_Sword_Master", "ne")).ToList();
        rows.Add(Blocks.NewRow("link-blocks", "", null) with
        {
            And = [new BlockCondition("boots", "", "eq", "Armor_Adult_HoverBoot"), new BlockCondition("mask", "", "eq", "none")], Then = [Blocks.Log("on: {boots} {mask}")],
        });
        DamageBlock Twice(string with, string by) => new("dealt", "", "", by, "", "", "", With: with);
        Blocks.Save(_project, rows, [Twice("Weapon_Sword_Kokiri", "2"), Twice("Weapon_Sword_Biggoron", "3"), Twice("Item_Bombchu", "4")]);
        var check = ScriptCheck.Run(program, _project, "local/test");
        Assert.True(check.Ran && check.Ok, string.Join("; ", check.Problems.Select(item => $"{item.File}:{item.Line} {item.Text}")));
        RunInFakeGame(program, """
            export default {
              "tells the items apart": { fake: true, run: async (game, assert) => {
                game.enterMap("test-field").setPlayer({ position: { x: 0, y: 0, z: 0 } }).setEquipment("weapon", "Weapon_Sword_Kokiri")
                  .setEquipment("boots", "Armor_Adult_HoverBoot", { worn: true })
                  .setEquipment("accessory", "Armor_Child_Mask_Bunny", { worn: false });
                game.setActor("e", { type: "Enemy_Stalfos", file: "Enemy_Stalfos", life: 500, maxLife: 500 });
                game.setActor("bomb", { type: "Item_Bomb", file: "Item_Bomb" }).setActor("chu", { type: "Item_Bombchu", file: "Item_Bombchu" });
                // (who threw a bomb: the fake game takes no "Player" for it, but an actor of his type)
                game.setActor("thrower", { type: "Player", file: "Player" });
                await game.frames(3);
                const hit = async (damageType, more = {}) => {
                  const from = game.logs.length;
                  const dealt = game.damage({ target: "e", hit: 1, sourceKind: "player", source: "Player", owner: "Player", damageType, ...more }).hit;
                  await game.frames(3);
                  return [dealt, ...game.logs.slice(from).map((l) => l.text)];
                };
                const wear = async (sword) => { game.setEquipment("weapon", sword); await game.frames(4); };
                const other = "not Weapon_Sword_Master";
                assert.deepEqual(await hit("smallWeapon"), [2, "Weapon_Sword_Kokiri", other]);
                assert.deepEqual(await hit("largeWeapon"), [1, "Item_DekuStick", other]);
                assert.deepEqual(await hit("smallWeapon", { sourceKind: "other", source: "e", owner: "e" }), [1, other]);
                await wear("Weapon_Sword_Master");
                assert.deepEqual(await hit("smallWeapon"), [1, "Weapon_Sword_Master"]);
                await wear("Weapon_Sword_Biggoron");
                assert.deepEqual(await hit("largeWeapon"), [3, "Weapon_Sword_Biggoron", other]);
                assert.deepEqual(await hit("bomb", { source: "bomb", owner: "thrower" }), [1, "Item_Bomb", other]);
                assert.deepEqual(await hit("bomb", { source: "chu", owner: "thrower" }), [4, "Item_Bombchu", other]);
                assert.deepEqual(await hit("slingshotBullet"), [1, "Weapon_Range_SlingShot", other]);
                assert.deepEqual(await hit("hammer"), [1, "Item_Hammer", other]);
                assert.deepEqual(await hit("fire"), [1, "Item_DinFire", other]);
                assert.deepEqual(await hit("arrow"), [1, "Weapon_Range_Bow", other]);
                game.setHeld("Item_Longshot", 0); await game.frames(2);
                assert.deepEqual(await hit("hookshot"), [1, "Item_Hookshot", other]);
                game.setHeld("Item_Longshot", 1); await game.frames(2);
                assert.deepEqual(await hit("hookshot"), [1, "Item_Longshot", other]);
                const from = game.logs.length;
                game.guard({ target: "Player" }); await game.frames(4);
                assert.deepEqual(game.logs.slice(from).map((l) => l.text), ["on: Armor_Adult_HoverBoot none"]);
              } },
            };
            """);
    }

    /// <summary>
    /// A blocked hit (Longshot's actors.guarded, #3293): Link's or any actor's, with what the block did to it and whether
    /// Nayru's Love took it, each picked from its list; Preview until a run with blocks.
    /// </summary>
    [Fact]
    public void ABlockedHitIsATriggerWithItsReactionAndNayrusLoveAsFields()
    {
        Assert.Contains(Blocks.TriggerKinds, item => item.Kind == "blocks" && item.Words == "an actor blocks a hit");
        Assert.Contains(Blocks.TriggerKinds, item => item.Kind == "link-blocks" && item.Words == "Link blocks a hit");

        // Link's knock-backs that his Nayru's Love took: a log line with both fields.
        var knocked = Blocks.NewRow("link-blocks", "", null) with
        {
            And = [new BlockCondition("event.reaction", "", "eq", "knockedBack"), new BlockCondition("event.took", "", "eq", "nayrusLove")],
            Then = [Blocks.Log("blocked: {reaction}, {took}")],
        };
        Assert.Empty(Blocks.ProblemsOf(knocked));
        // (Link's blocks, what the block did and what took it were each seen in runs)
        Assert.Equal(RowBadge.Proven, Blocks.BadgeOf(knocked));
        var held = Blocks.NewRow("link-blocks", "", null) with
        {
            And = [new BlockCondition("event.reaction", "", "eq", "held")],
            Then = [BlockValues.Change("hearts", "", "add", "4")],
        };
        Assert.Equal(RowBadge.Proven, Blocks.BadgeOf(held));
        var healed = Blocks.NewRow("link-blocks", "", null) with { Then = [BlockValues.Change("hearts", "", "add", "1")] };
        Assert.Equal(RowBadge.Proven, Blocks.BadgeOf(healed));
        Assert.Empty(Blocks.Unconfirmed(knocked));
        Assert.Contains("#3293", Blocks.ActorBlocks.Note);
        string code = Blocks.Compile([knocked]).Whole();
        Assert.Contains("actors.guarded.on((e) => {", code);
        Assert.Contains("  if ((e.reaction ?? \"other\") === \"knockedBack\" && (e.nayrusLove ? \"nayrusLove\" : \"guard\") === \"nayrusLove\") {", code);
        Assert.Contains("log.info(`blocked: ${(e.reaction ?? \"other\")}, ${(e.nayrusLove ? \"nayrusLove\" : \"guard\")}`);", code);
        Assert.Contains("}, { type: \"Player\" });", code);
        Assert.Contains("import actors from \"longshot/actors\";", code);
        Assert.Contains("if what the block did to it is knockedBack and what took it is nayrusLove", Blocks.Describe(knocked));

        // An enemy's guard, by its actor file; a name not on a list is an error naming the list.
        var guard = Blocks.NewRow("blocks", "Enemy_Wolfos", "Guarded");
        Assert.Empty(Blocks.ProblemsOf(guard));
        Assert.Contains("}, { file: \"Enemy_Wolfos\" });", Blocks.Compile([guard]).Whole());
        Assert.Contains(Blocks.ProblemsOf(guard with { And = [new BlockCondition("event.reaction", "", "eq", "guard")] }),
            item => item.Contains("one of held, staggered, knockedBack, other") && item.EndsWith("not guard."));
        Assert.Contains(Blocks.ProblemsOf(guard with { And = [new BlockCondition("event.took", "", "eq", "shield")] }),
            item => item.Contains("one of nayrusLove, guard"));
        // A hit's fields are not a block's: a hit is a different event.
        Assert.Contains(Blocks.ProblemsOf(guard with { And = [new BlockCondition("event.amount", "", "gt", "1")] }),
            item => item.Contains("comes with another trigger"));
    }

    /// <summary>
    /// Who dealt a blocked hit (Longshot's #3442): "When Link blocks a hit from" an actor tests who dealt it or what was
    /// blocked, as "Link is hit by" does; "When [actor] blocks a hit" tests them as fields, the same condition a hit has.
    /// Proven by the guard-test run of 2026-12-07 on a build with #3442.
    /// </summary>
    [Fact]
    public void ABlockedHitNamesWhoDealtIt()
    {
        var octorok = Blocks.NewRow("link-blocks", "Enemy_Octorok", null) with { Then = [Blocks.Log("rock on the shield")] };
        Assert.Empty(Blocks.ProblemsOf(octorok));
        string code = Blocks.Compile([octorok]).Whole();
        Assert.Contains("actors.guarded.on((e) => {", code);
        Assert.Contains("  if ((e.ownerType === \"Enemy_Octorok\" || e.sourceType === \"Enemy_Octorok\")) {", code);
        Assert.Contains("}, { type: \"Player\" });", code);
        Assert.StartsWith("When Link blocks a hit from Enemy_Octorok", Blocks.Describe(octorok));
        Assert.Equal(RowBadge.Proven, Blocks.BadgeOf(octorok));
        Assert.Contains(Blocks.StatusesOf(octorok), item => item.What == "Link blocks a hit from an actor" && item.Note.Contains("#3442"));
        Assert.Contains(Blocks.ProblemsOf(octorok with { When = new BlockTrigger("link-blocks", "Enemy Octorok") }),
            item => item.Contains("letters, digits and _"));
        // Empty: every block, as before, still Proven.
        var any = Blocks.NewRow("link-blocks", "", null) with { Then = [BlockValues.Change("hearts", "", "add", "1")] };
        Assert.Equal(RowBadge.Proven, Blocks.BadgeOf(any));
        Assert.DoesNotContain("e.ownerType", Blocks.Compile([any]).Whole());

        // A Wolfos blocking Link's sword: the blocker by its file, who dealt it as a field, with the hit's words and code.
        var wolfos = Blocks.NewRow("blocks", "Enemy_Wolfos", null) with
        {
            And = [new BlockCondition("event.owner", "", "eq", "Player"), new BlockCondition("event.kind", "", "eq", "player")],
            Then = [Blocks.Log("{file} blocked {source} from {owner}")],
        };
        Assert.Empty(Blocks.ProblemsOf(wolfos));
        string guarded = Blocks.Compile([wolfos]).Whole();
        Assert.Contains("  if (e.ownerType === \"Player\" && e.sourceKind === \"player\") {", guarded);
        Assert.Contains("log.info(`${e.file} blocked ${e.sourceType} from ${e.ownerType}`);", guarded);
        Assert.Contains("}, { file: \"Enemy_Wolfos\" });", guarded);
        Assert.Contains("who dealt it is Player and whose hit is player", Blocks.Describe(wolfos));
        Assert.Equal(RowBadge.Proven, Blocks.BadgeOf(wolfos));
        Assert.Contains(Blocks.ProblemsOf(wolfos with { And = [new BlockCondition("event.kind", "", "eq", "link")] }),
            item => item.Contains("one of player, other"));
        // Each field's status is its own event's (each event's own field, its own note): both were seen in runs.
        Assert.Equal(BlockStatus.Proven, BlockEvents.Field("hit", "event.owner")!.Status);
        Assert.Equal(BlockStatus.Proven, BlockEvents.Field("blocks", "event.owner")!.Status);
        Assert.Contains("f11da3bc8", BlockEvents.Field("link-blocks", "event.source")!.Note);
        // A decrease of an actor's health was seen too, and reaching 0 defeated (the guard-test run).
        Assert.Equal(BlockStatus.Proven, Blocks.StatusOf(new BlockAction("actor", "health", "Enemy_Wolfos", "3", "sub"))!.Value.Status);
    }

    /// <summary>
    /// "When Link is hit by" an actor: who dealt the hit or what hit him (an Octorok's rock is both the Octorok's and the
    /// rock's), tested in the handler since the listen already filters to Link; empty is every hit, as before.
    /// </summary>
    [Fact]
    public void LinkIsHitByAnActorTestsWhoDealtItOrWhatHitHim()
    {
        var octorok = Blocks.NewRow("link-hit", "Enemy_Octorok", null) with { Then = [Blocks.Log("rock")] };
        Assert.Empty(Blocks.ProblemsOf(octorok));
        string code = Blocks.Compile([octorok]).Whole();
        Assert.Contains("  if ((e.ownerType === \"Enemy_Octorok\" || e.sourceType === \"Enemy_Octorok\")) {", code);
        Assert.Contains("}, { type: \"Player\" });", code);
        Assert.StartsWith("When Link is hit by Enemy_Octorok", Blocks.Describe(octorok));
        Assert.Contains(Blocks.ProblemsOf(octorok with { When = new BlockTrigger("link-hit", "Enemy Octorok") }),
            item => item.Contains("letters, digits and _"));
        // Empty: every hit on Link, with no test.
        var any = Blocks.NewRow("link-hit", "", null) with { Then = [Blocks.Log("hit")] };
        Assert.Empty(Blocks.ProblemsOf(any));
        Assert.DoesNotContain("e.ownerType ===", Blocks.Compile([any]).Whole());
        Assert.StartsWith("When Link is hit", Blocks.Describe(any));
    }

    [Fact]
    public void ADamageRulesOtherActionsRunWhenSuchAHitLandsWithTheRulesFilters()
    {
        // Link's hits from an Octorok with body: doubled, then a log line and a heart back.
        var rocks = new DamageBlock("taken", "", "Enemy_Octorok", "2", "", "", "", With: "body",
            Then: [Blocks.Log("rock for {amount}"), BlockValues.Change("hearts", "", "add", "1")]);
        Assert.Empty(Blocks.ProblemsOf(rocks));
        var code = Blocks.Compile([], [rocks]);
        string text = code.Whole();
        Assert.Contains("damageTaken.add({\n  scale: 2,\n  where: { source: { owner: \"Enemy_Octorok\" }, damageType: \"body\" },\n});\n"
            + "actors.damaged.on((e) => {\n  if (e.ownerType === \"Enemy_Octorok\" && e.damageType === \"body\") {\n"
            + "    log.info(`rock for ${e.amount}`);", text);
        Assert.Contains("}, { type: \"Player\" });", text);
        // The helpers and imports its actions need come with it, as a row's would.
        Assert.Contains("import log from \"longshot/log\";", text);
        Assert.Contains("import actors from \"longshot/actors\";", text);
        Assert.Contains("import player from \"longshot/player\";", text);
        Assert.Contains(", then write to the log, then ", Blocks.Describe(rocks));
        // Others' hits: every actor but Link, or the one type the rule names.
        string others = Blocks.Compile([], [new DamageBlock("dealt", "", "", "2", "", "", "", Then: [Blocks.Log("hit")])]).Whole();
        Assert.Contains("actors.damaged.on((e) => {\n  if (e.type !== \"Player\") {", others);
        string keese = Blocks.Compile([], [new DamageBlock("dealt", "Enemy_Keese", "", "2", "", "", "", Then: [Blocks.Log("{file}")])]).Whole();
        Assert.Contains("actors.damaged.on((e) => {\n  log.info(`${e.file}`);\n}, { type: \"Enemy_Keese\" });", keese);
        // Its actions are checked as a hit row's: Link's hit has no {file}; an empty line is not complete.
        Assert.Contains(Blocks.ProblemsOf(rocks with { Then = [Blocks.Log("{file}")] }), item => item.Contains("{file} is not known here"));
        Assert.Contains(Blocks.ProblemsOf(rocks with { Then = [Blocks.Log("")] }), item => item == "Write what the log line says.");
        // An action not run yet makes the rule Preview and says which.
        Assert.Equal(RowBadge.Preview, Blocks.BadgeOf(rocks with { Then = [new BlockAction("take-item", Name: "Item_Bomb", Number: "1")] }));
        // Kept in the file, and the rule without them has none.
        Blocks.Save(_project, [], [rocks]);
        Assert.Equal(2, Blocks.Read(_project).AllRules[0].AllThen.Count);
    }

    [Fact]
    public void ADamageRuleWithAKindOfDamageOnlyChangesThoseHits()
    {
        var bombs = new DamageBlock("dealt", "", "", "2", "", "", "", With: "bomb");
        Assert.Empty(Blocks.ProblemsOf(bombs));
        var code = Blocks.Compile([], [bombs]).Whole();
        Assert.Contains("damageDealt.add({\n  scale: 2,\n  where: { damageType: \"bomb\" },\n});", code);
        Assert.Contains("// Damage rule 1: Always, for a hit others take with bomb: multiply it by 2.", code);
        Assert.Equal("Damage others take with bomb", Blocks.NameOf(bombs));
        var octorokArrows = new DamageBlock("taken", "", "Enemy_Octorok", "4", "", "", "", With: "body");
        Assert.Contains("where: { source: { owner: \"Enemy_Octorok\" }, damageType: \"body\" },", Blocks.Compile([], [octorokArrows]).Whole());
        // Seen in the owner's run (2026-12-05): Link's hits with body, others' with smallWeapon.
        Assert.Equal(RowBadge.Proven, Blocks.BadgeOf(octorokArrows));
        Assert.Empty(Blocks.Unconfirmed(octorokArrows));
        Assert.Contains(Blocks.ProblemsOf(bombs with { With = "bombs" }), item => item.StartsWith("Hit with: an item or a kind of damage"));
        // A rule saved without it loads with none, and keeps it once set.
        Blocks.Save(_project, [], [bombs]);
        Assert.Equal("bomb", Assert.Single(Blocks.Read(_project).AllRules).With);
        Assert.Null(Blocks.Read(_project).AllRules[0].Then);
        Assert.Equal("", Blocks.DeserializeAll("{\"format\":2,\"rows\":[],\"rules\":[{\"side\":\"taken\",\"target\":\"\",\"from\":\"\",\"scale\":\"2\",\"add\":\"\",\"min\":\"\",\"max\":\"\"}]}").Rules[0].With);
    }

    [Fact]
    public void AHitListensForTheGamesHitsAndItsConditionsTestWhatHitAndHowHard()
    {
        var arrow = Blocks.NewRow("hit", "Enemy_Octorok", "Arrow") with
        {
            And = [new BlockCondition("event.source", "", "eq", "Item_Arrow"), new BlockCondition("event.amount", "", "ge", "2")],
        };
        Assert.Empty(Blocks.ProblemsOf(arrow));
        string code = Blocks.Compile([arrow]).Whole();
        Assert.Contains("actors.damaged.on((e) => {", code);
        Assert.Contains("  if (e.sourceType === \"Item_Arrow\" && e.amount >= 2) {", code);
        Assert.Contains("log.info(`${e.file} was hit by ${e.sourceType} for ${e.amount}, ${e.life} left`);", code);
        Assert.Contains("}, { file: \"Enemy_Octorok\" });", code);
        Assert.Contains("import actors from \"longshot/actors\";", code);
        Assert.Contains("if what hit is Item_Arrow and the hit's size is at least 2", Blocks.Describe(arrow));
        // Every actor: no filter. Link: the game's type for him.
        Assert.EndsWith("});", Blocks.Compile([Blocks.NewRow("hit", "", null)]).Whole().TrimEnd().Split('\n').Last());
        Assert.Contains("}, { type: \"Player\" });", Blocks.Compile([Blocks.NewRow("link-hit", "", null)]).Whole());
        Assert.Contains("actors.died.on((e) => {", Blocks.Compile([Blocks.NewRow("died", "Enemy_Keese", null)]).Whole());
        // What hit is a name: is / is not; the hit's size a number.
        Assert.Equal(["eq", "ne"], Blocks.OpsFor("event.source"));
        Assert.Equal("is not", Blocks.OpWords("event.source", "ne"));
        Assert.Contains("ge", Blocks.OpsFor("event.amount"));
        // The subjects of a hit's rule are what the hit brings, and then every value.
        Assert.Equal(["event.amount", "event.life", "event.source", "event.owner", "event.kind", "event.with"],
            Blocks.SubjectsFor("hit").Take(6).Select(item => item.Id));
        Assert.Equal(Blocks.Subjects, Blocks.SubjectsFor("hit").Skip(6));
        Assert.Equal("event.blocker", Blocks.SubjectsFor("link-blocks")[0].Id);
        Assert.Equal(Blocks.Subjects.Length, Blocks.SubjectsFor("map").Length);
        Assert.Equal(new BlockCondition("event.source", "", "eq", ""), Blocks.NewTest("event.source"));

        // What is missing, and a test of what another trigger brings.
        Assert.Contains(Blocks.ProblemsOf(arrow with { And = [new BlockCondition("event.source", "", "eq", "")] }), item => item.Contains("name what what hit is"));
        Assert.Contains(Blocks.ProblemsOf(arrow with { And = [new BlockCondition("event.amount", "", "ge", "x")] }), item => item.Contains("not a number"));
        var onMap = arrow with { When = new BlockTrigger("map", "") };
        Assert.Contains(Blocks.ProblemsOf(onMap), item => item.Contains("the hit's size comes with another trigger"));
        // A change of trigger drops the old event's tests (and an emptied group), and keeps a log line that reads values.
        var mixed = arrow with
        {
            And = [new BlockCondition("hearts", "", "ge", "1"), BlockCondition.Of("any", new BlockCondition("event.life", "", "eq", "0"))],
            Then = [Blocks.Log("{hearts} hearts")],
        };
        var moved = Blocks.WithTrigger(mixed, "map");
        Assert.Equal([new BlockCondition("hearts", "", "ge", "1")], moved.And);
        Assert.Equal("{hearts} hearts", moved.Then[0].Text);
        Assert.Empty(Blocks.ProblemsOf(moved));
    }

    [Fact]
    public void AnActorMadeToAppearCanBeLimitedAtATimeOrInAll()
    {
        var map = new BlockTrigger("actor", "Enemy_Octorok");
        BlockAction Spawn(string number, string op) => new("spawn", "", "Npc_Hylia_Malon_Child", number, op, new BlockPlace(Side: "behind", Facing: "toward"));
        // No limit: the code it always made, and Proven (a run made it near Link).
        var free = Of(map, Spawn("", ""));
        Assert.Empty(Blocks.ProblemsOf(free));
        Assert.Contains("  spawnAt(\"Npc_Hylia_Malon_Child\", () => near(\"behind\", 2, \"toward\"));", Blocks.Compile([free]).Whole());
        Assert.Equal(RowBadge.Proven, Blocks.BadgeOf(free));
        // At most 2 at a time, and 5 in all: the action's own slot (row 1, action 1) is counted.
        var two = Of(map, Spawn("2", "alive"));
        Assert.Empty(Blocks.ProblemsOf(two));
        string code = Blocks.Compile([two]).Whole();
        Assert.Contains("spawnAt(\"Npc_Hylia_Malon_Child\", () => near(\"behind\", 2, \"toward\"), \"1.1\", 2, true);", code);
        Assert.Contains("if ((alive ? m.keys.length + m.asked : m.all) >= most) return;", code);
        Assert.Contains("spawnAt(\"Npc_Hylia_Malon_Child\", () => near(\"behind\", 2, \"toward\"), \"1.1\", 5, false);", Blocks.Compile([Of(map, Spawn("5", "total"))]).Whole());
        Assert.Contains("at most 2 at a time", Blocks.Describe(two));
        // At a time and in all were run in a game (2026-12-04).
        Assert.Equal(RowBadge.Proven, Blocks.BadgeOf(two));
        Assert.Equal(RowBadge.Proven, Blocks.BadgeOf(Of(map, Spawn("5", "total"))));
        // The count is a whole number from 1 to 64.
        Assert.Contains(Blocks.ProblemsOf(Of(map, Spawn("0", "alive"))), item => item.Contains("from 1 to 64"));
        Assert.Contains(Blocks.ProblemsOf(Of(map, Spawn("65", "total"))), item => item.Contains("from 1 to 64"));
        Assert.Contains(Blocks.ProblemsOf(Of(map, Spawn("2", "often"))), item => item.Contains("how many it makes"));
    }

    [LongshotFact]
    public void TheNewTriggersPassLongshotsCheck()
    {
        string program = LongshotFactAttribute.Program();
        var rows = new List<BlockRow>
        {
            Blocks.NewRow("hit", "Enemy_Octorok", null) with
            {
                And = [new BlockCondition("event.source", "", "eq", "Item_Arrow"), new BlockCondition("event.owner", "", "eq", "Player"),
                    new BlockCondition("event.amount", "", "ge", "2"), new BlockCondition("event.life", "", "eq", "0"),
                    new BlockCondition("event.owner", "", "ne", "Player")],
            },
            Blocks.NewRow("hit", "", null),
            Blocks.NewRow("link-hit", "", null) with { Then = [Blocks.Log("{source} {owner} {kind} {amount} {life} {hearts}")] },
            Blocks.NewRow("died", "Enemy_Keese", null),
            Blocks.NewRow("died", "", null),
            Blocks.NewRow("actor", "Enemy_Octorok", null) with
            {
                Then = [new BlockAction("spawn", "", "Npc_Hylia_Malon_Child", "2", "alive", new BlockPlace(Side: "behind", Facing: "toward")),
                    new BlockAction("spawn", "", "Enemy_Keese", "5", "total", new BlockPlace())],
            },
        };
        Blocks.Save(_project, rows, []);
        var result = ScriptCheck.Run(program, _project, "local/test");
        Assert.True(result.Ran && result.Ok, string.Join("; ", result.Problems.Select(item => $"{item.File}:{item.Line} {item.Text}")));
        Assert.Contains("actors.read", ModScripts.Permissions(_project));
    }
}
