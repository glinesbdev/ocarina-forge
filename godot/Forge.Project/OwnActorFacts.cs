using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>
/// What a copy of one of the game's actors can have of its own, with what the game's has, read from the dump. A value that is
/// null is one the copy cannot have: the actor has no such part, or the part is in a file no copy gets.
/// </summary>
/// <param name="Problem">Why no actor can be made from it, or null.</param>
/// <param name="Name">The name the game shows for it, or empty when it shows none.</param>
/// <param name="Named">How it is named, or null for an actor whose name the player never reads.</param>
/// <param name="AttackAt">Where its table of parameters names the file of its attack, as a path of Longshot's.</param>
/// <param name="DropItems">How many things its first list of drops picks from.</param>
/// <param name="DropsAt">Where that list is, as a path of Longshot's.</param>
/// <param name="Drops">What the first of them is, when there is only one and it always falls, with how many.</param>
/// <param name="Schedules">The schedules in its file, when the player can talk to it: <c>DefaultSchedule</c>, <c>ConditionalSchedule/0</c>.</param>
/// <param name="Range">How near the player must be for it to be there.</param>
/// <param name="Right">What it holds in its right hand.</param>
/// <param name="Left">What it holds in its left hand.</param>
/// <param name="Floor">The physics file that keeps a copy on the ground, where its own does not.</param>
/// <param name="Falls">What is said of a copy that falls through the ground, and that no file of its pack helps, or null.</param>
public sealed record OwnActorFacts(string From, string? Problem, string Name, OwnActorNaming? Named, int? Health, int? Attack,
    string AttackAt, int? DropItems, string DropsAt, (string Actor, int Count)? Drops, IReadOnlyList<string>? Schedules, int? Range, string Right, string Left,
    string? Floor, string? Falls)
{
    /// <summary>Whether it is a character, who can hold something: only its model says whether it has the hands.</summary>
    public bool Person => From.StartsWith("Npc_", StringComparison.Ordinal);
}

/// <summary>Where the game reads an actor's name.</summary>
public enum OwnActorNaming
{
    /// <summary>Over what a character says: Longshot's <c>name</c>.</summary>
    Character,

    /// <summary>An enemy's, in <c>ActorMsg/Enemy.msbt</c>.</summary>
    Enemy,
}

/// <summary>Reads <see cref="OwnActorFacts"/>, each once a session.</summary>
public static class OwnActorFacter
{
    /// <summary>Files a path of Longshot's goes through, at most, after the component's own.</summary>
    const int Followed = 4;

    const string ThroughGround = "_ThroughGround";

    static readonly Dictionary<(string Dump, string Actor), OwnActorFacts> Known = [];
    static readonly Dictionary<(string Dump, string Actor), (bool Right, bool Left)> KnownHands = [];
    static readonly Dictionary<string, Dictionary<string, string>> KnownNames = [];

    /// <summary>The facts of one of the game's actors, by the name of its pack.</summary>
    public static OwnActorFacts Read(DumpFolder dump, string from)
    {
        lock (Known)
            if (Known.TryGetValue((dump.Root, from), out var known)) return known;
        var facts = ReadNow(dump, from);
        lock (Known) Known[(dump.Root, from)] = facts;
        return facts;
    }

