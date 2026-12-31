using Godot;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>The Blocks panel's side of the prompts at a button.</summary>
public partial class BlocksPanel : HSplitContainer
{
    /// <summary>The words of the prompts the rules show, so that another rule can wait for one or hide it.</summary>
    IEnumerable<(string Name, string Note, bool Dim)> PromptWords() => _rows.SelectMany(row => row.Then).Concat(_rules.SelectMany(rule => rule.AllThen))
        .Where(action => action.Kind == ButtonPrompts.Kind && action.Op != "hide" && action.Name.Trim().Length > 0).GroupBy(action => action.Name.Trim(), StringComparer.Ordinal)
        .OrderBy(group => group.Key, StringComparer.OrdinalIgnoreCase).Select(group => (group.Key, "at " + string.Join(", ", group.Select(action => action.Which).Distinct()), false));

    /// <summary>Makes the choice of a prompt's button. One that is hidden has only its word.</summary>
    void AddPrompt(ActionView item, BlockAction action, ActionHost host)
    {
        item.Text.Visible = false;
        FlagSuggest.AttachNames(item.Name, "PromptList", PromptWords, () => Try(host.Commit));
        if (action.Op == "hide") return;
        item.Targets = [.. ButtonPrompts.Buttons.Union([action.Which ?? ButtonPrompts.UsualButton])];
        item.Which = Choice(item.Targets.Select(button => "at " + button), Array.IndexOf(item.Targets, action.Which ?? ButtonPrompts.UsualButton),
            "The button by its name on a Switch controller; the player sees the one that is there on theirs. While the prompt shows, the game does not get that button: "
            + "at A Link does not talk, open or roll, at B he does not draw his sword, and at X and Y he does not use the item there.");
        item.Which.Name = "PromptAt";
    }

    /// <summary>A prompt's action as its boxes say. The button of one that is hidden is kept, for when it is shown again.</summary>
    static BlockAction ReadPrompt(ActionView item, BlockAction old) => old with
    {
        Name = item.Name.Text.Trim(), Op = WayOf(item, old.Kind), Which = item.Which is { } which ? item.Targets[Math.Clamp(which.Selected, 0, item.Targets.Length - 1)] : old.Which,
    };

    string? UnknownPrompt(string word) => word.Trim().Length == 0 || PromptWords().Any(prompt => prompt.Name == word.Trim()) ? null
        : $"Note: no rule shows a prompt with the word {word.Trim()}. Pick one from the list, or show it with \"{ButtonPrompts.Shows.Title}\".";
}
