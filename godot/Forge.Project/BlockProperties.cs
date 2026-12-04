using System.Globalization;
using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>
/// A property of an actor a block can change. <c>Live</c>: changed while the game runs, through Longshot's mod API, on
/// the actors made from one actor file that are there then. Otherwise it is a load-time value of the actor's data files,
/// written as a patch of the file (or, for what a patch cannot say, a changed copy of it), and it holds from the game's start.
/// </summary>
/// <param name="Ops">The changes it takes: <c>set</c>, <c>add</c>, <c>sub</c>, <c>mul</c>, or <c>on</c> / <c>off</c>.</param>
/// <param name="Least">The least value the editor takes, and <paramref name="Most"/> the most.</param>
/// <param name="Arg">The placeholder of its second name (the weapon of a damage rate), or empty for none.</param>
public sealed record ActorProperty(string Id, string Words, bool Live, string[] Ops, double Least, double Most, bool Whole,
    string Arg, BlockStatus Status, string Note);

/// <summary>
/// A load-time change of an actor's data: the actor (its file's name, <c>Enemy_Octorok</c>), the property, how it is
/// changed and by what, and the weapon for a damage rate. Kept in the blocks' file beside the rules.
/// </summary>
public sealed record ActorTuning(string Actor, string Property, string Op, string Value, string Arg = "", string? Name = null);

/// <summary>One of the world's states a rule can turn on or off: Longshot's name, its words, how far it was seen to work and why.</summary>
public sealed record WorldState(string Id, string Words, BlockStatus Status, string Note)
{
    /// <summary>Its words in a list: a state not run in a game yet says so.</summary>
    public string Listed => Status == BlockStatus.Proven ? Words : Words + " (not run in a game yet)";
}

/// <summary>The catalog of what blocks can change on actors and in the world, and the checks against the game's data.</summary>
public static class BlockProperties
{
    /// <summary>The properties a rule's action changes while the game runs.</summary>
    public static readonly ActorProperty[] LiveProperties =
    [
        new("health", "health", true, ["set", "add", "sub"], 0, 10000, true, "", BlockStatus.Preview,
            "Set to 0 (a defeat) was run in a game by the owner; other values are in Longshot's docs, not run yet. "
            + "actors.setLife on each actor of the file that is there, kept up to its most; set to 0 defeats it (actors.damage, a hit "
            + "from Link at or above its life, so the game's death and drops play), while an increase or decrease stops at 1. "
            + "Only an actor with a life component that does not start invincible and has a most health: town characters "
            + "start invincible, so they have none."),
        new("shown", "shown", true, ["on", "off"], 0, 1, true, "", BlockStatus.Preview,
            "In Longshot's docs, not run in a game yet. actors.setVisible: a hidden actor still collides and acts. Only an actor with a model."),
    ];

    /// <summary>The properties changed in the actor's data files, from the game's start.</summary>
    public static readonly ActorProperty[] LoadProperties =
    [
        new("max-health", "most health", false, ["set", "add", "sub", "mul"], 1, 10000, true, "", BlockStatus.Preview,
            "MaxLife of its life parameters file (Life/LifeParameters/...), and the same value in its row of "
            + "RSDB/GameActorInfo (the game keeps a copy there; which one it reads has not been seen). Not run in a game."),
        new("attack", "attack power", false, ["set", "add", "sub", "mul"], 0, 1000, true, "", BlockStatus.Preview,
            "BaseAttackPower of its attack file (GameBalance/AttackParam/...). Not run in a game."),
        new("sight", "sight range", false, ["set", "add", "sub", "mul"], 0, 500, false, "", BlockStatus.Preview,
            "SightParam's DiscoverHorizontalRange and AlertHorizontalRange of its perception file, in metres. Not run in a game."),
        new("hearing", "hearing range", false, ["set", "add", "sub", "mul"], 0, 500, false, "", BlockStatus.Preview,
            "HearingParam's Range of its perception file, in metres. Not run in a game."),
        new("damage-from", "damage taken from", false, ["set", "mul"], 0, 100, false, "weapon", BlockStatus.Preview,
            "The weapon's rate in ExternalDamageParameters.DamageRates of its damage file (1 is the game's usual, 0 no damage). "
            + "Not run in a game."),
    ];

    const string WorldUnrun = "In Longshot's docs (writes.md, The world's state), not run in a game yet: Longshot's own reference "
        + "lists that a run must confirm each state does what its name says.";

