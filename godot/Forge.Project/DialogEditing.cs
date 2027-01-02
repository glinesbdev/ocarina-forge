using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>
/// What the Forge tab does to the changes at one step of a conversation. The changes are tried in order and the first
/// whose flag fits happens, so one that always happens has to be last. Nothing here reads or writes a file.
/// </summary>
public static class DialogEditing
{
    /// <summary>The game's text boxes hold this many lines of this many characters (from the game's own text).</summary>
    public const int BoxLines = 3, LineWidth = 73;

    public const string NewLine = "New line", NewBalloon = "New text balloon";

    /// <summary>How a line of text lays out in the game's boxes. A blank line starts a new box.</summary>
    public sealed record TextSize(int Boxes, int LongestLine, int MostLines)
    {
        public bool Fits => LongestLine <= LineWidth && MostLines <= BoxLines;
    }

    public static TextSize Measure(string text)
    {
        string clean = text.Replace("\r\n", "\n").Trim();
        if (clean.Length == 0) return new TextSize(0, 0, 0);
        var boxes = Regex.Split(clean, @"\n[ \t]*\n");
        int longest = 0, most = 0;
        foreach (string box in boxes)
        {
            var lines = box.Split('\n');
            most = Math.Max(most, lines.Length);
            foreach (string line in lines) longest = Math.Max(longest, line.TrimEnd().Length);
        }
        return new TextSize(boxes.Length, longest, most);
    }

    /// <summary>What a new line at a step starts as: it goes on to the game's step, under a flag when it has to be.</summary>
    /// <param name="flags">The project's on/off flags, for a step that already has a change that always happens.</param>
    public static ConversationChange Starting(IReadOnlyList<ConversationChange> held, IReadOnlyList<string> flags)
    {
        if (held.All(item => item.When is not null))
            return new ConversationChange(NewLine, Then: ConversationThen.Before);
        if (flags.Count == 0)
            throw new InvalidOperationException(
                "This step has a change that always happens, so a new one has to wait for a flag. Declare a flag in "
                + "the Flags tab first.");
        return new ConversationChange(NewLine, new FlagValue(flags[0], false), Then: ConversationThen.Before);
    }

    /// <summary>What a new text balloon starts as: a short line over the character, going on to the game's step.</summary>
    public static ConversationChange StartingBalloon(IReadOnlyList<ConversationChange> held, IReadOnlyList<string> flags) =>
        Starting(held, flags) with { Say = NewBalloon, Balloon = true };

    /// <summary>
    /// What a new change that only sets a flag starts as: it sets the flag on and goes on to the game's step, under a
    /// flag check when the step already has a change that always happens.
    /// </summary>
    public static ConversationChange StartingFlag(IReadOnlyList<ConversationChange> held, IReadOnlyList<string> flags)
    {
        if (flags.Count == 0)
            throw new InvalidOperationException(
                "Declare a flag in the Flags tab first, to set one here.");
        var start = Starting(held, flags);
        return start with { Say = "", Set = [new FlagValue(flags[0])] };
    }

    /// <summary>
    /// A change that takes the place of one of the game's own set-flag steps: it sets the same flag the other way, and the
    /// conversation goes on to what followed the game's step. The user then edits it like any change of theirs.
    /// </summary>
    /// <param name="gameOn">The value the game's step sets.</param>
    public static ConversationChange ReplacingFlag(IReadOnlyList<ConversationChange> held, string flag, bool gameOn)
    {
        if (held.Any(item => item.When is null))
            throw new InvalidOperationException(
                "This step already has a change that always happens. Choose it, and set its \"After it\" to \"In place of "
                + "the game's step\" to change what the game's flag step does.");
        return new ConversationChange(Set: [new FlagValue(flag, !gameOn)], Then: ConversationThen.Instead);
    }

    /// <summary>True for a change that only sets flags: it says nothing.</summary>
    public static bool SetsOnly(ConversationChange change) => change.Say.Trim().Length == 0 && change.Set.Count > 0;

    /// <summary>The change goes before one that always happens, else last.</summary>
    public static List<ConversationChange> Add(IReadOnlyList<ConversationChange> held, ConversationChange change)
    {
        var list = held.ToList();
        int always = list.FindIndex(item => item.When is null);
        list.Insert(always >= 0 ? always : list.Count, change);
        return Valid(list);
    }

    public static List<ConversationChange> Replace(IReadOnlyList<ConversationChange> held, int at,
        ConversationChange change)
    {
        var list = held.ToList();
        list[at] = change;
        return Valid(list);
    }

    public static List<ConversationChange> Remove(IReadOnlyList<ConversationChange> held, int at)
    {
        var list = held.ToList();
        list.RemoveAt(at);
        return list;
    }

