using System.Collections;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>One of the game's cutscenes in the list of them.</summary>
/// <param name="Map">The game's name of the map it plays in, such as <c>KokiriForest_Child</c>, or empty.</param>
/// <param name="Cast">The game's names of the actors its timeline has.</param>
public sealed record GameCutsceneInfo(string Name, string Map, double Seconds, int Shots, IReadOnlyList<string> Cast);

/// <summary>A cut to a shot of the camera file, in the game's frames (<see cref="GameCutscenes.Fps"/>).</summary>
public sealed record GameCut(double Start, double Duration, string Shot);

/// <summary>A performer plays a clip of its event animation file.</summary>
public sealed record GamePlay(double Start, double Duration, string Clip);

/// <summary>Someone or something the cutscene has.</summary>
/// <param name="Node">A name of its own among the performers.</param>
/// <param name="Actor">The actor whose model it has. Link's is his model's of the map's age.</param>
/// <param name="ClipSet">The animation file its clips are in, <c>Model/&lt;set&gt;.anim.bfres.zs</c>, or empty for what only stands there.</param>
/// <param name="At">Where it stands, from the cutscene's place. Its clips move it from there.</param>
/// <param name="Turned">Its turn in degrees.</param>
/// <param name="Away">When it leaves the stage.</param>
public sealed record GamePerformer(string Node, string Actor, string ClipSet, double[] At, double[] Turned, IReadOnlyList<GamePlay> Plays, IReadOnlyList<double> Away)
{
    /// <summary>Its place and turn by the game's order of the angles, which is its maps' and not Godot's.</summary>
    public double[] Matrix() => BindPose.Matrix(At[0], At[1], At[2], Turned[0] * Math.PI / 180, Turned[1] * Math.PI / 180, Turned[2] * Math.PI / 180, 1, 1, 1);
}

/// <param name="Message">The game's name of the text, <c>file:label</c>.</param>
public sealed record GameLine(double Start, double Duration, string Speaker, string Message);

public sealed record GameFade(double Start, double Duration, bool In, bool White);

/// <summary>What one of the game's cutscenes is made of, as its files have it.</summary>
/// <param name="Place">Where in the map its own zero is.</param>
/// <param name="Notes">What of it cannot be shown.</param>
public sealed record GameCutscene(string Name, string Map, double[] Place, double Frames, IReadOnlyList<GameCut> Cuts, IReadOnlyList<GamePerformer> Cast,
    IReadOnlyList<GameLine> Lines, IReadOnlyList<GameFade> Fades, IReadOnlyList<CameraShot> Shots, IReadOnlyList<string> Notes);

/// <summary>A key as an editor has it: one place in time, with the slope the curve comes in by and the one it leaves by.</summary>
/// <param name="In">How much the value rises a frame just before it.</param>
/// <param name="Out">How much it rises a frame just after it.</param>
public readonly record struct GameKnot(double Frame, double Value, double In, double Out);

/// <summary>A key of a Bezier curve, as Godot's Animation panel has it. Its handles are from the key, in frames and in the value.</summary>
public readonly record struct GameBezier(double Frame, double Value, double InFrame, double InValue, double OutFrame, double OutValue);

/// <summary>What the author changed in one channel of a shot: the keys that are new or other than the game's, and the frames of the game's keys that are gone.</summary>
public sealed record GameChannelChange(IReadOnlyList<GameKnot> Set, IReadOnlyList<double> Gone);

/// <summary>
/// The game's own cutscenes: which there are, what each is made of, and the author's changes to their cameras, which are
/// kept in <c>mod/.game-cutscenes/&lt;name&gt;.json</c> without the game's keys and go in the mod as a patch of the game's
/// camera file. The formats are in <c>docs/formats/cutscenes.md</c>.
/// </summary>
public static class GameCutscenes
{
    public const string Folder = ".game-cutscenes";
    public const double Fps = 60;
    public const int Format = 1;
    const string CameraStep = "EventMoveCameraAnimationInstructions", ClipStep = "EventPlayASForTimeline";

