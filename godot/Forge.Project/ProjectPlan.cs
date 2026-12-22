namespace OcarinaForge.Project;

public sealed class PlannedOutput
{
    public string ResPath { get; init; } = "";
    public string Kind { get; init; } = "";
}

public sealed class TextureJob
{
    public string Name { get; init; } = "";
    public string ResPath { get; init; } = "";
    public string Source { get; init; } = "";
    public string Hash { get; init; } = "";
    public bool Current { get; set; }
    public CompressedTexture Image { get; init; } = new();
}

public sealed class ModelJob
{
    public string Gyaml { get; init; } = "";
    public string ModelPath { get; init; } = "";
    public string Hash { get; init; } = "";
    public List<string> Sources { get; init; } = new();
    public List<PlannedOutput> Outputs { get; init; } = new();
    public Dictionary<string, string> TexturePaths { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, string> MaterialPaths { get; init; } = new(StringComparer.Ordinal);
    public bool Current { get; set; }
    public ImportedModel Model { get; init; } = new();
    public Dictionary<string, CompressedTexture> Textures { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    public List<FieldActor> Actors { get; init; } = new();
    /// <summary>The writer version in <see cref="Hash"/>, empty for none.</summary>
    public string Version { get; init; } = "";
    /// <summary>The manifest entries of a model that was not loaded because the project already holds it.</summary>
    public IReadOnlyDictionary<string, ManifestEntry>? Kept { get; init; }
}

public sealed class MapJob
{
    public MapPaths Paths { get; init; } = MapPaths.ForBanc(FieldLoader.DefaultBanc);
    public MapAreas? Areas { get; init; }
    public bool WritesSharedActors { get; init; }
    public string Hash { get; init; } = "";
    public string Version { get; init; } = "";
    public List<string> Sources { get; init; } = new();
    public List<PlannedOutput> Outputs { get; init; } = new();
    public bool Current { get; set; }
    public bool HasTerrain { get; set; }
    public bool HasWater { get; set; }
    public string[] GroundBakeSources { get; init; } = [];
    public List<NavigationTileSource> NavigationSources { get; init; } = [];
}

public sealed class ProjectJob
{
    public string Dump { get; init; } = "";
    public string Banc { get; init; } = "";
    public List<TextureJob> Textures { get; init; } = new();
    public List<ModelJob> Models { get; init; } = new();
    public MapJob Map { get; init; } = new();
    public ImportedField Field { get; init; } = new();
}

public static class ProjectPlan
{
    public const string ImporterVersion = "godot-project-7";

    /// <summary>
    /// Writer versions in a map's hash. A map whose files are unchanged is not imported again, so a change to what a
    /// map or its models are written as needs a new one here or a new importer version.
    /// </summary>
    public static readonly string[] MapVersions = ["area-placements-11", "area-placements-11|baked-terrain-mesh-3"];
    internal const string WaterVersion = "bfres-water-surface-1";
    /// <summary>
    /// How a rigged model's skeleton, skin, and clips are written. A model a project holds from before this version
    /// is imported again (see <see cref="Reuse"/>).
    /// </summary>
    public const string RigVersion = "bfres-rig-binding-2";

    /// <summary>
    /// How a model's colours and pictures are written. A model from before this version is imported again, whatever it is: its
    /// project files do not say whether the game's own file has a tint.
    /// </summary>
    public const string TintVersion = "bfres-tint-5";

    /// <summary>
    /// The texture paths a project has already given out, by source. Maps added later must not take them: a model
    /// that is not written again keeps pointing at its texture's path.
    /// </summary>
    public static Dictionary<string, string> TextureOwners(ManifestDocument? existing) =>
        (existing?.Files ?? []).Where(pair => pair.Value.Kind == "texture" && pair.Value.Sources.Count == 1
                && pair.Key.StartsWith("res://textures/", StringComparison.Ordinal))
            .ToDictionary(pair => pair.Key, pair => pair.Value.Sources[0], StringComparer.OrdinalIgnoreCase);

    public static ProjectJob Build(DumpFolder dump, ImportedField field, ManifestDocument? existing, string projectDir,
        Dictionary<string, string>? textureOwners = null, bool modelsOnly = false, MapAreas? areas = null,
        bool library = false, Reuse? reuse = null)
    {
        textureOwners ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var textures = new Dictionary<string, TextureJob>(StringComparer.Ordinal);
        var models = new List<ModelJob>();
        bool water = false;
        foreach (var group in field.Actors.Where(actor => actor.Model is not null || actor.InProject)
            .GroupBy(actor => actor.Placement.Gyaml, StringComparer.Ordinal))
        {
            var actors = group.ToList();
            if (actors[0].InProject)
            {
                var kept = reuse?.Model(group.Key)
                    ?? throw new InvalidOperationException($"{group.Key} was not loaded and the project does not hold it.");
                models.Add(new ModelJob
                {
                    Gyaml = group.Key,
                    Hash = kept.Hash,
                    Sources = kept.Sources,
                    Outputs = kept.Files.Where(pair => pair.Value.Kind != "texture")
                        .Select(pair => new PlannedOutput { ResPath = pair.Key, Kind = pair.Value.Kind }).ToList(),
                    Current = true,
                    Actors = actors,
                    Kept = kept.Files,
                });
                continue;
            }
            var model = actors[0].Model!;
            var sources = new List<string> { actors[0].ModelPath };
            sources.AddRange(model.AnimationSources);
            if (!modelsOnly)
                sources.AddRange(new TextureLibrary(dump).CompanionPaths(actors[0].ModelPath, group.Key));
            foreach (var (name, source) in actors[0].TextureSources)
                if (source.Length > 0) sources.Add(source);
            var drawnParts = model.Parts.Where(ProjectPaths.Drawn).ToArray();
            bool hasUvs = drawnParts.Any(part => part.Uvs is { Count: > 0 } && part.Uvs.Count == part.Positions.Count);
            string outputVersion = (hasUvs ? "bfres-uv-origin-1|" : "") + TintVersion;
            if (Rigged(model)) outputVersion += "|" + RigVersion;
            if (model.Parts.Any(part => part.Water || LegacyWaterName(part.Name) || LegacyWaterName(part.Material))) outputVersion += "|" + WaterVersion;
            string hash = SourceHash.Of(dump, sources, outputVersion);
            var outputs = new List<PlannedOutput>
            {
                new() { ResPath = ProjectPaths.ModelScene(group.Key), Kind = "model" },
            };
            if (model.Clips.Count > 0)
                outputs.Add(new PlannedOutput { ResPath = ProjectPaths.Animations(group.Key), Kind = "animations" });
            var texturePaths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var (name, image) in actors[0].Textures)
            {
                string source = actors[0].TextureSources.TryGetValue(name, out var found) && found.Length > 0 ? found : actors[0].ModelPath;
                string path = ClaimTexture(dump, textureOwners, name, source);
                texturePaths[name] = path;
                if (!textures.ContainsKey(path))
                {
                    string textureHash = SourceHash.Of(dump, new[] { source }, SeeThrough.Has(image) ? SeeThrough.Version : null);
                    textures[path] = new TextureJob
                    {
                        Name = name,
                        ResPath = path,
                        Source = source,
                        Hash = textureHash,
                        Current = ManifestStore.Current(existing, path, textureHash, projectDir),
                        Image = image,
                    };
                }
            }
            var materialPaths = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var part in drawnParts)
            {
                outputs.Add(new PlannedOutput { ResPath = ProjectPaths.Mesh(group.Key, part.Name, part.Lod), Kind = "mesh" });
                if (UsesSharedWater(part, texturePaths))
                {
                    water = true;
                    continue;
                }
                string key = MaterialKey(part);
                if (materialPaths.ContainsKey(key)) continue;
                string materialPath = ProjectPaths.Material(group.Key, key);
                materialPaths[key] = materialPath;
                outputs.Add(new PlannedOutput { ResPath = materialPath, Kind = "material" });
            }
            bool current = outputs.All(output => ManifestStore.Current(existing, output.ResPath, hash, projectDir));
            models.Add(new ModelJob
            {
                Gyaml = group.Key,
                ModelPath = actors[0].ModelPath,
                Hash = hash,
                Sources = sources.Distinct(StringComparer.Ordinal).OrderBy(item => item, StringComparer.Ordinal).ToList(),
                Outputs = outputs,
                Version = outputVersion,
                TexturePaths = texturePaths,
                MaterialPaths = materialPaths,
                Current = current,
                Model = model,
                Textures = actors[0].Textures,
                Actors = actors,
            });
        }

        // Asset library models are hashed as a map's are, so a map that places one later leaves it as it is.
        if (modelsOnly || library)
            return new ProjectJob { Dump = dump.Root, Field = field, Textures = textures.Values.ToList(), Models = models,
                Map = new MapJob { HasWater = water } };

        var paths = MapPaths.ForBanc(field.Banc);
        bool writesSharedActors = areas is not null && areas.Bancs[0] == field.Banc;
        var mapSources = areas?.Sources.ToList() ?? FieldLoader.PlacementSources(dump, field.Banc)
            .Select(source => source.Path).ToList();
        mapSources.AddRange(field.TerrainSources);
        if (field.Foliage is not null) mapSources.AddRange(field.Foliage.Sources);
        foreach (var model in models) mapSources.AddRange(model.Sources);
        var mapOutputs = new List<PlannedOutput>
        {
            new() { ResPath = paths.Scene, Kind = "map" },
            new() { ResPath = paths.Actors, Kind = "map-actors" },
        };
        if (field.Foliage is not null)
            mapOutputs.Add(new PlannedOutput { ResPath = paths.Foliage, Kind = "map-foliage" });
        string[] groundSources = BakedFieldHeightMap.Sources(dump, field.Banc);
        var navigationSources = HyruleFieldNavigation.Sources(dump, field.Banc);
        if (groundSources.Length > 0)
        {
            mapSources.AddRange(groundSources.Where(source => source.Length > 0));
            mapOutputs.Add(new PlannedOutput { ResPath = paths.GroundHeightMap, Kind = "heightmap" });
        }
        if ((groundSources.Length > 0 || navigationSources.Count > 0) && dump.Exists(BakedFieldHeightMap.DictionaryPack))
            mapSources.Add(BakedFieldHeightMap.DictionaryPack);
        if (navigationSources.Count > 0)
            mapOutputs.Add(new PlannedOutput { ResPath = paths.Navigation, Kind = "map-navigation" });
        foreach (var tile in navigationSources)
        {
            mapSources.Add(tile.Path);
            mapOutputs.Add(new PlannedOutput { ResPath = paths.NavigationTile(tile.Name), Kind = "navigation" });
        }
        bool hasTerrain = field.Terrain is { Positions.Count: > 0, Indices.Count: >= 3 };
        if (hasTerrain)
        {
            mapOutputs.Add(new PlannedOutput { ResPath = paths.TerrainShader, Kind = "shader" });
            mapOutputs.Add(new PlannedOutput { ResPath = paths.TerrainMesh, Kind = "mesh" });
            mapOutputs.Add(new PlannedOutput { ResPath = paths.TerrainMaterial, Kind = "material" });
            mapOutputs.Add(new PlannedOutput { ResPath = paths.TerrainOccluder, Kind = "occluder" });
            if (field.TerrainAlbedo.Count > 0)
            {
                for (int i = 0; i < field.TerrainAlbedo.Count; i++)
                    mapOutputs.Add(new PlannedOutput { ResPath = paths.TerrainLayer(i), Kind = "texture" });
            }
        }
        if (writesSharedActors)
            foreach (string area in areas!.SharedNames)
                mapOutputs.Add(new PlannedOutput { ResPath = paths.SharedActors(area), Kind = "map-shared-actors" });
        string mapVersion = MapVersions[hasTerrain && groundSources.Length > 0 ? 1 : 0];
        string mapHash = SourceHash.Of(dump, mapSources, mapVersion);
        return new ProjectJob
        {
            Dump = dump.Root,
            Banc = field.Banc,
            Textures = textures.Values.OrderBy(item => item.ResPath, StringComparer.Ordinal).ToList(),
            Models = models,
            Field = field,
            Map = new MapJob
            {
                Paths = paths,
                Areas = areas,
                WritesSharedActors = writesSharedActors,
                Hash = mapHash,
                Version = mapVersion,
                Sources = mapSources.Distinct(StringComparer.Ordinal).OrderBy(item => item, StringComparer.Ordinal).ToList(),
                Outputs = mapOutputs,
                Current = mapOutputs.All(output => ManifestStore.Current(existing, output.ResPath, mapHash, projectDir)),
                HasTerrain = hasTerrain,
                HasWater = water,
                GroundBakeSources = groundSources,
                NavigationSources = navigationSources,
            },
        };
    }