    /// <summary>The change moved up (-1) or down (1) among those at its step.</summary>
    public static List<ConversationChange> Move(IReadOnlyList<ConversationChange> held, int at, int by)
    {
        var list = held.ToList();
        int to = at + by;
        if (to < 0 || to >= list.Count) return list;
        (list[at], list[to]) = (list[to], list[at]);
        return Valid(list);
    }

    static List<ConversationChange> Valid(List<ConversationChange> list)
    {
        int always = list.FindIndex(item => item.When is null);
        if (always >= 0 && always != list.Count - 1)
            throw new InvalidOperationException(
                "A change that always happens has to be last. The changes after it would never be reached.");
        return list;
    }

    /// <summary>Whether the export can make a patch of these changes, and what it says about them.</summary>
    /// <returns>Null when it cannot (the notes say why), else the notes, which may be empty.</returns>
    public static List<string>? Check(DumpFolder dump, string projectDir, GameFlow flow, string step,
        IReadOnlyList<ConversationChange> changes) => Check(dump, projectDir, flow, step, changes, out _);

    /// <param name="refusal">When the result is null, why the export cannot make a patch of the changes.</param>
    public static List<string>? Check(DumpFolder dump, string projectDir, GameFlow flow, string step,
        IReadOnlyList<ConversationChange> changes, out string refusal)
    {
        refusal = "";
        if (changes.Count == 0) return [];
        var warnings = new List<string>();
        var book = new FlagBook(ConversationExport.ModFlags(dump, projectDir), ProjectFlags.Game(dump, out _));
        var alone = new ConversationEdit(flow.Name, [new ConversationStep(step, changes)]);
        var compiled = ConversationExport.Compile(flow, alone, LongshotPackage.DefaultId(projectDir), book, warnings);
        var notes = warnings.Select(warning => warning[(warning.IndexOf(": ", StringComparison.Ordinal) + 2)..]).ToList();
        if (compiled is null) refusal = string.Join(" ", notes);
        return compiled is null ? null : notes;
    }

    /// <summary>
    /// The conversation as the exported mod leaves it, with the text of each line it adds by its <c>file:label</c>. The
    /// steps it adds come after the game's own. Null when the export would change nothing in it.
    /// </summary>
    public static (GameFlow Flow, IReadOnlyDictionary<string, string> Lines)? Exported(DumpFolder dump, string projectDir,
        GameFlow flow, ConversationEdit edit, GameTalkExport? more = null)
    {
        if (edit.Steps.Count == 0 && edit.IsPlain) return null;
        // A stand-in for the mod ID, which the export's preset has: it only names the added steps and flags.
        string id = LongshotPackage.DefaultId(projectDir);
        var book = new FlagBook(ConversationExport.ModFlags(dump, projectDir), ProjectFlags.Game(dump, out _));
        var compiled = GameTalkExport.Plain(flow, edit) ? ConversationExport.Compile(flow, edit, id, book, [])
            : (more ?? new GameTalkExport(dump, projectDir, id, EventScripts.Discover(dump), new GameLines(dump))).Compile(flow, edit, book, []);
        if (compiled is null) return null;
        var lines = compiled.Lines.ToDictionary(line => $"{line.File}:{line.Label}",
            line => Regex.Replace(line.Text.Replace("{tag:0.4}", "\n\n"), @"\{/?tag:[^{}]*\}", ""), StringComparer.Ordinal);
        var patched = FlowPatching.Straighten(FlowPatching.Apply(flow.Chart, compiled.Ops, id),
            ConversationExport.AlwaysFlag(id));
        return (new GameFlow(flow.Name, flow.Path, patched), lines);
    }

    /// <summary>The change with a flag set after its line (or set the other way, if it already sets that flag).</summary>
    public static ConversationChange WithSet(ConversationChange change, FlagValue value)
    {
        var set = change.Set.ToList();
        int at = set.FindIndex(item => item.Flag == value.Flag);
        if (at >= 0) set[at] = value;
        else set.Add(value);
        return change with { Set = set };
    }

    public static ConversationChange WithoutSet(ConversationChange change, string flag) =>
        change with { Set = change.Set.Where(item => item.Flag != flag).ToList() };

    static readonly JsonSerializerOptions Options = new() { Converters = { new JsonStringEnumConverter() } };

    /// <summary>The changes as text, so that an undo can hold them.</summary>
    public static string Serialize(IReadOnlyList<ConversationChange> changes) =>
        JsonSerializer.Serialize(changes, Options);

    public static List<ConversationChange> Deserialize(string text) =>
        JsonSerializer.Deserialize<List<ConversationChange>>(text, Options) ?? [];
}
