using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>What of Link's a thing he wears is.</summary>
public enum GearKind { Sword, Shield, Tunic }

/// <summary>Where a sword hits, as its file has it: a capsule from Link's hand along the blade.</summary>
/// <param name="Path">The path of its numbers in the sword's <c>Physics</c>.</param>
/// <param name="From">How far before the hand its first ball has its middle.</param>
/// <param name="To">The same of its last ball.</param>
/// <param name="Range">What the sword's own file says of how far it goes, which the game's fighters read.</param>
public sealed record GearHit(string Path, double From, double To, double Radius, double Range)
{
    /// <summary>How far from the hand it hits, in metres.</summary>
    public double Reach => Math.Round(To + Radius, 3);
}

/// <summary>What one of the game's swords, shields or tunics is, which one made from it takes over. Read from the dump.</summary>
/// <param name="Strength">How much a sword takes off: the game's are 1, 2 and 4. 0 for a shield.</param>
/// <param name="Hit">Where a sword hits, or null for a shield, and for one whose file says it in another way.</param>
/// <param name="Sheath">The actor of a sword's sheath, or empty.</param>
/// <param name="Grown">Grown-up Link wears the game's.</param>
/// <param name="Young">Young Link wears it.</param>
/// <param name="Does">What it does in Link's hands, in a sentence or two.</param>
/// <param name="Story">What the game's story asks of the real one, which one made from it does not give.</param>
/// <param name="Worn">The rows of what he puts on (<c>ChildEquipment</c>, <c>AdultEquipment</c>) say the game's by name, so a copy says itself.</param>
/// <param name="Table">Its table of numbers says so too (<c>PlayerEquipmentActor</c>).</param>
/// <param name="Hangs">Where the sword says its sheath hangs, by the paths in its <c>WeaponRef</c>. Empty where the sheath says so itself.</param>
/// <param name="Large">What makes a shield too large for young Link, or null for one he holds on his arm, and for a sword.</param>
public sealed record GearFacts(string From, GearKind Kind, int Strength, GearHit? Hit, string Sheath, bool Grown, bool Young, string Does, string Story,
    bool Worn, bool Table, IReadOnlyDictionary<string, double> Hangs, GearLarge? Large = null)
{
    /// <summary>What a tunic does, by <see cref="TunicEffect.Key"/>.</summary>
    public IReadOnlyList<string> Effects { get; init; } = [];

    /// <summary>How many things its file has room for that it does.</summary>
    public int Places { get; init; }
}

/// <summary>The mark of a shield that young Link has on his back and crouches under: one of the kinds its files say it is of.</summary>
/// <param name="Path">Where the mark is in the shield's <c>ShieldRef</c>.</param>
/// <param name="Other">Another kind it is of. An entry of a list cannot be taken out, so without the mark the list has this one twice.</param>
/// <param name="Kinds">What is left in its row of the bag's table, which says the same by name.</param>
public sealed record GearLarge(string Path, uint Other, string Kinds)
{
    /// <summary>The game's name for it.</summary>
    public const string Mark = "ForAdult";

    /// <summary>Reads it from a shield's own file and its row, or null where it has no mark.</summary>
    public static GearLarge? Of(Dictionary<string, object?>? shield, string kinds)
    {
        if (shield?.GetValueOrDefault("SubType") is not List<object?> list) return null;
        var hashes = list.Select(kind => kind is BymlU32 hash ? hash.Value : 0).ToList();
        uint mark = Murmur3.Hash32(Mark);
        return hashes.IndexOf(mark) is >= 0 and var at && hashes.FirstOrDefault(hash => hash != mark && hash != 0) is var other and not 0
            ? new GearLarge($"SubType/{at}", other, string.Join(",", kinds.Split(',').Where(kind => kind != Mark))) : null;
    }
}