    /// <summary>
    /// The world's states (<c>world.setState</c>), each with its own status: what a game run showed, not what the API
    /// promises (it writes the state's flags; whether the game then does what the name says is the run's to show).
    /// </summary>
    public static readonly WorldState[] WorldStates =
    [
        new("openForest", "the Kokiri Forest's exit is open", BlockStatus.Proven, "Run in a game by the owner: the exit opened."),
        new("openDoorOfTime", "the Door of Time is open", BlockStatus.LeftOut,
            "a game run (2026-12-04) showed the door stays shut. Longshot writes the flag Market_Child_TimeTempleDoor_Opened, "
            + "but the game's own opening also saves a switch of the door's event trigger, which Longshot does not write. "
            + "See docs/longshot-needs.md."),
        new("kakarikoGate", "the Kakariko guard lets Link up Death Mountain", BlockStatus.Preview, WorldUnrun),
        new("gerudoCard", "Link has the Gerudo card", BlockStatus.Preview, WorldUnrun),
        new("ganonCastleGate", "Ganon's castle's gate is open", BlockStatus.Preview, WorldUnrun),
        new("trialForest", "the Forest trial's barrier is down", BlockStatus.Preview, WorldUnrun),
        new("trialFire", "the Fire trial's barrier is down", BlockStatus.Preview, WorldUnrun),
        new("trialWater", "the Water trial's barrier is down", BlockStatus.Preview, WorldUnrun),
        new("trialShadow", "the Shadow trial's barrier is down", BlockStatus.Preview, WorldUnrun),
        new("trialSpirit", "the Spirit trial's barrier is down", BlockStatus.Preview, WorldUnrun),
        new("trialLight", "the Light trial's barrier is down", BlockStatus.Preview, WorldUnrun),
        new("trialsCleared", "the tower's barrier is gone", BlockStatus.Preview, WorldUnrun),
        new("ganonBossKey", "Link has Ganon's boss key", BlockStatus.Preview, WorldUnrun),
    ];

    /// <summary>The world's states the editor offers: every one not left out.</summary>
    public static readonly WorldState[] OfferedWorldStates = [.. WorldStates.Where(item => item.Status != BlockStatus.LeftOut)];

    /// <summary>A world state by its id; null when there is none.</summary>
    public static WorldState? World(string id) => WorldStates.FirstOrDefault(item => item.Id == id);

    /// <summary>The words of each change.</summary>
    public static readonly (string Op, string Words, string Code)[] Ops =
    [
        ("set", "set to", "="), ("add", "increase by", "+="), ("sub", "decrease by", "-="), ("mul", "multiply by", "*="),
        ("on", "on", "= true"), ("off", "off", "= false"),
    ];

    public static ActorProperty? Property(string id) =>
        LiveProperties.FirstOrDefault(item => item.Id == id) ?? LoadProperties.FirstOrDefault(item => item.Id == id);

    public static string OpWords(string op) => Ops.FirstOrDefault(item => item.Op == op).Words ?? op;

    /// <summary>
    /// Why <paramref name="facts"/>' actor has not got the property (with <paramref name="arg"/>, a damage rate's weapon),
    /// in words; null when it has. This is what keeps a block to what the game can do: a town character has no health.
    /// </summary>
    public static string? Missing(ActorFacts facts, string property, string arg = "")
    {
        string actor = facts.Actor;
        if (!facts.Exists) return $"The game has no actor {actor}.";
        return property switch
        {
            "health" or "max-health" or "damage-from" when !facts.HasLife =>
                $"{actor} has no life component: nothing hurts it, so it has no health to change.",
            "health" or "max-health" or "damage-from" when facts.StartsInvincible =>
                $"{actor} starts invincible (as every town character does): the game never takes its health.",
            "health" when !facts.TakesDamage => $"{actor} has no most health in its data, so Longshot cannot set its health.",
            "max-health" when facts.LifeFile is null => $"{actor} names no life parameters file, so it has no most health of its own.",
            "damage-from" when facts.DamageFile is null => $"{actor} names no damage rates.",
            "damage-from" when !facts.DamageRates.ContainsKey(arg) =>
                $"{actor} has no damage rate for {(arg.Length == 0 ? "that weapon" : arg)}. It has: "
                + string.Join(", ", facts.DamageRates.Keys) + ".",
            "shown" when !facts.HasModel => $"{actor} has no model, so there is nothing to show or hide.",
            "attack" when facts.AttackFile is null => $"{actor} has no attack file, so it has no attack power.",
            "sight" when facts.Sight is null => $"{actor} has no sight range in its data.",
            "hearing" when facts.Hearing is null => $"{actor} has no hearing range in its data.",
            _ when Property(property) is null => $"There is no property {property}.",
            _ => null,
        };
    }

