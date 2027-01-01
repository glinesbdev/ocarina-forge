using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>
/// The logic of a door the game has no module for that a mod could name as it is: one with bars that wait for flags. The nodes are those of
/// the game's own module, read from the dump, with its inputs given: a module of its own can take none from a group.
/// </summary>
public static class DungeonDoorLogic
{
    /// <summary>What an input takes: another node's output, or a value (with no node).</summary>
    sealed record Source(Node? From, int Output, object? Value);

    sealed class Input(string name, object own, bool told, List<Source> sources)
    {
        public string Name => name;
        public object Own => own;
        public bool Told { get; set; } = told;
        public List<Source> Sources { get; set; } = sources;
    }

    sealed record Node(string Class, IReadOnlyList<(string, string)> Texts, List<Input> Inputs, IReadOnlyList<string> Outputs)
    {
        public bool Or => Class == "OperateOR";
        public bool And => Class is "OperateAND" or "OperateANDPulse";

        /// <summary>It has what <see cref="LogicModuleWriter"/> does not write. None of the nodes a door needs does.</summary>
        public bool Odd { get; init; }
    }

    /// <summary>The nodes of a module of the game's with its inputs given.</summary>
    /// <param name="given">As <see cref="DoorPlan.Inputs"/>.</param>
    /// <param name="without">The pieces that are not there: their nodes go, and what only they asked for.</param>
    public static IReadOnlyList<LogicNode> Nodes(AinbFile module, IReadOnlyDictionary<string, object> given, IReadOnlySet<string> without)
    {
        var nodes = new Dictionary<int, Node>();
        var added = new List<Node>();
        foreach (var node in module.Nodes.Where(node => node.Kind is not (104 or 204)))
            nodes[node.Index] = new Node(node.Name, [.. node.Params.Where(param => param.Type == "string").Select(param => (param.Name, (string)param.Value!))], [],
                [.. node.Outputs.Select(output => output.Type == "bool" ? output.Name : $"{output.Type}:{output.Name}")])
            {
                Odd = node.Kind != 0 || node.Params.Any(param => param.Type != "string") || node.Outputs.Any(output => output.Type is not ("bool" or "int" or "float"))
                    || node.Inputs.Any(input => input.OnBlackboard || input.FromExpression || input.Value is not (int or bool or float or string)),
            };
        // What each input of the module is given, made once however many take it.
        var made = new Dictionary<string, Source>(StringComparer.Ordinal);
        foreach (var node in module.Nodes.Where(node => nodes.ContainsKey(node.Index)))
            foreach (var input in node.Inputs)
            {
                var sources = (input.Sources.Count > 0 ? input.Sources : input.From >= 0 ? [(input.From, input.Output)] : []).Select(source => From(source.From, source.Output)).ToList();
                nodes[node.Index].Inputs.Add(new Input(input.Name, input.Value!, sources.Count == 0 && input.Flags == 0x00800000, sources));
            }
        var all = module.Nodes.Where(node => nodes.ContainsKey(node.Index)).Select(node => nodes[node.Index]).Concat(added)
            .Where(node => !node.Texts.Any(text => text.Item1 == "InstanceName" && without.Contains(text.Item2))).ToList();
        if (without.Count > 0 && all.Any(node => node.Inputs.Any(input => input.Sources.Any(source => source.From is { } from && !all.Contains(from)))))
            throw new ImportException($"{module.Name}: another piece of the door needs the one that is left out");
        while (all.Aggregate(false, (changed, node) => Fold(node) | changed)) { }
        all = Needed(all);
        if (all.Find(node => node.Odd) is { } odd) throw new ImportException($"{module.Name} has a node {odd.Class} Forge does not know how to write");

        int At(Node node) => all.IndexOf(node);
        return [.. all.Select(node => new LogicNode(node.Class, node.Texts, [.. node.Inputs.Select(input => input.Sources switch
        {
            [] => new LogicInput(input.Name, input.Own) { Told = input.Told },
            [{ From: null } only] => new LogicInput(input.Name, only.Value!) { Told = true },
            [var only] => new LogicInput(input.Name, input.Own, At(only.From!), only.Output),
            _ => new LogicInput(input.Name, input.Own) { Sources = [.. input.Sources.Select(source => (At(source.From!), source.Output))] },
        })], node.Outputs))];

        Source From(int index, int output)
        {
            if (nodes.TryGetValue(index, out var node)) return new Source(node, output, null);
            string name = module.Nodes[index].Params.FirstOrDefault(param => param.Name == "Name")?.Value as string ?? "";
            if (made.TryGetValue(name, out var found)) return found;
            if (!given.TryGetValue(name, out object? value)) throw new ImportException($"{module.Name} takes {name}, which Forge does not know");
            return made[name] = value is IReadOnlyList<string> flags ? Until(flags) : new Source(null, 0, value);
        }

        // Yes until all of the flags are on, as the game asks for its own.
        Source Until(IReadOnlyList<string> flags)
        {
            var asked = flags.Distinct(StringComparer.Ordinal).Select(flag =>
            {
                var on = LogicModuleWriter.FlagIsOn(flag);
                return new Node(on.Class, on.Texts, [.. on.Inputs.Select(input => new Input(input.Name, input.Value, false, []))], on.Outputs);
            }).ToList();
            added.AddRange(asked);
            var not = asked.Count == 1
                ? new Node("OperateInvertBool", [], [new Input("Bool", false, false, [new Source(asked[0], 0, null)])], ["Bool"])
                : new Node("OperateAND", [], [new Input("BoolMulti", false, false, [.. asked.Select(node => new Source(node, 0, null))]), new Input("UpdateOnce", false, false, [])], ["False", "True"]);
            added.Add(not);
            return new Source(not, 0, null);
        }
    }

