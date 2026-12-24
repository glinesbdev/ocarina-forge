using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>A sound or a piece of music that the game's own events play by name.</summary>
/// <param name="Scenes">The events that do, by name: the best word there is of what it sounds like.</param>
public sealed record EventSound(string Name, bool Music, IReadOnlyList<string> Scenes)
{
    /// <summary>The file it plays, empty when that is not known; how long that is; and whether it goes on until it is stopped.</summary>
    public string File { get; init; } = "";
    public double Seconds { get; init; }
    public bool Loops { get; init; }

    /// <summary>Its length and its file, whose name often says more than its own.</summary>
    public string What => File.Length == 0 ? "" : FormattableString.Invariant($"{Seconds:0.0} s{(Loops ? ", goes on" : "")}, file {File}");

    /// <summary>The first events that play it, and how many more do.</summary>
    public string Where => string.Join(", ", Scenes.Take(2)) + (Scenes.Count > 2 ? $" and {Scenes.Count - 2} more" : "");
}

/// <summary>
/// The names a cutscene can play the game's sounds and music by. The game has no list of them that Forge reads: they are
/// those its events give to the sound system, whose steps a cutscene uses too. A sound that belongs to a character or an
/// object (another actor's) is not among them, for the sound system does not know it.
/// <para>Music is known everywhere. A sound is known only to the events whose bank has it (<see cref="Banks"/>), and an event
/// has one bank, its own or another event's.</para>
/// </summary>
public static class EventSounds
{
    const string System = "SoundSystemActor";

    public static List<EventSound> Read(DumpFolder dump)
    {
        var found = new Dictionary<(string Name, bool Music), SortedSet<string>>();
        var known = Banks(dump)?.Values.SelectMany(names => names).GroupBy(item => item.Key, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.Select(item => item.Value).FirstOrDefault(file => file.Length > 0) ?? "", StringComparer.Ordinal);
        foreach (var source in EventScripts.Discover(dump))
        {
            EventFile file;
            try { file = EventFlowReader.Read(dump.Read(source.Path)); }
            catch (ImportException) { continue; }
            foreach (var (name, music) in In(file))
            {
                if (!music && known?.ContainsKey(name) == false) continue; // (some of the game's steps name a sound that is nowhere)
                if (!found.TryGetValue((name, music), out var scenes)) found[(name, music)] = scenes = new SortedSet<string>(StringComparer.Ordinal);
                scenes.Add(source.Name);
            }
        }
        var pieces = Music(dump);
        return [.. found.OrderBy(item => item.Key.Name, StringComparer.OrdinalIgnoreCase).Select(item =>
        {
            string file = (item.Key.Music ? pieces : known)?.GetValueOrDefault(item.Key.Name) ?? "";
            var wave = file.Length > 0 ? Wave(dump, file) : null;
            return new EventSound(item.Key.Name, item.Key.Music, [.. item.Value]) { File = wave is null ? "" : file, Seconds = wave?.Seconds ?? 0, Loops = wave?.Loops ?? false };
        })];
    }

    static string PathOf(string file) => $"Sound/Resource/Stream/{file}.bwav";

    /// <summary>A sound file of the game's; null when the dump lacks it or it cannot be read.</summary>
    public static SoundWave? Wave(DumpFolder dump, string file)
    {
        try { return dump.Exists(PathOf(file)) ? new SoundWave(dump.Read(PathOf(file))) : null; }
        catch (Exception ex) when (ex is ImportException or IOException) { return null; }
    }

    static SoundBanks? Links(DumpFolder dump)
    {
        string? links = dump.Files("SLink2", "slink2.Product.*.bslnk*").Order(StringComparer.Ordinal).LastOrDefault();
        try { return links is null ? null : new SoundBanks(dump.Read(links)); }
        catch (ImportException) { return null; }
    }

    static Dictionary<string, string> Sounds(DumpFolder dump, Dictionary<string, List<string>> texts) =>
        texts.ToDictionary(item => item.Key, item => item.Value.FirstOrDefault(text => dump.Exists(PathOf(text))) ?? "", StringComparer.Ordinal);

