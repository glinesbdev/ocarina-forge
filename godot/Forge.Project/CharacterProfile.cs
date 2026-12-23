using System.Text.RegularExpressions;

namespace OcarinaForge.Project;

/// <summary>A map a character is placed in.</summary>
/// <param name="Name">The map's name for a list, such as <c>Kokiri Forest</c>.</param>
/// <param name="Age">child, adult or shared.</param>
/// <param name="Banc">The placement file, which opens the map where one is known.</param>
/// <param name="Count">How many times the map places the character.</param>
public sealed record CharacterMap(string Name, string Age, string Banc, int Count);

/// <summary>A clip of the character's model.</summary>
/// <param name="Frames">The clip's length in frames; the game's rate is assumed 30 a second elsewhere in Forge.</param>
public sealed record CharacterClip(string Name, int Frames, bool Loop);

/// <summary>One line a conversation says, with the step that says it.</summary>
public sealed record CharacterLine(string Step, string Text);

/// <summary>A conversation of the character with what it says in English.</summary>
/// <param name="Lines">The lines said from the conversation's entry point, in reading order, at most <see cref="CharacterProfile.MostLines"/>.</param>
/// <param name="LineCount">How many lines the conversation has in all.</param>
/// <param name="Changed">The project changes the conversation (a <c>mod/flows</c> file).</param>
public sealed record CharacterConversation(CharacterTalk Talk, IReadOnlyList<CharacterLine> Lines, int LineCount, bool Changed);

/// <summary>A place in the mod's TypeScript that names the character or one of its flows.</summary>
public sealed record CharacterScriptMention(string File, int Line, string Text);

/// <summary>Everything Forge reads about one character, for the Character tab.</summary>
/// <param name="Walking">Whether its schedule has it walk a rail.</param>
/// <param name="Gait">The clip the walking action names, or empty.</param>
/// <param name="ModelFound">False when the dump holds no model for the actor, so there are no clips to list.</param>
public sealed record CharacterProfile(string Gyaml, string Category, RailWalking Walking, string Gait, bool ModelFound,
    IReadOnlyList<CharacterClip> Clips, IReadOnlyList<CharacterConversation> Conversations,
    IReadOnlyList<CharacterScriptMention> Scripts, IReadOnlyList<CharacterMap> Maps, IReadOnlyList<string> Notes,
    IReadOnlyList<BehaviourTree>? Behaviour = null)
{
    /// <summary>The behaviour trees the dump gives the actor, with an outline of each.</summary>
    public IReadOnlyList<BehaviourTree> Behaviour { get; init; } = Behaviour ?? [];

    /// <summary>The texture names the actor's model's materials give, which the Look section's pictures replace.</summary>
    public IReadOnlyList<string> Textures { get; init; } = [];
}

/// <summary>Where each character of the game is placed, read once from every map.</summary>
public sealed class CharacterIndex
{
    readonly Dictionary<string, List<CharacterMap>> _maps;

    CharacterIndex(Dictionary<string, List<CharacterMap>> maps) => _maps = maps;

    /// <summary>Every character, by name, that some map places.</summary>
    public IReadOnlyList<string> Characters => [.. _maps.Keys.Where(IsCharacter).Order(StringComparer.Ordinal)];

    /// <summary>Every prop, by name, that some map places: a thing of the world with a model (<see cref="IsProp"/>).</summary>
    public IReadOnlyList<string> Props => [.. _maps.Keys.Where(IsProp).Order(StringComparer.Ordinal)];

    /// <summary>The maps that place the actor, by the map's name.</summary>
    public IReadOnlyList<CharacterMap> MapsOf(string gyaml) =>
        _maps.TryGetValue(gyaml, out var found) ? found : [];

    /// <summary>The actor kinds the tab lists as characters: people, enemies, animals and shopkeepers.</summary>
    public static bool IsCharacter(string gyaml) => ActorList.Category(gyaml) is "npc" or "enemy" or "animal";

    /// <summary>
    /// The actor kinds the tab lists as props, when their row names a model: pots, crates, chests, items, furniture. Land
    /// and buildings are not: the game bakes their collision into the map.
    /// </summary>
    public static bool IsProp(string gyaml) => ActorList.Category(gyaml) is "object" or "other";

    /// <summary>Reads each map's placements, so that a map that cannot be read is left out and said so.</summary>
    public static CharacterIndex Read(DumpFolder dump, List<string>? problems = null)
    {
        var maps = new Dictionary<string, List<CharacterMap>>(StringComparer.Ordinal);
        var props = new Dictionary<string, bool>(StringComparer.Ordinal);
        bool HasModel(string gyaml)
        {
            if (!props.TryGetValue(gyaml, out bool has))
                props[gyaml] = has = ActorLooks.Row(dump, "ActorInfo", gyaml)?.GetValueOrDefault("ModelProjectName") is string { Length: > 0 };
            return has;
        }
        foreach (var map in MapSelection.Discover(dump))
        {
            Dictionary<string, int> counts;
            try
            {
                counts = FieldLoader.ReadPlacements(dump, map.Banc).Where(actor => IsCharacter(actor.Gyaml) || (IsProp(actor.Gyaml) && HasModel(actor.Gyaml)))
                    .GroupBy(actor => actor.Gyaml, StringComparer.Ordinal)
                    .ToDictionary(group => group.Key, group => group.Count(), StringComparer.Ordinal);
            }
            catch (Exception exc) when (exc is ImportException or IOException or InvalidDataException)
            {
                problems?.Add($"{map.Banc}: {exc.Message}");
                continue;
            }
            foreach (var (gyaml, count) in counts)
            {
                if (!maps.TryGetValue(gyaml, out var list)) maps.Add(gyaml, list = []);
                list.Add(new CharacterMap(map.Name, map.Age, map.Banc, count));
            }
        }
        return new CharacterIndex(maps);
    }
}

