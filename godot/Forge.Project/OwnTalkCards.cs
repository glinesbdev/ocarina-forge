namespace OcarinaForge.Project;

/// <summary>A place in an own conversation a new step can go to, as <see cref="OwnTalk.Insert"/> takes it.</summary>
/// <param name="After">The step it goes behind, or 0 for the start of the conversation.</param>
/// <param name="Lane">The way of that step it goes to the start of, or -1 for behind the step.</param>
public sealed record TalkSlot(int After, int Lane = -1);

/// <summary>
/// An own conversation as the cards the Forge tab draws a game's with (<see cref="DialogCard"/>): each step one, with the
/// step's number, and at the end of each list one that says how it goes on. Before every card there is a place for a new step.
/// </summary>
public sealed class OwnTalkCards
{
    readonly Dictionary<DialogCard, TalkSlot> _slots = [];
    readonly OwnTalk _talk;

    public OwnTalkCards(OwnTalk talk)
    {
        _talk = talk;
        Cards = Chain(talk.Steps, new TalkSlot(0), "The conversation ends", CardKind.End);
    }

    public List<DialogCard> Cards { get; }

    /// <summary>Where a step put before a card goes.</summary>
    public IReadOnlyDictionary<DialogCard, TalkSlot> Slots => _slots;

    List<DialogCard> Chain(List<TalkStep> steps, TalkSlot slot, string end, CardKind ending)
    {
        var cards = new List<DialogCard>();
        foreach (var step in steps)
        {
            var card = Card(step);
            _slots[card] = slot;
            cards.Add(card);
            for (int i = 0; i < step.Lanes.Count; i++)
                card.Lanes.Add(new(step.Lanes[i].Label is { Length: > 0 } label ? label : "(no answer yet)",
                    Chain(step.Lanes[i].Steps, new TalkSlot(step.Id, i), "Goes on below", CardKind.Join)));
            slot = new TalkSlot(step.Id);
        }
        if (!GoesOn(steps)) return cards;
        var last = new DialogCard { Kind = ending, Title = end };
        _slots[last] = slot;
        cards.Add(last);
        return cards;
    }

    /// <summary>Whether something behind a list of steps is ever come to.</summary>
    static bool GoesOn(List<TalkStep> steps) => steps.Count == 0
        || !steps[^1].Leaves && (steps[^1].Lanes.Count == 0 || steps[^1].Lanes.Any(lane => GoesOn(lane.Steps)));

    DialogCard Card(TalkStep step)
    {
        var (kind, title, text) = step.Do switch
        {
            TalkDo.Say => (CardKind.Say, step.Speaker is { Length: > 0 } who ? $"{who} says" : "Says", OwnTalkCheck.Wrapped(step.Text ?? "")),
            TalkDo.Ask => (CardKind.Ask, step.Speaker is { Length: > 0 } who ? $"{who} asks" : "Asks", OwnTalkCheck.Wrapped(step.Text ?? "")),
            TalkDo.If when step.Quest is not null => (CardKind.CheckFlag, $"Is {Asked(step)}?", ""),
            TalkDo.If when step.ByHour => (CardKind.CheckFlag, $"Is it {Hours(step)}?", ""),
            TalkDo.If => (CardKind.CheckFlag, step.Flag is { Length: > 0 } flag ? $"Is {flag} on?" : "Is a flag on?", ""),
            TalkDo.Once => (CardKind.Switch, "The first time, or after that", ""),
            TalkDo.Set => (CardKind.SetFlag, "Sets a flag", $"{(step.Flag is { Length: > 0 } flag ? flag : "(no flag yet)")} → {(step.Off ? "off" : "on")}"),
            TalkDo.Give => (CardKind.Action, "Gives an item", step.Item is { Length: > 0 } item ? Blocks.ItemWords(item) : "(no item yet)"),
            TalkDo.Quest => (CardKind.Action, "Moves a quest on", Moved(step)),
            TalkDo.Cutscene => (CardKind.Action, "Ends, and plays a cutscene", step.Cutscene is { Length: > 0 } scene ? scene : "(no cutscene yet)"),
            TalkDo.Goto => (CardKind.Goto, "Goes on at another step", step.To is { } to && _talk.Find(to) is not null ? Name(_talk, to) : "(no step yet)"),
            _ => (CardKind.End, "The conversation ends", ""),
        };
        return new DialogCard { Kind = kind, Step = step.Id, Name = title, Title = title, Text = text, Flag = step.Flag ?? "", Target = step.Do == TalkDo.Goto ? text : "" };
    }

    static string Moved(TalkStep step) => step.Quest is { Length: > 0 } quest ? $"{quest} → {(step.Step is { Length: > 0 } to ? to : "done")}" : "(no quest yet)";

    static string Hours(TalkStep step) => $"between {Hour(step.From)} and {Hour(step.Until)}";
    static string Hour(int? hour) => hour is { } at ? $"{at}:00" : "(no hour yet)";

    static string Asked(TalkStep step) => step.Quest is not { Length: > 0 } quest ? "a quest at a step" : step.When switch
    {
        QuestWhen.NotStarted => $"{quest} not begun",
        QuestWhen.Done => $"{quest} done",
        var at => $"{quest} {at.ToString().ToLowerInvariant()} {(step.Step is { Length: > 0 } to ? to : "(no step yet)")}",
    };

    /// <summary>A step by its place in the conversation and its first words, for a list to choose one in.</summary>
    public static string Name(OwnTalk talk, int id)
    {
        var all = talk.All().ToList();
        int at = all.FindIndex(step => step.Id == id);
        if (at < 0) return "a step that is gone";
        var step = all[at];
        string text = step.Do switch
        {
            TalkDo.Say or TalkDo.Ask => (step.Text ?? "").Replace('\n', ' ').Trim(),
            TalkDo.If when step.Quest is not null => $"is {Asked(step)}?",
            TalkDo.If when step.ByHour => $"is it {Hours(step)}?",
            TalkDo.If => $"is {step.Flag} on?",
            TalkDo.Once => "the first time, or after that",
            TalkDo.Set => $"{step.Flag} {(step.Off ? "off" : "on")}",
            TalkDo.Give => Blocks.ItemWords(step.Item ?? ""),
            TalkDo.Quest => Moved(step),
            TalkDo.Cutscene => step.Cutscene ?? "",
            TalkDo.Goto => "goes on elsewhere",
            _ => "ends",
        };
        return $"{at + 1}: {(text.Length > 40 ? text[..40].TrimEnd() + "..." : text)}";
    }
}
