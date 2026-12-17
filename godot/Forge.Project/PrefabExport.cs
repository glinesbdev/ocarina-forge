using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using OcarinaForge.Import;
using static OcarinaForge.Project.LongshotPackage;

namespace OcarinaForge.Project;

/// <summary>A prefab's part standing in a map, once it has its new hash and its place in a file of that map.</summary>
/// <param name="Map">The map scene it stands in.</param>
/// <param name="Scope">The prefab node it is under, or empty for one moved out of every prefab.</param>
/// <param name="Path">Its node, which orders parts that are otherwise alike.</param>
/// <param name="Bank">The file the placement it was made from is in.</param>
/// <param name="Source">That placement.</param>
/// <param name="Target">The file it is added to.</param>
/// <param name="Position">Where it stands.</param>
/// <param name="Pose">
/// Where and how it stands in the map, a row-major 4 by 4 matrix as <see cref="ActorPlacement.Matrix"/> gives, or none
/// when its rails are not to be copied.
/// </param>
public sealed record StampedPart(string Map, string Scope, string Path, string Bank, ActorPlacement Source,
    string Target, ulong Hash, float[] Position, double[]? Pose = null);

/// <summary>A logic group a prefab node asks for.</summary>
public sealed record StampedGroup(string Map, string Scope, string Bank, ulong Hash);

/// <param name="Extra">What each new placement holds besides its actor, pose, and settings, by its hash.</param>
/// <param name="Links">How many links were pointed at new placements.</param>
public sealed record PrefabLinks(IReadOnlyDictionary<ulong, IReadOnlyDictionary<string, object?>> Extra, int Links);

/// <param name="References">Each part's <c>Rails</c>, pointed at the copies of what it follows, by its hash.</param>
/// <param name="Rails">The copied rails, by the file they are added to.</param>
public sealed record PrefabRails(IReadOnlyDictionary<ulong, List<object?>> References,
    IReadOnlyList<(string Bank, LongshotPackage.RailEdit Rail)> Rails);

/// <param name="Groups">The placement groups to add, by file.</param>
/// <param name="Members">What each member's <c>Phive/Placement</c> names besides its own ID, by its hash.</param>
public sealed record PlacedGroups(IReadOnlyList<(string Bank, LongshotPackage.PlacementGroupAddition Group)> Groups,
    IReadOnlyDictionary<ulong, IReadOnlyDictionary<string, object?>> Members);

/// <summary>Ties the placed parts of a prefab to each other as the game ties what they were made from.</summary>
public static class PrefabExport
{
    /// <summary>
    /// Values of a placement outside <c>Dynamic</c> that go with a copy as they are. Its <c>Name</c> is what a logic
    /// module or an event may look for it by, such as an anchor's.
    /// </summary>
    static readonly string[] Kept = ["Name", "IsPhysicsStable", "IsForceActive", "ExtraCreateRadius"];

    /// <summary>The lists of a placement file that name placements to be made and removed together.</summary>
    static readonly string[] Together = ["SimultaneousGroups", "FarDeleteGroups"];

    /// <summary>
    /// Each part's links, in the game's order, pointed at the parts that stand for what they led to. A link to
    /// something that was not placed is dropped, and named in <paramref name="warnings"/>.
    /// </summary>
    public static PrefabLinks Links(IReadOnlyList<StampedPart> parts, ICollection<string> warnings)
    {
        var found = new Stand(parts);
        var result = new Dictionary<ulong, IReadOnlyDictionary<string, object?>>();
        var dropped = new SortedDictionary<string, int>(StringComparer.Ordinal);
        int written = 0;
        foreach (var part in parts)
        {
            var record = part.Source.SourceRecord;
            var extra = new Dictionary<string, object?>(StringComparer.Ordinal);
            foreach (string key in Kept)
                if (record?.GetValueOrDefault(key) is { } value) extra[key] = value;
            var links = new List<object?>();
            double reach = 0;
            foreach (var link in Entries(record?.GetValueOrDefault("Links")))
            {
                ulong to = PlacementMap.Hash(link.GetValueOrDefault("Dst"));
                var target = found.For(part, part.Bank, to);
                if (target is null || target.Target != part.Target)
                {
                    string what = $"{part.Source.Gyaml} to {found.Name(part.Bank, to)}";
                    dropped[what] = dropped.GetValueOrDefault(what) + 1;
                    continue;
                }
                var copy = new Dictionary<string, object?>(link, StringComparer.Ordinal)
                {
                    ["Dst"] = new BymlU64(target.Hash),
                };
                if (copy.ContainsKey("Src")) copy["Src"] = new BymlU64(part.Hash);
                links.Add(copy);
                reach = Math.Max(reach, Distance(part.Position, target.Position));
            }
            if (links.Count > 0) extra["Links"] = links;
            written += links.Count;
            // A walker moves no farther than this, and a part may have been moved apart from what it walks to.
            if (record?.GetValueOrDefault("MoveRadius") is float radius)
                extra["MoveRadius"] = (float)Math.Max(radius, reach);
            if (extra.Count > 0) result[part.Hash] = extra;
        }
        if (dropped.Count > 0)
            warnings.Add("Prefab links left out, because what they lead to was not placed with them: "
                + $"{string.Join(", ", dropped.Select(pair => pair.Value == 1 ? pair.Key : $"{pair.Key} x{pair.Value}"))}.");
        return new PrefabLinks(result, written);
    }

