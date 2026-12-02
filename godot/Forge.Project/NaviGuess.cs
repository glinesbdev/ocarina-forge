using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>
/// A best guess at which of Navi's lines a conversation's balloon step says. The game finds the line from the step's
/// <c>Index</c> by a table inside its program that the dump does not hold, so this only reads one link the data does
/// have: a balloon entry whose condition names a flag that the conversation itself checks or sets.
/// </summary>
public static class NaviGuess
{
    /// <summary>One balloon entry that shares a flag with the conversation.</summary>
    /// <param name="Entry">The entry's name in the game's balloon table, as <c>HyruleCastle002</c>.</param>
    /// <param name="Label">The first line of the entry in <c>EventFlowMsg/NaviChat</c> (an entry may hold several).</param>
    /// <param name="Score">2 for each flag the conversation checks, 1 for each it sets.</param>
    /// <param name="Flags">The shared flags.</param>
    public sealed record Pick(string Entry, string Label, int Lines, int Score, IReadOnlyList<string> Flags);

    sealed record Entry(string Name, IReadOnlyList<string> Labels, IReadOnlyList<string> Flags);

    static readonly object Gate = new();
    static string? _forDump;
    static List<Entry>? _entries;

    /// <summary>The entries that share a flag with the chart, best first. Empty when there is no link.</summary>
    public static List<Pick> For(DumpFolder dump, Flowchart chart)
    {
        var all = Entries(dump);
        var checks = new HashSet<string>(StringComparer.Ordinal);
        var sets = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in chart.Events)
        {
            switch (item)
            {
                case SwitchEvent query:
                    foreach (var name in FlagNames(query.Parameters)) checks.Add(name);
                    break;
                case ActionEvent { Action: GameFlow.SetFlag } action:
                    foreach (var name in FlagNames(action.Parameters)) sets.Add(name);
                    break;
            }
        }
        var picks = new List<Pick>();
        foreach (var entry in all)
        {
            var shared = entry.Flags.Where(flag => checks.Contains(flag) || sets.Contains(flag)).Distinct().ToList();
            if (shared.Count == 0 || entry.Labels.Count == 0) continue;
            int score = shared.Sum(flag => checks.Contains(flag) ? 2 : 1);
            picks.Add(new Pick(entry.Name, entry.Labels[0], entry.Labels.Count, score, shared));
        }
        return [.. picks.OrderByDescending(pick => pick.Score).ThenBy(pick => pick.Entry, StringComparer.Ordinal)];
    }

    static IEnumerable<string> FlagNames(IReadOnlyList<FlowParameter> parameters) =>
        parameters.Where(item => item.Name == "GameDataName" && item.Value is string { Length: > 0 }).Select(item => (string)item.Value!);

    static List<Entry> Entries(DumpFolder dump)
    {
        lock (Gate)
        {
            if (_entries is not null && _forDump == dump.Root) return _entries;
            var found = new List<Entry>();
            try
            {
                var archive = new SarcArchive(dump.Read("Pack/NaviBallonMess.pack.zs"));
                foreach (string name in archive.Names.Order(StringComparer.Ordinal))
                {
                    if (!name.EndsWith(".bgyml", StringComparison.Ordinal) || !archive.TryRead(name, out var data)) continue;
                    string stem = name[(name.LastIndexOf('/') + 1)..].Split('.')[0];
                    if (stem.EndsWith("Base", StringComparison.Ordinal)) continue;
                    var flags = new List<string>();
                    var labels = new List<string>();
                    Collect(Byml.Load(data), flags, labels);
                    found.Add(new Entry(stem, labels, flags));
                }
            }
            catch (Exception)
            {
                found.Clear();
            }
            _forDump = dump.Root;
            return _entries = found;
        }
    }

    static void Collect(object? node, List<string> flags, List<string> labels)
    {
        switch (node)
        {
            case Dictionary<string, object> map:
                foreach (var (key, value) in map)
                {
                    if (key.StartsWith("GameDataPath", StringComparison.Ordinal) && value is string { Length: > 0 } flag) flags.Add(flag);
                    else if (key == "Label" && value is string { Length: > 0 } label) labels.Add(label);
                    else Collect(value, flags, labels);
                }
                break;
            case List<object> list:
                foreach (var item in list) Collect(item, flags, labels);
                break;
        }
    }
}
