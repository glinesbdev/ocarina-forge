using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>The flags a conversation can name: those the mod adds, and the game's.</summary>
/// <param name="mod">By the hash of their names, with the kind a flags patch gives them.</param>
/// <param name="game">By the hash of their names, with the part of the game's list they are in.</param>
public sealed class FlagBook(IReadOnlyDictionary<uint, string> mod, IReadOnlyDictionary<uint, string> game)
{
    /// <summary>Why a conversation cannot check or set the flag, or null.</summary>
    public string? Problem(string flag)
    {
        if (OfScript(flag)) return null;
        if (ProjectFlags.NameProblem(flag) is { } why) return why;
        uint hash = Murmur3.Hash32(flag);
        string? kind = mod.GetValueOrDefault(hash) ?? game.GetValueOrDefault(hash);
        if (kind is null)
            return $"Neither the game nor this mod has the flag {flag}. Declare it under Project flags.";
        return kind.Equals("bool", StringComparison.OrdinalIgnoreCase) ? null
            : $"{flag} is not an on/off flag, and a conversation can only check or set those.";
    }

    /// <summary>Whether it is a content module's flag: that is declared in a script, under a name Longshot makes (M, eight digits, a dot).</summary>
    internal static bool OfScript(string flag) => Regex.IsMatch(flag, @"\AM[0-9a-f]{8}\.[A-Za-z0-9]+\z");

    public bool IsGames(string flag) => !mod.ContainsKey(Murmur3.Hash32(flag)) && game.ContainsKey(Murmur3.Hash32(flag));
}

/// <summary>A line a compiled conversation says.</summary>
/// <param name="File">The message file it goes in, without its extension.</param>
/// <param name="Text">The text as a Longshot texts patch writes it.</param>
public sealed record ConversationLine(string Label, string File, string Text);

/// <summary>One flow's changes as patch ops and the lines they say.</summary>
/// <param name="Steps">The steps whose changes are in the ops.</param>
public sealed record CompiledConversation(GameFlow Flow, List<FlowOp> Ops, List<ConversationLine> Lines,
    List<string> Steps)
{
    /// <summary>The check in front of everything put before a step, by the step's name: who comes to it passes by all of that.</summary>
    public Dictionary<string, string> Fronts { get; init; } = [];

    /// <summary>The game's step each op was made for, by the op's id.</summary>
    public Dictionary<string, string> Of { get; init; } = [];

    /// <summary>Flows of the mod's own that the steps call.</summary>
    public List<Flowchart> Flows { get; init; } = [];

    /// <summary>The flags those need, and whether each is a number.</summary>
    public IReadOnlyList<(string Name, bool Number)> Flags { get; init; } = [];

    public bool UsesAlways(string always) => Ops.OfType<AddCheck>().Any(check => check.Flag == always);
}

/// <summary>
/// Turns the project's conversation changes into Longshot <c>flow</c>, <c>texts</c>, and <c>flags</c> patches, which
/// hold the user's lines and the names of the game's steps, and nothing of the game's files.
/// </summary>
public static class ConversationExport
{
    public const string FlowFolder = "patches/forge-talk", TextFolder = "patches/forge-talk-text",
        ReplaceFolder = "patches/forge-talk-replace",
        FlagPatch = "patches/forge-talk-flag.json";

    // The most lines the game's own boxes hold, and its longest line, over the English event text (docs/formats/event-flows.md).
    internal const int BoxLines = 3, LineLength = 73;
    const string NewBox = "{0:4:}";

    /// <summary>
    /// The mod's flag that is always on. A patch adds a step only behind a flag check, so a change that always happens
    /// checks this one.
    /// </summary>
    public static string AlwaysFlag(string modId) => $"ForgeTalk_Always_{Murmur3.Hash32(modId):x8}";

    /// <summary>The flags the project's mod adds, as an export would have them, without the always-on one.</summary>
    public static Dictionary<uint, string> ModFlags(DumpFolder dump, string projectDir)
    {
        var flags = PatchFlags(projectDir);
        var game = ProjectFlags.Game(dump, out _);
        foreach (var flag in ProjectFlags.Read(projectDir).Flags)
        {
            uint hash = Murmur3.Hash32(flag.Name);
            if (!game.ContainsKey(hash)) flags.TryAdd(hash, flag.Number ? "int" : "bool");
        }
        foreach (var (flag, _) in OwnQuests.Conditions(projectDir)) flags.TryAdd(Murmur3.Hash32(flag), "bool");
        return flags;
    }

