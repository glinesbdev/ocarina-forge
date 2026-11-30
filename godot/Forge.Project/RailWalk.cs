using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>
/// Where a walker is along a rail over time, for a preview: it follows the curve at one speed, waits where the rail's
/// points say, goes round a closed rail, and walks an open one to its end and back.
/// </summary>
public sealed class RailWalk
{
    /// <summary>The game counts a rail point's wait in frames, this many to a second.</summary>
    public const float FramesPerSecond = 30;
    const int Steps = 64;

    /// <summary>The walker's place, the way it faces, and, while it waits, the point it waits at.</summary>
    public readonly record struct State(float X, float Y, float Z, float DirectionX, float DirectionZ, int WaitingAt)
    {
        public bool Waiting => WaitingAt >= 0;
    }

    sealed record Part(float Seconds, int Wait, float[][]? Path, float[]? Lengths, bool Backward);

    readonly List<Part> _parts = [];

    /// <summary>How long one round takes.</summary>
    public float Duration { get; }

    /// <param name="speed">Distance a second.</param>
    public RailWalk(IReadOnlyList<RailPoint> points, bool closed, float speed)
    {
        if (points.Count < 2) throw new InvalidOperationException("A rail has at least two points.");
        if (!float.IsFinite(speed) || speed <= 0) throw new InvalidOperationException("A walker needs a speed.");
        int spans = closed ? points.Count : points.Count - 1;
        var paths = Enumerable.Range(0, spans)
            .Select(i => Sample(points[i], points[(i + 1) % points.Count])).ToList();
        for (int i = 0; i < spans; i++)
        {
            Wait(points, i);
            Walk(paths[i], speed, backward: false);
        }
        if (!closed)
        {
            // To the end and back: the first point starts the next round.
            for (int i = spans; i > 0; i--)
            {
                Wait(points, i);
                Walk(paths[i - 1], speed, backward: true);
            }
        }
        Duration = _parts.Sum(part => part.Seconds);
    }

    /// <summary>The seconds a point holds a walker.</summary>
    public static float WaitSeconds(RailPoint point) =>
        (point.Extra?.GetValueOrDefault("Dynamic") as IReadOnlyDictionary<string, object?>)
            ?.GetValueOrDefault("WaitFrame") switch
        {
            float frames and > 0 => frames / FramesPerSecond,
            int frames and > 0 => frames / FramesPerSecond,
            _ => 0,
        };

    /// <summary>The animation a point names for the wait there, or null.</summary>
    public static string? WaitAnimation(RailPoint point) =>
        (point.Extra?.GetValueOrDefault("Dynamic") as IReadOnlyDictionary<string, object?>)
            ?.GetValueOrDefault("WaitASKeyName") as string;

    public State At(float seconds)
    {
        float left = Duration > 0 ? seconds % Duration : 0;
        if (left < 0) left += Duration;
        int index = 0;
        while (index < _parts.Count - 1 && left >= _parts[index].Seconds) left -= _parts[index++].Seconds;
        var part = _parts[index];
        if (part.Path is null)
        {
            // It faces the way it is about to walk.
            var ahead = _parts[(index + 1) % _parts.Count];
            var (place, direction) = Place(ahead, 0);
            return new State(place[0], place[1], place[2], direction.X, direction.Z, part.Wait);
        }
        float done = part.Seconds > 0 ? Math.Clamp(left / part.Seconds, 0, 1) : 1;
        var (at, facing) = Place(part, done);
        return new State(at[0], at[1], at[2], facing.X, facing.Z, -1);
    }

    void Wait(IReadOnlyList<RailPoint> points, int index)
    {
        float seconds = WaitSeconds(points[index]);
        if (seconds > 0) _parts.Add(new Part(seconds, index, null, null, false));
    }

    void Walk(float[][] path, float speed, bool backward)
    {
        var lengths = new float[path.Length];
        for (int i = 1; i < path.Length; i++) lengths[i] = lengths[i - 1] + Distance(path[i - 1], path[i]);
        _parts.Add(new Part(lengths[^1] / speed, -1, path, lengths, backward));
    }

    /// <summary>The place a fraction of the way along a walked span, and the level direction of travel there.</summary>
    static (float[] Place, (float X, float Z) Direction) Place(Part part, float done)
    {
        var path = part.Path!;
        var lengths = part.Lengths!;
        float total = lengths[^1];
        float along = (part.Backward ? 1 - done : done) * total;
        int i = 1;
        while (i < lengths.Length - 1 && lengths[i] < along) i++;
        float span = lengths[i] - lengths[i - 1];
        float t = span > 0 ? Math.Clamp((along - lengths[i - 1]) / span, 0, 1) : 0;
        float[] a = path[i - 1], b = path[i];
        float[] place = [a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t, a[2] + (b[2] - a[2]) * t];
        float x = b[0] - a[0], z = b[2] - a[2], size = MathF.Sqrt(x * x + z * z);
        float sign = part.Backward ? -1 : 1;
        return (place, size > 0 ? (sign * x / size, sign * z / size) : (0, 1));
    }

    static float[][] Sample(RailPoint from, RailPoint to)
    {
        float[] a = from.Position, b = from.Out ?? from.Position, c = to.In ?? to.Position, d = to.Position;
        var samples = new float[Steps + 1][];
        for (int step = 0; step <= Steps; step++)
        {
            float t = (float)step / Steps, u = 1 - t;
            samples[step] = [At(0), At(1), At(2)];
            float At(int k) => u * u * u * a[k] + 3 * t * u * u * b[k] + 3 * t * t * u * c[k] + t * t * t * d[k];
        }
        return samples;
    }

    static float Distance(float[] a, float[] b) => MathF.Sqrt((a[0] - b[0]) * (a[0] - b[0])
        + (a[1] - b[1]) * (a[1] - b[1]) + (a[2] - b[2]) * (a[2] - b[2]));
}
