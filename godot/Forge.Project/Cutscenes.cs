using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace OcarinaForge.Project;

/// <summary>A point of a map, in the game's metres (y up).</summary>
public sealed record CutPoint(double X, double Y, double Z);

/// <summary>What the camera sees from: where it is, the point it looks at, how wide (degrees, top to bottom) and how far it leans.</summary>
public sealed record CutView(CutPoint At, CutPoint Look, double Fov = 50, double Roll = 0);

/// <summary>A line a character says, in a box at the bottom of the picture.</summary>
/// <param name="Start">Seconds after its shot begins.</param>
/// <param name="Seconds">How long it stays (into the next shot too, if it is longer than what is left of its own).</param>
/// <param name="Meanwhile">Whether the rest goes on while the game's box is open. Else the cutscene stands still until the player goes on.</param>
public sealed record CutLine(string Speaker, string Text, double Start, double Seconds, bool Meanwhile = false);

/// <summary>
/// One shot: the camera goes from one view to another, or stands still.
/// </summary>
/// <param name="From">Where it begins; null until one is taken from the editor.</param>
/// <param name="To">Where it ends; null for a camera that does not move.</param>
/// <param name="Ease">How it moves (<see cref="Cutscenes.Eases"/>).</param>
/// <param name="Blend">Seconds it takes to come over from the view before it; 0 is a cut.</param>
public sealed record CutShot(double Seconds, CutView? From = null, CutView? To = null, string Ease = "smooth", double Blend = 0,
    List<CutLine>? Lines = null)
{
    [JsonIgnore] public List<CutLine> AllLines => Lines ?? [];
}

/// <summary>
/// A cutscene of the mod's own: made in Godot's Animation panel (<paramref name="Timeline"/>), or, before Forge used that,
/// as a list of shots.
/// </summary>
/// <param name="Map">The game's name of the map its views are of; it plays there only.</param>
/// <param name="Bars">Black bars above and below the picture.</param>
/// <param name="Skip">The player can skip it (the + button).</param>
public sealed record Cutscene(string Name, string Map, bool Bars, bool Skip, List<CutShot> Shots, CutTimeline? Timeline = null)
{
    [JsonIgnore] public double Seconds => Timeline?.Seconds ?? Shots.Sum(shot => shot.Seconds);

    /// <summary>Whether anything is said in it.</summary>
    [JsonIgnore] public bool Speaks => Timeline is { } timeline ? timeline.Lines.Count > 0 : Shots.Any(shot => shot.AllLines.Count > 0);
}

/// <summary>The mod's cutscenes as kept in <c>mod/.cutscenes/main.json</c>, with the hashes of the two scripts last written for them.</summary>
public sealed record CutsceneFile(int Format, List<Cutscene> Scenes, string? Written = null, string? WrittenPlayer = null);

/// <summary>
/// Cutscenes of a mod's own, made in Godot's Animation panel with the Cutscenes tab, kept as Forge read them from their scenes in <c>mod/.cutscenes/main.json</c>
/// (Forge's own, not exported) and written one way to <c>mod/src/cutscenes.generated.ts</c>, which a script or a block plays
/// by name. What plays them is a script of its own beside it (<c>cutscenes-player.generated.tsx</c>), the same for every mod.
/// Longshot's camera override shows the views; what else happens is an event of the game's (<see cref="CutsceneEvents"/>).
/// </summary>
public static class Cutscenes
{
    public const string Folder = ".cutscenes", FileName = "main.json";
    /// <summary>The folder of the project with their scenes.</summary>
    public const string SceneFolder = "cutscenes";
    public const string Generated = "cutscenes.generated.ts", GeneratedPlayer = "cutscenes-player.generated.tsx";
    public const int Format = 2; // (2: cutscenes with a timeline)
    public const string Marker = "// Written by Ocarina Forge from mod/.cutscenes/main.json. Do not edit: change the cutscenes in the Cutscenes tab.";
    public const string PlayerMarker = "// Written by Ocarina Forge: plays the cutscenes of cutscenes.generated.ts. Do not edit.";

    public const int MostShots = 64, MostLines = 16, LongestText = 240, LongestSpeaker = 40;
    public const double ShortestShot = 0.1, LongestShot = 120, LeastFov = 5, MostFov = 140, LongestTimeline = 600;
    public const int MostCues = 500, MostSaid = 100;

