using System.Globalization;

namespace OcarinaForge.Project;

/// <summary>
/// The checks, words and code of the blocks of <see cref="GameBlocks"/>: trigger areas, time, songs, saves, what Link has, Navi,
/// sounds, messages and travel.
/// </summary>
public static partial class Blocks
{
    /// <summary>The longest wait or time between two runs, in seconds of play: an hour, and a day.</summary>
    public const double LongestWait = 3600, LongestTimer = 86400;

    /// <summary>The longest message Longshot shows (its <c>notify</c>).</summary>
    public const int LongestMessage = 200;

    /// <summary>Whether an action has a text whose values (<c>{link:hearts}</c>) are filled in.</summary>
    public static bool HasText(BlockAction action) => action.Kind is "log" or "message";

    // ---- checking ----

    /// <summary>What is wrong with what one of these triggers waits for; null when nothing is.</summary>
    static string? ArgProblem(string kind, string arg)
    {
        var problems = new List<string>();
        switch (kind)
        {
            case "enter" or "leave":
                const string nameIt = "Name the trigger area: pick one from the list, or make one in a map's Actors scene.";
                return NamesOf(arg).Count == 0 ? nameIt : ListProblem(arg, TriggerAreas.IsName, nameIt);
            case "after" or "every":
                CheckNumber(problems, "Seconds", arg, 0.1, LongestTimer);
                break;
            case "time":
                CheckHour(problems, arg);
                break;
            case "song":
                if (arg.Length > 0 && !GameBlocks.Songs.Any(song => song.Name == arg)) return $"A song is one of the list, such as sariasSong, not {arg} (or leave it empty for any song).";
                break;
            case "doing":
                if (arg.Length > 0 && !GameDoing.Is(arg)) return $"What the game goes to is {GameDoing.Names}, not {arg} (or leave it empty for any change).";
                break;
            case "hearts" or "magic" or "rupees":
                if (arg.Length == 0) break;
                var (_, words, least, most) = LinkProperties.First(item => item.Id == kind);
                CheckNumber(problems, char.ToUpperInvariant(words[0]) + words[1..], arg, least, most, whole: kind != "hearts", quarters: kind == "hearts");
                break;
        }
        return problems.FirstOrDefault();
    }

    static void CheckHour(List<string> problems, string text) => CheckNumber(problems, "The hour", text, 0, 24);

    /// <summary>What is wrong with one of these actions, in the words its rule shows.</summary>
    static IEnumerable<string> MoreProblems(BlockAction action, string trigger, bool last)
    {
        string name = action.Name.Trim();
        var problems = new List<string>();
        switch (action.Kind)
        {
            case "wait":
                CheckNumber(problems, "the wait", action.Number, 0.1, LongestWait);
                if (last) problems.Add("nothing comes after the wait: put what is to happen later below it.");
                break;
            case "navi":
                if (!GameBlocks.NaviLines.Any(line => line.Name == name)) problems.Add("choose one of Navi's lines from the list.");
                break;
            case "sound":
                if (name.Length == 0) problems.Add("name the sound: pick a sound file of your project from the list, or drag one here from FileSystem.");
                else if (SoundFileProblem(name) is { } unlike) problems.Add(unlike);
                if (!GameBlocks.SoundWays.Any(way => way.Op == action.Op)) problems.Add("choose how it is played.");
                if (action.Op != "stop" && action.Number.Trim().Length > 0) CheckNumber(problems, "the volume", action.Number, 0, 200);
                if (action.Op != "stop") problems.AddRange(SourceProblems(action, trigger, SoundBlocks.PlacesFor(trigger)));
                break;
            case "message":
                if (action.Text.Trim().Length == 0) problems.Add("write what the message says.");
                else if (action.Text.Length > LongestMessage) problems.Add($"a message has at most {LongestMessage} letters.");
                if (action.Number.Trim().Length > 0) CheckNumber(problems, "the message's seconds", action.Number, 1, 10);
                break;
            case "travel":
                if (!MapName.IsMatch(name)) problems.Add("name the map, such as KokiriForest_Child.");
                break;
        }
        return problems;
    }

    // ---- words ----

    static string MorePhrase(BlockAction action) => action.Kind switch
    {
        "wait" => $"wait {action.Number.Trim()} seconds",
        "navi" => $"have Navi call out {action.Name.Trim()}",
        "sound" => action.Op switch
        {
            "stop" => $"stop the sound {SoundName(action.Name)}",
            "loop" => $"play {SoundName(action.Name)} again and again" + SourceWords(action),
            _ => $"play {SoundName(action.Name)}" + SourceWords(action),
        },
        "message" => "show a message",
        _ => $"take Link to {action.Name.Trim()}",
    };

    // ---- the code ----

