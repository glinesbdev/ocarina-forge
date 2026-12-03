using System.Text.RegularExpressions;
using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>A flag a block can listen to: its name, the kind of value it holds, and where it comes from.</summary>
/// <param name="Kind"><c>bool</c>, <c>int</c>, <c>enum</c>, or another kind of the game's list (<c>float</c>, <c>text</c>, <c>struct</c>...).</param>
/// <param name="Group"><c>game</c> (the game's own list), <c>PlayerStatus</c> and other struct paths Longshot documents, or <c>this mod</c>.</param>
/// <param name="Listenable">Whether a flag of this kind has been heard (bool, int, enum): other kinds are listed, marked untested.</param>
public sealed record GameFlag(string Name, string Kind, string Group, bool Listenable);

/// <summary>What the dump's flag list holds, and how many of its flags have a name Forge can offer.</summary>
public sealed record FlagCatalog(IReadOnlyList<GameFlag> Flags, IReadOnlyDictionary<string, int> TableCounts, int TableTotal, int Named)
{
    public static readonly FlagCatalog Empty = new([], new Dictionary<string, int>(), 0, 0);
}

/// <summary>
/// Every flag of the game a script can listen to, by name. The game's flag list (<c>GameData/GameDataList</c>) holds
/// only the hash of each name, so a name is offered when it is found in the dump as text (event flows, behaviour trees,
/// map placements, schedules) or documented by Longshot, and its hash is in the list. The flags are the game's one
/// global table, so a flag can be listened to from any map.
/// </summary>
public static class GameFlagCatalog
{
    /// <summary>The list's part (<c>Bool</c>, <c>Int</c>...) as the kind a block shows.</summary>
    public static string KindOf(string part) => part switch
    {
        "Bool" or "Bool64bitKey" => "bool",
        "Int" or "UInt" or "Int64" or "UInt64" => "int",
        "Enum" => "enum",
        "Float" => "float",
        "BoolExp" => "expression",
        "Struct" => "struct",
        _ when part.EndsWith("Array", StringComparison.Ordinal) => "array",
        _ when part.StartsWith("String", StringComparison.Ordinal) || part.StartsWith("WString", StringComparison.Ordinal) => "text",
        _ => part.ToLowerInvariant(),
    };

    static bool Heard(string kind) => kind is "bool" or "int" or "enum";

    /// <summary>The list's parts and how many flags each holds, from the dump.</summary>
    public static Dictionary<string, int> TableCounts(IReadOnlyDictionary<uint, string> table) =>
        table.GroupBy(pair => pair.Value).OrderByDescending(group => group.Count()).ToDictionary(group => group.Key, group => group.Count());