    /// <summary>How a camera moves from a shot's first view to its last: the id kept, and the words the choice shows.</summary>
    public static readonly (string Id, string Words)[] Eases =
        [("smooth", "starts and stops softly"), ("even", "at one speed"), ("in", "starts softly"), ("out", "stops softly")];

    static readonly Regex ValidName = new(@"^[A-Za-z][A-Za-z0-9_ ]{0,47}$", RegexOptions.Compiled);

    /// <summary>Whether a text can be a cutscene's name.</summary>
    public static bool IsName(string name) => ValidName.IsMatch(name.Trim()) && !Same(name, BlockValues.NoEquipment);

    static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static string Path(string projectDir) => System.IO.Path.Combine(ModOverlay.Path(projectDir), Folder, FileName);
    static string ScriptPath(string projectDir, string name) => System.IO.Path.Combine(ModScripts.Path(projectDir), name);

    /// <summary>Two names are one cutscene's when only capitals and the spaces around them differ.</summary>
    public static bool Same(string one, string other) => string.Equals(one.Trim(), other.Trim(), StringComparison.OrdinalIgnoreCase);

    // ---- making them ----

    public static Cutscene New(IReadOnlyList<Cutscene> others, string map = "") =>
        new(FreeName(others, "My cutscene"), map, Bars: true, Skip: true, [new CutShot(3)]);

    /// <summary>A name no other cutscene has: "My cutscene", "My cutscene 2"...</summary>
    public static string FreeName(IReadOnlyList<Cutscene> others, string wanted)
    {
        string stem = Regex.Replace(wanted.Trim(), @" \d+$", "");
        if (stem.Length > 44) stem = stem[..44].TrimEnd();
        for (int n = 1; ; n++)
        {
            string name = n == 1 ? stem : $"{stem} {n}";
            if (!others.Any(item => Same(item.Name, name))) return name;
        }
    }

    /// <summary>A line after the ones a shot has: it starts as the last one ends, while the shot lasts.</summary>
    public static CutLine NewLine(CutShot shot)
    {
        var last = shot.AllLines.MaxBy(line => line.Start);
        double start = last is null ? 0 : last.Start + last.Seconds;
        return new CutLine(last?.Speaker ?? "", "", start < shot.Seconds ? Math.Round(start, 3) : 0, 2.5);
    }

    // ---- when and what (the editor's preview reads these; the player does the same sums) ----

    /// <summary>How far along its way a camera is (0 to 1) at a share of its shot's time.</summary>
    public static double Eased(string ease, double k)
    {
        k = Math.Clamp(k, 0, 1);
        return ease switch { "even" => k, "in" => k * k, "out" => k * (2 - k), _ => k * k * (3 - 2 * k) };
    }

    public static CutView Mix(CutView a, CutView b, double k)
    {
        double Between(double from, double to) => from + (to - from) * k;
        CutPoint Point(CutPoint from, CutPoint to) => new(Between(from.X, to.X), Between(from.Y, to.Y), Between(from.Z, to.Z));
        return new CutView(Point(a.At, b.At), Point(a.Look, b.Look), Between(a.Fov, b.Fov), Between(a.Roll, b.Roll));
    }

    /// <summary>
    /// The view at a time of the cutscene, in seconds. The first shot's blend comes from the game's own camera, which the
    /// editor does not have, so it is shown as a cut. Null where the shot has no view yet.
    /// </summary>
    public static CutView? ViewAt(Cutscene scene, double time)
    {
        if (scene.Timeline is { } timeline) return ViewAt(timeline.Camera, time);
        CutView? before = null;
        double begins = 0;
        for (int i = 0; i < scene.Shots.Count; i++)
        {
            var shot = scene.Shots[i];
            if (time < begins + shot.Seconds || i == scene.Shots.Count - 1)
            {
                if (shot.From is not { } from) return null;
                double t = time - begins;
                var view = shot.To is { } to ? Mix(from, to, Eased(shot.Ease, t / shot.Seconds)) : from;
                return before is not null && t < shot.Blend ? Mix(before, view, Eased("smooth", t / shot.Blend)) : view;
            }
            before = shot.To ?? shot.From;
            begins += shot.Seconds;
        }
        return null;
    }

    /// <summary>The view of a timeline's camera: evenly from key to key, and at a cut the key after it.</summary>
    static CutView? ViewAt(List<CutKey> camera, double time)
    {
        int at = camera.FindLastIndex(key => key.Time <= time);
        if (at < 0) return camera.FirstOrDefault()?.View;
        return at == camera.Count - 1 ? camera[at].View
            : Mix(camera[at].View, camera[at + 1].View, (time - camera[at].Time) / (camera[at + 1].Time - camera[at].Time));
    }

