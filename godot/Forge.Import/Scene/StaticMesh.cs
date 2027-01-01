using System.Buffers.Binary;

namespace OcarinaForge.Import;

/// <summary>
/// Longshot's static mesh file (<c>.lsmesh</c>, LSMESH1): the shape of a prop a mod brings. It holds <c>LSMESH1\0</c>, the
/// vertex and index counts (u32), each vertex as 12 floats (position in metres, Y up and +Z forward; normal; tangent and
/// its handedness; texture coordinate from the picture's top left), then the triangles' indices (u32, counter-clockwise
/// from the front). It has none of the game's data (Longshot's <c>docs/modding/assets.md</c>, "Static meshes").
/// </summary>
public static class StaticMesh
{
    /// <summary>Longshot's limits on one file.</summary>
    public const int MostVertices = 200_000, MostTriangles = 200_000, MostMetres = 10_000;

    const int Head = 16, Vertex = 48;

    static ReadOnlySpan<byte> Magic => "LSMESH1\0"u8;

    /// <summary>The mesh as a file, stood on its base (its lowest point at 0) and centred on X and Z, as <c>mod mesh</c> does.</summary>
    /// <param name="stand">False keeps the mesh where it is: what Link holds is measured from his hand.</param>
    public static byte[] Write(MeshGeometry mesh, bool stand = true)
    {
        if (mesh.Vertices.Count > MostVertices || mesh.Triangles > MostTriangles)
            throw new ImportException($"the mesh has {mesh.Vertices.Count:N0} vertices and {mesh.Triangles:N0} triangles, and "
                + $"Longshot takes at most {MostVertices:N0} of each: reduce its detail");
        double x = stand ? (mesh.Min.X + mesh.Max.X) / 2 : 0, y = stand ? mesh.Min.Y : 0, z = stand ? (mesh.Min.Z + mesh.Max.Z) / 2 : 0;
        if (new[] { mesh.Max.X - x, mesh.Max.Y - y, mesh.Max.Z - z }.Any(side => side > MostMetres))
            throw new ImportException($"the mesh is over {MostMetres:N0} m in size: check the file's units (metres)");
        var turns = Turns(mesh);
        byte[] file = new byte[Head + mesh.Vertices.Count * Vertex + mesh.Indices.Count * 4];
        Magic.CopyTo(file);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(8), mesh.Vertices.Count);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(12), mesh.Indices.Count);
        int at = Head;
        void Put(double value)
        {
            BinaryPrimitives.WriteSingleLittleEndian(file.AsSpan(at), (float)value);
            at += 4;
        }
        for (int i = 0; i < mesh.Vertices.Count; i++)
        {
            var v = mesh.Vertices[i];
            Put(v.Position.X - x); Put(v.Position.Y - y); Put(v.Position.Z - z);
            Put(v.Normal.X); Put(v.Normal.Y); Put(v.Normal.Z);
            Put(v.Tangent.X); Put(v.Tangent.Y); Put(v.Tangent.Z); Put(turns[i]);
            Put(v.Uv.U); Put(v.Uv.V);
        }
        foreach (int index in mesh.Indices)
        {
            BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(at), index);
            at += 4;
        }
        // (checked as Longshot will, so a file it would refuse is refused here)
        Read(file);
        return file;
    }

    /// <summary>Each vertex's handedness: the direction the picture's rows grow in is this times normal × tangent.</summary>
    static double[] Turns(MeshGeometry mesh)
    {
        var sums = new double[mesh.Vertices.Count];
        for (int i = 0; i + 2 < mesh.Indices.Count; i += 3)
        {
            int a = mesh.Indices[i], b = mesh.Indices[i + 1], c = mesh.Indices[i + 2];
            var (pa, pb, pc) = (mesh.Vertices[a], mesh.Vertices[b], mesh.Vertices[c]);
            double du1 = pb.Uv.U - pa.Uv.U, dv1 = pb.Uv.V - pa.Uv.V, du2 = pc.Uv.U - pa.Uv.U, dv2 = pc.Uv.V - pa.Uv.V;
            double d = du1 * dv2 - du2 * dv1;
            if (Math.Abs(d) < 1e-12) continue;
            double Down(double e1, double e2) => (e2 * du1 - e1 * du2) / d;
            double x = Down(pb.Position.X - pa.Position.X, pc.Position.X - pa.Position.X);
            double y = Down(pb.Position.Y - pa.Position.Y, pc.Position.Y - pa.Position.Y);
            double z = Down(pb.Position.Z - pa.Position.Z, pc.Position.Z - pa.Position.Z);
            foreach (int corner in new[] { a, b, c })
            {
                var (n, t) = (mesh.Vertices[corner].Normal, mesh.Vertices[corner].Tangent);
                sums[corner] += (n.Y * t.Z - n.Z * t.Y) * x + (n.Z * t.X - n.X * t.Z) * y + (n.X * t.Y - n.Y * t.X) * z;
            }
        }
        return [.. sums.Select(sum => sum < 0 ? -1.0 : 1.0)];
    }

    /// <summary>A file's mesh with each vertex's handedness. One Longshot would refuse throws.</summary>
    public static (MeshGeometry Mesh, float[] Turns) Read(ReadOnlySpan<byte> file)
    {
        if (file.Length < Head || !file[..8].SequenceEqual(Magic)) throw new ImportException("it is not a static mesh (LSMESH1)");
        uint vertices = BinaryPrimitives.ReadUInt32LittleEndian(file[8..]), indices = BinaryPrimitives.ReadUInt32LittleEndian(file[12..]);
        if (vertices is 0 or > MostVertices || indices is < 3 or > MostTriangles * 3 || indices % 3 != 0
            || file.Length != Head + (long)vertices * Vertex + (long)indices * 4)
            throw new ImportException("the static mesh's counts are out of its limits or do not fit its length");
        var read = new WriteVertex[vertices];
        var turns = new float[vertices];
        var f = new float[12];
        double[] min = [double.MaxValue, double.MaxValue, double.MaxValue], max = [double.MinValue, double.MinValue, double.MinValue];
        for (int i = 0; i < read.Length; i++)
        {
            for (int k = 0; k < 12; k++)
            {
                f[k] = BinaryPrimitives.ReadSingleLittleEndian(file[(Head + i * Vertex + k * 4)..]);
                if (!float.IsFinite(f[k]) || Math.Abs(f[k]) > (k < 3 ? MostMetres : 65504))
                    throw new ImportException("the static mesh has a number that is not one, or too large");
                if (k < 3) (min[k], max[k]) = (Math.Min(min[k], f[k]), Math.Max(max[k], f[k]));
            }
            read[i] = new WriteVertex(new Vec3(f[0], f[1], f[2]), new Vec3(f[3], f[4], f[5]), new Vec3(f[6], f[7], f[8]), new Vec2(f[10], f[11]));
            turns[i] = f[9];
        }
        var triangles = new int[indices];
        for (int i = 0; i < triangles.Length; i++)
        {
            uint index = BinaryPrimitives.ReadUInt32LittleEndian(file[(Head + read.Length * Vertex + i * 4)..]);
            if (index >= vertices) throw new ImportException("a triangle of the static mesh names a vertex it does not have");
            triangles[i] = (int)index;
        }
        return (new MeshGeometry(read, triangles, new Vec3(min[0], min[1], min[2]), new Vec3(max[0], max[1], max[2])), turns);
    }
}
