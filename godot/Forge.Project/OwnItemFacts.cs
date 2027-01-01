using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>What one of the game's items is that a copy of it takes over, read from the dump.</summary>
/// <param name="Problem">Why no item can be made from it, or null.</param>
/// <param name="Name">The name the player reads, in English where the dump has it.</param>
/// <param name="Description">What the bag says of it.</param>
/// <param name="GetMessage">What is said when Link gets it.</param>
/// <param name="BuyPrice">What a shop asks for it, or 0.</param>
/// <param name="SellPrice">What the game would give for it, or 0.</param>
/// <param name="Carry">How many Link can carry with it, for a bag. Null for anything else.</param>
/// <param name="CarriedIn">The bag of Link's that says how many of it he can carry, or empty for one that is not counted.</param>
/// <param name="OwnSquare">Whether a copy can have a square to itself: only the items Link uses can.</param>
/// <param name="UsedUp">Using it takes one away. The game finds what to take out by the button, which knows only its own item, so a copy cannot be used until the author says what happens (<see cref="OwnItemUse"/>).</param>
/// <param name="GivesItself">Its file says by name what Link gets, so a copy has to say its own.</param>
/// <param name="Explained">Its file has the game explain something as Link gets it (<see cref="OwnItemFacter.Card"/>).</param>
/// <param name="Button">The value the button has for it, which a copy has too, or empty for one he does not use. The game explains by it what comes to the button (<see cref="OwnItemCards"/>).</param>
/// <param name="Seen">A copy of it was seen in the game.</param>
public sealed record OwnItemFacts(string From, string? Problem, string Name, string Description, string GetMessage, int BuyPrice, int SellPrice,
    int? Carry, string CarriedIn, bool OwnSquare, bool UsedUp, bool GivesItself, bool Explained, string Button, bool Seen)
{
    /// <summary>For a sword, a shield or a tunic, which of them: it is on the Equipment page, and not in the bag (<see cref="GearFacter"/>).</summary>
    public GearKind? Gear { get; init; }

    /// <summary>What to say of an item that cannot be used as it is, or null for one that can.</summary>
    public string? CannotBeUsed => !UsedUp ? null
        : $"Link cannot use it as it is: its button takes out the game's own {(Name.Length > 0 ? Name : From)}, and nothing when he has none of those. Choose what happens at \"When Link uses it\" in its Inspector.";
}

/// <summary>The square of Link's bag that one of the game's items is in. A mod's item that shares it is shown at the same ages.</summary>
/// <param name="Place">Its list and its number there: two items with the same are in one square.</param>
/// <param name="Grown">Grown-up Link's bag shows the item.</param>
/// <param name="Young">Young Link's bag shows it.</param>
/// <param name="GamesOnly">One of the bow and the arrows. The game takes the first or the second item of it by what is on the bow, and looks for no other, so it never shows a mod's.</param>
public sealed record BagSquare(string Place, bool Grown, bool Young, bool GamesOnly);

/// <summary>Reads <see cref="OwnItemFacts"/>, each once a session.</summary>
public static class OwnItemFacter
{
    /// <summary>The game's table of the bag's squares, with the actors each shows.</summary>
    public const string Squares = "UI/Pouch/PouchTable/PouchTable.game__ui__PouchTable.bgyml";

    /// <summary>The file with the items' texts, by <c>&lt;item&gt;_Name</c>, <c>_Caption</c>, <c>_GetMessage</c>...</summary>
    public const string TextFile = "ActorMsg/PouchContent.msbt";

    /// <summary>The lists of <see cref="Squares"/> an own item can be in: what Link uses, and what he collects.</summary>
    const string Used = "ItemArray", Collected = "CollectArray";

    /// <summary>The items a copy was seen of in the game: one Link throws, one he uses up and one he only has.</summary>
    static readonly HashSet<string> SeenCopied = ["Item_Boomerang", "Item_Bomb", "Item_Token_Gerudo"];

    static readonly Dictionary<(string Dump, string Item), OwnItemFacts> Known = [];
    static readonly Dictionary<string, Dictionary<string, string>> KnownTexts = [];
    static readonly Dictionary<string, List<(string List, string Actor, BagSquare Square)>> KnownSquares = [];
    static readonly Dictionary<string, List<string>> KnownDonors = [];

