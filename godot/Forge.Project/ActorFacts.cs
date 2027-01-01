using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>
/// What an actor of the game has that a block can change, read from its pack in the dump: its life (whether it has a
/// life component, whether that starts invincible, its most life and the file that holds it), its attack power, how much
/// of each weapon's damage it takes, how far it sees and hears, and whether it has a model. Each file is named by its
/// path in the pack, which is also the path a patch of it names (it reaches every pack that holds that file).
/// </summary>
/// <param name="Exists">The dump has a pack for the actor.</param>
/// <param name="HasLife">It has a life component (a <c>LifeRef</c>): Longshot reads its life only then.</param>
/// <param name="StartsInvincible">Its life component starts it invincible (as every town character's does).</param>
/// <param name="LifeFile">The file of its most life (<c>Life/LifeParameters/...</c>), when it names one.</param>
/// <param name="DamageRates">The weapons it names a damage rate for, by their name, with the rate.</param>
public sealed record ActorFacts(string Actor, bool Exists, bool HasLife, bool StartsInvincible,
    string? LifeFile, int? MaxLife, string? AttackFile, int? AttackPower, string? DamageFile,
    IReadOnlyDictionary<string, float> DamageRates, string? PerceptionFile, float? Sight, float? Hearing,
    bool HasModel)
{
    /// <summary>
    /// It can be hurt and have its life changed: a life component that does not start invincible and a most life of at
    /// least 1 (Longshot's <c>setLife</c> and <c>damage</c> want both). Never Link, whose life is <c>player.set</c>'s.
    /// </summary>
    public bool TakesDamage => HasLife && !StartsInvincible && MaxLife is >= 1 && Actor != "Player";

    /// <summary>The facts of an actor the dump has no pack for.</summary>
    public static ActorFacts None(string actor) => new(actor, false, false, false, null, null, null, null, null,
        new Dictionary<string, float>(), null, null, null, false);
}

/// <summary>Reads <see cref="ActorFacts"/> from the dump.</summary>
public static class ActorFacter
{
    /// <summary>
    /// The values of <c>InitInvincibilityType</c> that start an actor invincible (Murmur3 hashes whose names are not
    /// known): 310 of the 311 characters with a life component have one. <c>None</c> (3069107721) does not.
    /// </summary>
    public static readonly uint[] Invincible = [438106750u, 3123364675u];

    /// <summary>
    /// The weapons and attacks a damage rate is named by (<c>ExternalDamageParameters.DamageRates</c> is keyed by the
    /// Murmur3 hash of each name). One of the nineteen keys the files use has no known name and is not offered.
    /// </summary>
    public static readonly string[] Weapons =
        ["SmallWeapon", "LargeWeapon", "ThrustWeapon", "Arrow", "Bomb", "Boomerang", "Hookshot", "Hammer", "Fire",
         "Beam", "Shockwave", "Shield", "Body", "Bottle", "SlingshotBullet", "Spike", "Impulse", "Durability"];

    static readonly Dictionary<(string Dump, string Actor), ActorFacts> Known = [];

    /// <summary>The facts of <paramref name="actor"/> (the name of its pack, <c>Enemy_Octorok</c>), kept for the session.</summary>
    public static ActorFacts Read(DumpFolder dump, string actor)
    {
        lock (Known)
            if (Known.TryGetValue((dump.Root, actor), out var known)) return known;
        var facts = ReadNow(dump, actor);
        lock (Known) Known[(dump.Root, actor)] = facts;
        return facts;
    }

    static ActorFacts ReadNow(DumpFolder dump, string actor)
    {
        if (!CharacterEdits.ValidName(actor)) return ActorFacts.None(actor);
        string pack = $"Pack/Actor/{actor}.pack.zs";
        if (!dump.Exists(pack)) pack = pack[..^3];
        if (!dump.Exists(pack)) return ActorFacts.None(actor);
        SarcArchive files;
        try { files = new SarcArchive(dump.Read(pack)); }
        catch (ImportException) { return ActorFacts.None(actor); }
        var components = ActorBehaviour.Components(files, actor);

        bool hasLife = false, invincible = false;
        string? lifeFile = null, damageFile = null;
        int? maxLife = null;
        var rates = new Dictionary<string, float>(StringComparer.Ordinal);
        if (components.TryGetValue("LifeRef", out var lifeRef) && Load(files, dump, lifeRef) is { } life)
        {
            hasLife = true;
            invincible = life.GetValueOrDefault("InitInvincibilityType") is BymlU32 kind && Invincible.Contains(kind.Value);
            if (life.GetValueOrDefault("LifeParameters") is string parameters && parameters.Length > 0)
            {
                lifeFile = ActorBehaviour.Member(parameters);
                maxLife = Whole(Load(files, dump, parameters)?.GetValueOrDefault("MaxLife"));
                if (maxLife is null) lifeFile = null;
            }
            if (life.GetValueOrDefault("DamageParameters") is string damage && damage.Length > 0
                && Load(files, dump, damage) is { } damageParameters
                && (damageParameters.GetValueOrDefault("ExternalDamageParameters") as Dictionary<string, object?>)
                    ?.GetValueOrDefault("DamageRates") is BymlHash32 table)
            {
                damageFile = ActorBehaviour.Member(damage);
                foreach (string weapon in Weapons)
                    if (table.TryGetValue(Murmur3.Hash32(weapon), out var rate) && Real(rate) is { } value)
                        rates[weapon] = value;
                if (rates.Count == 0) damageFile = null;
            }
        }

        string? attackFile = null;
        int? attack = null;
        if (components.TryGetValue("GameParameterTableRef", out var tableRef)
            && (Load(files, dump, tableRef)?.GetValueOrDefault("Components") as Dictionary<string, object?>)
                ?.GetValueOrDefault("gamebalance_AttackParam") is string attackRef && attackRef.Length > 0)
        {
            attack = Whole(Load(files, dump, attackRef)?.GetValueOrDefault("BaseAttackPower"));
            if (attack is not null) attackFile = ActorBehaviour.Member(attackRef);
        }

        string? perceptionFile = null;
        float? sight = null, hearing = null;
        if (components.TryGetValue("PerceptionReceiverRef", out var perceptionRef)
            && Load(files, dump, perceptionRef) is { } perception)
        {
            sight = Real((perception.GetValueOrDefault("SightParam") as Dictionary<string, object?>)?.GetValueOrDefault("DiscoverHorizontalRange"));
            hearing = Real((perception.GetValueOrDefault("HearingParam") as Dictionary<string, object?>)?.GetValueOrDefault("Range"));
            if (sight is not null || hearing is not null) perceptionFile = ActorBehaviour.Member(perceptionRef);
        }

        return new ActorFacts(actor, true, hasLife, invincible, lifeFile, maxLife, attackFile, attack, damageFile, rates,
            perceptionFile, sight, hearing, components.ContainsKey("ModelInfoRef"));
    }

