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

/// <summary>An event a schedule state starts.</summary>
/// <param name="Row">The row of the game's event table.</param>
/// <param name="Kind">What starts it, such as <c>OnPlayerTalk</c>.</param>
/// <param name="Flag">The flag the state waits for, or empty for the usual state.</param>
/// <param name="Reversed">The state holds while the flag is off.</param>
public sealed record ScheduleEvent(string Row, string Kind, string Flag = "", bool Reversed = false);

/// <param name="Gait">The animation the walking action names, such as <c>Run</c>, or empty for the actor's walk.</param>
public sealed record ActorSchedule(RailWalking Walking, string Gait = "")
{
    /// <summary>The schedule action that walks the placement's rail (Longshot's content reference).</summary>
    const string WalkAction = "Wander1";

    /// <summary>Reads the schedule an actor's pack names, through the actor and schedule files it builds on.</summary>
    /// <param name="edited">
    /// A changed version of a file, by its path in the RomFS or its pack's path and then its path there. Where it
    /// gives null, the game's file is read.
    /// </param>
    public static ActorSchedule Read(DumpFolder dump, string actor, Func<string, object?>? edited = null)
    {
        if (Lists(dump, actor, edited) is not { } lists) return new(RailWalking.NoSchedule);
        var (usual, conditional) = lists;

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

        static IEnumerable<Dictionary<string, object?>> Actions(List<object?>? list) =>
            list?.OfType<Dictionary<string, object?>>() ?? [];
    }

    /// <summary>
    /// The actions of an actor's usual day, and its days in the story, through the schedule files it builds on. Null for an
    /// actor without a schedule.
    /// </summary>
    internal static (List<object?>? Usual, List<object?>? Conditional)? Lists(DumpFolder dump, string actor, Func<string, object?>? edited)
    {
        if (Find(dump, actor, edited) is not { } found) return null;
        var (pack, files, reference) = found;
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
        return (usual, conditional);

        object? Open(string path)
        {
            foreach (string file in new[] { path, path + ".zs" })
                if (dump.Exists(file)) return edited?.Invoke(file) ?? dump.ReadByml(file);
            return files.TryRead(path, out var bytes) ? edited?.Invoke($"{pack}/{path}") ?? Byml.Load(bytes) : null;
        }
    }

    /// <summary>What an action is, as the hash of its name, or 0 when it names none.</summary>
    // An edited file holds plain whole numbers.
    internal static uint Type(Dictionary<string, object?> action, string field = "ActionType") => action.GetValueOrDefault(field) switch
    {
        BymlU32 type => type.Value,
        long type and >= 0 and <= uint.MaxValue => (uint)type,
        _ => 0,
    };

    /// <summary>
    /// The events an actor's schedule names, by the state they belong to, through the schedule files it builds on.
    /// </summary>
    public static List<ScheduleEvent> Events(DumpFolder dump, string actor)
    {
        var found = new List<ScheduleEvent>();
        if (Find(dump, actor, null) is not { } schedules) return found;
        var (_, files, reference) = schedules;
        Dictionary<string, object?>? usual = null;
        List<object?>? conditional = null;
        string? next = Member(reference);
        for (int depth = 0; depth < 16 && next is not null; depth++)
        {
            string path = next;
            string? loose = new[] { path, path + ".zs" }.FirstOrDefault(dump.Exists);
            var document = loose is not null ? dump.ReadByml(loose)
                : files.TryRead(path, out var bytes) ? Byml.Load(bytes) : null;
            if (document is not Dictionary<string, object?> schedule) break;
            usual ??= schedule.GetValueOrDefault("DefaultSchedule") as Dictionary<string, object?>;
            conditional ??= schedule.GetValueOrDefault("ConditionalSchedule") as List<object?>;
            next = schedule.GetValueOrDefault("$parent") is string parent ? Member(parent) : null;
        }
        // A conditional state replaces the usual one while its flag says so.
        foreach (var state in (conditional ?? []).OfType<Dictionary<string, object?>>().Prepend(usual ?? []))
        {
            string flag = state.GetValueOrDefault("ConditionFlag") as string ?? "";
            bool reversed = state.GetValueOrDefault("IsReverseCondition") is true;
            foreach (var entry in (state.GetValueOrDefault("EventEntry") as List<object?> ?? [])
                .OfType<Dictionary<string, object?>>())
            {
                string kind = entry.GetValueOrDefault("$type") as string ?? "";
                kind = kind[(kind.LastIndexOf('_') + 1)..];
                foreach (string key in new[] { "EventName", "TalkEventName", "NearEventName" })
                {
                    // Work/Event/EventSetting/<row>.engine__event__EventSettingParam.gyml names the row.
                    if (entry.GetValueOrDefault(key) is not string { Length: > 0 } name) continue;
                    string row = name[(name.LastIndexOf('/') + 1)..].Split('.')[0];
                    if (row.Length > 0) found.Add(new ScheduleEvent(row, kind, flag, reversed));
                }
            }
        }
        return found;
    }

    /// <summary>The schedule file an actor names, as "Edit a game file" takes it, or null when it names none.</summary>
    public static string? FileOf(DumpFolder dump, string actor, Func<string, object?>? edited = null)
    {
        if (Find(dump, actor, edited) is not { } found) return null;
        string path = Member(found.Reference);
        foreach (string file in new[] { path, path + ".zs" })
            if (dump.Exists(file)) return file;
        return $"{found.Pack}/{path}";
    }

    /// <summary>The actor's pack, and the schedule it or an actor it builds on names.</summary>
    static (string Pack, SarcArchive Files, string Reference)? Find(DumpFolder dump, string actor,
        Func<string, object?>? edited)
    {
        string pack = $"Pack/Actor/{actor}.pack.zs";
        if (actor.Contains('/') || actor.Contains('\\') || !dump.Exists(pack)) return null;
        var files = new SarcArchive(dump.Read(pack));
        string member = $"Actor/{actor}.engine__actor__ActorParam.bgyml";
        for (int depth = 0; depth < 16 && files.TryRead(member, out var bytes); depth++)
        {
            if ((edited?.Invoke($"{pack}/{member}") ?? Byml.Load(bytes)) is not Dictionary<string, object?> parameters)
                break;
            if ((parameters.GetValueOrDefault("Components") as Dictionary<string, object?>)
                    ?.GetValueOrDefault("AIScheduleRef") is string reference) return (pack, files, reference);
            if (parameters.GetValueOrDefault("$parent") is not string parent) break;
            member = Member(parent);
        }
        return null;
    }

    // References are written as "?Component/..." or "Work/Actor/X.gyml"; the files are ".bgyml".
    static string Member(string reference)
    {
        string path = reference.TrimStart('?');
        if (path.StartsWith("Work/", StringComparison.Ordinal)) path = path["Work/".Length..];
        return path.EndsWith(".gyml", StringComparison.Ordinal) ? path[..^".gyml".Length] + ".bgyml" : path;
    }
}
