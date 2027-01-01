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
    readonly string? _nobody;

    public OwnTalkCards(OwnTalk talk)
    {
        _talk = talk;
        Cards = Chain(talk.Steps, new TalkSlot(0), "The conversation ends", CardKind.End);
    }

    /// <summary>The steps put into a conversation of the game's at one place.</summary>
    /// <param name="after">What the card at their end says.</param>
    /// <param name="nobody">Who says a line that names nobody, where it is not whoever speaks there.</param>
    public OwnTalkCards(OwnTalk talk, TalkStep yours, string after, string? nobody = null)
    {
        _talk = talk;
        _nobody = nobody;
        Cards = Chain(yours.Then ??= [], new TalkSlot(yours.Id, 0), after, CardKind.Join);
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
    internal static bool GoesOn(List<TalkStep> steps) => steps.Count == 0
        || !steps[^1].Leaves && (steps[^1].Lanes.Count == 0 || steps[^1].Lanes.Any(lane => GoesOn(lane.Steps)));

    DialogCard Card(TalkStep step)
    {
        string? by = step.Speaker is { Length: > 0 } speaker ? speaker : _nobody;
        var (kind, title, text) = step.Do switch
        {
            TalkDo.Say => (CardKind.Say, by is not null ? $"{by} says" : "Says", OwnTalkCheck.Wrapped(step.Text ?? "")),
            TalkDo.Ask => (CardKind.Ask, by is not null ? $"{by} asks" : "Asks", OwnTalkCheck.Wrapped(step.Text ?? "")),
            TalkDo.Balloon => (CardKind.Balloon, "Text balloon", step.Text ?? ""),
            TalkDo.If => (CardKind.CheckFlag, Sentence(Question(step)), ""),
            TalkDo.Once => (CardKind.Switch, "The first time, or after that", ""),
            TalkDo.Set => (CardKind.SetFlag, "Sets a flag", Sets(step)),
            TalkDo.Rupees => (CardKind.Action, step.Rupees < 0 ? "Takes rupees" : "Gives rupees", RupeeWords(Math.Abs((long)(step.Rupees ?? 0)))),
            TalkDo.Give => (CardKind.Action, "Gives an item", step.Item is { Length: > 0 } item ? Blocks.ItemWords(item) : "(no item yet)"),
            TalkDo.Quest => (CardKind.Action, "Moves a quest on", Moved(step)),
            TalkDo.Cutscene => (CardKind.Action, "Ends, and plays a cutscene", step.Cutscene is { Length: > 0 } scene ? scene : "(no cutscene yet)"),
            TalkDo.Goto when step.At is { } at => (CardKind.Goto, "Goes on at a step of the game's", at.Length > 0 ? at : "(no step yet)"),
            TalkDo.Goto => (CardKind.Goto, "Goes on at another step", step.To is { } to && _talk.Find(to) is not null ? Name(_talk, to) : "(no step yet)"),
            _ => (CardKind.End, "The conversation ends", ""),
        };
        return new DialogCard { Kind = kind, Step = step.Id, Name = title, Title = title, Text = text, Flag = step.Flag ?? "", Target = step.Do == TalkDo.Goto ? text : "" };
    }

    static string Moved(TalkStep step) => step.Quest is { Length: > 0 } quest ? $"{quest} → {(step.Step is { Length: > 0 } to ? to : "done")}" : "(no quest yet)";

    static string Sets(TalkStep step) => $"{(step.Flag is { Length: > 0 } flag ? flag : "(no flag yet)")} → "
        + (step.Number is not { } number ? step.Off ? "off" : "on" : !step.Add ? number.ToString() : number < 0 ? $"{-(long)number} less" : $"{number} more");

    public static string RupeeWords(long count) => count == 1 ? "1 rupee" : $"{count} rupees";

    static string Sentence(string text) => char.ToUpperInvariant(text[0]) + text[1..];

    /// <summary>What a step that goes one way or another asks, in words.</summary>
    static string Question(TalkStep step) => step.By switch
    {
        TalkBy.Quest => $"is {Asked(step)}?",
        TalkBy.Hour => $"is it {Hours(step)}?",
        TalkBy.Number => $"is {(step.Flag is { Length: > 0 } flag ? flag : "a number")} {step.Than switch { TalkThan.Less => "less than ", TalkThan.More => "more than ", _ => "" }}{step.Number}?",
        TalkBy.Rupees => $"has Link {RupeeWords(step.Rupees!.Value)}?",
        TalkBy.Item => $"has Link {(step.Item is { Length: > 0 } item ? Blocks.ItemWords(item) : "an item")} in his bag?",
        TalkBy.Age => "is Link a child?",
        _ => step.Flag is { Length: > 0 } flag ? $"is {flag} on?" : "is a flag on?",
    };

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
        var all = talk.All().Where(step => step.Do != TalkDo.Yours).ToList();
        int at = all.FindIndex(step => step.Id == id);
        if (at < 0) return "a step that is gone";
        var step = all[at];
        string text = step.Do switch
        {
            TalkDo.Say or TalkDo.Ask or TalkDo.Balloon => (step.Text ?? "").Replace('\n', ' ').Trim(),
            TalkDo.If => Question(step),
            TalkDo.Once => "the first time, or after that",
            TalkDo.Set => step.Number is null ? $"{step.Flag} {(step.Off ? "off" : "on")}" : Sets(step),
            TalkDo.Rupees => $"{(step.Rupees < 0 ? "takes" : "gives")} {RupeeWords(Math.Abs((long)(step.Rupees ?? 0)))}",
            TalkDo.Give => Blocks.ItemWords(step.Item ?? ""),
            TalkDo.Quest => Moved(step),
            TalkDo.Cutscene => step.Cutscene ?? "",
            TalkDo.Goto => "goes on elsewhere",
            _ => "ends",
        };
        return $"{at + 1}: {(text.Length > 40 ? text[..40].TrimEnd() + "..." : text)}";
    }
}