/// <summary>One square of the + menu's Equipment page for swords, shields or tunics.</summary>
/// <param name="At">Its number in the game's list.</param>
/// <param name="Actors">The game's things in it, in the order it looks for them: it shows the first that Link has and that his age may use.</param>
public sealed record GearSquare(int At, GearKind Kind, IReadOnlyList<string> Actors, bool Grown, bool Young);

/// <summary>One entry a mod puts in a square: who is shown it there.</summary>
public sealed record GearPlace(int At, bool Grown, bool Young)
{
    /// <summary>It comes before the game's in the square.</summary>
    public bool Before { get; init; }
}

/// <summary>Reads what the game's swords, shields and tunics are (<see cref="GearFacts"/>), and finds the squares for the author's own.</summary>
public static class GearFacter
{
    /// <summary>The list of <see cref="OwnItemFacter.Squares"/> with what Link wears.</summary>
    public const string Page = "EquipmentArray";

    /// <summary>
    /// The swords, shields and tunics one can be made from. The Giant's Knife breaks, which the game does by its name, and Dark Link's are
    /// nobody's to wear. What he wears without a tunic is no thing with a look of its own.
    /// </summary>
    public static readonly IReadOnlyList<string> All =
        ["Weapon_Sword_Kokiri", "Weapon_Sword_Master", "Weapon_Sword_Biggoron", "Weapon_Shield_Deku", "Weapon_Shield_Hylian", "Weapon_Shield_Mirror", GearTunic.Goron, GearTunic.Zora];

    /// <summary>Those one was seen made from in the game.</summary>
    internal static readonly HashSet<string> SeenCopied = ["Weapon_Sword_Kokiri", "Weapon_Sword_Master", "Weapon_Shield_Deku", "Weapon_Shield_Hylian", "Weapon_Shield_Mirror", GearTunic.Goron, GearTunic.Zora];

    /// <summary>The sword that is in one piece: a sheath of the author's own is made from its one, which was seen in the game, and a shape on the ground from its model.</summary>
    public const string PlainSword = "Weapon_Sword_Kokiri";

    static readonly Dictionary<(string Dump, string Item), GearFacts?> Known = [];
    static readonly Dictionary<string, IReadOnlyList<GearSquare>> KnownSquares = [];

    /// <summary>What kind a thing of the game's is by its name, or null for one that is none of <see cref="All"/>.</summary>
    public static GearKind? KindOf(string item) => !All.Contains(item) ? null
        : item.StartsWith("Weapon_Sword_", StringComparison.Ordinal) ? GearKind.Sword : item.StartsWith("Armor_", StringComparison.Ordinal) ? GearKind.Tunic : GearKind.Shield;

    /// <summary>What a kind is called in a sentence.</summary>
    public static string Word(GearKind kind) => kind switch { GearKind.Sword => "sword", GearKind.Shield => "shield", _ => "tunic" };

    /// <summary>The swords, shields and tunics of this game that one can be made from.</summary>
    public static IReadOnlyList<string> Donors(DumpFolder dump) => [.. All.Where(item => Read(dump, item) is not null)];

    /// <summary>The facts of one of the game's, or null for one of no use here.</summary>
    public static GearFacts? Read(DumpFolder dump, string from)
    {
        if (KindOf(from) is null) return null;
        lock (Known)
            if (Known.TryGetValue((dump.Root, from), out var known)) return known;
        GearFacts? facts;
        try { facts = ReadNow(dump, from, KindOf(from)!.Value); }
        catch (ImportException) { facts = null; }
        lock (Known) Known[(dump.Root, from)] = facts;
        return facts;
    }

