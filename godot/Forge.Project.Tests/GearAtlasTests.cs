using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

/// <summary>A shape with several materials made one mesh with one picture, the picture of it for the bag, and the files a mesh file needs beside it.</summary>
[Trait("Area", "Items")]
public sealed class GearAtlasTests : IDisposable
{
    readonly TempFolder _root = new("forge-gear-atlas");

    public void Dispose() => _root.Dispose();

    static GearPaint Plain(double r, double g, double b, double rough = 0.5, double metal = 0) => new(null, (r, g, b), null, 0, rough, null, 0, metal);

    static GearPaint Painted(GearPicture picture) => new(picture, (1, 1, 1), null, 0, 0.5, null, 0, 0);

    /// <summary>A square in front of Link's hand with its picture's coordinates from 0 to <paramref name="times"/>, and a corner that no triangle has.</summary>
    static GearSurface Square(GearPaint paint, double at = 0, double times = 1)
    {
        WriteVertex Corner(double x, double z, double u, double v) => new(new Vec3(at + x, 0, z), new Vec3(0, 1, 0), new Vec3(1, 0, 0), new Vec2(u, v));
        return new GearSurface([Corner(0, 0, 0, times), Corner(1, 0, times, times), Corner(1, 1, times, 0), Corner(0, 1, 0, 0), Corner(50, 50, 40, 40)], [0, 1, 2, 0, 2, 3], paint);
    }

    /// <summary>A picture of four quarters: red, green, blue and white.</summary>
    static GearPicture Quarters(int side)
    {
        byte[] rgba = new byte[side * side * 4];
        for (int y = 0; y < side; y++)
            for (int x = 0; x < side; x++)
            {
                byte[] colour = (x < side / 2, y < side / 2) switch { (true, true) => [255, 0, 0, 255], (false, true) => [0, 255, 0, 255], (true, false) => [0, 0, 255, 255], _ => [255, 255, 255, 255] };
                colour.CopyTo(rgba, (y * side + x) * 4);
            }
        return new GearPicture(rgba, side, side);
    }

    static (byte R, byte G, byte B) Seen(byte[] png, Vec2 uv)
    {
        var (rgba, width, height) = PngImage.Decode(png);
        int at = (Math.Clamp((int)(uv.V * height), 0, height - 1) * width + Math.Clamp((int)(uv.U * width), 0, width - 1)) * 4;
        return (rgba[at], rgba[at + 1], rgba[at + 2]);
    }

    [Fact]
    public void ColoursOfSeveralMaterialsAreInOnePicture()
    {
        var (mesh, pictures) = GearAtlas.Make([Square(Plain(1, 0, 0)), Square(Plain(0, 0, 1, rough: 1, metal: 1), at: 2), Square(Plain(1, 0, 0), at: 4)]);
        // (the corner no triangle has is not in it, so it is no part of the size either)
        Assert.Equal((12, 6), (mesh.Vertices.Count, mesh.Triangles));
        Assert.Equal((0, 5, 1), (mesh.Min.X, mesh.Max.X, mesh.Max.Z));
        (byte, byte, byte) At(string picture, double x) => Seen(pictures[picture], mesh.Vertices.First(vertex => vertex.Position.X == x).Uv);
        Assert.Equal(((255, 0, 0), (0, 0, 255), (255, 0, 0)), (At(GearShape.Colour, 0), At(GearShape.Colour, 2), At(GearShape.Colour, 4)));
        Assert.Equal(((128, 128, 128), (255, 255, 255)), (At(GearShape.Rough, 0), At(GearShape.Rough, 2)));
        Assert.Equal(((0, 0, 0), (255, 255, 255)), (At(GearShape.Metal, 0), At(GearShape.Metal, 2)));
        // What is nowhere metal has no picture of that, and what is the same all over a small one.
        var one = GearAtlas.Make([Square(Plain(0.5, 0.5, 0.5))]).Pictures;
        Assert.Equal([GearShape.Colour, GearShape.Rough], one.Keys.Order());
        Assert.Equal((16, 16), PngImage.Decode(one[GearShape.Colour]) is var (_, width, height) ? (width, height) : default);
    }

    [Fact]
    public void APictureStaysAsItIsAndOneThatRepeatsIsLaidOutAsOftenAsItIsSeen()
    {
        var alone = GearAtlas.Make([Square(Painted(Quarters(64)))]);
        Assert.Equal(Quarters(64).Rgba, PngImage.Decode(alone.Pictures[GearShape.Colour]).Rgba);
        Assert.Equal(new Vec2(0, 1), alone.Mesh.Vertices[0].Uv);

        var (mesh, pictures) = GearAtlas.Make([Square(Painted(Quarters(64)), times: 3), Square(Plain(0, 0, 0), at: 2)]);
        Assert.All(mesh.Vertices, vertex => Assert.True(vertex.Uv is { U: >= 0 and <= 1, V: >= 0 and <= 1 }));
        var (low, high) = (mesh.Vertices[3].Uv, mesh.Vertices[1].Uv);
        // A sixth of the way is the middle of the first picture's first half, and a half on is where the second begins anew.
        (byte, byte, byte) Along(double across, double down) => Seen(pictures[GearShape.Colour], new Vec2(low.U + (high.U - low.U) * across, low.V + (high.V - low.V) * down));
        foreach (double turn in new[] { 0, 1 / 3.0, 2 / 3.0 })
            Assert.Equal(((255, 0, 0), (0, 255, 0), (0, 0, 255)), (Along(turn + 0.08, turn + 0.08), Along(turn + 0.25, turn + 0.08), Along(turn + 0.08, turn + 0.25)));
        // A colour over a picture is what Godot shows: light times light.
        var tinted = GearAtlas.Make([Square(Painted(Quarters(8)) with { Tint = (1, 0.5, 0) })]).Pictures[GearShape.Colour];
        Assert.Equal((255, 128, 0), Seen(tinted, new Vec2(0.9, 0.9)));
    }

