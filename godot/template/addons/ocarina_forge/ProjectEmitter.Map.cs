using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;
using System.Text;

namespace OcarinaForge.Generated;

public static partial class ProjectEmitter
{
    static void WriteMap(ProjectJob job, DumpFolder dump)
    {
        var paths = job.Map.Paths;
        var map = new Node3D { Name = paths.Name };
        map.SetMeta("ocarina_age", paths.Age);
        map.SetMeta("ocarina_banc", job.Banc);
        var terrain = job.Field.Terrain;
        if (job.Map.GroundBakeSources.Length > 0)
        {
            var ground = BakedFieldHeightMap.Read(dump, job.Map.GroundBakeSources);
            WriteGroundHeightMap(ground, job.Banc, paths);
            terrain = job.Field.TerrainWithBakedGround(ground);
            map.SetMeta("ocarina_ground_height", paths.GroundHeightMap);
            int tiles = job.Map.GroundBakeSources.Count(source => source.Length > 0);
            GD.Print($"generate baked ground height from {tiles}/{job.Map.GroundBakeSources.Length} tiles");
            if (terrain is not null && job.Map.HasTerrain)
                GD.Print($"generate ground terrain mesh {terrain.Indices.Count / 3} triangles");
        }
        var environment = AddRig(map);
        var terrainResources = job.Map.HasTerrain && terrain is not null ? AddTerrain(map, job.Field, terrain, paths) : null;
        bool hasNavigation = job.Map.NavigationSources.Count > 0;
        Own(map);
        using var scene = new PackedScene();
        try
        {
            WriteActorPlacements(job, dump);
            if (hasNavigation) WriteNavigation(dump, job.Map.NavigationSources, paths);
            if (job.Field.Foliage is { } foliage) WriteFoliage(foliage, job.Field.Report, paths);
            if (scene.Pack(map) != Error.Ok) throw new InvalidOperationException($"could not pack {paths.Scene}");
            WriteMapScene(scene, hasNavigation, job.Field.Foliage is not null, paths);
        }
        finally
        {
            map.Free();
            GC.KeepAlive(terrainResources);
            GC.KeepAlive(environment);
        }
    }

    /// <summary>
    /// The leaves of the map's trees, its small plants and its wheat in a scene of their own: one <see cref="MultiMesh"/> for each kind of clump in
    /// each square of the map. They are drawn only, and an export does not read them.
    /// </summary>
    static void WriteFoliage(ImportedFoliage foliage, LoadReport report, MapPaths paths)
    {
        var root = new Node3D { Name = "Foliage" };
        var textures = new Dictionary<string, Texture2D?>(StringComparer.OrdinalIgnoreCase);
        var materials = new Dictionary<(string Texture, string Alpha), StandardMaterial3D>();
        int clumps = 0;
        foreach (var kind in foliage.Species)
        {
            var holder = new Node3D { Name = ProjectPaths.Safe(kind.Name) };
            root.AddChild(holder);
            clumps += kind.Instances.Count;
            var meshes = kind.Parts.Select(part =>
            {
                var mesh = MakeMesh(part, reverseWinding: true);
                mesh.SurfaceSetMaterial(0, FoliageMaterial(part));
                return (part.Name, Mesh: mesh);
            }).ToList();
            foreach (var (cell, instances) in kind.Cells())
            foreach (var (part, mesh) in meshes)
            {
                var multi = new MultiMesh
                {
                    TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                    Mesh = mesh,
                    InstanceCount = instances.Count,
                };
                // Headless Godot has no renderer and forgets SetInstanceTransform; it does keep a whole buffer.
                var buffer = InstanceBuffer(instances);
                multi.Buffer = buffer;
                if (!multi.Buffer.AsSpan().SequenceEqual(buffer))
                    throw new InvalidOperationException($"Godot did not keep the places of the {kind.Name} leaves");
                holder.AddChild(new MultiMeshInstance3D
                {
                    Name = $"{part}_{cell.X}_{cell.Z}",
                    Multimesh = multi,
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                });
            }
        }
        Own(root);
        using var scene = new PackedScene();
        try
        {
            if (scene.Pack(root) != Error.Ok) throw new InvalidOperationException($"could not pack {paths.Foliage}");
            Save(scene, paths.Foliage, ResourceSaver.SaverFlags.Compress);
        }
        finally
        {
            root.Free();
        }
        GD.Print($"generate foliage {foliage.Species.Count} kinds {clumps} clumps");

        StandardMaterial3D FoliageMaterial(ImportedPart part)
        {
            if (materials.TryGetValue((part.Texture, part.Alpha), out var made)) return made;
            var material = new StandardMaterial3D
            {
                Roughness = 0.85f,
                CullMode = part.DoubleSided ? BaseMaterial3D.CullModeEnum.Disabled : BaseMaterial3D.CullModeEnum.Back,
            };
            if (!textures.TryGetValue(part.Texture, out var texture))
                textures[part.Texture] = texture = foliage.Textures.TryGetValue(part.Texture, out var image)
                    ? FoliageTexture(image, report) : null;
            material.AlbedoTexture = texture;
            if (texture is null)
            {
                var (r, g, b) = FlatColour.For(part.Material, part.Texture);
                material.AlbedoColor = new Color(r, g, b);
            }
            else if (part.Alpha == "mask")
            {
                material.Transparency = BaseMaterial3D.TransparencyEnum.AlphaScissor;
                material.AlphaScissorThreshold = (float)part.Cutoff;
            }
            if (FoliageLeaves.LetsLightThrough(part))
            {
                // Without it, one that faces away from the sun is black.
                material.BacklightEnabled = true;
                material.Backlight = new Color(FoliageLeaves.Backlight, FoliageLeaves.Backlight, FoliageLeaves.Backlight);
            }
            materials.Add((part.Texture, part.Alpha), material);
            return material;
        }
    }

