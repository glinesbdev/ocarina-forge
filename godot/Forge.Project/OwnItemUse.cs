using System.Text.Json.Nodes;
using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>
/// What happens when Link uses an item of the author's own (<c>item.json</c>), where the author chose it. The game finds what to
/// take out by the button, which knows only the game's own items, so a script of Forge's in the mod does this
/// (<see cref="OwnItemUseScript"/>).
/// </summary>
/// <param name="Kind">One of the constants here, or empty: as the game's item it is made from does.</param>
/// <param name="Takes">What Link takes out: empty for the item itself, <c>:Id</c> for another item or an actor of the author's, else an actor of the game's.</param>
/// <param name="Lift">Who can lift it, where the thing is the author's own.</param>
/// <param name="UsesUp">Using it takes one away.</param>
/// <param name="Most">How many Link can carry.</param>
/// <param name="AtOnce">How many a pickup on the ground gives.</param>
/// <param name="PutsBack">The put-away button puts back what he holds.</param>
public sealed record OwnItemUse(string Kind, string Takes, LiftGrade Lift, bool UsesUp, int Most, int AtOnce, bool PutsBack)
{
    /// <summary>He takes the thing out over his head and throws it; he throws it ahead at once; a script or the blocks do the rest.</summary>
    public const string Throws = "throws", Ahead = "throwsAhead", Yours = "yours";

    /// <summary>The keys of <see cref="OwnItems.File"/>.</summary>
    public const string Key = "whenUsed", TakesKey = "takesOut", LiftKey = "lift", UsesUpKey = "usesUp", MostKey = "mostCarried", AtOnceKey = "atOnce", PutsBackKey = "putsBack";

    public const int Largest = 99, Usual = 30;

    /// <summary>Whether anything else than what the game does was chosen.</summary>
    public bool Any => Kind.Length > 0;

    /// <summary>The word of a grade in the file. Anyone's is not written.</summary>
    public static string? Word(LiftGrade grade) => grade == LiftGrade.Anyone ? null : grade.ToString().ToLowerInvariant();

    /// <summary>What an item's file says of it. A value that cannot be is as if it were not there, and is said.</summary>
    /// <exception cref="InvalidDataException">The file could not be read.</exception>
    public static OwnItemUse Read(string projectDir, string id, ICollection<string>? warnings = null)
    {
        var root = OwnItems.Root(projectDir, id);
        void Wrong(string key, string what) => warnings?.Add($"{OwnItems.Shown(id)}: \"{key}\" is {what}, so it is left out.");
        int Whole(string key, int usual)
        {
            if (root[key] is not { } node) return usual;
            if (node is JsonValue value && value.TryGetValue<double>(out var number) && number == Math.Floor(number) && number is >= 1 and <= Largest) return (int)number;
            Wrong(key, $"no whole number from 1 to {Largest}");
            return usual;
        }
        bool Ticked(string key)
        {
            if (root[key] is not { } node) return true;
            if (node is JsonValue value && value.TryGetValue<bool>(out bool ticked)) return ticked;
            Wrong(key, "neither true nor false");
            return true;
        }
        string kind = OwnFolders.Text(root, Key), lift = OwnFolders.Text(root, LiftKey);
        if (kind is not ("" or Throws or Ahead or Yours)) { Wrong(Key, "nothing Forge knows"); kind = ""; }
        var grade = Enum.GetValues<LiftGrade>().FirstOrDefault(one => Word(one) == lift);
        if (lift.Length > 0 && Word(grade) != lift) Wrong(LiftKey, "none of low, middle and high");
        return new OwnItemUse(kind, OwnFolders.Text(root, TakesKey), grade, Ticked(UsesUpKey), Whole(MostKey, Usual), Whole(AtOnceKey, 1), Ticked(PutsBackKey));
    }

    /// <summary>What an item of the project does when it is used, or as the game's for one whose file cannot be read.</summary>
    static OwnItemUse Of(string projectDir, string id)
    {
        try { return Read(projectDir, id); }
        catch (InvalidDataException) { return new("", "", LiftGrade.Anyone, true, Usual, 1, true); }
    }

    /// <summary>The items of the project something else was chosen for, by their ids.</summary>
    public static List<string> Ids(string projectDir) => [.. OwnItems.Ids(projectDir).Where(id => Of(projectDir, id).Any)];

    /// <summary>Has the items that take out an actor of the author's name it by its new id. (Another item is followed with the rest: <see cref="OwnItemUsers.Follow"/>.) Returns them.</summary>
    public static List<string> Follow(string projectDir, string from, string to)
    {
        var changed = OwnItems.Ids(projectDir).Where(id => Of(projectDir, id).Takes == OwnItems.Named(from)).ToList();
        foreach (string id in changed) OwnItems.Set(projectDir, id, TakesKey, OwnItems.Named(to));
        return changed;
    }

    /// <summary>Why an item can do nothing but what the game's does, or null.</summary>
    /// <param name="bag">Where the bag shows it (<see cref="OwnItemEdits.Bag"/>).</param>
    public static string? WhyNot(DumpFolder dump, string from, string bag) =>
        !OwnItemFacter.Read(dump, from).OwnSquare ? $"{from} is something Link only has, and never uses"
        : OwnItemFacter.SharedWith(dump, from, bag) is { } with ? $"it is in the square of {with}, and its button is then that one's. Give it a square of its own, or put it on your mod's own page"
        : null;

