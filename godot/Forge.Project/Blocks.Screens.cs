namespace OcarinaForge.Project;

/// <summary>
/// The blocks of the mod's own screens (<see cref="OwnScreens"/>). They are a class of their own because the catalogs
/// (<see cref="Blocks"/>, <see cref="BlockEvents"/>) are made from them.
/// </summary>
public static class ScreenBlocks
{
    static BlockKind Kind(string id, string title, string api, string permission, string note, string run = "Run in Longshot's fake game, not in a game yet. ") => new(id, title,
        $"{api} of the mod's {OwnScreens.Generated}", permission, BlockStatus.Preview, run + note);

    public static readonly BlockKind Shows = Kind("show-screen", "show or hide a screen", "screens.show(name, seconds) and screens.hide(name)", "ui.hud",
        "A window needs ui.window. A page of the + menu is always there, so no rule shows it.",
        "Showing a window was run in a game by the owner (2026-12-29); hiding one, and a piece of the HUD for some seconds, in Longshot's fake game only. ");
    public static readonly BlockKind Pressed = Kind("screen-button", "a button of a screen is pressed", "screens.pressed.on(fn)", "ui.window",
        "In a window, or on a page of the + menu. B closes a window without a button.", "A window's button was run in a game by the owner (2026-12-29); a page's in Longshot's fake game only. ");
    public static readonly BlockKind IsShown = Kind("screen-is", "a screen is shown", "screens.isShown(name)", "ui.hud", "Read when the rule runs.");

    public static readonly BlockKind ShowsTaken = Kind("show-taken", "show what is taken from Link", "screens.took(item, taken, left)", "ui.hud",
        $"The screens whose \"Shown\" is \"{OwnScreens.ByTakingWords}\" open over Link, one thing after another, as soon as he is in play. What he did not have is not shown.");

    public static readonly BlockKind ShowsGiven = Kind("show-given", "show what is given to Link", "screens.gave(item, given, has)", "ui.hud",
        $"For what the game does not show itself, such as a sword or a mask. The screens whose \"Shown\" is \"{OwnScreens.ByGivingWords}\" open over Link once he has it, one thing after another.");

    /// <summary>What the action does with the screen: its change, and its words.</summary>
    public static readonly (string Op, string Words)[] Ways = [("", "show it"), ("hide", "hide it")];

    /// <summary>The words of the condition's two comparisons.</summary>
    public static string AskWords(string op) => op == "false" ? "is not shown" : "is shown";
}

public sealed partial record BlockProject
{
    /// <summary>The mod's own screens by their names, looked at only when a rule names one. Null when they cannot be read, and then nothing is said of them.</summary>
    public Lazy<IReadOnlyDictionary<string, OwnScreen>?>? Screens { get; init; }

    /// <summary>What shows the mod's own items on a screen (<see cref="OwnScreens.ItemFaces"/>), looked at only for a screen that shows what was taken or given.</summary>
    public Lazy<Dictionary<string, (string From, bool Icon)>>? ItemFaces { get; init; }
}

/// <summary>The mod's own screens in blocks: showing and hiding one, whether one is there, and its buttons.</summary>
public static partial class Blocks
{
    const string MakeScreen = "Right click in FileSystem, Create New, Screen... makes one, or pick one from the list.";

    /// <summary>What is wrong with a screen's name in a box, or null.</summary>
    static string? ScreenNameProblem(string name) => name.Length == 0 ? "name the screen: pick one from the list." : OwnScreens.IsName(name) ? null : $"{OwnScreens.NameRule}, not {name}.";

    static IEnumerable<string> ScreenProblems(BlockAction action)
    {
        var problems = new List<string>();
        if (ScreenNameProblem(action.Name.Trim()) is { } unnamed) problems.Add(unnamed);
        if (!ScreenBlocks.Ways.Any(way => way.Op == action.Op)) problems.Add("choose to show or to hide the screen.");
        if (action.Op == "" && action.Number.Trim().Length > 0) CheckNumber(problems, "the seconds", action.Number, 0.1, LongestWait);
        return problems;
    }

