namespace OcarinaForge.Project;

public sealed partial record BlockProject
{
    /// <summary>The mod's own swords, shields and tunics by their ids, each with what it is made from.</summary>
    public IReadOnlyDictionary<string, string> Gear { get; init; } = new Dictionary<string, string>();

    /// <summary>The same as a project has them now.</summary>
    public static IReadOnlyDictionary<string, string> GearIn(string projectDir) => projectDir.Length == 0 ? new Dictionary<string, string>() : GearOf(OwnItems.All(projectDir));

    static Dictionary<string, string> GearOf(IEnumerable<OwnItem> items) =>
        items.Where(item => GearFacter.KindOf(item.From) is not null).GroupBy(item => item.Id, StringComparer.Ordinal).ToDictionary(item => item.Key, item => item.First().From, StringComparer.Ordinal);
}

public static partial class BlockEvents
{
    /// <summary>The swords Link swings with both hands, as the code of <see cref="HitItems"/> lists them: what hits as a Deku Stick does.</summary>
    const string LargeSwords = "\"Weapon_Sword_Giant\", \"Weapon_Sword_BrokenGiant\", \"Weapon_Sword_Biggoron\"";

    /// <summary>A sword of this mod's own (<c>:Leaf</c>), which Link then has in his hand. Its kind of damage is that of the sword it is made from.</summary>
    static HitItem? OwnSword(string name) =>
        Blocks.IsOwn(name, out string id) ? new HitItem(name, "a sword of your own", "", Now: $"worn(\"Weapon\") === own(\"{id}\")") : null;

    /// <summary>The same with the kind of damage it deals, which a damage rule is for one of.</summary>
    internal static HitItem? HitItemOf(string name, BlockProject project) => HitItemOf(name) is { Kind.Length: 0 } sword && Blocks.IsOwn(name, out string id)
        ? sword with { Kind = project.Gear.GetValueOrDefault(id) == "Weapon_Sword_Biggoron" ? "largeWeapon" : "smallWeapon" } : HitItemOf(name);

    /// <summary>Code in which the mod's own swords for both hands are not taken for a Deku Stick.</summary>
    internal static string WithOwnSwords(string line, BlockProject project) => !line.Contains(LargeSwords, StringComparison.Ordinal) ? line
        : line.Replace(LargeSwords, string.Join(", ", project.Gear.Where(own => own.Value == "Weapon_Sword_Biggoron").Select(own => own.Key).Order(StringComparer.Ordinal)
            .Select(id => $"own(\"{id}\")").Prepend(LargeSwords)), StringComparison.Ordinal);
}

/// <summary>The mod's own swords, shields and tunics in blocks: where one can be named, what is wrong with one that is, and what is said of putting it on.</summary>
public static partial class Blocks
{
    /// <summary>What no block can do with one: Longshot puts on only what the game itself has.</summary>
    const string PutsOnHimself = "a rule puts on only the game's own. Choose \"give\", and Link puts it on himself in the + menu.";

    /// <summary>What is wrong with a slot of Link's that is to hold something of the author's own; null for his sword, his shield and his tunic.</summary>
    static string? OwnWornProblem(string? slot) => slot is null or "weapon" or "shield" or "tunic" ? null
        : "an item of yours cannot be named here: of what Link wears, only swords, shields and tunics can be made.";

    /// <summary>What kind a box takes, or null for one that takes all of them.</summary>
    static GearKind? KindOfBox(string subject) => subject switch { "hit:with" or "hit:source" or "link:sword" => GearKind.Sword, "hit:blocker" or "link:shield" => GearKind.Shield, "link:tunic" => GearKind.Tunic, _ => null };

    /// <summary>What is wrong with one of the mod's own where a sword, a shield or a tunic is named, as the project has it now; null when nothing is.</summary>
    /// <param name="subject">What the box is of, as a test has it: <c>link:shield</c>, <c>hit:with</c>.</param>
    static string? GearProblem(string name, string subject, BlockProject project)
    {
        // (of his mask and boots the rule's own check says it)
        if (!IsOwn(name, out string id) || OwnWornProblem(BlockValues.SlotOf(subject)) is not null) return null;
        if (project.ItemProblem?.Invoke(name.Trim()) is { } wrong) return wrong;
        if (!project.Gear.TryGetValue(id, out string? from)) return project.Items.Contains(id) ? $"{id} is an item of yours that is no sword, shield or tunic." : null;
        return KindOfBox(subject) is { } needed && GearFacter.KindOf(from) != needed ? $"{id} is a {GearFacter.Word(GearFacter.KindOf(from)!.Value)} of yours, and this names a {GearFacter.Word(needed)}." : null;
    }

    /// <summary>What is wrong with the own swords, shields and tunics a rule names as the one worn, put on or hit with.</summary>
    static IEnumerable<string> GearProblems(BlockRow row, BlockProject project) =>
    [
        .. (row.When.Kind == "equipment" ? new[] { GearProblem(row.When.Arg, "equipment", project) } : []).OfType<string>(),
        .. Tests(row.And).Where(NamesGear).Select(test => GearProblem(test.Value, test.Subject, project)).OfType<string>(),
        .. row.Then.Where(action => action is { Kind: "equip", Op: not "off" }).Select(action => GearProblem(action.Name, "link:" + action.Text, project)).OfType<string>(),
    ];