    /// <summary>The value the game's data gives the property now, as shown beside a block; null when it has none.</summary>
    public static double? Now(ActorFacts facts, string property, string arg = "") => property switch
    {
        "health" or "max-health" => facts.MaxLife,
        "attack" => facts.AttackPower,
        "sight" => facts.Sight,
        "hearing" => facts.Hearing,
        "damage-from" => facts.DamageRates.TryGetValue(arg, out float rate) ? rate : null,
        _ => null,
    };

    /// <summary>The value after a change, kept within the property's limits.</summary>
    public static double Apply(ActorProperty property, string op, double now, double amount)
    {
        double value = op switch { "add" => now + amount, "sub" => now - amount, "mul" => now * amount, _ => amount };
        if (property.Whole) value = Math.Round(value, MidpointRounding.AwayFromZero);
        return Math.Clamp(value, property.Least, property.Most);
    }

    /// <summary>What is wrong with a load-time change on its own (the game's data is checked by <see cref="Missing"/>).</summary>
    public static List<string> ProblemsOf(ActorTuning tuning)
    {
        var problems = new List<string>();
        if (!CharacterEdits.ValidName(tuning.Actor.Trim()))
            problems.Add("Name the actor whose data changes (its file's name, such as Enemy_Octorok).");
        var property = LoadProperties.FirstOrDefault(item => item.Id == tuning.Property);
        if (property is null)
        {
            problems.Add("Choose what of the actor changes.");
            return problems;
        }
        if (!property.Ops.Contains(tuning.Op)) problems.Add($"Its {property.Words} cannot be changed that way.");
        if (property.Arg.Length > 0 && !ActorFacter.Weapons.Contains(tuning.Arg))
            problems.Add("Choose the weapon whose damage changes.");
        if (!Blocks.ValidNumber(tuning.Value, out double value))
            problems.Add("The amount is not a number.");
        else if (tuning.Op == "mul" ? value < 0 || value > 100 : value < (tuning.Op == "set" ? property.Least : 0) || value > property.Most)
            problems.Add(tuning.Op == "mul" ? "Multiply by 0 to 100." : $"The amount is {(tuning.Op == "set" ? property.Least : 0)} to {property.Most}.");
        else if (property.Whole && tuning.Op != "mul" && value != Math.Floor(value))
            problems.Add($"Its {property.Words} is a whole number.");
        return problems;
    }

    /// <summary>The problems of a load-time change, the game's data checked too.</summary>
    public static List<string> ProblemsOf(ActorTuning tuning, ActorFacts facts)
    {
        var problems = ProblemsOf(tuning);
        if (Property(tuning.Property) is not null && Missing(facts, tuning.Property, tuning.Arg) is { } missing)
            problems.Add(missing);
        return problems;
    }

    /// <summary>The sentence of a load-time change.</summary>
    public static string Describe(ActorTuning tuning)
    {
        var property = Property(tuning.Property);
        string what = property is null ? tuning.Property : property.Arg.Length > 0
            ? $"{property.Words} {tuning.Arg}" : property.Words;
        return $"From the game's start, {tuning.Actor.Trim()}'s {what}: {OpWords(tuning.Op)} {tuning.Value.Trim()}";
    }
}