    /// <summary>The flags that patches written by hand add, by the hash of their names.</summary>
    public static Dictionary<uint, string> PatchFlags(string projectDir)
    {
        var flags = new Dictionary<uint, string>();
        string patches = Path.Combine(ModOverlay.Path(projectDir), "patches");
        if (Directory.Exists(patches))
            foreach (string file in Directory.EnumerateFiles(patches, "*.json", SearchOption.AllDirectories))
                foreach (var (hash, kind) in PatchCheck.AddedFlags(File.ReadAllBytes(file)))
                    flags.TryAdd(hash, kind);
        return flags;
    }

    public sealed record Result(List<(string Path, byte[] Data)> Files, Dictionary<uint, string> Flags);

    /// <param name="modFlags">The flags the mod adds, by the hash of their names, with their kind.</param>
    /// <param name="patched">The flow files that patches of the project's own change.</param>
    public static Result Collect(DumpFolder dump, string projectDir, string modId,
        IReadOnlyDictionary<uint, string> modFlags, IReadOnlySet<string> patched, List<string> warnings, ModBuild? mod = null)
    {
        var result = new Result([], []);
        var changed = Conversations.Changed(projectDir);
        if (changed.Count == 0) return result;
        var sources = EventScripts.Discover(dump);
        var game = ProjectFlags.Game(dump, out string? list);
        var book = new FlagBook(modFlags, game);
        string always = AlwaysFlag(modId);
        List<(string Source, string Code, HashSet<string> Members)>? languages = null;
        GameLines? game_lines = null;
        GameTalkExport? more = null;
        foreach (string name in changed)
        {
            string shown = Shown(name);
            var (edit, problems) = Conversations.Read(projectDir, name);
            warnings.AddRange(problems);
            if (edit.Texts.Count > 0)
            {
                languages ??= Languages(dump);
                game_lines ??= new GameLines(dump);
                ReplaceTexts(result, languages, game_lines, name, edit, shown, warnings);
            }
            if (edit.Steps.Count == 0 && edit.IsPlain) continue;
            CompiledConversation? compiled;
            try
            {
                if (GameFlow.Load(dump, name, sources) is not { } flow)
                {
                    warnings.Add($"{shown}: not exported. The dump has no flowchart called {name}.");
                    continue;
                }
                compiled = GameTalkExport.Plain(flow, edit) ? Compile(flow, edit, modId, book, warnings)
                    : (more ??= new GameTalkExport(dump, projectDir, modId, sources, game_lines ??= new GameLines(dump), mod)).Compile(flow, edit, book, warnings);
            }
            catch (ImportException ex)
            {
                warnings.Add($"{shown}: not exported. The flow could not be read. {ex.Message}");
                continue;
            }
            if (compiled is null) continue;
            foreach (var (step, left) in LeftOut(compiled, modId)) warnings.Add($"{shown}: {step}: not in the game. {left}");
            if ((compiled.UsesAlways(always) || more is not null) && list is null)
            {
                warnings.Add($"{shown}: not exported. The dump has no GameData/GameDataList to add a flag to.");
                continue;
            }
            if (compiled.Lines.Count > 0)
            {
                languages ??= Languages(dump);
                if (languages.Count == 0)
                {
                    warnings.Add($"{shown}: not exported. The dump has no message archives for its lines.");
                    continue;
                }
            }
            if (patched.Contains(compiled.Flow.Path))
                warnings.Add($"{shown}: a patch in {ModOverlay.Folder}/patches changes this flow too. Longshot applies "
                    + "it after these changes, and a check it puts before a step also moves what these added there, so "
                    + "try the two together.");

            result.Files.Add(($"{FlowFolder}/{name}.json", FlowPatching.Json(compiled.Flow.Path, compiled.Ops)));
            string folder = compiled.Flow.Path[..^Path.GetFileName(compiled.Flow.Path).Length];
            foreach (var chart in compiled.Flows)
                result.Files.Add(($"romfs/{folder}{chart.Name}{compiled.Flow.Path[(folder.Length + name.Length)..]}", dump.Pack(compiled.Flow.Path, EventFlowWriter.Write(chart))));
            foreach (var group in compiled.Lines.GroupBy(line => line.File, StringComparer.Ordinal))
            {
                string member = group.Key + ".msbt";
                // One text goes into every language: a language without it would show nothing for the line.
                foreach (var (source, code, members) in languages!)
                    result.Files.Add(($"{TextFolder}/{code}/{name}/{group.Key.Replace('/', '.')}.json",
                        Texts(source, member, !members.Contains(member), group)));
            }
            if (compiled.UsesAlways(always)) result.Flags.TryAdd(Murmur3.Hash32(always), "bool");
        }
        more?.Finish(result.Files, list, languages ??= Languages(dump));
        if (result.Flags.Count > 0)
            result.Files.Add((FlagPatch, Bytes(new JsonObject
            {
                ["target"] = list,
                ["flags"] = new JsonArray(new JsonObject
                {
                    ["op"] = "add", ["name"] = always, ["kind"] = "bool", ["default"] = true,
                }),
            })));
        return result;
    }

