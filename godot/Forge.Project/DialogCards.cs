using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>What a card of the Dialog tab shows.</summary>
public enum CardKind
{
    /// <summary>A line a character says.</summary>
    Say,
    /// <summary>A line that offers answers.</summary>
    Ask,
    /// <summary>The game sets an on/off flag.</summary>
    SetFlag,
    /// <summary>The game checks an on/off flag. Its lanes are the two answers.</summary>
    CheckFlag,
    /// <summary>Any other question the game asks. Its lanes are the answers.</summary>
    Switch,
    /// <summary>Several things at once. Its lanes run side by side until they meet.</summary>
    Fork,
    Join,
    /// <summary>Plays another entry point, or another flow.</summary>
    Call,
    /// <summary>Hands an answer back to the flow that called this one.</summary>
    Return,
    /// <summary>Something else the game does (a camera, an animation, a sound).</summary>
    Action,
    /// <summary>A speech balloon of Navi's, whose line is in her balloon table.</summary>
    Balloon,
    /// <summary>Several untouched steps that are not lines, shown as one.</summary>
    Folded,
    /// <summary>The conversation goes on at a step shown elsewhere.</summary>
    Goto,
    /// <summary>The conversation ends here.</summary>
    End,
}

/// <summary>One card: a step of the game's flow, or a fold, a link, or an end.</summary>
public sealed class DialogCard
{
    public CardKind Kind { get; init; }

    /// <summary>The step's index in the flow, or -1 for a card that is not one step.</summary>
    public int Step { get; init; } = -1;

    /// <summary>The step's name, which a change is saved under.</summary>
    public string Name { get; init; } = "";

    public string Title { get; init; } = "";

    /// <summary>The game's line, or what the step does in a few words. Empty when there is nothing to say.</summary>
    public string Text { get; init; } = "";

    /// <summary>For a flag card, the flag.</summary>
    public string Flag { get; init; } = "";

    /// <summary>The <c>file:label</c> of the text a card shows, or empty (a balloon of Navi's whose line is not chosen).</summary>
    public string Key { get; init; } = "";

    /// <summary>The project has written its own text over the game's, which <see cref="Text"/> then holds.</summary>
    public bool Replaced { get; init; }

    /// <summary>How many changes the project already has at this step.</summary>
    public int Changes { get; init; }

    /// <summary>For a link, the step it goes on at.</summary>
    public string Target { get; init; } = "";

    /// <summary>Where the conversation goes in each answer, for a question or a fork.</summary>
    public List<DialogLane> Lanes { get; } = [];

    /// <summary>For a fold, the steps it stands for.</summary>
    public List<DialogCard> Hidden { get; } = [];
}

public sealed record DialogLane(string Label, List<DialogCard> Cards);

/// <summary>
/// One entry point of a game conversation as cards: a step after a step, a question split into a lane for each answer.
/// A step that several routes reach is shown the first time, and later routes get a link to it. Nothing here is saved.
/// </summary>
public static class DialogCards
{
    /// <summary>Runs of this many untouched steps that are not lines are folded into one card.</summary>
    public const int FoldFrom = 2;