    static readonly Regex Candidate = new(@"^[A-Za-z_][A-Za-z0-9_.]{2,95}$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>
    /// Reads the dump for names of flags. Slow (the behaviour trees of every actor are read): run it away from the
    /// editor's thread, and keep the result.
    /// </summary>
    /// <param name="documented">Names Longshot documents, such as <c>PlayerStatus.Life</c>, which are struct paths the list does not hold.</param>
    public static FlagCatalog Build(DumpFolder dump, string projectDir, IEnumerable<string> documented, IProgress<string>? progress = null)
    {
        var table = ProjectFlags.Game(dump, out _);
        var found = new Dictionary<string, GameFlag>(StringComparer.Ordinal);

        void Offer(string text)
        {
            if (!Candidate.IsMatch(text) || found.ContainsKey(text)) return;
            if (table.TryGetValue(Murmur3.Hash32(text), out string? part))
            {
                string kind = KindOf(part);
                found[text] = new GameFlag(text, kind, "game", Heard(kind));
            }
        }

        progress?.Report("Reading conversations...");
        foreach (var source in EventScripts.Discover(dump))
        {
            try
            {
                foreach (var chart in EventFlowReader.Read(dump.Read(source.Path)).Flowcharts)
                {
                    foreach (var point in chart.EntryPoints) Strings(point.Variables, Offer);
                    foreach (var item in chart.Events)
                        switch (item)
                        {
                            case ActionEvent action: Strings(action.Parameters, Offer); break;
                            case SwitchEvent query: Strings(query.Parameters, Offer); break;
                        }
                }
            }
            catch (ImportException) { }
        }

        progress?.Report("Reading behaviour trees...");
        void Tree(byte[] data)
        {
            try
            {
                foreach (var node in AinbFile.Read(data).Nodes)
                {
                    foreach (var parameter in node.Params) if (parameter.Value is string text) Offer(text);
                    foreach (var input in node.Inputs) if (input.Value is string text) Offer(text);
                }
            }
            catch (ImportException) { }
        }
        foreach (string path in dump.Files("AI", "*.ainb*")) Tree(dump.Read(path));
        foreach (string path in dump.Files("Pack/Actor", "*.pack*").Concat(dump.Files("Pack", "AI.Global*.pack*")))
        {
            SarcArchive archive;
            try { archive = new SarcArchive(dump.Read(path)); }
            catch (ImportException) { continue; }
            foreach (string name in archive.Names.Where(name => name.EndsWith(".ainb", StringComparison.Ordinal)))
                Tree(archive.Read(name));
        }

        progress?.Report("Reading maps and schedules...");
        void Walk(object? value)
        {
            switch (value)
            {
                case string text: Offer(text); break;
                case List<object?> list: foreach (var item in list) Walk(item); break;
                case Dictionary<string, object?> map: foreach (var item in map.Values) Walk(item); break;
            }
        }
        // One folder a map; each map has its static and dynamic placements.
        string banc = Path.Combine(dump.Romfs, "Banc");
        var maps = Directory.Exists(banc) ? Directory.EnumerateDirectories(banc).Select(item => "Banc/" + Path.GetFileName(item)) : [];
        foreach (string path in maps.SelectMany(map => dump.Files(map, "*.byml*")).Concat(dump.Files("Component/AIScheduleParam", "*.bgyml*")))
        {
            try { Walk(dump.ReadByml(path)); }
            catch (ImportException) { }
        }
        foreach (string path in dump.Files("Pack", "AIScheduleParam*.pack*"))
        {
            SarcArchive archive;
            try { archive = new SarcArchive(dump.Read(path)); }
            catch (ImportException) { continue; }
            foreach (string name in archive.Names.Where(name => name.EndsWith(".bgyml", StringComparison.Ordinal)))
            {
                try { Walk(Byml.Load(archive.Read(name))); }
                catch (ImportException) { }
            }
        }

        foreach (string name in documented) Offer(name);
        // Struct paths: members of the game's structs are not in the list by their own hash, so a documented name is
        // offered as it is, tagged by the struct it belongs to, and the owner's run is what shows it is heard.
        foreach (string name in documented.Where(item => item.Contains('.', StringComparison.Ordinal) && Candidate.IsMatch(item)))
            found[name] = new GameFlag(name, "int", name[..name.IndexOf('.', StringComparison.Ordinal)], true);

        foreach (var flag in ProjectFlags.Read(projectDir).Flags)
            found[flag.Name] = new GameFlag(flag.Name, flag.Number ? "int" : "bool", "this mod", true);

        var flags = found.Values.OrderBy(item => item.Group == "this mod" ? 0 : item.Group == "game" ? 2 : 1)
            .ThenBy(item => item.Group, StringComparer.Ordinal).ThenBy(item => item.Name, StringComparer.Ordinal).ToList();
        return new FlagCatalog(flags, TableCounts(table), table.Count, flags.Count(item => item.Group == "game"));
    }

    static void Strings(IReadOnlyList<FlowParameter> parameters, Action<string> offer)
    {
        foreach (var item in parameters) if (item.Value is string text) offer(text);
    }
}
