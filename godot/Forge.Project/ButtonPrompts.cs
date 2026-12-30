using System.Security.Cryptography;
using System.Text;
using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>
/// The blocks of a prompt at one of the action buttons, as the game has Talk and Check there, with a word of the author's own.
/// A class of their own because the catalogs (<see cref="Blocks"/>, <see cref="BlockEvents"/>) are made from them.
/// </summary>
public static class ButtonPrompts
{
    public const string Kind = "prompt", Pressed = "prompt-pressed";

    /// <summary>The button of a new prompt: A is what the game's own prompts use, and B draws the sword.</summary>
    public const string UsualButton = "Y";

    /// <summary>The longest word: the game's own are a word or two, and its ring has room for no more.</summary>
    public const int LongestWord = 20;

    /// <summary>The message file the ring's words are in.</summary>
    public const string File = "LayoutMsg/DoCommand_00.msbt";

    public static readonly string[] Buttons = ["A", "B", "X", "Y"];

    public static readonly (string Op, string Words)[] Ways = [("", "show it"), ("hide", "hide it")];

    public static readonly BlockKind Shows = new(Kind, "show a prompt at a button", "showActionPrompt(button, command) of longshot/ui, and pad.intercept() of longshot/input", "ui.hud, input.write", BlockStatus.Preview,
        "Run in Longshot's fake game, not in a game yet. It is where the game shows Talk and Check, in play only. The button is the prompt's while it is there, so Link does not use what he has on it.");

    public static readonly BlockKind Presses = new(Pressed, "the button of a prompt is pressed", "pad.intercept() of longshot/input, while showActionPrompt() of longshot/ui shows it", "input.write", BlockStatus.Preview,
        "Run in Longshot's fake game, not in a game yet. Once for each press; the prompt stays until a rule hides it.");

    public static readonly (string Kind, string Words, BlockKind Block)[] ActionKinds = [(Kind, Shows.Title, Shows)];

    public static string? WordProblem(string word) => word.Length == 0 ? "write the word of the prompt, such as Read: another rule waits for its button, or hides it, by that word."
        : word.Length > LongestWord ? $"a prompt's word has at most {LongestWord} letters."
        : word.Any(c => char.IsControl(c) || c is '{' or '}') ? "a prompt's word has no braces in it." : null;

    /// <summary>What the message file knows a word by, before the mod's own id: letters and digits, whatever the word is written in.</summary>
    public static string LabelOf(string word) => "Forge_" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(word)))[..10];

    /// <summary>The whole label, as the generated script makes it of the mod's id (<c>promptLabel</c>): two mods may have one word.</summary>
    public static string LabelOf(string word, string modId) => (LabelOf(word) + "_" + string.Concat(modId.Select(c => char.IsAsciiLetterOrDigit(c) ? c : '_'))) is var label && label.Length > 63 ? label[..63] : label;
}

public static partial class BlockEvents
{
    /// <summary>The button of a prompt of the rules' own is pressed: the generated script says it, not an event of the game.</summary>
    static BlockEvent PromptPressed() => new(ButtonPrompts.Pressed, ButtonPrompts.Presses.Title, ButtonPrompts.Presses, "prompt", false, "promptPressed((e) => {", "", "", "e.prompt === {0}",
        "When the button of {0} is pressed", "When the button of a prompt is pressed", "any prompt's word",
        "The word of a prompt that a rule shows: pick one from the list. Empty means any of them.", "pressed {prompt:word}", [new("prompt:word", "e.prompt", Module: "")]);
}

public static partial class Blocks
{
    static IEnumerable<string> PromptProblems(BlockAction action)
    {
        if (ButtonPrompts.WordProblem(action.Name.Trim()) is { } word) yield return word;
        if (action.Op is not ("" or "hide")) yield return "choose to show the prompt or to hide it.";
        else if (action.Op.Length == 0 && !ButtonPrompts.Buttons.Contains(action.Which)) yield return "choose the button of the prompt.";
    }

    static string PromptPhrase(BlockAction action) => action.Op == "hide" ? $"hide the prompt {action.Name.Trim()}" : $"show the prompt {action.Name.Trim()} at {action.Which}";

    static string PromptCode(BlockAction action) => action.Op == "hide" ? $"hidePrompt({Quote(action.Name.Trim())});"
        : $"showPrompt({Quote(action.Name.Trim())}, {Quote(action.Which ?? ButtonPrompts.UsualButton)}, {Quote(ButtonPrompts.LabelOf(action.Name.Trim()))});";

