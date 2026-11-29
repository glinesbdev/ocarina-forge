using System.Globalization;
using System.Text;
using System.Text.Json;

namespace OcarinaForge.Project;

/// <summary>Converts the dump's event flows and timelines to C# scripts on the runtime in the addon.</summary>
public static class EventScripts
{
    const string OutputVersion = "event-scripts-2";
    public const string Folder = "res://events";
    public const string Resources = Folder + "/resources.json";

    /// <summary>Names a generated class cannot take: they would hide a namespace, a runtime type, or a member.</summary>
    static readonly HashSet<string> Reserved = new(StringComparer.OrdinalIgnoreCase)
    {
        "System", "Godot", "OcarinaForge", "Task", "Variant", "RefCounted", "EventCall", "IEventHost",
        "UnimplementedEventHost", "EventFlow", "FlowRun", "EventTimeline", "TimelineClipCall", "EntryPoints", "Enter",
        "Step", "Default", "Run", "Duration", "SubTimelines", "Clips", "Argument", "Play", "Equals", "ToString",
        "GetType", "GetHashCode", "Dispose", "Free", "Call", "Get", "Set", "Connect", "Notification",
    };

    public sealed record Source(string Name, string ClassName, string Path)
    {
        public string ResPath => $"{Folder}/{ClassName}.cs";
    }

    /// <summary>What one script refers to. Each list is sorted and without repeats.</summary>
    public sealed record ScriptResources(string[] Actors, string[] Actions, string[] Queries, string[] Text,
        string[] Animations, string[] Cameras, string[] Sounds);

    public sealed record Result(Dictionary<string, ManifestEntry> Files, int Written, int Skipped,
        Dictionary<string, ScriptResources> Scripts, List<string> Warnings);

    /// <summary>One file per flow name. A name with a product version replaces the file without one.</summary>
    public static List<Source> Discover(DumpFolder dump)
    {
        var newest = new SortedDictionary<string, (int Version, string Path)>(StringComparer.Ordinal);
        foreach (string path in dump.Files("Event/EventFlow", "*.bfevfl*").Order(StringComparer.Ordinal))
        {
            // Npc_Name.bfevfl.zs or Npc_Name.110.bfevfl.zs
            var parts = Path.GetFileName(path).Split('.');
            int version = parts.Length > 2 && int.TryParse(parts[1], out int value) ? value : 0;
            if (!newest.TryGetValue(parts[0], out var held) || version > held.Version) newest[parts[0]] = (version, path);
        }
        var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        return newest.Select(pair =>
        {
            string stem = Identifier(pair.Key);
            string name = stem;
            for (int suffix = 2; !taken.Add(name); suffix++) name = $"{stem}_{suffix}";
            return new Source(pair.Key, name, pair.Value.Path);
        }).ToList();
    }

    public static string Identifier(string name)
    {
        var text = new StringBuilder();
        foreach (char c in name) text.Append(char.IsAsciiLetterOrDigit(c) ? c : '_');
        if (text.Length == 0 || char.IsAsciiDigit(text[0])) text.Insert(0, "Event_");
        string result = text.ToString();
        // A capital letter keeps a name from being a C# keyword.
        if (char.IsAsciiLetterLower(result[0])) result = char.ToUpperInvariant(result[0]) + result[1..];
        return Reserved.Contains(result) ? result + "_Script" : result;
    }

