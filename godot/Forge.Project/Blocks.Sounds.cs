using System.Buffers.Binary;
using System.Globalization;

namespace OcarinaForge.Project;

public sealed partial record BlockProject
{
    /// <summary>Whether a sound file of the project (<c>res://</c>) is so long that it is read as it plays. Null when the project is not known.</summary>
    public Func<string, bool>? LongSound { get; init; }
}

/// <summary>
/// The sounds a rule plays: any sound file of the project, everywhere or from an actor or a place, a sound placed in a map, and one
/// of the game's own that an actor makes.
/// </summary>
public static partial class Blocks
{
    // ---- the files ----

    /// <summary>What is wrong with a sound's file in a box, or null: a path in the mod's folder as ever, or any sound of the project (<c>res://</c>).</summary>
    static string? SoundFileProblem(string name) => name.StartsWith("res://", StringComparison.Ordinal)
        ? PlacedSounds.NotPlayed(name) is null ? null : "a sound is a .wav, .ogg or .mp3 file of your project."
        : GameBlocks.IsSound(name) ? null : "a sound is a .wav, .ogg or .mp3 file of your project: pick one from the list, or drag one here from FileSystem.";

    /// <summary>A sound's file as a rule keeps it: one that the export puts in the mod as it is by its path there, any other by its path in the project.</summary>
    public static string SoundBox(string path) => path.StartsWith($"res://{ModOverlay.Folder}/", StringComparison.Ordinal) && path[$"res://{ModOverlay.Folder}/".Length..] is var inMod && GameBlocks.IsSound(inMod) && !GameBlocks.TurnedIntoOther(inMod)
        ? inMod : path;

    static string SoundName(string name) => name.Trim() is var file && file.StartsWith("res://", StringComparison.Ordinal) ? file["res://".Length..] : file;

    /// <summary>Has the rules play the author's sound files by their new names.</summary>
    /// <param name="files">Where each file was and is now, below the project's folder.</param>
    internal static void SoundsMoved(string projectDir, IReadOnlyList<(string From, string To)> files, ModFileOutcome outcome)
    {
        var names = files.Where(file => OwnMusic.IsSound(file.From) && OwnMusic.IsSound(file.To)).ToDictionary(file => SoundBox("res://" + file.From), file => SoundBox("res://" + file.To), StringComparer.Ordinal);
        if (names.Count == 0) return;
        try { if (RenameIn(projectDir, "sound", names) is not null) outcome.Done.Add($"The rules in Blocks that play {(names.Count == 1 ? "it follow its new name" : "them follow their new names")}."); }
        // (rules this Forge cannot read say so where they are shown)
        catch (InvalidOperationException) { }
    }

    /// <summary>Whether a text can be the name of one of an actor's sounds.</summary>
    internal static bool IsActorSound(string key) => TypeName.IsMatch(key);

    /// <summary>The sound files of the project (<c>res://</c>) that the rules of a project play, which the export has to put in the mod. None when the rules cannot be read.</summary>
    public static List<string> SoundsOf(string projectDir)
    {
        if (!File.Exists(Path(projectDir))) return [];
        try
        {
            var file = Read(projectDir);
            return SoundsOf([.. file.Rows, .. file.AllRules.Select(ActionsOf).OfType<BlockRow>()]);
        }
        catch (InvalidOperationException) { return []; }
    }

    static List<string> SoundsOf(IReadOnlyList<BlockRow> rows)
    {
        var found = new SortedSet<string>(StringComparer.Ordinal);
        void See(string text)
        {
            foreach (string name in NamesOf(text).Append(text.Trim())) if (name.StartsWith("res://", StringComparison.Ordinal) && PlacedSounds.NotPlayed(name) is null) found.Add(name);
        }
        foreach (var row in rows)
        {
            // (what a function is given may be a sound: it is there by its path, whatever the function does with it)
            MapBoxes(row, (text, _) => { See(text); return text; });
            foreach (var input in row.AllInputs) See(input.Value);
        }
        return [.. found];
    }