    /// <summary>The line said at a time: of those that are on, the one that began last.</summary>
    public static CutLine? LineAt(Cutscene scene, double time)
    {
        if (scene.Timeline is { } timeline)
            return timeline.Lines.Where(line => line.Start <= time && time < line.Start + line.Seconds).OrderBy(line => line.Start).LastOrDefault();
        CutLine? found = null;
        double begins = 0, began = -1;
        foreach (var shot in scene.Shots)
        {
            foreach (var line in shot.AllLines)
                if (begins + line.Start is var at && at <= time && time < at + line.Seconds && at >= began) (found, began) = (line, at);
            begins += shot.Seconds;
        }
        return found;
    }

    /// <summary>When a shot begins, in seconds from the cutscene's start.</summary>
    public static double Begins(Cutscene scene, int shot) => scene.Shots.Take(shot).Sum(item => item.Seconds);

    // ---- what is wrong ----

    /// <summary>What is wrong with a cutscene, each with the shot it is about (-1: the cutscene); empty when it can play.</summary>
    public static List<(int Shot, string Text)> ProblemsOf(Cutscene scene, IReadOnlyList<Cutscene> all)
    {
        var problems = new List<(int, string)>();
        if (scene.Name.Trim().Length == 0) problems.Add((-1, "Name the cutscene."));
        else if (!IsName(scene.Name))
            problems.Add((-1, "A cutscene's name starts with a letter and has letters, digits, _ and spaces only, such as Saria waits (not none)."));
        else if (all.Any(item => !ReferenceEquals(item, scene) && Same(item.Name, scene.Name)))
            problems.Add((-1, $"Another cutscene is called {scene.Name.Trim()} already."));
        if (scene.Map.Trim().Length > 0 && !Regex.IsMatch(scene.Map.Trim(), @"^[A-Za-z0-9_.-]+$"))
            problems.Add((-1, "A map's name has letters, digits, _, . and - only."));
        if (scene.Timeline is { } timeline)
        {
            problems.AddRange(TimelineProblems(timeline).Distinct().Select(text => (-1, text)));
            return problems;
        }
        if (scene.Shots.Count == 0) problems.Add((-1, "Add a shot."));
        if (scene.Shots.Count > MostShots) problems.Add((-1, $"At most {MostShots} shots."));
        for (int i = 0; i < scene.Shots.Count; i++)
        {
            var shot = scene.Shots[i];
            void Say(string text) => problems.Add((i, text));
            if (!(shot.Seconds is >= ShortestShot and <= LongestShot)) Say("A shot lasts from 0.1 to 120 seconds.");
            if (shot.From is null) Say("Take where the camera starts: put the 3D view where it should be, then press Use this view.");
            foreach (var view in new[] { shot.From, shot.To }.OfType<CutView>()) if (ViewProblem(view) is { } wrong) Say(wrong);
            if (!Eases.Any(item => item.Id == shot.Ease)) Say("Choose how the camera moves.");
            if (!(shot.Blend >= 0 && shot.Blend <= shot.Seconds)) Say("Coming over from the view before takes from 0 seconds (a cut) to as long as the shot.");
            if (shot.AllLines.Count > MostLines) Say($"At most {MostLines} lines in a shot.");
            for (int k = 0; k < shot.AllLines.Count; k++)
            {
                var line = shot.AllLines[k];
                string label = shot.AllLines.Count > 1 ? $"Line {k + 1}: " : "";
                if (line.Text.Trim().Length == 0) Say(label + "write what is said.");
                if (line.Text.Length > LongestText) Say(label + $"at most {LongestText} characters: make it two lines.");
                if (line.Speaker.Length > LongestSpeaker) Say(label + $"a name has at most {LongestSpeaker} characters.");
                if (!(line.Start >= 0 && line.Start < shot.Seconds)) Say(label + "it starts within its shot.");
                if (!(line.Seconds is >= ShortestShot and <= LongestShot)) Say(label + "it stays from 0.1 to 120 seconds.");
            }
        }
        return problems;
    }

