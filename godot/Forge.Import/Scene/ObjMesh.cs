using System.Globalization;
using System.Text;

namespace OcarinaForge.Import;

/// <summary>A mesh to write into a game model: its vertices, its triangles (counter-clockwise from the front) and its bounds.</summary>
/// <param name="Bones">Each vertex's bones by name with their weights, when the mesh is skinned; else null.</param>
public sealed record MeshGeometry(IReadOnlyList<WriteVertex> Vertices, IReadOnlyList<int> Indices, Vec3 Min, Vec3 Max,
    IReadOnlyList<IReadOnlyList<(string Bone, double Weight)>>? Bones = null)
{
    public int Triangles => Indices.Count / 3;
}

/// <summary>
/// Wavefront OBJ, the one mesh file a project keeps for an actor's own model (a glTF is made one in the editor): positions
/// in metres with Y up, its first texture coordinates and normals. Faces of more than three corners are cut into triangles
/// from their first corner; groups, objects and materials are read as one mesh. The texture coordinates are OBJ's (V up)
/// and are turned to the game's (V down). Normals a file lacks are made smooth from its faces, and tangents from its
/// texture coordinates.
/// A skinned mesh has a line <c>vw Spine_1 0.75 Waist 0.25</c> for each <c>v</c>, in the same order: the bones (by
/// name) the position moves with and their weights. OBJ has no such statement; other programs pass over it.
/// </summary>
public static class ObjMesh
{
    /// <summary>The most vertices a mesh may have: an index is 32 bits, and a model's file stays well under Longshot's limits.</summary>
    public const int MostVertices = 1_000_000;

    public static MeshGeometry Read(string text)
    {
        var positions = new List<Vec3>();
        var uvs = new List<Vec2>();
        var normals = new List<Vec3>();
        var corners = new Dictionary<(int P, int T, int N), int>();
        var keys = new List<(int P, int T, int N)>();
        var indices = new List<int>();
        var bones = new List<IReadOnlyList<(string Bone, double Weight)>>();
        int lineNumber = 0;
        foreach (string raw in text.Split('\n'))
        {
            lineNumber++;
            string line = raw.Trim();
            int hash = line.IndexOf('#');
            if (hash >= 0) line = line[..hash].Trim();
            if (line.Length == 0) continue;
            string[] parts = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            switch (parts[0])
            {
                case "v":
                    positions.Add(new Vec3(Number(parts, 1, lineNumber), Number(parts, 2, lineNumber), Number(parts, 3, lineNumber)));
                    break;
                case "vt":
                    uvs.Add(new Vec2(Number(parts, 1, lineNumber), parts.Length > 2 ? Number(parts, 2, lineNumber) : 0));
                    break;
                case "vw":
                {
                    if (parts.Length % 2 == 0) throw new ImportException($"line {lineNumber}: a bone weight is a name and a number");
                    var weights = new List<(string, double)>();
                    for (int i = 1; i + 1 < parts.Length; i += 2)
                    {
                        double weight = Number(parts, i + 1, lineNumber);
                        if (weight < 0) throw new ImportException($"line {lineNumber}: a weight is less than 0");
                        if (weight > 0) weights.Add((parts[i], weight));
                    }
                    bones.Add(weights);
                    break;
                }
                case "vn":
                    normals.Add(new Vec3(Number(parts, 1, lineNumber), Number(parts, 2, lineNumber), Number(parts, 3, lineNumber)));
                    break;
                case "f":
                {
                    if (parts.Length < 4) throw new ImportException($"line {lineNumber}: a face needs three corners");
                    var face = new List<int>(parts.Length - 1);
                    for (int i = 1; i < parts.Length; i++)
                    {
                        string[] refs = parts[i].Split('/');
                        int p = Reference(refs[0], positions.Count, lineNumber);
                        int t = refs.Length > 1 && refs[1].Length > 0 ? Reference(refs[1], uvs.Count, lineNumber) : -1;
                        int n = refs.Length > 2 && refs[2].Length > 0 ? Reference(refs[2], normals.Count, lineNumber) : -1;
                        var key = (p, t, n);
                        if (!corners.TryGetValue(key, out int at))
                        {
                            at = keys.Count;
                            if (at >= MostVertices) throw new ImportException($"the mesh has more than {MostVertices:N0} vertices");
                            corners[key] = at;
                            keys.Add(key);
                        }
                        face.Add(at);
                    }
                    for (int i = 1; i + 1 < face.Count; i++) indices.AddRange([face[0], face[i], face[i + 1]]);
                    break;
                }
            }
        }
        if (indices.Count == 0) throw new ImportException("the file has no faces");
        if (bones.Count > 0 && bones.Count != positions.Count)
            throw new ImportException($"the file has {bones.Count} lines of bone weights (vw) for its {positions.Count} positions");

        var position = keys.Select(key => positions[key.P]).ToArray();
        var uv = keys.Select(key => key.T >= 0 ? new Vec2(uvs[key.T].U, 1 - uvs[key.T].V) : new Vec2(0, 0)).ToArray();
        var normal = Normals(keys, positions.Count, position, normals, indices);
        var tangent = Tangents(position, uv, normal, indices);
        var vertices = new WriteVertex[keys.Count];
        for (int i = 0; i < vertices.Length; i++) vertices[i] = new WriteVertex(position[i], normal[i], tangent[i], uv[i]);
        var min = new Vec3(position.Min(p => p.X), position.Min(p => p.Y), position.Min(p => p.Z));
        var max = new Vec3(position.Max(p => p.X), position.Max(p => p.Y), position.Max(p => p.Z));
        return new MeshGeometry(vertices, indices, min, max, bones.Count > 0 ? keys.Select(key => bones[key.P]).ToArray() : null);
    }