    /// <summary>Whether a test's value names what Link wears or hits with. (Of what hit, only at an enemy's block is it his sword.)</summary>
    static bool NamesGear(BlockCondition test) => !test.IsGroup && (test.Subject is "hit:with" or "hit:blocker" or "equipment:now" or "equipment:was" || BlockValues.SlotOf(test.Subject) is not null);

    /// <summary>Whether a name is that of a sword of the mod's own where an enemy's block is said to be of one.</summary>
    static bool IsBlockedSword(BlockRow row, string id, BlockProject project) => row.When.Kind == "blocks" && GearFacter.KindOf(project.Gear.GetValueOrDefault(id, "")) == GearKind.Sword
        && Tests(row.And).Any(test => test.Subject == "hit:source" && test.Value.Trim() == ":" + id)
        && !row.Then.Any(action => action.Name.Trim() == ":" + id && action.Kind is "spawn" or "actor");

    /// <summary>The blocks of a card with the new names of own items where a sword, a shield or a tunic is named.</summary>
    static BlockRow WithGearNames(BlockRow row, Func<string, string> named)
    {
        string New(string text) => IsOwn(text, out _) ? named(text) : text;
        BlockCondition Test(BlockCondition test) => test.IsGroup ? test with { Items = [.. test.Children.Select(Test)] }
            : NamesGear(test) || (test.Subject == "hit:source" && row.When.Kind == "blocks") ? test with { Value = New(test.Value) } : test;
        return row with
        {
            When = row.When.Kind == "equipment" ? row.When with { Arg = New(row.When.Arg) } : row.When,
            And = [.. row.And.Select(Test)],
            Then = [.. row.Then.Select(action => action is { Kind: "equip", Op: not "off" } ? action with { Name = New(action.Name) } : action)],
        };
    }

    /// <summary>What a rule that gives one has to be told: he has it, and does not wear it yet.</summary>
    public static List<string> GearNotes(BlockRow row) =>
        [.. row.Then.Where(action => action is { Kind: "equip", Op: "give" } && IsOwn(action.Name, out _)).Select(action => Shown(action.Name)).Distinct()
            .Select(id => $"Link gets {id}, and puts it on himself in the + menu: a rule puts on only the game's own.")];

    /// <summary>What a rule that takes off his tunic has to be told where the project has tunics of its own.</summary>
    public static List<string> TunicNotes(BlockRow row, IReadOnlyDictionary<string, string> own) =>
        HasTunic(own) && row.Then.Any(action => action is { Kind: "equip", Text: "tunic", Op: "off" })
            ? ["Longshot takes off only the game's own tunics. One of yours comes off while Link has the Goron or the Zora Tunic too: without them it stays on, and the log says so."] : [];

    static bool HasTunic(IReadOnlyDictionary<string, string> own) => own.Values.Any(from => GearFacter.KindOf(from) == GearKind.Tunic);

    /// <summary>The names to offer where equipment is named, with the mod's own first (<see cref="BlockValues.EquipmentFor"/>).</summary>
    /// <param name="own">The project's own swords, shields and tunics by their ids, with what each is made from.</param>
    public static IEnumerable<(string Name, string Note)> OwnGear(string subject, IReadOnlyDictionary<string, string> own) =>
        OwnWornProblem(BlockValues.SlotOf(subject)) is not null ? [] : own.Where(item => KindOfBox(subject) is not { } kind || GearFacter.KindOf(item.Value) == kind)
            .OrderBy(item => item.Key, StringComparer.Ordinal).Select(item => (":" + item.Key, $"your own {GearFacter.Word(GearFacter.KindOf(item.Value)!.Value)}"));

    /// <summary>The lines of <c>putOn</c> for one of a mod's own, which Longshot does not put on.</summary>
    static IEnumerable<string> OwnNotPutOn(BlockProject project) => project.Gear.Count == 0 ? [] :
    [
        "      if (/_M[0-9a-f]{8}_/.test(item)) { log.info(`${item} is a mod's own, which Link puts on himself in the + menu.`); return; }",
    ];

    /// <summary>The lines of <c>takeOff</c>, with a way to take off a tunic of the mod's own where the project has one: Longshot clears the slot only of the game's.</summary>
    static IEnumerable<string> TakesOff(BlockProject project) => !HasTunic(project.Gear) ? [] :
    [
        "// A tunic of a mod's own comes off once one of the game's is on in its place, where Link has one: Longshot clears only those.",
        "const clearTunic = () => [\"Armor_Adult_Goron\", \"Armor_Adult_Zora\"].some((one) => items.setEquipment(\"tunic\", one)) && items.clearEquipment(\"tunic\");",
        "",
    ];
}
