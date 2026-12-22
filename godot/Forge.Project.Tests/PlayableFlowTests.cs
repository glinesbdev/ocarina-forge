using System.Diagnostics;
using System.Text.Json;
using OcarinaForge.Cli;
using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

public sealed class PlayableFlowTests
{
    const string Flag = "Forge_Test_Heard";
    /// <summary>True once the quest is past its first step.</summary>
    const string Expression = "Forge_Test_IsAfter_Ready_Exp";

    [Fact]
    public void WritesTheStartingValuesOfTheNewestFlagList()
    {
        string basePath = Path.Combine(Path.GetTempPath(), "forge-flags-" + Guid.NewGuid().ToString("N"));
        try
        {
            string dumpPath = SyntheticDump.Write(Path.Combine(basePath, "dump"));
            WriteFlags(dumpPath, "100", true);
            WriteFlags(dumpPath, "110", false);
            var warnings = new List<string>();
            string project = Path.Combine(basePath, "project");

            var files = GameDataDefaults.Export(DumpFolder.Open(dumpPath), null, project, warnings);
            Assert.Empty(warnings);
            Assert.Equal("GameData/GameDataList.Product.110.byml", Assert.Single(files).Value.Sources[0]);
            using var json = JsonDocument.Parse(File.ReadAllText(ProjectPaths.Disk(project, GameDataDefaults.ResPath)));
            string key = Murmur3.Hash32(Flag).ToString();
            Assert.False(json.RootElement.GetProperty("bool").GetProperty(key).GetBoolean());
            Assert.Equal(3, json.RootElement.GetProperty("int").GetProperty(key).GetInt32());

            File.Delete(Path.Combine(dumpPath, "romfs", "GameData", "GameDataList.Product.100.byml"));
            File.Delete(Path.Combine(dumpPath, "romfs", "GameData", "GameDataList.Product.110.byml"));
            Assert.Empty(GameDataDefaults.Export(DumpFolder.Open(dumpPath), null, project, warnings));
            Assert.Single(warnings);
        }
        finally
        {
            Directory.Delete(basePath, true);
        }
    }

