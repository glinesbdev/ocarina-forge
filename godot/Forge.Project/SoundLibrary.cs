using System.Collections.Concurrent;
using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>A piece of the game's music, or one of its long sounds, as the Game Library lists it.</summary>
/// <param name="Name">The game's name for it: <c>SE_Enemy_Beamos_Squat_01</c>.</param>
/// <param name="Group">What it is listed under: <c>Music</c>, or what the sound is of.</param>
/// <param name="Parts">The sounds it is made of: one, for all but music.</param>
/// <param name="Where">Where the game plays it, as <c>Heard in ...</c> or <c>Played by ...</c>, or an empty text when that is not known.</param>
/// <param name="Places">Every place of those, to be searched for.</param>
public sealed record LibrarySound(string Name, string Words, string Group, IReadOnlyList<MusicSound> Parts, string Where, string Places)
{
    /// <summary>Whether it has every word, in its names or among the places it is played in.</summary>
    public bool Has(string[] words) => words.All(word => Words.Contains(word, StringComparison.OrdinalIgnoreCase)
        || Name.Contains(word, StringComparison.OrdinalIgnoreCase) || Places.Contains(word, StringComparison.OrdinalIgnoreCase)
        || Parts.Any(part => part.Stream.Contains(word, StringComparison.OrdinalIgnoreCase)));
}

/// <summary>
/// The game's music and its long sounds, for the Game Library: the pieces, and every other file of
/// <c>Sound/Resource/Stream</c> but the voices. Who plays a sound is what the game's sound links say of its actors and events.
/// </summary>
public static class SoundLibrary
{
    public const string Music = "Music";

    static readonly ConcurrentDictionary<string, Lazy<IReadOnlyList<LibrarySound>>> s_known = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>All of them, the music first. Read once a session: it takes a moment, so the editor asks in the background.</summary>
    /// <exception cref="ImportException">A file of the dump cannot be read.</exception>
    public static IReadOnlyList<LibrarySound> Of(DumpFolder dump) => s_known.GetOrAdd(dump.Romfs, _ => new(() => Read(dump))).Value;

    static IReadOnlyList<LibrarySound> Read(DumpFolder dump)
    {
        var music = GameMusic.Of(dump);
        var pieces = music.Pieces.Values.Concat(music.Zones.Select(zone => zone.Piece)).Where(piece => piece.Parts.Count > 0).DistinctBy(piece => piece.Name).ToList();
        var used = pieces.SelectMany(piece => piece.Parts).Select(part => part.Stream).ToHashSet(StringComparer.Ordinal);
        string folder = Path.Combine(dump.Romfs, "Sound", "Resource", "Stream");
        var rest = !Directory.Exists(folder) ? [] : Directory.EnumerateFiles(folder, "*.bwav").Select(Path.GetFileNameWithoutExtension).OfType<string>()
            .Where(name => !used.Contains(name) && !IsVoice(name)).ToHashSet(StringComparer.Ordinal);
        var users = Users(dump, rest);
        // (a piece the table does not name is music all the same)
        var alone = rest.Where(IsMusic).Select(name => new LibrarySound(name, MusicWords.Of(name), Music, [new(name, "", null)], Said(users.GetValueOrDefault(name)), Listed(users.GetValueOrDefault(name))));
        return [.. pieces.Select(piece => Piece(music, piece)).Concat(alone).OrderBy(sound => sound.Words, StringComparer.OrdinalIgnoreCase),
            .. rest.Where(name => !IsMusic(name)).Select(name => new LibrarySound(name, MusicWords.Of(name), Group(name), [new(name, "", null)], Said(users.GetValueOrDefault(name)), Listed(users.GetValueOrDefault(name))))
                .OrderBy(sound => sound.Group, StringComparer.OrdinalIgnoreCase).ThenBy(sound => sound.Words, StringComparer.OrdinalIgnoreCase)];
    }

