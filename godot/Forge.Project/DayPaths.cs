using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>A point of a path as Longshot's <c>path()</c> takes it.</summary>
/// <param name="Corner">The path turns here; without it, it goes through in a curve.</param>
/// <param name="Wait">How long the walker stands here, in seconds.</param>
/// <param name="Face">Which way it faces as it stands, in degrees, or null for the way it came.</param>
public sealed record DayPoint(float[] At, bool Corner, float Wait = 0, string Animation = "", float? Face = null);

/// <summary>A rail as a path a day can walk.</summary>
/// <param name="Apart">The most the path lies from the rail as it is drawn, in metres.</param>
/// <param name="Added">How many points were put in to keep its shape.</param>
/// <param name="Refused">Why it cannot be one, or empty.</param>
public sealed record DayPath(IReadOnlyList<DayPoint> Points, double Apart, int Added, string Refused = "");

/// <summary>
/// Makes a path of a rail. <c>path()</c> takes the points alone and bends the way between them by its own rule, so a rail's
/// handles are lost: where that would lead the walker elsewhere, more points of the rail's own curve are put in.
/// </summary>
public static class DayPaths
{
    /// <summary>What <c>path()</c> takes: the most points, and how near two neighbours may lie.</summary>
    public const int MostPoints = 64;
    public const double Nearest = 0.65;

    /// <summary>A walker this near the drawn rail is on it: a character is some 0.4 m wide.</summary>
    const double Close = 0.1;

    /// <summary>From here on the author is told that the path is not the rail.</summary>
    public const double Noticed = 0.5;

    const int Steps = 24;

    /// <param name="Way">Where on the rail: the number of the stretch, and how far along it, from 0 to 1.</param>
    /// <param name="Point">The rail's own point, or null for one put in.</param>
    sealed record Knot(double Way, float[] At, bool Corner, RailPoint? Point);

    public static DayPath Of(IReadOnlyList<RailPoint> rail, bool closed)
    {
        if (rail.Count < (closed ? 3 : 2)) return new([], 0, 0, closed ? "a closed rail needs three points or more" : "a rail needs two points or more");
        int spans = closed ? rail.Count : rail.Count - 1;
        float[] Drawn(double way)
        {
            int span = Math.Min((int)way, spans - 1);
            RailPoint a = rail[span], b = rail[(span + 1) % rail.Count];
            return Bend(a.Position, a.Out ?? a.Position, b.In ?? b.Position, b.Position, way - span);
        }

        var all = rail.Select((point, index) => new Knot(index, point.Position, Turns(point), point)).ToList();
        var knots = new List<Knot>();
        foreach (var knot in all)
        {
            // Two points nearly in one place are one, and the one with a stop is kept.
            if (knots.Count > 0 && Far(knots[^1].At, knot.At) < Nearest)
            {
                bool last = !closed && knot == all[^1];
                if (Stops(knots[^1]) && (Stops(knot) || last) || last && knots.Count == 1)
                    return new([], 0, 0, $"its points {(int)knots[^1].Way + 1} and {(int)knot.Way + 1} lie less than {Nearest} m apart");
                if (!Stops(knot) && !last) continue;
                knots.RemoveAt(knots.Count - 1);
            }
            knots.Add(knot);
        }
        while (closed && knots.Count > 1 && Far(knots[^1].At, knots[0].At) < Nearest)
        {
            if (Stops(knots[^1])) return new([], 0, 0, $"its last and first points lie less than {Nearest} m apart");
            knots.RemoveAt(knots.Count - 1);
        }
        if (knots.Count > MostPoints)
        {
            // Fewer to begin with; the ones that matter come back below.
            double every = (double)knots.Count / (MostPoints / 2);
            knots = [.. knots.Where((knot, index) => Stops(knot) || index == 0 || index == knots.Count - 1 || (int)(index / every) != (int)((index - 1) / every))];
            if (knots.Count > MostPoints) return new([], 0, 0, $"it has more than {MostPoints} points where a walker stops");
        }
        if (knots.Count < (closed ? 3 : 2)) return new([], 0, 0, $"its points lie less than {Nearest} m apart");

        var settled = new HashSet<double>();
        double apart;
        int added = 0;
        while (true)
        {
            var made = Curves(knots, closed);
            // The worst place of each stretch that can still take a point.
            var worst = (Off: 0.0, Way: -1.0, After: -1);
            apart = 0;
            for (int i = 0; i < made.Count; i++)
            {
                double from = knots[i].Way, to = i + 1 < knots.Count ? knots[i + 1].Way : spans;
                var here = (Off: 0.0, Way: -1.0);
                for (int step = 1; step < Steps * 2; step++)
                {
                    double way = from + (to - from) * step / (Steps * 2);
                    var at = Drawn(way);
                    double off = made[i].Min(line => Off(at, line.From, line.To));
                    apart = Math.Max(apart, off);
                    if (off > here.Off) here = (off, way);
                }
                if (here.Off > Close && here.Off > worst.Off && !settled.Contains(from)) worst = (here.Off, here.Way, i);
            }
            if (worst.After < 0 || knots.Count >= MostPoints) break;
            var (start, end) = (knots[worst.After], knots[(worst.After + 1) % knots.Count]);
            double until = worst.After + 1 < knots.Count ? end.Way : spans;
            // As near the worst place as the space between two points allows.
            var put = Enumerable.Range(1, Steps * 2 - 1).Select(step => start.Way + (until - start.Way) * step / (Steps * 2))
                .Where(way => Far(Drawn(way), start.At) >= Nearest && Far(Drawn(way), end.At) >= Nearest).OrderBy(way => Math.Abs(way - worst.Way)).ToList();
            if (put.Count == 0) { settled.Add(start.Way); continue; }
            knots.Insert(worst.After + 1, new(put[0], Drawn(put[0]), false, null));
            added++;
        }
        return new([.. knots.Select(knot => new DayPoint(knot.At, knot.Corner, knot.Point is { } point ? RailWalk.WaitSeconds(point) : 0,
            knot.Point is { } named ? RailWalk.WaitAnimation(named) ?? "" : "", knot.Point is { } turned ? Facing(turned) : null))], apart, added);

        static bool Stops(Knot knot) => knot.Point is { } point && RailWalk.WaitSeconds(point) > 0;
    }

