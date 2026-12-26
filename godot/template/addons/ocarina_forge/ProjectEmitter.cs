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
            // As the asset library's: undone with the maps when one is being added.
            using var step = RunJournal.Step(projectDir);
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