    static IEnumerable<string> TimelineProblems(CutTimeline timeline)
    {
        if (!(timeline.Seconds is >= ShortestShot and <= LongestTimeline))
            yield return $"A cutscene lasts from {ShortestShot.ToString(CultureInfo.InvariantCulture)} to {LongestTimeline} seconds: set the animation's length in the Animation panel.";
        if (!(timeline.Blend >= 0 && timeline.Blend <= timeline.Seconds)) yield return "Coming over from the game's view takes from 0 seconds (a cut) to as long as the cutscene.";
        if (timeline.Around is { At: null }) yield return "It plays around Link, so he has to be in it: add Link as a performer and save the scene. Where he stands at 0 s is where he is in the game as it begins.";
        if (timeline.Camera.Count == 0) yield return "Say what the camera sees: put the 3D view where it should be, then press Key the camera.";
        foreach (var key in timeline.Camera) if (ViewProblem(key.View) is { } wrong) yield return $"At {Seconds(key.Time)}: {wrong}";
        for (int i = 1; i < timeline.Camera.Count; i++)
            if (!(timeline.Camera[i].Time >= timeline.Camera[i - 1].Time)) { yield return "The camera's keys are not in order."; break; }
        if (timeline.Lines.Count > MostSaid) yield return $"At most {MostSaid} lines.";
        if (timeline.Cues.Count > MostCues) yield return $"At most {MostCues} things happen in a cutscene.";
        foreach (var line in timeline.Lines)
        {
            string at = $"The line at {Seconds(line.Start)}: ";
            if (line.Text.Trim().Length == 0) yield return at + "write what is said.";
            if (line.Text.Length > LongestText) yield return at + $"at most {LongestText} characters: make it two lines.";
            if (CutLive.UnknownIn(line.Text).FirstOrDefault() is { } hole)
                yield return at + $"{{{hole}}} is not known here: a line can show {string.Join(", ", CutLive.Numbers.Select(item => CutLive.Braced(item.Name)))}.";
            if (line.Speaker.Length > LongestSpeaker) yield return at + $"a name has at most {LongestSpeaker} characters.";
            if (!(line.Start >= 0 && line.Start < timeline.Seconds)) yield return at + "it starts before the cutscene's end.";
            if (!(line.Seconds is >= ShortestShot and <= LongestShot)) yield return at + "it stays from 0.1 to 120 seconds.";
        }
        foreach (var cue in timeline.Cues)
            if (CutsceneCues.ProblemOf(cue, timeline) is { } wrong) yield return $"At {Seconds(cue.Time)}, {CutsceneCues.Of(cue.Kind)?.Words ?? cue.Kind}: {wrong}";
    }

    static string Seconds(double time) => time.ToString("0.##", CultureInfo.InvariantCulture) + " s";

    static string? ViewProblem(CutView view)
    {
        double[] numbers = [view.At.X, view.At.Y, view.At.Z, view.Look.X, view.Look.Y, view.Look.Z];
        if (!numbers.All(value => Math.Abs(value) <= 100_000)) return "A view is more than 100 km away.";
        double x = view.At.X - view.Look.X, y = view.At.Y - view.Look.Y, z = view.At.Z - view.Look.Z;
        if (x * x + y * y + z * z < 0.0001) return "The camera is on the point it looks at.";
        if (!(view.Fov is >= LeastFov and <= MostFov)) return $"The view's angle is from {LeastFov} to {MostFov} degrees.";
        return view.Roll is >= -180 and <= 180 ? null : "The camera leans from -180 to 180 degrees.";
    }