    /// <summary>What a trigger's name box holds as the code has it: a number (<c>null</c> for any), or a name.</summary>
    static string ArgCode(BlockEvent when, string arg) =>
        !BlockEvents.NumberArg(when.Arg) ? NameCode(arg) : arg.Length == 0 ? "null" : Number(arg);

    /// <summary>
    /// The code of what a rule does, in order. What comes after a wait or a conversation is inside it, and so is a text with a name
    /// the game shows (<see cref="GameValues.NamesCode"/>), which the game gives a moment after it is asked, with all after it.
    /// </summary>
    static List<string> ThenCode(BlockRow row, IReadOnlyList<BlockRow> rows, string arg, string slot, string indent)
    {
        var code = new List<string>();
        int waits = 0;
        var known = new HashSet<string>();
        for (int k = 0; k < row.Then.Count; k++)
        {
            // (one text after another needs a name once; anything else between them may change what it is the name of)
            if (k > 0 && !HasText(row.Then[k - 1])) known.Clear();
            var names = ShownNamesIn(row.Then[k], row, arg).Where(known.Add).ToList();
            if (names.Count > 0) code.Add(indent + new string(' ', waits++ * 2) + $"withNames([{string.Join(", ", names)}], () => {{");
            string at = indent + new string(' ', waits * 2);
            if (k == row.Then.Count - 1 || BeforeRest(row.Then[k]) is not { } before)
            {
                // (what does one thing does it for each of a list)
                var (loops, action) = ForEach(row.Then[k], row, rows);
                code.Add(at + string.Concat(loops.Select(loop => $"for (const {loop.One} of {loop.List}) ")) + ActionCode(action, row, rows, arg, SlotCode($"{slot}.{k + 1}", loops)));
                continue;
            }
            code.Add(at + before);
            waits++;
        }
        while (waits-- > 0) code.Add(indent + new string(' ', waits * 2) + "});");
        return code;
    }

    static string MoreCode(BlockAction action, BlockRow row, string flag) => action.Kind switch
    {
        "navi" => $"naviSays({NameCode(action.Name)});",
        "sound" when action.Op == "stop" => $"stopSound({NameCode(action.Name)});",
        "sound" => $"playSound({NameCode(action.Name)}, {(action.Number.Trim().Length > 0 ? Number(action.Number) : "100")}, {(action.Op == "loop" ? "true" : "false")}{SourceCode(action)});",
        "message" => $"showMessage({Template(action.Text, row.When.Kind, flag, row)}{(action.Number.Trim().Length > 0 ? ", " + Number(action.Number) : "")});",
        _ => $"goTo({NameCode(action.Name)});",
    };