    static List<string> PromptHelper(IReadOnlyCollection<string> actions, bool heard) =>
    [
        "// The prompts of the rules, where the game shows Talk and Check: the newest of them, in play only. They go as Link comes to another map.",
        "// The button is the prompt's while it shows, and the game's own again after.",
        "type Prompt = { word: string; button: \"A\" | \"B\" | \"X\" | \"Y\"; label: string };",
        "const prompts: Prompt[] = [], pressedPrompts: string[] = [], promptHeard: Array<(e: { prompt: string }) => void> = [];",
        "let promptOn: Prompt | null = null, promptRing: ReturnType<typeof showActionPrompt> | null = null, promptFilter: ReturnType<typeof pad.intercept> | null = null;",
        "function promptShows() {",
        "  const next = state().mode === \"play\" ? prompts[prompts.length - 1] ?? null : null;",
        "  if (next === promptOn) return;",
        "  promptFilter?.off();",
        "  promptRing?.release();",
        "  promptOn = next; promptFilter = null; promptRing = null;",
        "  if (!next) return;",
        "  try {",
        "    promptRing = showActionPrompt(next.button, `${next.label}_${self.replace(/[^A-Za-z0-9]/g, \"_\")}`.slice(0, 63));",
        "  } catch (err) {",
        "    // (without the prompt the player would not know of the button: it stays the game's)",
        "    log.warn(`The prompt ${next.word} cannot be shown: ${err}`);",
        "    return;",
        "  }",
        "  const button = next.button.toLowerCase() as \"a\" | \"b\" | \"x\" | \"y\";",
        "  // (a button that is held as the prompt comes was not pressed for it)",
        "  let was = true;",
        "  promptFilter = pad.intercept((draft) => {",
        "    const down = draft.buttons[button];",
        "    if (down) draft.buttons[button] = false;",
        "    if (down && !was) pressedPrompts.push(next.word);",
        "    was = down;",
        "  });",
        "}",
        "function dropPrompt(word: string) {",
        "  const at = prompts.findIndex((one) => one.word === word);",
        "  if (at >= 0) prompts.splice(at, 1);",
        "}",
        "mapLoaded.on(() => { prompts.length = 0; });",
        "update.on(() => {",
        "  if (state().mode === \"title\") prompts.length = 0;",
        "  promptShows();",
        "  for (const prompt of pressedPrompts.splice(0)) for (const run of promptHeard) run({ prompt });",
        "});",
        .. actions.Contains(ButtonPrompts.Kind) ? new[]
        {
            "function showPrompt(word: string, button: Prompt[\"button\"], label: string) {",
            "  inPlay(() => {",
            "    // (one that shows already goes on as it is, also when a rule of this frame has just hidden it: the list says what is",
            "    // to show, and what shows follows it only once every rule has run)",
            "    const on = promptOn;",
            "    dropPrompt(word);",
            "    prompts.push(on?.word === word && on.button === button ? on : { word, button, label });",
            "  });",
            "}",
            "function hidePrompt(word: string) {",
            "  inPlay(() => dropPrompt(word));",
            "}",
        } : [],
        .. heard ? new[] { "function promptPressed(run: (e: { prompt: string }) => void) {", "  promptHeard.push(run);", "}" } : [],
        "",
    ];

    /// <summary>The words of the prompts that rules show, which the export has to put among the game's. None when the rules cannot be read.</summary>
    public static List<string> PromptWords(string projectDir)
    {
        if (!System.IO.File.Exists(Path(projectDir))) return [];
        try
        {
            var file = Read(projectDir);
            return [.. file.Rows.SelectMany(row => row.Then).Concat(file.AllRules.SelectMany(rule => rule.AllThen)).Where(action => action.Kind == ButtonPrompts.Kind && action.Op.Length == 0)
                .Select(action => action.Name.Trim()).Where(word => ButtonPrompts.WordProblem(word) is null).Distinct().Order(StringComparer.Ordinal)];
        }
        catch (InvalidOperationException) { return []; }
    }
}

/// <summary>The words of the rules' prompts, in the message file the game's ring of buttons reads its own from.</summary>
sealed class PromptWordsPart : IModPart
{
    public string NeedsContentAs => "The words of your prompts at a button";
    public bool Any(string projectDir) => Blocks.PromptWords(projectDir).Count > 0;

    public void Add(ModBuild mod) => mod.Manifest = ModOverlay.AddContent(mod.Files, mod.Manifest,
        "\n// The words of the prompts that rules in Blocks show at a button.\nimport { text as promptText } from \"longshot/content\";\n\n" + string.Concat(Blocks.PromptWords(mod.ProjectDir).Select(word =>
            $"promptText({{ file: {OwnItemExport.Quote(ButtonPrompts.File)}, label: {OwnItemExport.Quote(ButtonPrompts.LabelOf(word, mod.Manifest.IdOr(mod.Id)))}, text: {OwnItemExport.Said(word)} }});\n")));
}