/// <summary>
/// Writes the blocks' load-time changes into the mod: each as a Longshot patch of the actor's data file (the file's path
/// in the pack is what the patch names, so the change reaches every actor whose pack holds that file, which the build
/// output says), and the most health in RSDB/GameActorInfo's row too. What a patch cannot say goes into a changed copy of
/// the file, as the build output says, when the export may use game files.
/// </summary>
public static class BlockTunings
{
    /// <summary>The patch files, by their path in the mod.</summary>
    /// <param name="copies">Gets the copies of files with changes no patch can say; null: they are named in the warnings.</param>
    public static List<(string Path, byte[] Data)> Collect(DumpFolder dump, string projectDir, ICollection<string> warnings,
        ICollection<GameCopy>? copies = null)
    {
        var files = new List<(string Path, byte[] Data)>();
        List<ActorTuning> tunings;
        try { tunings = Blocks.Read(projectDir).AllTunings; }
        catch (InvalidOperationException) { return files; }
        if (tunings.Count == 0) return files;

        // Each file's changes, by the file (its path in a pack) and the path of the value in it.
        var edits = new SortedDictionary<string, (string Actor, SortedDictionary<string, (string[] Path, object Value, string From)> Values)>(StringComparer.Ordinal);
        var rows = new SortedDictionary<string, (long Value, string From)>(StringComparer.Ordinal);
        var said = new List<string>();
        foreach (var tuning in tunings)
        {
            string actor = tuning.Actor.Trim();
            string shown = BlockProperties.Describe(tuning);
            var facts = ActorFacter.Read(dump, actor);
            var problems = BlockProperties.ProblemsOf(tuning, facts);
            if (problems.Count > 0)
            {
                warnings.Add($"Blocks: \"{shown}\" is not exported: {string.Join(" ", problems)}");
                continue;
            }
            var property = BlockProperties.Property(tuning.Property)!;
            double amount = double.Parse(tuning.Value.Trim(), CultureInfo.InvariantCulture);
            var targets = tuning.Property switch
            {
                "max-health" => [(facts.LifeFile!, new[] { "MaxLife" })],
                "attack" => [(facts.AttackFile!, new[] { "BaseAttackPower" })],
                "sight" => [(facts.PerceptionFile!, new[] { "SightParam", "DiscoverHorizontalRange" }),
                    (facts.PerceptionFile!, new[] { "SightParam", "AlertHorizontalRange" })],
                "hearing" => [(facts.PerceptionFile!, new[] { "HearingParam", "Range" })],
                "damage-from" => [(facts.DamageFile!, new[] { "ExternalDamageParameters", "DamageRates", $"0x{Murmur3.Hash32(tuning.Arg):x8}" })],
                _ => new (string, string[])[0],
            };
            var changed = new List<string>();
            foreach (var (file, path) in targets)
            {
                var merged = Merged(dump, actor, file);
                if (Value(merged, path) is not { } now)
                {
                    if (path[^1] != "AlertHorizontalRange")
                        warnings.Add($"Blocks: \"{shown}\": {file} has no {string.Join('.', path)}, so it is not exported.");
                    continue;
                }
                double after = BlockProperties.Apply(property, tuning.Op, now, amount);
                object value = property.Whole ? (long)after : after;
                if (!edits.TryGetValue(file, out var held)) edits[file] = held = (actor, new(StringComparer.Ordinal));
                string key = string.Join('/', path);
                if (held.Values.TryGetValue(key, out var other) && !Equals(other.Value, value))
                    warnings.Add($"Blocks: \"{shown}\" and \"{other.From}\" both change {key} of {file}, which is one file: "
                        + $"\"{shown}\" is used.");
                held.Values[key] = (path, value, shown);
                changed.Add($"{(path[^1].StartsWith("0x", StringComparison.Ordinal) ? tuning.Arg : path[^1])} {Shown(now)} → {Shown(after)} in {file}");
            }
            if (tuning.Property == "max-health" && changed.Count > 0)
            {
                long most = (long)BlockProperties.Apply(property, tuning.Op, facts.MaxLife!.Value, amount);
                rows[actor] = (most, shown);
                changed.Add("its row of RSDB/GameActorInfo");
            }
            if (changed.Count > 0) said.Add($"{shown} ({string.Join("; ", changed)})");
        }

        var reached = new List<string>();
        foreach (var (file, (actor, values)) in edits)
        {
            if (Raw(dump, actor, file) is not { } raw) continue;
            object? original = Byml.Load(raw);
            object? edited = DataEdits.Editable(original);
            foreach (var (_, (path, value, _)) in values) Set(edited, path, value);
            var found = new List<string>();
            var inFile = copies is null ? null : new List<DataEdits.FileValue>();
            var patches = DataEdits.Patches(file, original, edited, found, inFile);
            foreach (string warning in found) warnings.Add($"Blocks: {file}: {warning}");
            if (inFile is { Count: > 0 }) copies!.Add(DataEdits.CopyWith(dump, $"Pack/Actor/{actor}.pack.zs/{file}", raw, inFile));
            for (int part = 0; part < patches.Count; part++)
                files.Add(($"patches/blocks/{file}{(part == 0 ? "" : $".{part:D3}")}.json", patches[part]));
            var carriers = CharacterExport.Carriers(dump, file).Actors;
            if (carriers.Count > 1)
                reached.Add($"{file} is in {carriers.Count} actors' packs ({string.Join(", ", carriers.Take(6))}"
                    + $"{(carriers.Count > 6 ? ", ..." : "")}), and the change reaches all of them");
        }
        if (rows.Count > 0) files.AddRange(Rows(dump, rows, warnings));
        if (said.Count > 0)
            warnings.Add("Blocks: load-time changes are written as patches of the game's data files, which Longshot applies "
                + $"as the game loads (not seen in a game yet): {string.Join("; ", said)}."
                + (reached.Count > 0 ? $" Shared files: {string.Join("; ", reached)}." : ""));
        return files;
    }