    /// <summary>
    /// How long an .ogg file is, in seconds; 0 for one that does not say. The rate is in its first page, and the last page has the
    /// number of the last sample.
    /// </summary>
    internal static double OggSeconds(string file)
    {
        const int most = 1 << 17;
        try
        {
            using var stream = File.OpenRead(file);
            var first = new byte[(int)Math.Min(stream.Length, 4096)];
            stream.ReadExactly(first);
            int head = first.AsSpan().IndexOf("\u0001vorbis"u8);
            if (head < 0 || head + 16 > first.Length) return 0;
            uint rate = BinaryPrimitives.ReadUInt32LittleEndian(first.AsSpan(head + 12));
            stream.Position = Math.Max(0, stream.Length - most);
            var last = new byte[(int)Math.Min(stream.Length, most)];
            stream.ReadExactly(last);
            int page = last.AsSpan().LastIndexOf("OggS"u8);
            if (rate == 0 || page < 0 || page + 14 > last.Length) return 0;
            return Math.Max(0, BinaryPrimitives.ReadInt64LittleEndian(last.AsSpan(page + 6)) / (double)rate);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return 0; }
    }

    /// <summary>The length of a sound of the project's where it matters: of an .ogg file, which is read as it plays when it is long.</summary>
    internal static double SecondsOf(string projectDir, string source) => source.EndsWith(".ogg", StringComparison.OrdinalIgnoreCase) ? OggSeconds(OwnMusic.Disk(projectDir, source)) : 0;

    // ---- checking ----

    /// <summary>Whether an action's sound comes from an actor, which its <see cref="BlockAction.Text"/> then has the file of.</summary>
    public static bool FromActor(BlockAction action) => action.Kind == "actor-sound" || action is { Kind: "sound", Which: "event" or "dealer" or "nearest" } && action.Op != "stop";

    static string? MapSoundProblem(string name) => name.Length == 0 ? "name the sound: pick one from the list." : null;

    static IEnumerable<string> SoundProblems(BlockAction action, string trigger)
    {
        if (action.Kind == "actor-sound")
        {
            foreach (string text in SourceProblems(action, trigger, SoundBlocks.ActorsFor(trigger))) yield return text;
            if (action.Name.Trim().Length == 0) yield return "choose the sound: pick one from the list.";
            else if (!TypeName.IsMatch(action.Name.Trim())) yield return "a sound of an actor's is one of the list, such as Greeting.";
            yield break;
        }
        if (MapSoundProblem(action.Name.Trim()) is { } unnamed) yield return unnamed;
        if (!SoundBlocks.MapWays.Any(way => way.Op == action.Op)) yield return "choose to play or to stop the sound.";
    }

    /// <summary>What is wrong with where a sound comes from.</summary>
    static IEnumerable<string> SourceProblems(BlockAction action, string trigger, string[] places)
    {
        string which = action.Which ?? "", file = action.Text.Trim();
        var problems = new List<string>();
        if (!places.Contains(which))
            problems.Add(SoundBlocks.Places.FirstOrDefault(place => place.Id == which).Words is { } words && which.Length > 0 ? $"\"{words}\" comes with another trigger: choose where the sound comes from." : "choose where the sound comes from.");
        else if (FromActor(action))
        {
            if (file.Length > 0 && !ActorName.IsMatch(file)) problems.Add("an actor's file has letters, digits and _ only.");
            else if (file.Length == 0 && which == "nearest") problems.Add("name the actor the sound comes from, such as Enemy_Octorok: pick one from the list.");
        }
        if (action.Kind == "sound" && which.Length > 0 && (action.Within ?? "").Trim().Length > 0) CheckNumber(problems, "how far it is heard", action.Within!, 1, SoundBlocks.FarthestHeard);
        return problems;
    }

    // ---- words ----

    /// <summary>The actor a sound comes from, in words.</summary>
    static string SourceName(BlockAction action) => TargetWords(action with { Name = action.Text });