    /// <summary>Takes the values that are known out of a node's inputs. Yes when something changed.</summary>
    static bool Fold(Node node)
    {
        bool changed = false;
        foreach (var input in node.Inputs)
        {
            for (int i = 0; i < input.Sources.Count; i++)
                if (input.Sources[i].From is { } from && Known(from, input.Sources[i].Output) is { } value)
                {
                    input.Sources[i] = new Source(null, 0, value);
                    changed = true;
                }
            // (what changes nothing of what several give together; the last one stays, and is what they give)
            if (input.Name == "BoolMulti" && (node.Or || node.And))
                while (input.Sources.Count > 1 && input.Sources.FindIndex(source => source is { From: null, Value: bool known } && known == node.And) is >= 0 and var at)
                {
                    input.Sources.RemoveAt(at);
                    changed = true;
                }
        }
        return changed;
    }

    /// <summary>What a node gives whatever happens, or null when that is not known.</summary>
    static object? Known(Node node, int output)
    {
        bool? of = node.Inputs.FirstOrDefault(input => input.Name is "Bool" or "BoolMulti")?.Sources is { Count: > 0 } sources
            ? sources is [{ From: null, Value: bool only }] ? only
                : node.Or && sources.Any(source => source is { From: null, Value: true }) ? true
                : node.And && sources.Any(source => source is { From: null, Value: false }) ? false : null
            : null;
        if (of is not { } value) return null;
        return node.Class switch
        {
            "OperateInvertBool" => !value, "HoldGeneralDelayBool" => value, "OperateOR" or "OperateAND" => output == 1 ? value : !value, _ => null,
        };
    }

    /// <summary>Those that do something in the game, and what they ask.</summary>
    static List<Node> Needed(List<Node> all)
    {
        var kept = new HashSet<Node>(ReferenceEqualityComparer.Instance);
        void Keep(Node node)
        {
            if (!kept.Add(node)) return;
            foreach (var source in node.Inputs.SelectMany(input => input.Sources)) if (source.From is { } from) Keep(from);
        }
        foreach (var node in all.Where(node => node.Texts.Any(text => text.Item1 == "InstanceName"))) Keep(node);
        return [.. all.Where(kept.Contains)];
    }
}
