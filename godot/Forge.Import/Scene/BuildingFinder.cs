namespace OcarinaForge.Import;

/// <summary>What a part of a building is, which decides whether it is chosen to begin with.</summary>
public enum PrefabLayer
{
    /// <summary>The building's own meshes: the chosen one and the <c>Land_</c> meshes at its origin.</summary>
    Structure,
    /// <summary>Everything else drawn inside it, such as furniture and decorations.</summary>
    Furnishing,
    /// <summary>Objects that do something, such as doors and beds.</summary>
    Fixtures,
    /// <summary>Characters, animals, and enemies, with what is only there for one of them.</summary>
    Occupants,
    /// <summary>Pots, chests, items, and goods.</summary>
    Pickups,
    /// <summary>What places nothing to see: anchors, areas, and event requests.</summary>
    Gameplay,
    /// <summary>Drawn pieces just outside the building's boxes, such as barrels against a wall, or a neighbour's.</summary>
    Nearby,
    /// <summary>
    /// Cliffs, rocks, fences, wheel tracks, and meshes wider than the building, which its box also takes in.
    /// </summary>
    Surroundings,
}

/// <param name="Inside">
/// Its position is inside the building's boxes. False for what stands nearby, and for a link's target.
/// </param>
/// <param name="On">Chosen to begin with.</param>
/// <param name="InOtherAge">
/// The other age places the same actor at the same place beside its copy of the building. Null when that age has no
/// such building to compare with.
/// </param>
/// <param name="Baked">It has collision baked into its map.</param>
public sealed record BuildingPart(MapPlacement Placement, PrefabLayer Layer, bool Inside, bool On,
    bool? InOtherAge, bool Baked)
{
    public ActorPlacement Actor => Placement.Actor;

    /// <summary>The story flag the placement depends on, or empty.</summary>
    public string Flag => Actor.SourceRecord?.GetValueOrDefault("Presence") is Dictionary<string, object?> presence
        ? presence.GetValueOrDefault("FlagName") as string ?? "" : "";

    /// <summary>The placement has settings of its own (<c>Dynamic</c>).</summary>
    public bool HasSettings => Actor.SourceRecord?.ContainsKey("Dynamic") == true;

    /// <summary>The rails the placement names.</summary>
    public IReadOnlyList<ulong> Rails => BuildingFinder.Targets(Actor, "Rails").Select(target => target.To).ToList();
}

/// <summary>A link from one part to a placement of the map.</summary>
public sealed record BuildingLink(ulong From, ulong To, string Name);

/// <param name="Held">How many of the group's members are parts of the building.</param>
/// <param name="On">Chosen to begin with: a <see cref="Shared"/> group with every member chosen.</param>
public sealed record BuildingGroup(LogicGroup Group, int Held, bool On)
{
    public bool Whole => Held == Group.Members.Count;

    /// <summary>
    /// Whether the logic module is one the game uses wherever it is needed, going by its <c>Common_</c> name. Others
    /// are named for a map or an event, such as a door shut during a game, and are not taken to work elsewhere.
    /// </summary>
    public bool Shared => Module.StartsWith("Common_", StringComparison.Ordinal);

    /// <summary>The logic module's own name, without the folders it is written under.</summary>
    public string Module => ModuleOf(Group.Logic);

    public static string ModuleOf(string logic) => logic.Split('/')[^1].Split('.')[0];
}

/// <param name="Links">The links from the parts, to parts and to anything else.</param>
/// <param name="Incoming">How many placements that are not parts link to a part.</param>
/// <param name="Groups">The logic groups with a part among their members.</param>
public sealed record Building(PlacementMap Map, MapPlacement Origin, IReadOnlyList<BuildingPart> Parts,
    IReadOnlyList<BuildingLink> Links, int Incoming, IReadOnlyList<BuildingGroup> Groups);

/// <summary>A mesh a building may be looked for around.</summary>
/// <param name="Shells">How many meshes stand at its origin, itself among them.</param>
public sealed record BuildingCandidate(MapPlacement Placement, double Width, double Height, double Depth, int Shells,
    bool Named);

/// <summary>
/// Guesses what belongs to a building. No file of the game says it (<c>docs/formats/buildings-and-logic-groups.md</c>, "Grouping placements
/// into buildings"), so this takes the placements whose positions are inside the model boxes of the building's
/// meshes, and sorts them into layers for a person to correct.
/// </summary>
public static class BuildingFinder
{
    /// <summary>How close two placements are to share an origin, and a building's meshes with it.</summary>
    const double SameOrigin = 0.05;
    /// <summary>How close a part and its counterpart in the other age are, each beside its own origin.</summary>
    const double SamePlace = 0.25;
    /// <summary>How far outside a box a position may be, in metres: sideways, below, and above.</summary>
    const double Beside = 0.3, Below = 1, Above = 0.5;
    /// <summary>How far sideways of a box a drawn piece is still offered as nearby.</summary>
    const double Near = 2.5;
    /// <summary>
    /// The smallest mesh listed as a candidate (wide and deep, and tall), and the widest: past that it is scenery,
    /// such as a far mountain.
    /// </summary>
    const double CandidateSide = 4, CandidateHeight = 2.5, CandidateWidest = 100;

