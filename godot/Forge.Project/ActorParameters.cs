using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>
/// One entry of an actor type's blackboard, as its <c>BlackboardParamTable</c> declares it.
/// </summary>
/// <param name="Name">The entry's key (<c>BBKey</c>), which is also its key in a placement's <c>Dynamic</c>.</param>
/// <param name="Type">The table's type, as its array is named: <c>Bool</c>, <c>S32</c>, <c>F32</c>, <c>String</c>,
/// <c>U32</c>, <c>Vec3f</c> and others.</param>
/// <param name="Default">The value the type starts with, in the type a placement's <c>Dynamic</c> holds it:
/// bool, int, float, string, <see cref="BymlU32"/>, <see cref="BymlU64"/>, <see cref="BymlS64"/>,
/// <see cref="BymlF64"/>, or a list of three floats. Null for a type a placement cannot hold.</param>
/// <param name="Instance">The table marks it as an instance parameter (<c>IsInstanceParam</c>): one a placement sets.</param>
/// <param name="Table">The table's file, by its path in a pack.</param>
/// <param name="Enum">The enum class it holds a value of (<c>EnumClassName</c>), when it names one. Its members are not
/// listed in the dump.</param>
/// <param name="StringType">The longest text it holds (<c>StringParamType</c>, such as <c>String128</c>).</param>
public sealed record ActorParameter(string Name, string Type, object? Default, bool Instance, string Table,
    string? Enum = null, string? StringType = null)
{
    /// <summary>Whether a placement can hold a value of it: a number, true or false, text, or a vector.</summary>
    public bool Placeable => Default is not null;
}

/// <summary>
/// Reads an actor type's parameter list from the dump: its <c>ActorParam</c>'s <c>BlackboardRef</c> names a
/// <c>BlackboardInfo</c>, which lists <c>BlackboardParamTable</c> files, each with arrays of typed entries
/// (<c>BlackboardParamBoolArray</c>, <c>BlackboardParamS32Array</c>, ...). A placement's <c>Dynamic</c> sets the entries
/// marked <c>IsInstanceParam</c>. Files are looked up in the actor's pack, then loose in the RomFS, then in the shared
/// packs; <c>$parent</c> chains are followed, the child's entries first.
/// </summary>
public static class ActorParameters
{
    const string Prefix = "BlackboardParam", Suffix = "Array";

    static readonly Dictionary<(string Dump, string Actor), IReadOnlyList<ActorParameter>> Known = [];

    /// <summary>
    /// Every entry the actor's tables declare, by name, in the order the tables list them. Empty when the dump has no
    /// pack or no blackboard for it. Kept for the session.
    /// </summary>
    public static IReadOnlyList<ActorParameter> Read(DumpFolder dump, string actor)
    {
        lock (Known)
            if (Known.TryGetValue((dump.Root, actor), out var known)) return known;
        IReadOnlyList<ActorParameter> found;
        try { found = ReadNow(dump, actor); }
        catch (ImportException) { found = []; }
        lock (Known) Known[(dump.Root, actor)] = found;
        return found;
    }

    /// <summary>The entries a placement can set: those marked as instance parameters, of a type it can hold.</summary>
    public static IEnumerable<ActorParameter> Placeable(DumpFolder dump, string actor) =>
        Read(dump, actor).Where(parameter => parameter.Instance && parameter.Placeable);

    static IReadOnlyList<ActorParameter> ReadNow(DumpFolder dump, string actor)
    {
        if (!CharacterEdits.ValidName(actor)) return [];
        string pack = $"Pack/Actor/{actor}.pack.zs";
        if (!dump.Exists(pack)) pack = pack[..^3];
        if (!dump.Exists(pack)) return [];
        var files = new SarcArchive(dump.Read(pack));
        var components = ActorBehaviour.Components(files, actor);
        var tables = new List<string>();
        if (components.TryGetValue("BlackboardRef", out var info))
            foreach (var level in Chain(files, dump, info))
                foreach (var table in (level.GetValueOrDefault("BlackboardParamTables") as List<object?>)?.OfType<string>() ?? [])
                    if (!tables.Contains(table)) tables.Add(table);
        // A component brings a table of its own, named after it: DropRef the Drop table, VolumeStatsUserRef the
        // VolumeStatsUser one.
        foreach (string component in components.Keys.Order(StringComparer.Ordinal))
        {
            string name = component.EndsWith("Ref", StringComparison.Ordinal) ? component[..^3] : component;
            string table = $"{TableFolder}{name}.engine__component__BlackboardParamTable.bgyml";
            if (!tables.Contains(table) && Exists(files, dump, table)) tables.Add(table);
        }
        var found = new List<ActorParameter>();
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (string table in tables)
            foreach (var level in Chain(files, dump, table))
                foreach (var parameter in Entries(level, ActorBehaviour.Member(table)))
                    if (names.Add(parameter.Name)) found.Add(parameter);
        return found;
    }