    [Fact]
    public async Task HeadlessPlaythroughAsksSetsAFlagAndRemembersIt()
    {
        string? godot = Environment.GetEnvironmentVariable("GODOT") ?? Environment.GetEnvironmentVariable("GODOT_BIN");
        if (string.IsNullOrEmpty(godot) || !File.Exists(godot))
        {
            if (Environment.GetEnvironmentVariable("REQUIRE_GODOT") == "1") Assert.Fail("Set GODOT to Godot .NET.");
            return;
        }
        string basePath = Path.Combine(Path.GetTempPath(), "forge-play-" + Guid.NewGuid().ToString("N"));
        string dump = SyntheticDump.Write(Path.Combine(basePath, "dump"));
        WriteFlags(dump, "110", false);
        string romfs = Path.Combine(dump, "romfs");
        File.WriteAllBytes(Path.Combine(romfs, "Mals", "USen.Product.110.sarc"), SarcArchive.Pack(
            new Dictionary<string, byte[]>
            {
                ["Talk/Chat.msbt"] = SyntheticMsbt.Write(
                [
                    ("Ask", "Heard the news?"u8.ToArray()), ("0000", "No"u8.ToArray()), ("0001", "Yes"u8.ToArray()),
                    ("News", "Trees grow."u8.ToArray()), ("Again", "As I said."u8.ToArray()),
                    ("Bye", "Bye."u8.ToArray()), ("Idle", "Not started."u8.ToArray()),
                    ("Done", "All done."u8.ToArray()),
                ]),
            }));
        File.WriteAllBytes(Path.Combine(romfs, "Event", "EventFlow", "Sample_Chat.bfevfl"),
            SyntheticEventFlow.Write(Chat()));
        string project = Path.Combine(basePath, "project");
        Assert.Equal(0, Generator.Run(["new", dump, project, "--godot", godot,
            "--template", ProjectScaffold.FindTemplate(null)]));
        // The scripts are written by the first run and compiled by the build of the second.
        Assert.Equal(0, Generator.Run(["reimport", project, "--godot", godot,
            "--template", ProjectScaffold.FindTemplate(null)]));

        // The scripts are an assembly of their own, which a change to the addon does not compile again.
        string built = Path.Combine(project, ".godot", "mono", "temp", "forge-events", "bin", "Debug", "net8.0",
            "OcarinaForge.Events.dll");
        Assert.True(File.Exists(built), built);
        var compiled = File.GetLastWriteTimeUtc(built);
        File.AppendAllText(Path.Combine(project, "addons", "ocarina_forge", "DockScroll.cs"), "\n// changed\n");
        Assert.Equal(0, Generator.Run(["reimport", project, "--godot", godot,
            "--template", ProjectScaffold.FindTemplate(null)]));
        Assert.Equal(compiled, File.GetLastWriteTimeUtc(built));

        // "No" (answer 1, label 0000) leaves, "Yes" (answer 0, label 0001) hears the news and sets the flag.
        string yes = await Play("0");
        Assert.Contains("play say Teller: Heard the news?", yes);
        Assert.Contains("play choose 0 of Yes | No", yes);
        Assert.Contains($"play note {Flag} = True", yes);
        Assert.Contains("play say Teller: Trees grow.", yes);
        Assert.Contains("play note not implemented: action Teller.EventWave", yes);
        Assert.Contains("play ended", yes);

        // A quest step, the expression that follows it, an enum query, a past event, and a fade.
        string quest = await Play("0", "Quest");
        Assert.Contains("play say Teller: Not started.", quest);
        Assert.Contains("play note Step_Forge_Test = Done", quest);
        Assert.Contains("play fade out black", quest);
        Assert.Contains("play fade in white", quest);
        Assert.Contains("play say Teller: All done.", quest);
        Assert.DoesNotContain("not implemented", quest);
        Assert.Contains("play ended", quest);

        string no = await Play("1");
        Assert.Contains("play say Teller: Bye.", no);
        Assert.DoesNotContain("Trees grow.", no);
        Assert.DoesNotContain(Flag, no);

        // The second pass through the entry finds the flag set.
        string again = await Play("0", "Twice");
        Assert.True(again.IndexOf("Trees grow.", StringComparison.Ordinal)
            < again.IndexOf("As I said.", StringComparison.Ordinal), again);

        async Task<string> Play(string answers, string entry = "Start")
        {
            var start = new ProcessStartInfo(godot)
            {
                UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true,
            };
            foreach (string argument in new[]
                { "--headless", "--path", project, "--", "--play-event", "Sample_Chat:" + entry, "--answers", answers })
                start.ArgumentList.Add(argument);
            using var process = Process.Start(start)!;
            var streams = await Task.WhenAll(process.StandardOutput.ReadToEndAsync(), process.StandardError.ReadToEndAsync());
            await process.WaitForExitAsync();
            string output = string.Concat(streams);
            Assert.True(process.ExitCode == 0, output);
            return output;
        }
    }