    static readonly string[] BuildingWords =
        ["House", "Home", "Shop", "Tent", "Tower", "Hut", "Mill", "Barn", "Stable", "Stall", "Room"];

    /// <param name="origin">A placement of <paramref name="map"/> whose actor has a model box.</param>
    /// <param name="otherAge">The same map in the other age, to mark what both ages place.</param>
    public static Building Find(PlacementMap map, MapPlacement origin,
        IReadOnlyDictionary<string, ModelBox> boxes, PlacementMap? otherAge = null)
    {
        if (!boxes.ContainsKey(origin.Actor.Gyaml))
            throw new ImportException($"{origin.Actor.Gyaml} has no model box, so nothing can be looked for inside it");
        var shells = Shells(map, origin, boxes);
        var frames = shells.Select(shell => (Inverse: BindPose.Invert(shell.Actor.Matrix()),
            Box: boxes[shell.Actor.Gyaml], shell.Actor)).ToList();
        double widest = shells.Max(shell => Footprint(shell.Actor, boxes[shell.Actor.Gyaml]));
        var counterpart = otherAge is null ? null : Counterpart(otherAge, origin.Actor);

        var parts = new Dictionary<ulong, BuildingPart>();
        var all = map.Placements.Where(item => item.Actor.Hash != 0)
            .GroupBy(item => item.Actor.Hash).ToDictionary(group => group.Key, group => group.First());
        foreach (var item in map.Placements)
        {
            bool shell = shells.Contains(item);
            if (shell || frames.Any(frame => Holds(frame.Inverse, frame.Box, frame.Actor, item.Actor, Beside)))
                parts.TryAdd(item.Actor.Hash, Part(item, shell, inside: true));
        }
        // What stands just outside is offered too: much of what leans on a wall stands past the model's box.
        foreach (var item in map.Placements)
        {
            if (parts.ContainsKey(item.Actor.Hash)
                || !frames.Any(frame => Holds(frame.Inverse, frame.Box, frame.Actor, item.Actor, Near))) continue;
            var part = Part(item, shell: false, inside: false);
            if (part.Layer is PrefabLayer.Gameplay or PrefabLayer.Occupants) continue;
            parts.Add(item.Actor.Hash,
                part.Layer == PrefabLayer.Surroundings ? part : part with { Layer = PrefabLayer.Nearby });
        }

        // What a chosen part needs comes along. The hidden placements it links to are chosen, and so on from them;
        // the drawn ones are offered. A logic group whose drawn members are all chosen brings its hidden ones.
        var follow = new Queue<ulong>(parts.Values.Where(part => part.On).Select(part => part.Actor.Hash));
        do
        {
            while (follow.TryDequeue(out ulong from))
            {
                foreach (var (to, _) in Targets(parts[from].Actor, "Links"))
                {
                    if (!parts.TryGetValue(to, out var target))
                    {
                        if (!all.TryGetValue(to, out var outside)) continue;
                        parts.Add(to, target = Part(outside, shell: false, inside: false));
                    }
                    if (target.Layer == PrefabLayer.Gameplay) Choose(to);
                }
            }
            foreach (var group in map.Groups)
            {
                if (!new BuildingGroup(group, 0, false).Shared || !group.Members.All(parts.ContainsKey)) continue;
                var members = group.Members.Select(member => parts[member]).ToList();
                if (!members.Any(part => part.On)
                    || !members.All(part => part.On || part.Layer == PrefabLayer.Gameplay)) continue;
                foreach (ulong member in group.Members) Choose(member);
            }
        }
        while (follow.Count > 0);

        // A logic group is added only whole, so every placement of one with a member here is listed, unchosen,
        // wherever it stands.
        var touched = map.Groups.Where(group => group.Members.Any(parts.ContainsKey)).ToList();
        foreach (ulong member in touched.SelectMany(group => group.Members))
            if (!parts.ContainsKey(member) && all.TryGetValue(member, out var outside))
                parts.Add(member, Part(outside, shell: false, inside: false));

        // The hidden placements the other parts link to are listed too, unchosen, so that ticking such a part later,
        // as a character for its anchors, can bring them.
        var rest = new Queue<ulong>(parts.Keys);
        while (rest.TryDequeue(out ulong from))
        {
            foreach (var (to, _) in Targets(parts[from].Actor, "Links"))
            {
                if (parts.ContainsKey(to) || !all.TryGetValue(to, out var outside)) continue;
                var part = Part(outside, shell: false, inside: false);
                if (part.Layer != PrefabLayer.Gameplay) continue;
                parts.Add(to, part);
                rest.Enqueue(to);
            }
        }

        var links = parts.Values.SelectMany(part => Targets(part.Actor, "Links")
            .Select(link => new BuildingLink(part.Actor.Hash, link.To, link.Name))).ToList();
        int incoming = map.Placements.Count(item => !parts.ContainsKey(item.Actor.Hash)
            && Targets(item.Actor, "Links").Any(link => parts.ContainsKey(link.To)));
        var groups = map.Groups
            .Select(group => new BuildingGroup(group, group.Members.Count(parts.ContainsKey), false))
            .Where(group => group.Held > 0)
            .Select(group => group with
            {
                On = group.Shared && group.Group.Members.All(member =>
                    parts.TryGetValue(member, out var part) && part.On),
            }).ToList();
        var ordered = parts.Values.OrderBy(part => part.Layer).ThenBy(part => part.Actor.Gyaml, StringComparer.Ordinal)
            .ThenBy(part => part.Actor.Hash).ToList();
        return new Building(map, origin, ordered, links, incoming, groups);

        void Choose(ulong hash)
        {
            if (parts[hash].On) return;
            parts[hash] = parts[hash] with { On = true };
            follow.Enqueue(hash);
        }

        BuildingPart Part(MapPlacement item, bool shell, bool inside)
        {
            var layer = shell ? PrefabLayer.Structure : Layer(item.Actor, boxes, widest);
            bool on = inside && layer is PrefabLayer.Structure or PrefabLayer.Furnishing or PrefabLayer.Fixtures;
            bool? both = counterpart is null ? null : otherAge!.Placements.Any(other =>
                other.Actor.Gyaml == item.Actor.Gyaml
                && Apart(SeenFrom(counterpart, other.Actor), SeenFrom(origin.Actor, item.Actor)) <= SamePlace);
            return new BuildingPart(item, layer, inside, on, both, map.Baked.Contains(item.Actor.Hash));
        }
    }

