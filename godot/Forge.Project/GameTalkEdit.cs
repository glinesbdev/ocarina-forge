namespace OcarinaForge.Project;

/// <summary>Where steps of the author's own are in a conversation of the game's, when they happen and what comes after them.</summary>
public sealed class TalkPart
{
    public TalkSpot At { get; init; } = new(TalkAt.Step, "");
    /// <summary>They happen only while the flag has this value. Null: always.</summary>
    public FlagValue? When { get; set; }
    public ConversationThen After { get; set; } = ConversationThen.Before;
}

/// <summary>
/// The changes of one of the game's conversations as a conversation of the author's own, so that one set of cards, fields and
/// checks does for both. Its first steps are the places (<see cref="TalkDo.Yours"/>, numbered below 0), and the author's steps are in
/// them. It reads and writes <c>mod/flows/&lt;flow&gt;.edit.json</c> (<see cref="Conversations"/>).
/// </summary>
public sealed class GameTalkEdit : OwnTalk
{
    readonly Func<ConversationStep, bool> _fits;
    // Texts that the first form of the file had already: they stay there, whatever their length.
    readonly HashSet<string> _held;
    ConversationEdit _edit;

    /// <param name="fits">Whether the first form of the file, and the patch made of it, can do a step's changes in this conversation (<see cref="Plain"/>).</param>
    public GameTalkEdit(ConversationEdit edit, Func<ConversationStep, bool>? fits = null)
    {
        (_edit, _fits) = (edit, fits ?? (_ => true));
        _held = [.. edit.Steps.SelectMany(step => step.Changes).Select(change => change.Say)];
        int next = Every(edit.Talks.SelectMany(item => item.Steps)).Select(step => step.Id).DefaultIfEmpty(0).Max() + 1;
        foreach (var step in edit.Steps)
            foreach (var change in step.Changes)
                Add(new TalkPart { At = new(TalkAt.Step, step.Step), When = change.When, After = change.Then }, Own(change));
        foreach (var item in edit.Talks) Add(new TalkPart { At = item.At, When = item.When, After = item.After }, item.Steps);

        void Add(TalkPart part, List<TalkStep> steps) => Steps.Add(new TalkStep { Id = -Steps.Count - 1, Do = TalkDo.Yours, Part = part, Then = steps });

        List<TalkStep> Own(ConversationChange change)
        {
            var steps = new List<TalkStep>();
            if (change.Say.Trim().Length > 0) steps.Add(new TalkStep { Id = next++, Do = change.Balloon ? TalkDo.Balloon : TalkDo.Say, Text = change.Say });
            foreach (var set in change.Set) steps.Add(new TalkStep { Id = next++, Do = TalkDo.Set, Flag = set.Flag, Off = !set.On });
            return steps;
        }
    }

    GameTalkEdit(GameTalkEdit other)
    {
        (_edit, _fits, _held) = (other._edit, other._fits, other._held);
        Steps = [.. other.Steps.Select(item => new TalkStep
        {
            Id = item.Id, Do = TalkDo.Yours, Part = new TalkPart { At = item.Part!.At, When = item.Part.When, After = item.Part.After }, Then = Copied(item.Then!),
        })];
    }

    public string Flow => _edit.Flow;

    /// <summary>What is changed besides the steps that are put in.</summary>
    public IReadOnlyList<TextChange> Texts { get => _edit.Texts; set => _edit = _edit with { Texts = value }; }
    public IReadOnlyList<OwnWords> Here { get => _edit.Here; set => _edit = _edit with { Here = value }; }
    public IReadOnlyList<ChangedValues> Values { get => _edit.Values; set => _edit = _edit with { Values = value }; }

    /// <summary>Writes one of the game's texts over for the step that shows it, or with null gives it back. It counts wherever the game uses the text.</summary>
    public void Over(string step, TextChange? text) => Texts = Put(Texts, Texts.ToList().FindIndex(item => item.Step == step), text);

    /// <summary>Gives one step texts of its own. Null is the game's, and with nothing else the step has the game's again.</summary>
    public void Say(string step, string? text, IReadOnlyList<string?> answers)
    {
        var own = new OwnWords(step, text, answers.All(answer => answer is null) ? [] : answers);
        int at = Here.ToList().FindIndex(item => item.Step == step);
        Here = Put(Here, at, text is null && own.Answers.Count == 0 ? null : own);
    }

    /// <summary>Gives a step another value, or with null the game's again.</summary>
    public void Change(string step, string name, object? value)
    {
        int at = Values.ToList().FindIndex(item => item.Step == step);
        var held = at < 0 ? [] : Values[at].Values.ToList();
        int there = held.FindIndex(one => one.Name == name);
        if (there >= 0 && value is not null) held[there] = new(name, value);
        else if (there >= 0) held.RemoveAt(there);
        else if (value is not null) held.Add(new(name, value));
        Values = Put(Values, at, held.Count == 0 ? null : new ChangedValues(step, held));
    }

