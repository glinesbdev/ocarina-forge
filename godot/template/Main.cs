using System.Text.Json;
using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// Shell for a generated project. <c>--generate</c> writes the scenes, <c>--check</c> loads them,
/// and <c>--benchmark</c> flies field-loop-160m. Play in the editor to fly the map.
/// </summary>
public partial class Main : Node3D
{
    Camera3D _camera = null!;
    Label _stats = null!;
    Vector2 _look;
    bool _fly = true;
    bool _open;
    bool _benchmark;
    string _benchmarkOut = "";
    int _instances;
    int _meshes;
    long _geometryBytes;
    long _bc7Bytes;
    ManifestSummary? _summary;
    readonly FieldFlight _flight = new();
    readonly List<Dictionary<string, double?>> _samples = new();
    int _warmup;
    string _status = "No map yet.";

    public override void _Ready()
    {
        _camera = GetNode<Camera3D>("Camera");
        _stats = GetNode<Label>("Overlay/Stats");
        RenderingServer.ViewportSetMeasureRenderTime(GetViewport().GetViewportRid(), true);
        var args = Parse(OS.GetCmdlineUserArgs());
        if (args.ContainsKey("generate"))
        {
            GetTree().Quit(ProjectEmitter.Generate());
            return;
        }
        if (args.ContainsKey("import-text"))
        {
            GetTree().Quit(ProjectEmitter.ImportText());
            return;
        }
        if (args.ContainsKey("import-events"))
        {
            GetTree().Quit(ProjectEmitter.ImportEvents());
            return;
        }
        if (args.TryGetValue("import-actor", out string? actor))
        {
            // The same steps as the Game Library's Actors: search, select, import.
            var dock = new AssetLibraryDock();
            AddChild(dock);
            dock.ListActors(actor);
            GD.Print($"library {dock.Count.Text}");
            for (int i = 0; i < dock.Results.ItemCount; i++)
                if (dock.Results.GetItemMetadata(i).AsString() == actor) dock.Results.Select(i);
            string? scene = dock.ImportChosen();
            GD.Print($"library {dock.Status.Text}");
            if (dock.Warning.Visible) GD.Print($"library {dock.Warning.Text}");
            GetTree().Quit(scene is null ? 1 : 0);
            return;
        }
        if (args.TryGetValue("new-prop", out string? mesh))
        {
            // The same step as the Game Library's "New prop from your mesh…".
            try
            {
                var (id, said) = PropMaker.Make(ProjectSettings.GlobalizePath("res://"), mesh, null);
                GD.Print($"prop {id}: {said}");
                GetTree().Quit(0);
            }
            catch (Exception ex)
            {
                GD.PushError(ex.Message);
                GetTree().Quit(1);
            }
            return;
        }
        if (args.TryGetValue("place-prefab", out string? prefab))
        {
            try
            {
                var numbers = args.GetValueOrDefault("at", "0,0,0").Split(',')
                    .Select(text => float.Parse(text, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
                if (numbers.Length != 3 || !args.TryGetValue("map", out string? into))
                    throw new InvalidOperationException("Use --place-prefab <name> --map <scene> --at <x,y,z>.");
                string report = PrefabPlacer.PlaceInScene(ProjectSettings.GlobalizePath("res://"), into, prefab,
                    new Vector3(numbers[0], numbers[1], numbers[2]), !args.ContainsKey("drop-conditions"),
                    args.ContainsKey("indoor-areas"), args.GetValueOrDefault("age", ""));
                GD.Print($"prefab {report}");
                GetTree().Quit(0);
            }
            catch (Exception ex)
            {
                GD.PushError(ex.ToString());
                GetTree().Quit(1);
            }
            return;
        }
        if (args.TryGetValue("prefabs-in", out string? holder))
        {
            // Lists the prefabs placed in a scene: name, recipe, position, and parts.
            var scene = ResourceLoader.Load<PackedScene>(holder, cacheMode: ResourceLoader.CacheMode.Ignore);
            if (scene is null)
            {
                GD.PushError($"{holder} could not be loaded.");
                GetTree().Quit(1);
                return;
            }
            var root = scene.Instantiate(PackedScene.GenEditState.Main);
            foreach (var node in PlacedPrefabs.In(root))
                GD.Print($"prefabs-in {node.Name} {node.GetMeta(PrefabPlacer.NameMeta)} "
                    + $"{(node as Node3D)?.Position.ToString() ?? "-"} parts "
                    + node.GetChildren().Sum(branch => branch.GetChildCount()));
            root.Free();
            GetTree().Quit(0);
            return;
        }
        if (args.TryGetValue("play-event", out string? play))
        {
            var parts = play.Split(':', 2);
            var answers = args.GetValueOrDefault("answers", "").Split(',', StringSplitOptions.RemoveEmptyEntries)
                .Select(int.Parse);
            GetTree().Quit(OcarinaForge.Events.TranscriptPlayer.Play(parts[0], parts.Length > 1 ? parts[1] : "",
                answers, args.GetValueOrDefault("locale", "en_US")));
            return;
        }
        if (args.TryGetValue("edit-data", out string? data))
        {
            GD.Print(OcarinaPlugin.EditData(ProjectSettings.GlobalizePath("res://"), data));
            GetTree().Quit();
            return;
        }
        if (args.TryGetValue("export-longshot", out string? output))
        {
            // (once the window is ready for more: the mod's screens are laid out in it)
            Callable.From(() => ExportLongshot(output, args)).CallDeferred();
            return;
        }
        if (args.ContainsKey("check"))
        {
            GetTree().Quit(ProjectEmitter.Check());
            return;
        }
        if (args.ContainsKey("probe-save"))
        {
            GetTree().Quit(ProjectEmitter.Probe(false));
            return;
        }
        if (args.ContainsKey("probe-load"))
        {
            GetTree().Quit(ProjectEmitter.Probe(true));
            return;
        }
        string projectDir = ProjectSettings.GlobalizePath("res://");
        var request = File.Exists(ProjectPaths.Disk(projectDir, ProjectPaths.Request))
            ? ManifestStore.LoadRequest(projectDir) : null;
        if (request?.ModelsOnly == true)
        {
            _stats.Text = "Ocarina Forge model catalog\nOpen a scene under models/ in the FileSystem dock.";
            if (DisplayServer.GetName() == "headless") GetTree().Quit();
            return;
        }
        _benchmark = args.ContainsKey("benchmark");
        _benchmarkOut = args.GetValueOrDefault("benchmark-out") ?? "";
        string mapPath = MapPaths.ForBanc(request?.Banc ?? FieldLoader.DefaultBanc).Scene;
        if (!ResourceLoader.Exists(mapPath) && request?.Banc == FieldLoader.DefaultBanc)
            mapPath = ProjectPaths.LegacyMapScene;
        if (ResourceLoader.Exists(mapPath)) OpenMap(mapPath);
        else _status = "No map yet. Run ocarina-forge-godot new, or Reimport in the Ocarina Forge dock.";
        if (DisplayServer.GetName() == "headless" && !_benchmark)
        {
            GD.Print(_open ? "project ready" : "project has no map");
            GetTree().Quit(_open ? 0 : 2);
        }
    }

    void ExportLongshot(string output, Dictionary<string, string> args)
    {
        string project = ProjectSettings.GlobalizePath("res://");
        try
        {
            var result = LongshotExport.Export(project, output,
                args.GetValueOrDefault("mod-id") ?? ExportOptions.ModId(project),
                args.ContainsKey("remove-actors") ? true : null,
                args.ContainsKey("keep-collision") ? false : null,
                args.ContainsKey("patches-only") ? false : null,
                args.ContainsKey("copy-collision") ? true : null);
            foreach (string warning in result.Warnings) GD.PushWarning(warning);
            GD.Print($"exported {result.Changes} placement changes across {result.Banks} banks");
            GD.Print($"exported {result.TextLines} text lines in {result.Languages} languages");
            GD.Print($"exported {result.ModFiles} files from the mod folder");
            if (result.Wrote) GD.Print($"wrote {result.Output}");
            if (result.Files is { } files) GD.Print(files.ToString());
            GetTree().Quit(0);
        }
        catch (Exception ex)
        {
            GD.PushError(ex.ToString());
            GetTree().Quit(1);
        }
    }

    public override void _ExitTree()
    {
        // C# lets go of what is no longer used whenever it likes, and once Godot has closed that crashes: an export that
        // had written everything then ended as a failure. Forge's plugin does the same as the editor closes.
        GC.Collect();
        GC.WaitForPendingFinalizers();
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!_fly || _benchmark || !_open) return;
        if (@event is InputEventMouseMotion motion && Input.MouseMode == Input.MouseModeEnum.Captured)
        {
            _look.X -= motion.Relative.X * 0.003f;
            _look.Y = Mathf.Clamp(_look.Y - motion.Relative.Y * 0.003f, -1.4f, 1.4f);
            var basis = Basis.Identity;
            basis = basis.Rotated(Vector3.Up, _look.X).Rotated(basis.Rotated(Vector3.Up, _look.X) * Vector3.Right, _look.Y);
            _camera.Basis = basis;
        }
        else if (@event is InputEventMouseButton button && button.Pressed && button.ButtonIndex == MouseButton.Right)
            Input.MouseMode = Input.MouseMode == Input.MouseModeEnum.Captured ? Input.MouseModeEnum.Visible : Input.MouseModeEnum.Captured;
        else if (@event is InputEventKey key && key.Pressed && key.Keycode == Key.Escape)
            Input.MouseMode = Input.MouseModeEnum.Visible;
    }

    public override void _Process(double delta)
    {
        if (!_open) return;
        if (_fly && !_benchmark)
        {
            var wish = Vector3.Zero;
            if (Input.IsKeyPressed(Key.W)) wish -= _camera.Basis.Z;
            if (Input.IsKeyPressed(Key.S)) wish += _camera.Basis.Z;
            if (Input.IsKeyPressed(Key.A)) wish -= _camera.Basis.X;
            if (Input.IsKeyPressed(Key.D)) wish += _camera.Basis.X;
            if (Input.IsKeyPressed(Key.E) || Input.IsKeyPressed(Key.Space)) wish += Vector3.Up;
            if (Input.IsKeyPressed(Key.Q)) wish -= Vector3.Up;
            float speed = Input.IsKeyPressed(Key.Shift) ? 180f : 40f;
            if (wish.LengthSquared() > 0) _camera.Position += wish.Normalized() * speed * (float)delta;
        }
        if (_benchmark)
        {
            if (_warmup < 30) _warmup++;
            else if (!_flight.Done)
            {
                var pose = _flight.Sample(FieldFlight.FrameDt);
                _camera.Position = new Vector3((float)pose.X, (float)pose.Y, (float)pose.Z);
                _camera.LookAt(new Vector3((float)pose.LookX, (float)pose.LookY, (float)pose.LookZ), Vector3.Up);
                _samples.Add(Sample());
            }
            else
            {
                WriteBenchmark();
                GetTree().Quit();
                return;
            }
        }
        Paint();
    }

    void OpenMap(string mapPath)
    {
        var map = ResourceLoader.Load<PackedScene>(mapPath).Instantiate<Node3D>();
        map.Name = "Field";
        AddChild(map);
        _open = true;
        _status = $"Opened {mapPath}.";
        _meshes = CountMeshes(map);
        _instances = ProjectEmitter.CountActorPlacements(map.GetNodeOrNull("Actors"));
        var manifest = ManifestStore.Load(ProjectSettings.GlobalizePath("res://"));
        _summary = manifest?.Summary;
        _geometryBytes = _summary?.GeometryBytes ?? 0;
        _bc7Bytes = _summary?.Bc7Bytes ?? 0;
        _camera.Position = new Vector3(0, 190, 0);
        _camera.LookAt(new Vector3(0, 150, -48), Vector3.Up);
        GD.Print($"field actors {_instances} meshes {_meshes}");
    }

    Dictionary<string, double?> Sample()
    {
        var rid = GetViewport().GetViewportRid();
        double cpu = RenderingServer.ViewportGetMeasuredRenderTimeCpu(rid) + RenderingServer.GetFrameSetupTimeCpu();
        double gpu = RenderingServer.ViewportGetMeasuredRenderTimeGpu(rid);
        double draws = RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalDrawCallsInFrame);
        double objects = RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalObjectsInFrame);
        return new Dictionary<string, double?>
        {
            ["cpuMs"] = cpu,
            ["gpuMs"] = gpu > 0 ? gpu : null,
            ["draws"] = draws,
            ["batches"] = draws,
            ["objects"] = objects,
            ["geomBytes"] = _geometryBytes,
            ["bc7Bytes"] = _bc7Bytes,
        };
    }

    void WriteBenchmark()
    {
        var summary = BenchmarkSummary.Summarize(_samples);
        var result = new Dictionary<string, object?>
        {
            ["version"] = 1,
            ["scene"] = FieldFlight.Scene,
            ["path"] = FieldFlight.PathName,
            ["renderer"] = "Godot 4.7.2 .NET",
            ["settled"] = true,
            ["frames"] = _samples.Count,
            ["summary"] = summary,
            ["geomBytes"] = _geometryBytes,
            ["bc7Bytes"] = _bc7Bytes,
            ["instances"] = _instances,
            ["load"] = _summary is null ? null : new Dictionary<string, object?>
            {
                ["actorsLoaded"] = _summary.ActorsLoaded,
                ["actorsMissing"] = _summary.ActorsMissing,
                ["actorsSkipped"] = _summary.ActorsSkipped,
                ["texturesOk"] = _summary.TexturesOk,
                ["texturesFailed"] = _summary.TexturesFailed,
                ["texturesMissing"] = _summary.TexturesMissing,
                ["materialsUnbound"] = _summary.MaterialsUnbound,
                ["shapesFailed"] = _summary.ShapesFailed,
                ["shapesOmitted"] = _summary.ShapesOmitted,
            },
            ["note"] = "Uses the field-loop-160m camera path with a 1/60 s step. The scene is the selected generated map. cpuMs is Godot's measured render CPU plus frame setup. gpuMs is present when the renderer reports it.",
        };
        string json = JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true });
        string path = _benchmarkOut.Length > 0 ? _benchmarkOut : Path.Combine(Directory.GetCurrentDirectory(), "field-loop-160m.json");
        File.WriteAllText(path, json);
        GD.Print(json);
        GD.Print("wrote " + path);
    }

    void Paint()
    {
        var rid = GetViewport().GetViewportRid();
        double cpu = RenderingServer.ViewportGetMeasuredRenderTimeCpu(rid) + RenderingServer.GetFrameSetupTimeCpu();
        double gpu = RenderingServer.ViewportGetMeasuredRenderTimeGpu(rid);
        double draws = RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalDrawCallsInFrame);
        double objects = RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalObjectsInFrame);
        double vram = RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.VideoMemUsed);
        double frame = 1000.0 / Math.Max(1, Engine.GetFramesPerSecond());
        _stats.Text =
            $"Ocarina Forge  Godot 4.7.2\n{_status}\n" +
            $"frame {frame:0.00} ms   cpu {cpu:0.00} ms   gpu {(gpu > 0 ? $"{gpu:0.00} ms" : "n/a")}\n" +
            $"draws {draws}   objects {objects}   instances {_instances}   meshes {_meshes}\n" +
            $"vram {vram / (1024.0 * 1024):0} MB\n" +
            $"geometry {_geometryBytes / (1024.0 * 1024):0.0} MB   bc7 {_bc7Bytes / (1024.0 * 1024):0.0} MB\n" +
            "Right mouse look, WASD fly, Q/E vertical, Shift faster, Esc release mouse";
    }

    static int CountMeshes(Node node)
    {
        int count = node is MeshInstance3D ? 1 : 0;
        foreach (var child in node.GetChildren()) count += CountMeshes(child);
        return count;
    }

    static Dictionary<string, string> Parse(string[] args)
    {
        var found = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < args.Length; i++)
        {
            string arg = args[i];
            if (!arg.StartsWith("--", StringComparison.Ordinal)) continue;
            string name = arg[2..];
            if (i + 1 < args.Length && !args[i + 1].StartsWith("--", StringComparison.Ordinal))
                found[name] = args[++i];
            else found[name] = "";
        }
        return found;
    }
}