    static string SourceWords(BlockAction action) => (action.Which ?? "") switch { "" => "", "link" => " where Link is", _ => " from " + SourceName(action) };

    // ---- the code ----

    static string MapSoundCode(BlockAction action) => $"sounds.{(action.Op == "stop" ? "stop" : "play")}({NameCode(action.Name)});";

    static string ActorSoundCode(BlockAction action) => $"actorSound({Quote(action.Name.Trim())}, {TargetCode(action with { Name = action.Text })});";

    /// <summary>What a sound that comes from somewhere has beside: how far it is heard, and the actor it comes from. Nothing for one that is heard everywhere.</summary>
    static string SourceCode(BlockAction action)
    {
        if ((action.Which ?? "").Length == 0) return "";
        string far = (action.Within ?? "").Trim() is { Length: > 0 } within ? Number(within) : SoundBlocks.UsuallyHeard.ToString(CultureInfo.InvariantCulture);
        return $", {far}" + (FromActor(action) ? $", {TargetCode(action with { Name = action.Text })}" : "");
    }

    /// <summary>The files that are read as they play, by their paths in the mod.</summary>
    static List<string> LongSounds(IReadOnlyList<BlockRow> done, BlockProject project) =>
        project.LongSound is { } isLong ? [.. SoundsOf(done).Where(isLong).Select(PlacedSounds.InMod)] : [];

    /// <summary>Whether a rule asks more of a sound than one heard everywhere and read as a whole.</summary>
    static bool AsksMore(IReadOnlyList<BlockRow> done, BlockProject project) =>
        done.SelectMany(row => row.Then).Any(action => action is { Kind: "sound", Which.Length: > 0 } && action.Op != "stop") || LongSounds(done, project).Count > 0;

    /// <summary>What plays the sounds when one of them comes from somewhere, or is long.</summary>
    static List<string> SoundHelpers(IReadOnlyList<BlockRow> done, bool live, BlockProject project)
    {
        var played = done.SelectMany(row => row.Then).Where(action => action.Kind == "sound" && action.Op != "stop").ToList();
        bool actors = played.Any(FromActor), placed = played.Any(action => (action.Which ?? "").Length > 0);
        var streamed = LongSounds(done, project);
        string most = SoundBlocks.FarthestHeard.ToString(CultureInfo.InvariantCulture);
        return
        [
            "// A sound file of this mod, read once. One played again and again is there once, until a rule stops it or the title screen.",
            .. placed ? new[] { "// One that comes from somewhere is there once for each place, and also ends as Link leaves the map" + (actors ? " or the actor it comes from is gone." : ".") } : [],
            "const sounds: Record<string, ReturnType<typeof audio.load>> = {};",
            .. streamed.Count > 0 ? new[] { "// (a long one is read as it plays: a mod has 32 MB for the others)", $"const streamed = [{string.Join(", ", streamed.Select(Quote))}];" } : [],
            "type Playing = { file: string; loop: boolean; voice: ReturnType<typeof audio.play>; " + (placed ? "place: string; map: string | null; " : "") + "};",
            "let voices: Playing[] = [];",
            $"function playSound(file: string, percent: number, loop: boolean{(placed ? ", far?: number" : "")}{(actors ? ", from?: () => Actors" : "")}) {{",
            "  try {",
            "    voices = voices.filter((one) => one.voice.playing());",
            .. placed && actors ? new[]
            {
                "    const who = from?.()[0];",
                "    if (from && !who) { log.info(`${file} was not played: the actor it comes from is not here.`); return; }",
            } : [],
            .. placed ? new[]
            {
                $"    const at = far === undefined{(actors ? " || who" : "")} ? undefined : player.state()?.position;",
                $"    if (far !== undefined && !at{(actors ? " && !who" : "")}) return;",
                $"    const place = far === undefined ? \"\" : {(actors ? "who ? who.key : " : "")}\"Link\";",
                "    if (loop && voices.some((one) => one.file === file && one.loop && one.place === place)) return;",
            } : ["    if (loop && voices.some((one) => one.file === file && one.loop)) return;"],
            "    const sound = sounds[file] ?? (sounds[file] = " + (streamed.Count > 0 ? "streamed.includes(file) ? audio.load(file, { stream: true }) : " : "") + "audio.load(file));",
            "    const volume = Math.min(Math.max(percent, 0), 200) / 100;",
            .. placed ? new[]
            {
                // (at its loudest up to two metres, as Longshot has it when nothing is said of it)
                $"    const reach = {(live ? $"Math.min(Math.max(far ?? 1, 1), {most})" : "far ?? 1")};",
                "    const options = { volume, loop, near: Math.min(2, reach / 2), far: reach };",
                $"    const voice = {(actors ? "who ? sound.playOn(who.actor, options) : " : "")}at ? sound.playAt(at, options) : audio.play(sound, {{ volume, loop }});",
                "    voices.push({ file, loop, voice, place, map: state().map });",
            } : ["    voices.push({ file, loop, voice: audio.play(sound, { volume, loop }) });"],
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
            .. placed ? new[]
            {
                "  if (voices.length === 0) return;",
                "  const { mode, map } = state();",
                "  for (const one of voices) {",
                "    if (!one.loop || !one.voice.playing()) continue;",
                actors ? "    const gone = one.place !== \"\" && (one.map !== map || (one.place !== \"Link\" && actors.list({ key: one.place, limit: 1 }).length === 0));"
                    : "    const gone = one.place !== \"\" && one.map !== map;",
                "    if (mode === \"title\" || gone) stop(one.voice);",
                "  }",
                "  if (mode === \"title\") voices = [];",
            } :
            [
                "  if (voices.length === 0 || state().mode !== \"title\") return;",
                "  for (const one of voices) if (one.loop) stop(one.voice);",
                "  voices = [];",
            ],
            "});",
            "",
        ];
    }