    [Fact]
    public void PicturesThatAreTooMuchTogetherAreMadeSmallerAndThatIsSaid()
    {
        var said = new List<string>();
        var big = new GearPicture(new byte[1500 * 1500 * 4], 1500, 1500);
        var (_, pictures) = GearAtlas.Make([Square(Painted(big)), Square(Painted(Quarters(1500)), at: 2), Square(Painted(Quarters(1024)), at: 4)], said);
        var (_, width, height) = PngImage.Decode(pictures[GearShape.Colour]);
        Assert.True(width <= GearAtlas.MostSide && height <= GearAtlas.MostSide, $"{width} x {height}");
        Assert.Contains("of their size", Assert.Single(said));
    }

    [Fact]
    public void ThePictureForTheBagHasASoftBlackShadow()
    {
        int side = GearIcon.Side(GearKind.Shield), drawn = side * GearIcon.Times;
        byte[] rgba = new byte[drawn * drawn * 4];
        Assert.Null(GearIcon.Made(rgba, drawn, side));
        for (int y = drawn / 4; y < drawn * 3 / 4; y++)
            for (int x = drawn / 4; x < drawn * 3 / 4; x++) (rgba[(y * drawn + x) * 4], rgba[(y * drawn + x) * 4 + 3]) = (200, 255);
        var (icon, shadow) = GearIcon.Made(rgba, drawn, side)!.Value;
        var (seen, wide, high) = PngImage.Decode(icon);
        Assert.Equal((side, side, 200, 255, 0), (wide, high, seen[(side / 2 * side + side / 2) * 4], seen[(side / 2 * side + side / 2) * 4 + 3], seen[3]));
        var (dark, across, _) = PngImage.Decode(shadow);
        Assert.True(Enumerable.Range(0, dark.Length / 4).All(at => dark[at * 4] == 0 && dark[at * 4 + 1] == 0 && dark[at * 4 + 2] == 0));
        int row = across / 2 * across;
        Assert.Equal((0, 255), (dark[(row + 2) * 4 + 3], dark[(row + across / 2) * 4 + 3]));
        Assert.Contains(Enumerable.Range(0, across), x => dark[(row + x) * 4 + 3] is > 40 and < 215);

        string project = Path.Combine(_root.Path, "project");
        Directory.CreateDirectory(OwnItems.Disk(project, "Star", ""));
        Assert.Equal(GearIcon.File, GearIcon.Keep(project, "Star", (icon, shadow)));
        Assert.Null(OwnItemEdits.IconProblem(OwnItems.Disk(project, "Star", GearIcon.File)));
        Assert.Null(OwnItemEdits.IconProblem(OwnItems.Disk(project, "Star", OwnItemExport.ShadowOf(GearIcon.File))));
    }

    [Fact]
    public void AMeshFileComesWithWhatItNeeds()
    {
        string Write(string name, string text)
        {
            string file = Path.Combine(_root.Path, name);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, text);
            return file;
        }
        string gltf = Write("sword.gltf", """{"buffers":[{"uri":"sword.bin"},{"uri":"data:application/octet-stream;base64,AA=="}],"images":[{"uri":"pictures/the%20blade.png"},{"bufferView":1}]}""");
        Assert.Contains("needs sword.bin", Assert.Throws<InvalidOperationException>(() => MeshFiles.Beside(gltf)).Message);
        Write("sword.bin", "");
        Write("pictures/the blade.png", "");
        Assert.Equal(["sword.bin", "pictures/the blade.png"], MeshFiles.Beside(gltf));
        Assert.Contains("save it as .glb", Assert.Throws<InvalidOperationException>(() => MeshFiles.Beside(Write("far.gltf", """{"images":[{"uri":"../far.png"}]}"""))).Message);
        Write("sword.mtl", "newmtl a\nmap_Kd pictures/the blade.png\nmap_Bump -bm 0.3 lost.png\n");
        Assert.Equal(["sword.mtl", "pictures/the blade.png"], MeshFiles.Beside(Write("sword.obj", "mtllib sword.mtl\nv 0 0 0\n")));
        Assert.Empty(MeshFiles.Beside(Write("plain.obj", "mtllib gone.mtl\nv 0 0 0\n")));
        Assert.Empty(MeshFiles.Beside(Write("whole.glb", "")));
    }
}
