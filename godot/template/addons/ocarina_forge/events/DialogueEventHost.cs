#nullable enable
using Godot;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using OcarinaForge.Import;

namespace OcarinaForge.Events;

/// <summary>What a dialogue box has to do for <see cref="DialogueEventHost"/>.</summary>
public interface IDialogueView
{
    /// <summary>Shows one page of BBCode and returns when the player moves on.</summary>
    Task ShowPage(string speaker, string bbcode);

    /// <summary>The index of the answer the player picked.</summary>
    Task<int> Choose(string[] answers);

    void Close();
}

/// <summary>
/// Runs conversations: dialogue with answers, waits, bool and int game flags, and random branches. Every other
/// action is logged and skipped, and every other query ends the flow.
/// </summary>
public class DialogueEventHost : UnimplementedEventHost
{
    // Not measured. EventWait counts frames, taken here as the game's cutscene rate of 30 a second.
    public const double FramesPerSecond = 30;

    readonly IDialogueView _view;
    readonly Func<double, Task> _wait;
    readonly Random _random;
    readonly HashSet<string> _recentTalks = new();
    readonly Dictionary<string, uint> _lastRandom = new();
    uint? _answer;

    public DialogueEventHost(IDialogueView view, Func<double, Task> wait, GameFlags? flags = null, int? seed = null)
    {
        _view = view;
        _wait = wait;
        Flags = flags ?? new GameFlags();
        _random = seed is { } value ? new Random(value) : new Random();
    }

    public GameFlags Flags { get; }

    public bool PlayerIsChild { get; set; } = true;

    /// <summary>A line for each flag change, and for each call that is not implemented.</summary>
    public event Action<string>? Noted;

    public override async Task Perform(EventCall call)
    {
        switch (call.Name)
        {
            case "EventTalk":
                await Talk(call);
                break;
            case "EventWait" when Number(call, "Frames") is { } frames:
                await _wait(frames / FramesPerSecond);
                break;
            case "EventTriggerSetGameDataBool" when Scalar(call) is { } name:
                bool on = call.Parameters["Value"].AsBool();
                Changed(call, name, Flags.Set(name, on), on.ToString());
                break;
            case "EventTriggerSetGameDataInt" when Scalar(call) is { } name && Number(call, "Value") is { } number:
                Changed(call, name, Flags.Set(name, number), number.ToString(CultureInfo.InvariantCulture));
                break;
            case "EventTriggerAddOrSubGameDataInt" when Scalar(call) is { } name && Number(call, "Value") is { } step:
                int sum = (Flags.Int(name) ?? 0) + step;
                Changed(call, name, Flags.Set(name, sum), sum.ToString(CultureInfo.InvariantCulture));
                break;
            case "EventTriggerSetRecentTalkFlag":
                _recentTalks.Add(call.Script);
                break;
            default:
                await base.Perform(call);
                break;
        }
    }

    public override Task<uint?> Query(EventCall call)
    {
        // A true answer is case 0.
        static Task<uint?> Case(uint value) => Task.FromResult<uint?>(value);
        switch (call.Name)
        {
            case "EventQueryIsGameDataBool" when Scalar(call) is { } name && Flags.Bool(name) is { } flag:
                return Case(flag ? 0u : 1u);
            // Case 0 is less than the value, 1 equal, 2 greater.
            case "EventQueryIsGameDataInt" when Scalar(call) is { } name && Flags.Int(name) is { } held
                && Number(call, "Value") is { } other:
                return Case(held < other ? 0u : held == other ? 1u : 2u);
            case "EventQueryPlayerIsChild":
                return Case(PlayerIsChild ? 0u : 1u);
            case "EventQueryIsOnRecentTalkFlag":
                // Case 0 is a repeat talk.
                return Case(_recentTalks.Contains(call.Script) ? 0u : 1u);
        }
        if (call.Name.StartsWith("EventQueryTalkChoice", StringComparison.Ordinal) && _answer is { } answer)
            return Case(answer);
        if (Choices(call.Name, "EventQueryRandomChoice") is { } count)
            return Case((uint)_random.Next(count));
        if (Choices(call.Name, "EventQueryAvoidDuplicationRandomChoice") is { } ways)
        {
            // The script and the choice count stand in for the step, which a call does not name.
            string key = $"{call.Script} {ways}";
            uint pick = (uint)_random.Next(ways);
            if (_lastRandom.TryGetValue(key, out var last) && pick == last) pick = (pick + 1) % (uint)ways;
            _lastRandom[key] = pick;
            return Case(pick);
        }
        return base.Query(call);
    }

    protected override void Report(string kind, EventCall call)
    {
        base.Report(kind, call);
        Noted?.Invoke($"not implemented: {kind} {call.Actor}.{call.Name}");
    }

    async Task Talk(EventCall call)
    {
        string key = call.Parameters.TryGetValue("MessageId", out var id) ? id.AsString() : "";
        var pages = MessageMarkup.Pages(Translate(key), ValueText);
        // A talk the flow's own character gives is sent to a stand-in actor, so the flow's name says more.
        string speaker = call.Actor == "Npc_EventStarter" ? call.Script : call.Actor;
        foreach (string page in pages) await _view.ShowPage(speaker, page);

        int count = Number(call, "ChoiceNumber") ?? 0;
        if (count > 0)
        {
            // An answer's text is in the same message file, under its number in four digits.
            string file = key.Split(':')[0];
            var answers = Enumerable.Range(1, count).Select(index =>
                string.Concat(MessageMarkup.Pages(
                    Translate($"{file}:{Number(call, $"ChoiceLabel{index}") ?? 0:D4}"), ValueText))).ToArray();
            _answer = (uint)await _view.Choose(answers);
        }
        if (!call.Parameters.TryGetValue("IsCloseDialog", out var close) || close.AsBool()) _view.Close();
    }

    static string Translate(string key) => TranslationServer.Translate(key).ToString();

    string? ValueText(string name) => Flags.Int(name)?.ToString(CultureInfo.InvariantCulture);

    /// <summary>The flag a call names, unless it names one entry of an array, which is not supported.</summary>
    static string? Scalar(EventCall call) =>
        call.Parameters.TryGetValue("GameDataName", out var name) && name.AsString().Length > 0
        && (Number(call, "Index") ?? -1) < 0 ? name.AsString() : null;

    static int? Number(EventCall call, string name) =>
        call.Parameters.TryGetValue(name, out var value) && value.VariantType == Variant.Type.Int
            ? value.AsInt32() : null;

    static int? Choices(string name, string prefix) =>
        name.StartsWith(prefix, StringComparison.Ordinal)
        && int.TryParse(name.AsSpan(prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out int count)
        && count > 0 ? count : null;

    void Changed(EventCall call, string name, bool known, string value)
    {
        if (known) Noted?.Invoke($"{name} = {value}");
        else Report("flag", call);
    }
}
