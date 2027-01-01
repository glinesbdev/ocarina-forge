using System.Globalization;
using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>What a value of one of the game's steps is for an author, which says what field it gets.</summary>
public enum StepValueKind
{
    /// <summary>A text or a name of the game's.</summary>
    Text,
    /// <summary>A whole number.</summary>
    Whole,
    /// <summary>A number with a fraction.</summary>
    Fraction,
    /// <summary>Yes or no.</summary>
    YesNo,
    /// <summary>A time the step counts in frames, 30 a second. Below 0 it has a meaning of its own.</summary>
    Seconds,
    /// <summary>An on/off flag.</summary>
    Flag,
    /// <summary>A flag that holds a number.</summary>
    NumberFlag,
    /// <summary>What an on/off flag is turned to.</summary>
    OnOff,
    Item,
    Animation,
    /// <summary>A full hour of the game's day.</summary>
    Hour,
    /// <summary>A patch cannot change it.</summary>
    Fixed,
}

/// <param name="Name">What the game calls it.</param>
/// <param name="Words">What it is, for an author.</param>
/// <param name="Game">The value the game has.</param>
/// <param name="Main">It is what the step is about. The others are shown folded.</param>
/// <param name="Why">Why it cannot be changed, or null.</param>
public sealed record StepValue(string Name, string Words, StepValueKind Kind, object Game, bool Main, string? Why = null)
{
    /// <summary>It is an item that Link then holds up, which the game knows by what he holds (<see cref="HandedItems"/>).</summary>
    public bool Handed { get; init; }
}

/// <summary>
/// The values of a step of the game's in an author's words. Which value means what follows from its name, its type and what the step
/// does, so that it holds for every conversation.
/// </summary>
public static class GameStepValues
{
    /// <summary>The steps count their time in these a second, whatever the game draws.</summary>
    public const int Frames = 30;

    /// <summary>What the step at a place has, what it is about first. None for a step without values.</summary>
    public static List<StepValue> Of(Flowchart chart, int step)
    {
        if (step < 0 || step >= chart.Events.Count || FlowPatching.ValuesOf(chart.Events[step]) is not { } all) return [];
        string does = Does(chart.Events[step]);
        return [.. all.DistinctBy(value => value.Name).Select(value => Known(does, value)).OrderBy(value => !value.Main)];
    }

    /// <summary>What a step does or asks, as the game calls it.</summary>
    static string Does(FlowEvent item) => item switch
    {
        ActionEvent step => step.Action, SwitchEvent step => step.Query, SubFlowEvent step => $"{step.Flowchart}/{step.Entry}", SubFlowSwitchEvent step => $"{step.Flowchart}/{step.Entry}", _ => "",
    };

    static bool Has(string text, string part) => text.Contains(part, StringComparison.Ordinal);

