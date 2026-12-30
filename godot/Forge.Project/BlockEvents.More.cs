namespace OcarinaForge.Project;

/// <summary>Trigger areas, time, songs, saves and what Link has, as triggers (<see cref="GameBlocks"/>).</summary>
public static partial class BlockEvents
{
    const string AreaTip = "One of the trigger areas of your maps: pick one from the list. An area is a box with a name that you place in a map's Actors scene.";

    static EventField[] Area => [new("area:name", "e.area", Module: ""), new("map:name", "e.map", Module: "", Shows: "map"), new("map:file", "e.map", Module: "")];

    static EventField[] Levels(string what) =>
    [
        new("level:now", "e.level", $"{what} now", true, Module: ""), new("level:before", "e.before", $"{what} before", true, Module: ""),
        new("level:way", "e.way", "which way it went", false, "up, down", "up: he has more than before; down: he has less.", Choices: [("up", "he has more than before"), ("down", "he has less than before")], Module: ""),
    ];

    static BlockEvent Reaches(string kind, string words, BlockKind block, string title, string change, string example) =>
        new(kind, words, block, kind, false, $"reaches(\"{kind}\", {{0}}, (e) => {{", "", "", "", title, change, "any change",
            $"The rule runs as it gets to this number or passes it, up or down, such as {example}. Empty means every change.",
            "{level:before} -> {level:now}", Levels("how many"));

    static BlockEvent[] More() =>
    [
        new("enter", "Link enters an area", GameBlocks.EntersArea, "area", true, "areas.onEnter({0}, (e) => {", "", "", "",
            "When Link enters {0}", "When Link enters an area", "area", AreaTip, "Link entered {area:name}", Area),
        new("leave", "Link leaves an area", GameBlocks.LeavesArea, "area", true, "areas.onLeave({0}, (e) => {", "", "", "",
            "When Link leaves {0}", "When Link leaves an area", "area", AreaTip, "Link left {area:name}", Area),
        new("after", "some seconds have been played", GameBlocks.AfterSeconds, "seconds", true, "afterPlay({0}, (e) => {", "", "", "",
            "After {0} seconds of play", "After some seconds of play", "seconds",
            "Seconds of play since the game was started. Conversations, cutscenes, menus and loads do not count. To do something some time after "
            + "something else, put the action \"wait\" in that rule.",
            "{timer:seconds} seconds played", [new("timer:seconds", "e.seconds", Number: true, Module: "")]),
        new("every", "every so many seconds of play", GameBlocks.EverySeconds, "seconds", true, "everyPlay({0}, (e) => {", "", "", "",
            "Every {0} seconds of play", "Every so many seconds of play", "seconds",
            "Seconds of play from one time to the next. Conversations, cutscenes, menus and loads do not count.",
            "time {timer:times}", [new("timer:times", "e.times", "how many times it has run", true, Module: "")]),
        new("time", "the time of day reaches", GameBlocks.TimeReaches, "hour", true, "atTime({0}, (e) => {", "", "", "",
            "When the time reaches {0}", "When the time reaches an hour", "hour",
            "The hour of the game's day, from 0 to 24: 6 is six in the morning, 18.5 half past six in the evening.",
            "it is {time:hour}", [new("time:hour", "e.time", Number: true, Module: "")]),
        new("song", "a song is played", GameBlocks.SongIsPlayed, "song", false, "songPlayed.on((e) => {", "{ song: {0} }", "", "",
            "When {0} is played", "When a song is played", "any song", "One of the ocarina's songs: pick one from the list. Empty means every song.",
            "{song:name} was played",
            [
                new("song:name", "e.song", "which song", false, "sariasSong ...", "One of the ocarina's songs: pick one from the list.", Choices: GameBlocks.Songs, Module: "game"),
                new("song:played", "e.source", "how it was played", false, "buttons, microphone", "buttons: on the buttons; microphone: sung or played into the microphone.",
                    Choices: [("buttons", "on the buttons"), ("microphone", "into the microphone")], Module: "game"),
            ]),
        new("doing", "the game goes to", GameBlocks.GameGoesTo, "doing", false, "goesTo({0}, (e) => {", "", "", "",
            "When {0}", "When the game goes from one thing to another", "any change",
            "What the game does from then on: pick one from the list. Empty means any change. While Link is not in play the game takes no changes: a change to a flag, Link or an actor "
            + "waits until he is, and the title screen drops it. A conversation and a cutscene of this mod wait too, but no longer than 10 seconds. What comes after \"wait\" counts seconds of play.",
            "{game:doing}, after {game:before}",
            [
                new("game:doing", "e.doing", Module: ""),
                new("game:before", "e.before", "what the game did before", false, "menu ...", $"What it went from: {GameDoing.Names}.",
                    Choices: [.. GameDoing.All.Select(item => (item.Name, item.Words))], Module: ""),
            ]),
        new("saved", "the game is saved", GameBlocks.GameSaved, "", false, "saveWriting.on((e) => {", "", "", "", "", "When the game is saved", "", "",
            "the game is saved", []),
        new("loaded", "a save has loaded", GameBlocks.SaveLoads, "", false, "whenLoaded((e) => {", "", "", "", "", "When a save has loaded", "", "",
            "save {save:number} loaded", [new("save:number", "e.slot", Number: true, Module: "")]),
        Reaches("hearts", "Link's hearts change or reach", GameBlocks.HeartsReach, "When Link's hearts reach {0}", "When Link's hearts change", "3 or 0.5"),
        Reaches("magic", "Link's magic changes or reaches", GameBlocks.MagicReaches, "When Link's magic reaches {0}", "When Link's magic changes", "0 or 240 (a full meter read 480)"),
        Reaches("rupees", "Link's rupees change or reach", GameBlocks.RupeesReach, "When Link's rupees reach {0}", "When Link's rupees change", "100"),
        new("lifted", "Link lifts something", GameBlocks.ActorLifted, "actor", false, "actors.lifted.on((e) => {", "{ file: {0} }", "", "",
            "When Link lifts {0}", "When Link lifts something", "anything", AnyActor, "{actor:file} was lifted", Actor()),
        new("thrown", "Link throws something", GameBlocks.ActorThrown, "actor", false, "actors.thrown.on((e) => {", "{ file: {0} }", "", "",
            "When Link throws {0}", "When Link throws something", "anything", AnyActor, "{actor:file} was thrown", Actor()),
    ];