    static GearFacts? ReadNow(DumpFolder dump, string from, GearKind kind)
    {
        if (GroundPickups.Pack(dump, from) is not { } files || ActorLooks.Row(dump, "PouchActorInfo", from) is not { } row) return null;
        if (Squares(dump).FirstOrDefault(square => square.Actors.Contains(from)) is not { } square) return null;
        var components = ActorBehaviour.Components(files, from);
        Dictionary<string, object?>? Part(string name) => components.GetValueOrDefault(name) is { } reference ? ActorFacter.Load(files, dump, reference) : null;
        // (which of a square's things an age has is said of each)
        var own = OwnItemFacter.Lists(dump).First(entry => entry.List == Page && entry.Actor == from).Square;
        var weapon = Part("WeaponRef") ?? [];
        string sheath = Actor(weapon.GetValueOrDefault("SheathName") as string);
        var hangs = new Dictionary<string, double>(StringComparer.Ordinal);
        // (a sheath that says itself where it hangs needs nothing of the sword)
        if (sheath.Length > 0 && !(SheathOf(dump, sheath)?.ContainsKey("SheathTransOffset") ?? false))
            foreach (string key in new[] { "SheathTransOffset", "SheathRotateOffset" })
                if (weapon.GetValueOrDefault(key) is Dictionary<string, object?> offset)
                    foreach (var (axis, value) in offset) hangs[$"{key}/{axis}"] = Number(value);
        var numbers = Part("GameParameterTableRef")?.GetValueOrDefault("Components") as Dictionary<string, object?> ?? [];
        string name = OwnItemFacter.NameOf(dump, from) is { Length: > 0 } read ? read : from;
        var (effects, places) = kind == GearKind.Tunic ? GearTunic.Read(Part("ArmorRef")) : ([], 0);
        return new GearFacts(from, kind, kind == GearKind.Sword ? OwnItemFacter.Whole(weapon.GetValueOrDefault("BaseAttack")) : 0,
            kind == GearKind.Sword ? Hit(files, dump, Part("PhysicsRef"), Number(weapon.GetValueOrDefault("Range"))) : null, sheath, own.Grown, own.Young,
            kind == GearKind.Tunic ? GearTunic.Does(effects) : Does(kind, row, components, numbers), Story(from, name), row.ContainsKey("ChildEquipment") || row.ContainsKey("AdultEquipment"),
            numbers.ContainsKey("PlayerEquipmentActor"), hangs, kind == GearKind.Shield ? GearLarge.Of(Part("ShieldRef"), row.GetValueOrDefault("WeaponSubType") as string ?? "") : null) { Effects = effects, Places = places };
    }

    /// <summary>What the files say that it does in his hands.</summary>
    static string Does(GearKind kind, Dictionary<string, object?> row, Dictionary<string, string> components, Dictionary<string, object?> numbers)
    {
        string type = row.GetValueOrDefault("WeaponType") as string ?? "", sub = row.GetValueOrDefault("WeaponSubType") as string ?? "";
        if (kind == GearKind.Sword)
            return type == "LargeSword" ? "Link swings it with both hands, so he has no shield up while he holds it."
                : "Link swings it with one hand, and has his shield in the other.";
        var said = new List<string>();
        if (components.GetValueOrDefault("ChemicalRef")?.Contains("Wood", StringComparison.Ordinal) == true) said.Add("It is of wood: fire burns it, and it is gone.");
        if (numbers.ContainsKey("MirrorShieldParam")) said.Add("It throws light back.");
        if (sub.Split(',').Contains(GearLarge.Mark)) said.Add("It is too large for young Link, who has it on his back and crouches under it.");
        if (sub.Split(',').Contains("CanEat")) said.Add("A Like Like can take it.");
        return said.Count > 0 ? string.Join(" ", said) : "Link holds it before him.";
    }

    static string Story(string from, string name) => from switch
    {
        "Weapon_Sword_Master" => $"The story asks for the {name} by its name, at its pedestal and later: one made from it does nothing there.",
        "Weapon_Sword_Kokiri" or "Weapon_Shield_Deku" => $"At the forest's edge the game asks for its own {name}, and some people speak of it: one made from it does not count there.",
        _ => $"Where the game asks for its own {name}, one made from it does not count.",
    };