    /// <summary>A leaf's or flower's picture with smaller levels, which its layer does not come with. It is at most 256 pixels a side.</summary>
    static ImageTexture? FoliageTexture(CompressedTexture image, LoadReport report)
    {
        using var picture = Picture(image, report);
        if (picture is null || picture.IsCompressed() && picture.Decompress() != Error.Ok) return null;
        picture.Convert(Image.Format.Rgba8);
        picture.GenerateMipmaps();
        return ImageTexture.CreateFromImage(picture);
    }

    /// <summary>The instances as a <see cref="MultiMesh"/> buffer: three rows of the basis, each ending in the origin.</summary>
    static float[] InstanceBuffer(IReadOnlyList<FoliageInstance> instances)
    {
        var buffer = new float[instances.Count * 12];
        for (int i = 0; i < instances.Count; i++)
        {
            var place = ToTransform(instances[i]);
            for (int row = 0; row < 3; row++)
            {
                for (int column = 0; column < 3; column++)
                    buffer[i * 12 + row * 4 + column] = place.Basis[column][row];
                buffer[i * 12 + row * 4 + 3] = place.Origin[row];
            }
        }
        return buffer;
    }

    static Transform3D ToTransform(FoliageInstance one)
    {
        var x = new Vector3((float)one.X.X, (float)one.X.Y, (float)one.X.Z);
        var y = new Vector3((float)one.Y.X, (float)one.Y.Y, (float)one.Y.Z);
        float scale = (float)one.Scale;
        return new Transform3D(new Basis(x * scale, y * scale, x.Cross(y) * scale),
            new Vector3((float)one.Position.X, (float)one.Position.Y, (float)one.Position.Z));
    }