    /// <summary>The facts of one of the game's items, by its actor's name.</summary>
    public static OwnItemFacts Read(DumpFolder dump, string from)
    {
        lock (Known)
            if (Known.TryGetValue((dump.Root, from), out var known)) return known;
        var facts = ReadNow(dump, from);
        lock (Known) Known[(dump.Root, from)] = facts;
        return facts;
    }

    static OwnItemFacts ReadNow(DumpFolder dump, string from)
    {
        OwnItemFacts None(string why) => new(from, why, NameOf(dump, from), Text(dump, from, "Caption"), Text(dump, from, "GetMessage"), 0, 0, null, "", false, false, false, false, "", false);
        if (!ActorLooks.ValidName(from) || GroundPickups.Pack(dump, from) is not { } files) return None($"the game has no item {from}");
        if (ActorLooks.Row(dump, "PouchActorInfo", from) is not { } row) return None($"{from} is not one of the things Link's bag knows");
        string kind = row.GetValueOrDefault("AssignableItem") as string ?? "";
        if (from.StartsWith("Item_Bottle", StringComparison.Ordinal) || kind.StartsWith("Bottle", StringComparison.Ordinal))
            return None($"{from} is a bottle or what is in one, and the game keeps that in one of Link's four bottles, not by its name");
        if (GearFacter.Read(dump, from) is { } gear)
        {
            var says = Content(dump, files, from);
            return new OwnItemFacts(from, null, NameOf(dump, from), Text(dump, from, "Caption"), Text(dump, from, "GetMessage"), Whole(row.GetValueOrDefault("BuyingPrice")), Whole(row.GetValueOrDefault("SellingPrice")),
                null, "", false, false, says?.GetValueOrDefault("PouchActor") is string { Length: > 0 }, says?.GetValueOrDefault(Card) is true, "", GearFacter.SeenCopied.Contains(from)) { Gear = gear.Kind };
        }
        if (Worn(from, ActorLooks.Row(dump, "ActorInfo", from)?.GetValueOrDefault("ActorName") as string) is { } worn)
            return None($"{from} is something Link holds or wears ({worn}), which the game puts on him in ways of its own. Of those, you can make a sword from the Kokiri Sword, the Master Sword or Biggoron's Sword, a shield from the Deku, the Hylian or the Mirror Shield, and a tunic from the Goron Tunic or the Zora Tunic");
        string? list = Lists(dump).Where(entry => entry.Actor == from).Select(entry => entry.List).FirstOrDefault();
        if (!from.StartsWith("Item_", StringComparison.Ordinal) || list is not (Used or Collected))
            return None($"{from} has no place among Link's items");
        if (row.GetValueOrDefault("PouchSpecialDeal") is string deal and not ("" or "None"))
            return None($"the game counts {from} for its story, and a copy would not be counted");

        var content = Content(dump, files, from);
        int carry = Whole(row.GetValueOrDefault("AfterExpansionMaxNum"));
        string bag = content?.GetValueOrDefault("SmallBagActor") is string small ? Path.GetFileName(small).Split('.')[0] : "";
        return new OwnItemFacts(from, null, NameOf(dump, from), Text(dump, from, "Caption"), Text(dump, from, "GetMessage"),
            Whole(row.GetValueOrDefault("BuyingPrice")), Whole(row.GetValueOrDefault("SellingPrice")), carry > 0 ? carry : null, bag, list == Used,
            list == Used && row.GetValueOrDefault("PouchStockable") is true,
            content?.GetValueOrDefault("PouchActor") is string { Length: > 0 }, content?.GetValueOrDefault(Card) is true, kind, SeenCopied.Contains(from));
    }

    /// <summary>
    /// What an item's file says when the game may explain something as Link gets it, on a card at the lower left. The cards are the
    /// game's own, with its words (<c>LayoutMsg/ActionGuide_00.msbt</c>), so a copy says no. The card that comes with the item on the
    /// button is another matter (<see cref="OwnItemCards"/>).
    /// </summary>
    public const string Card = "IsOpenActionGuide";

    /// <summary>The game explains this thing on a card (<see cref="Card"/>).</summary>
    internal static bool Explains(DumpFolder dump, string actor) => GroundPickups.Pack(dump, actor) is { } files && Content(dump, files, actor)?.GetValueOrDefault(Card) is true;