    /// <summary>The rail turns at a point without handles, and at one whose handles do not lie in one line.</summary>
    static bool Turns(RailPoint point)
    {
        if (point.In is not { } toward || point.Out is not { } away) return true;
        double[] a = Direction(toward, point.Position), b = Direction(point.Position, away);
        return a[0] * b[0] + a[1] * b[1] + a[2] * b[2] < 0.97;
    }

    static float? Facing(RailPoint point) => point.Extra?.GetValueOrDefault("Rotate") is List<object?> { Count: 3 } turn && turn[1] is float radians
        && (point.Extra.GetValueOrDefault("Dynamic") as IReadOnlyDictionary<string, object?>)?.GetValueOrDefault("IsAdjustPosAndDirToPoint") is true
        ? MathF.Round(radians * 180 / MathF.PI, 1) : null;

    /// <summary>The path Longshot makes of points, each stretch as short straight lines.</summary>
    static List<List<(float[] From, float[] To)>> Curves(IReadOnlyList<Knot> knots, bool closed)
    {
        int count = knots.Count, spans = closed ? count : count - 1;
        var lengths = Enumerable.Range(0, spans).Select(i => Far(knots[i].At, knots[(i + 1) % count].At)).ToArray();
        var handles = knots.Select((knot, i) =>
        {
            if (knot.Corner || !closed && (i == 0 || i == count - 1)) return null;
            var (before, after) = (lengths[(i + spans - 1) % spans], lengths[i]);
            double[] came = Direction(knots[(i + count - 1) % count].At, knot.At), goes = Direction(knot.At, knots[(i + 1) % count].At);
            // The shorter stretch has the greater say, so that a long one beside it does not swing it round.
            double[] mean = [.. came.Zip(goes, (a, b) => a * after + b * before)];
            double size = Math.Sqrt(mean.Sum(value => value * value));
            return size < 1e-9 ? null : mean.Select(value => value / size).ToArray();
        }).ToArray();
        var made = new List<List<(float[], float[])>>();
        for (int i = 0; i < spans; i++)
        {
            int next = (i + 1) % count;
            float[] a = knots[i].At, d = knots[next].At;
            float[] Handle(float[] at, double[]? along, double by) => along is null ? at : [.. at.Zip(along, (value, way) => (float)(value + way * by))];
            float[] b = Handle(a, handles[i], lengths[i] / 3), c = Handle(d, handles[next], -lengths[i] / 3);
            var lines = new List<(float[], float[])>();
            var last = a;
            for (int step = 1; step <= Steps; step++)
            {
                var to = Bend(a, b, c, d, (double)step / Steps);
                lines.Add((last, to));
                last = to;
            }
            made.Add(lines);
        }
        return made;
    }

    static float[] Bend(float[] a, float[] b, float[] c, float[] d, double t)
    {
        double u = 1 - t;
        return [.. Enumerable.Range(0, 3).Select(k => (float)(u * u * u * a[k] + 3 * t * u * u * b[k] + 3 * t * t * u * c[k] + t * t * t * d[k]))];
    }

    static double[] Direction(float[] from, float[] to)
    {
        double size = Math.Max(1e-9, Far(from, to));
        return [(to[0] - from[0]) / size, (to[1] - from[1]) / size, (to[2] - from[2]) / size];
    }

    static double Far(float[] a, float[] b) => Math.Sqrt(a.Zip(b).Sum(pair => (double)(pair.First - pair.Second) * (pair.First - pair.Second)));

    static double Off(float[] point, float[] from, float[] to)
    {
        double[] line = [to[0] - from[0], to[1] - from[1], to[2] - from[2]];
        double length = line.Sum(value => value * value);
        double t = length < 1e-12 ? 0 : Math.Clamp(line.Select((value, k) => value * (point[k] - from[k])).Sum() / length, 0, 1);
        return Math.Sqrt(line.Select((value, k) => { double off = from[k] + value * t - point[k]; return off * off; }).Sum());
    }
}
