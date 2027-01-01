using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>What a node of an actor takes in a logic module.</summary>
/// <param name="Type">As <see cref="AinbInput.Type"/>: bool, int, float, string or userdefined.</param>
/// <param name="Default">What the class has by itself, as some module of the game has it. Null when every module says or feeds it.</param>
public sealed record LogicPin(string Name, string Type, object? Default);

/// <summary>A logic class of an actor as the game's modules have it: every node of one class takes and gives the same, in the same order.</summary>
/// <param name="Appears">The game itself makes an actor of this class come and go by its logic (it feeds <c>Logic_Create</c>).</param>
public sealed record LogicShape(string Class, IReadOnlyList<LogicPin> Inputs, IReadOnlyList<(string Type, string Name)> Outputs, bool Appears)
{
    /// <summary>Forge can write a node of it: nothing it takes or gives is a value of the game's own making.</summary>
    public bool Plain => Inputs.All(input => input.Type is "bool" or "int" or "float") && Outputs.All(output => output.Type is "bool" or "int" or "float");

    /// <summary>The place of an output among those of its type, or -1.</summary>
    public int Output(string name)
    {
        string? type = Outputs.FirstOrDefault(output => output.Name == name).Type;
        return type is null ? -1 : Outputs.Where(output => output.Type == type).TakeWhile(output => output.Name != name).Count();
    }

    public LogicPin? Input(string name) => Inputs.FirstOrDefault(input => input.Name == name);
}

/// <summary>
/// Which logic class an actor's node has in a module, and what such a node takes and gives. The class is named by the actor's own files:
/// the <c>ActorLogicNodeRef</c> of its <c>ActorParam</c> or of one that is its <c>$parent</c>. The rest is read once from the game's modules
/// (<c>Logic/*.ainb</c>). Counted over the whole dump in <c>docs/formats/behaviour-and-logic.md</c>, "Which class an actor has".
/// </summary>
public static class ActorLogic
{
    static readonly Dictionary<(string Dump, string Actor), string?> Classes = [];
    static readonly Dictionary<string, Lazy<IReadOnlyDictionary<string, LogicShape>>> Known = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The logic class of an actor, such as <c>ActorLogicShutter</c>, or null for one that has none. Kept for the session.</summary>
    public static string? ClassOf(DumpFolder dump, string actor)
    {
        lock (Classes)
            if (Classes.TryGetValue((dump.Root, actor), out string? known)) return known;
        string? found;
        try { found = Read(dump, actor); }
        catch (ImportException) { found = null; }
        lock (Classes) Classes[(dump.Root, actor)] = found;
        return found;
    }

    static string? Read(DumpFolder dump, string actor)
    {
        if (!CharacterEdits.ValidName(actor)) return null;
        string pack = $"Pack/Actor/{actor}.pack.zs";
        if (!dump.Exists(pack)) pack = pack[..^3];
        if (!dump.Exists(pack)) return null;
        // (Work/Logic/NodeDefinition/Node/<class>.aidefn)
        return ActorBehaviour.Components(new SarcArchive(dump.Read(pack)), actor).TryGetValue("ActorLogicNodeRef", out string? file)
            && Path.GetFileNameWithoutExtension(file) is { Length: > 0 } name ? name : null;
    }

    /// <summary>The logic classes of actors, read from all of the game's modules at the first call and kept: about a second's work.</summary>
    public static IReadOnlyDictionary<string, LogicShape> Shapes(DumpFolder dump) => Of(dump).Value;

    /// <summary>Whether <see cref="Shapes"/> is read already.</summary>
    public static bool Ready(DumpFolder dump) => Of(dump).IsValueCreated;

    static Lazy<IReadOnlyDictionary<string, LogicShape>> Of(DumpFolder dump)
    {
        lock (Known)
        {
            if (!Known.TryGetValue(dump.Root, out var found)) Known[dump.Root] = found = new(() => ReadAll(dump));
            return found;
        }
    }

    static IReadOnlyDictionary<string, LogicShape> ReadAll(DumpFolder dump)
    {
        var shapes = new Dictionary<string, LogicShape>(StringComparer.Ordinal);
        foreach (string file in dump.Files("Logic", "*.ainb").Order(StringComparer.Ordinal))
        {
            AinbFile module;
            try { module = AinbFile.Read(dump.Read(file)); }
            catch (ImportException) { continue; } // (one this Forge cannot read says nothing)
            foreach (var node in module.Nodes)
            {
                if (node.Kind != 0 || !node.Name.StartsWith("ActorLogic", StringComparison.Ordinal)) continue;
                bool appears = node.Inputs.Any(input => input.Name == "Logic_Create" && (input.From >= 0 || input.Sources.Count > 0));
                if (!shapes.TryGetValue(node.Name, out var shape))
                {
                    shapes[node.Name] = new LogicShape(node.Name, [.. node.Inputs.Select(input => new LogicPin(input.Name, input.Type, Own(input)))],
                        [.. node.Outputs], appears);
                    continue;
                }
                // (most nodes say nothing new)
                bool same = shape.Inputs.Count == node.Inputs.Count;
                if ((!appears || shape.Appears) && !(same && shape.Inputs.Where((input, i) => input.Default is null && Own(node.Inputs[i]) is not null).Any())) continue;
                shapes[node.Name] = shape with
                {
                    Appears = shape.Appears || appears,
                    Inputs = !same ? shape.Inputs : [.. shape.Inputs.Select((input, i) => input.Default is null ? input with { Default = Own(node.Inputs[i]) } : input)],
                };
            }
        }
        return shapes;
    }

    /// <summary>A constant that is the class's own is marked so. One a module says for the node has another mark.</summary>
    static object? Own(AinbInput input) => input is { From: -1, Flags: 0x01800000, Type: not "userdefined" } ? input.Value : null;
}