    internal static List<(string Source, string Code, HashSet<string> Members)> Languages(DumpFolder dump) =>
        GameText.Discover(dump).Select(archive => (archive.Source, Path.GetFileName(archive.Source).Split('.')[0],
            new SarcArchive(dump.Read(archive.Source)).Names.ToHashSet(StringComparer.Ordinal))).ToList();

    /// <summary>
    /// The game's own texts the user wrote over become texts patches that set the existing labels, in every language
    /// that has the message file. A text that cannot be written is left out with the reason.
    /// </summary>
    static void ReplaceTexts(Result result, List<(string Source, string Code, HashSet<string> Members)> languages,
        GameLines lines, string flow, ConversationEdit edit, string shown, List<string> warnings)
    {
        var made = new List<ConversationLine>();
        foreach (var change in edit.Texts)
        {
            if (lines.Text($"{change.File}:{change.Label}") is null)
            {
                warnings.Add($"{shown}: the text at {change.Step} is not exported. The game has no text "
                    + $"{change.File}:{change.Label}.");
                continue;
            }
            if (Line(change.Text, out string problem, out var sizes) is not { } patched)
            {
                warnings.Add($"{shown}: the text at {change.Step} is not exported, because of {problem}.");
                continue;
            }
            warnings.AddRange(sizes.Select(size => $"{shown}: the text at {change.Step}: {size}."));
            warnings.Add($"{shown}: the text at {change.Step} replaces {change.File}:{change.Label} wherever the game "
                + "uses it, and drops the game's own tags in it (colours, expressions).");
            made.Add(new ConversationLine(change.Label, change.File, patched));
        }
        foreach (var group in made.GroupBy(line => line.File, StringComparer.Ordinal))
        {
            string member = group.Key + ".msbt";
            foreach (var (source, code, members) in languages)
                if (members.Contains(member))
                    result.Files.Add(($"{ReplaceFolder}/{code}/{flow}/{group.Key.Replace('/', '.')}.json",
                        Texts(source, member, create: false, group)));
        }
    }

    internal static byte[] Texts(string target, string member, bool create, IEnumerable<ConversationLine> lines)
    {
        var patch = new JsonObject { ["target"] = target, ["file"] = member };
        if (create) patch["create"] = true;
        patch["texts"] = new JsonArray(lines.Select(line => (JsonNode?)new JsonObject
        {
            ["op"] = "set", ["label"] = line.Label, ["text"] = line.Text,
        }).ToArray());
        return Bytes(patch);
    }

    static byte[] Bytes(JsonObject patch) => JsonSerializer.SerializeToUtf8Bytes(patch, new JsonSerializerOptions
    {
        WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    });

    internal static string Shown(string flow) => $"{ModOverlay.Folder}/{Conversations.Folder}/{flow}{Conversations.Suffix}";

    /// <summary>A step whose changes can be exported.</summary>
    sealed record Planned(string Step, int At, List<(ConversationChange Change, string? Line)> Changes,
        TalkTemplate? Template, TalkTemplate? Balloon);