    static void WriteNavigation(DumpFolder dump, List<NavigationTileSource> sources, MapPaths paths)
    {
        var navigation = HyruleFieldNavigation.Read(dump, sources);
        var root = new Node3D { Name = "Navigation" };
        var resources = new List<NavigationMesh>(sources.Count);
        foreach (var tile in navigation.Tiles)
        {
            var mesh = new NavigationMesh
            {
                ResourceName = $"Hyrule Field {tile.Source.Name}",
                Vertices = Array.ConvertAll(tile.Vertices, NavigationPoint),
            };
            foreach (var polygon in tile.Polygons) mesh.AddPolygon(polygon);
            string path = paths.NavigationTile(tile.Source.Name);
            Save(mesh, path, ResourceSaver.SaverFlags.Compress);
            mesh.SetPathCache(path);
            resources.Add(mesh);
            root.AddChild(new NavigationRegion3D
            {
                Name = tile.Source.Name,
                Position = NavigationPoint(tile.Source.Center),
                NavigationMesh = mesh,
                UseEdgeConnections = false,
            });
        }
        var links = new Node3D { Name = "SeamLinks" };
        root.AddChild(links);
        foreach (var seam in navigation.Seams)
        {
            links.AddChild(new NavigationLink3D
            {
                Name = $"Seam_{links.GetChildCount() + 1}",
                StartPosition = NavigationPoint(seam.Start),
                EndPosition = NavigationPoint(seam.End),
            });
        }
        GD.Print($"generate navigation {navigation.Tiles.Count}/256 regions, {navigation.Seams.Count} seam links");
        if (navigation.UnpairedRecords > 0)
            GD.PushWarning($"navigation has {navigation.UnpairedRecords} unpaired tile seam records");
        Own(root);
        using var scene = new PackedScene();
        try
        {
            if (scene.Pack(root) != Error.Ok) throw new InvalidOperationException("could not pack navigation");
            Save(scene, paths.Navigation, ResourceSaver.SaverFlags.Compress);
        }
        finally
        {
            root.Free();
            GC.KeepAlive(resources);
        }
    }

    static Vector3 NavigationPoint(Vec3 point) => new((float)point.X, (float)point.Y, (float)point.Z);

    static void WriteActorPlacements(ProjectJob job, DumpFolder dump)
    {
        var areas = job.Map.Areas!;
        var paths = job.Map.Paths;
        var placements = job.Models.SelectMany(model => model.Actors)
            .GroupBy(actor => areas.Shared(job.Banc, actor.Placement)?.Area ?? areas.Area(job.Banc, actor.Placement))
            .ToDictionary(group => group.Key, group => group.ToList(), StringComparer.Ordinal);
        if (job.Map.WritesSharedActors)
        {
            foreach (string area in areas.SharedNames)
            {
                var shared = (placements.GetValueOrDefault(area) ?? [])
                    .Select(actor => areas.Shared(job.Banc, actor.Placement))
                    .OfType<MapAreas.SharedActor>();
                WritePlacementScene(paths.SharedActors(area), "Shared", (add, _) =>
                {
                    foreach (var pair in shared)
                        add(MapGroups.Of(pair.Child.Gyaml), pair.Child, pair, ProjectPaths.ModelScene(pair.Child.Gyaml));
                });
            }
        }
        // Exits, start points and place zones have no model, so they are markers.
        var markers = MapGroups.Markers([.. job.Field.Actors.Select(actor => actor.Placement)],
            placement => areas.Area(job.Banc, placement), PlacementMap.GroupsOf(dump, job.Banc));
        WritePlacementScene(paths.Actors, "Actors", (add, defineArea) =>
        {
            foreach (string area in placements.Keys.Union(areas.SharedNames).Order(StringComparer.Ordinal))
            {
                defineArea(area);
                foreach (var actor in placements.GetValueOrDefault(area) ?? [])
                    if (areas.Shared(job.Banc, actor.Placement) is null)
                        add($"{area}/{MapGroups.Of(actor.Placement.Gyaml)}", actor.Placement, null,
                            ProjectPaths.ModelScene(actor.Placement.Gyaml));
                if (areas.SharedNames.Contains(area))
                    add(area, null, null, paths.SharedActors(area));
            }
        }, markers);
    }

