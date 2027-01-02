using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;
using static OcarinaForge.Project.LongshotPackage;

namespace OcarinaForge.Generated;

/// <summary>
/// What a map says beyond where its actors are: which are gone, their settings, what they are linked to, and rails.
/// Maps are read one at a time and freed, so nodes are remembered by a key.
/// </summary>
internal sealed partial class MapEdits(DumpFolder dump, bool removeActors, bool gameFiles, string modId,
    ProjectSchedules schedules, List<string> warnings)
{
    /// <summary>The most points of a rail that is not one <c>add</c>: a long patch, or a copy of the game's file (<see cref="LongRails"/>).</summary>
    const int MostInFile = ushort.MaxValue;

    /// <summary>The actor's own settings, a dictionary in place of the game's <c>Dynamic</c>.</summary>
    internal const string ParametersMeta = "ocarina_params";
    /// <summary>The same for one age of an actor both ages share. It wins over <see cref="ParametersMeta"/>.</summary>
    internal static string AgeParametersMeta(string age) => $"ocarina_{age}_params";
    /// <summary>The actors this one is linked to: a node path, or a list of them.</summary>
    internal const string LinkMeta = "ocarina_link";
    /// <summary>The rails this actor follows: a node path to a <see cref="Path3D"/>, or a list of them.</summary>
    internal const string RailMeta = "ocarina_rail";
    /// <summary>On a rail node: the game's rail it shows, and the file that has it.</summary>
    internal const string RailHashMeta = "ocarina_rail_hash", RailBankMeta = "ocarina_rail_bank";
    /// <summary>On a new rail node: its kind, <c>Guide</c> when left out.</summary>
    internal const string RailKindMeta = "ocarina_rail_kind";
    /// <summary>New rails are the paths under this node of a map.</summary>
    internal const string RailsNode = "Rails";

    sealed record Placed(string Bank, ulong Hash, ActorPlacement? Original);

    /// <param name="Actor">The actor of the node that refers, as its model is named.</param>
    sealed record Reference(string From, string To, bool Rail, string Path, string Actor);

    sealed record Rail(string Key, string Path, string Bank, ulong Hash, string Kind, bool Closed,
        List<(float[] Position, float[]? In, float[]? Out)> Points, bool Imported, bool Wanted, bool Named);

    public Dictionary<string, BankChanges> Banks { get; } = new(StringComparer.Ordinal);

    /// <summary>The flag of each condition the mod gives a placement, with the node that gives it.</summary>
    public List<(string Node, string Flag)> Conditions { get; } = [];

    readonly Dictionary<string, Placed> _placed = new(StringComparer.Ordinal);
    readonly List<Reference> _references = [];
    readonly List<Rail> _rails = [];
    readonly HashSet<(string Bank, ulong Hash)> _present = [];
    readonly Dictionary<(string Bank, ulong Hash), ActorPlacement> _absent = [];

    readonly HashSet<string> _comesBack = new(StringComparer.Ordinal);

    /// <summary>The placements of the nodes that are to be there again after a load.</summary>
    public IReadOnlySet<ulong> ComesBack => _comesBack.Where(_placed.ContainsKey).Select(key => _placed[key].Hash).ToHashSet();

    /// <summary>The days of the maps' characters, or null when nothing is to be done with them.</summary>
    public DayMaps? Days { get; set; }

    public static string Key(Node map, Node node) => $"{map.SceneFilePath}|{map.GetPathTo(node)}";

    internal BankChanges Bank(string path)
    {
        if (!Banks.TryGetValue(path, out var bank)) Banks.Add(path, bank = new BankChanges());
        return bank;
    }

    public void Present(string bank, ulong hash) => _present.Add((bank, hash));

    public void Absent(string bank, ActorPlacement actor) => _absent[(bank, actor.Hash)] = actor;

    /// <summary>A removed placement as the game has it.</summary>
    public ActorPlacement Removed(string bank, ulong hash) => _absent[(bank, hash)];

    /// <summary>Where a node's placement is, once known. Links and rails name nodes.</summary>
    public void Place(string key, string bank, ulong hash, ActorPlacement? original) =>
        _placed[key] = new Placed(bank, hash, original);

    /// <summary>The settings an instance holds, or null when it holds none of its own.</summary>
    public static IReadOnlyDictionary<string, object?>? Parameters(Node node, string age, string path,
        List<string> warnings)
    {
        string meta = node.HasMeta(AgeParametersMeta(age)) ? AgeParametersMeta(age) : ParametersMeta;
        if (!node.HasMeta(meta)) return null;
        try
        {
            if (Value(node.GetMeta(meta)) is IReadOnlyDictionary<string, object?> found) return found;
            warnings.Add($"{path}: {meta} is not a dictionary, so the parameters are not exported.");
        }
        catch (InvalidOperationException ex)
        {
            warnings.Add($"{path}: {ex.Message} The parameters are not exported.");
        }
        return null;
    }

    public void ChangeParameters(Node node, ActorPlacement actor, string bank, string age, string path)
    {
        if (Parameters(node, age, path, warnings) is not { } edited) return;
        var changes = PlacementParameters.Compare(actor, edited, path, warnings);
        if (changes.Count > 0) Bank(bank).Values.AddRange(changes);
    }

    /// <summary>
    /// What a node says its condition is. <c>Said</c> is false when it says nothing, and a null condition with it true
    /// means no condition at all.
    /// </summary>
    public static (bool Said, PlacementCondition? Condition) Condition(Node node, string path, List<string> warnings)
    {
        if (!node.HasMeta(PrefabPlacer.PresenceMeta)) return (false, null);
        try
        {
            if (PlacementCondition.TryRead(Value(node.GetMeta(PrefabPlacer.PresenceMeta)), out var condition))
                return (true, condition);
        }
        catch (InvalidOperationException)
        {
            // The warning below says what the value is to be.
        }
        warnings.Add($"{path}: {PrefabPlacer.PresenceMeta} is not a dictionary naming a flag in FlagName, nor an "
            + "empty one, so the condition is not exported.");
        return (false, null);
    }

    /// <summary>Gives one of the game's placements the condition its node has, if it has one.</summary>
    public void ChangeCondition(Node node, ActorPlacement actor, string bank, string path)
    {
        var (said, condition) = Condition(node, path, warnings);
        if (!said) return;
        var changes = PlacementCondition.Changes(actor, condition);
        if (changes.Count == 0) return;
        Bank(bank).Values.AddRange(changes);
        if (condition is not null) Conditions.Add((path, condition.Flag));
    }

    /// <summary>Reads what an actor node is linked to and follows.</summary>
    public void Links(Node map, Node node, string path, string age)
    {
        if (node.GetMeta(KeptPlacements.ComesBackMeta, false).AsBool()) _comesBack.Add(Key(map, node));
        Read(LinkMeta, rail: false);
        Read(RailMeta, rail: true);
        Switches(Key(map, node), node, path);
        Doors(Key(map, node), node, path, age);
        Days?.Read(map, node, path);

        void Read(string meta, bool rail)
        {
            if (!node.HasMeta(meta)) return;
            var value = node.GetMeta(meta);
            IEnumerable<Variant> items = value.VariantType == Variant.Type.Array
                ? value.AsGodotArray() : [value];
            foreach (var item in items)
            {
                string named = item.VariantType is Variant.Type.NodePath or Variant.Type.String
                    ? item.AsString() : "";
                var target = named.Length == 0 ? null : node.GetNodeOrNull(new NodePath(named));
                if (target is null || (rail && target is not Path3D))
                    warnings.Add($"{path}: {(rail ? "the rail it follows is no rail (a Path3D)" : "what it links to is no actor")} of "
                        + "this map, so that is not exported. Choose another in the Inspector, under Connections.");
                else
                    _references.Add(new Reference(Key(map, node), Key(map, target), rail, path,
                        node.SceneFilePath.GetFile().GetBaseName()));
            }
        }
    }

    /// <summary>Remembers a path that may be one of the game's rails or a new one.</summary>
    public void Path(Node map, Path3D node, Transform3D transform, string path,
        (string Path, string Kind)[] sources)
    {
        bool imported = node.HasMeta(RailHashMeta);
        bool under = path.Split('/').SkipLast(1).Contains(RailsNode);
        if (node.Curve is not { } curve) return;
        ulong hash = 0;
        string bank = node.GetMeta(RailBankMeta, "").AsString();
        if (imported)
        {
            if (!ulong.TryParse(node.GetMeta(RailHashMeta).AsString(), NumberStyles.AllowHexSpecifier,
                    CultureInfo.InvariantCulture, out hash) || !sources.Any(source => source.Path == bank))
            {
                warnings.Add($"{path}: this rail is not one of this map's, so it is not exported. Remove its "
                    + $"{RailHashMeta} metadata to export it as a new rail.");
                return;
            }
        }
        else
        {
            // Only the static file of a map lists rails.
            bank = sources.OrderBy(source => source.Kind == "static" ? 0 : 1).First().Path;
        }
        var points = new List<(float[], float[]?, float[]?)>();
        for (int i = 0; i < curve.PointCount; i++)
        {
            var at = curve.GetPointPosition(i);
            Vector3 toward = curve.GetPointIn(i), away = curve.GetPointOut(i);
            points.Add((Floats(transform * at),
                toward.IsZeroApprox() ? null : Floats(transform * (at + toward)),
                away.IsZeroApprox() ? null : Floats(transform * (at + away))));
        }
        string kind = node.GetMeta(RailKindMeta, "Guide").AsString();
        _rails.Add(new Rail(Key(map, node), path, bank, hash, kind, curve.Closed, points, imported, under,
            node.Name.ToString().EndsWith($"_{hash:x}", StringComparison.Ordinal)));

        static float[] Floats(Vector3 value) => [value.X, value.Y, value.Z];
    }

    /// <summary>Works out the removals, rails, and links, once every map is read.</summary>
    public void Finish()
    {
        Removals();
        Days?.Settle(key => _placed.TryGetValue(key, out var at) ? (at.Bank, at.Hash, at.Original) : null, Conditions);
        var rails = Rails();
        foreach (var reference in _references)
        {
            if (!_placed.TryGetValue(reference.From, out var from))
            {
                warnings.Add($"{reference.Path}: its link is not exported, because the actor itself is not.");
                continue;
            }
            (string Bank, ulong Hash) to;
            if (reference.Rail)
            {
                if (!rails.TryGetValue(reference.To, out to))
                {
                    warnings.Add($"{reference.Path}: the rail it follows is not exported.");
                    continue;
                }
            }
            else if (_placed.TryGetValue(reference.To, out var target)) to = (target.Bank, target.Hash);
            else
            {
                warnings.Add($"{reference.Path}: the actor it links to is not exported, so the link is not.");
                continue;
            }
            if (to.Bank != from.Bank)
            {
                warnings.Add($"{reference.Path}: a placement can only {(reference.Rail ? "follow a rail" : "link to an actor")} "
                    + $"of its own file. It is in {from.Bank} and the other is in {to.Bank}.");
                continue;
            }
            if (to.Hash == from.Hash && !reference.Rail) continue;
            string list = reference.Rail ? "Rails" : "Links";
            // The game already has it.
            if ((from.Original?.SourceRecord?.GetValueOrDefault(list) as List<object?>)?
                .OfType<Dictionary<string, object?>>()
                .Any(item => item.GetValueOrDefault("Dst") is BymlU64 dst && dst.Value == to.Hash) == true) continue;
            string follower = from.Original?.Gyaml ?? reference.Actor;
            if (reference.Rail && schedules.Read(follower).Walking == RailWalking.Never)
                warnings.Add($"{reference.Path}: it is set to follow a rail, but its schedule never walks one, so it "
                    + $"stays where it is. {schedules.HowToWalk(follower)}");
            var bank = Bank(from.Bank);
            var link = new PlacementLink(from.Hash, to.Hash, reference.Rail);
            if (!bank.Links.Contains(link)) bank.Links.Add(link);
        }
        Widen();
    }

    /// <summary>
    /// A walker moves no farther than its <c>MoveRadius</c> says. Naming a rail again makes Longshot widen it, so each
    /// follower of a rail that grew past it is set to follow that rail once more.
    /// </summary>
    void Widen()
    {
        foreach (var (path, bank) in Banks.ToArray())
        {
            var replaced = bank.Rails.Where(rail => rail.Replaces).ToArray();
            if (replaced.Length == 0) continue;
            var file = dump.ReadByml(path);
            foreach (var rail in replaced)
                foreach (ulong follower in MapRails.Outgrown(file, rail.Hash, rail.Rail))
                {
                    var link = new PlacementLink(follower, rail.Hash, true);
                    // One set to follow another rail in place of this one is not sent back to it.
                    bool moved = bank.Links.Any(other => other.Rail && other.Hash == follower);
                    if (!moved) bank.Links.Add(link);
                }
        }
    }

    void Removals()
    {
        var gone = _absent.Where(pair => !_present.Contains(pair.Key)).ToArray();
        foreach (var file in gone.GroupBy(pair => pair.Key.Bank).OrderBy(group => group.Key, StringComparer.Ordinal))
        {
            if (!removeActors)
            {
                warnings.Add($"{file.Key}: {file.Count()} original placements are absent. They stay in the game: "
                    + "turn on \"Remove deleted actors\" to take them out.");
                continue;
            }
            var hashes = file.Select(pair => pair.Key.Hash).ToHashSet();
            // Collision baked into the map stays when its actor is removed, and goes when the actor is hidden.
            var solid = BakedCollision.Placements(dump, file.Key);
            string? flags = GameDataDefaults.Newest(dump);
            foreach (var (key, actor) in file.OrderBy(pair => pair.Key.Hash))
            {
                if (flags is not null && solid.Contains(key.Hash))
                    Bank(file.Key).Hidden.Add(new HiddenPlacement(key.Hash, actor.Index,
                        actor.SourceRecord?.ContainsKey("Presence") == true, flags));
                else Bank(file.Key).Removals.Add(key.Hash);
            }
            if (flags is null && file.Any(pair => solid.Contains(pair.Key.Hash)))
                warnings.Add($"{file.Key}: the dump has no list of game flags, so actors with baked collision are "
                    + "removed and their collision stays.");
            var names = file.GroupBy(pair => pair.Value.Gyaml).OrderByDescending(group => group.Count())
                .ThenBy(group => group.Key, StringComparer.Ordinal)
                .Select(group => group.Count() == 1 ? group.Key : $"{group.Key} x{group.Count()}").ToArray();
            warnings.Add($"{file.Key}: the mod removes {hashes.Count} actor{(hashes.Count == 1 ? "" : "s")} from the "
                + $"game: {string.Join(", ", names.Take(12))}{(names.Length > 12 ? ", and more" : "")}.");
            foreach (var (hash, placements, groups) in PlacementReferences.Find(dump.ReadByml(file.Key), hashes))
                warnings.Add($"{file.Key}: removed actor 0x{hash:x16} ({_absent[(file.Key, hash)].Gyaml}) is named by "
                    + $"{placements} other placements and {groups} AI groups. What they do without it is not checked.");
        }
    }

    Dictionary<string, (string Bank, ulong Hash)> Rails()
    {
        var found = new Dictionary<string, (string, ulong)>(StringComparer.Ordinal);
        var referenced = _references.Where(item => item.Rail).Select(item => item.To).ToHashSet(StringComparer.Ordinal);
        var originals = new Dictionary<string, Dictionary<ulong, IReadOnlyDictionary<string, object?>>>(
            StringComparer.Ordinal);
        var used = new HashSet<ulong>();
        var written = new HashSet<(string, ulong)>();
        // A duplicated rail carries the hash of the one it was copied from. The one named after it keeps it.
        foreach (var rail in _rails.OrderBy(rail => rail.Named ? 0 : 1))
        {
            if (!originals.TryGetValue(rail.Bank, out var game))
            {
                game = [];
                foreach (var (id, value) in MapRails.Read(dump.ReadByml(rail.Bank))) game.TryAdd(id, value);
                originals.Add(rail.Bank, game);
            }
            IReadOnlyDictionary<string, object?>? original = null;
            if (rail.Imported && !game.TryGetValue(rail.Hash, out original))
            {
                warnings.Add($"{rail.Path}: {rail.Bank} has no such rail, so it is not exported.");
                continue;
            }
            bool replaces = original is not null && written.Add((rail.Bank, rail.Hash));
            if (!replaces && original is not null) original = null;
            if (original is null && !(rail.Wanted && Days?.Walked(rail.Key) != true) && !rail.Imported && !referenced.Contains(rail.Key)) continue;
            int most = gameFiles ? MostInFile : MapRails.MaxPoints;
            if (rail.Points.Count < 2 || rail.Points.Count > most)
            {
                warnings.Add($"{rail.Path}: a rail has 2 to {most} points, so it is not exported."
                    + (rail.Points.Count > most ? " Turn on \"Use game files where patches cannot\" for a longer one."
                        : ""));
                continue;
            }
            ulong hash = replaces ? rail.Hash : Hash($"{rail.Bank}\n{rail.Path}", used);
            found[rail.Key] = (rail.Bank, hash);
            var points = rail.Points.Select((point, index) => new RailPoint(
                Hash($"{rail.Bank}\n{rail.Path}\n{index}", used), point.Position, point.In, point.Out)).ToList();
            if (replaces)
            {
                var unplaced = points.Select(point => point with { Hash = 0 }).ToList();
                if (MapRails.Unchanged(original!, rail.Closed, unplaced)) continue;
                points = MapRails.Merge(original!, points);
            }
            Bank(rail.Bank).Rails.Add(new RailEdit(hash,
                MapRails.Build(rail.Kind, rail.Closed, points, original, most), replaces));
        }
        return found;
    }

    /// <summary>A hash for something new, the same at every export, in the range Forge uses.</summary>
    ulong Hash(string of, HashSet<ulong> used)
    {
        for (int retry = 0; ; retry++)
        {
            byte[] digest = SHA256.HashData(Encoding.UTF8.GetBytes($"{modId}\n{of}\n{retry}"));
            ulong hash = (BinaryPrimitives.ReadUInt64LittleEndian(digest) & ((1UL << 62) - 1)) | (1UL << 62);
            if (used.Add(hash)) return hash;
        }
    }

    /// <summary>A Godot value as the game's data holds one.</summary>
    internal static object? Value(Variant value) => value.VariantType switch
    {
        Variant.Type.Nil => null,
        Variant.Type.Bool => value.AsBool(),
        Variant.Type.Int => value.AsInt64(),
        Variant.Type.Float => value.AsDouble(),
        Variant.Type.String or Variant.Type.StringName => value.AsString(),
        Variant.Type.Dictionary => value.AsGodotDictionary()
            .ToDictionary(pair => pair.Key.AsString(), pair => Value(pair.Value), StringComparer.Ordinal),
        Variant.Type.Array => value.AsGodotArray().Select(Value).ToList(),
        Variant.Type.PackedInt32Array => value.AsInt32Array().Select(item => (object?)(long)item).ToList(),
        Variant.Type.PackedInt64Array => value.AsInt64Array().Select(item => (object?)item).ToList(),
        Variant.Type.PackedFloat32Array => value.AsFloat32Array().Select(item => (object?)(double)item).ToList(),
        Variant.Type.PackedFloat64Array => value.AsFloat64Array().Select(item => (object?)item).ToList(),
        Variant.Type.PackedStringArray => value.AsStringArray().Select(item => (object?)item).ToList(),
        Variant.Type.Vector3 => new List<object?>
            { (double)value.AsVector3().X, (double)value.AsVector3().Y, (double)value.AsVector3().Z },
        _ => throw new InvalidOperationException($"A mod cannot hold a {value.VariantType} value."),
    };

    /// <summary>A value of the game's data as Godot shows it in the inspector.</summary>
    internal static Variant ToVariant(object? value)
    {
        switch (value)
        {
            case null: return default;
            case bool flag: return flag;
            case string text: return text;
            case int number: return number;
            case uint number: return (long)number;
            case long number: return number;
            case float number: return (double)number;
            case double number: return number;
            case BymlU32 number: return (long)number.Value;
            case BymlS64 number: return number.Value;
            case BymlU64 number: return unchecked((long)number.Value);
            case BymlF64 number: return number.Value;
            case IReadOnlyDictionary<string, object?> map:
                var dictionary = new Godot.Collections.Dictionary();
                foreach (var (key, item) in map) dictionary[key] = ToVariant(item);
                return dictionary;
            case IEnumerable<object?> list:
                var array = new Godot.Collections.Array();
                foreach (var item in list) array.Add(ToVariant(item));
                return array;
            default: throw new InvalidOperationException($"Godot cannot show a {value.GetType().Name} value.");
        }
    }
}