    /// <summary>The file each piece of music begins with, by its name.</summary>
    static Dictionary<string, string>? Music(DumpFolder dump)
    {
        string? path = dump.Files("Sound/Bgm", "bgm.Product.*.byml*").Order(StringComparer.Ordinal).LastOrDefault();
        if (path is null || Links(dump) is not { } links || (dump.ReadByml(path) as Dictionary<string, object?>)?.GetValueOrDefault("BGM") is not Dictionary<string, object?> all) return null;
        var found = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (name, value) in all)
        {
            if (value is not Dictionary<string, object?> music || music.GetValueOrDefault("SLinkUserName") is not string user || links.Of(user) is not { } keys) continue;
            var nodes = (music.GetValueOrDefault("Node") as List<object?> ?? []).OfType<Dictionary<string, object?>>().ToList();
            var next = nodes.Where(node => node.GetValueOrDefault("Type") is "Start").SelectMany(node => node.GetValueOrDefault("Transition") as List<object?> ?? [])
                .OfType<Dictionary<string, object?>>().Select(way => way.GetValueOrDefault("DestinationNode")).ToHashSet();
            var sounds = Sounds(dump, keys);
            foreach (var node in nodes.OrderBy(node => next.Contains(node.GetValueOrDefault("Name")) ? 0 : 1))
                if (node.GetValueOrDefault("Key") is string key && sounds.GetValueOrDefault(key) is { Length: > 0 } file) { found[name] = file; break; }
        }
        return found;
    }

    /// <summary>
    /// The sounds each of the game's events knows, by what a row of its event table names the bank by (<c>SLinkUserName</c>,
    /// or the row itself), each with its file, empty when that is not known. Null when the dump has no such files.
    /// </summary>
    public static Dictionary<string, Dictionary<string, string>>? Banks(DumpFolder dump)
    {
        string? table = dump.Files("RSDB", "EventSetting.Product.*.rstbl.byml*").Order(StringComparer.Ordinal).LastOrDefault();
        if (table is null || Links(dump) is not { } all || dump.ReadByml(table) is not List<object?> rows) return null;
        var banks = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
        foreach (var row in rows.OfType<Dictionary<string, object?>>())
        {
            if (row.GetValueOrDefault("EventXLinkSetting") is not Dictionary<string, object?> link || link.GetValueOrDefault("IsCreateSLink") is not true) continue;
            string name = link.GetValueOrDefault("SLinkUserName") is string { Length: > 0 } other ? other : row.GetValueOrDefault("__RowId") as string ?? "";
            if (!banks.ContainsKey(name) && all.Of(name.StartsWith(User, StringComparison.Ordinal) ? name : User + name) is { Count: > 0 } sounds) banks[name] = Sounds(dump, sounds);
        }
        return banks;
    }

    const string User = "Event_";

    /// <summary>The bank that has the most of some sounds, and those of them it lacks.</summary>
    public static (string? Bank, List<string> Lacks) BankOf(IReadOnlyDictionary<string, Dictionary<string, string>> banks, IReadOnlyList<string> sounds)
    {
        var best = banks.OrderByDescending(bank => sounds.Count(bank.Value.ContainsKey)).ThenBy(bank => bank.Key, StringComparer.Ordinal).FirstOrDefault();
        return best.Value is { } has && sounds.Any(has.ContainsKey) ? (best.Key, [.. sounds.Where(name => !has.ContainsKey(name))]) : (null, [.. sounds]);
    }

    static IEnumerable<(string Name, bool Music)> In(EventFile file) =>
        file.Flowcharts.SelectMany(chart => chart.Events.OfType<ActionEvent>().Where(step => Name(chart.Actors, step.Actor) == System).SelectMany(step => Of(step.Parameters)))
            .Concat(file.Timelines.SelectMany(line => line.Clips.Where(clip => Name(line.Actors, clip.Actor) == System).SelectMany(clip => Of(clip.Parameters))
                .Concat(line.OneShots.Where(shot => Name(line.Actors, shot.Actor) == System).SelectMany(shot => Of(shot.Parameters)))));

    static string Name(IReadOnlyList<FlowActor> actors, int at) => at >= 0 && at < actors.Count ? actors[at].Name : "";

    static IEnumerable<(string, bool)> Of(IReadOnlyList<FlowParameter> parameters) => parameters
        .Where(item => item.Name is "SLinkKey" or "BGMName" && item.Value is string { Length: > 0 }).Select(item => ((string)item.Value!, item.Name == "BGMName"));
}