    static GearHit? Hit(SarcArchive files, DumpFolder dump, Dictionary<string, object?>? physics, double range)
    {
        if (physics?.GetValueOrDefault("ControllerSetPath") is not string { Length: > 0 } path || ActorFacter.Load(files, dump, path)?.GetValueOrDefault("ShapeNamePathAry") is not List<object?> shapes) return null;
        // (Biggoron's has the list from the file it is based on. A change goes through the file that has it: in a copy of one without, there is nothing to change)
        string through = "ControllerSetPath";
        for (string? file = path; file is { Length: > 0 } && ActorFacter.Own(files, dump, file) is { } own && !own.ContainsKey("ShapeNamePathAry"); file = own.GetValueOrDefault("$parent") as string) through += "/$parent";
        for (int at = 0; at < shapes.Count; at++)
            if (shapes[at] is Dictionary<string, object?> entry && entry.GetValueOrDefault("Name") as string == "Atk" && entry.GetValueOrDefault("FilePath") is string file
                && ActorFacter.Load(files, dump, file)?.GetValueOrDefault("Capsule") is List<object?> { Count: 1 } capsules && capsules[0] is Dictionary<string, object?> capsule
                && capsule.GetValueOrDefault("CenterA") is Dictionary<string, object?> a && capsule.GetValueOrDefault("CenterB") is Dictionary<string, object?> b)
                return new GearHit($"{through}/ShapeNamePathAry/{at}/FilePath", Number(a.GetValueOrDefault("Z")), Number(b.GetValueOrDefault("Z")), Number(capsule.GetValueOrDefault("Radius")), range);
        return null;
    }

    /// <summary>The numbers of a sword's <c>Physics</c> that make it hit as far as <paramref name="reach"/>, by their paths.</summary>
    public static Dictionary<string, object> Reaching(GearHit hit, double reach)
    {
        // (the game has the box, the weight and the turning of a shape worked out beside it, as of a rod of that length)
        double r = hit.Radius, to = Math.Max(reach - r, hit.From), length = to - hit.From, across = length * length / 12 + r * r / 4;
        var values = new (string Path, double Value)[]
        {
            ("Capsule/0/CenterB/Z", to), ("AutoCalc/Center/Z", (hit.From + to) / 2), ("AutoCalc/Min/Z", hit.From - r), ("AutoCalc/Max/Z", to + r),
            ("AutoCalc/Tensor/X", across), ("AutoCalc/Tensor/Y", across), ("AutoCalc/Tensor/Z", r * r / 2), ("AutoCalc/Volume", Math.PI * r * r * length + 4 * Math.PI * r * r * r / 3),
        };
        return values.ToDictionary(value => $"{hit.Path}/{value.Path}", value => (object)Math.Round(value.Value, 4), StringComparer.Ordinal);
    }

    /// <summary>The squares of the Equipment page that hold swords, shields or the two tunics, in the game's order.</summary>
    public static IReadOnlyList<GearSquare> Squares(DumpFolder dump)
    {
        lock (KnownSquares)
            if (KnownSquares.TryGetValue(dump.Root, out var known)) return known;
        IReadOnlyList<GearSquare> squares = [.. OwnItemFacter.Lists(dump).Where(entry => entry.List == Page).GroupBy(entry => entry.Square.Place)
            .Select(square => (At: int.Parse(square.Key[(square.Key.LastIndexOf('/') + 1)..], System.Globalization.CultureInfo.InvariantCulture), Entries: square.ToList()))
            .Select(square => (square.At, square.Entries, First: square.Entries[0].Actor))
            .Select(square => (square.At, square.Entries, Kind: square.First.StartsWith("Weapon_Sword", StringComparison.Ordinal) ? GearKind.Sword
                : square.First.StartsWith("Weapon_Shield", StringComparison.Ordinal) ? GearKind.Shield : square.First is GearTunic.Goron or GearTunic.Zora ? GearKind.Tunic : (GearKind?)null))
            .Where(square => square.Kind is not null)
            .Select(square => new GearSquare(square.At, square.Kind!.Value,
                [.. square.Entries.Select(entry => entry.Actor)], square.Entries.Any(entry => entry.Square.Grown), square.Entries.Any(entry => entry.Square.Young))).OrderBy(square => square.At)];
        lock (KnownSquares) KnownSquares[dump.Root] = squares;
        return squares;
    }

