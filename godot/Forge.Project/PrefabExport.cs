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
public sealed record StampedPart(string Map, string Scope, string Path, string Bank, ActorPlacement Source,
    string Target, ulong Hash, float[] Position);

/// <summary>A logic group a prefab node asks for.</summary>
public sealed record StampedGroup(string Map, string Scope, string Bank, ulong Hash);

/// <param name="Extra">What each new placement holds besides its actor, pose, and settings, by its hash.</param>
/// <param name="Links">How many links were pointed at new placements.</param>
public sealed record PrefabLinks(IReadOnlyDictionary<ulong, IReadOnlyDictionary<string, object?>> Extra, int Links);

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
        var rails = new SortedSet<string>(StringComparer.Ordinal);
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
            if (Entries(record?.GetValueOrDefault("Rails")).Any()) rails.Add(part.Source.Gyaml);
            if (extra.Count > 0) result[part.Hash] = extra;
        }
        if (dropped.Count > 0)
            warnings.Add("Prefab links left out, because what they lead to was not placed with them: "
                + $"{string.Join(", ", dropped.Select(pair => pair.Value == 1 ? pair.Key : $"{pair.Key} x{pair.Value}"))}.");
        if (rails.Count > 0)
            warnings.Add($"Prefab parts that follow a rail in their own map are placed without it: "
                + $"{string.Join(", ", rails)}.");
        return new PrefabLinks(result, written);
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