    /// <summary>A building's own meshes: the placement and the <c>Land_</c> meshes that share its origin.</summary>
    public static List<MapPlacement> Shells(PlacementMap map, MapPlacement origin,
        IReadOnlyDictionary<string, ModelBox> boxes) => map.Placements.Where(item => item == origin
        || (IsMesh(item.Actor) && boxes.ContainsKey(item.Actor.Gyaml)
            && Distance(item.Actor, origin.Actor) <= SameOrigin)).ToList();

    /// <summary>The placement of the other age that is the same building: the same actor, where this one stands.</summary>
    public static ActorPlacement? Counterpart(PlacementMap otherAge, ActorPlacement origin) => otherAge.Placements
        .Select(item => item.Actor).Where(actor => actor.Gyaml == origin.Gyaml && Distance(actor, origin) <= 1)
        .OrderBy(actor => Distance(actor, origin)).FirstOrDefault();

    /// <summary>
    /// The meshes of a map that are large enough to be buildings, one for each origin, those with a building's word in
    /// their name first.
    /// </summary>
    public static List<BuildingCandidate> Candidates(PlacementMap map, IReadOnlyDictionary<string, ModelBox> boxes)
    {
        var large = map.Placements
            .Where(item => IsMesh(item.Actor) && !IsLandscape(item.Actor.Gyaml)
                && boxes.ContainsKey(item.Actor.Gyaml))
            .Select(item =>
            {
                var box = boxes[item.Actor.Gyaml];
                return (Item: item, Width: (box.MaxX - box.MinX) * Math.Abs(item.Actor.Sx),
                    Height: (box.MaxY - box.MinY) * Math.Abs(item.Actor.Sy),
                    Depth: (box.MaxZ - box.MinZ) * Math.Abs(item.Actor.Sz),
                    Named: BuildingWords.Any(word => item.Actor.Gyaml.Contains(word, StringComparison.Ordinal)));
            })
            .Where(item => item.Width >= CandidateSide && item.Depth >= CandidateSide
                && item.Height >= CandidateHeight && Math.Max(item.Width, item.Depth) <= CandidateWidest)
            .OrderByDescending(item => item.Named).ThenByDescending(item => item.Width * item.Depth)
            .ThenBy(item => item.Item.Actor.Hash);
        var found = new List<BuildingCandidate>();
        foreach (var item in large)
        {
            if (found.Any(other => Distance(other.Placement.Actor, item.Item.Actor) <= SameOrigin)) continue;
            int shells = map.Placements.Count(other => IsMesh(other.Actor) && boxes.ContainsKey(other.Actor.Gyaml)
                && Distance(other.Actor, item.Item.Actor) <= SameOrigin);
            found.Add(new BuildingCandidate(item.Item, item.Width, item.Height, item.Depth, shells, item.Named));
        }
        return found;
    }