    /// <summary>
    /// The squares the project's swords, shields and tunics get. One with no square chosen has, for each Link that wears it, one where the
    /// game has nothing for him, and the next such when another of the author's is there already. For a tunic there is no such square: it
    /// has that of the one it is made from.
    /// </summary>
    public static Dictionary<string, IReadOnlyList<GearPlace>> Places(DumpFolder dump, string projectDir, IEnumerable<OwnItem> items)
    {
        var gear = items.Select(own => (Own: own, Facts: Read(dump, own.From))).Where(item => item.Facts is not null)
            .Select(item => (item.Own.Id, Facts: item.Facts!, Edits: GearEdits.Read(projectDir, item.Own.Id))).OrderBy(item => item.Id, StringComparer.Ordinal).ToList();
        var squares = Squares(dump);
        var taken = new List<GearPlace>();
        var places = new Dictionary<string, IReadOnlyList<GearPlace>>(StringComparer.Ordinal);
        foreach (var (id, facts, edits) in gear.OrderBy(item => Chosen(item.Facts, item.Edits) is null))
        {
            var (grown, young) = edits.Ages(facts);
            var mine = new List<GearPlace>();
            if (Chosen(facts, edits) is { } chosen) mine.Add(Placed(chosen, edits, grown, young));
            else
                foreach (bool old in new[] { false, true })
                    if (old ? grown : young)
                    {
                        // (a square of one thing before the one where three take turns)
                        var free = squares.Where(square => square.Kind == facts.Kind && !(old ? square.Grown : square.Young)).OrderBy(square => square.Actors.Count).ThenBy(square => square.At).ToList();
                        var at = free.FirstOrDefault(square => !taken.Any(place => place.At == square.At && (old ? place.Grown : place.Young))) ?? free.FirstOrDefault()
                            ?? squares.First(square => square.Actors.Contains(facts.From));
                        mine.Add(Placed(at, edits, old, !old));
                    }
            taken.AddRange(mine);
            places[id] = mine;
        }
        return places;

        // (before nothing of the game's for him, it is as any other there)
        static GearPlace Placed(GearSquare square, GearEdits edits, bool grown, bool young) =>
            new(square.At, grown, young) { Before = edits.Before && (grown && square.Grown || young && square.Young) };

        GearSquare? Chosen(GearFacts facts, GearEdits edits) => edits.Square.Length == 0 ? null : squares.FirstOrDefault(square => square.Kind == facts.Kind && square.Actors.Contains(edits.Square));
    }

    /// <summary>
    /// The entries one worn by both Links has besides, in a square for each: there for the other Link too, where nothing else is for him.
    /// </summary>
    public static IEnumerable<GearPlace> Spare(IReadOnlyList<GearPlace> places) => places.Count < 2 ? []
        : places.Select(place => new GearPlace(place.At, !place.Grown, !place.Young))
            .Where(spare => !places.Any(place => place.At == spare.At && (spare.Grown && place.Grown || spare.Young && place.Young)));

    /// <summary>What ends a line of <see cref="Shown"/> about one of the game's that the author's takes the place of.</summary>
    internal const string Hidden = "not shown there";

    /// <summary>Some of the author's own in the order they are in one square: those before the game's, and those after it, each by their ids.</summary>
    static IEnumerable<string> Ordered(IReadOnlyDictionary<string, IReadOnlyList<GearPlace>> all, IEnumerable<string> ids, int at) =>
        ids.OrderBy(id => !all[id].Any(place => place.At == at && place.Before)).ThenBy(id => id, StringComparer.Ordinal);