    public static Result Export(DumpFolder dump, ManifestDocument? existing, string projectDir)
    {
        var sources = Discover(dump);
        var classes = sources.ToDictionary(source => source.Name, source => source.ClassName, StringComparer.Ordinal);
        var files = new Dictionary<string, ManifestEntry>(StringComparer.Ordinal);
        var resources = new Dictionary<string, ScriptResources>(StringComparer.Ordinal);
        var warnings = new List<string>();
        int written = 0, skipped = 0;
        if (sources.Count == 0) return new Result(files, 0, 0, resources, warnings);

        string folder = ProjectPaths.Disk(projectDir, Folder);
        Directory.CreateDirectory(folder);
        // The scripts come from the game's data. Keep them out of git, also in projects with an older root .gitignore.
        string ignore = Path.Combine(folder, ".gitignore");
        if (!File.Exists(ignore))
        {
            RunJournal.Writing(ignore);
            File.WriteAllText(ignore, "*\n");
        }

        foreach (var source in sources)
        {
            EventFile file;
            try
            {
                file = EventFlowReader.Read(dump.Read(source.Path));
                if (file.Flowcharts.Count + file.Timelines.Count != 1)
                    throw new ImportException("expected one flowchart or one timeline");
            }
            catch (ImportException ex)
            {
                warnings.Add($"{source.Path}: {ex.Message}");
                continue;
            }
            resources[source.ClassName] = Collect(file);
            // A new or removed flow changes how calls to it are written, so the class list is part of the hash.
            var called = Calls(file).Select(name => $"{name}={classes.GetValueOrDefault(name)}");
            string hash = SourceHash.Of(dump, [source.Path], $"{OutputVersion}|{source.ClassName}|{string.Join(",", called)}");
            files[source.ResPath] = new ManifestEntry { Kind = "event-script", Sources = [source.Path], Hash = hash };
            if (ManifestStore.Current(existing, source.ResPath, hash, projectDir))
            {
                skipped++;
                continue;
            }
            string code = file.Flowcharts.Count == 1
                ? Flow(source, file.Flowcharts[0], classes, warnings)
                : TimelineScript(source, file.Timelines[0]);
            string script = ProjectPaths.Disk(projectDir, source.ResPath);
            RunJournal.Writing(script);
            File.WriteAllText(script, code, new UTF8Encoding(false));
            written++;
        }
        RunJournal.Writing(ProjectPaths.Disk(projectDir, Resources));
        File.WriteAllText(ProjectPaths.Disk(projectDir, Resources), JsonSerializer.Serialize(
            resources.OrderBy(pair => pair.Key, StringComparer.Ordinal).ToDictionary(pair => pair.Key, pair => pair.Value),
            new JsonSerializerOptions { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase }) + "\n");
        return new Result(files, written, skipped, resources, warnings);
    }

    static IEnumerable<string> Calls(EventFile file) => file.Flowcharts.SelectMany(chart => chart.Events.Select(item => item switch
    {
        SubFlowEvent call => call.Flowchart,
        SubFlowSwitchEvent call => call.Flowchart,
        _ => "",
    })).Where(name => name.Length > 0).Distinct().Order(StringComparer.Ordinal);

    public static ScriptResources Collect(EventFile file)
    {
        var actors = new SortedSet<string>(StringComparer.Ordinal);
        var actions = new SortedSet<string>(StringComparer.Ordinal);
        var queries = new SortedSet<string>(StringComparer.Ordinal);
        var text = new SortedSet<string>(StringComparer.Ordinal);
        var animations = new SortedSet<string>(StringComparer.Ordinal);
        var cameras = new SortedSet<string>(StringComparer.Ordinal);
        var sounds = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var chart in file.Flowcharts)
        {
            foreach (var actor in chart.Actors) actors.Add(actor.Name);
            foreach (var item in chart.Events)
            {
                if (item is ActionEvent action) Call(actions, action.Action, action.Parameters);
                if (item is SwitchEvent query) Call(queries, query.Query, query.Parameters);
            }
        }
        foreach (var timeline in file.Timelines)
        {
            foreach (var actor in timeline.Actors) actors.Add(actor.Name);
            foreach (var clip in timeline.Clips) Call(actions, clip.Action, clip.Parameters);
            foreach (var shot in timeline.OneShots) Call(actions, shot.Action, shot.Parameters);
        }
        return new ScriptResources([.. actors], [.. actions], [.. queries], [.. text], [.. animations], [.. cameras], [.. sounds]);

