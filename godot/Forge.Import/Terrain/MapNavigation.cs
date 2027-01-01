namespace OcarinaForge.Import;

/// <summary>A spot on or by a map's walking ground.</summary>
/// <param name="Ground">The nearest point of the walking ground.</param>
/// <param name="Off">How far that is from the spot, in metres across; 0 when the spot lies on it.</param>
/// <param name="Below">How far the ground lies under the spot, negative when it lies above.</param>
public sealed record NavigationSpot(Vec3 Ground, double Off, double Below, int Face);

/// <summary>A way over a map's walking ground.</summary>
/// <param name="Points">Its corners, from the start to the end.</param>
/// <param name="Room">The free width at its narrowest place, in metres, counted between the borders of the walking ground.</param>
/// <param name="Narrowest">That place.</param>
public sealed record NavigationWay(IReadOnlyList<Vec3> Points, double Room, Vec3 Narrowest);

/// <summary>
/// The walking ground of one map (<c>Phive/NavMesh</c>, map coordinates): where the game's characters find a way. Hyrule Field has
/// it in tiles, which are not read here.
/// </summary>
public sealed class MapNavigation
{
    /// <summary>A place this far above or below the walking ground is on another floor.</summary>
    const double Floor = 2.5;
    const double Cell = 4;

    static readonly Dictionary<string, MapNavigation?> Known = new(StringComparer.OrdinalIgnoreCase);

    readonly NavigationFile _file;
    readonly Dictionary<(int, int), List<int>> _faces = [], _borders = [];
    double[]? _room;
    Vec3[]? _roomiest;

    MapNavigation(NavigationFile file)
    {
        _file = file;
        for (int face = 0; face < file.Faces.Length; face++)
        {
            var (low, high) = Around(Corners(face));
            foreach (var cell in Cells(low, high)) Add(_faces, cell, face);
        }
        for (int edge = 0; edge < file.Edges.Length; edge++)
            if (file.Edges[edge].OtherFace < 0)
            {
                var (low, high) = Around([file.Vertices[file.Edges[edge].A], file.Vertices[file.Edges[edge].B]]);
                foreach (var cell in Cells(low, high)) Add(_borders, cell, edge);
            }
        static void Add(Dictionary<(int, int), List<int>> to, (int, int) cell, int item)
        {
            if (!to.TryGetValue(cell, out var list)) to[cell] = list = [];
            list.Add(item);
        }
    }

    /// <summary>The navigation file of a map, by one of its placement files such as <c>KokiriForest_Child_Static</c>, or null.</summary>
    public static string? FileOf(DumpFolder dump, string banc)
    {
        string map = Path.GetFileName(banc).Split('.')[0];
        foreach (string layer in new[] { "_Static", "_Dynamic" })
            if (map.EndsWith(layer, StringComparison.Ordinal)) map = map[..^layer.Length];
        return new[] { ".zs", "" }.Select(end => $"Phive/NavMesh/{map}.Nin_Ounce_NVN2.bphnm{end}").FirstOrDefault(dump.Exists);
    }

    /// <summary>A map's walking ground, or null when the game has no such file for it or it cannot be read. Read once, in the background if possible.</summary>
    public static MapNavigation? Of(DumpFolder dump, string banc)
    {
        if (FileOf(dump, banc) is not { } file) return null;
        string key = Path.Combine(dump.Root, file);
        lock (Known)
        {
            if (Known.TryGetValue(key, out var known)) return known;
            try { return Known[key] = Read(dump.Read(file)); }
            catch (ImportException) { return Known[key] = null; }
        }
    }

    public static MapNavigation Read(ReadOnlySpan<byte> data) => new(NavigationFile.Read(data));

