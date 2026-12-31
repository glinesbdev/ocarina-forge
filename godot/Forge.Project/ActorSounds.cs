using System.Collections.Concurrent;
using System.Text.Json.Nodes;
using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>What an actor of the game's sounds like in the mod.</summary>
/// <param name="Like">The actor whose sounds it has. It keeps its own where that one has none.</param>
/// <param name="OwnVoice">Whether its own voice is heard too, beside the other's.</param>
public sealed record ActorSound(string Like, bool OwnVoice = true);

/// <summary>
/// The sounds of the game's actors. An actor's link to its sounds names a set of them (<c>UserName</c>), and several actors can
/// name the same one. So a change of what one of the game's sounds like is one of all that share its sounds; an actor of the
/// author's own only names another set.
/// </summary>
public sealed class ActorSounds
{
    /// <summary>What an own actor's file calls the actor it sounds like, beside the rest (<see cref="OwnActorEdits"/>).</summary>
    public const string Key = "sounds";

    static readonly ConcurrentDictionary<string, Lazy<ActorSounds>> s_known = new(StringComparer.OrdinalIgnoreCase);
    static readonly ConcurrentDictionary<string, Lazy<SoundBanks?>> s_links = new(StringComparer.OrdinalIgnoreCase);
    static readonly ConcurrentDictionary<(string Romfs, string Actor), string?> s_sets = new();

    readonly SortedDictionary<string, string> _sets;
    readonly ILookup<string, string> _users;

    ActorSounds(SortedDictionary<string, string> sets) => (_sets, _users) = (sets, sets.ToLookup(pair => pair.Value, pair => pair.Key, StringComparer.Ordinal));

    /// <summary>Every actor that has sounds, by the name of its set.</summary>
    public IReadOnlyDictionary<string, string> Sets => _sets;

    /// <summary>The other actors with the same sounds.</summary>
    public IReadOnlyList<string> Sharing(string actor) => _sets.TryGetValue(actor, out var set) ? [.. _users[set].Where(other => other != actor)] : [];

    /// <summary>All of the dump. Every actor's pack is read for it, so it is kept and the editor asks in the background.</summary>
    /// <exception cref="ImportException">A file of the dump cannot be read.</exception>
    public static ActorSounds Of(DumpFolder dump) => s_known.GetOrAdd(dump.Romfs, _ => new(() => Read(dump))).Value;

    /// <summary>The same if it was read already, else null.</summary>
    public static ActorSounds? Known(string romfs) => s_known.TryGetValue(romfs, out var known) && known.IsValueCreated ? known.Value : null;

    static ActorSounds Read(DumpFolder dump)
    {
        var sets = new ConcurrentDictionary<string, string>(StringComparer.Ordinal);
        Parallel.ForEach(dump.Files("Pack/Actor", "*.pack*"), new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2) }, path =>
        {
            string actor = path[(path.LastIndexOf('/') + 1)..].Split('.')[0];
            if (SetOf(dump, actor) is { } set) sets[actor] = set;
        });
        return new(new SortedDictionary<string, string>(sets, StringComparer.Ordinal));
    }

    /// <summary>The name of an actor's sounds, or null when it has none. It reads that actor alone.</summary>
    public static string? SetOf(DumpFolder dump, string actor) => s_sets.GetOrAdd((dump.Romfs, actor), _ =>
    {
        if (!CharacterEdits.ValidName(actor)) return null;
        string pack = $"Pack/Actor/{actor}.pack.zs";
        if (!dump.Exists(pack) && !dump.Exists(pack = pack[..^3])) return null;
        try
        {
            var files = new SarcArchive(dump.Read(pack));
            return ActorBehaviour.Components(files, actor).TryGetValue("SLinkRef", out var link) && ActorFacter.Load(files, dump, link)?.GetValueOrDefault("UserName") is string { Length: > 0 } set
                && Links(dump)?.Of(set) is not null ? set : null;
        }
        catch (Exception ex) when (ex is ImportException or IOException) { return null; }
    });

    /// <summary>The game's sound links, read once.</summary>
    internal static SoundBanks? Links(DumpFolder dump) => s_links.GetOrAdd(dump.Romfs, _ => new(() => GameMusic.Links(dump))).Value;

    /// <summary>Why an actor cannot sound like another, or null.</summary>
    public static string? Why(DumpFolder dump, string actor, string like) =>
        SetOf(dump, actor) is null ? $"{actor} has no sounds of its own in the game"
        : SetOf(dump, like) is null ? OwnActorFacter.Read(dump, like).Problem ?? $"{like} has no sounds of its own in the game" : null;

    /// <summary>What is chosen for an actor of the game's, or for another with the same sounds.</summary>
    /// <param name="at">The actor it was chosen for.</param>
    /// <exception cref="InvalidOperationException">The list cannot be read.</exception>
    public static ActorSound? Of(DumpFolder dump, string projectDir, string actor, out string at)
    {
        at = actor;
        var chosen = OwnMusic.Actors(projectDir);
        if (chosen.GetValueOrDefault(actor) is { } own) return own;
        if (chosen.Count == 0 || SetOf(dump, actor) is not { } set) return null;
        foreach (var (other, sound) in chosen)
            if (SetOf(dump, other) == set) { at = other; return sound; }
        return null;
    }

    /// <summary>Has an actor of the game's, and all with the same sounds, sound like another one.</summary>
    /// <param name="sound">Null for the game's own.</param>
    /// <exception cref="InvalidOperationException">It cannot, and why.</exception>
    public static void Put(DumpFolder dump, string projectDir, string actor, ActorSound? sound)
    {
        if (sound is not null && Why(dump, actor, sound.Like) is { } why) throw new InvalidOperationException(why + ".");
        var set = SetOf(dump, actor);
        if (sound is not null && SetOf(dump, sound.Like) == set) throw new InvalidOperationException($"{sound.Like} has the same sounds as {actor}.");
        OwnMusic.SoundLike(projectDir, actor, sound, OwnMusic.Actors(projectDir).Keys.Where(other => set is not null && SetOf(dump, other) == set));
    }

    /// <summary>What an own actor sounds like, or null for the actor it is made from.</summary>
    public static string? OfOwn(string projectDir, string id) =>
        OwnActors.Root(projectDir, id)[Key] is JsonValue value && value.TryGetValue<string>(out var like) && like.Length > 0 ? like : null;
}

/// <summary>The game's actors that sound like another, for the content module's <c>changeActor</c>.</summary>
sealed class ActorSoundsPart : IModPart
{
    public string NeedsContentAs => "Your actors that sound like others";

    public bool Any(string projectDir)
    {
        try { return File.Exists(OwnMusic.Path(projectDir)) && OwnMusic.Actors(projectDir).Count > 0; }
        catch (InvalidOperationException) { return false; } // (the music's part says it)
    }

    public void Add(ModBuild mod)
    {
        var sets = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (actor, sound) in OwnMusic.Actors(mod.ProjectDir))
        {
            string? why = ActorSounds.Why(mod.Dump, actor, sound.Like);
            // (the file can say of two what is one choice)
            if (why is null && !sets.Add(ActorSounds.SetOf(mod.Dump, actor)!)) why = "another actor with the same sounds has a choice too";
            if (why is not null) mod.Warnings.Add($"{actor} does not sound like {sound.Like} in your mod: {why}.");
            else if (ActorSounds.SetOf(mod.Dump, actor) != ActorSounds.SetOf(mod.Dump, sound.Like)) mod.Actors.Add(new ActorChange(actor, Sounds: sound));
        }
    }
}