    /// <summary>
    /// Copies the rails the parts follow in their own map, moved and turned as each part was from where the game
    /// places it, under new hashes, into the file the part is added to, and points the part at its copy. The parts of
    /// one prefab node that follow the same rail share one copy, made where the first of them by path stands; two
    /// nodes of the same prefab each get their own. The painting riders of the Phantom Ganon room ride out along two
    /// such rails (2026-12-17). A rail that cannot be copied is named in <paramref name="warnings"/>, and the part is
    /// placed without it.
    /// </summary>
    /// <param name="read">Reads a placement file of the dump.</param>
    public static PrefabRails Rails(Func<string, object?> read, string modId, IReadOnlyList<StampedPart> parts,
        ICollection<string> warnings)
    {
        var files = new Dictionary<string, Dictionary<ulong, IReadOnlyDictionary<string, object?>>>(
            StringComparer.Ordinal);
        var copies = new Dictionary<(string Map, string Scope, string Bank, ulong Rail, string Target), ulong>();
        var references = new Dictionary<ulong, List<object?>>();
        var rails = new List<(string Bank, LongshotPackage.RailEdit Rail)>();
        var used = new HashSet<ulong>();
        var left = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (var part in parts.OrderBy(part => part.Path, StringComparer.Ordinal))
        {
            var followed = Entries(part.Source.SourceRecord?.GetValueOrDefault("Rails")).ToList();
            if (followed.Count == 0) continue;
            string? why = part.Pose is null ? "its rail is set in the editor"
                : !part.Target.Contains("_Static.bcett", StringComparison.Ordinal) ? "only a map's static file holds rails"
                : null;
            if (why is not null)
            {
                Leave(left, $"{part.Source.Gyaml} ({why})");
                continue;
            }
            if (!files.TryGetValue(part.Bank, out var game))
            {
                game = [];
                foreach (var (id, rail) in MapRails.Read(read(part.Bank))) game.TryAdd(id, rail);
                files.Add(part.Bank, game);
            }
            var move = Multiply(part.Pose!, Invert(part.Source.Matrix()));
            var list = new List<object?>();
            foreach (var reference in followed)
            {
                ulong to = PlacementMap.Hash(reference.GetValueOrDefault("Dst"));
                var key = (part.Map, part.Scope, part.Bank, to, part.Target);
                if (!copies.TryGetValue(key, out ulong hash))
                {
                    if (!game.TryGetValue(to, out var rail))
                    {
                        Leave(left, $"{part.Source.Gyaml} ({part.Bank} has no rail 0x{to:x16})");
                        continue;
                    }
                    string of = $"{modId}\n{part.Map}\n{part.Scope}\n{part.Bank}\n{part.Target}\nrail {to:x16}";
                    hash = Hash(of, used);
                    var points = MapRails.Points(rail).Select((point, index) => point with
                    {
                        Hash = Hash($"{of}\npoint {index}", used),
                        Position = Apply(move, point.Position),
                        In = point.In is null ? null : Apply(move, point.In),
                        Out = point.Out is null ? null : Apply(move, point.Out),
                    }).ToList();
                    if (points.Count < 2 || points.Count > MapRails.MaxPoints)
                    {
                        Leave(left, $"{part.Source.Gyaml} (its rail has {points.Count} points; a patch takes 2 to "
                            + $"{MapRails.MaxPoints})");
                        continue;
                    }
                    rails.Add((part.Target, new LongshotPackage.RailEdit(hash,
                        MapRails.Build("", rail.GetValueOrDefault("IsClosed") is true, points, rail), false)));
                    copies.Add(key, hash);
                }
                list.Add(new Dictionary<string, object?>(reference, StringComparer.Ordinal)
                {
                    ["Dst"] = new BymlU64(hash),
                });
            }
            if (list.Count > 0) references[part.Hash] = list;
        }
        if (left.Count > 0)
            warnings.Add("Prefab parts placed without the rail they follow in their own map: "
                + $"{string.Join(", ", left.Select(pair => pair.Value == 1 ? pair.Key : $"{pair.Key} x{pair.Value}"))}.");
        return new PrefabRails(references, rails);

        static void Leave(SortedDictionary<string, int> left, string what) =>
            left[what] = left.GetValueOrDefault(what) + 1;
    }