    static LibrarySound Piece(GameMusic music, MusicPiece piece)
    {
        var places = piece.Parts.Select(part => music.Where(part.Stream)).ToList();
        var whole = new MusicPlaces(All(place => place.Maps), All(place => place.Zones), All(place => place.Events));
        return new(piece.Name, piece.Words, Music, piece.Parts, HeardIn(whole), string.Join(' ', whole.Maps.Concat(whole.Zones).Concat(whole.Events)));

        List<string> All(Func<MusicPlaces, IReadOnlyList<string>> of) => [.. places.SelectMany(of).Distinct().Order(StringComparer.Ordinal)];
    }

    /// <summary>The places of music, as <see cref="LibrarySound.Where"/> has them.</summary>
    public static string HeardIn(MusicPlaces places) => places.Say() is { Length: > 0 } said ? $"Heard in {said}" : "";

    static bool IsMusic(string name) => name.StartsWith(GameMusic.Prefix, StringComparison.Ordinal);

    /// <summary>What people and Link say, which is the voices' and not here.</summary>
    static bool IsVoice(string name) => name.StartsWith("NV_", StringComparison.Ordinal) || name.StartsWith("Vo_", StringComparison.Ordinal);

    /// <summary>What a sound is of, by its name's first words. A few names have none that says it.</summary>
    static string Group(string name)
    {
        var tokens = name.Split('_', StringSplitOptions.RemoveEmptyEntries);
        string first = tokens.Length > 2 && string.Equals(tokens[0], "SE", StringComparison.OrdinalIgnoreCase) ? tokens[1] : tokens[0];
        return first switch
        {
            "Dm" or "Demo" => "Cutscenes", "Enemy" or "Keese" => "Enemies", "Player" => "Link", "Npc" => "People", "Obj" => "Objects",
            "Horse" or "HorseChd" => "Horses", "Env" => "Surroundings", "Animal" => "Animals", "Weapon" => "Weapons", "Item" => "Items",
            "Reaction" or "ReactionHit" or "ReactionField" => "Hits and steps", "Foliage" => "Plants", "Sys" or "UI" => "Menus",
            "Ocarina" or "Piccolo" or "ExampleMelody" => "Ocarina",
            _ when first.EndsWith("Temple", StringComparison.Ordinal) => "Temples",
            _ => "Others",
        };
    }

    const string Event = "Event_";

    /// <summary>The actors and events that play each sound. The links know them by a number made of the name, so the names are tried.</summary>
    static Dictionary<string, List<string>> Users(DumpFolder dump, HashSet<string> sounds)
    {
        if (GameMusic.Links(dump) is not { } links) return [];
        var names = dump.Files("Pack/Actor", "*.pack*").Select(path => path[(path.LastIndexOf('/') + 1)..].Split('.')[0]);
        if (GameMusic.Last(dump, "RSDB", "GameAnalyzedEventInfo.Product.*.rstbl.byml*") is { } events)
            names = names.Concat((dump.ReadByml(events) as List<object?> ?? []).OfType<Dictionary<string, object?>>()
                .Select(row => row.GetValueOrDefault("__RowId")).OfType<string>().Select(name => Event + name));
        var found = new ConcurrentDictionary<string, ConcurrentBag<string>>(StringComparer.Ordinal);
        Parallel.ForEach(names.Distinct(StringComparer.Ordinal), user =>
        {
            if (links.Of(user) is not { } plays) return;
            foreach (string text in plays.Values.SelectMany(texts => texts).Distinct(StringComparer.Ordinal))
                if (sounds.Contains(text)) found.GetOrAdd(text, _ => []).Add(user);
        });
        return found.ToDictionary(pair => pair.Key, pair => pair.Value.Order(StringComparer.Ordinal).ToList(), StringComparer.Ordinal);
    }

    const int Most = 4;

    static string Said(List<string>? users) => users is null ? ""
        : "Played by " + string.Join(", ", users.Take(Most).Select(user => user.StartsWith(Event, StringComparison.Ordinal) ? $"the event {user[Event.Length..]}" : user))
            + (users.Count > Most ? $" and {users.Count - Most} more" : "");

    static string Listed(List<string>? users) => users is null ? "" : string.Join(' ', users);
}
