using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;
using System.Text;

namespace OcarinaForge.Generated;

/// <summary>Writes native Godot resources from a dump. The CLI and the editor plugin both call <see cref="Generate"/>.</summary>
public static partial class ProjectEmitter
{
    /// <param name="full">
    /// Import every selected map again to compare it, as <c>--full</c> asks. Otherwise a map or model whose files are
    /// unchanged is left alone without being imported.
    /// </param>
    public static int Generate(bool full = false)
    {
        full |= OS.GetCmdlineUserArgs().Contains("--full");
        string projectDir = ProjectSettings.GlobalizePath("res://");
        try
        {
            var request = ManifestStore.LoadRequest(projectDir);
            var dump = NewMaps.Open(request);
            if (request.ModelsOnly) return GenerateCatalog(projectDir, request, dump);
            foreach (var _ in Steps(full, projectDir, request, dump)) { }
            GD.Print("generate done");
            return 0;
        }
        catch (Exception exc)
        {
            GD.PrintErr(exc);
            GD.Print("generate failed");
            return 1;
        }
    }

    /// <summary>Where a stepped import is: what it is doing, and how many of its maps are finished.</summary>
    public sealed record GenerateStep(string Message, int Done, int Total);

    /// <summary>
    /// The same import as <see cref="Generate"/>, one map or model batch at a time, so that a caller can show
    /// progress and stop between steps. Nothing runs until the first step is asked for, and an error is thrown from
    /// the step that met it. A map projects only: a model catalog has <see cref="Generate"/>.
    /// </summary>
    public static IEnumerable<GenerateStep> GenerateSteps(bool full = false)
    {
        string projectDir = ProjectSettings.GlobalizePath("res://");
        var request = ManifestStore.LoadRequest(projectDir);
        if (request.ModelsOnly) throw new InvalidOperationException("A model catalog has no maps to add.");
        return Steps(full, projectDir, request, NewMaps.Open(request));
    }