    /// <summary>A point moved by a row-major 4 by 4 matrix.</summary>
    static float[] Apply(double[] m, float[] p) =>
    [
        (float)(m[0] * p[0] + m[1] * p[1] + m[2] * p[2] + m[3]),
        (float)(m[4] * p[0] + m[5] * p[1] + m[6] * p[2] + m[7]),
        (float)(m[8] * p[0] + m[9] * p[1] + m[10] * p[2] + m[11]),
    ];

    static double[] Multiply(double[] a, double[] b)
    {
        var m = new double[16];
        for (int row = 0; row < 4; row++)
            for (int column = 0; column < 4; column++)
                for (int k = 0; k < 4; k++)
                    m[row * 4 + column] += a[row * 4 + k] * b[k * 4 + column];
        return m;
    }

    /// <summary>The inverse of a placement's matrix: a turn and scale, then a move.</summary>
    static double[] Invert(double[] m)
    {
        double a = m[0], b = m[1], c = m[2], d = m[4], e = m[5], f = m[6], g = m[8], h = m[9], i = m[10];
        double det = a * (e * i - f * h) - b * (d * i - f * g) + c * (d * h - e * g);
        if (Math.Abs(det) < 1e-12) throw new InvalidOperationException("A placement with no size cannot be undone.");
        double[] r =
        [
            (e * i - f * h) / det, (c * h - b * i) / det, (b * f - c * e) / det, 0,
            (f * g - d * i) / det, (a * i - c * g) / det, (c * d - a * f) / det, 0,
            (d * h - e * g) / det, (b * g - a * h) / det, (a * e - b * d) / det, 0,
            0, 0, 0, 1,
        ];
        for (int row = 0; row < 3; row++)
            r[row * 4 + 3] = -(r[row * 4] * m[3] + r[row * 4 + 1] * m[7] + r[row * 4 + 2] * m[11]);
        return r;
    }