    static StepValue Known(string does, FlowParameter value)
    {
        var (name, held) = (value.Name, value.Value);
        StepValue Main(StepValueKind kind, string words) => new(name, words, kind, held, true);
        StepValue Other(StepValueKind kind, string? words = null) => new(name, words ?? Plain(name), kind, held, false);
        StepValue Fixed(string why) => new(name, Plain(name), StepValueKind.Fixed, held, false, why);

        if (held is FlowArgument) return Fixed("It comes from what starts these steps, which gives another value each time.");
        if (held is FlowActorReference) return Fixed("It is one of the conversation's characters or things, which a patch cannot change.");
        if (held is not (bool or int or float or string)) return Fixed("It is a list of numbers, which a patch cannot change.");
        if (name is "MessageId" or "MessageID" || name.StartsWith("ChoiceLabel", StringComparison.Ordinal)) return Fixed("It names a text of the game's. Change the text itself above.");
        if (name == "ChoiceNumber") return Fixed("The step after it has a way for each answer. To ask something else, put a question of your own before it.");

        // (the two that end in "InBottle" show a bottle, and what is in it)
        bool handed = Has(does, "GetInEvent") && !Has(does, "Bottle") || Has(does, "HandOver_NpcToPlayer");
        bool bag = Has(does, "Pouch") || Has(does, "GetInEvent") || Has(does, "HandOver");
        return (name, held) switch
        {
            ("GameDataName", string) when Has(does, "GameDataBool") => Main(StepValueKind.Flag, "The flag"),
            ("GameDataName", string) when Has(does, "GameDataInt") => Main(StepValueKind.NumberFlag, "The number flag"),
            ("GameDataName", string) => Main(StepValueKind.Text, "What is remembered"),
            ("Value", bool) when Has(does, "SetGameDataBool") => Main(StepValueKind.OnOff, "It is turned"),
            ("Value", int) when Has(does, "AddOrSubGameDataInt") => Main(StepValueKind.Whole, "How much is added"),
            ("Value", int) when Has(does, "SetGameDataInt") => Main(StepValueKind.Whole, "It is set to"),
            ("Value", int) when Has(does, "QueryIsGameDataInt") => Main(StepValueKind.Whole, "It is compared with"),
            ("Value", int) when Has(does, "Rupee") || Has(does, "Ruppe") => Main(StepValueKind.Whole, "Rupees"),
            ("Value", _) => Main(Plainly(held), "The value"),
            ("Frames" or "WaitFrame", int) => Main(StepValueKind.Seconds, "How long it waits, in seconds"),
            ("DisplayFrame", int) => Main(StepValueKind.Seconds, "How long it shows, in seconds"),
            ("MoveTime" or "MoveFrame", int) => Main(StepValueKind.Seconds, "How long it moves, in seconds"),
            ("FadeFrame", int) => Main(StepValueKind.Seconds, "How long it fades, in seconds"),
            (_, int) when name.EndsWith("Frame", StringComparison.Ordinal) && name is not ("OverwriteStartFrame" or "OverwriteEndFrame") || name == "MoveTimeLater" =>
                Other(StepValueKind.Seconds, Plain(name) + ", in seconds"),
            ("ASName" or "ASCommand", string) => Main(StepValueKind.Animation, "The animation"),
            (_, string) when name.EndsWith("ASName", StringComparison.Ordinal) || name.EndsWith("ASCommand", StringComparison.Ordinal) || name is "LinkAS" or "Player_AS" => Other(StepValueKind.Animation),
            ("Actor" or "ActorName", string) when bag => Main(StepValueKind.Item, "The item") with { Handed = handed },
            ("ReveiveItem" or "ReceiveItem" or "ContentName", string) => Main(StepValueKind.Item, "The item") with { Handed = handed },
            ("Num", int) when bag => Main(StepValueKind.Whole, Has(does, "Query") ? "At least so many" : "How many, below 0 to take them"),
            ("StartTime", int) when Has(does, "TimeRange") => Main(StepValueKind.Hour, "From"),
            ("EndTme" or "EndTime", int) when Has(does, "TimeRange") => Main(StepValueKind.Hour, "Until"),
            ("Hour" or "TimeHour", int) => Main(StepValueKind.Hour, "The hour"),
            ("TargetFovy", float or int) => Main(Plainly(held), "How much it sees, in degrees"),
            ("SpeakerActor" or "Speaker", string) => Main(StepValueKind.Text, "Who speaks"),
            ("ArmorName", string) => Main(StepValueKind.Text, "What he has on"),
            ("ChallengeName", string) => Main(StepValueKind.Text, "The quest, as the game calls it"),
            ("StepName", string) => Main(StepValueKind.Text, "The step of the quest"),
            ("EventName", string) => Main(StepValueKind.Text, "The event"),
            ("NextBanc", string) => Main(StepValueKind.Text, "The map he goes to"),
            ("NextStartPos", string) => Main(StepValueKind.Text, "The place he comes to there"),
            ("BGMName" or "BgmName", string) => Main(StepValueKind.Text, "The music"),
            ("SLinkKey", string) => Main(StepValueKind.Text, "The sound"),
            ("ELinkKey" or "ELinkKeyName", string) => Main(StepValueKind.Text, "The effect"),
            _ => Other(Plainly(held)),
        };
    }

    static StepValueKind Plainly(object held) => held switch { bool => StepValueKind.YesNo, int => StepValueKind.Whole, float => StepValueKind.Fraction, _ => StepValueKind.Text };

    /// <summary>A name of the game's as words: <c>IsWaitEnd</c> is "Is wait end".</summary>
    static string Plain(string name) => DialogCards.Pretty(name);

