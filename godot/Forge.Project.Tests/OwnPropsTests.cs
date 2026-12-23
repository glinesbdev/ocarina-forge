using System.Diagnostics;
using System.Text.Json;
using OcarinaForge.Cli;
using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

public sealed class OwnPropsTests : IDisposable
{
    const string Box = "v -1 0 -0.5\nv 1 0 -0.5\nv 1 1 -0.5\nv -1 1 -0.5\nv -1 0 0.5\nv 1 0 0.5\nv 1 1 0.5\nv -1 1 0.5\n"
        + "f 5 6 7 8\nf 2 1 4 3\nf 1 5 8 4\nf 6 2 3 7\nf 8 7 3 4\nf 1 2 6 5\n";

    readonly string _root = Path.Combine(Path.GetTempPath(), "forge-props-" + Guid.NewGuid().ToString("N"));

    public OwnPropsTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    static byte[] Mesh => StaticMesh.Write(ObjMesh.Read(Box));

    string Png(string name)
    {
        string file = Path.Combine(_root, name);
        File.WriteAllBytes(file, PngImage.Plain(120, 80, 40));
        return file;
    }

    [Theory]
    [InlineData("picnic table", "PicnicTable")]
    [InlineData("3 crates", "Prop3Crates")]
    [InlineData("été", "T")]
    [InlineData("a very long name for one small object", "AVeryLongNameForOneSmall")]
    public void MakesAnIdLongshotTakes(string name, string id)
    {
        Assert.Equal(id, OwnProps.NewId(_root, name));
        Assert.True(OwnProps.ValidId(id));
        Directory.CreateDirectory(Path.Combine(_root, OwnProps.Folder, id));
        string next = OwnProps.NewId(_root, name);
        Assert.NotEqual(id, next);
        Assert.EndsWith("2", next);
        Assert.True(OwnProps.ValidId(next));
    }

    [Theory]
    [InlineData("res://props/Table/Table.tscn", "Table")]
    [InlineData("res://props/Table/Chair.tscn", null)]
    [InlineData("res://props/a_b/a_b.tscn", null)]
    [InlineData("res://models/Table/Table.tscn", null)]
    public void KnowsAPropByItsScene(string scene, string? id) => Assert.Equal(id, OwnProps.IdOf(scene));

    [Fact]
    public void DeclaresEachPropWithItsPicturesAndBox()
    {
        OwnProps.Set(_root, "Table", Mesh, Png("wood.png"));
        OwnProps.SetPicture(_root, "Table", "normal", Png("bumps.png"));
        OwnProps.SetCollision(_root, "Table", true, "Stone");
        OwnProps.Set(_root, "Banner", Mesh, null);
        OwnProps.SetCollision(_root, "Banner", false, "Cloth");

        var warnings = new List<string>();
        var (files, props) = OwnProps.Collect(_root, warnings);

        Assert.Empty(warnings);
        // A prop with no picture gets a plain one, which Longshot asks for.
        Assert.Equal(["props/Banner/basecolor.png", "props/Banner/mesh.lsmesh", "props/Table/basecolor.png",
            "props/Table/mesh.lsmesh", "props/Table/normal.png"], files.Select(file => file.Path).Order(StringComparer.Ordinal));
        string module = OwnProps.Module(props);
        Assert.Contains("prop({ id: \"Table\", mesh: \"props/Table/mesh.lsmesh\", textures: { basecolor: \"props/Table/basecolor.png\", "
            + "normal: \"props/Table/normal.png\" }, collision: \"box\", material: \"Stone\" });", module);
        // Longshot refuses a material on a prop with no collision.
        Assert.Contains("textures: { basecolor: \"props/Banner/basecolor.png\" }, collision: \"none\" });", module);
        Assert.Equal("", OwnProps.Module([]));
    }

    [Fact]
    public void AnotherMeshWithItsPictureDropsTheOldMaps()
    {
        OwnProps.Set(_root, "Table", Mesh, Png("wood.png"));
        OwnProps.SetPicture(_root, "Table", "normal", Png("bumps.png"));
        OwnProps.SetCollision(_root, "Table", true, "Metal");
        OwnProps.Set(_root, "Table", Mesh, null);
        Assert.Equal(["basecolor", "normal"], OwnProps.Read(_root, "Table").Pictures);
        OwnProps.Set(_root, "Table", Mesh, Png("other.png"));
        var prop = OwnProps.Read(_root, "Table");
        Assert.Equal(["basecolor"], prop.Pictures);
        Assert.Equal("Metal", prop.Material);
    }