    /// <summary>
    /// The patch for one flow's changes, or null when none of them can be one. A step with a change that cannot be
    /// exported is left out whole, since its other changes would then happen at other times than meant.
    /// </summary>
    /// <param name="bare">The flags changed between a question of the game's and its answer (<see cref="FlagPause.Fresh"/>), or null for those of the edit.</param>
    public static CompiledConversation? Compile(GameFlow flow, ConversationEdit edit, string modId, FlagBook flags,
        List<string> warnings, ILookup<int, string>? bare = null)
    {
        string shown = Shown(flow.Name);
        if (flow.CannotChange is { } why)
        {
            warnings.Add($"{shown}: not exported. {why}");
            return null;
        }
        var planned = edit.Steps.Select(step => Plan(flow, step, flags, shown, warnings)).OfType<Planned>().ToList();
        if (planned.Count == 0) return null;

        // Where a line asks a question of the game's in other words, the answer is read after it. The game's own flows change flags between the two with no pause.
        bool Asks(Planned step, ConversationChange change) => change.Then == ConversationThen.Instead && !change.Balloon && change.Say.Trim().Length > 0 && flow.Chart.Events[step.At] is ActionEvent asks && GameFlow.Choices(asks.Parameters) > 0;
        bare ??= planned.SelectMany(step => step.Changes.Where(item => Asks(step, item.Change)).SelectMany(item => item.Change.Set.Select(value => (step.At, value.Flag))))
            .ToLookup(item => item.At, item => item.Flag);
        var ops = new List<FlowOp>();
        var lines = new List<ConversationLine>();
        string always = AlwaysFlag(modId);
        uint labels = Murmur3.Hash32($"{modId}/{flow.Name}");
        int count = 0;
        var of = new Dictionary<string, string>(StringComparer.Ordinal);
        string now = "";
        string Id()
        {
            string id = $"ForgeTalk{++count}";
            of[id] = now;
            return id;
        }

        // A check moves everything that leads to its step, steps added earlier too. So a change that goes on to the
        // game's step cannot name it: the check that makes the change would lead its own steps back to itself. First,
        // such a step gets a check that leads to it either way, and the changes go in front of that one instead.
        var entry = planned.ToDictionary(step => step.Step, step => step.Step, StringComparer.Ordinal);
        foreach (var step in planned.Where(step => step.Changes.Any(item => item.Change.Then == ConversationThen.Before)))
        {
            now = step.Step;
            string gate = Id();
            ops.Add(new AddCheck(gate, step.Step, always, step.Step));
            entry[step.Step] = gate;
        }

        // Then every new action, while what they lead to is still where they name it.
        var heads = new Dictionary<(string Step, int Change), string>();
        foreach (var step in planned)
        {
            now = step.Step;
            for (int i = 0; i < step.Changes.Count; i++)
            {
                var (change, line) = step.Changes[i];
                string? exit = change.Then switch
                {
                    ConversationThen.Before => step.Step,
                    ConversationThen.Instead => Following(flow.Chart, step.At) is { } next
                        ? entry.GetValueOrDefault(next, next) : null,
                    _ => null,
                };
                // Last first, since an action names a step that is there already.
                if (change.Set.Count > 0 && !Asks(step, change))
                {
                    string id = Id();
                    ops.Add(FlagPause.Op(id, exit));
                    exit = id;
                }
                foreach (var value in change.Set.Reverse())
                {
                    string id = Id();
                    ops.Add(new AddAction(id, FlowPatching.FlagActor, GameFlow.SetFlag,
                        [new("GameDataName", value.Flag), new("Value", value.On), new("Index", -1)], exit));
                    exit = id;
                }
                if (line is not null)
                {
                    var template = change.Balloon ? step.Balloon! : step.Template!;
                    string label = $"{(change.Balloon ? "Near_" : "")}ForgeTalk_{labels:x8}_{lines.Count + 1}";
                    lines.Add(new ConversationLine(label, template.MessageFile, line));
                    string id = Id();
                    var parameters = change.Balloon ? BalloonParameters(template, $"{template.MessageFile}:{label}")
                        : Parameters(template, step.At, change.Then, $"{template.MessageFile}:{label}");
                    ops.Add(new AddAction(id, template.Actor, template.Action, parameters, exit));
                    exit = id;
                }
                heads[(step.Step, i)] = exit!;
            }
        }

        // Then the checks, from the last change to the first: each goes in front of the ones after it, so the first
        // that fits is the one that happens.
        var fronts = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var step in planned)
        {
            now = step.Step;
            string front = entry[step.Step];
            for (int i = step.Changes.Count - 1; i >= 0; i--)
            {
                var when = step.Changes[i].Change.When;
                string head = heads[(step.Step, i)];
                if (when is null || when.On)
                {
                    string check = Id();
                    ops.Add(new AddCheck(check, front, when?.Flag ?? always, head));
                    front = check;
                    continue;
                }
                // A check goes to its "then" while the flag is on, so one for a flag that is off goes in front of the
                // change's own steps and sends an on flag to what comes after. The two checks round it bring what led
                // to this step to that one, without moving what it names.
                string gate = Id(), off = Id(), lead = Id();
                ops.Add(new AddCheck(gate, front, always, front));
                ops.Add(new AddCheck(off, head, when.Flag, front));
                ops.Add(new AddCheck(lead, gate, always, off));
                front = lead;
            }
            // What the game has just changed can be asked for a frame later. The two checks bring what led here to the pause.
            if (step.Changes.Select(item => item.Change.When?.Flag).OfType<string>().ToList() is { Count: > 0 } asked && FlagPause.Fresh(flow.Chart, step.At, bare).Overlaps(asked))
            {
                string gate = Id(), pause = Id(), lead = Id();
                ops.Add(new AddCheck(gate, front, always, front));
                ops.Add(FlagPause.Op(pause, front));
                ops.Add(new AddCheck(lead, gate, always, pause));
                front = lead;
            }
            fronts[step.Step] = front;
        }
        return new CompiledConversation(flow, ops, lines, planned.Select(step => step.Step).ToList()) { Fronts = fronts, Of = of };
    }

    /// <summary>What Longshot leaves out of a patch in this conversation, in words.</summary>
    public static IEnumerable<(string Step, string Why)> LeftOut(CompiledConversation made, string modId)
    {
        var refused = new List<(FlowOp Op, string Why)>();
        FlowPatching.Apply(made.Flow.Chart, made.Ops, modId, refused);
        return refused.Where(item => made.Of.ContainsKey(item.Op.Id)).Select(item => (made.Of[item.Op.Id], GameTalkFlow.Words(item.Why))).Distinct();
    }

    /// <summary>The name of the step after one that has a single way on, or null when the flow ends there.</summary>
    static string? Following(Flowchart chart, int at)
    {
        int next = chart.Events[at] switch
        {
            ActionEvent step => step.Next,
            SubFlowEvent step => step.Next,
            _ => -1,
        };
        return next < 0 ? null : chart.Events[next].Name;
    }

    static Planned? Plan(GameFlow flow, ConversationStep step, FlagBook flags, string shown, List<string> warnings)
    {
        var problems = new List<string>();
        var notes = new List<string>();
        int at = flow.Find(step.Step);
        if (at < 0) problems.Add("the flow has no such step");
        else if (flow.Chart.Events[at] is JoinEvent) problems.Add("the place where paths meet again cannot be changed");
        if (problems.Count > 0) return Refuse();

        var item = flow.Chart.Events[at];
        var changes = step.Changes.ToList();
        int always = changes.FindIndex(change => change.When is null);
        if (always >= 0 && always < changes.Count - 1)
        {
            notes.Add($"change {always + 1} always happens, so the changes after it never do");
            changes.RemoveRange(always + 1, changes.Count - always - 1);
        }
        if (changes.Count == 0) return null;

        TalkTemplate? template = null, balloon = null;
        var planned = new List<(ConversationChange, string?)>();
        for (int i = 0; i < changes.Count; i++)
        {
            var change = changes[i];
            string which = $"change {i + 1}";
            if (change.Say.Trim().Length == 0 && change.Set.Count == 0)
                problems.Add($"{which} says nothing and sets no flag");
            if (change.Then == ConversationThen.Instead && item is not (ActionEvent or SubFlowEvent))
                problems.Add($"{which} cannot skip a step with more than one way on: put it before the step, or end "
                    + "the conversation after it");
            if (change.When is { } when && flags.Problem(when.Flag) is { } unknown) problems.Add($"{which}: {unknown}");
            foreach (var value in change.Set)
            {
                if (flags.Problem(value.Flag) is { } bad) problems.Add($"{which}: {bad}");
                else if (flags.IsGames(value.Flag))
                    notes.Add($"{which} sets {value.Flag}, one of the game's own flags, which its story and saves may "
                        + "depend on");
            }
            string? line = null;
            if (change.Say.Trim().Length > 0)
            {
                if (change.Balloon)
                {
                    balloon ??= flow.BalloonTemplate(at);
                    if (balloon is null)
                        problems.Add($"{which}: nobody in the flow has a text balloon, and it has no character Link talks to, so it cannot be given a text balloon");
                }
                else
                {
                    template ??= flow.Template(at);
                    if (template is null)
                        problems.Add($"{which}: the flow has no talk step that a patch can copy, so it cannot be given a "
                            + "new line");
                }
                line = Line(change.Say, out string problem, out var sizes);
                if (line is null) problems.Add($"{which}: its line cannot be written, because of {problem}");
                notes.AddRange(sizes.Select(size => $"{which}: {size}"));
                if (change.Balloon && Regex.IsMatch(change.Say, @"\n[ \t]*\r?\n"))
                    notes.Add($"{which} is a text balloon with more than one box, and a balloon is meant for one short line");
            }
            else if (change.Then == ConversationThen.Instead && item is ActionEvent asking
                && GameFlow.Choices(asking.Parameters) > 0)
                notes.Add($"{which} skips a question without asking one, and the step after it reads the answer");
            planned.Add((change, line));
        }
        if (problems.Count > 0) return Refuse();
        warnings.AddRange(notes.Select(note => $"{shown}: {step.Step}: {note}."));
        return new Planned(step.Step, at, planned, template, balloon);

        Planned? Refuse()
        {
            string why = string.Join("; ", problems.Select(problem => problem.TrimEnd('.')));
            warnings.Add($"{shown}: the changes at {step.Step} are not exported: {why}.");
            return null;
        }
    }

    /// <summary>The user's line as a texts patch writes it, with what may not fit the game's text box.</summary>
    public static string? Line(string say, out string problem, out List<string> sizes)
    {
        sizes = [];
        string text = say.Replace("\r\n", "\n").Replace('\r', '\n').Trim('\n', ' ', '\t');
        text = Regex.Replace(text, @"[ \t]*\n(?:[ \t]*\n)+", NewBox);
        if (GameTextEdits.ToPatchText(text, out problem) is not { } patched) return null;
        var boxes = Regex.Split(text, Regex.Escape(NewBox) + @"|\{page\}|\{tag:0\.4\}")
            // A doubled brace is one brace of the text, and any other braces hold a tag.
            .Select(box => Regex.Replace(box, @"\{\{|\}\}|\{[^{}]*\}", found => found.Length == 2
                && found.Value[0] == found.Value[1] ? found.Value[..1] : "").Trim('\n').Split('\n')).ToList();
        if (boxes.Any(box => box.Length > BoxLines))
            sizes.Add($"a box has more than {BoxLines} lines, more than any of the game's own. A blank line starts a "
                + "new box");
        if (boxes.Any(box => box.Any(line => line.Length > LineLength)))
            sizes.Add($"a line is longer than {LineLength} characters, longer than any of the game's own, so break it");
        return patched;
    }

    /// <summary>The new balloon step's parameters: the copied balloon's, with the new line's message id.</summary>
    static List<FlowParameter> BalloonParameters(TalkTemplate template, string key) => template.Parameters
        .Select(parameter => parameter.Name is "MessageId" or "MessageID" ? new FlowParameter(parameter.Name, key) : parameter)
        .ToList();

    /// <summary>The new talk step's parameters: the copied step's, with the new line's text.</summary>
    static List<FlowParameter> Parameters(TalkTemplate template, int at, ConversationThen then, string key)
    {
        // A line in a talk step's own place keeps how that step shows and what it asks. Any other line is a plain one.
        bool own = template.Step == at, replaces = own && then != ConversationThen.Before;
        bool asks = own && then == ConversationThen.Instead;
        return template.Parameters.Select(parameter =>
        {
            object value = parameter.Name switch
            {
                "MessageId" or "MessageID" => key,
                "ChoiceNumber" when !asks => 0,
                "ChoiceLabel1" or "ChoiceLabel2" or "ChoiceLabel3" or "ChoiceLabel4" when !asks => 0,
                "ASName" when !replaces => "",
                "IsNotOpenIfSkipedMostRecent" when !replaces => false,
                "IsWaitEnd" when !replaces => true,
                "IsCloseDialog" when !replaces || then == ConversationThen.End => true,
                _ => parameter.Value,
            };
            return new FlowParameter(parameter.Name, value);
        }).ToList();
    }
}
