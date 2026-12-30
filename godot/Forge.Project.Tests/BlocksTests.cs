using System.Text.RegularExpressions;
using OcarinaForge.Import;
using OcarinaForge.Project;
using Xunit;

namespace OcarinaForge.Project.Tests;

[Trait("Area", "Blocks")]
public sealed class BlocksTests : IDisposable
{
    readonly string _root = Path.Combine(Path.GetTempPath(), "forge-blocks-" + Guid.NewGuid().ToString("N"));
    readonly string _project;

    public BlocksTests()
    {
        _project = Path.Combine(_root, "project");
        Directory.CreateDirectory(_project);
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch (IOException) { }
    }

    static BlockRow Row(string flag = "Shop_SelectItemIndex", string op = "gt", string value = "0", string text = "looking at item {flag:value}") =>
        new(new BlockTrigger("flag", flag), new ValueCondition(op, value), [], [Blocks.Log(text)]);

    string Src(string name) => Path.Combine(ModScripts.Path(_project), name);

    [Fact]
    public void ARowBecomesAGuardedListenerWithItsConditionAndLogLine()
    {
        string text = Blocks.Compile([Row()]).Whole();
        Assert.StartsWith(Blocks.Marker + "\nimport log from \"longshot/log\";\nimport { listen, when } from \"./blocks-helpers.generated.ts\";\n\n// Row 1: ", Blocks.Compile([Row()]).Text);
        Assert.Contains("import { flags, flagChanged, mapLoaded } from \"longshot/game\";", text);
        Assert.Contains("if (!flags.has(flag)) continue;", text);
        Assert.Contains("flagChanged.on((e) => { for (const run of handlers[flag]) run(e); }, { flag });", text);
        Assert.Contains("mapLoaded.on(() => listen());", text);
        Assert.Contains("when(\"Shop_SelectItemIndex\", (e) => {\n  if (e.value > 0) {\n    log.info(`looking at item ${e.value}`);\n  }\n});", text);
    }

    [Theory]
    [InlineData("gt", ">")]
    [InlineData("lt", "<")]
    [InlineData("eq", "===")]
    public void EveryComparisonCompilesToItsOperator(string op, string js) =>
        Assert.Contains($"if (e.value {js} 2.5) {{", Blocks.Compile([Row(op: op, value: "2.5")]).Whole());

    [Fact]
    public void NoConditionLogsEveryChangeAndTheHolesAreFilledFromTheEvent()
    {
        string text = Blocks.Compile([Row(op: "any", text: "{flag:name}: {flag:previous} -> {flag:value}")]).Whole();
        Assert.Contains("  log.info(`Shop_SelectItemIndex: ${e.previous} -> ${e.value}`);", text);
        Assert.DoesNotContain("if (e.value", text);
    }

    [Fact]
    public void TextCannotBreakOutOfTheLogLine()
    {
        string text = Blocks.Compile([Row(op: "any", text: "a `b` $x \\ {flag:value}")]).Whole();
        Assert.Contains("log.info(`a \\`b\\` \\$x \\\\ ${e.value}`);", text);
        Assert.Equal(["{danger} is not known here"], Blocks.ProblemsOf(Row(text: "{danger}")).Select(item => item[..26]).ToList());
    }

    [Fact]
    public void AnIncompleteRowSaysWhyAndIsLeftOutOfTheCode()
    {
        var rows = new[] { Row(flag: ""), Row(value: "abc"), Row(text: " "), Row(flag: "a\"b"), Row() };
        var code = Blocks.Compile(rows);
        Assert.Equal(["Name the flag."], code.Problems[0]);
        Assert.Contains("not a number", code.Problems[1][0]);
        Assert.Contains("log line says", code.Problems[2][0]);
        Assert.Contains("letters, digits", code.Problems[3][0]);
        Assert.Empty(code.Problems[4]);
        Assert.Equal(1, code.Whole().Split("when(\"").Length - 1);
        Assert.Null(code.Lines[0]);
        Assert.NotNull(code.Lines[4]);
    }

    [Fact]
    public void NoCompleteRowMakesCodeWithNoImportsSoNoPermissionIsNeeded()
    {
        string text = Blocks.Compile([Row(flag: "")]).Whole();
        Assert.DoesNotContain("import", text);
        Assert.Empty(ModScripts.Detect(text));
        Assert.Empty(ModScripts.Detect(Blocks.Compile([]).Whole()));
    }

    [Fact]
    public void EachRowKnowsItsLinesAndRowsOfOneFlagShareOneListener()
    {
        var code = Blocks.Compile([Row(), Row(op: "lt", value: "3"), Row(flag: "PlayerStatus.Life", op: "any")]);
        string[] lines = code.Text.Split('\n');
        for (int i = 0; i < 3; i++)
        {
            var (from, to) = code.Lines[i]!.Value;
            Assert.StartsWith($"// Row {i + 1}: ", lines[from - 1]);
            Assert.Equal("});", lines[to - 1]);
        }
        // One listener a flag, as the generated helper subscribes per flag and runs every row.
        Assert.Equal(1, code.Whole().Split("flagChanged.on(").Length - 1);
    }

    [Fact]
    public void WarnsWhenManyFlagsAreListenedTo()
    {
        var rows = Enumerable.Range(0, Blocks.WarnFlags + 1).Select(i => Row(flag: "Flag_" + i)).ToList();
        Assert.Contains("256", Assert.Single(Blocks.Compile(rows).Warnings));
        Assert.Empty(Blocks.Compile(rows.Take(Blocks.WarnFlags).ToList()).Warnings);
    }

    [Fact]
    public void RowsKeepAndComeBackFromTheBlockFile()
    {
        var rows = new List<BlockRow> { Row(), Row(flag: "PlayerStatus.Life", op: "any", text: "ouch") };
        Blocks.Save(_project, rows);
        var read = Blocks.Read(_project);
        Assert.Equal(Blocks.Format, read.Format);
        Assert.Equal(Blocks.Serialize(rows), Blocks.Serialize(read.Rows));
        Assert.Equal(Blocks.Serialize(rows), Blocks.Serialize(Blocks.Deserialize(Blocks.Serialize(rows))));
        Assert.NotNull(read.Written);
        // The block file is Forge's own: an export does not carry it.
        string dump = SyntheticDump.Write(Path.Combine(_root, "dump"));
        var result = ModOverlay.Collect(DumpFolder.Open(dump), _project, LongshotManifest.Toml, "local/test");
        Assert.DoesNotContain(result.Files, file => file.Path.Contains(".blocks"));
        Assert.Contains(result.Files, file => file.Path == "src/blocks-main.generated.ts");
    }

    [Fact]
    public void SavingWritesTheScriptImportsItOnceAndTicksThePermission()
    {
        Directory.CreateDirectory(ModScripts.Path(_project));
        File.WriteAllText(Src("main.ts"), "// mine\n");
        Blocks.Save(_project, [Row()]);
        Blocks.Save(_project, [Row(), Row(op: "lt")]);
        string main = File.ReadAllText(Src("main.ts"));
        Assert.Contains("// mine", main);
        Assert.Equal(1, main.Split("blocks-main.generated.ts").Length - 1);
        Assert.Contains("state.read", ModScripts.Permissions(_project));
        Assert.Contains("Row 2:", File.ReadAllText(Src(Blocks.Generated)));
        Assert.Contains(Blocks.Generated, ModScripts.Files(_project));
    }

    [Fact]
    public void MakesTheEntryWhenTheModHasNone()
    {
        Blocks.Save(_project, [Row()]);
        Assert.Contains("blocks-main.generated.ts", File.ReadAllText(Src("main.ts")));
    }