    static Dictionary<string, object?>? Content(DumpFolder dump, SarcArchive files, string actor) =>
        ActorBehaviour.Components(files, actor).GetValueOrDefault("PouchContentRef") is { } reference ? ActorFacter.Load(files, dump, reference) : null;

    /// <summary>What of Link's a thing is by its name in the bag, or null for one he only has.</summary>
    static string? Worn(string item, string? kept)
    {
        foreach (string name in new[] { kept ?? item, item })
            foreach (var (start, what) in new[] { ("Weapon_Sword", "a sword"), ("Weapon_Shield", "a shield"), ("Weapon_", "a weapon"), ("Armor_", "clothes, boots, a mask or gauntlets") })
                if (name.StartsWith(start, StringComparison.Ordinal)) return what;
        return null;
    }

    /// <summary>The game's items a new one can be made from, in the order of the bag's squares.</summary>
    public static IReadOnlyList<string> Donors(DumpFolder dump)
    {
        lock (KnownDonors)
            if (KnownDonors.TryGetValue(dump.Root, out var known)) return known;
        var donors = Lists(dump).Where(entry => entry.List is Used or Collected).Select(entry => entry.Actor).Distinct()
            .Where(actor => Read(dump, actor).Problem is null).ToList();
        lock (KnownDonors) KnownDonors[dump.Root] = donors;
        return donors;
    }

    /// <summary>The game's items that Link can have in his hand from the bag.</summary>
    public static IReadOnlyList<string> Held(DumpFolder dump) => [.. Lists(dump).Where(entry => entry.List == Used).Select(entry => entry.Actor).Distinct()];

    /// <summary>The game's items for which the button has a value.</summary>
    internal static IReadOnlyList<string> OnButton(DumpFolder dump, string value) =>
        [.. Held(dump).Where(item => ActorLooks.Row(dump, "PouchActorInfo", item)?.GetValueOrDefault("AssignableItem") as string == value)];

    /// <summary>The game's items whose square a copy of one can be in too: those of the same page of the bag whose square shows a mod's item.</summary>
    public static IReadOnlyList<string> SquaresFor(DumpFolder dump, string from) => Read(dump, from) is { Problem: null } facts
        ? [.. Donors(dump).Where(item => Read(dump, item).OwnSquare == facts.OwnSquare && Square(dump, item) is { GamesOnly: false })] : [];

    /// <summary>The square one of the game's items is in, or null when it is in none.</summary>
    public static BagSquare? Square(DumpFolder dump, string item) => Lists(dump).FirstOrDefault(entry => entry.Actor == item).Square;

    /// <summary>The game's item whose square one of the author's own is in, or null when it is in none of the game's.</summary>
    /// <param name="from">The game's item it is made from.</param>
    /// <param name="bag">What it says of its square (<see cref="OwnItemEdits.Bag"/>). One it cannot be in counts as nothing said.</param>
    public static string? SharedWith(DumpFolder dump, string from, string bag) =>
        bag == OwnItemEdits.OwnPage || bag == OwnItemEdits.OwnSquare && Read(dump, from).OwnSquare ? null
        : SquaresFor(dump, from).Contains(bag) ? bag : from;

    /// <summary>
    /// For an arrow, whose own square never shows it, the first of the game's items whose square shows it at either age. (Not one
    /// Link uses up: he has those early, and the square then shows them.) Empty for any other.
    /// </summary>
    public static string FirstBag(DumpFolder dump, string from) => Square(dump, from) is not { GamesOnly: true } ? ""
        : SquaresFor(dump, from).FirstOrDefault(item => Square(dump, item) is { Grown: true, Young: true } && !Read(dump, item).UsedUp) ?? "";

    /// <summary>What to say of when the bag shows an item of the author's own, and whether it may never do. Null when it always does while Link has it.</summary>
    public static (string Text, bool Hidden)? WhenShown(DumpFolder dump, string from, string bag)
    {
        // (the game asks for its own arrow by the button's value, which a copy has too)
        bool arrow = Square(dump, from) is { GamesOnly: true };
        if (bag == OwnItemEdits.OwnPage)
            return arrow ? ($"Link can hold it only while he has the game's own {from} too.", false) : null;
        string other = $" Choose your mod's own page{(FirstBag(dump, from) is { Length: > 0 } first ? $", or the square of another item, such as {first}" : "")}.";
        if (SharedWith(dump, from, bag) is not { } with)
            return arrow ? ($"Link's bag shows it only while he has the game's own {from} too: with a square of its own it is in Quick Select Items alone, which asks for that one.{other}", true) : null;
        if (Square(dump, with) is not { } square) return null;
        if (square.GamesOnly) return ($"Link's bag shows it nowhere: the squares of the bow and the arrows only ever show the game's own.{other}", true);
        var said = new List<string>();
        if (square.Grown != square.Young) said.Add($"Only {(square.Grown ? "grown-up" : "young")} Link's bag shows it, as it does {with}.");
        if (arrow) said.Add($"It is on the page of the + menu. Quick Select Items has it only while Link has the game's own {from} too.");
        return said.Count > 0 ? (string.Join(" ", said), false) : null;
    }