    /// <summary>The helpers' functions for what the complete rules use of these blocks.</summary>
    static List<string> MoreHelpers(IReadOnlyList<BlockRow> done, IReadOnlySet<string> actions, IReadOnlySet<string> tested, IReadOnlyList<BlockAction> ran, bool live, BlockProject project, List<string> warnings)
    {
        var kinds = done.Select(row => row.When.Kind).ToHashSet();
        var help = new List<string>();
        if (actions.Contains("wait"))
            help.AddRange(
            [
                "// A wait between two things a rule does, in seconds of play: a conversation, a cutscene, a menu or a load does not count.",
                "// The title screen ends every wait.",
                "const timers = new Set<ReturnType<typeof after>>();",
                "function wait(seconds: number, then: () => void) {",
                .. (live ? new[] { $"  seconds = Math.min(Math.max(seconds, 0), {LongestWait.ToString(CultureInfo.InvariantCulture)});" } : []),
                "  const timer = after(seconds, () => { timers.delete(timer); then(); });",
                "  timers.add(timer);",
                "}",
                "update.on(() => {",
                "  if (timers.size === 0 || state().mode !== \"title\") return;",
                "  for (const timer of timers) timer.off();",
                "  timers.clear();",
                "});",
                "",
            ]);
        if (actions.Contains("talk")) help.AddRange(TalkHelper);
        if (kinds.Contains("after"))
            help.AddRange(
            [
                "// Once, so many seconds of play after the game was started.",
                "function afterPlay(seconds: number, run: (e: { seconds: number }) => void) {",
                "  after(seconds, () => run({ seconds }));",
                "}",
                "",
            ]);
        if (kinds.Contains("every"))
            help.AddRange(
            [
                "// Again and again, with so many seconds of play from one time to the next.",
                "function everyPlay(seconds: number, run: (e: { times: number }) => void) {",
                "  let times = 0;",
                "  const next = () => after(seconds, () => { next(); run({ times: ++times }); });",
                "  next();",
                "}",
                "",
            ]);
        if (kinds.Contains("loaded"))
            help.AddRange(
            [
                "// A save has loaded and play has begun, so that Link and the map are there. A new game has no save yet and is not one.",
                "function whenLoaded(run: (e: { slot: number }) => void) {",
                "  let slot: number | null = null;",
                "  save.loaded.on((e) => { slot = e.slot; });",
                "  update.on(() => {",
                "    if (slot === null || state().mode !== \"play\") return;",
                "    const e = { slot };",
                "    slot = null;",
                "    run(e);",
                "  });",
                "}",
                "",
            ]);
        bool hides = actions.Contains("hud") || tested.Contains("hud");
        if (hides || kinds.Contains("doing") || tested.Contains("game:doing")) help.AddRange(GameDoing.Code(project.Plays));
        if (hides) help.AddRange(HudHelpers(ran));
        if (kinds.Contains("doing"))
            help.AddRange(
            [
                "// The game goes from one of them to another. What it does as the mod starts is no change.",
                "function goesTo(what: string, run: (e: { doing: string; before: string }) => void) {",
                "  let last: string | null = null;",
                "  update.on(() => {",
                "    const now = doing(), before = last;",
                "    last = now;",
                "    if (before !== null && before !== now && (what === \"\" || what === now)) run({ doing: now, before });",
                "  });",
                "}",
                "",
            ]);
        if (tested.Contains(GameValues.Clock))
            help.AddRange(
            [
                "// The time of day as a clock shows it, such as 13:30; the title screen reads as 0:00.",
                "function clockText(): string {",
                "  const minutes = Math.floor((state().timeOfDay ?? 0) * 60);",
                "  return `${Math.floor(minutes / 60)}:${String(minutes % 60).padStart(2, \"0\")}`;",
                "}",
                "",
            ]);
        if (kinds.Contains("time") || tested.Contains("time:hour"))
            help.AddRange(
            [
                "// The time of day in hours, to two places; the title screen reads as 0.",
                "function clock(): number {",
                "  return Math.round((state().timeOfDay ?? 0) * 100) / 100;",
                "}",
                "",
            ]);
        if (kinds.Contains("time"))
            help.AddRange(
            [
                "// An hour of the day is reached: the time gets to it, or skips over it by up to half a day (the Sun's Song). The time a",
                "// save loads with is not reached.",
                "function atTime(hour: number, run: (e: { time: number }) => void) {",
                "  let last: number | null = null;",
                "  update.on(() => {",
                "    const { mode, timeOfDay } = state();",
                "    if (mode === \"title\") last = null;",
                "    if (mode !== \"play\" || timeOfDay === null) return;",
                "    const before = last;",
                "    last = timeOfDay;",
                "    if (before === null) return;",
                "    const gone = (timeOfDay - before + 24) % 24, left = (hour - before + 24) % 24;",
                "    if (gone <= 12 && left > 0 && left <= gone) run({ time: clock() });",
                "  });",
                "}",
                "",
            ]);
        if (kinds.Overlaps(["hearts", "magic", "rupees"]))
        {
            bool magic = kinds.Contains("magic"), link = kinds.Overlaps(["hearts", "rupees"]);
            help.AddRange(
            [
                "// What Link has, looked at each frame of play: a change of it, or only one that gets to a number or passes it. What a save",
                "// loads with is no change.",
                "function reaches(what: \"hearts\" | \"magic\" | \"rupees\", number: number | null, run: (e: { level: number; before: number; way: \"up\" | \"down\" }) => void) {",
                "  let last: number | null = null;",
                "  update.on(() => {",
                "    const mode = state().mode;",
                "    if (mode === \"title\") last = null;",
                "    if (mode !== \"play\") return;",
                "    const level = has(what), before = last;",
                "    if (level === null) return;",
                "    last = level;",
                "    if (before === null || before === level) return;",
                "    if (number !== null && !(before < number ? level >= number : before > number && level <= number)) return;",
                "    run({ level, before, way: level > before ? \"up\" : \"down\" });",
                "  });",
                "}",
                "function has(what: \"hearts\" | \"magic\" | \"rupees\"): number | null {",
                "  try {",
                .. (magic ? new[] { "    if (what === \"magic\") return flags.has(\"PlayerStatus.MP\") ? flags.get(\"PlayerStatus.MP\") : null;" } : []),
                .. (link ? new[]
                {
                    "    const now = player.state();",
                    "    if (!now) return null;",
                    "    return what === \"hearts\" ? (now.life === null ? null : now.life / 4) : now.rupees;",
                } : ["    return null;"]),
                "  } catch { return null; }",
                "}",
                "",
            ]);
        }
        if (tested.Contains("defeated") || done.Any(row => WaitsForAll(row.When))) help.AddRange(DefeatedHelpers(done.Any(row => WaitsForAll(row.When))));
        if (tested.Contains("world"))
            help.AddRange(
            [
                "// Whether a state of the world is on; one the game does not tell reads as off.",
                "function worldIs(name: string): boolean {",
                "  try { return world.state(name) === true; } catch { return false; }",
                "}",
                "",
            ]);
        if (actions.Contains("navi"))
            help.AddRange(
            [
                "// One of Navi's own lines. A game without it says so in the log, with the lines it has.",
                "function naviSays(line: string) {",
                "  inPlay(() => {",
                "    try {",
                "      if (!navi.say(line)) log.warn(`Navi did not say ${line}: she just spoke, or she is not here.`);",
                "    } catch (err) {",
                "      log.warn(`Navi cannot say ${line}: ${err}`);",
                "      try { log.info(`Navi's lines here: ${navi.lines().join(\", \")}`); } catch { /* (no Navi in this build) */ }",
                "    }",
                "  });",
                "}",
                "",
            ]);
        if (kinds.Contains("item-used")) help.AddRange(UsedHelper(done, project));
        help.AddRange(CopiesHelper(done, project));
        if (actions.Contains(MapMarkers.Kind)) help.AddRange(MarkerHelper(done, project, warnings));
        if (actions.Contains(ButtonPrompts.Kind) || kinds.Contains(ButtonPrompts.Pressed)) help.AddRange(PromptHelper(actions, kinds.Contains(ButtonPrompts.Pressed)));
        if (actions.Contains("actor-sound")) help.AddRange(ActorSoundHelper);
        // (what older rules ask of it is as it was: everywhere, and whole files)
        if (actions.Contains("sound") && AsksMore(done, project)) help.AddRange(SoundHelpers(done, live, project));
        else if (actions.Contains("sound"))
            help.AddRange(
            [
                "// A sound file of this mod, read once. One played again and again is there once, until a rule stops it or the title screen.",
                "const sounds: Record<string, ReturnType<typeof audio.load>> = {};",
                "let voices: Array<{ file: string; loop: boolean; voice: ReturnType<typeof audio.play> }> = [];",
                "function playSound(file: string, percent: number, loop: boolean) {",
                "  try {",
                "    voices = voices.filter((one) => one.voice.playing());",
                "    if (loop && voices.some((one) => one.file === file && one.loop)) return;",
                "    const sound = sounds[file] ?? (sounds[file] = audio.load(file));",
                "    voices.push({ file, loop, voice: audio.play(sound, { volume: Math.min(Math.max(percent, 0), 200) / 100, loop }) });",
                "  } catch (err) {",
                "    log.warn(`Cannot play ${file}: ${err}`);",
                "  }",
                "}",
                "function stopSound(file: string) {",
                "  for (const one of voices) if (one.file === file) stop(one.voice);",
                "}",
                "function stop(voice: ReturnType<typeof audio.play>) {",
                "  try { voice.stop(); } catch (err) { log.warn(`Cannot stop a sound: ${err}`); }",
                "}",
                "update.on(() => {",
                "  if (voices.length === 0 || state().mode !== \"title\") return;",
                "  for (const one of voices) if (one.loop) stop(one.voice);",
                "  voices = [];",
                "});",
                "",
            ]);
        if (actions.Contains("message"))
            help.AddRange(
            [
                $"// A short line at the top of the screen, of {LongestMessage} letters at most.",
                "function showMessage(text: string, seconds = 3) {",
                "  try {",
                $"    notify(text.slice(0, {LongestMessage}), {{ seconds }});",
                "  } catch (err) {",
                "    log.warn(`Cannot show a message: ${err}`);",
                "  }",
                "}",
                "",
            ]);
        if (actions.Contains("travel"))
            help.AddRange(
            [
                "// The place Link is being taken to.",
                "let bound = \"\";",
                "// Takes Link to the place where he starts in a map, as the game loads any map.",
                "function goTo(map: string) {",
                "  inPlay(() => {",
                "    const stay = (why: unknown) => {",
                "      log.warn(`Link was not taken to ${map}: ${why}`);",
                "      if (bound === placeOf(map)) bound = \"\";",
                "    };",
                "    try {",
                "      bound = placeOf(map);",
                "      world.travel(map).then((result) => { if (!result.done) stay(result.why); }).catch(stay);",
                "    } catch (err) {",
                "      stay(err);",
                "    }",
                "  });",
                "}",
                "// (the map that loads is the one for his age, whichever was named)",
                "mapLoaded.on((e) => {",
                "  if (placeOf(e.map) !== bound) return;",
                "  bound = \"\";",
                "  inPlay(() => visited(e.map));",
                "});",
                .. VisitMarks.Code,
                "",
            ]);
        return help;
    }
}