    static IEnumerable<GenerateStep> Steps(bool full, string projectDir, ProjectRequest request, DumpFolder dump)
    {
        {
            WriteLayeredShaders();
            // Text first: scripts and scenes refer to its keys.
            var text = WriteText(dump, ManifestStore.Load(projectDir), projectDir);
            var events = WriteEvents(dump, ManifestStore.Load(projectDir), projectDir);
            IEnumerable<MapAreas> groups = request.SelectedBancs.Count == 0
                ? [MapAreas.Read(dump, request.Banc)]
                : MapSelection.Resolve(dump, request.SelectedBancs)
                    .GroupBy(banc => MapPaths.ForBanc(banc).Name)
                    .Select(group => MapAreas.ReadSelected(dump, group));
            var existing = ManifestStore.Load(projectDir) ?? new ManifestDocument();
            if (MaterialColours.Correct(projectDir, existing) is > 0 and int corrected)
                GD.Print($"generate corrected the colours of {corrected} materials");
            if (ModelClips.Detach(projectDir, existing) is > 0 and int apart)
                GD.Print($"generate took the clips out of {apart} model scenes, so maps open without them");
            if (MapSky.Add(projectDir, existing) is > 0 and int skies) GD.Print($"generate gave {skies} maps a sky");
            var textureOwners = ProjectPlan.TextureOwners(existing);
            string run = DateTime.Now.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture);
            string selectedBanc = FieldLoader.FindBanc(dump, request.Banc)!;
            var manifest = new ManifestDocument
            {
                Dump = dump.Root, Banc = selectedBanc, Summary = existing.Summary, ColoursCorrected = existing.ColoursCorrected,
                SkiesAdded = existing.SkiesAdded, ClipsApart = existing.ClipsApart,
            };
            // What was there before this run, for saving progress as it goes.
            var held = existing.Importer == ProjectPlan.ImporterVersion
                ? new Dictionary<string, ManifestEntry>(existing.Files) : [];
            foreach (var (path, entry) in text.Files.Concat(events.Files))
            {
                existing.Files[path] = entry;
                manifest.Files[path] = entry;
            }
            // Models of unchanged maps that were rigged differently from how they would be written now.
            var outdated = new SortedSet<string>(StringComparer.Ordinal);
            int total = Math.Max(1, request.SelectedBancs.Count), done = 0;
            yield return new GenerateStep("Reading the game's text and events", 0, total);
            foreach (var areas in groups)
            foreach (string banc in areas.Bancs)
            {
                string scene = MapPaths.ForBanc(banc).Scene;
                yield return new GenerateStep($"Working on {scene}", done++, total);
                var reuse = full ? null : new Reuse(dump, existing, projectDir);
                if (reuse?.Map(areas, banc) is { } unchanged)
                {
                    foreach (var (path, entry) in unchanged) manifest.Files[path] = entry;
                    outdated.UnionWith(reuse.Outdated(unchanged));
                    GD.Print($"generate map unchanged {scene}");
                    continue;
                }
                GD.Print($"Importing {scene}");
                var result = GenerateField(dump, banc, existing, projectDir, textureOwners, areas, run, reuse);
                if (banc == selectedBanc) manifest.Summary = result.Summary;
                foreach (var (path, entry) in result.Files)
                {
                    existing.Files[path] = entry;
                    manifest.Files[path] = entry;
                }
                // A build that stops later does not import this map again.
                SaveProgress(projectDir, manifest, held);
                // A map is large. Let go of it, and of Godot's side of it, before the next one loads.
                GC.Collect();
                GC.WaitForPendingFinalizers();
            }
            // Only those models are imported again; the maps that place them stay as they are. A few at a time,
            // since a character with all its clips is large.
            if (outdated.Count > 0)
                GD.Print($"generate {outdated.Count} models were written by an older Forge and are imported again");
            foreach (var batch in outdated.Chunk(4))
            {
                var updated = WriteLibrary(dump, batch, existing, projectDir, textureOwners, run);
                foreach (var (path, entry) in updated.Files)
                {
                    existing.Files[path] = entry;
                    manifest.Files[path] = entry;
                }
                foreach (string actor in updated.Missing)
                    GD.PushWarning($"{actor} has an older rig and no model that can be read in this dump, so it is left as it was.");
                SaveProgress(projectDir, manifest, held);
                // Godot's side of a batch is freed when its C# wrappers are finalized. Do it before the next one loads.
                GC.Collect();
                GC.WaitForPendingFinalizers();
            }
            // After the maps: an actor one of them places is already written.
            if (request.LibraryActors.Count > 0)
            {
                var library = WriteLibrary(dump, request.LibraryActors, existing, projectDir, textureOwners, run, full);
                foreach (var (path, entry) in library.Files) manifest.Files[path] = entry;
                foreach (string actor in library.Missing)
                    GD.PushWarning($"Asset library actor {actor} has no model that can be read in this dump.");
            }
            ManifestStore.Save(projectDir, manifest);
            yield return new GenerateStep("Finished", total, total);
        }
    }

    static void SaveProgress(string projectDir, ManifestDocument manifest, Dictionary<string, ManifestEntry> held)
    {
        var progress = new ManifestDocument
        {
            Dump = manifest.Dump,
            Banc = manifest.Banc,
            Summary = manifest.Summary,
            ColoursCorrected = manifest.ColoursCorrected,
            SkiesAdded = manifest.SkiesAdded,
            ClipsApart = manifest.ClipsApart,
            Files = new Dictionary<string, ManifestEntry>(held),
        };
        foreach (var (path, entry) in manifest.Files) progress.Files[path] = entry;
        ManifestStore.Save(projectDir, progress);
    }

    /// <summary>Writes the game's text into an existing project without regenerating its scenes.</summary>
    public static int ImportText() => ImportInto((dump, manifest, projectDir) =>
        WriteText(dump, manifest, projectDir).Files);

    /// <summary>
    /// Converts the event flows into an existing project, with the text they refer to. Build the project afterwards.
    /// </summary>
    public static int ImportEvents() => ImportInto((dump, manifest, projectDir) =>
        WriteText(dump, manifest, projectDir).Files.Concat(WriteEvents(dump, manifest, projectDir).Files));

    static int ImportInto(Func<DumpFolder, ManifestDocument, string, IEnumerable<KeyValuePair<string, ManifestEntry>>> write)
    {
        string projectDir = ProjectSettings.GlobalizePath("res://");
        try
        {
            var dump = NewMaps.Open(ManifestStore.LoadRequest(projectDir));
            var manifest = ManifestStore.Load(projectDir)
                ?? throw new InvalidOperationException("Generate the project before importing into it.");
            foreach (var (path, entry) in write(dump, manifest, projectDir).ToList()) manifest.Files[path] = entry;
            ManifestStore.Save(projectDir, manifest);
            return 0;
        }
        catch (Exception exc)
        {
            GD.PrintErr(exc);
            return 1;
        }
    }

    static EventScripts.Result WriteEvents(DumpFolder dump, ManifestDocument? existing, string projectDir)
    {
        var result = EventScripts.Export(dump, existing, projectDir);
        GD.Print($"generate event scripts {result.Files.Count} written {result.Written} skipped {result.Skipped}");
        // The flags the scripts read start at the game's own values.
        if (result.Files.Count > 0)
            foreach (var (path, entry) in GameDataDefaults.Export(dump, existing, projectDir, result.Warnings))
                result.Files[path] = entry;
        foreach (string warning in result.Warnings) GD.PushWarning(warning);
        return result;
    }

    static GameText.Result WriteText(DumpFolder dump, ManifestDocument? existing, string projectDir)
    {
        var result = GameText.Export(dump, existing, projectDir);
        foreach (string warning in result.Warnings) GD.PushWarning(warning);
        GD.Print($"generate locales {result.Files.Count} written {result.Written} skipped {result.Skipped}, {result.Messages} messages written");
        if (result.Files.Count == 0) return result;
        const string setting = "internationalization/locale/translations";
        var listed = ProjectSettings.GetSetting(setting, Array.Empty<string>()).AsStringArray();
        bool before = !ProjectSettings.HasSetting(GameText.OneLanguageSetting);
        var all = GameText.Listed(listed, result.Files.Keys, before);
        if (before || !all.SequenceEqual(listed))
        {
            ProjectSettings.SetSetting(setting, all);
            ProjectSettings.SetSetting(GameText.OneLanguageSetting, true);
            RunJournal.Writing(ProjectSettings.GlobalizePath("res://project.godot"));
            if (ProjectSettings.Save() != Error.Ok)
                throw new InvalidOperationException("could not add the translations to project.godot");
        }
        return result;
    }

    static ManifestDocument GenerateField(DumpFolder dump, string banc, ManifestDocument existing, string projectDir,
        Dictionary<string, string> textureOwners, MapAreas areas, string run, Reuse? reuse)
    {
        var field = FieldLoader.Load(dump, banc, includeAnimations: true, rebakeTerrain: true,
            inProject: reuse is null ? null : gyaml => reuse.Model(gyaml) is not null);
        AstcTranscode.Apply(field);
        var job = ProjectPlan.Build(dump, field, existing, projectDir, textureOwners, areas: areas, reuse: reuse);
        var written = WriteModels(job, field, projectDir, run);
        if (job.Map.Current) GD.Print($"generate map skipped {job.Map.Paths.Scene}");
        else
        {
            KeepCopy(projectDir, run, job.Map.Outputs);
            WriteMapKeepingPrefabs(job, dump, run);
            GD.Print($"generate map written {job.Map.Paths.Scene}");
        }
        var manifest = ProjectPlan.ToManifest(job);
        DropFailed(manifest, job, written.FailedTextures);
        manifest.Summary.TexturesOk = written.TexturesOk;
        manifest.Summary.Bc7Bytes = field.Bc7Bytes;
        GD.Print(field.Report.Format());
        return manifest;
    }

    /// <summary>Writes the textures and model scenes a job holds that are not already current.</summary>
    static (HashSet<string> FailedTextures, int TexturesOk) WriteModels(ProjectJob job, ImportedField field,
        string projectDir, string run)
    {
        int texturesWritten = 0;
        int texturesSkipped = 0;
        var failedTextures = new HashSet<string>(StringComparer.Ordinal);
        foreach (var texture in job.Textures)
        {
            if (texture.Current)
            {
                texturesSkipped++;
                GD.Print($"generate texture {texture.Name} skipped");
                continue;
            }
            if (!SaveTexture(texture.Image, texture.ResPath, field.Report))
            {
                failedTextures.Add(texture.ResPath);
                GD.Print($"Warning: skipped {texture.Name} ({texture.Image.Codec}, 0x{texture.Image.FormatId:X4}); using the material fallback.");
                continue;
            }
            texturesWritten++;
            GD.Print($"generate texture {texture.Name} written");
        }
        int modelsWritten = 0;
        int modelsSkipped = 0;
        if (job.Map.HasWater) WriteWater();
        foreach (var model in job.Models)
        {
            if (model.Current && !model.TexturePaths.Values.Any(failedTextures.Contains))
            {
                modelsSkipped++;
                GD.Print($"generate model {model.Gyaml} skipped");
                continue;
            }
            KeepCopy(projectDir, run, model.Outputs);
            WriteModel(model, failedTextures);
            modelsWritten++;
            GD.Print($"generate model {model.Gyaml} written");
        }
        GD.Print($"generate models {job.Models.Count} written {modelsWritten} skipped {modelsSkipped}");
        GD.Print($"generate textures {job.Textures.Count} written {texturesWritten} skipped {texturesSkipped}");
        return (failedTextures, texturesWritten + texturesSkipped);
    }

    /// <summary>Leaves a failed texture, and the models that use it, out of the manifest so they are tried again.</summary>
    static void DropFailed(ManifestDocument manifest, ProjectJob job, HashSet<string> failedTextures)
    {
        foreach (string path in failedTextures) manifest.Files.Remove(path);
        foreach (var model in job.Models.Where(item => item.TexturePaths.Values.Any(failedTextures.Contains)))
            foreach (var output in model.Outputs) manifest.Files.Remove(output.ResPath);
    }

    /// <summary>
    /// Writes a map's scenes again and puts back the prefabs placed in the old ones, saying which were kept and where
    /// the copies of the old scenes are.
    /// </summary>
    static void WriteMapKeepingPrefabs(ProjectJob job, DumpFolder dump, string run)
    {
        var paths = job.Map.Paths;
        var problems = new List<string>();
        var held = PlacedPrefabs.Take(paths, problems);
        PlacedPrefabs.Outcome outcome;
        try
        {
            WriteMap(job, dump);
        }
        catch
        {
            foreach (var file in held) PlacedPrefabs.Free(file);
            throw;
        }
        outcome = PlacedPrefabs.Restore(held, Save);
        problems.AddRange(outcome.Problems);
        string copies = $"{Backups.Folder}/{run}";
        if (outcome.Kept.Count > 0)
            GD.Print($"generate map {paths.Scene} kept {outcome.Kept.Count} placed prefabs: "
                + $"{string.Join(", ", outcome.Kept)} (copies of the old scenes are in {copies})");
        if (outcome.Lost.Count > 0 || problems.Count > 0)
            GD.PushError($"generate map {paths.Scene} did not keep "
                + (outcome.Lost.Count > 0 ? $"placed prefabs {string.Join(", ", outcome.Lost)}" : "every placed prefab")
                + $": {string.Join("; ", problems)}. The old scenes are in {copies}; copy the prefabs back from there.");
    }

    static void KeepCopy(string projectDir, string run, IEnumerable<PlannedOutput> outputs)
    {
        int copied = Backups.Save(projectDir, run, outputs);
        if (copied > 0) GD.Print($"generate kept {copied} files that are written again in {Backups.Folder}/{run}");
    }

    internal static int CountActorPlacements(Node? node)
    {
        if (node is null) return 0;
        if (node.SceneFilePath.StartsWith("res://models/", StringComparison.Ordinal)) return 1;
        return node.GetChildren().Sum(CountActorPlacements);
    }

    public static int Check()
    {
        string projectDir = ProjectSettings.GlobalizePath("res://");
        var request = ManifestStore.LoadRequest(projectDir);
        if (request.ModelsOnly) return CheckCatalog(projectDir);
        string mapPath = MapPaths.ForBanc(request.Banc).Scene;
        if (!ResourceLoader.Exists(mapPath))
        {
            GD.PrintErr("check map missing");
            return 1;
        }
        var map = ResourceLoader.Load<PackedScene>(mapPath).Instantiate<Node3D>();
        int actors = CountActorPlacements(map.GetNodeOrNull("Actors"));
        int meshes = Count<MeshInstance3D>(map);
        GD.Print($"check actors {actors}");
        GD.Print($"check meshes {meshes}");
        string modelPath = FirstModel();
        if (modelPath.Length == 0)
        {
            GD.PrintErr("check model missing");
            return 1;
        }
        var model = ResourceLoader.Load<PackedScene>(modelPath).Instantiate<Node3D>();
        var skeleton = Find<Skeleton3D>(model);
        var player = Find<AnimationPlayer>(model);
        GD.Print($"check skeleton {skeleton?.GetBoneCount() ?? -1}");
        GD.Print(player is null ? "check animation missing" : "check animation player");
        GameClips.Attach(player, modelPath);
        int clips = player?.HasAnimationLibrary("") == true ? player.GetAnimationLibrary("").GetAnimationListSize() : 0;
        GD.Print(clips == 0 ? "check curves not imported" : $"check clips {clips}");
        string manifest = Path.Combine(ProjectSettings.GlobalizePath("res://"), ".ocarina", "manifest.json");
        GD.Print(File.Exists(manifest) ? "check manifest" : "check manifest missing");
        map.Free();
        model.Free();
        if (actors <= 0 || meshes <= 0 || player is null || skeleton is null || !File.Exists(manifest)) return 1;
        GD.Print("check ok");
        return 0;
    }

    static void WriteModel(ModelJob job, IReadOnlySet<string>? failedTextures = null)
    {
        var textures = new Dictionary<string, Texture2D>(StringComparer.Ordinal);
        var materials = new Dictionary<string, Material>(StringComparer.Ordinal);
        var meshes = new Dictionary<string, ArrayMesh>(StringComparer.Ordinal);
        var parts = job.Model.Parts.Where(ProjectPaths.Drawn).ToArray();
        foreach (var group in parts.GroupBy(part => MaterialPath(job, part), StringComparer.Ordinal))
        {
            var part = group.Last();
            materials.Add(group.Key, group.Key == ProjectPaths.WaterMaterial ? LoadUncached<Material>(group.Key) : WriteMaterial(job, part, textures, failedTextures));
        }
        bool hasFar = parts.Any(part => part.Lod > 0);
        var root = new Node3D { Name = ProjectPaths.Safe(job.Gyaml) };
        root.SetMeta("ocarina_source", job.ModelPath);
        root.SetMeta("ocarina_animation", job.Model.Clips.Count == 0
            ? "FSKA curves are not imported. Skeleton3D is the bind pose. AnimationPlayer has an empty library."
            : $"{job.Model.Clips.Count} FSKA clips at {ActorAnimations.Fps} frames a second, as the game plays them (a game run, 2026-12-19). Cubic curves are sampled as Hermite.");
        var names = AddSkeleton(root, job.Model.Skeleton);
        var skeleton = root.GetNode<Skeleton3D>("Skeleton");
        Skin? skin = skeleton.GetBoneCount() > 0 && job.Model.Parts.Any(part => part.Weights is { Count: > 0 })
            ? skeleton.CreateSkinFromRestTransforms()
            : null;
        // Deterministic: a bone the playing clip has no track for returns to its rest pose, instead of keeping the
        // pose the clip before left it in.
        var player = new AnimationPlayer { Name = "AnimationPlayer", Deterministic = true };
        var library = Library(job.Model.Clips, names);
        // A file beside the scene, which does not name it: a map would read the clips of every model in it (ModelClips).
        if (job.Model.Clips.Count > 0) Save(library, ProjectPaths.Animations(job.Gyaml), ResourceSaver.SaverFlags.Compress);
        else player.AddAnimationLibrary("", library);
        root.AddChild(player);
        var used = new HashSet<string>(StringComparer.Ordinal);
        foreach (var part in parts)
        {
            string meshPath = ProjectPaths.Mesh(job.Gyaml, part.Name, part.Lod);
            if (!meshes.TryGetValue(meshPath, out var mesh))
            {
                mesh = MakeMesh(part, reverseWinding: true, boneCount: skeleton.GetBoneCount(),
                    mixed: materials[MaterialPath(job, part)] is ShaderMaterial);
                Save(mesh, meshPath);
                mesh.SetPathCache(meshPath);
                meshes.Add(meshPath, mesh);
            }
            string name = NodeName(part.Name, part.Lod);
            string nodeName = name;
            int n = 2;
            while (!used.Add("node:" + nodeName)) nodeName = name + "_" + n++;
            var body = new MeshInstance3D
            {
                Name = nodeName,
                Mesh = mesh,
                MaterialOverride = materials[MaterialPath(job, part)],
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            };
            ApplyRange(body, part, hasFar);
            if (skin is not null && part.Weights is { Count: > 0 })
            {
                body.Skin = skin;
                skeleton.AddChild(body);
                body.Skeleton = new NodePath("..");
            }
            else root.AddChild(body);
        }
        Own(root);
        var packed = new PackedScene();
        if (packed.Pack(root) != Error.Ok) throw new InvalidOperationException($"could not pack {job.Gyaml}");
        Save(packed, ProjectPaths.ModelScene(job.Gyaml));
        root.Free();
        GC.KeepAlive(textures);
        GC.KeepAlive(materials);
        GC.KeepAlive(meshes);
        GC.KeepAlive(library);
    }

    static Material WriteMaterial(ModelJob job, ImportedPart part, Dictionary<string, Texture2D> textures,
        IReadOnlySet<string>? failedTextures)
    {
        string path = MaterialPath(job, part);
        if (LayeredMaterial(job, part, textures, failedTextures) is { } layered)
        {
            Save(layered, path);
            layered.SetPathCache(path);
            return layered;
        }
        var material = new StandardMaterial3D { Roughness = 0.85f, ResourceName = ProjectPaths.Safe(ProjectPlan.MaterialKey(part)) };
        if (!part.DoubleSided) material.CullMode = BaseMaterial3D.CullModeEnum.Back;
        else material.CullMode = BaseMaterial3D.CullModeEnum.Disabled;
        if (part.Alpha == "mask")
        {
            material.Transparency = BaseMaterial3D.TransparencyEnum.AlphaScissor;
            material.AlphaScissorThreshold = (float)part.Cutoff;
        }
        else if (part.Alpha == "blend")
            material.Transparency = BaseMaterial3D.TransparencyEnum.Alpha;
        if (PictureOf(job, part.Texture, textures, failedTextures) is { } texture)
        {
            // Godot reads an albedo picture as sRGB by itself. AlbedoTextureForceSrgb would convert it a second time.
            material.AlbedoTexture = texture;
            // Godot takes a material's colour as sRGB and a vertex's as linear. The game's are both linear.
            if (part.Tint is { } tint) material.AlbedoColor = new Color((float)tint.X, (float)tint.Y, (float)tint.Z).LinearToSrgb();
            material.VertexColorUseAsAlbedo = part.VertexTint is not null;
            if (PictureOf(job, part.Metalness, textures, failedTextures) is { } metalness
                && PictureOf(job, part.Roughness, textures, failedTextures) is { } roughness)
            {
                material.Metallic = 1;
                material.MetallicTexture = metalness;
                material.Roughness = 1;
                material.RoughnessTexture = roughness;
            }
        }
        if (material.AlbedoTexture is null)
        {
            var (r, g, b) = FlatColour.For(part.Material, part.Texture);
            material.AlbedoColor = part.Hair is { } hair ? new Color((float)hair.X, (float)hair.Y, (float)hair.Z).LinearToSrgb() : new Color(r, g, b);
            material.Transparency = BaseMaterial3D.TransparencyEnum.Disabled;
        }
        Save(material, path);
        material.SetPathCache(path);
        return material;
    }

    static Texture2D? PictureOf(ModelJob job, string name, Dictionary<string, Texture2D> textures, IReadOnlySet<string>? failedTextures)
    {
        if (name.Length == 0 || !job.TexturePaths.TryGetValue(name, out var path) || failedTextures?.Contains(path) == true
            || !ResourceLoader.Exists(path)) return null;
        if (!textures.TryGetValue(path, out var texture)) textures.Add(path, texture = LoadUncached<Texture2D>(path));
        return texture;
    }

    /// <summary>
    /// The material of a part that blends several pictures, or null when it has just one, is see-through, or misses a
    /// picture. It is then drawn with its base picture and tint alone.
    /// </summary>
    static ShaderMaterial? LayeredMaterial(ModelJob job, ImportedPart part, Dictionary<string, Texture2D> textures,
        IReadOnlySet<string>? failedTextures)
    {
        if (part.Mix is not { } mix || part.Alpha != "opaque" && (part.Alpha != "mask" || mix.Kind != MixKind.Covered)) return null;
        Texture2D? Picture(string name) => PictureOf(job, name, textures, failedTextures);
        if (Picture(part.Texture) is not { } basePicture || mix.Pictures.Any(name => Picture(name) is null)) return null;
        static Vector3 Colour(Vec3 value) => new((float)value.X, (float)value.Y, (float)value.Z);
        static Vector4 Four(Vec4 value) => new((float)value.X, (float)value.Y, (float)value.Z, (float)value.W);
        var material = new ShaderMaterial
        {
            Shader = LayeredShader(part.DoubleSided, part.Alpha == "mask"), ResourceName = ProjectPaths.Safe(ProjectPlan.MaterialKey(part)),
        };
        void Place(string name, UvTransform uv)
        {
            if (uv == UvTransform.Identity) return;
            material.SetShaderParameter(name + "_u", new Vector3((float)uv.Xu, (float)uv.Xv, (float)uv.X));
            material.SetShaderParameter(name + "_v", new Vector3((float)uv.Yu, (float)uv.Yv, (float)uv.Y));
        }
        material.SetShaderParameter("base_picture", basePicture);
        material.SetShaderParameter("base_tint", Colour(mix.BaseTint));
        Place("base", mix.BaseUv);
        if (Picture(mix.Over) is { } over)
        {
            material.SetShaderParameter(mix.UsesSecondUvs ? "use_cover" : "use_over", true);
            if (mix.Kind == MixKind.CoveredByPaint) material.SetShaderParameter("cover_by_paint", true);
            material.SetShaderParameter("over_picture", over);
            material.SetShaderParameter("over_tint", Colour(mix.OverTint));
            material.SetShaderParameter("blend", Four(mix.Blend));
            Place("over", mix.OverUv);
            foreach (var (name, picture) in new[] { ("base_height", mix.BaseHeight), ("over_height", mix.OverHeight) })
            {
                if (Picture(picture) is not { } height) continue;
                material.SetShaderParameter("use_" + name, true);
                material.SetShaderParameter(name, height);
                if (GroundPictures.Is(picture)) material.SetShaderParameter(name + "_in_alpha", true);
            }
        }
        if (mix.Kind == MixKind.BlendPatches)
        {
            material.SetShaderParameter("use_patches", true);
            material.SetShaderParameter("patch_first", Colour(mix.PatchFirst));
            material.SetShaderParameter("patch_second", Colour(mix.PatchSecond));
            material.SetShaderParameter("patch_edge", Four(mix.Patches));
        }
        if (Picture(mix.Noise) is { } noise)
        {
            material.SetShaderParameter("noise", noise);
            Place("noise", mix.NoiseUv);
            if (mix.Kind == MixKind.Painted) material.SetShaderParameter("use_paint", true);
            else
            {
                material.SetShaderParameter("use_dirt", true);
                material.SetShaderParameter("dirt_low", Colour(mix.DirtLow));
                material.SetShaderParameter("dirt_high", Colour(mix.DirtHigh));
                material.SetShaderParameter("dirt_levels", Four(mix.DirtLevels));
                material.SetShaderParameter("dirt_amount", (float)mix.DirtAmount);
            }
            if (mix.Kind == MixKind.BlendDirtEdges)
            {
                material.SetShaderParameter("use_dirt_edges", true);
                material.SetShaderParameter("edge_high", Colour(mix.EdgeHigh));
                material.SetShaderParameter("edge_low", Colour(mix.EdgeLow));
            }
        }
        return material;
    }

    /// <summary>Models that are kept from an earlier build refer to these, so every build makes sure of them.</summary>
    static void WriteLayeredShaders()
    {
        foreach (bool masked in new[] { false, true })
        {
            LayeredShader(doubleSided: false, masked);
            LayeredShader(doubleSided: true, masked);
        }
    }

    static readonly Dictionary<string, Shader> LayeredShaders = new(StringComparer.Ordinal);

    /// <summary>The project's shader for layered materials, written first when it is missing or from an older Forge.</summary>
    static Shader LayeredShader(bool doubleSided, bool masked)
    {
        string path = ProjectPaths.LayeredShader(doubleSided, masked), code = LayeredShaderText.Code(doubleSided, masked);
        string disk = ProjectSettings.GlobalizePath(path);
        bool written = File.Exists(disk) && File.ReadAllText(disk) == code;
        if (written && LayeredShaders.TryGetValue(path, out var known) && GodotObject.IsInstanceValid(known)) return known;
        if (!written) Save(new Shader { Code = code }, path);
        return LayeredShaders[path] = LoadUncached<Shader>(path);
    }

    static string MaterialPath(ModelJob job, ImportedPart part) =>
        ProjectPlan.UsesSharedWater(part, job.TexturePaths) ? ProjectPaths.WaterMaterial : job.MaterialPaths[ProjectPlan.MaterialKey(part)];

    static void WriteWater()
    {
        if (ResourceLoader.Exists(ProjectPaths.WaterMaterial)) return;
        var material = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            AlbedoColor = new Color(0.35f, 0.55f, 0.55f, 0.2f),
            DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            Roughness = 0.85f,
        };
        Save(material, ProjectPaths.WaterMaterial);
    }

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

    static void WriteGroundHeightMap(BakedFieldHeightMap ground, string banc, MapPaths paths)
    {
        var bytes = new byte[ground.Samples.Length * sizeof(float)];
        Buffer.BlockCopy(ground.Samples, 0, bytes, 0, bytes.Length);
        if (!BitConverter.IsLittleEndian)
        {
            for (int offset = 0; offset < bytes.Length; offset += sizeof(float))
                Array.Reverse(bytes, offset, sizeof(float));
        }
        int size = BakedFieldHeightMap.Size;
        var image = Image.CreateFromData(size, size, false, Image.Format.Rf, bytes);
        image.ResourceName = "Hyrule Field Baked Ground";
        image.SetMeta("world_origin_xz", new Vector2I(BakedFieldHeightMap.Origin, BakedFieldHeightMap.Origin));
        image.SetMeta("metres_per_sample", 1);
        image.SetMeta("source_banc", banc);
        Save(image, paths.GroundHeightMap, ResourceSaver.SaverFlags.Compress);
    }

    static Resource[] AddTerrain(Node3D map, ImportedField field, ImportedPart terrain, MapPaths paths)
    {
        string disk = ProjectSettings.GlobalizePath(paths.TerrainShader);
        Directory.CreateDirectory(Path.GetDirectoryName(disk)!);
        RunJournal.Writing(disk);
        File.WriteAllText(disk, TerrainShaderText.Code);
        // Seen from its back, the ground would be lit as if the sun were under it.
        var mesh = MakeMesh(terrain, reverseWinding: true, flipV: true);
        Save(mesh, paths.TerrainMesh);
        mesh.SetPathCache(paths.TerrainMesh);
        var (material, shader) = TerrainMaterial(field, paths);
        Save(material, paths.TerrainMaterial);
        material.SetPathCache(paths.TerrainMaterial);
        var body = new TerrainAlbedo
        {
            Name = "Terrain",
            Mesh = mesh,
            MaterialOverride = material,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        map.AddChild(body);
        int triangles = terrain.Indices.Count / 3;
        int stride = triangles > 20000 ? triangles / 20000 : 1;
        var vertices = new Vector3[terrain.Positions.Count];
        for (int i = 0; i < vertices.Length; i++)
        {
            var point = terrain.Positions[i];
            vertices[i] = new Vector3((float)point.X, (float)point.Y, (float)point.Z);
        }
        var indices = new List<int>(Math.Min(triangles, 20000) * 3);
        for (int tri = 0; tri < triangles; tri += stride)
        {
            indices.Add(terrain.Indices[tri * 3]);
            indices.Add(terrain.Indices[tri * 3 + 1]);
            indices.Add(terrain.Indices[tri * 3 + 2]);
        }
        var occluder = new ArrayOccluder3D();
        occluder.SetArrays(vertices, indices.ToArray());
        Save(occluder, paths.TerrainOccluder);
        occluder.SetPathCache(paths.TerrainOccluder);
        map.AddChild(new OccluderInstance3D { Name = "TerrainOccluder", Occluder = occluder });
        return shader is null ? [mesh, material, occluder] : [mesh, material, occluder, shader];
    }

    static (Material Material, Shader? Shader) TerrainMaterial(ImportedField field, MapPaths paths)
    {
        var images = new Godot.Collections.Array<Image>();
        for (int i = 0; i < field.TerrainAlbedo.Count; i++)
        {
            var picture = Picture(field.TerrainAlbedo[i], field.Report);
            if (picture is null)
            {
                images.Clear();
                break;
            }
            images.Add(picture);
        }
        if (images.Count > 0)
        {
            var uniform = UniformLayers(images);
            if (uniform.Count == images.Count && SaveLayers(uniform, paths))
            {
                var shader = new Shader { Code = TerrainShaderText.Code };
                shader.SetPathCache(paths.TerrainShader);
                return (new ShaderMaterial { Shader = shader }, shader);
            }
            field.Report.AddReason("terrain texture array was rejected");
        }
        return (new StandardMaterial3D
        {
            AlbedoColor = new Color(0.45f, 0.38f, 0.22f),
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            Roughness = 1,
        }, null);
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

    /// <param name="gameNames">Names the bones as the game does, for a glTF of clips (<see cref="AnimationExport"/>).</param>
    internal static List<(string Original, string Unique)> AddSkeleton(Node3D root, List<ImportedBone> bones,
        bool gameNames = false)
    {
        var skeleton = new Skeleton3D { Name = "Skeleton" };
        var names = new List<(string, string)>();
        // An export maps a clip's bones back to the game's by their place, so both name them in this one way.
        var godot = ActorAnimations.GodotBoneNames(bones.Select(bone => bone.Name));
        for (int i = 0; i < bones.Count; i++)
        {
            string name = gameNames ? bones[i].Name : godot[i];
            names.Add((bones[i].Name, name));
            skeleton.AddBone(name);
        }
        for (int i = 0; i < bones.Count; i++)
        {
            var bone = bones[i];
            if (bone.Parent >= 0 && bone.Parent < bones.Count && bone.Parent != i)
                skeleton.SetBoneParent(i, bone.Parent);
            var quat = new Quaternion((float)bone.Rx, (float)bone.Ry, (float)bone.Rz, (float)bone.Rw);
            if (quat.LengthSquared() < 1e-8f) quat = Quaternion.Identity;
            else quat = quat.Normalized();
            var scale = new Vector3((float)bone.Sx, (float)bone.Sy, (float)bone.Sz);
            // Scaled in the bone's own axes, as the pose is. Basis.Scaled scales in the parent's.
            var rest = new Transform3D(new Basis(quat) * Basis.FromScale(scale), new Vector3((float)bone.Px, (float)bone.Py, (float)bone.Pz));
            skeleton.SetBoneRest(i, rest);
            skeleton.SetBonePosePosition(i, rest.Origin);
            skeleton.SetBonePoseRotation(i, quat);
            skeleton.SetBonePoseScale(i, scale);
        }
        root.AddChild(skeleton);
        return names;
    }

    internal static AnimationLibrary Library(List<ImportedClip> clips, List<(string Original, string Unique)> bones)
    {
        var library = new AnimationLibrary();
        var used = new HashSet<string>(StringComparer.Ordinal);
        var boneNames = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (original, unique) in bones) boneNames.TryAdd(original, unique);
        foreach (var clip in clips)
        {
            var animation = new Animation { Length = Math.Max(clip.FrameCount / (float)ActorAnimations.Fps, 1f / ActorAnimations.Fps) };
            animation.LoopMode = clip.Loop ? Animation.LoopModeEnum.Linear : Animation.LoopModeEnum.None;
            foreach (var track in clip.Bones)
            {
                if (!boneNames.TryGetValue(track.Bone, out var bone)) continue;
                var keys = track.Keys;
                if (keys.Count == 0) continue;
                var path = new NodePath("Skeleton:" + bone);
                int pos = animation.AddTrack(Animation.TrackType.Position3D);
                int rot = animation.AddTrack(Animation.TrackType.Rotation3D);
                int scale = animation.AddTrack(Animation.TrackType.Scale3D);
                animation.TrackSetPath(pos, path);
                animation.TrackSetPath(rot, path);
                animation.TrackSetPath(scale, path);
                float end = 0;
                foreach (var key in keys)
                {
                    float time = key.Frame / (float)ActorAnimations.Fps;
                    end = Math.Max(end, time);
                    animation.PositionTrackInsertKey(pos, time, new Vector3(key.Px, key.Py, key.Pz));
                    var quat = new Quaternion(key.Rx, key.Ry, key.Rz, key.Rw);
                    quat = quat.LengthSquared() < 1e-8f ? Quaternion.Identity : quat.Normalized();
                    animation.RotationTrackInsertKey(rot, time, quat);
                    animation.ScaleTrackInsertKey(scale, time, new Vector3(
                        key.Sx == 0 ? 1 : key.Sx, key.Sy == 0 ? 1 : key.Sy, key.Sz == 0 ? 1 : key.Sz));
                }
                if (end > animation.Length) animation.Length = end;
            }
            if (animation.GetTrackCount() == 0) continue;
            string name = ProjectPaths.Safe(clip.Name);
            if (name.Length == 0) name = "clip";
            string uniqueName = name;
            int n = 2;
            while (!used.Add(uniqueName)) uniqueName = name + "_" + n++;
            library.AddAnimation(uniqueName, animation);
        }
        library.SetMeta(ActorAnimations.FpsMeta, ActorAnimations.Fps);
        return library;
    }

    /// <summary>
    /// Every terrain layer becomes RGBA8 at one size. Mips are rebuilt when the array is created,
    /// because a PNG stores the base level. The array itself is not saved: <c>ResourceSaver</c>
    /// writes a <c>Texture2DArray</c> whose images are null on the next load.
    /// </summary>
    static Godot.Collections.Array<Image> UniformLayers(Godot.Collections.Array<Image> images)
    {
        var prepared = new List<Image>();
        foreach (var source in images)
        {
            var copy = (Image)source.Duplicate();
            if (copy.IsCompressed()) copy.Decompress();
            if (copy.GetFormat() != Image.Format.Rgba8) copy.Convert(Image.Format.Rgba8);
            if (copy.GetWidth() <= 0 || copy.GetHeight() <= 0) continue;
            prepared.Add(copy);
        }
        var uniform = new Godot.Collections.Array<Image>();
        if (prepared.Count == 0) return uniform;
        int width = prepared.Max(image => image.GetWidth());
        int height = prepared.Max(image => image.GetHeight());
        width = Math.Clamp(width, 4, 1024);
        height = Math.Clamp(height, 4, 1024);
        foreach (var image in prepared)
        {
            if (image.GetWidth() != width || image.GetHeight() != height)
                image.Resize(width, height, Image.Interpolation.Lanczos);
            if (image.HasMipmaps()) image.ClearMipmaps();
            uniform.Add(image);
        }
        return uniform;
    }

    static bool SaveLayers(Godot.Collections.Array<Image> layers, MapPaths paths)
    {
        for (int i = 0; i < layers.Count; i++)
        {
            string disk = ProjectSettings.GlobalizePath(paths.TerrainLayer(i));
            Directory.CreateDirectory(Path.GetDirectoryName(disk)!);
            RunJournal.Writing(disk);
            if (layers[i].SavePng(disk) != Error.Ok) return false;
        }
        return true;
    }

    public static int Probe(bool load)
    {
        string arrayPath = "res://maps/HyruleField/probe-array.res";
        string png = ProjectSettings.GlobalizePath("res://maps/HyruleField/probe.png");
        if (!load)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(png)!);
            var image = Image.CreateEmpty(8, 8, false, Image.Format.Rgba8);
            image.Fill(new Color(0.2f, 0.4f, 0.6f));
            var layers = new Godot.Collections.Array<Image> { image, (Image)image.Duplicate() };
            var array = new Texture2DArray();
            if (array.CreateFromImages(layers) != Error.Ok) throw new InvalidOperationException("rgba array rejected");
            Save(array, arrayPath);
            if (image.SavePng(png) != Error.Ok) throw new InvalidOperationException("png save failed");
            GD.Print("probe saved");
            return 0;
        }
        GD.Print(Describe("array", arrayPath));
        var loaded = Image.LoadFromFile(png);
        GD.Print(loaded is null || loaded.IsEmpty() ? "probe png image null" : $"probe png image ok {loaded.GetWidth()}x{loaded.GetHeight()}");
        if (loaded is not null && !loaded.IsEmpty())
        {
            var layers = new Godot.Collections.Array<Image> { loaded };
            var rebuilt = new Texture2DArray();
            Error error = rebuilt.CreateFromImages(layers);
            GD.Print(error == Error.Ok && rebuilt.GetLayers() == 1 && rebuilt.GetWidth() == 8
                ? $"probe bind ok {rebuilt.GetWidth()}x{rebuilt.GetHeight()} layers {rebuilt.GetLayers()}"
                : $"probe bind failed {error} layers {rebuilt.GetLayers()}");
        }
        return 0;
    }

    static string Describe(string label, string path)
    {
        var array = ResourceLoader.Load<Texture2DArray>(path, cacheMode: ResourceLoader.CacheMode.Ignore);
        if (array is null) return $"probe {label} missing";
        var image = array.GetLayerData(0);
        string state = image is null || image.IsEmpty() ? "image null" : $"image ok {image.GetWidth()}x{image.GetHeight()}";
        return $"probe {label} layers {array.GetLayers()} {state}";
    }

    static void ApplyRange(GeometryInstance3D body, ImportedPart part, bool hasFar)
    {
        if (hasFar && part.Lod == 0)
        {
            body.VisibilityRangeEnd = EditorRig.LodNearEnd;
            body.VisibilityRangeEndMargin = 0;
            body.VisibilityRangeFadeMode = GeometryInstance3D.VisibilityRangeFadeModeEnum.Disabled;
        }
        else if (part.Lod > 0)
        {
            body.VisibilityRangeBegin = EditorRig.LodNearEnd;
            body.VisibilityRangeBeginMargin = 0;
            body.VisibilityRangeEnd = EditorRig.LodFarEnd;
            body.VisibilityRangeFadeMode = GeometryInstance3D.VisibilityRangeFadeModeEnum.Disabled;
        }
    }

    static ArrayMesh MakeMesh(ImportedPart part, bool reverseWinding = false, int boneCount = 0, bool flipV = false,
        bool mixed = false)
    {
        var vertices = new Vector3[part.Positions.Count];
        for (int i = 0; i < vertices.Length; i++)
        {
            var point = part.Positions[i];
            vertices[i] = new Vector3((float)point.X, (float)point.Y, (float)point.Z);
        }
        Vector2[]? uvs = null;
        if (part.Uvs is { Count: > 0 } && part.Uvs.Count == part.Positions.Count)
        {
            uvs = new Vector2[part.Uvs.Count];
            for (int i = 0; i < uvs.Length; i++)
            {
                var uv = part.Uvs[i];
                uvs[i] = new Vector2((float)uv.U, flipV ? 1f - (float)uv.V : (float)uv.V);
            }
        }
        Vector3[]? normals = null;
        if (part.Normals is { Count: > 0 } && part.Normals.Count == part.Positions.Count)
        {
            normals = new Vector3[part.Normals.Count];
            for (int i = 0; i < normals.Length; i++)
            {
                var normal = part.Normals[i];
                normals[i] = new Vector3((float)normal.X, (float)normal.Y, (float)normal.Z);
            }
        }
        Vector2[]? uv2 = null;
        Color[]? colors = null;
        if (part.MaterialLayers is { Count: > 0 } && part.MaterialLayers.Count == part.Positions.Count)
        {
            uv2 = new Vector2[part.MaterialLayers.Count];
            colors = new Color[part.MaterialLayers.Count];
            for (int i = 0; i < uv2.Length; i++)
            {
                float other = part.MaterialLayerB is { Count: > 0 } && i < part.MaterialLayerB.Count ? part.MaterialLayerB[i] : -1;
                float mix = part.MaterialBlend is { Count: > 0 } && i < part.MaterialBlend.Count ? part.MaterialBlend[i] : 0;
                uv2[i] = new Vector2(part.MaterialLayers[i], other);
                colors[i] = new Color(mix, (part.MaterialCorner?[i] ?? 0) / 2f, 0, 1);
            }
        }
        else if (mixed)
        {
            // A mesh without painted colours blends in the middle, and has no dirt and all of its paint.
            var plain = part.Mix?.Kind is MixKind.Painted or MixKind.CoveredByPaint ? new Color(1, 1, 1) : new Color(0.5f, 0, 0.5f, 0.5f);
            colors = Enumerable.Range(0, vertices.Length).Select(i => part.MixColours?[i] is { } colour
                ? new Color((float)colour.X, (float)colour.Y, (float)colour.Z, (float)colour.W) : plain).ToArray();
            // Turned over like the first set.
            if (part.OverUvs?.Count == vertices.Length)
                uv2 = part.OverUvs.Select(uv => new Vector2((float)uv.U, flipV ? 1f - (float)uv.V : (float)uv.V)).ToArray();
        }
        else if (part.VertexTint is { } tint && tint.Count == part.Positions.Count)
            colors = tint.Select(colour => new Color((float)colour.X, (float)colour.Y, (float)colour.Z)).ToArray();
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = vertices;
        var indices = part.Indices.ToArray();
        // BFRES actor meshes and the terrain face counterclockwise. Godot culls the opposite side.
        if (reverseWinding)
            for (int i = 0; i + 2 < indices.Length; i += 3)
                (indices[i + 1], indices[i + 2]) = (indices[i + 2], indices[i + 1]);
        arrays[(int)Mesh.ArrayType.Index] = indices;
        if (uvs is not null) arrays[(int)Mesh.ArrayType.TexUV] = uvs;
        if (uv2 is not null) arrays[(int)Mesh.ArrayType.TexUV2] = uv2;
        if (colors is not null) arrays[(int)Mesh.ArrayType.Color] = colors;
        if (normals is not null) arrays[(int)Mesh.ArrayType.Normal] = normals;
        var flags = (Mesh.ArrayFormat)0;
        if (part.Weights is { Count: > 0 } && part.Weights.Count == part.Positions.Count)
        {
            bool eight = part.Weights.Any(skin => skin.HasExtraInfluences);
            int slots = eight ? 8 : 4;
            if (eight) flags = Mesh.ArrayFormat.FlagUse8BoneWeights;
            var bones = new int[part.Weights.Count * slots];
            var weights = new float[part.Weights.Count * slots];
            for (int i = 0; i < part.Weights.Count; i++)
            {
                var skin = part.Weights[i];
                int at = i * slots;
                int Bone(int index) => boneCount > 0 && (uint)index >= (uint)boneCount ? 0 : index;
                bones[at] = Bone(skin.A);
                bones[at + 1] = Bone(skin.B);
                bones[at + 2] = Bone(skin.C);
                bones[at + 3] = Bone(skin.D);
                weights[at] = skin.Wa;
                weights[at + 1] = skin.Wb;
                weights[at + 2] = skin.Wc;
                weights[at + 3] = skin.Wd;
                if (!eight) continue;
                bones[at + 4] = Bone(skin.E);
                bones[at + 5] = Bone(skin.F);
                bones[at + 6] = Bone(skin.G);
                bones[at + 7] = Bone(skin.H);
                weights[at + 4] = skin.We;
                weights[at + 5] = skin.Wf;
                weights[at + 6] = skin.Wg;
                weights[at + 7] = skin.Wh;
            }
            arrays[(int)Mesh.ArrayType.Bones] = bones;
            arrays[(int)Mesh.ArrayType.Weights] = weights;
        }
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays, flags: flags);
        return mesh;
    }

    static bool SaveTexture(CompressedTexture image, string resPath, LoadReport report)
    {
        using var picture = Picture(image, report);
        if (picture is null) return false;
        using var texture = ImageTexture.CreateFromImage(picture);
        texture.ResourceName = image.Name;
        Save(texture, resPath);
        return true;
    }

    static Image? Picture(CompressedTexture image, LoadReport report)
    {
        image = SeeThrough.ForGodot(image);
        var format = image.Codec switch
        {
            GpuCodec.Bc7 => Image.Format.BptcRgba,
            GpuCodec.Bc6 when image.FormatId == 0x1F0A => Image.Format.BptcRgbfu,
            GpuCodec.Bc6 when image.FormatId == 0x1F05 => Image.Format.BptcRgbf,
            GpuCodec.Bc1 => Image.Format.Dxt1,
            GpuCodec.Bc3 => Image.Format.Dxt5,
            GpuCodec.Bc4 => Image.Format.RgtcR,
            GpuCodec.Bc5 => Image.Format.RgtcRg,
            GpuCodec.Rgba8 => Image.Format.Rgba8,
            GpuCodec.Astc when image.BlockW == 4 && image.BlockH == 4 => Image.Format.Astc4X4,
            GpuCodec.Astc when image.BlockW == 8 && image.BlockH == 8 => Image.Format.Astc8X8,
            _ => (Image.Format?)null,
        };
        if (format is null || image.Blocks.Length == 0)
        {
            report.AddReason($"{image.Name}: {image.Codec} is not uploaded");
            report.TexturesFailed++;
            return null;
        }
        bool pixels = image.Codec == GpuCodec.Rgba8;
        int blockW = image.BlockW > 0 ? image.BlockW : pixels ? 1 : 4;
        int blockH = image.BlockH > 0 ? image.BlockH : blockW;
        int bytes = image.BytesPerBlock > 0 ? image.BytesPerBlock : pixels ? 4 : 16;
        int mip0 = MipChain.LevelBytes(image.Width, image.Height, blockW, blockH, bytes, pixels);
        if (image.Blocks.Length < mip0)
        {
            report.AddReason($"{image.Name}: mip 0 has {image.Blocks.Length} bytes, needs {mip0}");
            report.TexturesFailed++;
            return null;
        }
        bool chain = image.Blocks.Length > mip0;
        byte[] data = chain
            ? MipChain.Fit(image.Width, image.Height, blockW, blockH, bytes, pixels, image.Blocks)
            : image.Blocks.AsSpan(0, mip0).ToArray();
        var picture = Image.CreateFromData(image.Width, image.Height, chain, format.Value, data);
        if (picture is not null && !picture.IsEmpty()) return picture;
        picture?.Dispose();
        report.AddReason($"{image.Name}: Godot rejected the image data");
        report.TexturesFailed++;
        return null;
    }

    internal static void Save(Resource resource, string resPath, ResourceSaver.SaverFlags flags = ResourceSaver.SaverFlags.None)
    {
        string disk = ProjectSettings.GlobalizePath(resPath);
        Directory.CreateDirectory(Path.GetDirectoryName(disk)!);
        RunJournal.Writing(disk);
        Error err = ResourceSaver.Save(resource, resPath, flags);
        if (err != Error.Ok) throw new InvalidOperationException($"save {resPath} returned {err}");
    }

    static T LoadUncached<T>(string resPath) where T : Resource
    {
        // Avoid resurrecting a cached native resource whose .NET wrapper is awaiting finalization.
        var loaded = ResourceLoader.Load<T>(resPath, cacheMode: ResourceLoader.CacheMode.IgnoreDeep)
            ?? throw new InvalidOperationException($"could not load {resPath}");
        loaded.SetPathCache(resPath);
        return loaded;
    }

    static void Own(Node root)
    {
        var stack = new Stack<Node>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            var node = stack.Pop();
            foreach (var child in node.GetChildren())
            {
                if (child.Owner is null) child.Owner = root;
                stack.Push(child);
            }
        }
    }

    internal static Transform3D ToTransform(double[] matrix) => new(
        new Basis(
            new Vector3((float)matrix[0], (float)matrix[4], (float)matrix[8]),
            new Vector3((float)matrix[1], (float)matrix[5], (float)matrix[9]),
            new Vector3((float)matrix[2], (float)matrix[6], (float)matrix[10])),
        new Vector3((float)matrix[3], (float)matrix[7], (float)matrix[11]));

    static string NodeName(string name, int lod)
    {
        string safe = ProjectPaths.Safe(name);
        if (safe.Length == 0) safe = "part";
        return lod == 0 ? safe : safe + "_lod" + lod;
    }

    static string FirstModel()
    {
        var dir = DirAccess.Open("res://models");
        if (dir is null) return "";
        dir.ListDirBegin();
        while (true)
        {
            string folder = dir.GetNext();
            if (folder.Length == 0) return "";
            if (!dir.CurrentIsDir() || folder.StartsWith('.')) continue;
            string scene = $"res://models/{folder}/{folder}.tscn";
            if (ResourceLoader.Exists(scene)) return scene;
        }
    }

    static int Count<T>(Node node) where T : Node
    {
        int count = node is T ? 1 : 0;
        foreach (var child in node.GetChildren()) count += Count<T>(child);
        return count;
    }

    static T? Find<T>(Node node) where T : Node
    {
        if (node is T found) return found;
        foreach (var child in node.GetChildren())
        {
            var nested = Find<T>(child);
            if (nested is not null) return nested;
        }
        return null;
    }
}