    /// <summary>A talk that branches on a flag and, the first time, asks a question.</summary>
    static EventFile Chat()
    {
        var teller = new FlowActor("Teller", "", "",
            [
                "EventTalk", "EventWait", "EventTriggerSetGameDataBool", "EventWave",
                "EventExecuteProgressChallengeStep", "EventEventFadeOut", "EventEventFadeIn",
                "EventCloseMessageDialog",
            ],
            [
                "EventQueryIsGameDataBool", "EventQueryTalkChoice2", "EventQueryIsGameDataBoolExp",
                "EventQueryIsGameDataEnum", "EventQueryHavePlayedEvent", "EventQueryIsBool",
                "EventQueryIsDreamWorld", "EventQueryPlayerIsEquipArmor", "EventQueryPlayerIsEquipMask",
            ], []);
        FlowParameter[] flag = [new("GameDataName", Flag), new("Index", -1)];
        ActionEvent Say(string name, string label, int next, int choices = 0) => new(name, next, 0, "EventTalk",
        [
            new("MessageId", "Talk/Chat:" + label), new("ChoiceNumber", choices), new("ChoiceLabel1", 1),
            new("ChoiceLabel2", 0), new("IsCloseDialog", true),
        ]);
        FlowEvent[] events =
        [
            new SwitchEvent("Heard", 0, "EventQueryIsGameDataBool", flag, [new(0, 1), new(1, 2)]),
            Say("Again", "Again", -1),
            Say("Ask", "Ask", 3, choices: 2),
            new SwitchEvent("Answer", 0, "EventQueryTalkChoice2", [], [new(0, 4), new(1, 7)]),
            new ActionEvent("Remember", 5, 0, "EventTriggerSetGameDataBool", [.. flag, new("Value", true)]),
            new ActionEvent("Pause", 6, 0, "EventWait", [new("Frames", 30)]),
            Say("News", "News", 8),
            Say("Bye", "Bye", -1),
            new ActionEvent("Wave", -1, 0, "EventWave", []),
            new SubFlowEvent("First", 10, "", "Start", []),
            new SubFlowEvent("Second", -1, "", "Start", []),
            // 11 onwards: the quest is not past its first step, so it is announced and then finished.
            new SwitchEvent("Past", 0, "EventQueryIsGameDataBoolExp", [new("GameDataName", Expression)],
                [new(0, 21), new(1, 12)]),
            Say("Idle", "Idle", 13),
            new ActionEvent("Finish", 14, 0, "EventExecuteProgressChallengeStep",
                [new("ChallengeName", "Forge_Test"), new("StepName", "Done")]),
            new ActionEvent("Cover", 15, 0, "EventEventFadeOut",
                [new("Color", 0), new("Length", 1), new("IsWaitEnd", true)]),
            new ActionEvent("Uncover", 16, 0, "EventEventFadeIn",
                [new("Color", 1), new("Length", 1), new("IsWaitEnd", false)]),
            new SwitchEvent("Now", 0, "EventQueryIsGameDataEnum",
                [new("GameDataName", "Step_Forge_Test"), new("Value", "Done")], [new(0, 17)]),
            new SwitchEvent("Unseen", 0, "EventQueryHavePlayedEvent", [new("EventName", "Forge_Test")], [new(1, 18)]),
            new SwitchEvent("Plain", 0, "EventQueryIsBool", [new("BoolValue", true)], [new(0, 19)]),
            new SwitchEvent("Awake", 0, "EventQueryIsDreamWorld", [], [new(1, 20)]),
            new SwitchEvent("Bare", 0, "EventQueryPlayerIsEquipArmor", [new("ArmorName", "Armor_Test")], [new(1, 23)]),
            Say("Done", "Done", 22),
            new ActionEvent("Shut", -1, 0, "EventCloseMessageDialog", []),
            // The quest is now past its first step, so this leads to the closing line.
            new SwitchEvent("Unmasked", 0, "EventQueryPlayerIsEquipMask", [], [new(1, 11)]),
        ];
        var chart = new Flowchart("Sample_Chat", [teller], events,
            [new("Start", 0, []), new("Twice", 9, []), new("Quest", 11, [])]);
        return new EventFile("Sample_Chat", [chart], []);
    }

    static void WriteFlags(string dump, string version, bool initial)
    {
        string folder = Path.Combine(dump, "romfs", "GameData");
        Directory.CreateDirectory(folder);
        Dictionary<string, object?> Row(object value) => new()
        {
            ["Hash"] = new BymlU32(Murmur3.Hash32(Flag)), ["DefaultValue"] = value,
        };
        object Hash(string name) => new BymlU64(Murmur3.Hash32(name));
        var step = new Dictionary<string, object?>
        {
            ["Hash"] = new BymlU32(Murmur3.Hash32("Step_Forge_Test")),
            ["DefaultValue"] = new BymlU32(Murmur3.Hash32("Ready")),
            ["Values"] = new List<object?> { Hash("NotReady"), Hash("Ready"), Hash("Done") },
        };
        var expression = new Dictionary<string, object?>
        {
            ["Hash"] = new BymlU32(Murmur3.Hash32(Expression)),
            ["Values"] = new List<object?>
            {
                new List<object?> { new BymlU64(12), Hash("Step_Forge_Test") },
                new List<object?> { new BymlU64(2), Hash("Ready") },
            },
        };
        var played = Row(false);
        played["Hash"] = new BymlU32(Murmur3.Hash32("HavePlayedEvent.Forge_Test"));
        File.WriteAllBytes(Path.Combine(folder, $"GameDataList.Product.{version}.byml"), BymlWriter.Dump(
            new Dictionary<string, object?>
            {
                ["Data"] = new Dictionary<string, object?>
                {
                    ["Bool"] = new List<object?> { Row(initial), played },
                    ["Int"] = new List<object?> { Row(3) },
                    ["Enum"] = new List<object?> { step },
                    ["BoolExp"] = new List<object?> { expression },
                },
            }));
    }
}
