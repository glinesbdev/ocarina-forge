namespace OcarinaForge.Project;

/// <summary>
/// The blocks for time, songs, saves, trigger areas, Navi, sounds and messages, and the names their lists offer. They are a class
/// of their own because the catalogs (<see cref="Blocks"/>, <see cref="BlockEvents"/>) are made from them.
/// </summary>
public static class GameBlocks
{
    const string FakeOnly = "Run in Longshot's fake game, not in a game yet.";

    /// <summary>For what the fake game runs and has nothing to show of.</summary>
    const string Unseen = "Longshot's check accepts it and its fake game runs it, but cannot show what comes of it; not run in a game yet.";

    /// <summary>For the blocks of 2026-12-30 that the owner's runs showed. Which of them are Proven is the owner's to say.</summary>
    public const string Seen = "Seen in a game run (2026-12-30, nightly-2083).";

    static BlockKind Kind(string id, string title, string api, string permission, string note = "") =>
        new(id, title, api, permission, BlockStatus.Preview,
            note.StartsWith(Unseen, StringComparison.Ordinal) || note.StartsWith(Seen, StringComparison.Ordinal) ? note : (FakeOnly + " " + note).TrimEnd());

    // ---- triggers ----

    public static readonly BlockKind EntersArea = Kind("area-entered", "Link enters a trigger area",
        "areas.onEnter(area, fn) of the mod's areas.generated.ts, over player.state() of longshot/player", "state.read",
        "Areas are boxes you place in a map's Actors scene. A map that loads with Link inside one counts as entering it.");
    public static readonly BlockKind LeavesArea = Kind("area-left", "Link leaves a trigger area",
        "areas.onLeave(area, fn) of the mod's areas.generated.ts, over player.state() of longshot/player", "state.read",
        "Leaving the map from inside an area counts as leaving it.");
    public static readonly BlockKind AfterSeconds = Kind("after-seconds", "some seconds have been played",
        "after(seconds, fn) of longshot/game", "state.read", "Once each start of the game. Conversations, cutscenes, menus and loads do not count.");
    public static readonly BlockKind EverySeconds = Kind("every-seconds", "some seconds have been played, again and again",
        "after(seconds, fn) of longshot/game, asked again each time", "state.read", "Conversations, cutscenes, menus and loads do not count.");
    public static readonly BlockKind TimeReaches = Kind("time-reaches", "the time of day reaches",
        "state().timeOfDay of longshot/game, watched in play", "state.read", "A time the game skips over (the Sun's Song) counts as reached.");
    public static readonly BlockKind SongIsPlayed = Kind("song-played", "a song is played",
        "songPlayed.on(fn, { song }) of longshot/game", "state.read", "A song played right on the ocarina, whatever it does there.");
    public static readonly BlockKind GameGoesTo = Kind("game-goes-to", "the game goes to a menu, a conversation, a load...",
        "state().mode and state().loading of longshot/game, watched", "state.read",
        "Longshot does not tell a conversation from a cutscene, so they are one. What the game does as the mod starts is no change.");
    public static readonly BlockKind GameSaved = Kind("game-saved", "the game is saved",
        "saveWriting.on(fn) of longshot/game", "state.read", "Each save the game is asked for, such as one from its menu. One the game makes for itself may not be told.");
    public static readonly BlockKind SaveLoads = Kind("save-loaded", "a save has loaded",
        "save.loaded.on(fn) of longshot/storage", "storage", "Needs Longshot v4.1.0. Once play begins after a save was loaded. A new game is not a load.");
    public static readonly BlockKind HeartsReach = Kind("hearts-reach", "Link's hearts change or reach",
        "player.state().life of longshot/player, watched in play", "state.read", "The hearts a save loads with are not a change.");
    public static readonly BlockKind MagicReaches = Kind("magic-reaches", "Link's magic changes or reaches",
        "flags.get(\"PlayerStatus.MP\") of longshot/game, watched in play", "state.read", "The magic a save loads with is not a change.");
    public static readonly BlockKind RupeesReach = Kind("rupees-reach", "Link's rupees change or reach",
        "player.state().rupees of longshot/player, watched in play", "state.read", "The rupees a save loads with are not a change.");
    public static readonly BlockKind ActorLifted = Kind("actor-lifted", "Link lifts something",
        "actors.lifted.on(fn, { file }) of longshot/actors", "actors.read");
    public static readonly BlockKind ActorThrown = Kind("actor-thrown", "Link throws something",
        "actors.thrown.on(fn, { file }) of longshot/actors", "actors.read");

    // ---- conditions ----

    public static readonly BlockKind InArea = Kind("in-area", "the trigger area Link is in",
        "areas.isInside(area) of the mod's areas.generated.ts, read when the rule runs", "state.read");
    public static readonly BlockKind TimeIs = Kind("time-is", "the time of day is",
        "state().timeOfDay of longshot/game, read when the rule runs", "state.read", "In hours, from 0 to 24; the title screen reads as 0.");
    public static readonly BlockKind DoingIs = Kind("doing-is", "what the game is doing is",
        "state().mode and state().loading of longshot/game, read when the rule runs", "state.read",
        "In play, in a menu, in a conversation or a cutscene (one to Longshot), loading, or at the title screen.");
    public static readonly BlockKind WorldIs = Kind("world-is", "a world state is on / off",
        "world.state(name) of longshot/world, read when the rule runs", "state.read", Unseen + " A state the game does not tell reads as off.");

    // ---- actions ----