    /// <summary>What a new item made from one of the game's does. Empty where the copy does it by itself.</summary>
    public static string For(DumpFolder dump, string from) => !OwnItemFacter.Read(dump, from).UsedUp ? "" : LiftableThings.Of(dump, from) is not null ? Throws : Yours;

    /// <summary>The thing Link takes out, by the name a script calls it, with what the game says of it. Null with why there is none.</summary>
    public (string Name, LiftFacts Facts, bool Own)? Thing(DumpFolder dump, string projectDir, OwnItem item, out string why)
    {
        why = "";
        string named = Takes.Length > 0 ? Takes : OwnItems.Named(item.Id), from = named;
        if (OwnItems.IdOf(named) is { } id)
            try
            {
                if (OwnItems.Ids(projectDir).Contains(id)) from = OwnItems.Read(projectDir, id).From;
                else if (OwnActors.Ids(projectDir).Contains(id)) from = OwnActors.Read(projectDir, id).From;
                else { why = $"your project has no {id}"; return null; }
            }
            catch (InvalidDataException e) { why = e.Message.TrimEnd('.'); return null; }
        if (LiftableThings.Of(dump, from) is not { } facts)
            why = from == named ? $"Link cannot lift {named}" : $"Link cannot lift {named.TrimStart(':')}: it is made from {from}, which he cannot lift";
        else if (Kind == Ahead && !facts.Fuse) why = $"{named.TrimStart(':')} is no bomb, and nothing else goes off when a script throws it";
        else return (named, from == named ? facts : facts with { Grade = GradeOf(projectDir, OwnItems.IdOf(named)!) ?? facts.Grade }, from != named);
        return null;
    }

    /// <summary>Who can lift a thing of the author's that an item takes out, or null when none does. Where two items say different, the easier one holds.</summary>
    public static LiftGrade? GradeOf(string projectDir, string id)
    {
        var grades = OwnItems.Ids(projectDir).Select(item => (Id: item, Use: Of(projectDir, item)))
            .Where(item => item.Use.Kind == Throws && (item.Use.Takes.Length > 0 ? item.Use.Takes : OwnItems.Named(item.Id)) == OwnItems.Named(id))
            .Select(item => item.Use.Lift).ToList();
        return grades.Count > 0 ? grades.Min() : null;
    }

    /// <summary>
    /// What the bag's table says of an item that has a number of its own, or null for one that is not counted. The game's bag of the
    /// item it is made from is left out: it holds none until Link has that one.
    /// </summary>
    internal SortedDictionary<string, object>? Row(OwnItemFacts facts)
    {
        if (!Any) return null;
        // (the button of the game's item would take out the game's)
        var row = new SortedDictionary<string, object>(StringComparer.Ordinal) { ["AssignableItem"] = "None" };
        if (Counted(facts) is not { } most) return row;
        foreach (var (key, value) in new (string, object)[] { ("FixedMaxNum", most), ("IsAutoSaveAfterGet", false), ("MaxNumGameData", ""), ("PouchGetType", "Small"),
            ("PouchStockable", true), ("SmallBagActor", "") }) row[key] = value;
        return row;
    }

    /// <summary>The same in the item's own file, where the names are others.</summary>
    internal SortedDictionary<string, object>? Content(OwnItemFacts facts) => Any && Counted(facts) is { } most
        ? new(StringComparer.Ordinal) { ["EnableStock"] = true, ["FixedMaxNum"] = most, ["GetType"] = Murmur3.Hash32("Small"), ["MaxNumGameData"] = "", ["SmallBagActor"] = "" } : null;

    /// <summary>What the pickup that gives it says beside that, for one that has a number of its own: the item's number, or how many it gives.</summary>
    /// <param name="item">The item's name in the game.</param>
    internal (SortedDictionary<string, object> Row, SortedDictionary<string, object> Content)? Pickup(OwnItemFacts facts, string item)
    {
        if (Row(facts) is not { } row) return null;
        if (Content(facts) is not { } content) return (row, []);
        int gives = Math.Min(AtOnce, (int)content["FixedMaxNum"]);
        if (gives < 2) return (row, content);
        // (as the game's bundle of three arrows says it)
        foreach (var said in new[] { row, content })
        {
            foreach (string key in new[] { "FixedMaxNum", "GetType" }) said.Remove(key);
            said["BundleActor"] = OwnItemExport.Work(item);
            said["BundleActorNum"] = gives;
        }
        row["PouchStockable"] = content["EnableStock"] = false;
        content["IsBundle"] = true;
        return (row, content);
    }

    /// <summary>How many of it Link can have, or null for one that he has or has not. One he does not use up he needs only one of.</summary>
    int? Counted(OwnItemFacts facts) => UsesUp ? Most : facts.UsedUp ? 1 : null;

    /// <summary>Whether something is chosen for an item's use that has it counted.</summary>
    public static bool HasNumber(string projectDir, string id) => Of(projectDir, id) is { Any: true, UsesUp: true };

    /// <summary>How many Link can have of each item of the project that has a number of its own. Without the game's files, only of those he uses up.</summary>
    internal static IReadOnlyDictionary<string, int> Counted(string projectDir, DumpFolder? dump)
    {
        var most = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (string id in Ids(projectDir))
        {
            var use = Of(projectDir, id);
            if (use.UsesUp) { most[id] = use.Most; continue; }
            try
            {
                if (dump is not null && OwnItems.Read(projectDir, id) is { } item && use.Counted(OwnItemFacter.Read(dump, item.From)) is { } one) most[id] = one;
            }
            // (its own page says what is wrong with it)
            catch (Exception ex) when (ex is InvalidOperationException or IOException) { }
        }
        return most;
    }
}