    static string Shown(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);

    /// <summary>A file of an actor's pack as the game has it: in its pack, else in the shared packs.</summary>
    static byte[]? Raw(DumpFolder dump, string actor, string file)
    {
        string pack = $"Pack/Actor/{actor}.pack.zs";
        if (!dump.Exists(pack)) pack = pack[..^3];
        return dump.Exists(pack) && new SarcArchive(dump.Read(pack)).TryRead(file, out var data) ? data
            : ActorFacter.SharedFile(dump, file);
    }

    /// <summary>The file with its parents' values (the value a change starts from may be a parent's).</summary>
    static Dictionary<string, object?>? Merged(DumpFolder dump, string actor, string file)
    {
        string pack = $"Pack/Actor/{actor}.pack.zs";
        if (!dump.Exists(pack)) pack = pack[..^3];
        return dump.Exists(pack) ? ActorFacter.Load(new SarcArchive(dump.Read(pack)), dump, file) : null;
    }

    static double? Value(object? root, string[] path)
    {
        object? at = root;
        foreach (string part in path)
            at = at switch
            {
                Dictionary<string, object?> map => map.GetValueOrDefault(part),
                BymlHash32 hashes when part.StartsWith("0x", StringComparison.Ordinal)
                    && uint.TryParse(part.AsSpan(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint key) => hashes.GetValueOrDefault(key),
                _ => null,
            };
        return at switch { int whole => whole, float real => real, BymlU32 u => u.Value, long l => l, double d => d, _ => null };
    }

    /// <summary>Sets a value in an <see cref="DataEdits.Editable"/> tree, making the maps on its way.</summary>
    static void Set(object? root, string[] path, object value)
    {
        if (root is not Dictionary<string, object?> at) return;
        for (int i = 0; i < path.Length - 1; i++)
        {
            if (at.GetValueOrDefault(path[i]) is not Dictionary<string, object?> inner)
                at[path[i]] = inner = new Dictionary<string, object?>(StringComparer.Ordinal);
            at = inner;
        }
        at[path[^1]] = value;
    }

    /// <summary>The rows patch of RSDB/GameActorInfo for the changed most health.</summary>
    static IEnumerable<(string Path, byte[] Data)> Rows(DumpFolder dump, SortedDictionary<string, (long Value, string From)> rows,
        ICollection<string> warnings)
    {
        string? table = dump.Files("RSDB", "GameActorInfo*").Order(StringComparer.Ordinal).FirstOrDefault();
        if (table is null || DataEdits.Find(dump, table) is not { } found)
        {
            warnings.Add("Blocks: the game has no RSDB/GameActorInfo, so the most health is changed in the life files only.");
            yield break;
        }
        object? original = Byml.Load(found.Data);
        if (DataEdits.Editable(original) is not List<object?> edited) yield break;
        foreach (var row in edited.OfType<Dictionary<string, object?>>())
            if (row.GetValueOrDefault("__RowId") is string id && rows.TryGetValue(id, out var change) && row.ContainsKey("MaxLife"))
                row["MaxLife"] = change.Value;
        var found2 = new List<string>();
        var patches = DataEdits.Patches(found.Target, original, edited, found2);
        foreach (string warning in found2) warnings.Add($"Blocks: {found.Target}: {warning}");
        for (int part = 0; part < patches.Count; part++)
            yield return ($"patches/blocks/{found.Target}{(part == 0 ? "" : $".{part:D3}")}.json", patches[part]);
    }
}
