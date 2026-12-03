using OcarinaForge.Import;
using OcarinaForge.Project;
using Xunit;

namespace OcarinaForge.Project.Tests;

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

    static BlockRow Row(string flag = "Shop_SelectItemIndex", string op = "gt", string value = "0", string text = "looking at item {value}") =>
        new(new FlagTrigger(flag), new ValueCondition(op, value), new LogAction(text));

    string Src(string name) => Path.Combine(ModScripts.Path(_project), name);

    [Fact]
    public void ARowBecomesAGuardedListenerWithItsConditionAndLogLine()
    {
        string text = Blocks.Compile([Row()]).Text;
        Assert.StartsWith(Blocks.Marker + "\n", text);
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
        Assert.Contains($"if (e.value {js} 2.5) {{", Blocks.Compile([Row(op: op, value: "2.5")]).Text);

    [Fact]
    public void NoConditionLogsEveryChangeAndTheHolesAreFilledFromTheEvent()
    {
        string text = Blocks.Compile([Row(op: "any", text: "{flag}: {previous} -> {value}")]).Text;
        Assert.Contains("  log.info(`Shop_SelectItemIndex: ${e.previous} -> ${e.value}`);", text);
        Assert.DoesNotContain("if (e.value", text);
    }

    [Fact]
    public void TextCannotBreakOutOfTheLogLine()
    {
        string text = Blocks.Compile([Row(op: "any", text: "a `b` $x \\ {value}")]).Text;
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
        Assert.Equal(1, code.Text.Split("when(\"").Length - 1);
        Assert.Null(code.Lines[0]);
        Assert.NotNull(code.Lines[4]);
    }

    [Fact]
    public void NoCompleteRowMakesCodeWithNoImportsSoNoPermissionIsNeeded()
    {
        string text = Blocks.Compile([Row(flag: "")]).Text;
        Assert.DoesNotContain("import", text);
        Assert.Empty(ModScripts.Detect(text));
        Assert.Empty(ModScripts.Detect(Blocks.Compile([]).Text));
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
        Assert.Equal(1, code.Text.Split("flagChanged.on(").Length - 1);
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
        Assert.Equal(rows, Blocks.Deserialize(Blocks.Serialize(rows)));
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

    [Fact]
    public void TheGeneratedCodePassesLongshotsCheckWithItsOwnPermission()
    {
        string? program = new[]
        {
            Environment.GetEnvironmentVariable("LONGSHOT_BUILDER"),
            @"C:\Users\gline\src\longshot-mod-api-next\target\x86_64-pc-windows-gnullvm\release\longshot-builder.exe",
        }.FirstOrDefault(path => !string.IsNullOrEmpty(path) && File.Exists(path));
        if (program is null) return;
        Blocks.Save(_project, [Row(), Row(flag: "PlayerStatus.Life", op: "any", text: "life {previous} -> {value} `x` $y")]);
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
            Assert.Equal(BlockStatus.Proven, kind.Status);
        });
        // The declared permission is what the detector finds in the code.
        Assert.Equal([Blocks.FlagChanges.Permission], ModScripts.Detect(Blocks.Compile([Row()]).Text));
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
        Assert.Contains("// Row 1, Lookat this// evil();: When", code.Text);
        Assert.DoesNotContain("\n// evil", code.Text);
        Assert.Contains("// Row 1: When", Blocks.Compile([Row()]).Text);
    }

    [Fact]
    public void ARowsBadgeIsProvenOrAnErrorWhenItIsNotComplete()
    {
        Assert.Equal(RowBadge.Proven, Blocks.BadgeOf(Row()));
        Assert.Equal(RowBadge.Error, Blocks.BadgeOf(Row(flag: "")));
        Assert.Equal(RowBadge.Error, Blocks.BadgeOf(Row(value: "many")));
    }
}