    /// <summary>The mod's own conversations (<see cref="TalkBlocks"/>): its own script says it, not an event of the game.</summary>
    static BlockEvent[] Talks()
    {
        const string any = "any conversation", tip = "One of this mod's conversations: pick one from the list, or make one in the Forge tab. Empty means any of them.";
        EventField which = new("talk:name", "e.talk", "which conversation", false, "name", "One of this mod's conversations: pick one from the list.",
            BlockStatus.Preview, "Run in Longshot's fake game, not in a game yet.", Module: "");
        return
        [
            new("talk-begins", "a conversation begins", TalkBlocks.Begins, "talk", false, "talks.onStart({0}, (e) => {", "", "", "",
                "When the conversation {0} begins", "When a conversation begins", any, tip, "{talk:name} begins", [which]),
            new("talk-ends", "a conversation ends", TalkBlocks.Ends, "talk", false, "talks.onEnd({0}, (e) => {", "", "", "",
                "When the conversation {0} ends", "When a conversation ends", any, tip, "{talk:name} is over",
                [which, new("cutscene:name", "(e.cutscene || \"none\")", Module: "")]),
        ];
    }

    /// <summary>The mod's own quests (<see cref="QuestBlocks"/>). Its rule names a step besides, which the title and the code have (<see cref="BlockTrigger.Step"/>).</summary>
    static BlockEvent Quest() => new("quest", "a quest gets to a step", QuestBlocks.GetsTo, "quest", false, "quests.onStep({0}, {1}, (e) => {", "", "", "",
        "", "When a quest gets to a step", "any quest", "One of this mod's quests: right click in FileSystem, Create New, Quest... makes one.", "{quest:name} is at {quest:step}",
        [new("quest:name", "e.quest", Module: ""), new("quest:step", "e.step", Module: ""), new("quest:previous", "(e.previous || \"not begun\")", Module: "")]);

    /// <summary>The mod's own screens (<see cref="ScreenBlocks"/>).</summary>
    static BlockEvent Screen()
    {
        const string note = "Run in Longshot's fake game, not in a game yet.";
        return new("screen-button", "a button of a screen is pressed", ScreenBlocks.Pressed, "screen", false, "screens.pressed.on((e) => {", "", "", "e.screen === {0}",
            "When a button of {0} is pressed", "When a button of a screen is pressed", "any screen",
            "One of this mod's screens: pick one from the list. Empty means any of them. Test \"which button\", or the rule runs at each.", "{button:name} of {screen:name}",
            [
                new("button:name", "e.button", "which button", false, "button's name", "What the button's node is called in the screen's scene: pick one from the list.", BlockStatus.Preview, note, Module: ""),
                new("screen:name", "e.screen", "which screen", false, "screen's name", "One of this mod's screens: pick one from the list.", BlockStatus.Preview, note, Module: ""),
            ]);
    }

    /// <summary>What a name box holds is a number (seconds, an hour, how many Link has) and not a name.</summary>
    public static bool NumberArg(string arg) => arg is "seconds" or "hour" or "hearts" or "magic" or "rupees";

    /// <summary>What a trigger's name box holds, in words for a title: a song by its name in the game, what the game goes to by what happens then, an actor of the mod's own without its colon.</summary>
    public static string ArgWords(BlockEvent when, string arg) => when.Arg == "song"
        ? GameBlocks.Songs.FirstOrDefault(song => song.Name == arg).Note ?? arg : when.Arg == "doing" ? GameDoing.Of(arg)?.Begins ?? arg : when.TakesList ? Blocks.ListWords(arg, "or") : Blocks.Shown(arg);
}