    /// <summary>
    /// The logic groups to add, each naming the parts that stand for its members, with the logic modules it holds
    /// under new numbers of their own. A group with a member that was not placed is left out, and named in
    /// <paramref name="warnings"/>, unless none of its prefab node's parts or the group's members was placed.
    /// </summary>
    public static List<(string Bank, GroupAddition Group)> Groups(DumpFolder dump, string modId,
        IEnumerable<StampedGroup> wanted, IReadOnlyList<StampedPart> parts, ICollection<string> warnings)
    {
        var found = new Stand(parts);
        var files = new Dictionary<string, Dictionary<string, object?>?>(StringComparer.Ordinal);
        var result = new List<(string Bank, GroupAddition Group)>();
        var used = new HashSet<ulong>();
        foreach (var request in wanted)
        {
            if (!files.TryGetValue(request.Bank, out var root))
            {
                root = PrefabRecipes.IsPlacementFile(dump, request.Bank) && dump.Exists(request.Bank)
                    ? dump.ReadByml(request.Bank) as Dictionary<string, object?> : null;
                files.Add(request.Bank, root);
            }
            var group = Entries(root?.GetValueOrDefault("AiGroups"))
                .FirstOrDefault(item => PlacementMap.Hash(item.GetValueOrDefault("Hash")) == request.Hash);
            if (group is null)
            {
                warnings.Add($"{request.Scope}: {request.Bank} has no logic group 0x{request.Hash:x16}.");
                continue;
            }
            string module = BuildingGroup.ModuleOf(group.GetValueOrDefault("Logic") as string ?? "");
            // The members are looked for where the prefab node is, as a part of it would look.
            var own = parts.Where(part => part.Map == request.Map && part.Scope == request.Scope).ToList();
            var references = new List<object?>();
            var targets = new HashSet<string>(StringComparer.Ordinal);
            var missing = new List<string>();
            StampedPart? first = null;
            foreach (var reference in Entries(group.GetValueOrDefault("References")))
            {
                // A module of the group's own goes as it is, but for its number: no two may have the same.
                if (PlacementMap.IsModule(reference))
                {
                    ulong number = PlacementMap.Hash(reference.GetValueOrDefault("Reference"));
                    references.Add(new Dictionary<string, object?>(reference, StringComparer.Ordinal)
                    {
                        ["Reference"] = new BymlU64(Hash($"{modId}\n{request.Map}\n{request.Scope}\n{request.Bank}\n"
                            + $"{request.Hash:x16}\nmodule {number:x16}", used)),
                    });
                    continue;
                }
                ulong member = PlacementMap.Hash(reference.GetValueOrDefault("Reference"));
                var stands = found.For(first ?? own.FirstOrDefault()
                    ?? new StampedPart(request.Map, request.Scope, "", request.Bank, new ActorPlacement(), "", 0,
                        [0, 0, 0]), request.Bank, member);
                if (stands is null)
                {
                    missing.Add(Named(root, member));
                    continue;
                }
                first ??= stands;
                targets.Add(stands.Target);
                references.Add(new Dictionary<string, object?>(reference, StringComparer.Ordinal)
                {
                    ["Reference"] = new BymlU64(stands.Hash),
                });
            }
            // A node whose parts are all gone asks for nothing. One with parts left is told about its group, though none
            // of the members is among them. A group of modules alone has no member to say which file it goes in.
            if (first is null && (own.Count == 0 || missing.Count == 0)) continue;
            if (missing.Count > 0 || targets.Count != 1)
            {
                warnings.Add($"{request.Scope}: the logic group {module} is left out, because "
                    + (missing.Count > 0 ? $"not every member is placed ({Counted(missing)})."
                        : "its members are in different files of the map."));
                continue;
            }
            ulong hash = Hash($"{modId}\n{request.Map}\n{request.Scope}\n{request.Bank}\n{request.Hash:x16}", used);
            var added = new Dictionary<string, object?>(group, StringComparer.Ordinal)
            {
                ["Hash"] = new BymlU64(hash),
                ["References"] = references,
            };
            if (!PatchValues.Inferred(added))
            {
                warnings.Add($"{request.Scope}: the logic group {module} is left out, because it holds a value a "
                    + "patch cannot add with the game's type.");
                continue;
            }
            string target = targets.Single();
            // A file without the list has it made for the first group added to it.
            bool creates = dump.ReadByml(target) is Dictionary<string, object?> to && !to.ContainsKey("AiGroups")
                && !result.Any(item => item.Bank == target);
            result.Add((target, new GroupAddition(hash, module, added, creates)));
        }
        return result;
    }

    /// <summary>
    /// Names, for each prefab node, the logic groups of its map left off though every member was placed under it. The
    /// game runs a group's logic only when the map has the group, so what it drives does nothing: a door that one
    /// opens stays shut (the Well's Room 02 door, whose group was off in a Well room prefab, 2026-12-16). A map's main
    /// logic is not named, nor a group another prefab node of the map adds (two Well rooms each placed Room 01's areas,
    /// and the one that added its group had them all).
    /// </summary>
    /// <param name="wanted">The groups the prefab nodes ask for.</param>
    public static void GroupsLeftOff(DumpFolder dump, IEnumerable<StampedGroup> wanted,
        IReadOnlyList<StampedPart> parts, ICollection<string> warnings)
    {
        var asked = wanted.Select(group => (group.Map, group.Bank, group.Hash)).ToHashSet();
        var files = new Dictionary<string, List<LogicGroup>>(StringComparer.Ordinal);
        foreach (var node in parts.Where(part => part.Scope.Length > 0).GroupBy(part => (part.Map, part.Scope))
            .OrderBy(node => node.Key.Map, StringComparer.Ordinal).ThenBy(node => node.Key.Scope, StringComparer.Ordinal))
        {
            var placed = node.GroupBy(part => (part.Bank, part.Source.Hash))
                .ToDictionary(same => same.Key, same => same.First().Source.Gyaml);
            var off = new List<string>();
            foreach (string bank in node.Select(part => part.Bank).Distinct().Order(StringComparer.Ordinal))
            {
                if (!files.TryGetValue(bank, out var groups))
                    files.Add(bank, groups = PrefabRecipes.IsPlacementFile(dump, bank) && dump.Exists(bank)
                        ? PlacementMap.ReadGroups(dump.ReadByml(bank), bank).ToList() : []);
                foreach (var group in groups)
                {
                    if (group.Members.Count == 0 || group.Logic.Contains(".logic.root.", StringComparison.Ordinal)
                        || asked.Contains((node.Key.Map, bank, group.Hash))
                        || !group.Members.All(member => placed.ContainsKey((bank, member)))) continue;
                    var kinds = group.Members.Select(member => placed[(bank, member)]).GroupBy(name => name)
                        .Select(same => same.Count() == 1 ? same.Key : $"{same.Key} x{same.Count()}").ToList();
                    off.Add($"{BuildingGroup.ModuleOf(group.Logic)} ({string.Join(", ", kinds.Take(Shown))}"
                        + (kinds.Count > Shown ? $" and {kinds.Count - Shown} more" : "") + ")");
                }
            }
            // A map has one group of a name for each copy of a gimmick (each gold Skulltula's): named once, counted.
            if (off.Count == 0) continue;
            var named = off.GroupBy(text => text)
                .Select(same => same.Count() == 1 ? same.Key : $"{same.Key} x{same.Count()}");
            warnings.Add($"{node.Key.Scope}: {(off.Count == 1 ? "a logic group is" : $"{off.Count} logic groups are")} "
                + "off though every member is placed, so the game runs none of that logic (a door such a group "
                + $"opens stays shut): {string.Join("; ", named)}. Turn on those the parts need in the prefab's "
                + "settings.");
        }
    }

