using OcarinaForge.Import;

namespace OcarinaForge.Project.Tests;

/// <summary>
/// Two actors of a made-up game with all a copy can have of its own: a character (<c>Npc_Zz_Girl</c>), who can be talked to,
/// holds something and goes through the ground, and an enemy (<c>Enemy_Zz_Wolf</c>) with health, an attack and drops, which has a
/// variant of the same model (<c>Enemy_Zz_Wolf_Pale</c>). A third (<c>Enemy_Zz_Cub</c>) says none of that itself: its files are
/// based on the wolf's. And what they can hold and drop.
/// </summary>
static class SyntheticActors
{
    public const string Girl = "Npc_Zz_Girl", Wolf = "Enemy_Zz_Wolf", Pale = "Enemy_Zz_Wolf_Pale", Cub = "Enemy_Zz_Cub";
    public const string Rupee = "Obj_Rupee_Red", Basket = "Npc_Equipment_001";

    /// <summary>Adds them to a dump, after everything else that writes its texts or its tables.</summary>
    /// <param name="model">The bytes of their model.</param>
    public static void Write(string dump, byte[]? model = null)
    {
        string romfs = Path.Combine(dump, "romfs");
        model ??= SyntheticDump.TreeBytes();
        foreach (string name in new[] { "Girl", "Wolf", "Rupee", "Basket" }) Put($"Model/{name}.{name}.bfres", model);

        Pack(Girl, "Girl", new()
        {
            ["AIScheduleRef"] = "Component/AIScheduleParam/Girl.game__component__AIScheduleParam",
            ["PhysicsRef"] = "Component/Physics/Girl_ThroughGround.engine__component__PhysicsParam",
        }, new()
        {
            ["Component/AIScheduleParam/Girl.game__component__AIScheduleParam"] = new()
            {
                ["DefaultSchedule"] = Schedule("OnPlayerTalk"), ["ConditionalSchedule"] = new List<object?> { Schedule("OnPlayerNear") },
            },
            ["Component/Physics/Girl_ThroughGround.engine__component__PhysicsParam"] = Body("Girl_ThroughGround"),
            ["Component/Physics/Girl.engine__component__PhysicsParam"] = Body("Girl"),
            ["Phive/Set/Girl_ThroughGround.phive__ControllerSetParam"] = Moves("Girl_ThroughGround"),
            ["Phive/Set/Girl.phive__ControllerSetParam"] = Moves("Girl"),
            ["Phive/Character/Girl_ThroughGround.phive__CharacterControllerParam"] = new() { ["DefaultMoveState"] = "Free" },
            ["Phive/Character/Girl.phive__CharacterControllerParam"] = new() { ["DefaultMoveState"] = "Walk" },
        });
        foreach (string wolf in new[] { Wolf, Pale }) Pack(wolf, "Wolf", Fights(wolf), WolfFiles(wolf));
        var based = WolfFiles(Wolf);
        foreach (var (part, wolf) in Fights(Wolf))
            based[Fights(Cub)[part]] = new() { ["$parent"] = $"Work/{wolf}.gyml" };
        // Its drops are its own as far as the first table, whose lists are the wolf's.
        based[Fights(Cub)["DropRef"]]["DropTableResourceList"] = new List<object?> { $"Work/Drop/Table/{Cub}.game__drop__DropTable.gyml" };
        based[$"Drop/Table/{Cub}.game__drop__DropTable"] = new() { ["$parent"] = $"Work/Drop/Table/{Wolf}.game__drop__DropTable.gyml" };
        Pack(Cub, "Wolf", Fights(Cub), based);

        static Dictionary<string, string> Fights(string wolf) => new()
        {
            ["LifeRef"] = $"Component/Life/{wolf}.engine__component__LifeParam",
            ["GameParameterTableRef"] = $"Component/GameParameterTable/{wolf}.engine__component__GameParameterTable",
            ["DropRef"] = $"Component/Drop/{wolf}.game__component__DropParam",
        };

        static Dictionary<string, Dictionary<string, object?>> WolfFiles(string wolf) => new()
        {
            [$"Component/Life/{wolf}.engine__component__LifeParam"] = new() { ["LifeParameters"] = $"Work/Life/LifeParameters/{wolf}.game__life__LifeParameters.gyml" },
            [$"Life/LifeParameters/{wolf}.game__life__LifeParameters"] = new() { ["MaxLife"] = 24 },
            [$"Component/GameParameterTable/{wolf}.engine__component__GameParameterTable"] = new()
            {
                ["Components"] = new Dictionary<string, object?> { ["gamebalance_AttackParam"] = $"?GameBalance/AttackParam/{wolf}.game__gamebalance__AttackParam.bgyml" },
            },
            [$"GameBalance/AttackParam/{wolf}.game__gamebalance__AttackParam"] = new() { ["BaseAttackPower"] = 8 },
            [$"Component/Drop/{wolf}.game__component__DropParam"] = new() { ["DropTableResourceList"] = new List<object?> { $"Work/Drop/Table/{wolf}.game__drop__DropTable.gyml" } },
            [$"Drop/Table/{wolf}.game__drop__DropTable"] = new() { ["SubTableList"] = new List<object?> { $"Work/Drop/Sub/{wolf}.game__drop__DropSubTable.gyml" } },
            [$"Drop/Sub/{wolf}.game__drop__DropSubTable"] = new() { ["Items"] = new List<object?> { Drop(Rupee, 30), Drop(Basket, 70) } },
        };

        Pack(Rupee, "Rupee", [], []);
        Pack(Basket, "Basket", [], []);

        Table("ActorInfo", (Girl, new() { ["ActorName"] = Girl, ["ModelProjectName"] = "Girl", ["FmdbName"] = "Girl", ["CalcRadius"] = 60f }),
            (Wolf, new() { ["ActorName"] = Wolf, ["ModelProjectName"] = "Wolf", ["FmdbName"] = "Wolf", ["CalcRadius"] = 80f }),
            (Pale, new() { ["ActorName"] = Wolf, ["ModelProjectName"] = "Wolf", ["FmdbName"] = "Wolf", ["CalcRadius"] = 80f }),
            (Cub, new() { ["ActorName"] = Cub, ["CalcRadius"] = 80f }),
            (Rupee, new() { ["ModelProjectName"] = "Rupee", ["FmdbName"] = "Rupee" }),
            (Basket, new() { ["ModelProjectName"] = "Basket", ["FmdbName"] = "Basket" }));
        Table("GameActorInfo", (Girl, new() { ["HasSpeakerName"] = true }), (Wolf, new() { ["MaxLife"] = 24 }), (Pale, new() { ["MaxLife"] = 24 }), (Cub, new() { ["MaxLife"] = 24 }));
        Put("Mals/USen.Product.110.sarc", SarcArchive.Pack(new Dictionary<string, byte[]>
        {
            ["ActorMsg/Npc.msbt"] = SyntheticMsbt.Write([(Girl + "_Name", "Zuzu"u8.ToArray())]),
            ["ActorMsg/Enemy.msbt"] = SyntheticMsbt.Write([(Wolf + "_Name", "Zolf"u8.ToArray())]),
            ["ActorMsg/Tree.msbt"] = SyntheticMsbt.Write([("Name", "A quiet tree"u8.ToArray())]),
        }));

        void Pack(string actor, string body, Dictionary<string, string> components, Dictionary<string, Dictionary<string, object?>> files)
        {
            string info = $"Component/ModelInfo/{actor}.engine__component__ModelInfo";
            files[info] = new() { ["ModelProjectName"] = body, ["FmdbName"] = body };
            files[$"Actor/{actor}.engine__actor__ActorParam"] = new()
            {
                ["Components"] = components.Append(new("ModelInfoRef", info)).ToDictionary(pair => pair.Key, pair => (object?)$"?{pair.Value}.bgyml"),
            };
            Put($"Pack/Actor/{actor}.pack.zs", ZstdFrames.Compress(SarcArchive.Pack(files.ToDictionary(file => file.Key + ".bgyml", file => BymlWriter.Dump(file.Value)))));
        }

        void Table(string name, params (string Actor, Dictionary<string, object?> Row)[] rows) => Put($"RSDB/{name}.Product.110.rstbl.byml.zs",
            ZstdFrames.Compress(BymlWriter.Dump(rows.Select(row => (object?)new Dictionary<string, object?>(row.Row) { ["__RowId"] = row.Actor }).ToList())));

        void Put(string path, byte[] data)
        {
            string file = Path.Combine(romfs, path.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllBytes(file, data);
        }
    }

    static Dictionary<string, object?> Schedule(string starts) => new()
    {
        ["EventEntry"] = new List<object?> { new Dictionary<string, object?> { ["$type"] = "game__aischedule__" + starts, ["EventName"] = "Work/Event/EventSetting/Zz.engine__event__EventSettingParam.gyml" } },
    };

    static Dictionary<string, object?> Body(string name) => new() { ["ControllerSetPath"] = $"Work/Phive/Set/{name}.phive__ControllerSetParam.gyml" };

    static Dictionary<string, object?> Moves(string name) => new() { ["PathCharacterController"] = $"Work/Phive/Character/{name}.phive__CharacterControllerParam.gyml" };

    static Dictionary<string, object?> Drop(string actor, int probability) => new()
    {
        ["DropActorName"] = $"Work/Actor/{actor}.engine__actor__ActorParam.gyml", ["DropProbability"] = probability, ["DropCreateCount"] = 1, ["Type"] = new BymlU32(1),
    };
}