    static OwnActorFacts ReadNow(DumpFolder dump, string from)
    {
        OwnActorFacts None(string why) => new(from, why, "", null, null, null, "", null, "", null, null, null, "", "", null, null);
        if (Pack(dump, from) is not { } files) return None($"the game has no actor {from}");
        // The player is no copy of anything: the game makes it, not a map.
        if (from.StartsWith("Player", StringComparison.Ordinal)) return None($"{from} is Link, whom the game makes itself");
        if (ActorLooks.Row(dump, "ActorInfo", from) is not { } row) return None($"{from} has no row in the game's table of actors");
        var components = ActorBehaviour.Components(files, from);
        var facts = ActorFacter.Read(dump, from);

        // A copy gets the files of the actor's own pack, and those the game keeps by themselves. One in a pack many actors
        // share is changed for all of them or for none.
        bool Own(string? reference) => reference is { Length: > 0 } && ActorBehaviour.Member(reference) is var member
            && (files.TryRead(member, out _) || dump.Exists(member));
        Dictionary<string, object?>? Component(string name) => components.TryGetValue(name + "Ref", out var reference) && Own(reference)
            ? ActorFacter.Load(files, dump, reference) : null;
        (string Path, object? Value)? Has(string name, string key) => components.TryGetValue(name + "Ref", out var reference) && Own(reference)
            ? Reach(files, dump, reference, key) : null;

        // (a reference only a parent has is added to the copy, so its path is the same)
        int? health = facts.TakesDamage && Has("Life", "LifeParameters")?.Value is string life && Own(life) ? facts.MaxLife : null;
        var table = Has("GameParameterTable", "Components");
        int? attack = facts.AttackPower is { } power && table is not null
            && (Component("GameParameterTable")?.GetValueOrDefault("Components") as Dictionary<string, object?>)
                ?.GetValueOrDefault("gamebalance_AttackParam") is string attackFile && Own(attackFile) ? power : null;

        var (itemsAt, items) = Items(files, dump, Has("Drop", "DropTableResourceList"));
        (string, int)? drops = items is [var only] && Text(only, "DropActorName") is { Length: > 0 } dropped
            && Number(only.GetValueOrDefault("DropProbability")) >= 100 ? (Named(dropped), (int)Number(only.GetValueOrDefault("DropCreateCount"))) : null;

        var hands = Hands(files, dump, Component("EquipmentUser"));
        var (floor, falls) = Ground(files, dump, from, components.GetValueOrDefault("PhysicsRef"));
        var named = from.StartsWith("Npc_", StringComparison.Ordinal) ? OwnActorNaming.Character
            : from.StartsWith("Enemy_", StringComparison.Ordinal) ? OwnActorNaming.Enemy : (OwnActorNaming?)null;
        double range = Number(row.GetValueOrDefault("CalcRadius"));
        return new OwnActorFacts(from, null, named is { } kind ? Shown(dump, kind, from, row) : "", named, health, attack,
            attack is null ? "" : table!.Value.Path + "/gamebalance_AttackParam", items.Count > 0 ? items.Count : null, itemsAt, drops, Schedules(files, dump, components.GetValueOrDefault("AIScheduleRef"), Own),
            range >= 1 ? (int)Math.Round(range) : null, hands.Right, hands.Left, floor, falls);
    }

    /// <summary>
    /// Which hands its model has, as Longshot asks: the bones <c>Weapon_R</c> and <c>Weapon_L</c>. Reads the whole model the
    /// first time.
    /// </summary>
    public static (bool Right, bool Left) Hands(DumpFolder dump, string model)
    {
        lock (KnownHands)
            if (KnownHands.TryGetValue((dump.Root, model), out var known)) return known;
        var bones = ActorLooks.BonesOf(dump, model);
        var hands = (bones?.Contains("Weapon_R") == true, bones?.Contains("Weapon_L") == true);
        lock (KnownHands) KnownHands[(dump.Root, model)] = hands;
        return hands;
    }

    /// <summary>The game's actors that go into a character's hand, by their names.</summary>
    public static List<string> HandActors(DumpFolder dump) => [.. dump.Files("Pack/Actor", "Npc_Equipment_*.pack*").Select(PackName)
        .Where(name => name.AsSpan("Npc_Equipment_".Length).IndexOfAnyExceptInRange('0', '9') < 0).Distinct().Order(StringComparer.Ordinal)];

    /// <summary>
    /// The game's actors with the model of this one, which differ from it by their colours at most
    /// (<c>Enemy_Wolfos_White</c> for <c>Enemy_Wolfos</c>), and then the others of its kind that have a model.
    /// </summary>
    public static (List<string> Same, List<string> Others) Looks(DumpFolder dump, string from)
    {
        string kind = from[..(from.IndexOf('_') + 1)];
        string? model = Model(from);
        var same = new List<string>();
        var others = new List<string>();
        foreach (string actor in dump.Files("Pack/Actor", kind + "*.pack*").Select(PackName).Distinct().Order(StringComparer.Ordinal))
            if (actor != from && Model(actor) is { } its) (its == model ? same : others).Add(actor);
        return (same, others);

        string? Model(string actor) => ActorLooks.Row(dump, "ActorInfo", actor) is { } row
            && row.GetValueOrDefault("ModelProjectName") is string { Length: > 0 } project && row.GetValueOrDefault("FmdbName") is string { Length: > 0 } fmdb
                ? $"{project}/{fmdb}" : null;
    }

    static string PackName(string file) => Path.GetFileName(file).Split('.')[0];