    public static ManifestDocument ToManifest(ProjectJob job)
    {
        var document = new ManifestDocument
        {
            Dump = job.Dump,
            Banc = job.Banc,
            Summary = new ManifestSummary
            {
                GeometryBytes = job.Field.GeometryBytes,
                Bc7Bytes = job.Field.Bc7Bytes,
                ActorsLoaded = job.Field.Report.ActorsLoaded,
                ActorsMissing = job.Field.Report.ActorsMissing,
                ActorsSkipped = job.Field.Report.ActorsSkipped,
                TexturesOk = job.Field.Report.TexturesOk,
                TexturesFailed = job.Field.Report.TexturesFailed,
                TexturesMissing = job.Field.Report.TexturesMissing,
                MaterialsUnbound = job.Field.Report.MaterialsUnbound,
                ShapesFailed = job.Field.Report.ShapesFailed,
                ShapesOmitted = job.Field.Report.ShapesOmitted,
            },
        };
        void Add(IEnumerable<PlannedOutput> outputs, string hash, List<string> sources, string? version = null)
        {
            foreach (var output in outputs)
            {
                document.Files[output.ResPath] = new ManifestEntry
                {
                    Kind = output.Kind,
                    Sources = sources,
                    Hash = hash,
                    Version = output.Kind is "model" or "map" ? version : null,
                };
            }
        }
        foreach (var texture in job.Textures)
        {
            document.Files[texture.ResPath] = new ManifestEntry
            {
                Kind = "texture",
                Sources = new List<string> { texture.Source },
                Hash = texture.Hash,
            };
        }
        foreach (var model in job.Models)
        {
            if (model.Kept is null) Add(model.Outputs, model.Hash, model.Sources, model.Version);
            else foreach (var (path, entry) in model.Kept) document.Files[path] = entry;
        }
        Add(job.Map.Outputs, job.Map.Hash, job.Map.Sources, job.Map.Version);
        return document;
    }

