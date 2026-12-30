namespace OcarinaForge.Project;

/// <summary>
/// What the game is doing, always one of five: when a screen is there, what a node of one waits for, and a condition and a
/// trigger of Blocks. Longshot tells a menu from play, and has one word for all that takes Link out of the player's hands: a
/// conversation and a cutscene are the same to it.
/// </summary>
public static class GameDoing
{
    public const string Play = "play", Menu = "menu", Scene = "scene", Loading = "loading", Title = "title";

    /// <param name="Name">How a rule, a screen's list and the scripts have it.</param>
    /// <param name="Words">What is so then: "a menu is open".</param>
    /// <param name="Begins">What happens as it begins: "a menu opens".</param>
    /// <param name="Mode">The names of Longshot's <c>GameMode</c> it is.</param>
    public sealed record Doing(string Name, string Words, string Begins, string Mode);

    /// <summary>All of them, in the order the lists show them. A scene keeps the ones a screen is there in as bits of a number, in this order.</summary>
    public static readonly IReadOnlyList<Doing> All =
    [
        new(Play, "Link is in play", "Link is in play again", "play"),
        new(Menu, "a menu is open", "a menu opens", "paused"),
        new(Scene, "a conversation or a cutscene goes on", "a conversation or a cutscene begins", "movie"),
        new(Loading, "the game loads", "the game begins to load", "loading"),
        new(Title, "the title screen is there", "the title screen comes", "title"),
    ];

    public static Doing? Of(string name) => All.FirstOrDefault(item => item.Name == name);
    public static bool Is(string name) => Of(name) is not null;

    /// <summary>Those a number has the bits of, as a scene keeps them, and the number with all.</summary>
    public static List<string> From(int bits) => [.. All.Where((_, at) => (bits & 1 << at) != 0).Select(item => item.Name)];
    public static readonly int Every = (1 << All.Count) - 1;

    /// <summary>The code that asks for some of them: <c>doing() === "play"</c>.</summary>
    public static string Test(IReadOnlyList<string> names) =>
        names.Count == 0 ? "false" : names is [var one] ? $"doing() === \"{one}\"" : $"[{string.Join(", ", names.Select(name => $"\"{name}\""))}].includes(doing())";

    /// <summary>The names, for a sentence that says which there are.</summary>
    public static readonly string Names = string.Join(", ", All.SkipLast(1).Select(item => item.Name)) + " or " + All[^1].Name;

    /// <summary>
    /// The script's function that tells it, from <c>state</c> of <c>longshot/game</c>.
    /// </summary>
    /// <param name="cutscenes">The mod has cutscenes of its own, which the game plays on through: its <c>cutscenes</c> tells of them.</param>
    public static List<string> Code(bool cutscenes) =>
    [
        "// What the game is doing. A conversation and a cutscene are one to Longshot" + (cutscenes ? ", and this mod's own cutscenes count as one too." : "."),
        $"function doing(): {string.Join(" | ", All.Select(item => $"\"{item.Name}\""))} {{",
        "  const { mode, loading } = state();",
        "  if (loading || mode === \"loading\") return \"loading\";",
        "  if (mode === \"title\") return \"title\";",
        $"  if (mode === \"movie\"{(cutscenes ? " || cutscenes.playing()" : "")}) return \"scene\";",
        "  return mode === \"paused\" ? \"menu\" : \"play\";",
        "}",
        "",
    ];
}
