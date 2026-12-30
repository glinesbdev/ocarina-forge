using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>One of an actor's own sounds: the name the game plays it by, in words, and its file where it has one of its own (else empty, and it cannot be heard here).</summary>
public sealed record ActorKey(string Key, string Words, string File);

/// <summary>
/// The blocks of sounds that come from somewhere: from an actor or a place, one placed in a map, and one of the game's own that an
/// actor makes. A class of their own because the catalogs (<see cref="Blocks"/>, <see cref="BlockEvents"/>) are made from them.
/// </summary>
public static class SoundBlocks
{
    static BlockKind Kind(string id, string title, string api, string permission, string note) =>
        new(id, title, api, permission, BlockStatus.Preview, "Run in Longshot's fake game, not in a game yet. " + note);

    public static readonly BlockKind MapSound = Kind("map-sound", "play or stop a sound placed in a map", $"sounds.play(name) and sounds.stop(name) of the mod's {PlacedSounds.Generated}", "audio",
        "A sound you put in a map with Add sound, by the name of its node, with the volume and distance chosen there. Nothing happens while Link is in another map.");
    public static readonly BlockKind MapSoundPlays = Kind("map-sound-is", "a sound placed in a map is playing", $"sounds.isPlaying(name) of the mod's {PlacedSounds.Generated}", "audio", "Read when the rule runs.");
    public static readonly BlockKind ActorSound = Kind("actor-sound", "have an actor make a sound of the game's", "actors.playSound(actor, key) of longshot/actors", "actors.sound",
        "One of the actor's own sounds. How loud it is and how far it is heard is the game's, and some it plays only in some of what the actor does. A mod can ask for 8 a second.");

    /// <summary>What the actions are called in a rule: the kind the file keeps, the words, the block.</summary>
    public static readonly (string Kind, string Words, BlockKind Block)[] ActionKinds = [("map-sound", "play a sound in a map", MapSound), ("actor-sound", "have an actor make a sound", ActorSound)];

    /// <summary>What the action does with a sound of a map: its change, and its words.</summary>
    public static readonly (string Op, string Words)[] MapWays = [("", "play it"), ("stop", "stop it")];

    public const string MapTip = "A sound in one of your maps, by the name of its node: pick one from the list. To make one, open the map and choose Add sound, or drag a sound file into it.";

    /// <summary>The words of the condition's two comparisons.</summary>
    public static string AskWords(string op) => op == "false" ? "is not playing" : "is playing";

    /// <summary>Where a sound of the project's comes from (<see cref="BlockAction.Which"/>): the words the choice shows.</summary>
    public static readonly (string Id, string Words)[] Places =
        [("", "everywhere"), ("event", "from the event's actor"), ("dealer", "from who dealt the hit"), ("nearest", "from the nearest to Link of"), ("link", "from where Link is")];

    /// <summary>The actors that can make a sound in a rule with this trigger. (One sound comes from one actor, so not from every one of a file.)</summary>
    public static string[] ActorsFor(string trigger) => [.. Blocks.TargetsFor(trigger).Where(target => target is "event" or "dealer" or "nearest")];

    /// <summary>All a sound of the project's can come from in such a rule.</summary>
    public static string[] PlacesFor(string trigger) => ["", .. ActorsFor(trigger), "link"];

    /// <summary>
    /// The sounds an actor of the game's or of the author's own has, in the order of their names. None for one without. It reads that
    /// actor alone, and the first time the game's list of sounds, so the editor asks in the background.
    /// </summary>
    /// <param name="actor">As a rule names it: <c>Npc_Darunia_Child</c>, or <c>:Guide</c> for one of the author's own.</param>
    public static IReadOnlyList<ActorKey> KeysOf(DumpFolder dump, string projectDir, string actor)
    {
        if (Blocks.IsOwn(actor, out string id))
        {
            if (Blocks.OwnNames(projectDir).FirstOrDefault(own => own.Id == id).From is not { Length: > 0 } from) return [];
            // (what it is said to sound like is only so when that one has sounds)
            actor = ActorSounds.OfOwn(projectDir, id) is { } like && ActorSounds.SetOf(dump, like) is not null ? like : from;
        }
        if (ActorSounds.SetOf(dump, actor) is not { } set || ActorSounds.Links(dump)?.Of(set) is not { } keys) return [];
        return [.. keys.Where(key => Blocks.IsActorSound(key.Key)).OrderBy(key => key.Key, StringComparer.OrdinalIgnoreCase)
            .Select(key => new ActorKey(key.Key, MusicWords.Of(key.Key), key.Value.FirstOrDefault(text => dump.Exists(StreamFile.PathOf(text))) ?? ""))];
    }

    /// <summary>How far such a sound is heard when nothing is said of it, and at most, in metres.</summary>
    public const double UsuallyHeard = 50, FarthestHeard = 1000;
}