    /// <summary>The entries of one table file, without its parent's.</summary>
    public static IEnumerable<ActorParameter> Entries(IReadOnlyDictionary<string, object?> table, string file)
    {
        foreach (var (key, value) in table)
        {
            if (!key.StartsWith(Prefix, StringComparison.Ordinal) || !key.EndsWith(Suffix, StringComparison.Ordinal)
                || value is not List<object?> items) continue;
            string type = key[Prefix.Length..^Suffix.Length];
            foreach (var item in items.OfType<Dictionary<string, object?>>())
            {
                if (item.GetValueOrDefault("BBKey") is not string { Length: > 0 } name) continue;
                object? initial = item.TryGetValue("InitVal", out var given) ? given : item.GetValueOrDefault("InitValConverted");
                yield return new ActorParameter(name, type, Default(type, initial), item.GetValueOrDefault("IsInstanceParam") is true,
                    file, item.GetValueOrDefault("EnumClassName") as string is { Length: > 0 } named ? named : null,
                    item.GetValueOrDefault("StringParamType") as string);
            }
        }
    }

    /// <summary>
    /// A table's starting value in the type a placement's <c>Dynamic</c> holds: <c>S32</c> as an int, <c>U32</c> as a
    /// <see cref="BymlU32"/>, <c>Vec3f</c> as a list of three floats. Null for a type it cannot hold (matrices, pointers,
    /// custom types).
    /// </summary>
    public static object? Default(string type, object? initial) => type switch
    {
        "Bool" => initial is true,
        "S8" or "S16" or "S32" => (int)(Whole(initial) ?? 0),
        "U8" or "U16" or "U32" => new BymlU32((uint)Math.Clamp(Whole(initial) ?? 0, 0, uint.MaxValue)),
        "S64" => new BymlS64((long)(Whole(initial) ?? 0)),
        "U64" => new BymlU64(initial switch { BymlU64 big => big.Value, _ => (ulong)Math.Max(0, Whole(initial) ?? 0) }),
        "F32" => (float)(Real(initial) ?? 0),
        "F64" => new BymlF64(Real(initial) ?? 0),
        "String" => initial as string ?? "",
        "Vec3f" => initial is Dictionary<string, object?> vector
            ? new List<object?> { Single(vector, "X"), Single(vector, "Y"), Single(vector, "Z") }
            : new List<object?> { 0f, 0f, 0f },
        _ => null,
    };

    static float Single(Dictionary<string, object?> vector, string axis) => (float)(Real(vector.GetValueOrDefault(axis)) ?? 0);

    const string TableFolder = "Component/Blackboard/BlackboardParamTable/";

    static bool Exists(SarcArchive files, DumpFolder dump, string member) => files.Names.Contains(member)
        || dump.Exists(member) || dump.Exists(member + ".zs") || ActorFacter.SharedFile(dump, member) is not null;

    static byte[]? File(SarcArchive files, DumpFolder dump, string member) =>
        files.TryRead(member, out var inPack) ? inPack
        : dump.Exists(member) ? dump.Read(member)
        : dump.Exists(member + ".zs") ? dump.Read(member + ".zs")
        : ActorFacter.SharedFile(dump, member);

    /// <summary>A file and its <c>$parent</c> chain, the child first.</summary>
    static IEnumerable<Dictionary<string, object?>> Chain(SarcArchive files, DumpFolder dump, string reference)
    {
        string member = ActorBehaviour.Member(reference);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (int depth = 0; depth < 16 && seen.Add(member); depth++)
        {
            byte[]? bytes = File(files, dump, member);
            if (bytes is null) yield break;
            object? root;
            try { root = Byml.Load(bytes); }
            catch (ImportException) { yield break; }
            if (root is not Dictionary<string, object?> level) yield break;
            yield return level;
            if (level.GetValueOrDefault("$parent") is not string parent || parent.Length == 0) yield break;
            member = ActorBehaviour.Member(parent);
        }
    }

    static decimal? Whole(object? value) => value switch
    {
        int number => number,
        long number => number,
        uint number => number,
        ulong number => number,
        BymlU32 number => number.Value,
        BymlS64 number => number.Value,
        BymlU64 number => number.Value,
        _ => null,
    };

    static double? Real(object? value) => value switch
    {
        float number => number,
        double number => number,
        BymlF64 number => number.Value,
        int number => number,
        _ => null,
    };
}