    /// <summary>What a cutscene does that the player may not see as meant: no error, but worth saying.</summary>
    public static List<string> NotesOf(Cutscene scene)
    {
        var notes = new List<string>();
        if (scene.Map.Trim().Length == 0)
            notes.Add("No map: it plays wherever Link is, at these points of that map"
                + (scene.Speaks ? ", and its lines are in a box of the mod's own, not the game's." : "."));
        if (scene.Timeline is { } timeline)
        {
            notes.AddRange(timeline.AllNotes);
            if (scene.Map.Trim().Length == 0 && timeline.Cues.Any(CutsceneCues.InEvent))
                notes.Add("Without a map there is no event of the game's to move anyone or play anything in: of these only its flags are set, by the mod's script.");
            foreach (var late in timeline.Cues.Where(cue => cue.Kind == "sound" && scene.Seconds - cue.Time < 0.5))
                notes.Add($"The sound {late.Name} starts as the cutscene ends. The game holds the last picture until it is over, for {CutsceneEvents.LongestRest} seconds at most.");
            if (timeline.Cues.Where(cue => cue.Kind is "fade-out" or "fade-in").MaxBy(cue => cue.Time) is { Kind: "fade-out" })
                notes.Add("It ends with the picture faded out: add a fade in, or the player may be left with an empty picture.");
            foreach (var twin in timeline.Performers.Where(who => !who.Made && who.Instance.Length == 0 && who.Actor != CutsceneCues.Link)
                .GroupBy(who => who.Actor).Where(group => group.Count() > 1))
                notes.Add($"{string.Join(" and ", twin.Select(who => who.Id))} are both {twin.Key}, and the map has no names that tell them apart: the game may take either for the other.");
        }
        if (InGameBox(scene))
            notes.Add((scene.Speaks ? "The game's own text box says the lines: each stays until the player presses A, and the camera and the timeline stand still until then. " : "")
                + "It plays as an event of the game's, which has no black bars and is not skipped.");
        if (CutsceneEvents.Lines(scene).Any(said => said.To - said.From < said.Line.Seconds - 0.001 && said.To < scene.Seconds - 0.001))
            notes.Add("A line starts before the one before it ends. " + (InGameBox(scene)
                ? "The game says them one after another; the preview shows only the later one."
                : "Only the later one shows then."));
        if (scene.Shots.Count > 0 && scene.Shots[^1].AllLines.Any(line => line.Start + line.Seconds > scene.Shots[^1].Seconds + 0.001))
            notes.Add("The last line is cut off as the cutscene ends: make the last shot longer.");
        return notes;
    }

    // ---- the scripts ----

    /// <summary>
    /// Whether an event of the game's plays with it (<see cref="CutsceneEvents"/>), which says its lines in the game's own text
    /// box and moves its performers. The event is a placement of the cutscene's map, so one of no map has the mod's own box.
    /// </summary>
    public static bool InGameBox(Cutscene scene) => scene.Map.Trim().Length > 0
        && (scene.Speaks || scene.Timeline is { } timeline && timeline.Cues.Any(CutsceneCues.InEvent));