    [Fact]
    public void LeavesOutAPropItCannotUseAndSaysSo()
    {
        OwnProps.Set(_root, "Table", Mesh, null);
        File.WriteAllText(OwnProps.Disk(_root, "Table", "basecolor.png"), "a picture");
        OwnProps.Set(_root, "Chair", Mesh, null);
        File.WriteAllText(OwnProps.Disk(_root, "Chair", OwnProps.File), "{ \"material\": \"Cheese\" }");
        var warnings = new List<string>();
        var (files, props) = OwnProps.Collect(_root, warnings);
        Assert.Empty(files);
        Assert.Empty(props);
        Assert.Contains(warnings, warning => warning.Contains("Table") && warning.Contains("not a PNG"));
        Assert.Contains(warnings, warning => warning.Contains("Chair") && warning.Contains("Cheese"));
        Assert.Throws<InvalidOperationException>(() => OwnProps.SetPicture(_root, "Table", "basecolor", Path.Combine(_root, "none.png")));
        Assert.Throws<InvalidOperationException>(() => OwnProps.Set(_root, "a table", Mesh, null));
    }

    /// <summary>A scene of the test's own: whether a prop placed before its picture was chosen shows it.</summary>
    const string PropCheck = """
        using Godot;
        using OcarinaForge.Generated;
        using OcarinaForge.Project;

        public partial class PropCheck : Node
        {
            public override void _Ready()
            {
                string project = ProjectSettings.GlobalizePath("res://");
                var placed = GD.Load<PackedScene>(OwnProps.Scene("PicnicTable2")).Instantiate();
                AddChild(placed);
                bool Painted() => ((StandardMaterial3D)placed.GetNode<MeshInstance3D>("Mesh").Mesh.SurfaceGetMaterial(0)).AlbedoTexture is not null;
                bool before = Painted();
                OwnProps.SetPicture(project, "PicnicTable2", "basecolor", OS.GetCmdlineUserArgs()[0]);
                PropMaker.WriteScene(project, "PicnicTable2");
                bool chosen = Painted();
                OwnProps.SetPicture(project, "PicnicTable2", "basecolor", null);
                PropMaker.WriteScene(project, "PicnicTable2");
                GD.Print($"placed prop: {before} {chosen} {Painted()}");
                GetTree().Quit();
            }
        }
        """;