    [Fact]
    public void ACodeChangedByHandIsNeverOverwritten()
    {
        Blocks.Save(_project, [Row()]);
        File.AppendAllText(Src(Blocks.Generated), "// the owner's line\n");
        var sync = Blocks.Save(_project, [Row(), Row(op: "eq")]);
        Assert.False(sync.Written);
        Assert.Contains("changed by hand", sync.Message);
        Assert.Contains("// the owner's line", File.ReadAllText(Src(Blocks.Generated)));
        Assert.DoesNotContain("Row 2", File.ReadAllText(Src(Blocks.Generated)));
        string aside = Path.Combine(ModOverlay.Path(_project), ".blocks", "main.new.ts");
        Assert.Contains("Row 2", File.ReadAllText(aside));
        // The rows are kept all the same.
        Assert.Equal(2, Blocks.Read(_project).Rows.Count);
        // A file without the marker is not Forge's either.
        File.WriteAllText(Src(Blocks.Generated), "// all mine\n");
        Assert.False(Blocks.Save(_project, [Row()]).Written);
    }

    /// <summary>
    /// A rule an older Forge found incomplete is kept but not in its script. The newer Forge knows the rule, so the script
    /// is written again without an edit: when the panel opens, and at an export.
    /// </summary>
    [Fact]
    public void AScriptAnotherForgeMadeFromTheBlocksIsBroughtUpToDate()
    {
        Assert.False(Blocks.Refresh(_project));
        Blocks.Save(_project, [Row()]);
        Assert.False(Blocks.Refresh(_project)); // (it is what the blocks make)
        // As the older Forge left it: the same rows, an empty script, and that script's hash.
        string old = Blocks.Marker + "\n// No complete rows yet: this file does nothing until there is one.\n";
        string json = Path.Combine(ModOverlay.Path(_project), ".blocks", "main.json");
        void Older()
        {
            File.WriteAllText(Src(Blocks.Generated), old);
            File.Delete(Src(Blocks.GeneratedHelpers)); // (an older one wrote the helpers into the script)
            var node = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(json))!;
            node["written"] = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(old)));
            File.WriteAllText(json, node.ToJsonString());
        }
        Older();
        Assert.True(Blocks.Refresh(_project));
        Assert.Contains("Row 1:", File.ReadAllText(Src(Blocks.Generated)));
        // An export does it too, and copies the new script.
        Older();
        var files = ModOverlay.Collect(DumpFolder.Open(SyntheticDump.Write(Path.Combine(_root, "dump"))), _project, LongshotManifest.Toml, "local/test").Files;
        Assert.Contains("Row 1:", System.Text.Encoding.UTF8.GetString(files.First(file => file.Path == "src/" + Blocks.Generated).Data));
        Assert.Contains("export function when(", System.Text.Encoding.UTF8.GetString(files.First(file => file.Path == "src/" + Blocks.GeneratedHelpers).Data));
        // A script changed by hand stays.
        Older();
        File.AppendAllText(Src(Blocks.Generated), "// mine\n");
        Assert.False(Blocks.Refresh(_project));
        Assert.EndsWith("// mine\n", File.ReadAllText(Src(Blocks.Generated)));
    }

    [Fact]
    public void ConvertMakesAScriptOfYoursAndTakesTheBlocksAway()
    {
        Blocks.Save(_project, [Row()]);
        Blocks.Convert(_project, "shop-log.ts");
        string made = File.ReadAllText(Src("shop-log.ts"));
        Assert.StartsWith("// Made from blocks by Ocarina Forge, then converted", made);
        Assert.Contains("when(\"Shop_SelectItemIndex\"", made);
        Assert.False(File.Exists(Src(Blocks.Generated)));
        string main = File.ReadAllText(Src("main.ts"));
        Assert.Contains("./shop-log.ts", main);
        Assert.DoesNotContain("blocks-main.generated", main);
        Assert.False(File.Exists(Blocks.Path(_project)));
        Assert.True(File.Exists(Blocks.Path(_project) + ".bak"));
        Assert.Empty(Blocks.Read(_project).Rows);
        Assert.Contains("state.read", ModScripts.Permissions(_project));
        Assert.Throws<InvalidOperationException>(() => Blocks.Convert(_project, "shop-log.ts"));
        Assert.Throws<InvalidOperationException>(() => Blocks.Convert(_project, "x.generated.ts"));
    }

    [Fact]
    public void ARefusedBlockFileIsLeftAsItIs()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Blocks.Path(_project))!);
        File.WriteAllText(Blocks.Path(_project), "{ not json");
        Assert.Throws<InvalidOperationException>(() => Blocks.Read(_project));
        File.WriteAllText(Blocks.Path(_project), "{\"format\": 99, \"rows\": []}");
        Assert.Throws<InvalidOperationException>(() => Blocks.Read(_project));
        Assert.Equal("{\"format\": 99, \"rows\": []}", File.ReadAllText(Blocks.Path(_project)));
    }

    [LongshotFact]
    public void TheGeneratedCodePassesLongshotsCheckWithItsOwnPermission()
    {
        string program = LongshotFactAttribute.Program();
        Blocks.Save(_project, [Row(), Row(flag: "PlayerStatus.Life", op: "any", text: "life {flag:previous} -> {flag:value} `x` $y")]);
        var result = ScriptCheck.Run(program, _project, "local/test");
        Assert.True(result.Ran && result.Ok, string.Join("; ", result.Problems.Select(item => $"{item.File}:{item.Line} {item.Text}")));
        // Without the permission the same mod fails, so the pass is not a no-op.
        ModScripts.SetPermissions(_project, []);
        Assert.False(ScriptCheck.Run(program, _project, "local/test").Ok);
    }

    [Fact]
    public void ThePaletteNamesTheApiAndPermissionOfEachBlock()
    {
        Assert.Equal("state.read", Blocks.FlagChanges.Permission);
        Assert.All(Blocks.Triggers.Concat(Blocks.Conditions).Concat(Blocks.Actions), kind =>
        {
            Assert.NotEmpty(kind.Api);
            Assert.NotEmpty(kind.Permission);
        });
        // Only what a game run showed is Proven: these blocks, the scaled damage Link takes, and the two triggers the owner's runs fired.
        Assert.All(new[] { Blocks.FlagChanges, Blocks.NewValue, Blocks.WriteLog, Blocks.DamageTaken, Blocks.MapLoads, Blocks.ActorAppears, Blocks.GiveItem },
            kind => Assert.Equal(BlockStatus.Proven, kind.Status));
        Assert.All(new[] { Blocks.ItemGranted, Blocks.FlagIs, Blocks.SetFlag, Blocks.TakeItem, Blocks.Spawn,
            Blocks.ChangeLink }, kind => Assert.Equal(BlockStatus.Preview, kind.Status));
        // The damage others take was seen in an owner's run (2026-12-05).
        Assert.Equal(BlockStatus.Proven, Blocks.DamageDealt.Status);
        // The declared permission is what the detector finds in the code.
        Assert.Equal([Blocks.FlagChanges.Permission], ModScripts.Detect(Blocks.Compile([Row()]).Whole()));
    }

    [Fact]
    public void ARuleHasANameThatDefaultsToItsFlagAndIsKeptOneLine()
    {
        Assert.Equal("Shop_SelectItemIndex", Blocks.NameOf(Row()));
        Assert.Equal("New rule", Blocks.NameOf(Row(flag: " ")));
        Assert.Equal("Log shop stock", Blocks.NameOf(Row() with { Name = "  Log shop stock  " }));
        Assert.Equal("Shop_SelectItemIndex", Blocks.NameOf(Row() with { Name = "   " }));
        Assert.Equal("ab", Blocks.CleanName("a\r\nb"));
        Assert.Equal(Blocks.MaxName, Blocks.CleanName(new string('x', 500)).Length);
    }

    [Fact]
    public void TheNameIsKeptInTheFileAndAFileWithoutOneStillLoads()
    {
        Blocks.Save(_project, [Row() with { Name = "Log shop stock changes" }, Row("Other_Flag")]);
        var read = Blocks.Read(_project).Rows;
        Assert.Equal("Log shop stock changes", read[0].Name);
        Assert.Null(read[1].Name);
        Assert.Contains("\"name\": \"Log shop stock changes\"", File.ReadAllText(Blocks.Path(_project)));
        // Older files have no name at all.
        File.WriteAllText(Blocks.Path(_project), """
            { "format": 1, "rows": [ { "when": { "flag": "Old_Flag" }, "if": { "op": "any", "value": "0" }, "then": { "text": "hi" } } ] }
            """);
        var old = Blocks.Read(_project).Rows;
        Assert.Single(old);
        Assert.Null(old[0].Name);
        Assert.Equal("Old_Flag", Blocks.NameOf(old[0]));
    }

    [Fact]
    public void TheNameIsInTheCodeCommentAndCannotBreakOutOfIt()
    {
        var code = Blocks.Compile([Row() with { Name = "Look\nat this\r// evil();" }]);
        Assert.Contains("// Row 1, Lookat this// evil();: When", code.Whole());
        Assert.DoesNotContain("\n// evil", code.Whole());
        Assert.Contains("// Row 1: When", Blocks.Compile([Row()]).Whole());
    }

    [Fact]
    public void ARowsBadgeIsProvenOrAnErrorWhenItIsNotComplete()
    {
        Assert.Equal(RowBadge.Proven, Blocks.BadgeOf(Row()));
        Assert.Equal(RowBadge.Error, Blocks.BadgeOf(Row(flag: "")));
        Assert.Equal(RowBadge.Error, Blocks.BadgeOf(Row(value: "many")));
    }

    // ---- more than a log line: other triggers, several actions, conditions on flags, damage rules ----

    static BlockRow Of(BlockTrigger when, params BlockAction[] then) => new(when, new ValueCondition("any", "0"), [], [.. then]);

    [Fact]
    public void AMapIsNamedAsTheGameNamesItAndATypoFindsTheMapsLikeIt()
    {
        Assert.Equal("KokiriForest_Child", Blocks.GameMapName("Banc/KokiriForest/KokiriForest_Child_Static.bcett.byml.zs"));
        Assert.Equal("HyruleField_Adult", Blocks.GameMapName(@"Banc\HyruleField\HyruleField_Adult_Dynamic.bcett.byml"));
        Assert.Equal("Title", Blocks.GameMapName("Banc/Title.bcett.byml"));
        string[] maps = ["HyruleField_Child", "KokiriForest_Adult", "KokiriForest_Child", "LinkHouse_Child"];
        Assert.Equal(["KokiriForest_Adult", "KokiriForest_Child"], Blocks.MapsLike("kokiriForest", maps));
        Assert.Equal(["HyruleField_Child", "KokiriForest_Child", "LinkHouse_Child"], Blocks.MapsLike("child", maps).Order().ToList());
        Assert.Empty(Blocks.MapsLike("Lake", maps));
        Assert.Empty(Blocks.MapsLike(" ", maps));
    }

    [Fact]
    public void ItemsAreTheItemActorPacksAndADungeonItemNamesItsDungeon()
    {
        var items = Blocks.GameItemNames(["Pack/Actor/Item_Bomb.pack.zs", "Pack/Actor/Item_Bomb.pack", @"Pack\Actor\Item_BombBag_Large.pack.zs",
            "Pack/Actor/Item_Dungeon_SmallKey.pack.zs", "Pack/Actor/Npc_Kokiri.pack.zs", "Pack/Actor/Item_.pack.zs", "Pack/Actor/Obj_Heart_Piece.pack.zs",
            "Pack/Actor/Weapon_Shield_Hylian.pack.zs", "Pack/Actor/Weapon_Range_Bow.pack.zs", "Pack/Actor/Weapon_PoeHyrule.pack.zs", "Pack/Actor/Armor_Child_Mask_Bunny.pack.zs"]);
        // What Link holds under another name is one too (his shields, the Bow); a weapon that is not his, and a mask (lent), are not.
        Assert.Equal(["Item_Bomb", "Item_BombBag_Large", "Item_Dungeon_SmallKey", "Weapon_Range_Bow", "Weapon_Shield_Hylian"], items);
        Assert.Equal("the Hylian Shield", Blocks.ItemWords("Weapon_Shield_Hylian"));
        Assert.Equal("Bomb Bag Large", Blocks.ItemWords("Item_BombBag_Large"));
        Assert.True(Blocks.KnownItem("Item_Bomb", items));
        Assert.True(Blocks.KnownItem("Item_Dungeon_SmallKey_ForestTemple", items));
        Assert.False(Blocks.KnownItem("Item_Dungeon_BossKey_ForestTemple", items));
        Assert.False(Blocks.KnownItem("item_bomb", items));
        Assert.Equal(["Item_Bomb", "Item_BombBag_Large"], Blocks.NamesLike("bomb", items));
    }

    [Fact]
    public void ConditionsGroupAnyAndAllAndReadTheMapLinkAndItems()
    {
        // The owner's example: when a map loads, if (map X or map Y) and (4 hearts or more than 100 magic).
        var row = Of(new BlockTrigger("map", ""), Blocks.Log("in {map:file}")) with
        {
            And =
            [
                BlockCondition.Of("any", new BlockCondition("map:file", "", "eq", "KokiriForest_Child"), new BlockCondition("map:file", "", "eq", "LinkHouse_Child")),
                BlockCondition.Of("any", new BlockCondition("link:hearts", "", "ge", "4"), new BlockCondition("link:magic", "", "gt", "100")),
            ],
        };
        Assert.Empty(Blocks.ProblemsOf(row));
        string text = Blocks.Compile([row]).Whole();
        Assert.Contains("  if ((state().map === \"KokiriForest_Child\" || state().map === \"LinkHouse_Child\") && (stat(\"life\") >= 16 || magic() > 100)) {", text);
        Assert.Contains("function stat(what: \"life\" | \"maxLife\" | \"rupees\" | \"maxRupees\"): number {", text);
        Assert.Contains("function magic(most = false): number {", text);
        Assert.Contains("import { mapLoaded, state } from \"longshot/game\";", text);
        Assert.Contains("import player from \"longshot/player\";", text);
        Assert.Contains("if (the map is KokiriForest_Child or the map is LinkHouse_Child) and (Link's hearts is at least 4 or Link's magic is more than 100)", Blocks.Describe(row));
        // Magic is read from a flag Longshot does not document: the weakest badge.
        Assert.Equal(RowBadge.Preview, Blocks.BadgeOf(row));

        // (A and B) or C; an item held and Link's age; a group of one needs no brackets.
        var nested = row with
        {
            And =
            [
                BlockCondition.Of("any", BlockCondition.Of("all", new BlockCondition("link:age", "", "eq", "child"), new BlockCondition("item:count", "Item_Bomb", "ge", "1")), new BlockCondition("link:rupees", "", "ne", "0")),
                BlockCondition.Of("all", new BlockCondition("link:maxHearts", "", "lt", "3.5")),
            ],
        };
        Assert.Empty(Blocks.ProblemsOf(nested));
        string more = Blocks.Compile([nested]).Whole();
        Assert.Contains("  if (((state().age === \"child\" && held(\"Item_Bomb\") >= 1) || stat(\"rupees\") !== 0) && stat(\"maxLife\") < 14) {", more);
        Assert.Contains("function held(item: string): number {", more);
        Assert.Contains("import items from \"longshot/items\";", more);
        Assert.Equal(["items.read", "state.read"], ModScripts.Detect(more));
        Assert.Equal(RowBadge.Preview, Blocks.BadgeOf(nested));

        // What each kind of test says is missing.
        string Say(params BlockCondition[] and) => string.Join(" | ", Blocks.ProblemsOf(row with { And = [.. and] }));
        Assert.Contains("Condition 1: name the map", Say(new BlockCondition("map:file", "", "eq", "")));
        Assert.Contains("child or adult", Say(new BlockCondition("link:age", "", "eq", "old")));
        Assert.Contains("quarters", Say(new BlockCondition("link:hearts", "", "ge", "1.3")));
        Assert.Contains("whole number", Say(new BlockCondition("link:magic", "", "ge", "1.5")));
        Assert.Contains("name the item", Say(new BlockCondition("item:count", "", "ge", "1")));
        Assert.Contains("choose how it is compared", Say(new BlockCondition("map:file", "", "gt", "KokiriForest_Child")));
        Assert.Contains("choose what to test", Say(new BlockCondition("weather", "", "eq", "1")));
        Assert.Contains("A group has no conditions", Say(BlockCondition.Of("any")));
        Assert.Contains("Choose whether a group", Say(new BlockCondition("", "", "", "", "some", [Blocks.NewTest()])));
        Assert.Contains("at most 3 deep", Say(BlockCondition.Of("any", BlockCondition.Of("all", BlockCondition.Of("any", BlockCondition.Of("all", Blocks.NewTest("link:age")))))));
        Assert.Contains("At most 12 conditions", Say([.. Enumerable.Range(0, 13).Select(_ => Blocks.NewTest("link:age"))]));
        Assert.Contains("Condition 2: name the flag", Say(Blocks.NewTest("link:age"), BlockCondition.Of("any", new BlockCondition("flag", "", "eq", "1"))));
        Assert.All(Blocks.Subjects, subject => Assert.Empty(Say(Blocks.NewTest(subject.Id) with
        {
            Arg = subject.Id is "flag" or "quest" or "screen" or "map-sound" or "defeated" ? "A" : Blocks.NewTest(subject.Id).Arg, Value = subject.Id == "area" ? "Gate" : Blocks.NewTest(subject.Id).Value,
        })));
    }

    [Fact]
    public void ConditionsChangeByTheirPathAndAFormatThreeFlagTestIsRead()
    {
        List<BlockCondition> tree = [Blocks.NewTest("link:age"), BlockCondition.Of("any", Blocks.NewTest("map:file"))];
        var added = Blocks.AddAt(tree, [1], Blocks.NewTest("link:hearts"));
        Assert.Equal(["map:file", "link:hearts"], added[1].Children.Select(item => item.Subject));
        Assert.Equal(3, Blocks.Tests(Blocks.AddAt(tree, [], Blocks.NewTest())).Count());
        var changed = Blocks.ChangeAt(added, [1, 1], item => item with { Value = "5" });
        Assert.Equal("5", changed[1].Children[1].Value);
        Assert.Equal("3", added[1].Children[1].Value);
        Assert.Single(Blocks.ChangeAt(added, [1, 0], _ => null)[1].Children);
        Assert.Single(Blocks.ChangeAt(added, [0], _ => null));
        Assert.Equal(2, Blocks.ChangeAt(added, [5], _ => null).Count);

        Directory.CreateDirectory(Path.GetDirectoryName(Blocks.Path(_project))!);
        File.WriteAllText(Blocks.Path(_project), """
            { "format": 3, "rows": [ { "when": { "kind": "map", "arg": "" }, "if": { "op": "any", "value": "0" },
              "and": [ { "flag": "Old_Flag", "op": "gt", "value": "2" } ], "then": [ { "kind": "log", "text": "hi" } ] } ] }
            """);
        var read = Blocks.Read(_project);
        Assert.Equal(BlockCondition.Flag("Old_Flag", "gt", "2"), Assert.Single(read.Rows[0].And) with { Items = null });
        Assert.Contains("read(\"Old_Flag\") > 2", Blocks.Compile(read.Rows).Whole());
        // Groups go through undo's text and the file.
        var grouped = read.Rows[0] with { And = [BlockCondition.Of("any", Blocks.NewTest("map:file"), Blocks.NewTest("link:age"))] };
        var (back, _) = Blocks.DeserializeAll(Blocks.Serialize([grouped]));
        Assert.Equal(Blocks.Describe(grouped), Blocks.Describe(back[0]));
        Blocks.Save(_project, [grouped]);
        Assert.Equal(Blocks.Describe(grouped), Blocks.Describe(Blocks.Read(_project).Rows[0]));
    }

    /// <summary>Saves the rows, then runs one test file against them in Longshot's fake game (<c>mod test</c>).</summary>
    void RunFake(string program, List<BlockRow> rows, string test)
    {
        Blocks.Save(_project, rows, []);
        string mod = Path.Combine(_project, "fake-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(Path.Combine(mod, "src"));
        Directory.CreateDirectory(Path.Combine(mod, "test"));
        foreach (string file in Directory.EnumerateFiles(ModScripts.Path(_project)))
            File.Copy(file, Path.Combine(mod, "src", Path.GetFileName(file)));
        File.WriteAllBytes(Path.Combine(mod, LongshotManifest.Toml), LongshotManifest.New(LongshotManifest.Toml, "local/test", "Test",
            new ModManifest(Entry: ModScripts.Entry, ScriptPermissions: ModScripts.Permissions(_project))));
        File.WriteAllText(Path.Combine(mod, "test", "blocks.test.ts"), test);
        var start = new System.Diagnostics.ProcessStartInfo(program) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (string argument in new[] { "mod", "test", mod }) start.ArgumentList.Add(argument);
        start.Environment["LONGSHOT_CACHE"] = Path.Combine(_project, "fake-cache");
        using var process = System.Diagnostics.Process.Start(start)!;
        var errors = process.StandardError.ReadToEndAsync();
        string output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        Assert.True(process.ExitCode == 0, output + errors.Result);
    }

    static BlockAction Spawn(string type, BlockPlace at) => new("spawn", Name: type, At: at);

    [Fact]
    public void AnActorAppearsNearLinkAtAPointOrAtAPlacedActorAndFormatFourSpawnIsAlongX()
    {
        // The list: every pack is a name the game has; the spawn list offers enemies, characters, objects, items …
        var every = Blocks.GameActorNames(["Pack/Actor/Enemy_Octorok.pack.zs", @"Pack\Actor\Land_Kokiri_01.pack.zs", "Pack/Actor/Npc_Kokiri_001.pack",
            "Pack/Actor/TBox_Normal.pack.zs", "Pack/Actor/Enemy_Octorok.pack"]);
        Assert.Equal(["Enemy_Octorok", "Land_Kokiri_01", "Npc_Kokiri_001", "TBox_Normal"], every);
        Assert.Equal(["enemy", null, "character", "chest"], every.Select(Blocks.SpawnKind));
        var front = Spawn("Enemy_Octorok", new BlockPlace("link", "front", "2", "toward"));
        var point = Spawn("Obj_Pot_A_01", new BlockPlace("point", Map: "KokiriForest_Child", X: "1.5", Y: "0", Z: "-2"));
        var placed = Spawn("Enemy_Octorok", new BlockPlace("placement", Map: "KokiriForest_Child", X: "4", Y: "1", Z: "5", Facing: "link", Label: "Obj_GossipStone_A_01"));
        var row = Of(new BlockTrigger("map", ""), front, point, placed);
        Assert.Empty(Blocks.ProblemsOf(row));
        string text = Blocks.Compile([row]).Whole();
        Assert.Contains("spawnAt(\"Enemy_Octorok\", () => near(\"front\", 2, \"toward\"));", text);
        Assert.Contains("spawnAt(\"Obj_Pot_A_01\", () => at(\"KokiriForest_Child\", 1.5, 0, -2, \"none\"));", text);
        Assert.Contains("spawnAt(\"Enemy_Octorok\", () => at(\"KokiriForest_Child\", 4, 1, 5, \"link\"));", text);
        Assert.Contains("function near(side: string, metres: number, facing: string): Spot | null {", text);
        Assert.Contains("function at(map: string, x: number, y: number, z: number, facing: string): Spot | null {", text);
        Assert.Equal(["actors.read", "actors.spawn", "state.read"], ModScripts.Detect(text));
        // Only the helpers a place needs are written.
        Assert.DoesNotContain("function at(", Blocks.Compile([Of(new BlockTrigger("map", ""), front)]).Whole());
        Assert.DoesNotContain("function near(", Blocks.Compile([Of(new BlockTrigger("map", ""), point)]).Whole());

        Assert.Contains("make Enemy_Octorok appear 2 metres in front of Link, facing Link", Blocks.Describe(row));
        Assert.Contains("make Obj_Pot_A_01 appear at (1.5, 0, -2) in KokiriForest_Child", Blocks.Describe(row));
        Assert.Contains("make Enemy_Octorok appear at Obj_GossipStone_A_01 in KokiriForest_Child, facing the way Link faces", Blocks.Describe(row));

        string One(BlockAction action) => string.Join(" | ", Blocks.ProblemsOf(Of(new BlockTrigger("map", ""), action)));
        Assert.Contains("ick the point", One(Spawn("Obj_Pot_A_01", new BlockPlace("point"))));
        Assert.Contains("ick the actor", One(Spawn("Obj_Pot_A_01", new BlockPlace("placement"))));
        Assert.Contains("three numbers", One(Spawn("Obj_Pot_A_01", new BlockPlace("point", Map: "KokiriForest_Child", X: "a"))));
        Assert.Contains("from 0 to 1000", One(Spawn("Obj_Pot_A_01", new BlockPlace("link", "front", "-1"))));
        Assert.Contains("which side of Link", One(Spawn("Obj_Pot_A_01", new BlockPlace("link", "under"))));
        Assert.Contains("which way it faces", One(Spawn("Obj_Pot_A_01", new BlockPlace(Facing: "up"))));
        Assert.Contains("where it appears", One(Spawn("Obj_Pot_A_01", new BlockPlace("sky"))));

        // Format 4's spawn was a number of metres from Link along the map's x axis.
        Directory.CreateDirectory(Path.GetDirectoryName(Blocks.Path(_project))!);
        File.WriteAllText(Blocks.Path(_project), """
            { "format": 4, "rows": [ { "when": { "kind": "map", "arg": "" }, "if": { "op": "any", "value": "0" }, "and": [],
              "then": [ { "kind": "spawn", "name": "Enemy_Octorok", "number": "3" } ] } ] }
            """);
        var read = Blocks.Read(_project);
        Assert.Equal(new BlockPlace("link", "x", "3", "none"), read.Rows[0].Then[0].At);
        Assert.Contains("near(\"x\", 3, \"none\")", Blocks.Compile(read.Rows).Whole());
    }

    /// <summary>The places, worked out by Longshot's own engine.</summary>
    [LongshotFact]
    public void AnActorAppearsWhereItsPlaceSaysInLongshotsFakeGame()
    {
        var front = Spawn("Enemy_Octorok", new BlockPlace("link", "front", "2", "toward"));
        string program = LongshotFactAttribute.Program();
        // In the fake game: Link at (10, 0, 20) facing +x (yaw 90). Two metres in front is (12, 0, 20), facing back at him
        // (yaw -90); one metre to his right is (10, 0, 19) (at yaw 0 his right is +x); a point of another map makes nothing.
        var fake = new List<BlockRow>
        {
            Of(new BlockTrigger("map", "test-field"), front, Spawn("Obj_Pot_A_01", new BlockPlace("link", "right", "1")),
                Spawn("Obj_Pot_A_01", new BlockPlace("point", Map: "test-field", X: "1", Y: "2", Z: "3", Facing: "link")),
                Spawn("Obj_Pot_A_01", new BlockPlace("point", Map: "test-shop", X: "7", Y: "7", Z: "7"))),
        };
        Assert.All(Blocks.Compile(fake).Problems, list => Assert.Empty(list));
        RunFake(program, fake, """
            export default {
              "places": { fake: true, run: async (game, assert) => {
                game.setPlayer({ life: 12, maxLife: 12, position: { x: 10, y: 0, z: 20 } });
                // (the fake game's own Link has no rotation: a second actor of his type carries it)
                game.setActor("Player", { type: "Player", position: { x: 10, y: 0, z: 20 }, rotation: { yaw: 90, pitch: 0, roll: 0 } });
                await game.frames(2);
                game.enterMap("test-field");
                // (the game makes a spawn at Link's update once its play clock ticked after the ask: up to a second)
                await game.frames(70);
                const live = game.spawned.live;
                assert.equal(live.length, 3, JSON.stringify(game.logs.map((l) => l.text)) + " " + JSON.stringify(game.spawned));
                const near = (p, x, y, z) => Math.abs(p.x - x) < 0.001 && Math.abs(p.y - y) < 0.001 && Math.abs(p.z - z) < 0.001;
                assert.ok(live.some((a) => a.type === "Enemy_Octorok" && near(a.position, 12, 0, 20) && Math.abs(a.rotation.yaw + 90) < 0.001), JSON.stringify(live));
                assert.ok(live.some((a) => a.type === "Obj_Pot_A_01" && near(a.position, 10, 0, 19)), JSON.stringify(live));
                assert.ok(live.some((a) => near(a.position, 1, 2, 3) && Math.abs(a.rotation.yaw - 90) < 0.001), JSON.stringify(live));
                assert.ok(!live.some((a) => near(a.position, 7, 7, 7)));
                assert.ok(game.logs.some((l) => l.text.includes("the place is in test-shop")));
              } },
            };
            """);
    }

    static BlockAction Link(string property, string op, string number) => new("link", Name: property, Number: number, Op: op);

    [Fact]
    public void AnAddedLogLineSuitsTheRulesTrigger()
    {
        foreach (var trigger in Blocks.TriggerKinds)
        {
            var added = Blocks.NewAction("log", trigger.Kind);
            Assert.Equal(Blocks.NewRow(trigger.Kind, "", null).Then[0], added);
            Assert.All(Regex.Matches(added.Text, @"\{(\w+)\}"), hole => Assert.Contains(hole.Groups[1].Value, Blocks.HolesOf(trigger.Kind)));
        }
    }

    [Fact]
    public void AChangeOfLinkReadsLikeCodeAndAFormatTwoSetIsReadAsOne()
    {
        Assert.Contains("decrease Link's hearts by 0.5", Blocks.Describe(Of(new BlockTrigger("map", ""), Link("hearts", "sub", "0.5"))));
        var made = Blocks.NewAction("link");
        Assert.Empty(Blocks.ProblemsOf(Of(new BlockTrigger("map", ""), made)));
        // Format 2 set Link's hearts and rupees with an action of each; format 3 has one that sets, increases or decreases.
        Directory.CreateDirectory(Path.GetDirectoryName(Blocks.Path(_project))!);
        File.WriteAllText(Blocks.Path(_project), """
            { "format": 2, "rows": [ { "when": { "kind": "map", "arg": "" }, "if": { "op": "any", "value": "0" }, "and": [],
              "then": [ { "kind": "set-life", "number": "2.5" }, { "kind": "set-rupees", "number": "50" }, { "kind": "log", "text": "hi" } ] } ] }
            """);
        var read = Blocks.Read(_project);
        Assert.Equal(Blocks.Format, read.Format);
        Assert.Equal([Link("hearts", "set", "2.5"), Link("rupees", "set", "50"), Blocks.Log("hi")], read.Rows[0].Then);
        Assert.Empty(Blocks.ProblemsOf(read.Rows[0]));
        // Undo's text has no format and is not changed by the reading.
        var (back, _) = Blocks.DeserializeAll(Blocks.Serialize(read.Rows));
        Assert.Equal(read.Rows[0].Then, back[0].Then);
    }

    [Fact]
    public void AFlagCanBeSetAnItemGivenAndAnActorMadeAppearByOneRule()
    {
        var row = Of(new BlockTrigger("flag", "Shop_SelectItemIndex"),
            new BlockAction("set-flag", Name: "My_Flag", Number: "1"), new BlockAction("give-item", Name: "Item_Bomb", Number: "5"),
            new BlockAction("spawn", Name: "Enemy_Octorok", At: new BlockPlace("link", "x", "3")), Blocks.Log("done"));
        var code = Blocks.Compile([row]);
        Assert.Empty(code.Problems[0]);
        string text = code.Whole();
        Assert.Contains("import { flags, flagChanged, mapLoaded, state, update } from \"longshot/game\";", text);
        Assert.Contains("import items from \"longshot/items\";", text);
        Assert.Contains("import player from \"longshot/player\";", text);
        Assert.Contains("import actors from \"longshot/actors\";", text);
        Assert.Contains("  setFlag(\"My_Flag\", 1);\n  giveItem(\"Item_Bomb\", 5);\n  spawnAt(\"Enemy_Octorok\", () => near(\"x\", 3, \"none\"));\n  log.info(`done`);", text);
        Assert.Equal(["actors.read", "actors.spawn", "items.grant", "items.read", "state.read", "state.write"], ModScripts.Detect(text));
    }

    [Fact]
    public void HeartsAreWrittenInQuartersAndAItemCanBeTaken()
    {
        string text = Blocks.Compile([Of(new BlockTrigger("map", ""), Link("hearts", "set", "2.5"), Link("hearts", "sub", "0.25"),
            Link("rupees", "add", "99"), new BlockAction("take-item", Name: "Item_Bomb", Number: "2"))]).Whole();
        Assert.Contains("changeLink(\"life\", \"set\", 10);", text);
        Assert.Contains("changeLink(\"life\", \"sub\", 1);", text);
        // (an increase of his rupees is given, as one he picks up)
        Assert.Contains("giveRupees(99);", text);
        // Kept within Link's limits when the change is made: a quarter heart to his most, 0 to his wallet.
        Assert.Contains("if (what === \"life\") range = [now.life, op === \"set\" ? 0 : 1, now.maxLife ?? 80];", text);
        Assert.Contains("else range = [now.rupees, 0, now.maxRupees ?? 999];", text);
        Assert.Contains("const value = Math.min(Math.max(wanted, range[1]), range[2]);", text);
        // No magic asked for: no flags read for it, and the game module's flags are not imported.
        Assert.DoesNotContain("PlayerStatus.MP", text);
        Assert.DoesNotContain("import { flags", text);
        // Magic is the game's PlayerStatus.MP counter, kept from 0 to PlayerStatus.MPMax.
        string magic = Blocks.Compile([Of(new BlockTrigger("map", ""), Link("magic", "add", "12"))]).Whole();
        Assert.Contains("changeLink(\"magic\", \"add\", 12);", magic);
        Assert.Contains("range = [flags.get(\"PlayerStatus.MP\"), 0, flags.get(\"PlayerStatus.MPMax\")];", magic);
        Assert.Contains("flags.set(\"PlayerStatus.MP\", value)", magic);
        Assert.Contains("import { flags, state, update } from \"longshot/game\";", magic);
        Assert.Contains("state.write", ModScripts.Detect(magic));
        // Not in Longshot's docs, but run in a game (2026-12-07, v4.0.0's #3123): set, decreased and increased, each held.
        Assert.Equal(BlockStatus.Proven, Blocks.ChangeMagic.Status);
        Assert.Equal(RowBadge.Proven, Blocks.BadgeOf(Of(new BlockTrigger("map", ""), Link("magic", "add", "12"))));
        Assert.Equal(RowBadge.Proven, Blocks.BadgeOf(Of(new BlockTrigger("map", ""), Link("rupees", "sub", "12"))));
        Assert.Equal(RowBadge.Proven, Blocks.BadgeOf(Of(new BlockTrigger("map", ""), Link("rupees", "add", "12"))));
        Assert.Contains("takeItem(\"Item_Bomb\", 2);", text);
        // items.remove needs the items.grant permission, which the detector has to see.
        Assert.Contains("items.grant", ModScripts.Detect(text));
        Assert.Contains("state.write", ModScripts.Detect(text));
    }

    [Fact]
    public void AMapAndAnItemTriggerFilterOnTheirNameAndFillTheirOwnHoles()
    {
        string text = Blocks.Compile(
        [
            Of(new BlockTrigger("map", "KokiriForest"), Blocks.Log("in {map:file} from {map:from}")),
            Of(new BlockTrigger("item", ""), Blocks.Log("got {item:got} {item:file}")),
            Of(new BlockTrigger("item", "Item_Bomb"), Blocks.Log("bomb")),
        ]).Text;
        Assert.Contains("mapLoaded.on((e) => {\n  if (e.map === \"KokiriForest\") {\n    log.info(`in ${e.map} from ${e.from}`);\n  }\n});", text);
        Assert.Contains("items.granted.on((e) => {\n  log.info(`got ${e.count} ${e.item}`);\n});", text);
        Assert.Contains("if (e.item === \"Item_Bomb\") {", text);
        // No flag trigger: nothing is listened to by name, and the flag helper is not written.
        Assert.DoesNotContain("flagChanged", text);
        Assert.DoesNotContain("function listen", text);
        Assert.Equal(["items.read", "state.read"], ModScripts.Detect(text));
    }

    [Fact]
    public void AnAndConditionReadsAnotherFlagWhenTheRuleRuns()
    {
        var row = Row() with { And = [BlockCondition.Flag("Other_Flag", "eq", "1"), BlockCondition.Flag("Third", "gt", "2.5")] };
        string text = Blocks.Compile([row]).Whole();
        Assert.Contains("function read(flag: string): number {", text);
        Assert.Contains("  if (e.value > 0 && read(\"Other_Flag\") === 1 && read(\"Third\") > 2.5) {", text);
        Assert.Contains("and Other_Flag is equal to 1 and Third is more than 2.5", Blocks.Describe(row));
        Assert.Contains("Condition 1: the number to compare", string.Join(" ", Blocks.ProblemsOf(row with { And = [BlockCondition.Flag("A", "gt", "x")] })));
        Assert.Contains("Condition 1: choose how", string.Join(" ", Blocks.ProblemsOf(row with { And = [BlockCondition.Flag("A", "any", "1")] })));
    }

    [Fact]
    public void TheHolesOfALogLineFollowTheTrigger()
    {
        Assert.Contains("{flag:previous} is not known here", Blocks.ProblemsOf(Of(new BlockTrigger("map", ""), Blocks.Log("{flag:previous}")))[0]);
        // Another trigger's own hole is not known; a value any rule reads is ({map:file} on a flag's rule is the map now).
        Assert.Contains("{item:got} is not known here", Blocks.ProblemsOf(Row(text: "{item:got}"))[0]);
        Assert.Empty(Blocks.ProblemsOf(Row(text: "{map:file}")));
        Assert.Empty(Blocks.ProblemsOf(Of(new BlockTrigger("item", "Item_Bomb"), Blocks.Log("{item:file} x{item:got}"))));
    }

    [Fact]
    public void EachKindOfActionSaysWhatIsMissing()
    {
        string One(BlockAction action) => string.Join(" | ", Blocks.ProblemsOf(Of(new BlockTrigger("map", ""), action)));
        Assert.Contains("ame the flag to set", One(new BlockAction("set-flag", Number: "1")));
        Assert.Contains("whole number", One(new BlockAction("set-flag", Name: "A", Number: "1.5")));
        Assert.Contains("ame the item", One(new BlockAction("give-item", Name: "Item Bomb", Number: "1")));
        Assert.Contains("1 to 999", One(new BlockAction("give-item", Name: "Item_Bomb", Number: "0")));
        Assert.Contains("ame the actor's type", One(new BlockAction("spawn", Name: "", At: new BlockPlace())));
        Assert.Contains("quarters", One(Link("hearts", "add", "2.3")));
        Assert.Contains("from 0 to 20", One(Link("hearts", "set", "21")));
        // Setting Link's hearts to 0 is a trap's instant fall; a change is at least a quarter heart.
        Assert.Empty(Blocks.ProblemsOf(Of(new BlockTrigger("map", ""), Link("hearts", "set", "0"))));
        Assert.Contains("from 0.25 to 20", One(Link("hearts", "sub", "0")));
        Assert.Contains("whole number", One(Link("rupees", "set", "1.5")));
        Assert.Contains("from 1 to 9999", One(Link("rupees", "sub", "0")));
        Assert.Contains("whole number", One(Link("magic", "add", "2.5")));
        Assert.Contains("from 1 to 1000", One(Link("magic", "sub", "0")));
        Assert.Empty(One(Link("magic", "set", "0")));
        Assert.Empty(One(Link("rupees", "set", "0")));
        Assert.Contains("hoose what of Link", One(Link("luck", "set", "1")));
        Assert.Contains("hoose to set, increase or decrease", One(Link("hearts", "double", "1")));
        Assert.Contains("hoose what to do", One(new BlockAction("dance")));
        Assert.Contains("Add something to do", string.Join(" ", Blocks.ProblemsOf(new BlockRow(new BlockTrigger("map", ""), new ValueCondition("any", "0"), [], []))));
        Assert.Empty(One(new BlockAction("give-item", Name: "Item_Bomb", Number: "5")));
    }

    [Fact]
    public void ADamageRuleBecomesARuleOfTheRulesModule()
    {
        var rules = new[]
        {
            new DamageBlock("taken", "", "Enemy_Octorok", "4", "", "", ""),
            new DamageBlock("dealt", "Enemy_Keese", "", "", "2", "1", "40"),
        };
        var code = Blocks.Compile([], rules);
        Assert.All(code.Problems, list => Assert.Empty(list));
        Assert.Contains("import { damageDealt, damageTaken } from \"longshot/rules\";", code.Whole());
        Assert.Contains("damageTaken.add({\n  scale: 4,\n  where: { source: { owner: \"Enemy_Octorok\" } },\n});", code.Whole());
        Assert.Contains("damageDealt.add({\n  add: 2,\n  min: 1,\n  max: 40,\n  where: { target: \"Enemy_Keese\" },\n});", code.Whole());
        Assert.NotNull(code.Lines[0]);
        Assert.NotNull(code.Lines[1]);
        Assert.Equal(["state.write"], ModScripts.Detect(code.Whole()));
        Assert.DoesNotContain("longshot/log", code.Whole());
        Assert.DoesNotContain("listen", code.Whole());
    }

    [Fact]
    public void ADamageRuleSaysWhatIsMissingAndRulesAndRowsShareOneListOfProblems()
    {
        Assert.Contains("Say what the rule does", string.Join(" ", Blocks.ProblemsOf(new DamageBlock("taken", "", "", "", "", "", ""))));
        Assert.Contains("0 to 1000", string.Join(" ", Blocks.ProblemsOf(new DamageBlock("taken", "", "", "1001", "", "", ""))));
        Assert.Contains("whole number", string.Join(" ", Blocks.ProblemsOf(new DamageBlock("taken", "", "", "", "1.5", "", ""))));
        Assert.Contains("cannot be more", string.Join(" ", Blocks.ProblemsOf(new DamageBlock("taken", "", "", "", "", "9", "3"))));
        Assert.Contains("type name", string.Join(" ", Blocks.ProblemsOf(new DamageBlock("taken", "", "a b", "2", "", "", ""))));
        var code = Blocks.Compile([Row(flag: "")], [new DamageBlock("taken", "", "", "2", "", "", "")]);
        Assert.Equal(2, code.Problems.Count);
        Assert.NotEmpty(code.Problems[0]);
        Assert.Empty(code.Problems[1]);
        Assert.Null(code.Lines[0]);
        Assert.NotNull(code.Lines[1]);
    }

    [Fact]
    public void ADamageRuleIsProvenButForHitsToOneTypeTheRestIsPreview()
    {
        // The owner's run (2026-12-05): both sides, multiply, add, at least and at most, with a kind of damage.
        Assert.Equal(RowBadge.Proven, Blocks.BadgeOf(new DamageBlock("taken", "", "Enemy_Octorok", "4", "", "", "")));
        Assert.Equal(RowBadge.Proven, Blocks.BadgeOf(new DamageBlock("taken", "", "", "2", "1", "4", "6", With: "body")));
        Assert.Equal(RowBadge.Proven, Blocks.BadgeOf(new DamageBlock("dealt", "", "", "4", "0", "4", "8", With: "smallWeapon")));
        Assert.Equal(RowBadge.Preview, Blocks.BadgeOf(new DamageBlock("dealt", "Enemy_Keese", "", "2", "", "", "")));
        Assert.Equal(["only hits to Enemy_Keese"], Blocks.Unconfirmed(new DamageBlock("dealt", "Enemy_Keese", "", "2", "", "", "")));
        Assert.Equal(RowBadge.Error, Blocks.BadgeOf(new DamageBlock("taken", "", "", "", "", "", "")));
        Assert.Equal(RowBadge.Proven, Blocks.BadgeOf(Row()));
        Assert.Equal(RowBadge.Proven, Blocks.BadgeOf(Of(new BlockTrigger("map", ""), Blocks.Log("x"))));
        Assert.Empty(Blocks.Unconfirmed(new DamageBlock("taken", "", "", "", "2", "1", "")));
        Assert.Equal(RowBadge.Preview, Blocks.BadgeOf(Row() with { Then = [Blocks.Log("x"), new BlockAction("take-item", Name: "Item_Bomb", Number: "1")] }));
    }

    [Fact]
    public void RulesAreKeptInTheFileUndoCarriesThemAndAFormatOneFileLoads()
    {
        var rows = new List<BlockRow> { Of(new BlockTrigger("item", "Item_Bomb"), new BlockAction("set-flag", Name: "Got_Bomb", Number: "1")) };
        var rules = new List<DamageBlock> { new("dealt", "Enemy_Keese", "", "0.5", "", "", "", "Weak keese") };
        Blocks.Save(_project, rows, rules);
        var read = Blocks.Read(_project);
        Assert.Equal(Blocks.Serialize(rows, rules), Blocks.Serialize(read.Rows, read.AllRules));
        var (backRows, backRules) = Blocks.DeserializeAll(Blocks.Serialize(rows, rules));
        Assert.Equal("Item_Bomb", backRows[0].When.Arg);
        Assert.Equal("Weak keese", backRules[0].Name);
        Assert.Contains($"\"format\": {Blocks.Format}", File.ReadAllText(Blocks.Path(_project)));
        // Format 1 had one flag, one condition and one log line to a row.
        File.WriteAllText(Blocks.Path(_project), """
            { "format": 1, "rows": [ { "when": { "flag": "Old_Flag" }, "if": { "op": "gt", "value": "2" }, "then": { "text": "hi {flag:value}" }, "name": "Old" } ] }
            """);
        var old = Blocks.Read(_project);
        Assert.Equal(Blocks.Format, old.Format);
        Assert.Equal(new BlockTrigger("flag", "Old_Flag"), old.Rows[0].When);
        Assert.Equal("gt", old.Rows[0].If.Op);
        Assert.Equal("hi {flag:value}", Assert.Single(old.Rows[0].Then).Text);
        Assert.Empty(old.Rows[0].And);
        Assert.Empty(old.AllRules);
        Assert.Empty(Blocks.ProblemsOf(old.Rows[0]));
    }

    [Fact]
    public void ConvertKeepsTheDamageRulesToo()
    {
        Blocks.Save(_project, [], [new DamageBlock("taken", "", "Enemy_Octorok", "4", "", "", "")]);
        Blocks.Convert(_project, "mine.ts");
        Assert.Contains("damageTaken.add({", File.ReadAllText(Src("mine.ts")));
        Assert.Contains("state.write", ModScripts.Permissions(_project));
    }

    [LongshotFact]
    public void EveryNewBlockPassesLongshotsCheckWithItsPermissions()
    {
        string program = LongshotFactAttribute.Program();
        var rows = new List<BlockRow>
        {
            Row() with { And = [BlockCondition.Flag("PlayerStatus.Life", "gt", "4")], Then =
            [
                Blocks.Log("{flag:value}"), new BlockAction("set-flag", Name: "My_Flag", Number: "1"), new BlockAction("give-item", Name: "Item_Bomb", Number: "5"),
                new BlockAction("take-item", Name: "Item_Bomb", Number: "1"), new BlockAction("spawn", Name: "Enemy_Octorok", At: new BlockPlace("link", "front", "3", "toward")),
                Link("hearts", "set", "3.5"), Link("hearts", "sub", "0.5"), Link("rupees", "add", "20"),
            ] },
            Of(new BlockTrigger("map", "KokiriForest"), Blocks.Log("in {map:file} from {map:from}"), Link("magic", "sub", "4"),
                new BlockAction("spawn", Name: "Obj_Pot_A_01", At: new BlockPlace("point", Map: "KokiriForest_Child", X: "1.5", Y: "0", Z: "-2", Facing: "link"))) with
            {
                And =
                [
                    BlockCondition.Of("any", new BlockCondition("map:file", "", "eq", "KokiriForest_Child"), new BlockCondition("link:age", "", "ne", "adult")),
                    BlockCondition.Of("any", new BlockCondition("link:hearts", "", "ge", "4"), new BlockCondition("link:magic", "", "gt", "100"),
                        BlockCondition.Of("all", new BlockCondition("item:count", "Item_Bomb", "ge", "1"), new BlockCondition("link:rupees", "", "le", "50"), new BlockCondition("link:maxHearts", "", "eq", "3"))),
                ],
            },
            Of(new BlockTrigger("item", "Item_Bomb"), Blocks.Log("got {item:got} {item:file}")),
        };
        var rules = new List<DamageBlock>
        {
            new("taken", "", "Enemy_Octorok", "4", "1", "1", "40"), new("dealt", "Enemy_Keese", "", "", "-2", "", ""),
        };
        Assert.All(Blocks.Compile(rows, rules).Problems, list => Assert.Empty(list));
        Blocks.Save(_project, rows, rules);
        var result = ScriptCheck.Run(program, _project, "local/test");
        Assert.True(result.Ran && result.Ok, string.Join("; ", result.Problems.Select(item => $"{item.File}:{item.Line} {item.Text}")));
        // The permissions the code needs are all ticked by saving, and the check fails without them.
        var needed = ModScripts.DetectAll(_project);
        Assert.All(needed, permission => Assert.Contains(permission, ModScripts.Permissions(_project)));
        ModScripts.SetPermissions(_project, []);
        Assert.False(ScriptCheck.Run(program, _project, "local/test").Ok);
    }

    static List<BlockRow> RowsForWaiting()
    {
        // In the field: 1 heart, then 5 fewer (kept at a quarter heart), then half a heart more. In the shop: 20 hearts and
        // 9999 rupees more, kept at Link's most and his wallet.
        var row = Of(new BlockTrigger("map", "test-field"), Link("hearts", "set", "1"), Link("hearts", "sub", "5"),
            Link("hearts", "add", "0.5"), Link("rupees", "set", "20"), Link("magic", "sub", "30"), Link("magic", "add", "5"));
        var shop = Of(new BlockTrigger("map", ""), Link("hearts", "add", "20"), Link("rupees", "add", "9999"), Link("magic", "add", "999")) with
        {
            And = [BlockCondition.Of("any", new BlockCondition("map:file", "", "eq", "test-nowhere"), new BlockCondition("map:file", "", "eq", "test-shop")), new BlockCondition("link:hearts", "", "ge", "0.5")],
        };
        // Never true in the shop (3 quarters is less than 99 hearts): its rupees are not taken.
        var never = Of(new BlockTrigger("map", ""), Link("rupees", "set", "0")) with
        {
            And = [new BlockCondition("map:file", "", "eq", "test-shop"), BlockCondition.Of("any", new BlockCondition("link:hearts", "", "ge", "19"), new BlockCondition("link:magic", "", "gt", "999"))],
        };
        return [row, shop, never];
    }

    [Fact]
    public void AChangeAskedForOutsidePlayWaitsForPlay()
    {
        var rows = RowsForWaiting();
        string text = Blocks.Compile(rows).Whole();
        Assert.Contains("import { flags, state, update } from \"longshot/game\";", text);
        Assert.Contains("if (waiting.length === 0 && state().mode === \"play\") change();", text);
        // A given item waits in the game's own queue, so it needs none of this.
        Assert.DoesNotContain("inPlay", Blocks.Compile([Of(new BlockTrigger("map", ""), new BlockAction("give-item", Name: "Item_Bomb", Number: "1"))]).Whole());
    }

    /// <summary>A change asked for in an event is made when play goes on.</summary>
    [LongshotFact]
    public void AChangeAskedForOutsidePlayWaitsInLongshotsFakeGame()
    {
        string program = LongshotFactAttribute.Program();

        // Run it in Longshot's fake game: a map loads while an event holds the game (mode "movie"), then play goes on.
        Blocks.Save(_project, RowsForWaiting(), []);
        string mod = Path.Combine(_project, "fake-mod");
        Directory.CreateDirectory(Path.Combine(mod, "src"));
        Directory.CreateDirectory(Path.Combine(mod, "test"));
        foreach (string file in Directory.EnumerateFiles(ModScripts.Path(_project)))
            File.Copy(file, Path.Combine(mod, "src", Path.GetFileName(file)));
        File.WriteAllBytes(Path.Combine(mod, LongshotManifest.Toml), LongshotManifest.New(LongshotManifest.Toml, "local/test", "Test",
            new ModManifest(Entry: ModScripts.Entry, ScriptPermissions: ModScripts.Permissions(_project))));
        File.WriteAllText(Path.Combine(mod, "test", "wait.test.ts"), """
            import player from "longshot/player";
            export default {
              "waits for play": { fake: true, run: async (game, assert) => {
                game.setPlayer({ life: 12, maxLife: 12, rupees: 0, maxRupees: 99 });
                game.setFlag("PlayerStatus.MP", 20, { kind: "int" });
                game.setFlag("PlayerStatus.MPMax", 48, { kind: "int" });
                await game.frames(1);
                // The map loads, and an event takes over before the block hears of it.
                game.enterMap("test-field");
                game.setState({ mode: "movie" });
                await game.frames(5);
                assert.equal(player.state()?.life, 12);
                assert.equal(game.logs.filter((l) => l.text.includes("not changed")).length, 0);
                game.setState({ mode: "play" });
                await game.frames(5);
                // 4 quarters, down to 1 (not below), then 2 more.
                assert.equal(player.state()?.life, 3);
                assert.equal(player.state()?.rupees, 20);
                // 20 magic, down to 0 (not below), then 5 more.
                assert.equal(game.flag("PlayerStatus.MP"), 5);
                assert.equal(game.logs.filter((l) => l.text.includes("not changed")).length, 0);
                game.enterMap("test-shop");
                await game.frames(5);
                assert.equal(player.state()?.life, 12);
                assert.equal(player.state()?.rupees, 99);
                assert.equal(game.flag("PlayerStatus.MP"), 48);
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

    [Fact]
    public void OnAndOffCheckASwitchWithoutANumber()
    {
        var on = Row(op: "true", value: "");
        var off = Row() with { If = new ValueCondition("false", ""), And = [BlockCondition.Flag("Other_Flag", "true", ""), BlockCondition.Flag("Third", "false", "")] };
        Assert.Empty(Blocks.ProblemsOf(on));
        Assert.Empty(Blocks.ProblemsOf(off));
        Assert.Contains("if (e.value !== 0) {", Blocks.Compile([on]).Whole());
        string text = Blocks.Compile([off]).Whole();
        Assert.Contains("  if (e.value === 0 && read(\"Other_Flag\") !== 0 && read(\"Third\") === 0) {", text);
        Assert.Contains("if the new value is off (false), and Other_Flag is on (true) and Third is off (false)", Blocks.Describe(off));
        // A number is still needed for the comparisons, and a bad op is still refused.
        Assert.Contains("not a number", string.Join(" ", Blocks.ProblemsOf(Row(op: "gt", value: ""))));
        Assert.Contains("Choose how", string.Join(" ", Blocks.ProblemsOf(Row(op: "maybe"))));
        Assert.False(Blocks.NeedsNumber("true"));
        Assert.Equal(RowBadge.Proven, Blocks.BadgeOf(on));
    }
}
