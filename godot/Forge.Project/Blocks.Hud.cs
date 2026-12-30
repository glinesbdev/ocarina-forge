namespace OcarinaForge.Project;

/// <summary>The game's own HUD in blocks: hiding it or a part of it, showing it again, and whether a rule has hidden it.</summary>
public static partial class Blocks
{
    /// <summary>What is wrong with a part's name in a box, or null.</summary>
    static string? HudNameProblem(string name) => name.Length == 0 ? "choose what of the game's HUD: pick it from the list."
        : GameHud.Is(name) ? null : $"the game's HUD has no part called {name} that can be hidden: pick one from the list.";

    static IEnumerable<string> HudProblems(BlockAction action)
    {
        var problems = new List<string>();
        if (HudNameProblem(action.Name.Trim()) is { } unnamed) problems.Add(unnamed);
        if (!GameHud.Ways.Any(way => way.Op == action.Op)) problems.Add("choose to hide it or to show it again.");
        if (action.Op == "" && action.Number.Trim().Length > 0) CheckNumber(problems, "the seconds", action.Number, 0.1, LongestWait);
        return problems;
    }

    /// <summary>A part as a sentence has it; a function's input as it is written.</summary>
    static string HudWords(string name) => GameHud.Of(name.Trim())?.Words ?? $"{name.Trim()} of the game's HUD";

    static string HudPhrase(BlockAction action) => action.Op == "show" ? $"show {HudWords(action.Name)} again"
        : $"hide {HudWords(action.Name)}" + (action.Number.Trim().Length > 0 ? $" for {action.Number.Trim()} seconds" : "");

    static string HudCode(BlockAction action) => action.Op == "show" ? $"showHud({NameCode(action.Name)});"
        : $"hideHud({NameCode(action.Name)}{(action.Number.Trim().Length > 0 ? ", " + Number(action.Number) : "")});";

    /// <summary>What a rule has to be told about what it hides: one that runs when there is nothing to hide seems to do nothing.</summary>
    public static List<string> HudNotes(BlockRow row)
    {
        var hides = row.Then.Where(action => action is { Kind: "hud", Op: "" }).Select(action => action.Name.Trim()).ToList();
        if (hides.Count == 0) return [];
        return StateOf(row) switch
        {
            GameDoing.Title => ["at the title screen all of the game's HUD is shown again, so this hides nothing. Hide it when Link is in play."],
            GameDoing.Scene when hides.Contains(GameHud.Whole) =>
                ["the game's text boxes are part of its whole HUD, so in a conversation or a cutscene it stays. It is hidden as soon as Link is in play again."],
            _ => [],
        };
    }

    static IEnumerable<string> HudWarnings(IReadOnlyList<BlockRow> rows, IReadOnlyList<DamageBlock> rules, IEnumerable<int> complete, IEnumerable<int> completeRules) =>
    [
        .. complete.SelectMany(i => HudNotes(rows[i]).Select(note => $"{NameOf(rows[i])}: {note}")),
        .. completeRules.SelectMany(j => ActionsOf(rules[j]) is { } then ? HudNotes(then).Select(note => $"{NameOf(rules[j])}: {note}") : []),
    ];

    /// <summary>What the rules' code hides the game's HUD with.</summary>
    /// <param name="ran">Every action with the values it is run with.</param>
    static List<string> HudHelpers(IEnumerable<BlockAction> ran) =>
    [
        .. GameHud.Code(ran.Where(action => action is { Kind: "hud", Op: "" }).Select(action => action.Name.Trim())),
        "// What the rules have hidden of the game's own HUD, each with the seconds of play until it is shown again: Infinity is until a",
        "// rule shows it. Back at the title screen all is shown again.",
        "const hudHidden = new Map<string, number>();",
        "function hideHud(part: string, seconds = Infinity) {",
        "  hudHidden.set(part, seconds);",
        "}",
        "function showHud(part: string) {",
        "  hudHidden.delete(part);",
        "}",
        "function isHudHidden(part: string): boolean {",
        "  return hudHidden.has(part);",
        "}",
        "update.on((frame) => {",
        "  const now = doing();",
        $"  if (now === \"{GameDoing.Title}\") hudHidden.clear();",
        $"  else if (now === \"{GameDoing.Play}\")",
        "    for (const [part, left] of [...hudHidden]) {",
        "      const rest = left - (frame?.dt ?? 0);",
        "      if (rest > 0) hudHidden.set(part, rest);",
        "      else hudHidden.delete(part);",
        "    }",
        "  holdHud(hudHidden.keys(), now);",
        "});",
        "",
    ];
}
