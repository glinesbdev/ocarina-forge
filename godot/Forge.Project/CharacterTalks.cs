using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>A conversation a character can have.</summary>
/// <param name="Flow">The flow's name.</param>
/// <param name="Entry">The entry point the game starts, or empty when only the flow is known.</param>
/// <param name="When">What starts it, such as talking to the character, and under which of its states.</param>
public sealed record CharacterTalk(string Flow, string Entry, string When);

/// <summary>
/// The conversations the game starts for an actor: those its schedule names as events, and the flow of its own name.
/// Events started in other ways, such as by a map's logic, are not listed.
/// </summary>
public static class CharacterTalks
{
    /// <param name="rows">The event table's rows from <see cref="EventRows"/>, when many actors are asked about.</param>
    public static List<CharacterTalk> Find(DumpFolder dump, string actor,
        IReadOnlyList<EventScripts.Source>? sources = null,
        IReadOnlyDictionary<string, (string Flow, string Entry)>? rows = null)
    {
        var flows = (sources ?? EventScripts.Discover(dump)).Select(source => source.Name)
            .ToHashSet(StringComparer.Ordinal);
        var found = new List<CharacterTalk>();
        var events = ActorSchedule.Events(dump, actor);
        if (events.Count > 0)
        {
            rows ??= EventRows(dump);
            foreach (var group in events.GroupBy(item => item.Row, StringComparer.Ordinal))
            {
                if (!rows.TryGetValue(group.Key, out var row) || !flows.Contains(row.Flow)) continue;
                string when = string.Join("; ", group.Select(About).Distinct());
                int at = found.FindIndex(talk => talk.Flow == row.Flow && talk.Entry == row.Entry);
                if (at < 0) found.Add(new CharacterTalk(row.Flow, row.Entry, when));
                else found[at] = found[at] with { When = $"{found[at].When}; {when}" };
            }
        }
        // Talking is what the dock is for, so it comes first.
        found = found.OrderBy(talk => talk.When.StartsWith("talk", StringComparison.Ordinal) ? 0 : 1).ToList();
        if (flows.Contains(actor) && found.All(talk => talk.Flow != actor))
            found.Add(new CharacterTalk(actor, "", "the flow with the character's name"));
        return found;

        static string About(ScheduleEvent item)
        {
            string what = item.Kind switch
            {
                "OnPlayerTalk" => "talk",
                "OnNearPlayer" => "coming near",
                "OnActorGathering" => "with others gathered",
                _ => item.Kind,
            };
            return item.Flag.Length == 0 ? what : $"{what}, while {(item.Reversed ? "not " : "")}{item.Flag}";
        }
    }

    /// <summary>The flow and entry point of each row of the newest event table.</summary>
    public static Dictionary<string, (string Flow, string Entry)> EventRows(DumpFolder dump)
    {
        var rows = new Dictionary<string, (string, string)>(StringComparer.Ordinal);
        string? table = dump.Files("RSDB", "EventSetting.Product.*.rstbl.byml*")
            .OrderBy(path => int.TryParse(path.Split('.').ElementAtOrDefault(2), out int version) ? version : 0)
            .LastOrDefault();
        if (table is null || dump.ReadByml(table) is not List<object?> list) return rows;
        foreach (var row in list.OfType<Dictionary<string, object?>>())
        {
            if (row.GetValueOrDefault("__RowId") is not string id
                || row.GetValueOrDefault("FlowchartFileName") is not string file) continue;
            // Work/Event/EventFlow/<name>.evfc
            string flow = file[(file.LastIndexOf('/') + 1)..];
            if (flow.EndsWith(".evfc", StringComparison.Ordinal)) flow = flow[..^".evfc".Length];
            rows[id] = (flow, row.GetValueOrDefault("EntryPointName") as string ?? "");
        }
        return rows;
    }
}