    /// <summary>How many kinds of members a warning names of one group.</summary>
    const int Shown = 6;

    /// <summary>
    /// The lists of placements made and removed together that go with what was placed: each of the game's whose every
    /// member was placed, and, of one that holds an added group's members, the members that were.
    /// </summary>
    /// <param name="groups">The groups <see cref="Groups"/> adds.</param>
    public static List<(string Bank, ListAddition List)> Lists(DumpFolder dump, IReadOnlyList<StampedPart> parts,
        IReadOnlyList<(string Bank, GroupAddition Group)> groups)
    {
        var found = new Stand(parts);
        var grouped = groups.Select(item => Entries(item.Group.Group.GetValueOrDefault("References"))
                .Where(reference => !PlacementMap.IsModule(reference))
                .Select(reference => PlacementMap.Hash(reference.GetValueOrDefault("Reference"))).ToList())
            .Where(members => members.Count > 1).ToList();
        var files = new Dictionary<string, Dictionary<string, object?>?>(StringComparer.Ordinal);
        var into = new Dictionary<string, Dictionary<string, object?>?>(StringComparer.Ordinal);
        var result = new List<(string Bank, ListAddition List)>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var prefab in parts.GroupBy(part => (part.Map, part.Scope, part.Bank)))
        {
            var root = Read(files, prefab.Key.Bank);
            // Each of the prefab's parts by what it stands for, the first of several.
            var own = prefab.GroupBy(part => part.Source.Hash).ToDictionary(same => same.Key, same => same.First());
            foreach (string key in Together)
            {
                foreach (var list in (root?.GetValueOrDefault(key) as List<object?> ?? []).OfType<List<object?>>())
                {
                    var members = list.Select(PlacementMap.Hash).ToList();
                    var from = members.Select(own.GetValueOrDefault).OfType<StampedPart>().FirstOrDefault();
                    if (from is null) continue;
                    var stands = members.Select(member => found.For(from, prefab.Key.Bank, member))
                        .OfType<StampedPart>().ToList();
                    var hashes = stands.Select(part => part.Hash).ToHashSet();
                    if (stands.Any(part => part.Target != from.Target)
                        || (stands.Count < members.Count && !grouped.Any(group => group.All(hashes.Contains))))
                        continue;
                    string target = from.Target;
                    if (!seen.Add($"{target}|{key}|{string.Join(",", hashes.Order())}")) continue;
                    bool creates = Read(into, target) is { } file && !file.ContainsKey(key)
                        && !result.Any(item => item.Bank == target && item.List.Key == key);
                    result.Add((target, new ListAddition(key, stands.Select(part => part.Hash).ToList(), creates)));
                }
            }
        }
        return result;

