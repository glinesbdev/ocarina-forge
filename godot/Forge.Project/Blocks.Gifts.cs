namespace OcarinaForge.Project;

/// <summary>What a rule gives to Link where the game shows nothing of it: the mod's own screen shows it, once he has it.</summary>
public static partial class Blocks
{
    /// <summary>Whether an action gives Link one item: "give him", and "put on, given if he lacks it". (Rupees he gets as one he picks up, and the game shows those.)</summary>
    public static bool GivesItem(BlockAction action) => action is { Kind: "give-item" } or { Kind: "equip", Op: "give" };

    /// <summary>Whether an action gives something the game does not show, so that a screen can: one of the game's or the mod's own that it says so of, or what a function is given, which is known only as the rule runs.</summary>
    public static bool CanShowGiven(BlockAction action, GameGifts? gifts) => GivesItem(action) && (InputOf(action.Name) is not null || gifts?.Shows(action.Name) == false);

    /// <summary>Whether an action has what it gives shown.</summary>
    public static bool ShowsGiven(BlockAction action) => action.Show == true && GivesItem(action);

    /// <summary>
    /// An action as it is kept after its author changed it: shown from the start where he chose something the game does not show and has
    /// not said no, and with nothing said where the game shows it.
    /// </summary>
    /// <param name="was">What it was before.</param>
    public static BlockAction WithGiftShown(BlockAction now, BlockAction was, GameGifts? gifts)
    {
        // (without the game's files there is no telling, so what was said stays)
        if (!GivesItem(now) || gifts is null) return now;
        if (!CanShowGiven(now, gifts)) return now with { Show = null };
        bool chosen = !GivesItem(was) || was.Name.Trim() != now.Name.Trim();
        return now.Show is null && chosen ? now with { Show = true } : now;
    }

    /// <summary>What a card says of a gift the player sees nothing of, for one kept from before there was a tick for it.</summary>
    public static List<string> GiftNotes(BlockRow row, GameGifts? gifts) =>
    [
        .. row.Then.Where(action => action.Show is null && InputOf(action.Name) is null && CanShowGiven(action, gifts)).Select(action => Shown(action.Name)).Distinct()
            .Select(item => $"the game does not show {item} as Link gets it. Tick \"show it\" to have a screen of your mod show it."),
    ];

    /// <summary>The rows without a tick on what the game shows itself: another game's files, or an item of the mod's own that has a number now.</summary>
    static IReadOnlyList<BlockRow> WithoutTwice(IReadOnlyList<BlockRow> rows, BlockProject project) => !rows.Any(row => row.Then.Any(action => Twice(action, project))) ? rows
        : [.. rows.Select(row => row with { Then = [.. row.Then.Select(action => Twice(action, project) ? action with { Show = null } : action)] })];

    static IReadOnlyList<DamageBlock> WithoutTwice(IReadOnlyList<DamageBlock> rules, BlockProject project) => !rules.Any(rule => rule.AllThen.Any(action => Twice(action, project))) ? rules
        : [.. rules.Select(rule => rule.Then is null ? rule : rule with { Then = [.. rule.Then.Select(action => Twice(action, project) ? action with { Show = null } : action)] })];

    static bool Twice(BlockAction action, BlockProject project) => ShowsGiven(action) && project.Gifts?.Value?.Shows(action.Name) == true;

    /// <summary>
    /// The function that shows what Link has got on the mod's own screens. A function's input can name what the game shows itself, so
    /// those names are in the script then: the ones the rules give, or all of them where one is known only as the rule runs.
    /// </summary>
    /// <param name="ran">Every action with the values it is run with.</param>
    static List<string> GiftHelper(IReadOnlyList<BlockAction> ran, BlockProject project)
    {
        var given = ran.Where(ShowsGiven).Select(action => action.Name.Trim()).Distinct().ToList();
        var all = project.Gifts?.Value is not { } gifts ? [] : given.Any(name => InputOf(name) is not null) ? gifts.All() : [.. given.Where(name => gifts.Shows(name) == true).Order(StringComparer.Ordinal)];
        // (what he can carry a number of is given another way, which shows nothing here)
        List<string> twice = [.. all.Where(name => !IsOwn(name, out _))], own = [.. all.Where(name => IsOwn(name, out string id) && project.OwnMost?.Value.ContainsKey(id) != true)];
        string[] skips = [.. twice.Count > 0 ? ["gameShows.has(item)"] : Array.Empty<string>(), .. own.Select(name => $"item === {NameCode(name)}")];
        return
        [
            .. twice.Count == 0 ? Array.Empty<string>() :
            [
                "// What the game shows over Link itself as he gets it.",
                "const gameShows = new Set([",
                .. twice.Select(NameCode).Chunk(6).Select(names => $"  {string.Join(", ", names)},"),
                "]);",
            ],
            "// The game shows nothing as Link gets one of these, so a screen of this mod's does, once he has it.",
            "function showGiven(item: string, count: number) {",
            .. skips.Length == 0 ? Array.Empty<string>() : [$"  if ({string.Join(" || ", skips)}) return;"],
            "  try {",
            "    screens.gave(item, count, items.held(item) ?? count);",
            "  } catch (err) {",
            "    log.warn(`Cannot show ${item}: ${err}`);",
            "  }",
            "}",
            "",
        ];
    }
}
