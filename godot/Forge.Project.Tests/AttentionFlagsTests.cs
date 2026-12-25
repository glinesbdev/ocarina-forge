using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

[Trait("Area", "Quests")]
public sealed class AttentionFlagsTests : IDisposable
{
    const string Npc = "Npc_Test_Child";
    const string Standard = "Work/Attention/ClientParam/Std_Talk.game__attention__ClientParam.gyml";

    readonly string _root = Path.Combine(Path.GetTempPath(), "forge-attention-" + Guid.NewGuid().ToString("N"));
    readonly string _dump;

    public AttentionFlagsTests()
    {
        _dump = SyntheticDump.Write(Path.Combine(_root, "dump"));
        static Dictionary<string, object?> Check(uint type, string path = "", bool reverse = false) => new()
        {
            ["CheckType"] = new BymlU32(type),
            ["CheckGameData"] = new Dictionary<string, object?> { ["GameDataPath"] = path, ["IsReverseCondition"] = reverse },
        };
        // (as Fado's: his own talk client is the standard one with a check of a flag his map's logic sets; a second
        // client checks a flag is NOT set, as Malon's, and a third is the shared one itself)
        Pack($"Pack/Actor/{Npc}.pack", new Dictionary<string, byte[]>
        {
            [$"Actor/{Npc}.engine__actor__ActorParam.bgyml"] = BymlWriter.Dump(new Dictionary<string, object?>
            {
                ["Components"] = new Dictionary<string, object?>
                {
                    ["AttentionSenderRef"] = $"?Component/AttentionSenderParam/{Npc}.game__component__AttentionSenderParam.bgyml",
                },
            }),
            [$"Component/AttentionSenderParam/{Npc}.game__component__AttentionSenderParam.bgyml"] = BymlWriter.Dump(new Dictionary<string, object?>
            {
                ["ClientList"] = new List<object?>
                {
                    $"Work/Attention/ClientParam/{Npc}_Talk.game__attention__ClientParam.gyml",
                    $"Work/Attention/ClientParam/{Npc}_LockOn.game__attention__ClientParam.gyml",
                    Standard,
                },
            }),
            [$"Attention/ClientParam/{Npc}_Talk.game__attention__ClientParam.bgyml"] = BymlWriter.Dump(new Dictionary<string, object?>
            {
                ["$parent"] = Standard,
                ["CheckList"] = new List<object?> { Check(1), Check(AttentionFlags.GameDataCheck, "Home_Npc_Test_AttentionFlag") },
            }),
            [$"Attention/ClientParam/{Npc}_LockOn.game__attention__ClientParam.bgyml"] = BymlWriter.Dump(new Dictionary<string, object?>
            {
                ["$parent"] = Standard,
                ["CheckList"] = new List<object?> { Check(1), Check(AttentionFlags.GameDataCheck, "Npc_Test_NotAttention", reverse: true) },
            }),
        });
        Pack("Pack/ResidentCommon.pack", new Dictionary<string, byte[]>
        {
            ["Attention/ClientParam/Std_Talk.game__attention__ClientParam.bgyml"] = BymlWriter.Dump(new Dictionary<string, object?>
            {
                ["CheckList"] = new List<object?> { Check(1) },
            }),
        });
        // (the game places it in its home map only)
        string banc = Path.Combine(_dump, "romfs", "Banc", "Home", "Home_Child_Static.bcett.byml");
        Directory.CreateDirectory(Path.GetDirectoryName(banc)!);
        File.WriteAllBytes(banc, BymlWriter.Dump(new Dictionary<string, object?>
        {
            ["Actors"] = new List<object?> { new Dictionary<string, object?> { ["Gyaml"] = Npc, ["Hash"] = new BymlU64(0xb01) } },
        }));
    }

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    void Pack(string path, Dictionary<string, byte[]> files)
    {
        string file = Path.Combine(_dump, "romfs", path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllBytes(file, SarcArchive.Pack(files));
    }

    static Dictionary<string, List<LongshotPackage.PlacementAddition>> Placed(string bank) => new()
    {
        [bank] = [new(0x4000000000000001, Npc, [0, 0, 0], [0, 0, 0], [1, 1, 1])],
    };

    [Fact]
    public void AClientThatWaitsOnAFlagIsTheStandardOneAwayFromItsMap()
    {
        var dump = DumpFolder.Open(_dump);
        var gated = AttentionFlags.Gated(dump, Npc);
        Assert.NotNull(gated);
        Assert.Equal(new Dictionary<string, object> { ["ClientList/0"] = Standard }, gated!.Value.Paths);
        Assert.Equal(["Home_Npc_Test_AttentionFlag"], gated.Value.Flags);

        var warnings = new List<string>();
        var change = Assert.Single(AttentionFlags.Collect(dump, Placed("Banc/Away/Away_Child_Dynamic.bcett.byml"), warnings));
        Assert.Equal(Npc, change.Actor);
        Assert.Equal(Standard, change.Components!["AttentionSender"]["ClientList/0"]);
        Assert.Contains("Home_Npc_Test_AttentionFlag", Assert.Single(warnings));
        Assert.Contains($"changeActor({{ actor: \"{Npc}\", components: {{ AttentionSender: {{ \"ClientList/0\": \"{Standard}\" }} }} }});",
            ActorChanges.Module([change]));

        // (a mod that cannot have Forge's content module leaves it out, and says so)
        warnings.Clear();
        AttentionFlags.Say(AttentionFlags.Find(dump, Placed("Banc/Away/Away_Child_Dynamic.bcett.byml")), "the reason", warnings);
        Assert.Contains($"cannot be talked to: {Npc} (Home_Npc_Test_AttentionFlag). The game's standard checks Forge would give them are left out: the reason.", Assert.Single(warnings));

        // (placed in its own map, where the map's logic sets the flag, it is left as it is)
        warnings.Clear();
        Assert.Empty(AttentionFlags.Collect(dump, Placed("Banc/Home/Home_Child_Dynamic.bcett.byml"), warnings));
        Assert.Empty(warnings);
        // (an actor with no such client, or none at all, gets nothing)
        Assert.Null(AttentionFlags.Gated(dump, "Npc_Nobody"));
    }
}