    /// <summary>The script with the cutscenes that can play; one with a problem is left out.</summary>
    /// <param name="projectDir">The project, whose name is in the names of the flags its cutscenes' events use.</param>
    public static string Compile(IReadOnlyList<Cutscene> scenes, string projectDir = "")
    {
        var code = new StringBuilder(Marker).Append('\n')
            .Append("// In a script: import { cutscenes } from \"./").Append(Generated).Append("\"; then await cutscenes.play(\"its name\").\n")
            .Append("import { player } from \"./").Append(GeneratedPlayer).Append("\";\n");
        // (only a mod that has sounds of its own asks for the permission to play them)
        bool sounds = scenes.Any(scene => scene.Timeline?.Cues.Any(cue => cue.Kind == "own-sound") == true && ProblemsOf(scene, scenes).Count == 0);
        // The same for what it reads of Link as it begins.
        var whole = scenes.Where(scene => ProblemsOf(scene, scenes).Count == 0).ToList();
        bool around = whole.Any(scene => scene.Timeline?.Around is not null);
        // And whether it goes by where others are.
        bool cast = whole.Any(scene => scene.Timeline?.Frames?.Any(frame => (frame.Follow?.Who ?? "") + (frame.Look?.Who ?? "") != "") == true);
        var numbers = whole.SelectMany(scene => scene.Shots.SelectMany(shot => shot.AllLines).Concat(scene.Timeline?.Lines ?? []).SelectMany(line => CutLive.NumbersIn(line.Text))
            .Concat(scene.Timeline?.Cues.Select(cue => CutLive.NumberOf(cue.Live)).OfType<string>() ?? [])).ToHashSet();
        if (sounds) code.Append("import audio from \"longshot/audio\";\n");
        if (around || cast) code.Append("import actors from \"longshot/actors\";\n");
        if (numbers.Any(CutLive.OfFlags)) code.Append("import { flags } from \"longshot/game\";\n");
        if (around || !numbers.All(CutLive.OfFlags)) code.Append("import link from \"longshot/player\";\n");
        code.Append("\nexport const cutscenes = player({\n");
        foreach (var scene in scenes)
        {
            if (ProblemsOf(scene, scenes).Count > 0)
            {
                code.Append("  // ").Append(Regex.Replace(scene.Name, @"[^\w ]", " ").Trim()).Append(" is not complete, so it is left out.\n");
                continue;
            }
            code.Append("  ").Append(Quote(scene.Name.Trim())).Append(": {\n    map: ").Append(Quote(scene.Map.Trim())).Append(", bars: ")
                .Append(scene.Bars ? "true" : "false").Append(", skip: ").Append(scene.Skip ? "true" : "false");
            if (InGameBox(scene))
            {
                code.Append(",\n    event: { go: ").Append(Quote(CutsceneEvents.GoFlag(projectDir, scene))).Append(", cue: ")
                    .Append(Quote(CutsceneEvents.CueFlag(projectDir, scene)));
                if (CutsceneEvents.Live(projectDir, scene) is { Count: > 0 } live)
                    code.Append(", live: { ").AppendJoin(", ", live.Select(item => $"{Quote(item.Number)}: {Quote(item.Flag)}")).Append(" }");
                if (CutsceneEvents.AngleCuts(scene) is { Count: > 0 } cuts)
                    code.Append(", cuts: { flag: ").Append(Quote(CutsceneEvents.CutFlag(projectDir, scene))).Append(", at: [").AppendJoin(", ", cuts.Select(Number)).Append("] }");
                code.Append(" }");
            }
            if (scene.Timeline is { } timeline)
            {
                TimelineCode(code, scene, timeline);
                continue;
            }
            code.Append(",\n    shots: [\n");
            var said = CutsceneEvents.Lines(scene);
            foreach (var (shot, begins) in scene.Shots.Select((shot, at) => (shot, Begins(scene, at))))
            {
                code.Append("      {\n        seconds: ").Append(Number(shot.Seconds)).Append(", ease: ").Append(Quote(shot.Ease)).Append(", blend: ")
                    .Append(Number(shot.Blend)).Append(",\n        from: ").Append(ViewCode(shot.From!));
                if (shot.To is { } to) code.Append(",\n        to: ").Append(ViewCode(to));
                code.Append(",\n        lines: [");
                foreach (var line in shot.AllLines)
                    code.Append("\n          { who: ").Append(Quote(line.Speaker.Trim())).Append(", says: ").Append(Quote(line.Text.Trim()))
                        .Append(", at: ").Append(Number(line.Start)).Append(", seconds: ").Append(Number(line.Seconds))
                        .Append(Goes(said.First(item => ReferenceEquals(item.Line, line)), begins)).Append(" },");
                code.Append(shot.AllLines.Count > 0 ? "\n        ],\n      },\n" : "],\n      },\n");
            }
            code.Append("    ],\n  },\n");
        }
        code.Append('}');
        if (sounds) code.Append(", (file) => audio.load(file)"); else if (around || cast || numbers.Count > 0) code.Append(", undefined");
        if (around || cast || numbers.Count > 0)
        {
            code.Append(", {\n");
            if (numbers.Count > 0)
            {
                code.Append("  // what lines and flags have in braces, as a cutscene begins\n  numbers: () => {\n");
                if (!numbers.All(CutLive.OfFlags)) code.Append("    const now = link.state();\n");
                code.Append("    return { ").AppendJoin(", ", CutLive.Numbers.Where(item => numbers.Contains(item.Name)).Select(item => $"{Quote(item.Name)}: {item.Code}")).Append(" };\n  },\n");
            }
            if (around)
                code.Append("  // where Link is and the way he faces, in degrees\n  link: () => {\n    const at = link.state()?.position;\n")
                    .Append("    const yaw = actors.list({ type: \"Player\" }).find((me) => me.rotation)?.rotation?.yaw;\n")
                    .Append("    return at && yaw !== undefined ? { ...at, yaw } : null;\n  },\n");
            if (cast)
                code.Append("  // who is in the game now, and how their bones are\n  cast: (file) => actors.list(file === \"\" ? { type: \"Player\" } : { file, limit: 1024 }),\n")
                    .Append("  bones: (key) => {\n    const [found] = actors.list({ key, limit: 1 });\n    return found ? actors.pose(found.actor) : null;\n  },\n");
            code.Append('}');
        }
        return code.Append(");\n").ToString();
    }

    /// <summary>When the cutscene goes on after a line, or that it does not stand still for it.</summary>
    static string Goes(CutsceneEvents.Said said, double begins) =>
        said.Line.Meanwhile ? ", meanwhile: true" : $", on: {Number(Math.Round(said.On - begins, 3))}";