public static class CharacterProfiles
{
    public const int MostLines = 40, MostMentions = 60;

    /// <summary>Gathers what the dump and the project say about a character.</summary>
    public static CharacterProfile Read(DumpFolder dump, string projectDir, string gyaml, CharacterIndex index,
        IReadOnlyList<EventScripts.Source>? sources = null, IReadOnlyDictionary<string, (string Flow, string Entry)>? rows = null,
        GameLines? lines = null)
    {
        var notes = new List<string>();
        sources ??= EventScripts.Discover(dump);
        var schedule = ActorSchedule.Read(dump, gyaml);

        var clips = new List<CharacterClip>();
        var textures = new List<string>();
        bool found = false;
        try
        {
            if (ModelLocator.Find(dump, gyaml, notes) is { } model)
            {
                found = true;
                textures = ActorLooks.Textures(model.Model);
                new AnimationLocator(dump).Attach(gyaml, model, notes);
                clips.AddRange(model.Model.Clips.Select(clip => new CharacterClip(clip.Name, clip.FrameCount, clip.Loop))
                    .DistinctBy(clip => clip.Name).OrderBy(clip => clip.Name, StringComparer.Ordinal));
            }
        }
        catch (Exception exc) when (exc is ImportException or IOException or InvalidDataException)
        {
            notes.Add($"The model could not be read: {exc.Message}");
        }

        var talks = CharacterTalks.Find(dump, gyaml, sources, rows);
        var changed = Conversations.Changed(projectDir).ToHashSet(StringComparer.Ordinal);
        lines ??= talks.Count > 0 ? new GameLines(dump) : null;
        var conversations = talks.Select(talk => Conversation(dump, talk, sources, lines, changed, notes)).ToList();

        IReadOnlyList<BehaviourTree> behaviour = [];
        try { behaviour = ActorBehaviour.Read(dump, gyaml).Trees; }
        catch (Exception exc) when (exc is ImportException or IOException or InvalidDataException)
        {
            notes.Add($"The behaviour could not be read: {exc.Message}");
        }

        var names = new[] { gyaml }.Concat(talks.Select(talk => talk.Flow)).Distinct(StringComparer.Ordinal).ToArray();
        return new CharacterProfile(gyaml, ActorList.Category(gyaml), schedule.Walking, schedule.Gait, found, clips,
            conversations, Mentions(projectDir, names), index.MapsOf(gyaml), notes) { Behaviour = behaviour, Textures = textures };
    }

    static CharacterConversation Conversation(DumpFolder dump, CharacterTalk talk,
        IReadOnlyList<EventScripts.Source> sources, GameLines? text, HashSet<string> changed, List<string> notes)
    {
        var said = new List<CharacterLine>();
        int total = 0;
        try
        {
            if (GameFlow.Load(dump, talk.Flow, sources) is { } flow)
            {
                string entry = talk.Entry.Length > 0 ? talk.Entry
                    : flow.Chart.EntryPoints.FirstOrDefault(point => point.Name == "Talk")?.Name
                        ?? flow.Chart.EntryPoints.FirstOrDefault()?.Name ?? "";
                foreach (int at in GameFlow.Walk(flow.Chart, entry))
                {
                    if (GameFlow.MessageKey(flow.Chart.Events[at]) is not { } key) continue;
                    total++;
                    if (said.Count < MostLines)
                        said.Add(new CharacterLine(flow.Chart.Events[at].Name, text?.Plain(key) ?? key));
                }
            }
        }
        catch (Exception exc) when (exc is ImportException or IOException or InvalidDataException)
        {
            notes.Add($"{talk.Flow}: {exc.Message}");
        }
        return new CharacterConversation(talk, said, total, changed.Contains(talk.Flow));
    }

    /// <summary>Lines of the mod's scripts that name any of the words, as a whole word, in file order.</summary>
    public static List<CharacterScriptMention> Mentions(string projectDir, IEnumerable<string> words)
    {
        var found = new List<CharacterScriptMention>();
        var pattern = new Regex(@"(?<![A-Za-z0-9_])(?:" + string.Join('|', words.Select(Regex.Escape)) + @")(?![A-Za-z0-9_])",
            RegexOptions.CultureInvariant);
        string folder = ModScripts.Path(projectDir);
        foreach (string file in ModScripts.Files(projectDir))
        {
            string[] source;
            try { source = File.ReadAllLines(Path.Combine(folder, file)); }
            catch (IOException) { continue; }
            for (int i = 0; i < source.Length && found.Count < MostMentions; i++)
                if (pattern.IsMatch(source[i])) found.Add(new CharacterScriptMention(file, i + 1, source[i].Trim()));
        }
        return found;
    }
}