    /// <param name="markers">Placements with no model shown as markers, such as exits, in the order they are written.</param>
    static void WritePlacementScene(string destination, string root,
        Action<Action<string, ActorPlacement?, MapAreas.SharedActor?, string>, Action<string>> write,
        IEnumerable<MapMarker>? markers = null)
    {
        string stage = $"res://.ocarina/forge-actors-{Guid.NewGuid():N}";
        string draftPath = stage + ".tscn";
        string draftDisk = ProjectSettings.GlobalizePath(draftPath);
        using var loader = new ActorSceneReferenceLoader();
        var resources = new StringBuilder("[gd_scene format=3]\n\n");
        var instances = new StringBuilder();
        var names = new HashSet<(string Parent, string Name)>();
        var ids = new Dictionary<string, string>(StringComparer.Ordinal);
        // The group nodes, each written before the first node under it.
        var groups = new HashSet<string>(StringComparer.Ordinal) { "." };
        void Group(string path)
        {
            if (!groups.Add(path)) return;
            int cut = path.LastIndexOf('/');
            string above = cut < 0 ? "." : path[..cut];
            Group(above);
            instances.AppendLine().AppendLine($"[node name=\"{path[(cut + 1)..]}\" type=\"Node3D\" parent=\"{above}\"]");
        }
        write((parent, actor, shared, path) =>
        {
            Group(parent);
            if (!ids.TryGetValue(path, out var id))
            {
                id = $"forge_actor_{ids.Count + 1}";
                ids.Add(path, id);
                string reference = $"{stage}/{id}.tscn";
                loader.Add(reference, path);
                resources.AppendLine($"[ext_resource type=\"PackedScene\" path=\"{reference}\" id=\"{id}\"]");
            }
            string stem = actor is null ? "Shared" : $"{ProjectPaths.Safe(actor.Gyaml)}_{actor.Hash:x}";
            string name = stem;
            for (int suffix = 2; !names.Add((parent, name)); suffix++) name = $"{stem}_{suffix}";
            instances.AppendLine().AppendLine($"[node name=\"{name}\" parent=\"{parent}\" instance=ExtResource(\"{id}\")]");
            if (actor is null) return;
            instances.AppendLine($"transform = {GD.VarToStr(ToTransform(actor.Matrix()))}");
            instances.AppendLine($"metadata/ocarina_hash = \"{actor.Hash:x16}\"");
            if (shared is not null)
            {
                WritePlacementIdentity(instances, "child", shared.Child);
                WritePlacementIdentity(instances, "adult", shared.Adult);
            }
        }, Group);
        foreach (var marker in markers ?? [])
        {
            // An anchor's or a trigger's parent is its exit's marker, written just before it.
            if (!MapGroups.UnderExit(marker.Kind)) Group(marker.Parent);
            instances.AppendLine().AppendLine(
                $"[node name=\"{marker.Name}\" type=\"Marker3D\" parent=\"{marker.Parent}\"]");
            instances.AppendLine($"transform = {GD.VarToStr(ToTransform(marker.Matrix))}");
            // A trigger's marker is scaled to its box, which the marker's cross spans (the area's scale is its size).
            instances.AppendLine($"gizmo_extents = {(marker.Kind == MapGroups.Trigger ? "0.5"
                : marker.Kind is MapGroups.Anchor or MapGroups.Zone ? "1.0" : "2.0")}");
            instances.AppendLine($"metadata/ocarina_hash = \"{marker.Actor.Hash:x16}\"");
            instances.AppendLine($"metadata/{MapGroups.MarkerMeta} = \"{marker.Kind}\"");
            // An exit's settings (where it leads) and a zone's (the place it names) are edited on the marker.
            if (marker.Kind is MapGroups.Exit or MapGroups.Zone)
                instances.AppendLine($"metadata/{MapEdits.ParametersMeta} = "
                    + GD.VarToStr(MapEdits.ToVariant(PlacementParameters.Of(marker.Actor)
                        ?? (IReadOnlyDictionary<string, object?>)new Dictionary<string, object?>())));
        }
        resources.AppendLine().AppendLine($"[node name=\"{root}\" type=\"Node3D\"]").Append(instances);
        try
        {
            RunJournal.Writing(draftDisk);
            File.WriteAllText(draftDisk, resources.ToString());
            PackedScene actors;
            ResourceLoader.AddResourceFormatLoader(loader, atFront: true);
            try
            {
                actors = ResourceLoader.Load<PackedScene>(draftPath, cacheMode: ResourceLoader.CacheMode.IgnoreDeep)
                    ?? throw new InvalidOperationException("could not pack actor placements");
            }
            finally
            {
                ResourceLoader.RemoveResourceFormatLoader(loader);
            }
            using (actors)
            {
                loader.BindDestinations();
                Save(actors, destination, ResourceSaver.SaverFlags.Compress);
            }
        }
        finally
        {
            File.Delete(draftDisk);
        }
    }

    static void WritePlacementIdentity(StringBuilder output, string age, ActorPlacement actor)
    {
        output.AppendLine($"metadata/ocarina_{age}_hash = \"{actor.Hash:x16}\"");
        if (actor.SourceRecord is not { } source) return;
        Write("srt_hash", source.GetValueOrDefault("SRTHash"));
        if (source.GetValueOrDefault("Phive") is IReadOnlyDictionary<string, object?> phive
            && phive.GetValueOrDefault("Placement") is IReadOnlyDictionary<string, object?> placement)
            Write("phive_id", placement.GetValueOrDefault("ID"));

        void Write(string key, object? value)
        {
            if (value is ulong or uint or long or int)
                output.AppendLine($"metadata/ocarina_{age}_{key} = \"{value:x}\"");
        }
    }

    static void WriteMapScene(PackedScene scene, bool hasNavigation, bool hasFoliage, MapPaths paths)
    {
        var children = new List<(string Name, string Path)>(3);
        if (hasNavigation) children.Add(("Navigation", paths.Navigation));
        children.Add(("Actors", paths.Actors));
        if (hasFoliage) children.Add(("Foliage", paths.Foliage));
        string mapPath = ProjectSettings.GlobalizePath(paths.Scene);
        string stagedPath = $"{mapPath[..^5]}.forge-{Guid.NewGuid():N}.tscn";
        try
        {
            Save(scene, ProjectSettings.LocalizePath(stagedPath));
            string text = File.ReadAllText(stagedPath);
            int headerEnd = text.IndexOf('\n');
            if (headerEnd < 0) throw new InvalidOperationException("could not read generated scene header");
            using (var writer = new StreamWriter(stagedPath))
            {
                writer.WriteLine(text[..headerEnd].TrimEnd('\r'));
                writer.WriteLine();
                foreach (var (name, path) in children)
                    writer.WriteLine($"[ext_resource type=\"PackedScene\" path=\"{path}\" id=\"forge_{name}\"]");
                writer.Write(text[(headerEnd + 1)..]);
                foreach (var (name, _) in children)
                {
                    writer.WriteLine();
                    writer.WriteLine($"[node name=\"{name}\" parent=\".\" instance=ExtResource(\"forge_{name}\")]");
                }
            }
            File.WriteAllText(stagedPath, HiddenNodes.Keep(File.Exists(mapPath) ? File.ReadAllText(mapPath) : null,
                File.ReadAllText(stagedPath)));
            RunJournal.Writing(mapPath);
            File.Move(stagedPath, mapPath, overwrite: true);
        }
        finally
        {
            File.Delete(stagedPath);
        }
    }

    static Godot.Environment AddRig(Node3D root)
    {
        static Color Colour(string text)
        {
            var parts = text.Split(',').Select(part => float.Parse(part, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
            return new Color(parts[0], parts[1], parts[2]);
        }
        var environment = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Sky,
            Sky = new Sky
            {
                RadianceSize = Sky.RadianceSizeEnum.Size128,
                SkyMaterial = new ProceduralSkyMaterial
                {
                    SkyTopColor = Colour(MapSky.Top), SkyHorizonColor = Colour(MapSky.Horizon),
                    GroundBottomColor = Colour(MapSky.Ground), GroundHorizonColor = Colour(MapSky.Horizon),
                    // The sun of the editor stands where it lights the map well, not where one would look for it.
                    SunAngleMax = 0,
                },
            },
            BackgroundColor = new Color(EditorRig.BackgroundR, EditorRig.BackgroundG, EditorRig.BackgroundB),
            AmbientLightSource = Godot.Environment.AmbientSource.Color,
            AmbientLightColor = new Color(EditorRig.AmbientR, EditorRig.AmbientG, EditorRig.AmbientB),
            AmbientLightEnergy = EditorRig.AmbientEnergy,
            TonemapMode = Godot.Environment.ToneMapper.Aces,
            TonemapExposure = EditorRig.Exposure,
        };
        root.AddChild(new WorldEnvironment { Name = "WorldEnvironment", Environment = environment });
        var sun = new DirectionalLight3D
        {
            Name = "Sun",
            LightColor = new Color(EditorRig.SunR, EditorRig.SunG, EditorRig.SunB),
            LightEnergy = EditorRig.SunEnergy,
            ShadowEnabled = false,
        };
        sun.LookAtFromPosition(new Vector3(EditorRig.SunX, EditorRig.SunY, EditorRig.SunZ), Vector3.Zero, Vector3.Up);
        root.AddChild(sun);
        return environment;
    }
}