    /// <summary>
    /// An OBJ of a mesh: positions, normals when given, texture coordinates when given (with V down, as glTF and Godot
    /// have them: written V up), each position's bones and weights when given (a <c>vw</c> line), and triangles
    /// counter-clockwise from the front.
    /// </summary>
    public static string Write(IReadOnlyList<Vec3> positions, IReadOnlyList<Vec3>? normals, IReadOnlyList<Vec2>? uvsVDown,
        IReadOnlyList<int> triangles, string? comment = null, IReadOnlyList<IReadOnlyList<(string Bone, double Weight)>>? bones = null)
    {
        var text = new StringBuilder();
        if (comment is not null)
            foreach (string line in comment.Split('\n')) text.Append("# ").Append(line).Append('\n');
        string F(double value) => value.ToString("0.######", CultureInfo.InvariantCulture);
        bool hasBones = bones is not null && bones.Count == positions.Count;
        for (int i = 0; i < positions.Count; i++)
        {
            var p = positions[i];
            text.Append($"v {F(p.X)} {F(p.Y)} {F(p.Z)}\n");
            if (!hasBones) continue;
            text.Append("vw");
            foreach (var (bone, weight) in bones![i])
                if (weight > 0 && bone.Length > 0 && !bone.Any(char.IsWhiteSpace)) text.Append(' ').Append(bone).Append(' ').Append(F(weight));
            text.Append('\n');
        }
        bool hasUv = uvsVDown is not null && uvsVDown.Count == positions.Count;
        bool hasNormal = normals is not null && normals.Count == positions.Count;
        if (hasUv) foreach (var t in uvsVDown!) text.Append($"vt {F(t.U)} {F(1 - t.V)}\n");
        if (hasNormal) foreach (var n in normals!) text.Append($"vn {F(n.X)} {F(n.Y)} {F(n.Z)}\n");
        string Corner(int i)
        {
            string at = (i + 1).ToString(CultureInfo.InvariantCulture);
            return hasUv && hasNormal ? $"{at}/{at}/{at}" : hasUv ? $"{at}/{at}" : hasNormal ? $"{at}//{at}" : at;
        }
        for (int i = 0; i + 2 < triangles.Count; i += 3)
            text.Append($"f {Corner(triangles[i])} {Corner(triangles[i + 1])} {Corner(triangles[i + 2])}\n");
        return text.ToString();
    }