    static PrefabLayer Layer(ActorPlacement actor, IReadOnlyDictionary<string, ModelBox> boxes, double widest)
    {
        string name = actor.Gyaml;
        var box = boxes.GetValueOrDefault(name);
        // An actor with no model places nothing to see, apart from plants, which the game draws another way.
        if (actor.SkipReason.Length > 0 || (box is null && !Starts("Land_") && !Starts("Obj_")))
            return PrefabLayer.Gameplay;
        // The web a golden skulltula sits on is there for the skulltula.
        if (Starts("Npc_") || Starts("Animal_") || Starts("EnvironmentalAnimal_") || Starts("Enemy_")
            || Starts("Land_SkulltulaGold_"))
            return PrefabLayer.Occupants;
        var words = name.Split('_');
        if (Starts("Item_") || Starts("Weapon_") || Starts("Shop_")
            || (Starts("Obj_") && words.Any(word => word is "Pot" or "TBox" or "Heart" or "Rupee" or "BrokenBox")))
            return PrefabLayer.Pickups;
        if (Starts("Obj_")) return PrefabLayer.Fixtures;
        if (IsMesh(actor) && (IsLandscape(name) || (box is not null && Footprint(actor, box) > widest)))
            return PrefabLayer.Surroundings;
        return PrefabLayer.Furnishing;

        bool Starts(string prefix) => name.StartsWith(prefix, StringComparison.Ordinal);
    }

    /// <summary>The targets of a placement's <c>Links</c> or <c>Rails</c>, with each entry's name.</summary>
    public static IEnumerable<(ulong To, string Name)> Targets(ActorPlacement actor, string list)
    {
        if (actor.SourceRecord?.GetValueOrDefault(list) is not List<object?> entries) yield break;
        foreach (var entry in entries.OfType<Dictionary<string, object?>>())
        {
            ulong to = PlacementMap.Hash(entry.GetValueOrDefault("Dst"));
            if (to != 0) yield return (to, entry.GetValueOrDefault("Name") as string ?? "");
        }
    }

    static bool IsLandscape(string name) => name.Split('_')
        .Any(word => word is "Rock" or "Fence" or "WheelTrack" || word.EndsWith("Cliff", StringComparison.Ordinal));

    static bool IsMesh(ActorPlacement actor) => actor.Gyaml.StartsWith("Land_", StringComparison.Ordinal)
        && actor.SkipReason.Length == 0;

    static double Footprint(ActorPlacement actor, ModelBox box) =>
        (box.MaxX - box.MinX) * Math.Abs(actor.Sx) * (box.MaxZ - box.MinZ) * Math.Abs(actor.Sz);

    /// <summary>Whether an actor's position is inside a mesh's box, turned and scaled as the mesh is placed.</summary>
    static bool Holds(double[] inverse, ModelBox box, ActorPlacement mesh, ActorPlacement actor, double sideways)
    {
        var (x, y, z) = Move(inverse, actor);
        // The margins are in metres, and the box in the model's own units.
        double mx = sideways / Scale(mesh.Sx), mz = sideways / Scale(mesh.Sz);
        return x >= box.MinX - mx && x <= box.MaxX + mx && z >= box.MinZ - mz && z <= box.MaxZ + mz
            && y >= box.MinY - Below / Scale(mesh.Sy) && y <= box.MaxY + Above / Scale(mesh.Sy);

        static double Scale(double value) => Math.Max(Math.Abs(value), 1e-6);
    }

    /// <summary>Where an actor stands as seen from another, in metres along the other's own directions.</summary>
    static (double X, double Y, double Z) SeenFrom(ActorPlacement from, ActorPlacement actor) =>
        Move(BindPose.Invert(BindPose.Matrix(from.X, from.Y, from.Z, from.Rx, from.Ry, from.Rz, 1, 1, 1)), actor);

    static (double X, double Y, double Z) Move(double[] m, ActorPlacement actor) => (
        m[0] * actor.X + m[1] * actor.Y + m[2] * actor.Z + m[3],
        m[4] * actor.X + m[5] * actor.Y + m[6] * actor.Z + m[7],
        m[8] * actor.X + m[9] * actor.Y + m[10] * actor.Z + m[11]);

    static double Distance(ActorPlacement a, ActorPlacement b) => Apart((a.X, a.Y, a.Z), (b.X, b.Y, b.Z));

    static double Apart((double X, double Y, double Z) a, (double X, double Y, double Z) b) =>
        Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y) + (a.Z - b.Z) * (a.Z - b.Z));
}