    static void TimelineCode(StringBuilder code, Cutscene scene, CutTimeline timeline)
    {
        code.Append(",\n    seconds: ").Append(Number(timeline.Seconds)).Append(", blend: ").Append(Number(timeline.Blend));
        if (timeline.Around is { At: { } from } around)
            code.Append(",\n    // where Link is in these points; the game has him elsewhere, and all of them turn and move with him\n    around: { x: ").Append(Number(from.X)).Append(", y: ")
                .Append(Number(from.Y)).Append(", z: ").Append(Number(from.Z)).Append(", yaw: ").Append(Number(around.Turn)).Append(" }");
        code
            .Append(",\n    // when, where the camera is, the point it looks at, how wide it sees, how far it leans; two of one time are a cut; a last number is the frame it is in\n    camera: [\n");
        foreach (var (time, view, frame) in timeline.Camera)
        {
            code.Append("      [").AppendJoin(", ", new[] { time, view.At.X, view.At.Y, view.At.Z, view.Look.X, view.Look.Y, view.Look.Z, view.Fov, view.Roll }
                .Select(value => Number(Math.Round(value, 3))));
            if (CutFrame.Number(timeline.Frames, frame) is > 0 and var n) code.Append(", ").Append(n);
            code.Append("],\n");
        }
        code.Append("    ],\n");
        CutFrame.Code(code, timeline, Number, Quote);
        code.Append("    lines: [\n");
        foreach (var said in CutsceneEvents.Lines(scene))
        {
            var line = said.Line;
            code.Append("      { who: ").Append(Quote(line.Speaker.Trim())).Append(", says: ").Append(Quote(line.Text.Trim()))
                .Append(", at: ").Append(Number(line.Start)).Append(", seconds: ").Append(Number(line.Seconds)).Append(Goes(said, 0)).Append(" },\n");
        }
        code.Append("    ],\n    cues: [\n");
        foreach (var cue in timeline.Cues.OrderBy(cue => cue.Time))
            if (CutsceneCues.Code(cue, Number, Quote) is { } told) code.Append("      ").Append(told).Append(",\n");
        code.Append("    ],\n    shots: [],\n  },\n");
    }

    static string Number(double value) => value.ToString("R", CultureInfo.InvariantCulture);
    static string Quote(string text) => JsonSerializer.Serialize(text, Json).Replace("\u2028", "\\u2028").Replace("\u2029", "\\u2029");
    static string PointCode(CutPoint at) => $"{{ x: {Number(at.X)}, y: {Number(at.Y)}, z: {Number(at.Z)} }}";
    static string ViewCode(CutView view) =>
        $"{{ at: {PointCode(view.At)}, look: {PointCode(view.Look)}, fov: {Number(view.Fov)}, roll: {Number(view.Roll)} }}";

    /// <summary>What plays them (the same text for every mod): <c>Cutscenes.player.tsx</c>, kept inside this assembly.</summary>
    public static string Player { get; } = ReadPlayer();

    static string ReadPlayer()
    {
        using var stream = typeof(Cutscenes).Assembly.GetManifestResourceStream("Cutscenes.player.tsx")!;
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return PlayerMarker + "\n" + reader.ReadToEnd().Replace("\r\n", "\n");
    }

    // ---- the files ----

    /// <summary>The project's cutscenes; none when it has no file of them.</summary>
    public static CutsceneFile Read(string projectDir)
    {
        string file = Path(projectDir);
        if (!File.Exists(file)) return new CutsceneFile(Format, []);
        try
        {
            var read = JsonSerializer.Deserialize<CutsceneFile>(File.ReadAllText(file), Json);
            if (read is null) throw new JsonException("it is empty");
            if (read.Format > Format) throw new InvalidOperationException($"{file} is from a newer Forge (format {read.Format}).");
            if (read.Scenes is null || read.Scenes.Any(scene => scene?.Name is null || scene.Map is null || scene.Shots is null || scene.Shots.Any(shot => shot is null)))
                throw new JsonException("a cutscene has no name, map or shots");
            if (read.Scenes.Any(scene => scene.Timeline is { } line && (line.Scene is null || line.Camera is null || line.Lines is null || line.Cues is null || line.Performers is null
                || line.Camera.Any(key => key?.View?.At is null || key.View.Look is null))))
                throw new JsonException("a cutscene's timeline is not complete");
            return read;
        }
        catch (JsonException ex)
        {
            throw new InvalidOperationException($"{file} could not be read: {ex.Message}");
        }
    }

