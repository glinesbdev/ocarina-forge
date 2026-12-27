using Godot;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// The Blocks panel's side of the mod's own quests and items. A quest and its step are chosen, never typed: two choices stand in
/// for the boxes the card reads. Items are typed or picked, as the game's are, with the author's own first.
/// </summary>
public partial class BlocksPanel : HSplitContainer
{
    const string QuestTip = "One of this mod's quests. To make one, right click in FileSystem, Create New, Quest...";

    /// <summary>What a card's choice of a step offers.</summary>
    enum StepChoice { Any, MovesTo, IsAt }

    /// <summary>The author's own items as the game's are listed: one that cannot be made is dim, and a rule that names it says why.</summary>
    IEnumerable<(string Name, string Note, bool Dim)> ItemNames()
    {
        var problem = BlockProject.Of(_project).ItemProblem;
        return ItemChoices.Own(_project).Select(name => (name, $"this mod's · {ItemChoices.Shown(null, _project, name)}", problem?.Invoke(name) is not null))
            .Concat(_data.Items.Select(item => (item.Name, item.Note, false)));
    }

    IEnumerable<(string Name, string Note, bool Dim)> QuestNames() => TalkWorld.QuestsOf(_project).OrderBy(quest => quest.Key, StringComparer.Ordinal)
        .Select(quest => (quest.Key, quest.Value.Title + (quest.Value.Finished ? "" : " (not finished)"), !quest.Value.Finished));

    /// <summary>
    /// Puts a choice of a quest, and of its step, in the place of their boxes. The boxes stay, unseen: the card reads them, and
    /// an input that gets another name is written in them.
    /// </summary>
    /// <param name="step">The step's box, or null where none is asked for.</param>
    /// <param name="inputs">What a function's boxes can hold in place of a quest.</param>
    /// <returns>Shows again what the boxes hold.</returns>
    Action PickQuest(LineEdit quest, LineEdit? step, StepChoice kind, Func<IEnumerable<(string Name, string Note, bool Dim)>> inputs, Action commit, Action focus)
    {
        OptionButton Add(string name, string tip, LineEdit box)
        {
            var pick = new OptionButton
            {
                Name = name, TooltipText = tip, FitToLongestItem = false, ClipText = true, SizeFlagsHorizontal = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(ForgeUi.Px(90), 0),
            };
            box.Visible = false;
            box.AddSibling(pick);
            pick.FocusEntered += focus;
            return pick;
        }
        var quests = Add("Quest", QuestTip, quest);
        var steps = step is null ? null : Add("Step", kind == StepChoice.MovesTo ? "The step it goes to, or its end. The steps between are passed." : "One of the quest's steps, in their order.", step);
        IReadOnlyList<string> questValues = [], stepValues = [];

        static IReadOnlyList<string> Fill(OptionButton pick, List<(string Shown, string Value)> offers, string held, string none)
        {
            if (offers.All(offer => offer.Value != held)) offers.Insert(0, (held.Length == 0 ? none : $"{held} (gone)", held));
            pick.Clear();
            foreach (var (shown, _) in offers) pick.AddItem(shown);
            pick.Selected = offers.FindIndex(offer => offer.Value == held);
            return [.. offers.Select(offer => offer.Value)];
        }

        List<(string Shown, string Value)> StepsOf(string id)
        {
            var known = Blocks.InputOf(id) is null ? TalkWorld.QuestsOf(_project).GetValueOrDefault(id)?.Steps ?? [] : [];
            return
            [
                .. kind == StepChoice.Any ? [(id.Length == 0 ? "any step, or its end" : "any step, or the end", "")] : Array.Empty<(string, string)>(),
                .. known.Select((name, i) => ($"{i + 1}: {name}", name)),
                .. kind == StepChoice.IsAt ? Array.Empty<(string, string)>() : [("Done: the quest is over", OwnQuests.Done)],
            ];
        }

        void Show()
        {
            string held = quest.Text.Trim();
            var offers = new List<(string, string)>();
            if (kind == StepChoice.Any) offers.Add(("any quest", ""));
            offers.AddRange(inputs().Select(input => ($"{input.Name}: {input.Note}", input.Name)));
            offers.AddRange(QuestNames().Select(item => ($"{item.Name}: {item.Note}", item.Name)));
            questValues = Fill(quests, offers, held, offers.Count == 0 ? "The mod has no quest yet" : "Choose the quest");
            if (steps is not null) stepValues = Fill(steps, StepsOf(held), step!.Text.Trim(), "Choose the step");
        }

        quests.ItemSelected += chosen => Try(() =>
        {
            quest.Text = questValues[(int)chosen];
            // (another quest has other steps)
            if (step is not null && StepsOf(quest.Text) is var there && there.All(offer => offer.Value != step.Text.Trim()))
                step.Text = kind == StepChoice.MovesTo && there.Count > 0 ? there[0].Value : "";
            Show();
            commit();
        });
        if (steps is not null) steps.ItemSelected += chosen => Try(() => { step!.Text = stepValues[(int)chosen]; Show(); commit(); });
        // (a quest made or changed while the card is open is offered at once)
        quests.GetPopup().AboutToPopup += Show;
        if (steps is not null) steps.GetPopup().AboutToPopup += Show;
        Show();
        return Show;
    }
}