    static SarcArchive? Pack(DumpFolder dump, string actor)
    {
        if (!ActorLooks.ValidName(actor)) return null;
        string pack = $"Pack/Actor/{actor}.pack.zs";
        if (!dump.Exists(pack)) pack = pack[..^3];
        if (!dump.Exists(pack)) return null;
        try { return new SarcArchive(dump.Read(pack)); }
        catch (ImportException) { return null; }
    }

    /// <summary>The first list of drops, what falls when it is defeated in the usual way, and the path to it.</summary>
    /// <param name="tables">The component's list of tables.</param>
    static (string Path, List<Dictionary<string, object?>> Items) Items(SarcArchive files, DumpFolder dump, (string Path, object? Value)? tables)
    {
        return First(First(tables, "SubTableList"), "Items") is { } items
            && items.Path.Split('/').Count(part => part is Parent or "0") <= Followed && items.Value is List<object?> list
                ? (items.Path, [.. list.OfType<Dictionary<string, object?>>()]) : ("", []);

        // What the first file of a list says at a key.
        (string Path, object? Value)? First((string Path, object? Value)? list, string key) =>
            list is { } at && (at.Value as List<object?>)?.FirstOrDefault() is string { Length: > 0 } first && InPack(files, first)
                && Reach(files, dump, first, key) is { } found ? ($"{at.Path}/0/{found.Path}", found.Value) : null;
    }

    const string Parent = "$parent";

    /// <summary>
    /// Where a file has a key, as a path of Longshot's, and what is there. Longshot adds a value only the parent has to
    /// the copy, but cannot go into a list or a group only the parent has. The name of the parent is a reference like any
    /// other, though, so a path goes through it: the copy then gets a parent of its own, with the change in it.
    /// </summary>
    static (string Path, object? Value)? Reach(SarcArchive files, DumpFolder dump, string reference, string key)
    {
        string path = "";
        for (int up = 0; up <= Followed && Said(files, dump, reference) is { } said; up++)
        {
            if (said.TryGetValue(key, out var value)) return (path + key, value);
            // (Longshot looks for a parent in the actor's pack alone)
            if (Text(said, Parent) is not { } parent || !InPack(files, parent)) return null;
            (path, reference) = ($"{path}{Parent}/", parent);
        }
        return null;
    }

    static bool InPack(SarcArchive files, string reference) => files.TryRead(ActorBehaviour.Member(reference), out _);

    /// <summary>What a file says itself, without what it has from the file it is based on.</summary>
    static Dictionary<string, object?>? Said(SarcArchive files, DumpFolder dump, string reference)
    {
        string member = ActorBehaviour.Member(reference);
        return Byml.Load(files.TryRead(member, out var data) ? data : dump.Read(member)) as Dictionary<string, object?>;
    }

    /// <summary>The schedules of its file, when one of them starts a talk. Others only call after the player as it walks by.</summary>
    static List<string>? Schedules(SarcArchive files, DumpFolder dump, string? reference, Func<string?, bool> own)
    {
        if (!own(reference) || Said(files, dump, reference!) is not { } schedule) return null;
        var found = new List<(string Path, object? Holder)>();
        if (schedule.TryGetValue("DefaultSchedule", out var usual)) found.Add(("DefaultSchedule", usual));
        var others = schedule.GetValueOrDefault("ConditionalSchedule") as List<object?> ?? [];
        for (int at = 0; at < others.Count; at++) found.Add(($"ConditionalSchedule/{at}", others[at]));
        return found.Any(item => Talks(item.Holder)) ? [.. found.Select(item => item.Path)] : null;

        static bool Talks(object? holder) => ((holder as Dictionary<string, object?>)?.GetValueOrDefault("EventEntry") as List<object?> ?? [])
            .OfType<Dictionary<string, object?>>().Any(entry => Text(entry, "$type")?.EndsWith("OnPlayerTalk", StringComparison.Ordinal) == true);
    }

    /// <summary>What it holds: the actors its equipment's table starts with, those Longshot's <c>holds</c> sets.</summary>
    static (string Right, string Left) Hands(SarcArchive files, DumpFolder dump, Dictionary<string, object?>? user)
    {
        if (user is null || Text(user, "BlackboardTableRef") is not { } board) return ("", "");
        var texts = (ActorFacter.Load(files, dump, board)?.GetValueOrDefault("BlackboardParamStringArray") as List<object?> ?? [])
            .OfType<Dictionary<string, object?>>().ToList();
        string At(string hand) => Enumerable.Range(1, 2).Where(n => Text(user, $"AccessoryBindBoneName{n}") == hand)
            .Select(n => texts.FirstOrDefault(entry => Text(entry, "BBKey") == $"EquipmentUser_Accessory{n}") is { } entry
                ? Text(entry, "InitValConverted") : null).FirstOrDefault(text => text is { Length: > 0 }) ?? "";
        return (At("Weapon_R"), At("Weapon_L"));
    }