    static string Flow(string name) => $"Event/EventFlow/{name}.bfevfl.zs";
    static string Settings(string name) => $"Event/EventSetting/EventSettingComponent/GameEventBaseSetting/{name}.game__event__GameEventBaseSetting.bgyml";
    public static string CameraPath(string name) => $"CameraAnimation/{name}.camera.bfres.zs";
    public static string PatchPath(string name) => $"romfs/{CameraPath(name)}.lspatch";

    // ---- which there are ----

    /// <summary>The cutscenes whose camera is in a file of its own, by name, which begins with the place. The dump's 236 camera files take a fifth of a second.</summary>
    public static List<GameCutsceneInfo> List(DumpFolder dump)
    {
        var found = new List<GameCutsceneInfo>();
        foreach (string file in dump.Files("CameraAnimation", "*.camera.bfres.zs"))
        {
            string name = Path.GetFileName(file).Split('.')[0];
            try
            {
                if (!ValidName(name) || TimelineOf(dump, name) is not { } line) continue;
                int shots = line.Clips.Count(clip => clip.Action == CameraStep);
                if (shots == 0) continue;
                found.Add(new GameCutsceneInfo(name, Setting(dump, name).Map, line.Duration / Fps, shots, [.. line.Actors.Select(actor => actor.Name).Distinct()]));
            }
            catch (ImportException) { } // (one that cannot be read cannot be opened)
        }
        return [.. found.OrderBy(item => item.Name, StringComparer.Ordinal)];
    }

    public static bool ValidName(string name) => Regex.IsMatch(name, @"\A[A-Za-z0-9_\-]{1,120}\z");

    static Timeline? TimelineOf(DumpFolder dump, string name) => dump.Exists(Flow(name)) ? EventFlowReader.Read(dump.Read(Flow(name))).Timelines.FirstOrDefault() : null;

    /// <summary>Where its zero is, and the map it is in.</summary>
    static (double[]? Place, string Map) Setting(DumpFolder dump, string name)
    {
        if (!dump.Exists(Settings(name)) || dump.ReadByml(Settings(name)) is not IDictionary settings) return (null, "");
        double[]? place = settings["EventBaseWorldPos"] is IDictionary at ? [Number(at["X"]), Number(at["Y"]), Number(at["Z"])] : null;
        string map = (settings["MayaLocationParam"] as IDictionary)?["BancParamName"] as string ?? "";
        return (place, map.Split('/')[^1].Split('.')[0]);
    }

    static double Number(object? value) => value is IConvertible number and not string ? number.ToDouble(CultureInfo.InvariantCulture) : 0;

    // ---- what one is made of ----

    static object? Value(IReadOnlyList<FlowParameter> of, string name) => of.FirstOrDefault(item => item.Name == name)?.Value;
    static string Text(IReadOnlyList<FlowParameter> of, string name) => Value(of, name) as string ?? "";
    static double[] Three(IReadOnlyList<FlowParameter> of, string name) => Value(of, name) is IEnumerable list and not string
        && list.Cast<object>().Select(Number).ToArray() is { Length: 3 } three ? three : [0, 0, 0];