    /// <summary>A walking ground from triangles or other flat pieces, each a loop of corners. For a ground that is no file of the game.</summary>
    public static MapNavigation From(Vec3[] vertices, int[][] polygons)
    {
        var sides = new Dictionary<(int, int), int>();
        for (int face = 0; face < polygons.Length; face++)
            for (int i = 0; i < polygons[face].Length; i++) sides[(polygons[face][i], polygons[face][(i + 1) % polygons[face].Length])] = face;
        var edges = new List<NavigationFile.Edge>();
        var faces = new List<NavigationFile.Face>();
        foreach (int[] polygon in polygons)
        {
            faces.Add(new(edges.Count, polygon.Length));
            for (int i = 0; i < polygon.Length; i++)
            {
                var (a, b) = (polygon[i], polygon[(i + 1) % polygon.Length]);
                edges.Add(new(a, b, sides.TryGetValue((b, a), out int other) ? other : -1));
            }
        }
        return new(new(vertices, [.. edges], [.. faces], []));
    }

    /// <summary>The walking ground at a spot, or null when none is within a few metres.</summary>
    public NavigationSpot? At(Vec3 spot, double within = Cell)
    {
        NavigationSpot? best = null;
        foreach (int face in Near(_faces, spot, within))
        {
            var corners = Corners(face);
            var ground = Nearest(corners, spot);
            double off = Flat(ground, spot), below = spot.Y - ground.Y;
            if (off > within || Math.Abs(below) > Floor * 2) continue;
            // On another floor only when there is nothing closer.
            if (best is null || Score(off, below) < Score(best.Off, best.Below)) best = new(ground, off, below, face);
        }
        return best;
        static double Score(double off, double below) => off * 2 + Math.Abs(below);
    }

    /// <summary>The roomiest way between two spots over the walking ground, or null when none leads there.</summary>
    public NavigationWay? Between(NavigationSpot from, NavigationSpot to)
    {
        if (from.Face == to.Face) return new([from.Ground, to.Ground], double.PositiveInfinity, to.Ground);
        Measure();
        // First how narrow the roomiest way has to get, then the shortest one that is no narrower, so far as that matters.
        if (Widest(from.Face, to.Face) is not { } narrow) return null;
        var passed = Shortest(from, to, Math.Min(narrow.Room, Person));
        return new(Pull(from.Ground, to.Ground, passed), narrow.Room, narrow.At);
    }

    /// <summary>The free width a way should have for a person to fit without rubbing along: what a character's shoulders take, seen as a hint only.</summary>
    public const double Person = 0.4;

    (double Room, Vec3 At)? Widest(int from, int to)
    {
        var best = new Dictionary<int, double> { [from] = double.PositiveInfinity };
        var by = new Dictionary<int, int>();
        var open = new PriorityQueue<int, double>();
        open.Enqueue(from, double.NegativeInfinity);
        var done = new HashSet<int>();
        while (open.TryDequeue(out int face, out _))
        {
            if (!done.Add(face)) continue;
            if (face == to) break;
            foreach (int edge in Sides(face))
            {
                int other = _file.Edges[edge].OtherFace;
                if (other < 0 || done.Contains(other)) continue;
                double room = Math.Min(best[face], _room![edge]);
                if (room <= best.GetValueOrDefault(other, -1)) continue;
                best[other] = room;
                by[other] = edge;
                open.Enqueue(other, -room);
            }
        }
        if (!done.Contains(to)) return null;
        int least = -1;
        for (int face = to; face != from; face = Owner(by[face])) if (least < 0 || _room![by[face]] < _room[least]) least = by[face];
        return (_room![least], _roomiest![least]);
    }