    /// <summary>
    /// The physics file that keeps a copy on the ground. Some of the game's characters go through it (their controllers' files
    /// are named <c>..._ThroughGround</c>): the game holds its own where it is placed, and a copy falls. Another file of the same pack
    /// that stands does for it, as seen in the game with a Kokiri.
    /// </summary>
    static (string? Floor, string? Falls) Ground(SarcArchive files, DumpFolder dump, string from, string? physics)
    {
        if (string.IsNullOrEmpty(physics) || Controller(physics) is not ("Free", var controls)) return (null, null);
        string own = ActorBehaviour.Member(physics), name = PackName(own);
        // Those that fly go through the ground too, and are to stay in the air.
        if (!controls.Contains(ThroughGround, StringComparison.Ordinal))
            return (null, $"{from} does not stand on the ground, and whether a copy of it stays in the air has not been tried.");
        string wanted = name.Replace(ThroughGround, "", StringComparison.Ordinal);
        string? floor = files.Names.Where(file => file.StartsWith("Component/Physics/", StringComparison.Ordinal) && file != own
                && Controller(file) is { State: not "Free" })
            .OrderByDescending(file => PackName(file) == wanted).ThenByDescending(file => Common(PackName(file), wanted))
            .ThenBy(file => file, StringComparer.Ordinal).FirstOrDefault();
        return floor is not null ? (floor, null)
            : (null, $"A copy of {from} falls through the ground as the game starts it: its physics does not stand, and its pack has none that does.");

        // How a physics file moves its actor, and the file that says it.
        (string State, string File)? Controller(string file)
        {
            try
            {
                return ActorFacter.Load(files, dump, file) is { } component && Text(component, "ControllerSetPath") is { Length: > 0 } set
                    && ActorFacter.Load(files, dump, set) is { } controllers && Text(controllers, "PathCharacterController") is { Length: > 0 } character
                    && ActorFacter.Load(files, dump, character) is { } controller ? (Text(controller, "DefaultMoveState") ?? "", character) : null;
            }
            catch (ImportException) { return null; }
        }

        static int Common(string a, string b) => a.Zip(b).TakeWhile(pair => pair.First == pair.Second).Count();
    }

    /// <summary>The name the game shows for an actor: the text its row's <c>ActorName</c> names, in English where the dump has it.</summary>
    static string Shown(DumpFolder dump, OwnActorNaming kind, string actor, Dictionary<string, object?> row)
    {
        if (kind == OwnActorNaming.Character && ActorLooks.Row(dump, "GameActorInfo", actor)?.GetValueOrDefault("HasSpeakerName") is not true) return "";
        return Names(dump).GetValueOrDefault(GameText.Key(kind == OwnActorNaming.Character ? CharacterFile : EnemyFile, (Text(row, "ActorName") ?? actor) + "_Name")) ?? "";
    }

    internal const string CharacterFile = "ActorMsg/Npc.msbt", EnemyFile = "ActorMsg/Enemy.msbt";

    static Dictionary<string, string> Names(DumpFolder dump)
    {
        lock (KnownNames)
            if (KnownNames.TryGetValue(dump.Root, out var known)) return known;
        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        var texts = GameText.Discover(dump);
        if ((texts.FirstOrDefault(text => text.Locale.StartsWith("en", StringComparison.Ordinal)) ?? texts.FirstOrDefault()) is { } language)
            try
            {
                var archive = new SarcArchive(dump.Read(language.Source));
                foreach (string file in new[] { CharacterFile, EnemyFile })
                    if (archive.TryRead(file, out var data))
                        foreach (var message in MsbtReader.Read(data)) names.TryAdd(GameText.Key(file, message.Label), message.Text);
            }
            catch (ImportException) { }
        lock (KnownNames) KnownNames[dump.Root] = names;
        return names;
    }

    static string Named(string reference) => PackName(reference);

    static string? Text(Dictionary<string, object?> holder, string key) => holder.GetValueOrDefault(key) as string;

    static double Number(object? value) => value switch
    {
        int number => number,
        uint number => number,
        BymlU32 number => number.Value,
        float number => number,
        _ => 0,
    };
}
