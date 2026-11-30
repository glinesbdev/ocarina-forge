using System.Globalization;
using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>A logic group of a variant, with the parts that are its members.</summary>
/// <param name="Members">Its members among the variant's parts.</param>
/// <param name="Missing">How many members are not parts of the variant, so that it can never be placed whole.</param>
public sealed record GroupChoice(PrefabGroup Group, IReadOnlyList<PrefabPart> Members, int Missing)
{
    public string Module => BuildingGroup.ModuleOf(Group.Logic);
    public bool Shared => Module.StartsWith("Common_", StringComparison.Ordinal);
    /// <summary>The main logic of its map (<c>.logic.root</c>).</summary>
    public bool Root => Group.Logic.Contains(".logic.root.", StringComparison.Ordinal);
    /// <summary>The logic modules it holds besides its placements, by name.</summary>
    public IReadOnlyList<string> Modules { get; init; } = [];
    /// <summary>Whether every member is chosen, which a group needs to be added.</summary>
    public bool Whole => Missing == 0 && Members.Count > 0 && Members.All(member => member.On);
}

/// <summary>
/// The choosing of a variant's parts. Ticking or unticking a part takes along what places nothing to see and is there
/// for it, such as a bed's event request, and keeps the variant's logic groups to those with every member chosen.
/// </summary>
public sealed class PrefabSelection
{
    const string Hidden = "gameplay";

    readonly Dictionary<PrefabPart, ActorPlacement> _actors = [];
    readonly Dictionary<(string Bank, ulong Hash), PrefabPart> _parts = [];

    public PrefabVariant Variant { get; }
    /// <summary>The parts the dump has as the recipe names them, each with its placement.</summary>
    public IReadOnlyList<ResolvedPart> Parts { get; }
    public IReadOnlyList<GroupChoice> Groups { get; }
    public IReadOnlyList<string> Problems { get; }

    public PrefabSelection(DumpFolder dump, PrefabVariant variant)
    {
        Variant = variant;
        var resolved = PrefabRecipes.Resolve(dump, variant, all: true);
        Parts = resolved.Parts;
        Problems = resolved.Problems;
        foreach (var part in resolved.Parts)
        {
            _actors[part.Part] = part.Actor;
            _parts.TryAdd((part.Part.Bank, part.Actor.Hash), part.Part);
        }
        var files = new Dictionary<string, IReadOnlyList<LogicGroup>>(StringComparer.Ordinal);
        var groups = new List<GroupChoice>();
        foreach (var group in variant.Groups)
        {
            if (!files.TryGetValue(group.Bank, out var held))
                files.Add(group.Bank, held = PrefabRecipes.IsPlacementFile(dump, group.Bank) && dump.Exists(group.Bank)
                    ? PlacementMap.ReadGroups(dump.ReadByml(group.Bank), group.Bank).ToList() : []);
            if (!ulong.TryParse(group.Hash, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture,
                    out ulong hash) || held.FirstOrDefault(item => item.Hash == hash) is not { } found)
                continue;
            var members = found.Members.Select(member => _parts.GetValueOrDefault((group.Bank, member)))
                .OfType<PrefabPart>().ToList();
            groups.Add(new GroupChoice(group, members, found.Members.Count - members.Count)
            {
                Modules = found.Modules.Select(BuildingGroup.ModuleOf).ToList(),
            });
        }
        Groups = groups;
    }

    /// <summary>Ticks or unticks parts.</summary>
    /// <returns>The other parts that were ticked or unticked with them.</returns>
    public IReadOnlyList<PrefabPart> Set(IEnumerable<PrefabPart> parts, bool on)
    {
        var asked = parts.ToHashSet();
        var before = Needed();
        foreach (var part in asked) part.On = on;
        var after = Needed();
        var along = new List<PrefabPart>();
        // Only what the change makes needed, or no longer needed, follows: what was chosen by hand stays.
        foreach (var part in after.Except(before).Where(part => !asked.Contains(part) && !part.On))
        {
            part.On = true;
            along.Add(part);
        }
        foreach (var part in before.Except(after).Where(part => !asked.Contains(part) && part.On))
        {
            part.On = false;
            along.Add(part);
        }
        Check();
        return along;
    }

    /// <summary>Brings a logic group or leaves it out. Bringing one ticks its members.</summary>
    /// <returns>The parts ticked for it.</returns>
    public IReadOnlyList<PrefabPart> SetGroup(GroupChoice group, bool on)
    {
        if (!on || group.Missing > 0)
        {
            group.Group.On = false;
            return [];
        }
        var ticked = group.Members.Where(member => !member.On).ToList();
        var along = Set(ticked, true);
        group.Group.On = true;
        return [.. ticked, .. along];
    }

    /// <summary>A group comes only with every member, and one the game uses anywhere comes whenever it can.</summary>
    void Check()
    {
        foreach (var group in Groups)
        {
            if (!group.Whole) group.Group.On = false;
            else if (group.Shared) group.Group.On = true;
        }
    }

    /// <summary>
    /// The hidden parts the chosen drawn ones need: those they link to, those these link to in turn, and the hidden
    /// members of a <c>Common_</c> group whose drawn members are all chosen.
    /// </summary>
    HashSet<PrefabPart> Needed()
    {
        var needed = new HashSet<PrefabPart>();
        var follow = new Queue<PrefabPart>(_actors.Keys.Where(part => part.On && part.Layer != Hidden));
        bool Chosen(PrefabPart part) => part.Layer != Hidden ? part.On : needed.Contains(part);
        do
        {
            while (follow.TryDequeue(out var from))
            {
                foreach (var (to, _) in BuildingFinder.Targets(_actors[from], "Links"))
                    if (_parts.TryGetValue((from.Bank, to), out var target) && target.Layer == Hidden
                        && needed.Add(target)) follow.Enqueue(target);
            }
            foreach (var group in Groups.Where(group => group.Shared && group.Missing == 0))
            {
                if (!group.Members.Any(Chosen)
                    || !group.Members.All(member => member.Layer == Hidden || member.On)) continue;
                foreach (var member in group.Members.Where(member => member.Layer == Hidden))
                    if (needed.Add(member)) follow.Enqueue(member);
            }
        }
        while (follow.Count > 0);
        return needed;
    }
}