    /// <summary>The sides passed on the way, in order, each no narrower than <paramref name="room"/>.</summary>
    List<int> Shortest(NavigationSpot from, NavigationSpot to, double room)
    {
        var far = new Dictionary<int, double> { [from.Face] = 0 };
        var at = new Dictionary<int, Vec3> { [from.Face] = from.Ground };
        var by = new Dictionary<int, int>();
        var open = new PriorityQueue<int, double>();
        open.Enqueue(from.Face, 0);
        var done = new HashSet<int>();
        while (open.TryDequeue(out int face, out _))
        {
            if (!done.Add(face)) continue;
            if (face == to.Face) break;
            foreach (int edge in Sides(face))
            {
                int other = _file.Edges[edge].OtherFace;
                if (other < 0 || done.Contains(other) || _room![edge] < room) continue;
                var through = Closest(_file.Vertices[_file.Edges[edge].A], _file.Vertices[_file.Edges[edge].B], at[face]);
                through = Mix(through, _roomiest![edge], 0.5);
                double length = far[face] + Distance(at[face], through);
                if (length >= far.GetValueOrDefault(other, double.MaxValue)) continue;
                far[other] = length;
                at[other] = through;
                by[other] = edge;
                open.Enqueue(other, length + Distance(through, to.Ground));
            }
        }
        var passed = new List<int>();
        for (int face = to.Face; by.TryGetValue(face, out int edge); face = Owner(edge)) passed.Add(edge);
        passed.Reverse();
        return passed;
    }

    /// <summary>Pulls a string through the sides, a little inside their ends.</summary>
    List<Vec3> Pull(Vec3 from, Vec3 to, List<int> passed)
    {
        var gates = passed.Select(edge =>
        {
            var (a, b) = (_file.Vertices[_file.Edges[edge].A], _file.Vertices[_file.Edges[edge].B]);
            double inset = Math.Min(0.3, Distance(a, b) * 0.3) / Math.Max(1e-6, Distance(a, b));
            var corners = Corners(Owner(edge));
            var inside = new Vec3(corners.Average(p => p.X), 0, corners.Average(p => p.Z));
            var (low, high) = (Mix(a, b, inset), Mix(b, a, inset));
            return Turn(inside, a, b) > 0 ? (One: low, Two: high) : (One: high, Two: low);
        }).Append((One: to, Two: to)).ToList();
        // The string may lie anywhere between the two arms seen from the last corner; it bends where they would cross.
        var points = new List<Vec3> { from };
        var last = from;
        for (int start = 0; start < gates.Count;)
        {
            var (one, two) = gates[start];
            int oneAt = start, twoAt = start, next = gates.Count;
            for (int i = start + 1; i < gates.Count; i++)
            {
                if (Turn(last, one, gates[i].One) >= 0)
                {
                    if (Turn(last, two, gates[i].One) > 0) { Bend(two); next = twoAt + 1; break; }
                    (one, oneAt) = (gates[i].One, i);
                }
                if (Turn(last, two, gates[i].Two) <= 0)
                {
                    if (Turn(last, one, gates[i].Two) < 0) { Bend(one); next = oneAt + 1; break; }
                    (two, twoAt) = (gates[i].Two, i);
                }
            }
            start = next;
        }
        if (Distance(points[^1], to) > 1e-6) points.Add(to);
        return points;

        void Bend(Vec3 corner) { points.Add(corner); last = corner; }
        static double Turn(Vec3 a, Vec3 b, Vec3 c) => (b.X - a.X) * (c.Z - a.Z) - (b.Z - a.Z) * (c.X - a.X);
    }

    /// <summary>How much room each side leaves to pass: twice the way from its roomiest point to the nearest border.</summary>
    void Measure()
    {
        lock (_file)
        {
            if (_room is not null) return;
            var room = new double[_file.Edges.Length];
            _roomiest = new Vec3[room.Length];
            for (int edge = 0; edge < room.Length; edge++)
            {
                if (_file.Edges[edge].OtherFace < 0) continue;
                var (a, b) = (_file.Vertices[_file.Edges[edge].A], _file.Vertices[_file.Edges[edge].B]);
                for (int step = 1; step < 8; step++)
                {
                    var point = Mix(a, b, step / 8.0);
                    double free = Cell / 2;
                    foreach (int border in Near(_borders, point, Cell / 2))
                    {
                        var close = Closest(_file.Vertices[_file.Edges[border].A], _file.Vertices[_file.Edges[border].B], point);
                        if (Math.Abs(close.Y - point.Y) < Floor) free = Math.Min(free, Flat(close, point));
                    }
                    if (free * 2 > room[edge]) (room[edge], _roomiest[edge]) = (free * 2, point);
                }
            }
            _room = room;
        }
    }