    /// <summary>Whether a change can take something from Link that a screen can show: an item, or rupees.</summary>
    public static bool CanShowTaken(BlockAction action) => action.Kind == "take-item" || action is { Kind: "link", Name: "rupees", Op: "sub" or "set" };

    /// <summary>Whether an action has what it takes shown.</summary>
    public static bool ShowsTaken(BlockAction action) => action.Show == true && CanShowTaken(action);

    static string ScreenPhrase(BlockAction action) => action.Op == "hide" ? $"hide the screen {action.Name.Trim()}"
        : $"show the screen {action.Name.Trim()}" + (action.Number.Trim().Length > 0 ? $" for {action.Number.Trim()} seconds" : "");

    static string ScreenCode(BlockAction action) => action.Op == "hide" ? $"screens.hide({NameCode(action.Name)});"
        : $"screens.show({NameCode(action.Name)}{(action.Number.Trim().Length > 0 ? ", " + Number(action.Number) : "")});";

    /// <summary>
    /// What a rule has to be told about the screens it names: one the mod has not got, one that no rule can show, and a button
    /// that its screen has not got. The rule is made all the same, since the screen may still be made.
    /// </summary>
    /// <param name="screens">The project's, looked at only for a rule that names one.</param>
    public static List<string> ScreenNotes(BlockRow row, IReadOnlyList<BlockRow> rows, Func<IReadOnlyDictionary<string, OwnScreen>?> screens)
    {
        IReadOnlyDictionary<string, OwnScreen>? known = null;
        bool looked = false;
        var notes = new List<string>();

        if (row.When.Kind == "screen-button")
        {
            var tests = Tests(row.And).ToList();
            var on = Named(row.When.Arg, "so this rule never runs");
            foreach (var test in tests.Where(test => test.Subject == "screen:name")) Named(test.Value, "so none of its buttons is ever pressed");
            if (on is not null && !OwnScreens.CanPress(on)) notes.Add($"the player cannot get to a button of {on.Name}, which is no window and no page, so this rule never runs.");
            else if (on is not null && !OwnScreens.ButtonsOf(on).Any()) notes.Add($"the screen {on.Name} has no button, so this rule never runs. Add a Button to its scene.");
            else
                foreach (string button in tests.Where(test => test.Subject == "button:name").Select(test => test.Value.Trim()).Where(name => name.Length > 0 && InputOf(name) is null).Distinct())
                    if (on is not null ? !OwnScreens.ButtonsOf(on).Contains(button) : Known() is { } all && !all.Values.Any(screen => OwnScreens.ButtonsOf(screen).Contains(button)))
                        notes.Add($"{(on is not null ? $"the screen {on.Name}" : "no screen of this mod")} has {(on is not null ? "no" : "a")} button called {button}. Its name is what its node is called in the scene: pick one from the list.");
        }
        foreach (var test in Tests(row.And).Where(test => test.Subject == "screen"))
            foreach (string name in NamesOf(test.Arg)) Shown(name, "so it is never shown", "so it never counts as shown");
        if (row.Then.Any(ShowsTaken) && Known() is { } mine && !mine.Values.Any(screen => screen.ByTaking))
            notes.Add("no screen of this mod shows what is taken from Link, so the player does not see it. Take the tick from \"show it\" and set it again: that makes one.");
        if (row.Then.Any(ShowsGiven) && Known() is { } those && !those.Values.Any(screen => screen.ByGiving))
            notes.Add("no screen of this mod shows what is given to Link, so the player does not see it. Take the tick from \"show it\" and set it again: that makes one.");
        foreach (var action in row.Then)
        {
            if (action.Kind == "screen") Shows(action);
            // (what this rule gives a function to show; what the function names itself is said on its own card)
            if (action is { Kind: "run", Inputs: { } given })
                foreach (var done in DoneThrough(action, rows).Where(done => done.Kind == "screen" && given.Values.Any(value => NamesOf(value).Contains(done.Name)))) Shows(done);
        }
        return [.. notes.Distinct()];

        IReadOnlyDictionary<string, OwnScreen>? Known()
        {
            if (!looked) known = screens();
            looked = true;
            return known;
        }

        OwnScreen? Named(string text, string so)
        {
            string name = text.Trim();
            if (InputOf(name) is not null || ScreenNameProblem(name) is not null || Known() is not { } all) return null;
            if (all.GetValueOrDefault(name) is { } screen) return screen;
            notes.Add($"this mod has no screen called {name}, {so}. {MakeScreen}");
            return null;
        }

        void Shown(string text, string gone, string page)
        {
            if (Named(text, gone) is { } screen && !OwnScreens.CanShow(screen)) notes.Add($"{screen.Name} is a page of the + menu, {page}.");
        }

        void Shows(BlockAction action)
        {
            Shown(action.Name, action.Op == "hide" ? "so nothing is hidden" : "so nothing is shown", "which is there by itself: a rule cannot show or hide it");
            if (action.Op != "hide" && Named(action.Name, "so nothing is shown") is { ByTaking: true } taking)
                notes.Add($"{taking.Name} opens by itself for what a rule takes from Link, and shown here it has nothing new to say. Tick \"show it\" where the rule takes something instead.");
            if (action.Op != "hide" && Named(action.Name, "so nothing is shown") is { ByGiving: true } giving)
                notes.Add($"{giving.Name} opens by itself for what a rule gives to Link, and shown here it has nothing new to say. Tick \"show it\" where the rule gives something instead.");
            // (a rule for when a menu opens, whose piece is there in play alone, seems to do nothing)
            if (action.Op == "hide" || GameDoing.Of(StateOf(row)) is not { } state || InputOf(action.Name.Trim()) is not null) return;
            if (Known()?.GetValueOrDefault(action.Name.Trim()) is { Waits: true } screen && !screen.ThereWhile.Contains(state.Name))
                notes.Add($"{screen.Name} is not there while {state.Words}, so it is seen only later. Tick that under \"There while\" on its topmost node to see it then.");
        }
    }