    static double Number(string[] parts, int at, int line)
    {
        if (at >= parts.Length || !double.TryParse(parts[at], NumberStyles.Float, CultureInfo.InvariantCulture, out double value)
            || !double.IsFinite(value))
            throw new ImportException($"line {line}: a number is missing or not one");
        return value;
    }

    /// <summary>An OBJ reference, 1-based, or negative from the end, as an index of the list so far.</summary>
    static int Reference(string text, int count, int line)
    {
        if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value) || value == 0)
            throw new ImportException($"line {line}: \"{text}\" is not a reference");
        int index = value > 0 ? value - 1 : count + value;
        if (index < 0 || index >= count) throw new ImportException($"line {line}: {value} names nothing defined before it");
        return index;
    }

    static Vec3[] Normals(List<(int P, int T, int N)> keys, int positionCount, Vec3[] position, List<Vec3> given, List<int> indices)
    {
        // (the file's own where every corner names one; else smooth, each position's faces summed by their area)
        if (keys.All(key => key.N >= 0)) return keys.Select(key => Unit(given[key.N], new Vec3(0, 1, 0))).ToArray();
        var sums = new Vec3[positionCount];
        for (int i = 0; i + 2 < indices.Count; i += 3)
        {
            Vec3 a = position[indices[i]], b = position[indices[i + 1]], c = position[indices[i + 2]];
            var face = Cross(Sub(b, a), Sub(c, a));
            foreach (int corner in new[] { indices[i], indices[i + 1], indices[i + 2] })
                sums[keys[corner].P] = Add(sums[keys[corner].P], face);
        }
        return keys.Select(key => key.N >= 0 ? Unit(given[key.N], new Vec3(0, 1, 0)) : Unit(sums[key.P], new Vec3(0, 1, 0))).ToArray();
    }

    static Vec3[] Tangents(Vec3[] position, Vec2[] uv, Vec3[] normal, List<int> indices)
    {
        var sums = new Vec3[position.Length];
        for (int i = 0; i + 2 < indices.Count; i += 3)
        {
            int a = indices[i], b = indices[i + 1], c = indices[i + 2];
            Vec3 e1 = Sub(position[b], position[a]), e2 = Sub(position[c], position[a]);
            double du1 = uv[b].U - uv[a].U, dv1 = uv[b].V - uv[a].V, du2 = uv[c].U - uv[a].U, dv2 = uv[c].V - uv[a].V;
            double d = du1 * dv2 - du2 * dv1;
            if (Math.Abs(d) < 1e-12) continue;
            var t = Scale(Sub(Scale(e1, dv2), Scale(e2, dv1)), 1 / d);
            foreach (int corner in new[] { a, b, c }) sums[corner] = Add(sums[corner], t);
        }
        var tangents = new Vec3[position.Length];
        for (int i = 0; i < tangents.Length; i++)
        {
            // (made square to the normal; with no texture coordinates to follow, any direction square to it)
            var n = normal[i];
            var t = Sub(sums[i], Scale(n, Dot(n, sums[i])));
            var fallback = Math.Abs(n.X) < 0.9 ? Cross(new Vec3(1, 0, 0), n) : Cross(new Vec3(0, 0, 1), n);
            tangents[i] = Unit(t, Unit(fallback, new Vec3(1, 0, 0)));
        }
        return tangents;
    }

    static Vec3 Add(Vec3 a, Vec3 b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
    static Vec3 Sub(Vec3 a, Vec3 b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
    static Vec3 Scale(Vec3 a, double s) => new(a.X * s, a.Y * s, a.Z * s);
    static double Dot(Vec3 a, Vec3 b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;
    static Vec3 Cross(Vec3 a, Vec3 b) => new(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);

    static Vec3 Unit(Vec3 a, Vec3 fallback)
    {
        double length = Math.Sqrt(Dot(a, a));
        return length > 1e-12 && double.IsFinite(length) ? Scale(a, 1 / length) : fallback;
    }
}