    /// <summary>
    /// A parameter file by a reference to it (<c>Work/Life/....gyml</c>), with the values of its <c>$parent</c> chain
    /// under its own: from the actor's pack, else from the RomFS. Null when neither has it.
    /// </summary>
    public static Dictionary<string, object?>? Load(SarcArchive files, DumpFolder dump, string reference)
    {
        var chain = new List<Dictionary<string, object?>>();
        for (int depth = 0; depth < 16 && Own(files, dump, reference) is { } parameters; depth++)
        {
            chain.Add(parameters);
            if (parameters.GetValueOrDefault("$parent") is not string parent || parent.Length == 0) break;
            reference = parent;
        }
        if (chain.Count == 0) return null;
        var merged = new Dictionary<string, object?>(StringComparer.Ordinal);
        for (int i = chain.Count - 1; i >= 0; i--) merged = Merge(merged, chain[i]);
        merged.Remove("$parent");
        return merged;
    }

    /// <summary>The same without those of its <c>$parent</c>.</summary>
    internal static Dictionary<string, object?>? Own(SarcArchive files, DumpFolder dump, string reference)
    {
        string member = ActorBehaviour.Member(reference);
        byte[]? bytes = files.TryRead(member, out var inPack) ? inPack : dump.Exists(member) ? dump.Read(member) : Shared(dump, member);
        if (bytes is null) return null;
        try { return Byml.Load(bytes) as Dictionary<string, object?>; }
        catch (ImportException) { return null; }
    }

    static readonly Dictionary<string, Dictionary<string, string>> SharedPacks = [];

    /// <summary>
    /// A file of the game's shared packs (<c>Pack/ResidentCommon.pack.zs</c> and the other packs beside the actors'
    /// folder), where the files many actors use are kept: every character's life component is there, not in its pack.
    /// </summary>
    /// <summary>A file of the game's shared packs by its path there, or null.</summary>
    public static byte[]? SharedFile(DumpFolder dump, string member) => Shared(dump, member);

    static byte[]? Shared(DumpFolder dump, string member)
    {
        Dictionary<string, string>? index;
        lock (SharedPacks)
            if (!SharedPacks.TryGetValue(dump.Root, out index))
            {
                index = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (string pack in dump.Files("Pack", "*.pack*").Where(path => path.Count(c => c == '/') == 1
                    && !path.Contains("ZsDic", StringComparison.Ordinal)).Order(StringComparer.Ordinal))
                {
                    try
                    {
                        foreach (string name in new SarcArchive(dump.Read(pack)).Names) index.TryAdd(name, pack);
                    }
                    catch (ImportException) { }
                }
                SharedPacks[dump.Root] = index;
            }
        return index.TryGetValue(member, out var holder) && new SarcArchive(dump.Read(holder)).TryRead(member, out var data)
            ? data : null;
    }

    static Dictionary<string, object?> Merge(Dictionary<string, object?> under, Dictionary<string, object?> over)
    {
        var merged = new Dictionary<string, object?>(under, StringComparer.Ordinal);
        foreach (var (key, value) in over)
            merged[key] = value is Dictionary<string, object?> inner && under.GetValueOrDefault(key) is Dictionary<string, object?> below
                ? Merge(below, inner) : value;
        return merged;
    }

    static int? Whole(object? value) => value switch
    {
        int number => number,
        BymlU32 number when number.Value <= int.MaxValue => (int)number.Value,
        _ => null,
    };

    static float? Real(object? value) => value switch
    {
        float number when float.IsFinite(number) => number,
        int number => number,
        _ => null,
    };
}