    static readonly string[] ActorSoundHelper =
    [
        "// One of an actor's own sounds, which the game plays as it plays the actor's others. It takes them only in play, and eight a second.",
        "function actorSound(sound: string, from: () => Actors) {",
        "  inPlay(() => {",
        "    try {",
        "      const [who] = from();",
        "      if (!who) log.info(`${sound} was not played: the actor that makes it is not here.`);",
        "      else if (!actors.playSound(who.actor, sound)) log.warn(`${who.file} did not make the sound ${sound}: too many at once, or it has just gone.`);",
        "    } catch (err) {",
        "      log.warn(`An actor cannot make the sound ${sound}: ${err}`);",
        "    }",
        "  });",
        "}",
        "",
    ];
}

/// <summary>The sound files of the project that rules play. Those in the mod's own folder are in the mod already.</summary>
sealed class BlockSoundsPart : IModPart
{
    public ModTurn Turn => ModTurn.AfterTalk;
    public bool Any(string projectDir) => Blocks.SoundsOf(projectDir).Count > 0;

    public void Add(ModBuild mod)
    {
        // (a sound in a map is in the mod already, by the same path, and what is wrong with it was said there)
        var there = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try { there.UnionWith(PlacedSounds.Read(mod.ProjectDir).Select(sound => PlacedSounds.InMod(sound.Source))); }
        catch (InvalidOperationException) { }
        foreach (string source in Blocks.SoundsOf(mod.ProjectDir).Where(source => there.Add(PlacedSounds.InMod(source))))
        {
            var sound = new PlacedSound("", "", 0, 0, 0, source, 1, 1, 0, 0, false, false, Blocks.SecondsOf(mod.ProjectDir, source));
            if (PlacedSounds.Data(mod.ProjectDir, sound, out string? why) is { } data) mod.Files.Add((PlacedSounds.InMod(source), data));
            else mod.Warnings.Add($"{source}: not heard when a rule plays it: {why}.");
        }
    }
}