    /// <summary>What to say of where a sword, a shield or a tunic of the author's own is on the Equipment page, and when it is not seen there.</summary>
    /// <param name="all">The squares of all of them (<see cref="Places"/>).</param>
    public static List<string> Shown(DumpFolder dump, string id, GearKind kind, IReadOnlyDictionary<string, IReadOnlyList<GearPlace>> all)
    {
        var said = new List<string>();
        var mine = all.GetValueOrDefault(id) ?? [];
        foreach (var place in mine)
        {
            var square = Squares(dump).First(square => square.At == place.At);
            string who = place is { Grown: true, Young: true } ? "Link" : place.Grown ? "Grown-up Link" : "Young Link", where = $"the square of the {Name(square.Actors[0])}";
            // (the first of a square's things that he has and may use is the one it shows)
            var before = OwnItemFacter.Lists(dump).Where(entry => entry.Square.Place == $"{Page}/{place.At}" && (place.Grown && entry.Square.Grown || place.Young && entry.Square.Young)).Select(entry => Name(entry.Actor)).ToList();
            said.Add(before.Count == 0 ? $"{who} has it in {where}, where the game has nothing for him."
                : place.Before ? $"{who} has it in {where}, before the game's: while he has this one, the {string.Join(" or the ", before)} is {Hidden}."
                : $"{who} has it in {where}, which shows the first thing in it that he has: with the {string.Join(" or the ", before)}, this one is not shown.");
            // (in the order the export writes them)
            var first = Ordered(all, all.Where(other => other.Value.Any(there => there.At == place.At && (there.Grown && place.Grown || there.Young && place.Young))).Select(other => other.Key), place.At).TakeWhile(other => other != id).ToList();
            if (first.Count > 0) said.Add($"Your {string.Join(" and your ", first)} {(first.Count == 1 ? "is" : "are")} in that square before it: while he has {(first.Count == 1 ? "that one" : "one of them")}, this one is not shown{(mine.Count > 1 ? " there" : "")}.");
        }
        // (else the game has it there in grey)
        if (Spare(mine).Any()) said.Add("Each Link has it in the other's square too, while nothing else he can use is there: he can then see it twice, and put it on from either.");
        return said;

        string Name(string actor) => OwnItemFacter.NameOf(dump, actor) is { Length: > 0 } name ? name : actor;
    }

    /// <summary>What to say of the squares with more than one of the author's own for the same Link, one line for each.</summary>
    public static IEnumerable<string> Crowded(DumpFolder dump, IReadOnlyDictionary<string, IReadOnlyList<GearPlace>> all)
    {
        foreach (bool old in new[] { false, true })
            foreach (var square in Squares(dump))
                if (all.Where(own => own.Value.Any(place => place.At == square.At && (old ? place.Grown : place.Young))).Select(own => own.Key).ToList() is { Count: > 1 } there && Ordered(all, there, square.At).ToList() is var ids)
                {
                    var spare = ids.Skip(1).Where(id => Spare(all[id]).Any()).ToList();
                    yield return $"{string.Join(", ", ids)} are in one square of the Equipment page for {(old ? "grown-up" : "young")} Link, as there is no other free one or as you chose it. It shows the first of them that he has, in this order, and he cannot put on the others while he has that one: take it from him as he gets another."
                        + (spare.Count > 0 ? $" ({string.Join(", ", spare)}, worn by both Links, he can put on from the other square each is in while nothing else he can use is there.)" : "");
                }
    }

    static Dictionary<string, object?>? SheathOf(DumpFolder dump, string sheath) =>
        GroundPickups.Pack(dump, sheath) is { } files && ActorBehaviour.Components(files, sheath).GetValueOrDefault("SheathRef") is { } reference ? ActorFacter.Load(files, dump, reference) : null;

    /// <summary>The actor a file names, by the file's name.</summary>
    static string Actor(string? file) => file is null ? "" : Path.GetFileName(file).Split('.')[0];

    internal static double Number(object? value) => value switch
    {
        float number => Math.Round(number, 6),
        double number => number,
        int number => number,
        uint number => number,
        BymlU32 number => number.Value,
        _ => 0,
    };
}