    /// <summary>The moments of a cutscene, or of all when none is named, each with when it is, for a list to pick from. Never throws.</summary>
    public static List<(string Name, string Note)> Moments(string projectDir, string cutscene)
    {
        try
        {
            return [.. Read(projectDir).Scenes.Where(scene => cutscene.Trim().Length == 0 || Same(scene.Name, cutscene))
                .SelectMany(scene => (scene.Timeline?.Cues ?? []).Where(cue => cue.Kind == "moment")
                    .Select(cue => (cue.Name, $"{scene.Name.Trim()}, at {cue.Time.ToString("0.0#", CultureInfo.InvariantCulture)} s")))
                .DistinctBy(item => item.Name)];
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException) { return []; }
    }

    /// <summary>The names of the project's cutscenes, each with what it is, for a list to pick from. Never throws.</summary>
    public static List<(string Name, string Note)> Names(string projectDir)
    {
        try
        {
            return [.. Read(projectDir).Scenes.Select(scene => (scene.Name.Trim(),
                $"{scene.Seconds.ToString("0.#", CultureInfo.InvariantCulture)} s{(scene.Map.Length > 0 ? " · " + scene.Map : "")}"))];
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException) { return []; }
    }

    /// <summary>
    /// Keeps the cutscenes and writes their scripts. Scripts changed by hand are not overwritten. Answers what was done, in words,
    /// and whether the scripts were written.
    /// </summary>
    public static (bool Written, string Message) Save(string projectDir, IReadOnlyList<Cutscene> scenes)
    {
        var previous = Read(projectDir);
        string script = ScriptPath(projectDir, Generated), player = ScriptPath(projectDir, GeneratedPlayer), code = Compile(scenes, projectDir);
        string? changed = Blocks.ChangedByHand(script, Marker, previous.Written) ? Generated
            : Blocks.ChangedByHand(player, PlayerMarker, previous.WrittenPlayer) ? GeneratedPlayer : null;
        string message;
        if (changed is null)
        {
            Directory.CreateDirectory(ModScripts.Path(projectDir));
            Put(player, Player);
            Put(script, code);
            ModScripts.AddImported(projectDir, Generated);
            message = $"Saved. The code is {ModScripts.Folder}/{Generated}.";
        }
        else
            message = $"{ModScripts.Folder}/{changed} was changed by hand, so it was not overwritten and the game does not have these changes. "
                + $"Delete it to have Forge write it again.";
        string file = Path(projectDir);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(file)!);
        Put(file, JsonSerializer.Serialize(new CutsceneFile(Format, [.. scenes], changed is null ? Blocks.Hash(code) : previous.Written,
            changed is null ? Blocks.Hash(Player) : previous.WrittenPlayer), Json));
        return (changed is null, message);
    }

    /// <summary>The export's line for the cutscenes that are not complete, which the mod does not have.</summary>
    public static void ExportWarnings(string projectDir, ICollection<string> warnings)
    {
        CutsceneFile file;
        try { file = Read(projectDir); }
        catch (InvalidOperationException ex) { warnings.Add("Cutscenes: " + ex.Message); return; }
        var left = file.Scenes.Where(scene => ProblemsOf(scene, file.Scenes).Count > 0).Select(scene => $"\"{scene.Name.Trim()}\"").ToList();
        if (left.Count > 0) warnings.Add($"Cutscenes: not complete, so left out: {string.Join(", ", left)}. The Cutscenes tab says what each needs.");
    }

    static void Put(string file, string text)
    {
        if (File.Exists(file) && File.ReadAllText(file) == text) return;
        RunJournal.Writing(file);
        File.WriteAllText(file, text);
    }

    /// <summary>
    /// Writes the scripts when a block plays a cutscene and there are none, since a script that is not there stops the whole
    /// mod, or when another version of Forge wrote them. True when they were written.
    /// </summary>
    public static bool Refresh(string projectDir, bool needed = false)
    {
        string script = ScriptPath(projectDir, Generated), player = ScriptPath(projectDir, GeneratedPlayer);
        bool there = File.Exists(script) && File.Exists(player);
        if (!there && !needed) return false;
        var kept = Read(projectDir);
        if (there && File.ReadAllText(script) == Compile(kept.Scenes, projectDir) && File.ReadAllText(player) == Player) return false;
        return Save(projectDir, kept.Scenes).Written;
    }
}