    /// <summary>A list with one of its own in the place of another, so that the file keeps its order.</summary>
    static List<T> Put<T>(IReadOnlyList<T> list, int at, T? item) where T : class
    {
        var made = list.ToList();
        if (at >= 0 && item is not null) made[at] = item;
        else if (at >= 0) made.RemoveAt(at);
        else if (item is not null) made.Add(item);
        return made;
    }

    /// <summary>What was put in at a place, in the order it is tried.</summary>
    public IEnumerable<TalkStep> At(TalkSpot spot) => Steps.Where(item => item.Part!.At == spot);

    /// <summary>The place a step is in, or the step itself when it is one.</summary>
    public TalkStep? PlaceOf(int id) => Steps.FirstOrDefault(item => item.Id == id || Every(item.Then!).Any(step => step.Id == id));

    /// <summary>A new, empty part at a place. It is tried before one there that always happens, which nothing gets past.</summary>
    public TalkStep Put(TalkSpot spot, FlagValue? when = null)
    {
        var part = new TalkStep { Id = Math.Min(0, Steps.Select(item => item.Id).DefaultIfEmpty(0).Min()) - 1, Do = TalkDo.Yours, Part = new TalkPart { At = spot, When = when }, Then = [] };
        int always = Steps.FindIndex(item => item.Part!.At == spot && item.Part.When is null);
        Steps.Insert(always >= 0 ? always : Steps.Count, part);
        return part;
    }

    /// <summary>A part with nothing in it that leaves everything as it is goes.</summary>
    public override void Tidy() => Steps.RemoveAll(item => item is { Then.Count: 0, Part.After: ConversationThen.Before });

    /// <summary>
    /// The changes as the file has them. A place stays in the first form of the file as long as it fits there, since a stable Longshot
    /// takes the patch of it. Those come first, and this conversation gets the same order, so that a step keeps its place when it is read again.
    /// </summary>
    public ConversationEdit Edit()
    {
        var steps = new List<ConversationStep>();
        var rest = new List<PlacedSteps>();
        List<TalkStep> first = [], others = [];
        foreach (var group in Steps.GroupBy(item => item.Part!.At))
        {
            if (Plain(group.Key, [.. group], _held) is { } plain && _fits(plain))
            {
                steps.Add(plain);
                first.AddRange(group);
                continue;
            }
            rest.AddRange(group.Select(item => new PlacedSteps(item.Part!.At, item.Part.When, item.Part.After, item.Then!)));
            others.AddRange(group);
        }
        Steps = [.. first, .. others];
        return _edit = _edit with { Steps = steps, Talks = rest };
    }

    /// <summary>What is at a place in the first form of the file: a line or a balloon and then flags, in each part. Null when it has more.</summary>
    /// <param name="held">Lines that may be longer than the game's boxes: only the other form has them broken.</param>
    static ConversationStep? Plain(TalkSpot spot, List<TalkStep> parts, IReadOnlySet<string> held)
    {
        if (spot.Kind != TalkAt.Step) return null;
        var changes = new List<ConversationChange>();
        foreach (var part in parts)
        {
            var steps = part.Then!;
            string say = "";
            bool balloon = false;
            if (steps is [{ Do: TalkDo.Say or TalkDo.Balloon, Text: { } text, Speaker: null } line, ..] && text.Trim().Length > 0 && (held.Contains(text) || DialogEditing.Measure(text).Fits))
                (say, balloon, steps) = (text, line.Do == TalkDo.Balloon, steps[1..]);
            if (steps.Any(step => step is not { Do: TalkDo.Set, Flag.Length: > 0, Number: null }) || say.Length + steps.Count == 0 || part.Part!.When is { Flag: "" }) return null;
            changes.Add(new ConversationChange(say, part.Part.When, [.. steps.Select(step => new FlagValue(step.Flag!, !step.Off))], part.Part.After, balloon));
        }
        return new ConversationStep(spot.Name, changes);
    }

    public override string Write() => Conversations.Json(Edit());

    /// <summary>The same with the same numbers, which the file does not have for the places.</summary>
    public override OwnTalk Copy() => new GameTalkEdit(this);

    /// <summary>A place moves among those of its own spot, as the order of others means nothing.</summary>
    public override bool Move(int id, int by)
    {
        if (id > 0) return base.Move(id, by);
        int at = Steps.FindIndex(item => item.Id == id);
        if (at < 0) return false;
        int to = at + by;
        while (to >= 0 && to < Steps.Count && Steps[to].Part!.At != Steps[at].Part!.At) to += by;
        if (to < 0 || to >= Steps.Count) return false;
        (Steps[at], Steps[to]) = (Steps[to], Steps[at]);
        return true;
    }

    /// <summary>A place as an author knows it.</summary>
    public static string Words(TalkSpot spot) => spot.Kind switch
    {
        TalkAt.Entry => $"at the start of {DialogCards.Pretty(spot.Name)}", TalkAt.Way => $"at answer {spot.Answer + 1} of {spot.Name}", _ => $"before {spot.Name}",
    };
}