        void Call(SortedSet<string> kind, string name, IReadOnlyList<FlowParameter> parameters)
        {
            kind.Add(name);
            foreach (var parameter in parameters)
            {
                if (parameter.Value is not string value || value.Length == 0) continue;
                if (parameter.Name is "MessageId" or "MessageID") text.Add(value);
                else if (parameter.Name == "ASName") animations.Add(value);
                else if (parameter.Name == "SceneName" && name.Contains("Camera", StringComparison.Ordinal)) cameras.Add(value);
                else if (parameter.Name is "SLinkKey" or "BGMName") sounds.Add(value);
            }
        }
    }

    static StringBuilder Header(Source source, string baseClass)
    {
        var code = new StringBuilder();
        code.Append("// Generated by Ocarina Forge from ").Append(source.Path).Append(". Do not share or commit.\n")
            .Append("using Godot;\nusing System.Threading.Tasks;\n\n")
            .Append("namespace OcarinaForge.Events;\n\n")
            .Append("public partial class ").Append(source.ClassName).Append(" : ").Append(baseClass).Append("\n{\n");
        return code;
    }

    static string Flow(Source source, Flowchart chart, Dictionary<string, string> classes, List<string> warnings)
    {
        var code = Header(source, "EventFlow");
        code.Append("    public override string[] EntryPoints => ")
            .Append(Strings(chart.EntryPoints.Select(entry => entry.Name))).Append(";\n\n");
        code.Append("    protected override int Enter(string entry, Godot.Collections.Dictionary variables)\n    {\n")
            .Append("        switch (entry)\n        {\n");
        foreach (var entry in chart.EntryPoints)
        {
            code.Append("            case ").Append(Quote(entry.Name)).Append(":\n");
            foreach (var variable in entry.Variables)
                code.Append("                Default(variables, ").Append(Quote(variable.Name)).Append(", ")
                    .Append(Value(variable.Value)).Append(");\n");
            code.Append("                return ").Append(entry.Event).Append(";\n");
        }
        code.Append("            default:\n                return -1;\n        }\n    }\n\n");

        // Steps that wait for nothing still return a task, so the method is async as a whole.
        code.Append("#pragma warning disable CS1998\n")
            .Append("    protected override async Task<int> Step(int step, FlowRun run)\n    {\n")
            .Append("        switch (step)\n        {\n");
        // Parameters are built in methods of their own. Inline, a debug build keeps every temporary of every step on
        // the stack of Step, and a flow that calls itself overflows it.
        var builders = new StringBuilder();
        int step = 0;
        for (int index = 0; index < chart.Events.Count; index++)
        {
            var item = chart.Events[index];
            step = index;
            code.Append("            case ").Append(index).Append(": // ").Append(Comment(item.Name)).Append('\n');
            switch (item)
            {
                case ActionEvent action:
                    Line($"await run.Action({Actor(action.Actor)}, {Quote(action.Action)}, {Built(action.Parameters)});");
                    Line($"return {action.Next};");
                    break;
                case SwitchEvent query:
                    Branch($"await run.Query({Actor(query.Actor)}, {Quote(query.Query)}, {Built(query.Parameters)})",
                        query.Cases);
                    break;
                case SubFlowEvent call:
                    Line($"await run.Call({Target(call.Flowchart)}, {Quote(call.Entry)}, {Built(call.Parameters)});");
                    Line($"return {call.Next};");
                    break;
                case SubFlowSwitchEvent call:
                    Branch($"await run.Call({Target(call.Flowchart)}, {Quote(call.Entry)}, {Built(call.Parameters)})",
                        call.Cases);
                    break;
                case ForkEvent fork:
                    Line($"await run.Fork({string.Join(", ", fork.Branches.Prepend(fork.Join))});");
                    Line($"return {fork.Join};");
                    break;
                case JoinEvent join:
                    Line($"return {join.Next};");
                    break;
                case ReturnEvent end:
                    Line($"return run.Return(0x{end.Value:x8}u);");
                    break;
                default:
                    throw new InvalidOperationException($"no script for {item.GetType().Name}");
            }
        }
        code.Append("            default:\n                return -1;\n        }\n    }\n")
            .Append(builders).Append("}\n");
        return code.ToString();

        string Built(IReadOnlyList<FlowParameter> parameters)
        {
            if (parameters.Count == 0) return Parameters(parameters);
            string method = $"Parameters_{step}";
            builders.Append("\n    static Godot.Collections.Dictionary ").Append(method)
                .Append("(FlowRun run) =>\n        ").Append(Parameters(parameters)).Append(";\n");
            return $"{method}(run)";
        }

        void Line(string text) => code.Append("                ").Append(text).Append('\n');

        // A value with no case ends the flow.
        void Branch(string value, IReadOnlyList<SwitchCase> cases)
        {
            Line($"return ({value}) switch");
            Line("{");
            foreach (var option in cases.DistinctBy(option => option.Value))
                Line($"    {option.Value}u => {option.Next},");
            Line("    _ => -1,");
            Line("};");
        }

        string Actor(int index) => $"{Quote(chart.Actors[index].Name)}, {Quote(chart.Actors[index].SubName)}";

        string Target(string flowchart)
        {
            if (flowchart.Length == 0 || flowchart == chart.Name) return "null";
            if (classes.TryGetValue(flowchart, out var name)) return $"new {name}()";
            warnings.Add($"{source.Path}: calls {flowchart}, which is not in the dump");
            return $"run.Missing({Quote(flowchart)})";
        }
    }

    static string TimelineScript(Source source, Timeline timeline)
    {
        var code = Header(source, "EventTimeline");
        code.Append("    public override float Duration => ").Append(Float(timeline.Duration)).Append(";\n\n")
            .Append("    public override string[] SubTimelines => ").Append(Strings(timeline.SubTimelines)).Append(";\n\n")
            .Append("    public override TimelineClipCall[] Clips() => new TimelineClipCall[]\n    {\n");
        var clips = timeline.Clips.Select(clip => (clip.Start, clip.Duration, clip.Actor, clip.Action, clip.Parameters))
            .Concat(timeline.OneShots.Select(shot => (Start: shot.Time, Duration: 0f, shot.Actor, shot.Action, shot.Parameters)));
        foreach (var (start, duration, actor, action, parameters) in clips)
            code.Append("        new(").Append(Float(start)).Append(", ").Append(Float(duration)).Append(", ")
                .Append(Quote(timeline.Actors[actor].Name)).Append(", ").Append(Quote(timeline.Actors[actor].SubName))
                .Append(", ").Append(Quote(action)).Append(", ").Append(Parameters(parameters, inTimeline: true))
                .Append("),\n");
        code.Append("    };\n}\n");
        return code.ToString();
    }

    static string Parameters(IReadOnlyList<FlowParameter> parameters, bool inTimeline = false)
    {
        if (parameters.Count == 0) return "new Godot.Collections.Dictionary()";
        return "new Godot.Collections.Dictionary { " + string.Join(", ", parameters.Select(parameter =>
            $"[{Quote(parameter.Name)}] = {Value(parameter.Value, inTimeline)}")) + " }";
    }

    static string Value(object value, bool inTimeline = false) => value switch
    {
        int number => number.ToString(CultureInfo.InvariantCulture),
        bool flag => flag ? "true" : "false",
        float number => Float(number),
        string text => Quote(text),
        int[] numbers => $"new int[] {{ {string.Join(", ", numbers.Select(item => Value(item)))} }}",
        float[] numbers => $"new float[] {{ {string.Join(", ", numbers.Select(Float))} }}",
        string[] texts => Strings(texts),
        // Godot has no packed array of bools.
        bool[] flags => $"new Godot.Collections.Array {{ {string.Join(", ", flags.Select(item => Value(item)))} }}",
        FlowArgument argument => inTimeline ? $"Argument({Quote(argument.Name)})" : $"run.Argument({Quote(argument.Name)})",
        FlowActorReference actor => Strings([actor.Name, actor.SubName]),
        _ => throw new InvalidOperationException($"no literal for {value.GetType().Name}"),
    };

    static string Strings(IEnumerable<string> values) => $"new string[] {{ {string.Join(", ", values.Select(Quote))} }}";

    static string Float(float value) =>
        float.IsNaN(value) ? "float.NaN"
        : float.IsPositiveInfinity(value) ? "float.PositiveInfinity"
        : float.IsNegativeInfinity(value) ? "float.NegativeInfinity"
        : value.ToString("R", CultureInfo.InvariantCulture) + "f";

    public static string Quote(string text)
    {
        var literal = new StringBuilder("\"");
        foreach (char c in text)
        {
            if (c is '"' or '\\') literal.Append('\\').Append(c);
            // Control characters and the two Unicode line separators would break the line.
            else if (char.IsControl(c) || c is '\u2028' or '\u2029') literal.Append("\\u").Append(((int)c).ToString("x4"));
            else literal.Append(c);
        }
        return literal.Append('"').ToString();
    }

    static string Comment(string text) => new(text.Select(c => char.IsControl(c) || c is '\u2028' or '\u2029' ? ' ' : c).ToArray());
}