        Dictionary<string, object?>? Read(Dictionary<string, Dictionary<string, object?>?> held, string bank)
        {
            if (!held.TryGetValue(bank, out var root))
                held.Add(bank, root = PrefabRecipes.IsPlacementFile(dump, bank) && dump.Exists(bank)
                    ? dump.ReadByml(bank) as Dictionary<string, object?> : null);
            return root;
        }
    }

    /// <summary>
    /// The placement groups (<c>PhiveHeader/PlacementGroups</c>) that go with what was placed, and what each of their
    /// members' <c>Phive/Placement</c> then names. A group of the game's goes when every member of it was placed in one
    /// file, moved as far as the rest of its prefab, or by another prefab of the same map moved as far: under a new GUID and a number the file has free, its pose and the
    /// poses it moves between carried as far, with its rows of <c>PlgGdTable</c>, the flags that move it (the Well's
    /// water, lowered by the ocarina). One some of whose members were placed is left out, and named in
    /// <paramref name="warnings"/>, as is one inside another, or one whose prefab was turned.
    /// </summary>
    public static PlacedGroups PlacementGroups(DumpFolder dump, string modId, IReadOnlyList<StampedPart> parts,
        ICollection<string> warnings)
    {
        var found = new Stand(parts);
        var files = new Dictionary<string, Dictionary<string, object?>?>(StringComparer.Ordinal);
        var result = new List<(string Bank, PlacementGroupAddition Group)>();
        var members = new Dictionary<ulong, IReadOnlyDictionary<string, object?>>();
        var used = new HashSet<ulong>();
        // What each file has, and what this export added to it before.
        var ids = new Dictionary<string, HashSet<long>>(StringComparer.Ordinal);
        var counts = new Dictionary<string, (int Groups, int Rows, GroupHeader Header, bool Table)>(StringComparer.Ordinal);
        foreach (var prefab in parts.GroupBy(part => (part.Map, part.Scope, part.Bank)))
        {
            var root = Read(files, prefab.Key.Bank);
            var header = root?.GetValueOrDefault("PhiveHeader") as Dictionary<string, object?>;
            var groups = Entries(header?.GetValueOrDefault("PlacementGroups")).ToList();
            if (groups.Count == 0) continue;
            var own = prefab.GroupBy(part => part.Source.Hash).ToDictionary(same => same.Key, same => same.First());
            // The prefab's parts were all moved by one offset, unless it was turned.
            var offsets = prefab.Select(part => new[]
            {
                part.Position[0] - part.Source.X, part.Position[1] - part.Source.Y, part.Position[2] - part.Source.Z,
            }).ToList();
            var common = offsets.GroupBy(offset => (Math.Round(offset[0], 2), Math.Round(offset[1], 2),
                Math.Round(offset[2], 2))).OrderByDescending(same => same.Count()).First();
            double[] offset = common.First();
            // The members of each group of the file, as their Phive/Placement names it.
            var byGuid = Entries(root?.GetValueOrDefault("Actors"))
                .Select(actor => (Hash: PlacementMap.Hash(actor.GetValueOrDefault("Hash")), Guid: GuidOf(actor)))
                .Where(item => item.Guid != 0).ToLookup(item => item.Guid, item => item.Hash);
            foreach (var group in groups)
            {
                ulong guid = PlacementMap.Hash(group.GetValueOrDefault("GroupGUID"));
                var held = byGuid[guid].ToList();
                var placed = held.Where(own.ContainsKey).ToList();
                if (placed.Count == 0) continue;
                string kind = group.GetValueOrDefault("Type") as string ?? "placement";
                string why = "";
                // A member another prefab of the same map placed counts when that prefab was moved as far, as two
                // rooms of the Well placed as they lie there (the water in one, what moves it in the other).
                var stands = held.Select(member => found.For(own[placed[0]], prefab.Key.Bank, member)
                    ?? found.Elsewhere(own[placed[0]], prefab.Key.Bank, member, part => Moved(part, offset))).ToList();
                // Carried already, from the other prefab.
                if (stands.All(part => part is not null) && members.ContainsKey(stands[0]!.Hash)) continue;
                var apart = held.Where((_, i) => stands[i] is null)
                    .Select(member => found.Elsewhere(own[placed[0]], prefab.Key.Bank, member, _ => true))
                    .OfType<StampedPart>().ToList();
                if (apart.Count > 0)
                    why = $"{Counted(apart.Select(part => part.Source.Gyaml))} of it "
                        + $"{(apart.Count == 1 ? "is" : "are")} placed by {Counted(apart.Select(part => part.Scope.Length > 0 ? part.Scope : "no prefab"))}, "
                        + "not moved as far as this prefab: place the two as they lie in the source map";
                else if (stands.Any(part => part is null))
                    why = $"not every member is placed ({Counted(held.Where((_, i) => stands[i] is null).Select(member => Named(root, member)))})";
                else if (PlacementMap.Hash(group.GetValueOrDefault("ParentGroupGUID")) != 0)
                    why = "it is inside another group";
                else if (stands.Select(part => part!.Target).Distinct().Count() != 1)
                    why = "its members are in different files of the map";
                else if (common.Count() * 2 <= prefab.Count() && prefab.Count() > 1
                    || stands.Any(part => !Moved(part!, offset)))
                    why = "the prefab is turned, or one of its members moved alone, and only a group moved as a whole "
                        + "keeps its place";
                if (why.Length > 0)
                {
                    warnings.Add($"{prefab.Key.Scope}: the {kind} group of {Counted(held.Select(member => Named(root, member)))} "
                        + $"is left out, because {why}.");
                    continue;
                }
                string target = stands[0]!.Target;
                if (!counts.TryGetValue(target, out var count))
                {
                    var into = Read(files, target);
                    var head = into?.GetValueOrDefault("PhiveHeader") as Dictionary<string, object?>;
                    var list = head?.GetValueOrDefault("PlacementGroups") as List<object?>;
                    var table = into?.GetValueOrDefault("PlgGdTable") as List<object?>;
                    count = (list?.Count ?? 0, table?.Count ?? 0,
                        head is null ? GroupHeader.None : list is null ? GroupHeader.NoList : GroupHeader.List,
                        table is not null);
                    ids[target] = Entries(list).Select(item => Number(item.GetValueOrDefault("GroupID")))
                        .OfType<long>().ToHashSet();
                }
                ulong newGuid = Hash($"{modId}\n{prefab.Key.Map}\n{prefab.Key.Scope}\n{prefab.Key.Bank}\nplacement group "
                    + $"{guid:x16}", used);
                // Its own number when the file has it free, else the next one free.
                long id = Number(group.GetValueOrDefault("GroupID")) ?? 0;
                if (!ids[target].Add(id))
                {
                    id = ids[target].Max() + 1;
                    ids[target].Add(id);
                }
                var entry = Shifted(group, offset);
                entry["GroupGUID"] = new BymlU64(newGuid);
                entry["GroupID"] = Like(group.GetValueOrDefault("GroupID"), id);
                var rows = Entries(root?.GetValueOrDefault("PlgGdTable"))
                    .Where(row => PlacementMap.Hash(row.GetValueOrDefault("PlgGuid")) == guid)
                    .Select(row => (IReadOnlyDictionary<string, object?>)new Dictionary<string, object?>(row,
                        StringComparer.Ordinal) { ["PlgGuid"] = new BymlU64(newGuid) }).ToList();
                result.Add((target, new PlacementGroupAddition(newGuid, entry, rows,
                    stands.Select(part => part!.Hash).ToList(), count.Groups, count.Header, count.Rows,
                    !count.Table && rows.Count > 0, PrefabWaters.MapOf(prefab.Key.Bank), guid, offset)));
                counts[target] = (count.Groups + 1, count.Rows + rows.Count, GroupHeader.List,
                    count.Table || rows.Count > 0);
                foreach (var part in stands)
                    members[part!.Hash] = new Dictionary<string, object?>(StringComparer.Ordinal)
                    {
                        ["GroupGUID"] = new BymlU64(newGuid),
                        ["GroupID"] = Like(group.GetValueOrDefault("GroupID"), id),
                    };
            }
        }
        return new PlacedGroups(result, members);

        bool Moved(StampedPart part, double[] by) =>
            Math.Abs(part.Position[0] - part.Source.X - by[0]) < 0.01
            && Math.Abs(part.Position[1] - part.Source.Y - by[1]) < 0.01
            && Math.Abs(part.Position[2] - part.Source.Z - by[2]) < 0.01;

        Dictionary<string, object?>? Read(Dictionary<string, Dictionary<string, object?>?> held, string bank)
        {
            if (!held.TryGetValue(bank, out var root))
                held.Add(bank, root = PrefabRecipes.IsPlacementFile(dump, bank) && dump.Exists(bank)
                    ? dump.ReadByml(bank) as Dictionary<string, object?> : null);
            return root;
        }
    }

    /// <summary>The group a placement's <c>Phive/Placement</c> puts it in, 0 for none.</summary>
    static ulong GuidOf(Dictionary<string, object?> actor) =>
        ((actor.GetValueOrDefault("Phive") as Dictionary<string, object?>)?.GetValueOrDefault("Placement")
            as Dictionary<string, object?>)?.GetValueOrDefault("GroupGUID") is { } guid ? PlacementMap.Hash(guid) : 0;

    /// <summary>A copy of a placement group, its pose and the poses it moves between carried by an offset.</summary>
    static Dictionary<string, object?> Shifted(Dictionary<string, object?> group, double[] offset)
    {
        object? Carry(object? value, string key) => value switch
        {
            Dictionary<string, object?> map => map.ToDictionary(pair => pair.Key,
                pair => Carry(pair.Value, pair.Key), StringComparer.Ordinal),
            List<object?> list when key == "Trans" && list.Count == 3 => list.Select((item, axis) =>
                item is float single ? (object?)(float)(single + offset[axis])
                : item is double wide ? wide + offset[axis] : item).ToList(),
            List<object?> list => list.Select(item => Carry(item, "")).ToList(),
            _ => value,
        };
        return (Dictionary<string, object?>)Carry(group, "")!;
    }

    static long? Number(object? value) => value switch
    {
        int number => number,
        uint number => number,
        long number => number,
        BymlU32 number => number.Value,
        BymlS64 number => number.Value,
        _ => null,
    };

    /// <summary>A number in the type another has.</summary>
    static object Like(object? like, long value) => like switch
    {
        uint => (uint)value,
        long => value,
        BymlU32 => new BymlU32((uint)value),
        BymlS64 => new BymlS64(value),
        _ => (int)value,
    };

    /// <summary>The actor a placement of a game file is of, whether or not it was placed in a map.</summary>
    static string Named(Dictionary<string, object?>? file, ulong hash) =>
        Entries(file?.GetValueOrDefault("Actors"))
            .FirstOrDefault(item => PlacementMap.Hash(item.GetValueOrDefault("Hash")) == hash)?
            .GetValueOrDefault("Gyaml") as string ?? $"0x{hash:x16}";

    static string Counted(IEnumerable<string> names) => string.Join(", ", names.GroupBy(name => name)
        .Select(same => same.Count() == 1 ? same.Key : $"{same.Key} x{same.Count()}"));

    /// <summary>Finds the placed part that stands for a placement of the game's, as seen from another part.</summary>
    sealed class Stand
    {
        readonly ILookup<(string Map, string Bank, ulong Hash), StampedPart> _parts;
        readonly Dictionary<(string Bank, ulong Hash), string> _names = [];

        public Stand(IReadOnlyList<StampedPart> parts)
        {
            _parts = parts.ToLookup(part => (part.Map, part.Bank, part.Source.Hash));
            foreach (var part in parts) _names[(part.Bank, part.Source.Hash)] = part.Source.Gyaml;
        }

        public string Name(string bank, ulong hash) =>
            _names.TryGetValue((bank, hash), out var name) ? name : $"0x{hash:x16}";

        /// <summary>
        /// The one under the same prefab node, so that two copies of a prefab do not use each other's. Failing that, a
        /// part moved out of every prefab node, or for such a part, the only one there is. Of several, the nearest.
        /// </summary>
        public StampedPart? For(StampedPart from, string bank, ulong hash)
        {
            var all = _parts[(from.Map, bank, hash)].ToList();
            var near = all.Where(part => part.Scope == from.Scope).ToList();
            if (near.Count == 0 && from.Scope.Length > 0) near = all.Where(part => part.Scope.Length == 0).ToList();
            else if (near.Count == 0 && all.Count == 1) near = all;
            return near.OrderBy(part => Distance(from.Position, part.Position))
                .ThenBy(part => part.Path, StringComparer.Ordinal).FirstOrDefault();
        }

        /// <summary>The nearest one under another prefab node that <paramref name="fits"/>, when none is under its own.</summary>
        public StampedPart? Elsewhere(StampedPart from, string bank, ulong hash, Func<StampedPart, bool> fits) =>
            _parts[(from.Map, bank, hash)].Where(part => part.Scope != from.Scope && fits(part))
                .OrderBy(part => Distance(from.Position, part.Position))
                .ThenBy(part => part.Path, StringComparer.Ordinal).FirstOrDefault();
    }

    /// <summary>A hash for a group, the same at every export.</summary>
    static ulong Hash(string of, HashSet<ulong> used)
    {
        for (int retry = 0; ; retry++)
        {
            byte[] digest = SHA256.HashData(Encoding.UTF8.GetBytes($"{of}\n{retry}"));
            ulong hash = BinaryPrimitives.ReadUInt64LittleEndian(digest) | PrefabStamps.HighBits;
            if (used.Add(hash)) return hash;
        }
    }

    static double Distance(float[] a, float[] b) => Math.Sqrt((a[0] - b[0]) * (a[0] - b[0])
        + (a[1] - b[1]) * (a[1] - b[1]) + (a[2] - b[2]) * (a[2] - b[2]));

    static IEnumerable<Dictionary<string, object?>> Entries(object? list) =>
        (list as List<object?>)?.OfType<Dictionary<string, object?>>() ?? [];
}