    /// <summary>What a step is about in a few words, for its card. Empty when it has nothing that says it.</summary>
    /// <param name="changed">The author's values for it.</param>
    public static string Short(Flowchart chart, int step, IReadOnlyList<FlowParameter>? changed = null)
    {
        var words = new List<string>();
        foreach (var value in Of(chart, step))
        {
            if (!value.Main) break;
            object held = changed?.FirstOrDefault(one => one.Name == value.Name)?.Value ?? value.Game;
            string text = value.Kind switch
            {
                StepValueKind.Seconds => held is int and < 0 ? "" : $"{Seconds((int)held)} seconds",
                StepValueKind.Item => held is string { Length: > 0 } item ? Blocks.ItemWords(item) : "",
                StepValueKind.Hour => $"{value.Words.ToLowerInvariant()} {held}:00",
                StepValueKind.OnOff => held is true ? "on" : "off",
                StepValueKind.YesNo => held is true ? "yes" : "no",
                StepValueKind.Whole or StepValueKind.Fraction when value.Words == "Rupees" && held is int count => OwnTalkCards.RupeeWords(count),
                StepValueKind.Whole or StepValueKind.Fraction => value.Words.StartsWith("How much it sees", StringComparison.Ordinal) ? "" : Say(held),
                _ => held as string ?? "",
            };
            if (text.Length > 0) words.Add(text);
        }
        return string.Join(", ", words.Take(3));
    }

    /// <summary>A value as it is typed and shown.</summary>
    public static string Say(object held) => held switch
    {
        float number => number.ToString("0.#####", CultureInfo.InvariantCulture), int number => number.ToString(CultureInfo.InvariantCulture), bool on => on ? "yes" : "no", string text => text,
        FlowArgument argument => $"({argument.Name})", FlowActorReference actor => actor.Name, System.Collections.IEnumerable list => string.Join(", ", list.Cast<object>().Select(Say)), _ => "",
    };

    /// <summary>A number of frames in seconds, as it is typed.</summary>
    public static string Seconds(int frames) => (frames / (double)Frames).ToString("0.###", CultureInfo.InvariantCulture);

    /// <summary>What is typed as a value of the same type as the game's, or null with what is wrong.</summary>
    public static object? Typed(StepValue value, string text, out string problem)
    {
        problem = "";
        text = text.Trim();
        switch (value.Kind)
        {
            case StepValueKind.Seconds:
                // (a comma is how some write it)
                if (double.TryParse(text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double seconds) && Math.Abs(seconds) <= 3600) return (int)Math.Round(seconds * Frames);
                problem = $"{value.Words}: type a number, such as 1.5.";
                return null;
            case StepValueKind.Whole or StepValueKind.Hour when value.Game is int:
                if (int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int whole)) return whole;
                problem = $"{value.Words}: type a whole number.";
                return null;
            case StepValueKind.Fraction or StepValueKind.Whole:
                if (float.TryParse(text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out float number) && float.IsFinite(number)) return number;
                problem = $"{value.Words}: type a number.";
                return null;
            default: return text;
        }
    }

    /// <summary>Why a value names nothing there is, or null. Asked of flags and items, which the game looks up.</summary>
    internal static string? Problem(StepValue value, object held, TalkWorld world) => (value.Kind, held) switch
    {
        (_, string text) when text == value.Game as string => null,
        (StepValueKind.Flag or StepValueKind.NumberFlag, string flag) =>
            OwnTalkCheck.FlagProblem(new TalkStep { Do = TalkDo.If, Flag = flag, Number = value.Kind == StepValueKind.NumberFlag ? 0 : null }, world, inside: true),
        (StepValueKind.Item, string item) when world.Items is { } items && items.ContainsKey((string)value.Game) && !items.ContainsKey(item) => $"The game has no item {item} that Link can carry.",
        (StepValueKind.Item, string item) when value.Handed && world.Items?.GetValueOrDefault(item) is { Held: null } => OwnTalkCheck.NeverHeld(item),
        _ => null,
    };

    /// <summary>The names of animations that fit a value, those this conversation has for the same character first.</summary>
    public static List<string> Animations(Flowchart chart, int step)
    {
        int who = chart.Events[step] is ActionEvent action ? action.Actor : -1;
        var mine = new SortedSet<string>(StringComparer.Ordinal);
        var others = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var item in chart.Events)
            foreach (var value in FlowPatching.ValuesOf(item) ?? [])
                if (value.Value is string { Length: > 0 } name && (value.Name.EndsWith("ASName", StringComparison.Ordinal) || value.Name.EndsWith("ASCommand", StringComparison.Ordinal)))
                    (item is ActionEvent its && its.Actor == who ? mine : others).Add(name);
        return [.. mine, .. others.Where(name => !mine.Contains(name))];
    }
}