    [Fact]
    public async Task HeadlessMakesAPropAndExportsItWhereItStands()
    {
        string? godot = Environment.GetEnvironmentVariable("GODOT") ?? Environment.GetEnvironmentVariable("GODOT_BIN");
        if (string.IsNullOrEmpty(godot) || !File.Exists(godot))
        {
            if (Environment.GetEnvironmentVariable("REQUIRE_GODOT") == "1") Assert.Fail("Set GODOT to Godot .NET.");
            return;
        }
        string dump = SyntheticDump.Write(Path.Combine(_root, "dump")), project = Path.Combine(_root, "project");
        string map = FieldLoader.DefaultBanc[..^3], template = ProjectScaffold.FindTemplate(null);
        var log = new System.Collections.Concurrent.ConcurrentQueue<string>();
        void Build() => Assert.True(Generator.BuildSelected(dump, project, [map], godot, template, log.Enqueue) == 0,
            string.Join(Environment.NewLine, log));
        async Task<(int Code, string Output)> Godot(params string[] arguments)
        {
            var start = new ProcessStartInfo(godot) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (string argument in new[] { "--headless", "--path", project }
                .Concat(arguments[0].StartsWith("res://") ? [] : new[] { "--" }).Concat(arguments)) start.ArgumentList.Add(argument);
            using var process = Process.Start(start)!;
            var streams = await Task.WhenAll(process.StandardOutput.ReadToEndAsync(), process.StandardError.ReadToEndAsync());
            await process.WaitForExitAsync();
            return (process.ExitCode, string.Concat(streams));
        }

        Build();
        string obj = Path.Combine(_root, "picnic table.obj");
        File.WriteAllText(obj, Box);
        var made = await Godot("--new-prop", obj);
        Assert.True(made.Code == 0, made.Output);
        Assert.Contains("prop PicnicTable: 12 triangles, 2 m wide, 1 m high, 1 m deep.", made.Output);
        Assert.True(File.Exists(OwnProps.Disk(project, "PicnicTable", "PicnicTable.tscn")));
        Assert.Equal(0, (await Godot("--new-prop", obj)).Code);
        Assert.Equal(["PicnicTable", "PicnicTable2"], OwnProps.Ids(project));

        // Another build leaves the author's props alone.
        File.WriteAllText(Path.Combine(project, "PropCheck.cs"), PropCheck);
        File.WriteAllText(Path.Combine(project, "PropCheck.tscn"), "[gd_scene format=3]\n\n"
            + "[ext_resource type=\"Script\" path=\"res://PropCheck.cs\" id=\"1\"]\n\n"
            + "[node name=\"PropCheck\" type=\"Node\"]\nscript = ExtResource(\"1\")\n");
        Build();
        Assert.Equal(["PicnicTable", "PicnicTable2"], OwnProps.Ids(project));
        Assert.True(File.Exists(OwnProps.Disk(project, "PicnicTable", "PicnicTable.tscn")));

        // A prop that already stands in an open map shows a picture as soon as it is chosen, and loses it when it is removed.
        string png = Path.Combine(_root, "red.png");
        File.WriteAllBytes(png, PngImage.Plain(255, 0, 0));
        var shown = await Godot("res://PropCheck.tscn", "--", png);
        Assert.Contains("placed prop: False True False", shown.Output);

        string scene = ProjectPaths.Disk(project, MapPaths.ForBanc(map).Scene);
        var lines = File.ReadAllLines(scene).ToList();
        lines.Insert(1, "\n[ext_resource type=\"PackedScene\" path=\"res://props/PicnicTable/PicnicTable.tscn\" id=\"table\"]");
        foreach (var (name, basis) in new[] { ("Copy", "2, 0, 0, 0, 1, 0, 0, 0, 1"), ("One_4000000000000abc", "2, 0, 0, 0, 2, 0, 0, 0, 2") })
        {
            lines.Add($"\n[node name=\"{name}\" parent=\"Actors\" instance=ExtResource(\"table\")]");
            lines.Add($"transform = Transform3D({basis}, 5, 6, 7)");
            lines.Add("metadata/ocarina_new_hash = \"4000000000000abc\"");
        }
        File.WriteAllLines(scene, lines);

        string mods = Path.Combine(_root, "mods");
        var export = await Godot("--export-longshot", mods, "--mod-id", "local/props");
        Assert.True(export.Code == 0, export.Output);
        Assert.Contains("scaled unevenly", export.Output);
        string mod = Path.Combine(mods, "props"), game = OwnProps.GameName("local/props", "PicnicTable");
        string module = File.ReadAllText(Path.Combine(mod, "src", "forge-content.ts"));
        Assert.Contains("prop({ id: \"PicnicTable\"", module);
        // Only what a map holds is in the mod.
        Assert.DoesNotContain("PicnicTable2", module);
        Assert.False(Directory.Exists(Path.Combine(mod, "props", "PicnicTable2")));
        Assert.Equal(File.ReadAllBytes(OwnProps.Disk(project, "PicnicTable", OwnProps.MeshFile)),
            File.ReadAllBytes(Path.Combine(mod, "props", "PicnicTable", OwnProps.MeshFile)));
        Assert.True(File.Exists(Path.Combine(mod, "props", "PicnicTable", "basecolor.png")));
        var added = new List<JsonElement>();
        foreach (string file in Directory.GetFiles(Path.Combine(mod, "patches", "Banc"), "*.json", SearchOption.AllDirectories))
        {
            using var patch = JsonDocument.Parse(File.ReadAllBytes(file));
            added.AddRange(patch.RootElement.GetProperty("placements").EnumerateArray().Select(item => item.Clone())
                .Where(item => item.GetProperty("value").GetProperty("Gyaml").GetString() == game));
        }
        Assert.Equal(2, added.Count);
        Assert.Equal(2, added.Select(item => item.GetProperty("hash").GetString()).Distinct().Count());
        var one = Assert.Single(added, item => item.GetProperty("hash").GetString()!.EndsWith("4000000000000abc")).GetProperty("value");
        Assert.Equal(new[] { 2f, 2f, 2f }, one.GetProperty("Scale").EnumerateArray().Select(value => value.GetSingle()));
        Assert.Equal(new[] { 5f, 6f, 7f }, one.GetProperty("Translate").EnumerateArray().Select(value => value.GetSingle()));

        // A prop whose files are broken is left out with its placements, not placed by a name the game lacks.
        File.WriteAllText(OwnProps.Disk(project, "PicnicTable", OwnProps.MeshFile), "broken");
        string broken = Path.Combine(_root, "broken", "mods");
        var second = await Godot("--export-longshot", broken, "--mod-id", "local/props");
        Assert.True(second.Code == 0, second.Output);
        Assert.Contains("Your prop PicnicTable is left out", second.Output);
        Assert.Contains("is not in the mod", second.Output);
        Assert.DoesNotContain(Directory.Exists(broken) ? Directory.GetFiles(broken, "*", SearchOption.AllDirectories) : [],
            file => File.ReadAllText(file).Contains(game));
    }
}