    static string ClaimTexture(DumpFolder dump, Dictionary<string, string> owners, string name, string source)
    {
        string path = ProjectPaths.Texture(name);
        if (!owners.TryGetValue(path, out var owner) || owner == source)
        {
            owners[path] = source;
            return path;
        }
        string suffix = SourceHash.Of(dump, new[] { source })[..8];
        path = $"res://textures/{ProjectPaths.Safe(name)}_{suffix}.res";
        owners[path] = source;
        return path;
    }

    /// <summary>
    /// Whether the way rigs are written shows in this model: it has clips, bends its mesh, scales a bone unevenly,
    /// or holds a mesh that could not be put on its skeleton.
    /// </summary>
    static bool Rigged(ImportedModel model) => model.Clips.Count > 0
        || model.Parts.Any(part => part.SkinCount > 0)
        || model.Skeleton.Any(bone => Math.Abs(bone.Sx - bone.Sy) > 1e-3 || Math.Abs(bone.Sy - bone.Sz) > 1e-3)
        || model.Skeleton.Count > 0 && model.Parts.Any(part => ProjectPaths.Drawn(part) && part.Weights is not { Count: > 0 });

    static bool LegacyWaterName(string name) => name.Contains("water", StringComparison.OrdinalIgnoreCase)
        || name.Contains("flow", StringComparison.OrdinalIgnoreCase);

    public static bool UsesSharedWater(ImportedPart part, IReadOnlyDictionary<string, string> textures) =>
        part.Water && (part.Texture.Length == 0 || !textures.ContainsKey(part.Texture));

    public static string MaterialKey(ImportedPart part)
    {
        if (part.Material.Length > 0) return part.Material;
        if (part.Texture.Length > 0) return part.Texture;
        return part.Name.Length > 0 ? part.Name : "material";
    }
}
