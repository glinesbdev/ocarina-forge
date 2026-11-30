namespace OcarinaForge.Import;

/// <summary>When an actor's schedule has it walk the rail its placement names.</summary>
public enum RailWalking
{
    /// <summary>The actor has no schedule. Whatever moves it along a rail is its own behaviour, which is not read.</summary>
    NoSchedule,
    /// <summary>Its schedule has no action that walks a rail.</summary>
    Never,
    /// <summary>Some hours or some states of the story have it walk.</summary>
    Sometimes,
    /// <summary>Every action of its usual schedule walks.</summary>
    Usually,
}

/// <param name="Gait">The animation the walking action names, such as <c>Run</c>, or empty for the actor's walk.</param>
public sealed record ActorSchedule(RailWalking Walking, string Gait = "")
{
    /// <summary>The schedule action that walks the placement's rail (Longshot's content reference).</summary>
    const string WalkAction = "Wander1";

    /// <summary>Reads the schedule an actor's pack names, through the actor and schedule files it builds on.</summary>
    public static ActorSchedule Read(DumpFolder dump, string actor)
    {
        string pack = $"Pack/Actor/{actor}.pack.zs";
        if (actor.Contains('/') || actor.Contains('\\') || !dump.Exists(pack)) return new(RailWalking.NoSchedule);
        var files = new SarcArchive(dump.Read(pack));
        string? reference = null;
        string member = $"Actor/{actor}.engine__actor__ActorParam.bgyml";
        for (int depth = 0; depth < 16 && reference is null && files.TryRead(member, out var bytes); depth++)
        {
            if (Byml.Load(bytes) is not Dictionary<string, object?> parameters) break;
            reference = (parameters.GetValueOrDefault("Components") as Dictionary<string, object?>)
                ?.GetValueOrDefault("AIScheduleRef") as string;
            if (parameters.GetValueOrDefault("$parent") is not string parent) break;
            member = Member(parent);
        }
        if (reference is null) return new(RailWalking.NoSchedule);

        List<object?>? usual = null, conditional = null;
        string? next = Member(reference);
        for (int depth = 0; depth < 16 && next is not null; depth++)
        {
            if (Open(next) is not Dictionary<string, object?> schedule) break;
            usual ??= (schedule.GetValueOrDefault("DefaultSchedule") as Dictionary<string, object?>)
                ?.GetValueOrDefault("ActionSchedule") as List<object?>;
            conditional ??= schedule.GetValueOrDefault("ConditionalSchedule") as List<object?>;
            next = schedule.GetValueOrDefault("$parent") is string parent ? Member(parent) : null;
        }

        uint walk = Murmur3.Hash32(WalkAction);
        var daily = Actions(usual).ToList();
        var story = (conditional ?? []).OfType<Dictionary<string, object?>>()
            .SelectMany(state => Actions(state.GetValueOrDefault("ActionSchedule") as List<object?>));
        var walking = daily.Concat(story).Where(action => Type(action) == walk).ToList();
        if (walking.Count == 0) return new(RailWalking.Never);
        string gait = walking.Select(action => (action.GetValueOrDefault("Setting") as Dictionary<string, object?>)
            ?.GetValueOrDefault("MovingAS") as string).FirstOrDefault(name => !string.IsNullOrEmpty(name)) ?? "";
        return new(daily.Count > 0 && daily.All(action => Type(action) == walk)
            ? RailWalking.Usually : RailWalking.Sometimes, gait);

        object? Open(string path)
        {
            if (dump.Exists(path)) return dump.ReadByml(path);
            if (dump.Exists(path + ".zs")) return dump.ReadByml(path + ".zs");
            return files.TryRead(path, out var bytes) ? Byml.Load(bytes) : null;
        }

        static IEnumerable<Dictionary<string, object?>> Actions(List<object?>? list) =>
            list?.OfType<Dictionary<string, object?>>() ?? [];

        static uint Type(Dictionary<string, object?> action) =>
            action.GetValueOrDefault("ActionType") is BymlU32 type ? type.Value : 0;

        // References are written as "?Component/..." or "Work/Actor/X.gyml"; the files are ".bgyml".
        static string Member(string reference)
        {
            string path = reference.TrimStart('?');
            if (path.StartsWith("Work/", StringComparison.Ordinal)) path = path["Work/".Length..];
            return path.EndsWith(".gyml", StringComparison.Ordinal) ? path[..^".gyml".Length] + ".bgyml" : path;
        }
    }
}