    int[] _owner = [];
    int Owner(int edge)
    {
        if (_owner.Length == 0)
        {
            var owner = new int[_file.Edges.Length];
            for (int face = 0; face < _file.Faces.Length; face++) foreach (int side in Sides(face)) owner[side] = face;
            _owner = owner;
        }
        return _owner[edge];
    }

    IEnumerable<int> Sides(int face) => Enumerable.Range(_file.Faces[face].FirstEdge, _file.Faces[face].EdgeCount);
    Vec3[] Corners(int face) => [.. Sides(face).Select(edge => _file.Vertices[_file.Edges[edge].A])];

    static IEnumerable<int> Near(Dictionary<(int, int), List<int>> cells, Vec3 at, double within) =>
        Cells(new(at.X - within, 0, at.Z - within), new(at.X + within, 0, at.Z + within)).SelectMany(cell => cells.GetValueOrDefault(cell) ?? []).Distinct();

    static IEnumerable<(int, int)> Cells(Vec3 low, Vec3 high)
    {
        for (int x = (int)Math.Floor(low.X / Cell); x <= (int)Math.Floor(high.X / Cell); x++)
            for (int z = (int)Math.Floor(low.Z / Cell); z <= (int)Math.Floor(high.Z / Cell); z++) yield return (x, z);
    }

    static (Vec3, Vec3) Around(Vec3[] points) =>
        (new(points.Min(p => p.X), 0, points.Min(p => p.Z)), new(points.Max(p => p.X), 0, points.Max(p => p.Z)));

    /// <summary>The point of a flat piece straight over or under a spot, or the one of its rim closest to it.</summary>
    static Vec3 Nearest(Vec3[] corners, Vec3 spot)
    {
        for (int i = 1; i + 1 < corners.Length; i++)
        {
            var (a, b, c) = (corners[0], corners[i], corners[i + 1]);
            double whole = (b.Z - c.Z) * (a.X - c.X) + (c.X - b.X) * (a.Z - c.Z);
            if (Math.Abs(whole) < 1e-9) continue;
            double u = ((b.Z - c.Z) * (spot.X - c.X) + (c.X - b.X) * (spot.Z - c.Z)) / whole;
            double v = ((c.Z - a.Z) * (spot.X - c.X) + (a.X - c.X) * (spot.Z - c.Z)) / whole;
            if (u >= -1e-6 && v >= -1e-6 && u + v <= 1 + 1e-6) return new(spot.X, u * a.Y + v * b.Y + (1 - u - v) * c.Y, spot.Z);
        }
        return Enumerable.Range(0, corners.Length).Select(i => Closest(corners[i], corners[(i + 1) % corners.Length], spot)).MinBy(p => Flat(p, spot));
    }

    static Vec3 Closest(Vec3 a, Vec3 b, Vec3 to)
    {
        double x = b.X - a.X, z = b.Z - a.Z, length = x * x + z * z;
        return Mix(a, b, length < 1e-12 ? 0 : Math.Clamp(((to.X - a.X) * x + (to.Z - a.Z) * z) / length, 0, 1));
    }

    static Vec3 Mix(Vec3 a, Vec3 b, double t) => new(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t, a.Z + (b.Z - a.Z) * t);
    static double Flat(Vec3 a, Vec3 b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z));
    static double Distance(Vec3 a, Vec3 b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y) + (a.Z - b.Z) * (a.Z - b.Z));
}