    /// <summary>The actors the bag shows, each with the list and the square it is in, in their order.</summary>
    internal static List<(string List, string Actor, BagSquare Square)> Lists(DumpFolder dump)
    {
        lock (KnownSquares)
            if (KnownSquares.TryGetValue(dump.Root, out var known)) return known;
        var found = new List<(string, string, BagSquare)>();
        try
        {
            if (dump.Exists(Squares) && dump.ReadByml(Squares) is Dictionary<string, object?> table)
                foreach (var (list, value) in table.OrderBy(pair => pair.Key is Used ? 0 : 1))
                    foreach (var (square, at) in (value as List<object?> ?? []).OfType<Dictionary<string, object?>>().Select((square, at) => (square, at)))
                        foreach (var entry in (square.GetValueOrDefault("Actor") as List<object?> ?? []).OfType<Dictionary<string, object?>>())
                            if (entry.GetValueOrDefault("ActorShort") is string { Length: > 0 } actor)
                                // (what is not said is off)
                                found.Add((list, actor, new BagSquare($"{list}/{at}", entry.GetValueOrDefault("IsUsableAdult") is true, entry.GetValueOrDefault("IsUsableChild") is true,
                                    square.GetValueOrDefault("IsChangeActorEquipState") is true)));
        }
        catch (ImportException) { }
        lock (KnownSquares) KnownSquares[dump.Root] = found;
        return found;
    }

    /// <summary>The name the player reads for a thing of the game's, or empty when it has none.</summary>
    public static string NameOf(DumpFolder dump, string item) => Mark.Replace(Text(dump, item, "Name"), "");

    /// <summary>A mark for the game's text box in a name (what a word's article is), which no one is to read.</summary>
    static readonly System.Text.RegularExpressions.Regex Mark = new(@"\{/?\d+:\d+(:[^{}]*)?\}");

    /// <summary>One of an item's texts on one line, or empty.</summary>
    /// <param name="which">What its label ends with: <c>Name</c>, <c>Caption</c>, <c>GetMessage</c>.</param>
    public static string Text(DumpFolder dump, string item, string which)
    {
        var texts = Texts(dump);
        // (many are under another's name: a chest's goods under what is in them)
        string text = texts.GetValueOrDefault($"{item}_{which}")
            ?? (ActorLooks.Row(dump, "ActorInfo", item)?.GetValueOrDefault("ActorName") is string name ? texts.GetValueOrDefault($"{name}_{which}") : null) ?? "";
        return text.ReplaceLineEndings(" ").Trim();
    }

    static Dictionary<string, string> Texts(DumpFolder dump)
    {
        lock (KnownTexts)
            if (KnownTexts.TryGetValue(dump.Root, out var known)) return known;
        var texts = new Dictionary<string, string>(StringComparer.Ordinal);
        var languages = GameText.Discover(dump);
        if ((languages.FirstOrDefault(text => text.Locale.StartsWith("en", StringComparison.Ordinal)) ?? languages.FirstOrDefault()) is { } language)
            try
            {
                if (new SarcArchive(dump.Read(language.Source)).TryRead(TextFile, out var data))
                    foreach (var message in MsbtReader.Read(data)) texts.TryAdd(message.Label, message.Text);
            }
            catch (ImportException) { }
        lock (KnownTexts) KnownTexts[dump.Root] = texts;
        return texts;
    }

    internal static int Whole(object? value) => value switch
    {
        int number => number,
        uint number => (int)Math.Min(number, int.MaxValue),
        BymlU32 number => (int)Math.Min(number.Value, int.MaxValue),
        float number => (int)number,
        double number => (int)number,
        _ => 0,
    };
}
