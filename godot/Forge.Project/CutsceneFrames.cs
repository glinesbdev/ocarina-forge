using System.Text;

namespace OcarinaForge.Project;

/// <summary>What a live node of a cutscene goes with or looks at.</summary>
/// <param name="Who">A performer, who is where the game has them then; empty for a node of the scene.</param>
/// <param name="Bone">The performer's bone, empty for where they stand.</param>
/// <param name="Height">How high above the feet that bone is when the game does not say.</param>
/// <param name="In">For a node of the scene: the <see cref="CutFrame"/> it is under, empty for the map.</param>
/// <param name="Keys">For a node of the scene: time, x, y, z and the way it faces in degrees, in that frame.</param>
public sealed record CutTarget(string Who = "", string Bone = "", double Height = 0, string In = "", List<double[]>? Keys = null);

/// <summary>
/// A node of a cutscene's scene whose place is only known in the game, for what is under it goes by it: a CutsceneLive node,
/// or a performer that something was put under. The camera's keys under one are in its space.
/// </summary>
/// <param name="Keys">Time, then where it is and how it is turned (a quaternion) without its targets, and the weights of following, turning and looking.</param>
public sealed record CutFrame(string Id, string In, List<double[]> Keys, CutTarget? Follow = null, CutTarget? Look = null, double Steady = 0)
{
    static readonly double[] Tolerance = [0, 0.003, 0.003, 0.003, 0.0008, 0.0008, 0.0008, 0.0008, 0.004, 0.004, 0.004];

    /// <summary>The samples that are needed: one on the way from the one before to the one after is not. A jump is two of one time.</summary>
    public static List<double[]> Fewer(List<double[]> samples)
    {
        var rows = new List<double[]>();
        foreach (var row in samples)
        {
            if (rows.Count > 0 && row[0] - rows[^1][0] <= 0.005 && row.Skip(1).Zip(rows[^1].Skip(1), (a, b) => Math.Abs(a - b)).Max() > 0.05)
                rows.Add([row[0], .. rows[^1].Skip(1)]);
            rows.Add(row);
        }
        var kept = new List<double[]>();
        for (int at = 0; at < rows.Count;)
        {
            kept.Add(rows[at]);
            if (at == rows.Count - 1) break;
            int next = at + 1;
            while (next + 1 < rows.Count && next - at < 90 && rows[next + 1][0] > rows[next][0] && rows[next][0] > rows[at][0] && Fits(at, next + 1)) next++;
            at = next;
        }
        if (kept.Count > 1 && kept.All(row => Near(row, kept[0]))) kept.RemoveRange(1, kept.Count - 1);
        return [.. kept.Select(row => row.Select((value, i) => Math.Round(value, i is >= 4 and <= 7 && row.Length > 8 ? 5 : 3) + 0.0).ToArray())];

        bool Near(double[] a, double[] b) => a.Select((value, i) => i == 0 || Math.Abs(value - b[i]) <= Allowed(i, a.Length)).All(ok => ok);
        bool Fits(int from, int to)
        {
            for (int i = from + 1; i < to; i++)
            {
                double share = (rows[i][0] - rows[from][0]) / (rows[to][0] - rows[from][0]);
                if (!Near(rows[i], [.. rows[from].Select((value, k) => value + (rows[to][k] - value) * share)])) return false;
            }
            return true;
        }
        // (a target's rows have degrees where a frame's have a quaternion)
        static double Allowed(int i, int length) => length > 8 ? Tolerance[i] : i == 4 ? 0.2 : 0.003;
    }

    /// <summary>The first time from one on at which something keyed starts to change, or null.</summary>
    public static double? Changes(List<double[]> keys, double from)
    {
        for (int i = Math.Max(0, keys.FindLastIndex(key => key[0] <= from)); i + 1 < keys.Count; i++)
            if (keys[i].Skip(1).Zip(keys[i + 1].Skip(1), (a, b) => Math.Abs(a - b)).Max() > 0.002) return Math.Max(from, keys[i][0]);
        return null;
    }