    public static readonly BlockKind Wait = Kind("wait", "wait",
        "after(seconds, fn) of longshot/game around what comes next", "state.read",
        "What comes after it in the rule is done that many seconds of play later. The title screen ends every wait.");
    public static readonly BlockKind NaviSays = Kind("navi-says", "have Navi call out",
        "navi.say(line) of longshot/navi", "navi", "Needs Longshot v4.2.0. Only her voice, one of her own recorded calls: no text shows. The game drops one asked for while she speaks.");
    public static readonly BlockKind PlaySound = Kind("play-sound", "play a sound",
        "audio.load(file), and audio.play(sound), sound.playOn(actor) or sound.playAt(place) of longshot/audio", "audio",
        "A .wav, .ogg or .mp3 file of your project, everywhere or from an actor or a place. The game's own music goes on under it.");
    public static readonly BlockKind ShowMessage = Kind("show-message", "show a message",
        "notify(text, { seconds }) of longshot/ui", "ui.hud", Seen + " Needs Longshot v4.2.0. A short line at the top of the screen, not the game's text box.");
    public static readonly BlockKind Travel = Kind("travel", "take Link to a map",
        "world.travel(map) of longshot/world", "state.write", Seen + " To the place where Link starts in that map. The rest of the rule goes on at once. That the pause menu then has the map of that place was not seen yet.");

    public static readonly BlockKind[] Triggers =
        [EntersArea, LeavesArea, AfterSeconds, EverySeconds, TimeReaches, SongIsPlayed, GameGoesTo, GameSaved, SaveLoads, HeartsReach, MagicReaches, RupeesReach, ActorLifted, ActorThrown];
    public static readonly BlockKind[] Conditions = [InArea, TimeIs, DoingIs, WorldIs];
    public static readonly BlockKind[] Actions = [Wait, NaviSays, PlaySound, ShowMessage, Travel];

    /// <summary>What the new actions are called in a rule: the kind the file keeps, the words, the block.</summary>
    public static readonly (string Kind, string Words, BlockKind Block)[] ActionKinds =
        [("wait", "wait", Wait), ("navi", "have Navi call out", NaviSays), ("sound", "play a sound", PlaySound), ("message", "show a message", ShowMessage), ("travel", "take Link to a map", Travel)];

    // ---- names ----

    /// <summary>The ocarina's songs by Longshot's names (its <c>Song</c>), with their names in the game.</summary>
    public static readonly (string Name, string Note)[] Songs =
    [
        ("zeldasLullaby", "Zelda's Lullaby"), ("eponasSong", "Epona's Song"), ("sariasSong", "Saria's Song"), ("sunsSong", "the Sun's Song"),
        ("songOfTime", "the Song of Time"), ("songOfStorms", "the Song of Storms"), ("minuetOfForest", "the Minuet of Forest"),
        ("boleroOfFire", "the Bolero of Fire"), ("serenadeOfWater", "the Serenade of Water"), ("requiemOfSpirit", "the Requiem of Spirit"),
        ("nocturneOfShadow", "the Nocturne of Shadow"), ("preludeOfLight", "the Prelude of Light"), ("scarecrowsSong", "the Scarecrow's Song"),
    ];

    /// <summary>
    /// Navi's lines by the names <c>navi.say</c> takes. No type lists them, so a game that lacks one says so in its log with the ones it has.
    /// </summary>
    public static readonly (string Name, string Note)[] NaviLines =
    [
        .. Lines("Attention", "calls for his attention", 5), .. Lines("Notice", "notices something", 2), .. Lines("Happy", "is happy", 2),
        .. Lines("Enthusiastic", "is excited", 4), .. Lines("SurpriseS", "is surprised", 4), .. Lines("ImpressedS", "is impressed", 2),
        .. Lines("ImpressedL", "is very impressed", 2), .. Lines("Disappointed", "is disappointed", 2), .. Lines("Sad", "is sad", 2),
        .. Lines("Angry", "is angry", 2),
    ];

    static IEnumerable<(string, string)> Lines(string mood, string words, int count) =>
        Enumerable.Range(0, count).Select(n => ($"{mood}_{n:00}", $"she {words} ({n + 1} of {count})"));

    /// <summary>How a sound is played: the action's change, and its words.</summary>
    public static readonly (string Op, string Words)[] SoundWays = [("", "once"), ("loop", "again and again"), ("stop", "stop it")];

    /// <summary>
    /// The sound files of the mod a rule can play, by their path in it: every .wav and .ogg the export puts in the mod as it is.
    /// </summary>
    public static List<string> SoundFiles(string projectDir)
    {
        string mod = System.IO.Path.Combine(projectDir, "mod");
        if (!Directory.Exists(mod)) return [];
        return [.. Directory.EnumerateFiles(mod, "*", SearchOption.AllDirectories)
            .Select(file => System.IO.Path.GetRelativePath(mod, file).Replace('\\', '/'))
            .Where(file => IsSound(file) && !file.Split('/').Any(part => part.StartsWith('.')) && !TurnedIntoOther(file))
            .Order(StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>The folders of the mod whose files the export turns into something else.</summary>
    static readonly HashSet<string> NotSounds = ["patches", "romfs", "textures", "music", "data", "src", OwnTalks.Folder];

    /// <summary>Whether the export makes something else of a file of the mod's folder, so that no script finds it.</summary>
    internal static bool TurnedIntoOther(string file) => NotSounds.Contains(file.Split('/')[0]);

    public static bool IsSound(string file) => (file.EndsWith(".wav", StringComparison.Ordinal) || file.EndsWith(".ogg", StringComparison.Ordinal))
        && !file.StartsWith('/') && !file.Contains('\\') && !file.Contains(':') && !file.Split('/').Any(part => part.Length == 0 || part.StartsWith('.'));
}
