using OcarinaForge.Import;

namespace OcarinaForge.Project.Tests;

/// <summary>What a made-up dump needs for own quests besides <see cref="SyntheticTalks"/>: the table of quests and the one of Threads of Time.</summary>
static class SyntheticQuests
{
    public const string Small = "Work/Challenge/SubEvent_GetMelodySun.game__challenge__Challenge.gyml", Table = "RSDB/Challenge.Product.111.rstbl.byml";

    public static void Add(string dump)
    {
        SyntheticTalks.Add(dump);
        string romfs = DumpFolder.Open(dump).Romfs;
        static object? Step(string name) => new Dictionary<string, object?> { ["Name"] = name, ["ForceProgressGameData"] = "" };
        Put(Table, BymlWriter.Dump(new List<object?>
        {
            new Dictionary<string, object?> { ["__RowId"] = Small, ["Category"] = new BymlU32(1), ["Steps"] = new List<object?> { Step("Ready"), Step("GetMelodySun") } },
        }));
        static object? Entry(string quest) => new Dictionary<string, object?> { ["ChallengeShort"] = quest, ["ActorPos"] = new Dictionary<string, object?> { ["X"] = 0.5f, ["Y"] = 0.25f } };
        Put("Pack/Bootup.Test.pack.zs", SarcArchive.Pack(new Dictionary<string, byte[]>
        {
            ["Game/UI/ChallengeMenu/ChallengeMenuTable/ChallengeMenuTable.game__ui__ChallengeMenuTable.bgyml"] = BymlWriter.Dump(new Dictionary<string, object?>
            {
                ["ChallengeMenuParamArray"] = new List<object?> { Entry("Get_StoneOfForest"), Entry("Other"), Entry("SubEvent_GetMelodySun") },
            }),
        }));

        void Put(string path, byte[] data)
        {
            string file = Path.Combine(romfs, path);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllBytes(file, data);
        }
    }
}