    /// <summary>What the game is doing when a rule runs, as its trigger or a condition says it; empty when neither does.</summary>
    static string StateOf(BlockRow row) => row.When.Kind == "doing" && row.When.Arg.Trim().Length > 0 ? row.When.Arg.Trim()
        : row.And.FirstOrDefault(test => test is { Subject: "game:doing", Op: "eq" })?.Value.Trim() ?? "";

    /// <summary>The notes of every rule, function and damage rule that is complete, each with the name of its card.</summary>
    static IEnumerable<string> ScreenWarnings(IReadOnlyList<BlockRow> rows, IReadOnlyList<DamageBlock> rules, IEnumerable<int> complete,
        IEnumerable<int> completeRules, BlockProject project)
    {
        if (project.Screens is not { } screens) return [];
        return
        [
            .. complete.SelectMany(i => ScreenNotes(rows[i], rows, () => screens.Value).Select(note => $"{NameOf(rows[i])}: {note}")),
            .. completeRules.SelectMany(j => ActionsOf(rules[j]) is { } then ? ScreenNotes(then, rows, () => screens.Value).Select(note => $"{NameOf(rules[j])}: {note}") : []),
        ];
    }

    // ---- a screen with another name ----

    /// <summary>Whether a rule or a damage rule of the mod names a screen.</summary>
    /// <exception cref="InvalidOperationException">The blocks cannot be read.</exception>
    public static bool NamesScreen(string projectDir, string name) => NamesOne(projectDir, "screen", name);

    /// <summary>Has the mod's blocks say the new names of screens, all at once. Null when none was named.</summary>
    /// <param name="names">The new name of each, by its old one.</param>
    /// <exception cref="InvalidOperationException">The blocks cannot be read, and are left as they are.</exception>
    public static BlocksSync? RenameScreens(string projectDir, IReadOnlyDictionary<string, string> names) => RenameIn(projectDir, "screen", names);
}