    public static GameCutscene Read(DumpFolder dump, string name)
    {
        if (!ValidName(name) || !dump.Exists(CameraPath(name)) || TimelineOf(dump, name) is not { } line) throw new ImportException($"the game has no cutscene {name} with a camera");
        var notes = new List<string>();
        var (place, map) = Setting(dump, name);
        if (place is null) notes.Add("The game's files do not say where in a map it plays, so nothing is around it.");
        var shots = CameraFile.Read(dump.Read(CameraPath(name)));
        var cuts = new List<GameCut>();
        foreach (var clip in line.Clips.Where(clip => clip.Action == CameraStep).OrderBy(clip => clip.Start))
        {
            string shot = Text(clip.Parameters, "SceneName");
            // (some events have the name as the file does)
            if (shot.EndsWith(".camera", StringComparison.Ordinal)) shot = shot[..^".camera".Length];
            if (shots.Any(item => item.Name == shot)) cuts.Add(new GameCut(clip.Start, clip.Duration, shot));
            else notes.Add($"Its camera file has no shot {shot}, which it cuts to at {clip.Start / Fps:0.0} s.");
        }
        var cast = new List<GamePerformer>();
        var lost = new SortedSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < line.Actors.Count; i++)
        {
            var who = line.Actors[i];
            string set = Text(who.Parameters, "UseEventModelAnime");
            set = set.StartsWith("Work/", StringComparison.Ordinal) && set.Split('/') is { Length: > 2 } parts ? parts[^2] : "";
            bool stands = Value(who.Parameters, "Position") is not null;
            var plays = line.Clips.Where(clip => clip.Actor == i && clip.Action == ClipStep).OrderBy(clip => clip.Start)
                .Select(clip => new GamePlay(clip.Start, clip.Duration, Text(clip.Parameters, "ASName") is var clipName && clipName.StartsWith("AS-", StringComparison.Ordinal) ? clipName[3..] : clipName)).ToList();
            if (set.Length == 0 || plays.Count == 0) { (set, plays) = ("", []); if (!stands) continue; }
            else if (!dump.Exists(ClipFile(set)))
            {
                lost.Add(who.Name);
                if (!stands) continue;
                (set, plays) = ("", []);
            }
            // Link is the child or the adult by the map: his part in a cutscene has no model of its own.
            string actor = who.Name is "Player_Event" or "Dm_Player_Child_Op" ? map.EndsWith("Adult", StringComparison.Ordinal) ? "Player_Adult" : "Player_Child" : who.Name;
            string stem = ProjectPaths.Safe(who.SubName.Length > 0 ? $"{who.Name}_{who.SubName}" : who.Name), node = stem;
            for (int n = 2; cast.Any(item => item.Node == node); n++) node = $"{stem}_{n}";
            double[] at = Three(who.Parameters, "Position");
            if (stands && Value(who.Parameters, "IsWorld") is true && place is not null) at = [at[0] - place[0], at[1] - place[1], at[2] - place[2]];
            cast.Add(new GamePerformer(node, actor, set, stands ? at : [0, 0, 0], stands ? Three(who.Parameters, "Rotation") : [0, 0, 0], plays,
                [.. line.Clips.Where(clip => clip.Actor == i && clip.Action == "EventGoOffstageForUser").Select(clip => (double)clip.Start).Order()]));
        }
        if (lost.Count > 0) notes.Add($"Not shown, for their animations are not in a file of their own: {string.Join(", ", lost)}.");
        var lines = line.Clips.Where(clip => clip.Action == "EventStartVoice").OrderBy(clip => clip.Start)
            .Select(clip => new GameLine(clip.Start, clip.Duration, Text(clip.Parameters, "Speaker"), Text(clip.Parameters, "MessageId"))).ToList();
        var fades = line.Clips.Where(clip => clip.Action is "EventEventFadeInForTimeline" or "EventEventFadeOutForTimeline" or "EventTriggerStartFadeIn" or "EventTriggerStartFadeOut")
            .OrderBy(clip => clip.Start).Select(clip => new GameFade(clip.Start, clip.Duration, clip.Action.Contains("FadeIn", StringComparison.Ordinal), Number(Value(clip.Parameters, "Color")) == 1)).ToList();
        return new GameCutscene(name, map, place ?? [0, 0, 0], line.Duration, cuts, cast, lines, fades, shots, notes);
    }

    public static string ClipFile(string set) => $"Model/{set}.anim.bfres.zs";

    // ---- the keys of a channel, as the game has them and as an editor has them ----

    /// <summary>The channels of a shot that an editor shows and that can be changed.</summary>
    public static IReadOnlyList<CameraChannel> Shown(bool aims) => aims
        ? [CameraChannel.X, CameraChannel.Y, CameraChannel.Z, CameraChannel.LookX, CameraChannel.LookY, CameraChannel.LookZ, CameraChannel.Angle, CameraChannel.Lean]
        : [CameraChannel.X, CameraChannel.Y, CameraChannel.Z, CameraChannel.LookX, CameraChannel.LookY, CameraChannel.LookZ, CameraChannel.Angle];

    /// <summary>The game writes a corner as two keys on one frame: that is one knot, with two slopes.</summary>
    public static List<GameKnot> Knots(IReadOnlyList<CurveKey> keys)
    {
        var knots = new List<GameKnot>(keys.Count);
        foreach (var key in keys)
        {
            if (knots.Count > 0 && knots[^1].Frame == key.Frame) knots[^1] = knots[^1] with { Out = key.Slope };
            else knots.Add(new GameKnot(key.Frame, key.Value, key.Slope, key.Slope));
        }
        return Ended(knots);
    }

    public static List<CurveKey> Keys(IReadOnlyList<GameKnot> knots)
    {
        var keys = new List<CurveKey>(knots.Count);
        foreach (var knot in knots)
        {
            keys.Add(new CurveKey((float)knot.Frame, (float)knot.Value, (float)knot.In));
            if ((float)knot.In != (float)knot.Out) keys.Add(new CurveKey((float)knot.Frame, (float)knot.Value, (float)knot.Out));
        }
        return keys;
    }

    /// <summary>Nothing comes before the first knot or after the last, so those slopes are the ones of their other side.</summary>
    static List<GameKnot> Ended(List<GameKnot> knots)
    {
        if (knots.Count == 1) knots[0] = knots[0] with { In = 0, Out = 0 };
        else if (knots.Count > 1)
        {
            knots[0] = knots[0] with { In = knots[0].Out };
            knots[^1] = knots[^1] with { Out = knots[^1].In };
        }
        return knots;
    }

    /// <summary>
    /// The keys with one more, or another value for the one at that frame. The curve goes smoothly through it, and does not
    /// swing past it where it turns around.
    /// </summary>
    public static List<GameKnot> With(IReadOnlyList<GameKnot> knots, double frame, double value)
    {
        var made = knots.Where(knot => Math.Abs(knot.Frame - frame) >= SameFrame).ToList();
        int at = made.FindIndex(knot => knot.Frame > frame);
        if (at < 0) at = made.Count;
        double slope = 0;
        if (at > 0 && at < made.Count)
        {
            var (before, after) = (made[at - 1], made[at]);
            if ((value - before.Value) * (after.Value - value) > 0) slope = (after.Value - before.Value) / (after.Frame - before.Frame);
        }
        made.Insert(at, new GameKnot(frame, value, slope, slope));
        return Ended(made);
    }

    /// <summary>The same curve as Bezier keys: a cubic with a slope at each end is one whose handles reach a third of the way.</summary>
    public static List<GameBezier> Beziers(IReadOnlyList<GameKnot> knots)
    {
        var made = new List<GameBezier>(knots.Count);
        for (int i = 0; i < knots.Count; i++)
        {
            var knot = knots[i];
            double before = i > 0 ? (knot.Frame - knots[i - 1].Frame) / 3 : 0, after = i + 1 < knots.Count ? (knots[i + 1].Frame - knot.Frame) / 3 : 0;
            made.Add(new GameBezier(knot.Frame, knot.Value, -before, -before * knot.In, after, after * knot.Out));
        }
        return made;
    }

    /// <summary>The curve of Bezier keys as the game can have it, from the shot's first frame to its last.</summary>
    /// <param name="least">What is too small a difference to see: where the handles do not reach a third of the way, the curve gets keys between until it is no more off than this.</param>
    public static List<GameKnot> Knots(IReadOnlyList<GameBezier> keys, double frames, double least)
    {
        if (keys.Count == 0) return [];
        // (Godot keeps seconds, which come back as frames a hair off)
        keys = [.. keys.Select(key => Math.Abs(key.Frame) < SameFrame ? key with { Frame = 0 } : Math.Abs(key.Frame - frames) < SameFrame ? key with { Frame = frames } : key)];
        double At(double frame) => ValueAt(keys, frame);
        var knots = new List<GameKnot>();
        if (keys[0].Frame > frames) return [new GameKnot(0, keys[0].Value, 0, 0)];
        if (keys[^1].Frame < 0) return [new GameKnot(0, keys[^1].Value, 0, 0)];
        for (int i = 0; i < keys.Count; i++)
        {
            var key = keys[i];
            if (i == 0 && key.Frame >= 0) knots.Add(new GameKnot(key.Frame, key.Value, 0, 0));
            if (i + 1 == keys.Count) break;
            var next = keys[i + 1];
            double span = next.Frame - key.Frame, from = Math.Max(0, key.Frame), to = Math.Min(frames, next.Frame);
            if (next.Frame <= 0 && i + 2 < keys.Count) continue;
            if (key.Frame >= frames) break;
            if (span < 1e-4) { knots[^1] = knots[^1] with { Value = next.Value }; continue; }
            double near = 0.01 + span * 1e-3;
            bool thirds = Math.Abs(key.OutFrame - span / 3) < near && Math.Abs(next.InFrame + span / 3) < near;
            double leaves = Leaves(key, next), comes = Comes(key, next);
            if (thirds && from == key.Frame && to == next.Frame)
            {
                knots[^1] = knots[^1] with { Out = leaves };
                knots.Add(new GameKnot(next.Frame, next.Value, comes, comes));
                continue;
            }
            if (from > key.Frame) { knots.Add(new GameKnot(from, At(from), 0, 0)); leaves = double.NaN; }
            Fit(At, from, to, leaves, to < next.Frame ? double.NaN : comes, least, Near, knots);
        }
        return Ended(knots);
    }

    /// <summary>Any curve as the game can have it: keys until it is no more off than <paramref name="least"/>.</summary>
    /// <param name="step">How far apart in frames two of its values have to be for the difference to be its slope.</param>
    public static List<GameKnot> Fitted(Func<double, double> value, double frames, double least, double step = Near)
    {
        var knots = new List<GameKnot> { new(0, value(0), 0, 0) };
        if (frames >= 1) Fit(value, 0, frames, double.NaN, double.NaN, least, step, knots);
        // (what holds still is one key)
        return knots.All(knot => Math.Abs(knot.Value - knots[0].Value) < least / 4 && Math.Abs(knot.In) + Math.Abs(knot.Out) < least / 20) ? [knots[0] with { In = 0, Out = 0 }] : Ended(knots);
    }

    const double Near = 0.05;

    /// <param name="leaves">The slope at the start, or what is no number for the curve's own.</param>
    static void Fit(Func<double, double> value, double from, double to, double leaves, double comes, double least, double step, List<GameKnot> into)
    {
        double span = to - from, a = value(from), b = value(to);
        double middle = Math.Round((from + to) / 2);
        bool parts = middle - from >= 0.5 && to - middle >= 0.5;
        double small = Math.Min(step, span / 2);
        if (!double.IsFinite(leaves)) leaves = (value(from + small) - a) / small;
        if (!double.IsFinite(comes)) comes = (b - value(to - small)) / small;
        int samples = Math.Clamp((int)(span * 2), 4, 256);
        bool fits = true;
        for (int i = 1; i < samples && fits; i++)
        {
            double t = (double)i / samples, t2 = t * t, t3 = t2 * t;
            fits = Math.Abs((2 * t3 - 3 * t2 + 1) * a + (t3 - 2 * t2 + t) * leaves * span + (3 * t2 - 2 * t3) * b + (t3 - t2) * comes * span - value(from + t * span)) <= least;
        }
        if (fits || !parts)
        {
            into[^1] = into[^1] with { Out = leaves };
            into.Add(new GameKnot(to, b, comes, comes));
            return;
        }
        // One slope for both sides, or two where it has a corner.
        double middles = value(middle), before = (middles - value(middle - step)) / step, after = (value(middle + step) - middles) / step;
        if (Math.Abs(after - before) < Math.Max(least, step * Math.Abs(after + before))) before = after = (before + after) / 2;
        Fit(value, from, middle, leaves, before, least, step, into);
        Fit(value, middle, to, after, comes, least, step, into);
    }

    /// <summary>The slope a Bezier curve leaves a key by: toward the first of its points that is not the key itself.</summary>
    static double Leaves(GameBezier key, GameBezier next)
    {
        double span = next.Frame - key.Frame, rise = next.Value - key.Value;
        if (key.OutFrame > 1e-6) return key.OutValue / key.OutFrame;
        if (Math.Abs(key.OutValue) > 1e-9) return double.PositiveInfinity;
        return span + next.InFrame > 1e-6 ? (rise + next.InValue) / (span + next.InFrame) : rise / span;
    }

    static double Comes(GameBezier key, GameBezier next)
    {
        double span = next.Frame - key.Frame, rise = next.Value - key.Value;
        if (next.InFrame < -1e-6) return next.InValue / next.InFrame;
        if (Math.Abs(next.InValue) > 1e-9) return double.PositiveInfinity;
        return span - key.OutFrame > 1e-6 ? (rise - key.OutValue) / (span - key.OutFrame) : rise / span;
    }

    /// <summary>The value of a curve of Bezier keys at a frame, as Godot reads it.</summary>
    public static double ValueAt(IReadOnlyList<GameBezier> keys, double frame)
    {
        if (frame <= keys[0].Frame) return keys[0].Value;
        int next = 1;
        while (next < keys.Count && keys[next].Frame <= frame) next++;
        if (next == keys.Count) return keys[^1].Value;
        var (a, b) = (keys[next - 1], keys[next]);
        double x1 = a.Frame + a.OutFrame, x2 = b.Frame + b.InFrame, y1 = a.Value + a.OutValue, y2 = b.Value + b.InValue, low = 0, high = 1;
        for (int i = 0; i < 40; i++)
        {
            double middle = (low + high) / 2;
            if (Point(a.Frame, x1, x2, b.Frame, middle) < frame) low = middle; else high = middle;
        }
        return Point(a.Value, y1, y2, b.Value, (low + high) / 2);

        static double Point(double a, double b, double c, double d, double t) => (1 - t) * (1 - t) * (1 - t) * a + 3 * (1 - t) * (1 - t) * t * b + 3 * (1 - t) * t * t * c + t * t * t * d;
    }

    // ---- what is changed ----

    /// <summary>A key this near to one of the game's in time is at its frame: a frame has 32 parts in most of the game's files.</summary>
    const double SameFrame = 0.02;

    /// <summary>What of a channel is other than the game's, or null when nothing is.</summary>
    public static GameChannelChange? Diff(IReadOnlyList<GameKnot> game, IReadOnlyList<GameKnot> now, double least)
    {
        var set = new List<GameKnot>();
        var gone = new List<double>();
        int at = 0;
        for (int i = 0; i < now.Count; i++)
        {
            var knot = now[i];
            while (at < game.Count && game[at].Frame < knot.Frame - SameFrame) gone.Add(game[at++].Frame);
            if (at == game.Count || game[at].Frame > knot.Frame + SameFrame) { set.Add(knot with { Frame = Math.Round(knot.Frame, 3) }); continue; }
            var was = game[at++];
            double before = i > 0 ? knot.Frame - now[i - 1].Frame : 1, after = i + 1 < now.Count ? now[i + 1].Frame - knot.Frame : 1;
            if (Math.Abs(knot.Value - was.Value) > least / 20 + Math.Abs(was.Value) * 1e-6 || Math.Abs(knot.In - was.In) * before > least / 4 + Math.Abs(was.In) * before * 1e-4
                || Math.Abs(knot.Out - was.Out) * after > least / 4 + Math.Abs(was.Out) * after * 1e-4) set.Add(knot with { Frame = was.Frame });
        }
        while (at < game.Count) gone.Add(game[at++].Frame);
        return set.Count + gone.Count > 0 ? new GameChannelChange(set, gone) : null;
    }

    /// <summary>The game's keys with the author's changes.</summary>
    public static List<GameKnot> Apply(IReadOnlyList<GameKnot> game, GameChannelChange? change)
    {
        if (change is null) return [.. game];
        bool Near(double one, double other) => Math.Abs(one - other) < SameFrame;
        var knots = game.Where(knot => !change.Gone.Any(frame => Near(frame, knot.Frame)) && !change.Set.Any(set => Near(set.Frame, knot.Frame))).Concat(change.Set)
            .OrderBy(knot => knot.Frame).ToList();
        // (a shot whose every key is gone cannot be: the change was of another version of the game's file)
        return knots.Count > 0 ? Ended(knots) : [.. game];
    }

    public static string File(string projectDir, string name) => Path.Combine(ModOverlay.Path(projectDir), Folder, name + ".json");

    /// <summary>The cutscenes the author changed.</summary>
    public static List<string> Changed(string projectDir)
    {
        string folder = Path.Combine(ModOverlay.Path(projectDir), Folder);
        return !Directory.Exists(folder) ? [] : [.. Directory.EnumerateFiles(folder, "*.json").Select(Path.GetFileNameWithoutExtension).OfType<string>().Where(ValidName).Order(StringComparer.Ordinal)];
    }

    public static string Name(CameraChannel channel) => JsonNamingPolicy.CamelCase.ConvertName(channel.ToString());

    static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    /// <summary>What the author changed in a cutscene, by shot and channel: nothing when there is no file. One that cannot be read throws.</summary>
    public static Dictionary<(string Shot, CameraChannel Channel), GameChannelChange> ReadChanges(string projectDir, string name)
    {
        var changes = new Dictionary<(string, CameraChannel), GameChannelChange>();
        string file = File(projectDir, name);
        if (!System.IO.File.Exists(file)) return changes;
        try
        {
            var root = JsonNode.Parse(System.IO.File.ReadAllText(file))!.AsObject();
            if (root["format"]?.GetValue<int>() is not Format) throw new InvalidDataException($"mod/{Folder}/{name}.json was made by another version of Forge.");
            foreach (var (shot, channels) in root["shots"]!.AsObject())
                foreach (var (channel, change) in channels!.AsObject())
                {
                    if (!Enum.TryParse<CameraChannel>(channel, ignoreCase: true, out var known) || !Enum.IsDefined(known)) throw new InvalidDataException($"mod/{Folder}/{name}.json has {channel}, which is nothing of a camera's.");
                    var set = (change!["set"] as JsonObject ?? []).Select(item => item.Value!.AsArray() is var three
                        ? new GameKnot(double.Parse(item.Key, CultureInfo.InvariantCulture), three[0]!.GetValue<double>(), three[1]!.GetValue<double>(), three[2]!.GetValue<double>()) : default);
                    changes[(shot, known)] = new GameChannelChange([.. set.OrderBy(knot => knot.Frame)], [.. (change["gone"] as JsonArray ?? []).Select(frame => frame!.GetValue<double>())]);
                }
            return changes;
        }
        catch (Exception ex) when (ex is JsonException or NullReferenceException or InvalidOperationException or FormatException or ArgumentOutOfRangeException)
        {
            throw new InvalidDataException($"mod/{Folder}/{name}.json could not be read: {ex.Message}");
        }
    }

    /// <summary>Keeps what the author changed. With no change there is no file. True when that is other than what was kept.</summary>
    public static bool WriteChanges(string projectDir, string name, IReadOnlyDictionary<(string Shot, CameraChannel Channel), GameChannelChange> changes)
    {
        string file = File(projectDir, name);
        string? was = System.IO.File.Exists(file) ? System.IO.File.ReadAllText(file) : null;
        if (changes.Count == 0)
        {
            if (was is not null) System.IO.File.Delete(file);
            return was is not null;
        }
        var shots = new JsonObject();
        foreach (var of in changes.GroupBy(change => change.Key.Shot, StringComparer.Ordinal).OrderBy(group => group.Key, StringComparer.Ordinal))
        {
            var channels = new JsonObject();
            foreach (var ((_, channel), change) in of.OrderBy(item => item.Key.Channel))
            {
                var node = new JsonObject();
                if (change.Set.Count > 0)
                    node["set"] = new JsonObject(change.Set.Select(knot => KeyValuePair.Create(knot.Frame.ToString("0.####", CultureInfo.InvariantCulture),
                        (JsonNode?)new JsonArray((float)knot.Value, (float)knot.In, (float)knot.Out))));
                if (change.Gone.Count > 0) node["gone"] = new JsonArray([.. change.Gone.Select(frame => (JsonNode?)Math.Round(frame, 4))]);
                channels[Name(channel)] = node;
            }
            shots[of.Key] = channels;
        }
        string text = new JsonObject { ["format"] = Format, ["shots"] = shots }.ToJsonString(Indented) + "\n";
        if (text == was) return false;
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        System.IO.File.WriteAllText(file, text);
        return true;
    }

    // ---- the mod's files ----

    /// <summary>The game's camera file with the author's changes.</summary>
    public static byte[] Write(byte[] original, IReadOnlyDictionary<(string Shot, CameraChannel Channel), GameChannelChange> changes)
    {
        var shots = CameraFile.Read(original).ToDictionary(shot => shot.Name, StringComparer.Ordinal);
        var made = new Dictionary<(string, CameraChannel), IReadOnlyList<CurveKey>>();
        foreach (var ((name, channel), change) in changes)
        {
            if (!shots.TryGetValue(name, out var shot)) throw new ImportException($"the game's cutscene has no shot {name}");
            made[(name, channel)] = Keys(Apply(Knots(shot.Of(channel)), change));
        }
        return CameraFile.Write(original, made);
    }

    /// <summary>
    /// A patch of the game's camera file for each cutscene the author changed. Longshot makes the whole file of it with the
    /// player's own copy of the game's.
    /// </summary>
    /// <param name="taken">The mod's other files: one of the author's own of the same path is left as it is.</param>
    public static List<(string Path, byte[] Data)> Collect(DumpFolder dump, string projectDir, IEnumerable<string> taken, List<string> warnings)
    {
        var files = new List<(string, byte[])>();
        var own = taken.ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (string name in Changed(projectDir))
        {
            string path = PatchPath(name);
            if (own.Contains(path) || own.Contains(path[..^".lspatch".Length]))
            {
                warnings.Add($"{name}: your mod folder has this cutscene's camera file, so your changes from the Cutscenes tab are not exported.");
                continue;
            }
            try
            {
                if (!dump.Exists(CameraPath(name))) throw new ImportException("the game's files have no such cutscene");
                byte[] original = dump.Read(CameraPath(name)), made = Write(original, ReadChanges(projectDir, name));
                if (!original.AsSpan().SequenceEqual(made)) files.Add((path, LsPatch.Make(original, made)));
            }
            catch (Exception ex) when (ex is ImportException or IOException or InvalidDataException or UnauthorizedAccessException)
            {
                warnings.Add($"{name}: your changes to this cutscene of the game's are left out: {ex.Message}");
            }
        }
        return files;
    }
}