    /// <param name="text">The game's text of a <c>file:label</c> key, or null.</param>
    /// <param name="edit">The project's changes, only to count them at each step.</param>
    public static List<DialogCard> Build(GameFlow flow, string entry, Func<string, string?> text,
        ConversationEdit? edit = null)
    {
        var chart = flow.Chart;
        var point = chart.EntryPoints.FirstOrDefault(item => item.Name == entry);
        if (point is null) return [];
        var shown = new HashSet<int>();
        var joins = new HashSet<int>();
        return Fold(Chain(point.Event));

        List<DialogCard> Chain(int at)
        {
            var cards = new List<DialogCard>();
            while (true)
            {
                if (at < 0)
                {
                    cards.Add(new DialogCard { Kind = CardKind.End, Title = "The conversation ends" });
                    break;
                }
                if (at >= chart.Events.Count || joins.Contains(at)) break;
                var item = chart.Events[at];
                if (!shown.Add(at))
                {
                    cards.Add(new DialogCard
                    {
                        Kind = CardKind.Goto, Step = at, Name = item.Name, Target = item.Name,
                        Title = "Goes on at " + item.Name,
                    });
                    break;
                }
                switch (item)
                {
                    case ActionEvent step:
                        cards.Add(Action(at, step));
                        at = step.Next;
                        continue;
                    case JoinEvent join:
                        cards.Add(Card(at, CardKind.Join, "Waits for the others"));
                        at = join.Next;
                        continue;
                    case SubFlowEvent call:
                        cards.Add(Card(at, CardKind.Call, "Plays " + Called(call.Flowchart, call.Entry)));
                        at = call.Next;
                        continue;
                    case SubFlowSwitchEvent call:
                        var plays = Card(at, CardKind.Call, "Plays " + Called(call.Flowchart, call.Entry));
                        foreach (var option in call.Cases) plays.Lanes.Add(new($"Answer {option.Value}", Chain(option.Next)));
                        cards.Add(plays);
                        return cards;
                    case SwitchEvent query:
                        cards.Add(Question(at, query));
                        return cards;
                    case ForkEvent fork:
                        var together = Card(at, CardKind.Fork, "Several things at once");
                        if (fork.Join >= 0) joins.Add(fork.Join);
                        for (int i = 0; i < fork.Branches.Count; i++)
                            together.Lanes.Add(new($"At once {i + 1}", Chain(fork.Branches[i])));
                        cards.Add(together);
                        joins.Remove(fork.Join);
                        at = fork.Join;
                        continue;
                    case ReturnEvent:
                        cards.Add(Card(at, CardKind.Return, "Hands an answer back"));
                        return cards;
                    default:
                        cards.Add(Card(at, CardKind.Action, item.Name));
                        return cards;
                }
            }
            return cards;
        }

        DialogCard Card(int at, CardKind kind, string title, string body = "", string flag = "", string key = "",
            bool replaced = false) => new()
        {
            Kind = kind, Step = at, Name = chart.Events[at].Name, Title = title, Text = body, Flag = flag, Key = key,
            Replaced = replaced,
            Changes = (edit?.At(chart.Events[at].Name).Count ?? 0) + (edit?.TextAt(chart.Events[at].Name) is null ? 0 : 1),
        };

        DialogCard Action(int at, ActionEvent step)
        {
            string actor = chart.Actors[step.Actor].Name;
            var written = edit?.TextAt(step.Name);
            if (GameFlow.MessageKey(step) is { } key)
            {
                bool asks = GameFlow.Choices(step.Parameters) > 0;
                // A question's answers are part of its text, so only a line that does not ask can be written over.
                var over = asks ? null : written;
                return Card(at, asks ? CardKind.Ask : CardKind.Say,
                    asks ? "Asks" : step.Action == GameFlow.TextBalloon ? "Text balloon" : "Says",
                    over?.Text ?? text(key) ?? "(the game's text was not found: " + key + ")", key: key, replaced: over is not null);
            }
            if (step.Action == GameFlow.NaviBalloon)
            {
                string shown = written is null ? "(Choose which of her lines this is, on the right.)" : written.Text;
                return Card(at, CardKind.Balloon, "Navi's balloon", shown,
                    key: written is null ? "" : $"{written.File}:{written.Label}", replaced: written is not null);
            }
            if (step.Action == GameFlow.SetFlag && Read(step.Parameters, "GameDataName") is string flag)
            {
                string value = Read(step.Parameters, "Value") is true ? "on" : "off";
                return Card(at, CardKind.SetFlag, "Sets a flag", $"{flag} → {value}", flag);
            }
            return Card(at, CardKind.Action, Pretty(step.Action), actor);
        }

        DialogCard Question(int at, SwitchEvent query)
        {
            bool flag = query.Query == FlowPatching.FlagQuery && Read(query.Parameters, "GameDataName") is string;
            if (flag)
            {
                string name = (string)Read(query.Parameters, "GameDataName")!;
                var card = Card(at, CardKind.CheckFlag, $"Is {name} on?", flag: name);
                foreach (var option in query.Cases)
                    card.Lanes.Add(new(option.Value == 0 ? "Yes, it is on" : "No, it is off", Chain(option.Next)));
                return card;
            }
            var other = Card(at, CardKind.Switch, Pretty(query.Query));
            foreach (var option in query.Cases) other.Lanes.Add(new($"Answer {option.Value}", Chain(option.Next)));
            return other;
        }

        string Called(string flowchart, string to) =>
            flowchart.Length == 0 || flowchart == chart.Name ? to : $"{flowchart} {to}";
    }

    /// <summary>Runs of plain steps become one card each, in every lane.</summary>
    static List<DialogCard> Fold(List<DialogCard> cards)
    {
        var result = new List<DialogCard>();
        var run = new List<DialogCard>();
        foreach (var card in cards)
        {
            foreach (var lane in card.Lanes) lane.Cards.ReplaceWith(Fold(lane.Cards));
            if (card.Kind is CardKind.Action or CardKind.Join && card.Changes == 0) run.Add(card);
            else
            {
                Flush();
                result.Add(card);
            }
        }
        Flush();
        return result;

        void Flush()
        {
            if (run.Count >= FoldFrom)
            {
                var folded = new DialogCard
                {
                    Kind = CardKind.Folded, Step = run[0].Step, Name = run[0].Name,
                    Title = $"{run.Count} game steps",
                };
                folded.Hidden.AddRange(run);
                result.Add(folded);
            }
            else result.AddRange(run);
            run.Clear();
        }
    }

    static void ReplaceWith<T>(this List<T> list, List<T> items)
    {
        list.Clear();
        list.AddRange(items);
    }

    /// <summary>How many cards there are, folded ones counted by what they hold.</summary>
    public static int Count(IEnumerable<DialogCard> cards) => cards.Sum(card =>
        1 + card.Hidden.Count + card.Lanes.Sum(lane => Count(lane.Cards)));

    static object? Read(IReadOnlyList<FlowParameter> parameters, string name) =>
        parameters.FirstOrDefault(parameter => parameter.Name == name)?.Value;

    /// <summary>A call's name as words: <c>EventQueryHaveTalked</c> is "Have talked".</summary>
    public static string Pretty(string call)
    {
        foreach (string prefix in new[] { "EventQuery", "EventTrigger", "EventNode", "Event" })
            if (call.StartsWith(prefix, StringComparison.Ordinal) && call.Length > prefix.Length)
            {
                call = call[prefix.Length..];
                break;
            }
        var words = System.Text.RegularExpressions.Regex.Replace(call.Replace('_', ' '), "(?<=[a-z0-9])(?=[A-Z])", " ");
        return words.Length == 0 ? call : char.ToUpperInvariant(words[0]) + words[1..].ToLowerInvariant();
    }
}