    /// <summary>
    /// What is seen another way the next time a cutscene plays: a shot that turns with someone before the cutscene itself turns
    /// them. The game leaves them turned, so the next play begins with the camera swung round to that side.
    /// </summary>
    public static IEnumerable<string> Swung(CutTimeline timeline)
    {
        if (timeline.Frames is not { } frames) yield break;
        var first = new Dictionary<string, (double Time, string Frame)>(StringComparer.Ordinal);
        foreach (var key in timeline.Camera)
            foreach (var (who, frame) in Turning(key.In, key.Time, 0))
                if (!first.TryGetValue(who, out var known) || key.Time < known.Time) first[who] = (key.Time, frame);
        foreach (var (who, (from, frame)) in first)
        {
            // (Link faces another way each time anyhow, and one who is made or placed as it starts stands alike each time)
            if (timeline.Performers.FirstOrDefault(item => item.Id == who) is not { Made: false } performer || performer.Actor == CutsceneCues.Link) continue;
            var turns = timeline.Cues.Where(cue => cue.Actor == who && cue.Kind is "turn" or "walk" or "place" or "put").OrderBy(cue => cue.Time).ToList();
            if (turns.Count == 0 || turns[0].Time <= from + 0.001 || turns[0] is { Kind: "place" or "put", Time: 0 }) continue;
            yield return FormattableString.Invariant($"The shot at {Math.Round(from, 2)} s turns with {who}, and the cutscene turns them at {turns[0].Time} s. They still stand that way the next time it plays, so that shot is then swung round. ")
                + $"To have it from the same side each time, put its camera under a live node of its own that follows {who} with a Turn Weight of 0 (it is under {frame} now).";
        }

        IEnumerable<(string Who, string Frame)> Turning(string id, double time, int deep)
        {
            if (deep > 16 || frames.Find(item => item.Id == id) is not { } frame) yield break;
            if (frame.Follow is { } follow && (frame.Keys.FindLast(row => row[0] <= time + 1e-6) ?? frame.Keys[0])[9] > 0)
            {
                if (follow.Who.Length > 0) yield return (follow.Who, frame.Id);
                foreach (var one in Turning(follow.In, time, deep + 1)) yield return one;
            }
            foreach (var one in Turning(frame.In, time, deep + 1)) yield return one;
        }
    }

    /// <summary>The frames as the player has them: one it is in, or looks at something in, by its number from 1.</summary>
    internal static void Code(StringBuilder code, CutTimeline timeline, Func<double, string> number, Func<string, string> quote)
    {
        if (timeline.Frames is not { Count: > 0 } frames) return;
        string In(string id) => id.Length > 0 && Number(frames, id) is > 0 and var n ? $", in: {n}" : "";
        string Rows(List<double[]> rows) => "[" + string.Join(", ", rows.Select(row => "[" + string.Join(", ", row.Select(number)) + "]")) + "]";
        string Target(CutTarget to) => to.Who.Length > 0
            ? $"{{ who: {quote(to.Who)}{(to.Bone.Length > 0 ? $", bone: {quote(to.Bone)}, height: {number(Math.Round(to.Height, 3))}" : "")} }}" : $"{{ keys: {Rows(to.Keys ?? [])}{In(to.In)} }}";
        code.Append("    // nodes that go by where someone is in the game then: when, x, y, z, rotation, and how far it follows, turns and looks\n    frames: [\n");
        foreach (var frame in frames)
        {
            code.Append("      { steady: ").Append(number(frame.Steady)).Append(In(frame.In));
            if (frame.Follow is { } follow) code.Append(", follow: ").Append(Target(follow));
            if (frame.Look is { } look) code.Append(", look: ").Append(Target(look));
            code.Append(", keys: ").Append(Rows(frame.Keys)).Append(" }, // ").Append(frame.Id.Replace('\n', ' ')).Append('\n');
        }
        code.Append("    ],\n");
        var named = frames.SelectMany(frame => new[] { frame.Follow, frame.Look }).OfType<CutTarget>().Select(to => to.Who).Where(who => who.Length > 0).Distinct();
        code.Append("    // who they are, and where the scene has them, for when the game does not say\n    people: {\n");
        foreach (string id in named)
        {
            var who = timeline.Performers.First(item => item.Id == id);
            var stands = timeline.People?.FirstOrDefault(item => item.Id == id) ?? new CutPerson(id, new(0, 0, 0), 0);
            var near = stands.Placed ?? stands.At;
            code.Append("      ").Append(quote(id)).Append(": { file: ").Append(quote(who.Actor == CutsceneCues.Link ? "" : who.Actor)).Append(who.Made ? ", made: true" : "")
                .Append($", at: {{ x: {number(stands.At.X)}, y: {number(stands.At.Y)}, z: {number(stands.At.Z)}, yaw: {number(stands.Turn)} }}")
                .Append($", near: {{ x: {number(near.X)}, y: {number(near.Y)}, z: {number(near.Z)} }} }},\n");
        }
        code.Append("    },\n");
    }

    public static int Number(List<CutFrame>? frames, string id) => frames is null ? 0 : frames.FindIndex(frame => frame.Id == id) + 1;
}

/// <summary>Where the scene has a performer as the cutscene begins, and where the map has them (null when it does not).</summary>
public sealed record CutPerson(string Id, CutPoint At, double Turn, CutPoint? Placed = null);
