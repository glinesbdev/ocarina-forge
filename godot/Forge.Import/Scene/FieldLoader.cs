namespace OcarinaForge.Import;

public sealed class FieldActor
{
    public ActorPlacement Placement { get; init; } = new();
    public string ModelPath { get; init; } = "";
    public ImportedModel? Model { get; init; }
    public Dictionary<string, CompressedTexture> Textures { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Romfs path for each texture name. A pack member is <c>archive#member</c>.</summary>
    public Dictionary<string, string> TextureSources { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    public string Note { get; init; } = "";
    /// <summary>The project already holds this actor's model, so it was not loaded.</summary>
    public bool InProject { get; init; }
}

public sealed class ImportedField
{
    public string Banc { get; init; } = "";
    public string Scene { get; set; } = "";
    public List<FieldActor> Actors { get; init; } = new();
    public ImportedPart? Terrain { get; set; }
    public Func<BakedFieldHeightMap, ImportedPart>? RebuildTerrain { get; set; }
    /// <summary>Where each MaterialAlb index the ground can use is in <see cref="TerrainAlbedo"/>, -1 when it is not.</summary>
    Dictionary<int, int> TerrainLayers { get; set; } = new();

    /// <summary>The terrain on a finer ground, its materials numbered as in <see cref="TerrainAlbedo"/>.</summary>
    public ImportedPart? TerrainWithBakedGround(BakedFieldHeightMap ground)
    {
        if (RebuildTerrain?.Invoke(ground) is not { } part) return Terrain;
        Renumber(part, layer => TerrainLayers.GetValueOrDefault(layer, -1));
        return part;
    }

    /// <summary>Sets where each MaterialAlb index of the ground is, for the terrain here and any built from it later.</summary>
    public void NumberTerrainLayers(Dictionary<int, int> places)
    {
        TerrainLayers = places;
        Renumber(Terrain, layer => places.GetValueOrDefault(layer, -1));
    }

    /// <summary>Follows a change to <see cref="TerrainAlbedo"/>: the new place of each old one, -1 when it is gone.</summary>
    public void MoveTerrainLayers(int[] next)
    {
        int Move(int layer) => layer >= 0 && layer < next.Length ? next[layer] : -1;
        TerrainLayers = TerrainLayers.ToDictionary(pair => pair.Key, pair => Move(pair.Value));
        Renumber(Terrain, Move);
    }

    static void Renumber(ImportedPart? part, Func<int, int> next)
    {
        foreach (var layers in new[] { part?.MaterialLayers, part?.MaterialLayerB })
            for (int i = 0; i < layers?.Count; i++)
                layers[i] = next(layers[i]);
    }

    public List<string> Notes { get; init; } = new();
    public long GeometryBytes { get; set; }
    public long Bc7Bytes { get; set; }
    public int Drawables { get; set; }
    public LoadReport Report { get; set; } = new();
    /// <summary>MaterialAlb layers in shader-index order, still ASTC until the viewer transcodes them.</summary>
    public List<CompressedTexture> TerrainAlbedo { get; set; } = new();
    /// <summary>The leaves the game grows on the map's trees, which no model holds.</summary>
    public ImportedFoliage? Foliage { get; set; }
    /// <summary>Romfs paths the terrain mesh was built from: param, TSCB, height, mate, MaterialAlb.</summary>
    public List<string> TerrainSources { get; } = new();
}

public static class FieldLoader
{
    public const string DefaultBanc = "Banc/HyruleField/HyruleField_Child_Static.bcett.byml.zs";

    public static string? FindBanc(DumpFolder dump, string? banc = null)
    {
        string relative = string.IsNullOrWhiteSpace(banc) ? DefaultBanc : banc.Replace('\\', '/');
        if (dump.Exists(relative)) return relative;
        string other = relative.EndsWith(".zs", StringComparison.Ordinal) ? relative[..^3] : relative + ".zs";
        return dump.Exists(other) ? other : null;
    }

    public static IEnumerable<(string Path, string Kind)> PlacementSources(DumpFolder dump, string banc)
    {
        int suffix = banc.IndexOf(".bcett", StringComparison.Ordinal);
        if (suffix < 0) suffix = banc.Length;
        string name = banc[..suffix];
        if (!name.EndsWith("_Static", StringComparison.Ordinal) && !name.EndsWith("_Dynamic", StringComparison.Ordinal))
        {
            yield return (banc, "static");
            yield break;
        }
        string stem = name[..name.LastIndexOf('_')];
        foreach (string kind in new[] { "Static", "Dynamic" })
            if (FindBanc(dump, stem + "_" + kind + banc[suffix..]) is { } path)
                yield return (path, kind.ToLowerInvariant());
    }

    public static List<ActorPlacement> ReadPlacements(DumpFolder dump, string banc) => PlacementSources(dump, banc)
        .SelectMany(source => ActorList.Read(dump.ReadByml(source.Path), source.Kind)).ToList();

    /// <param name="inProject">Actors whose models need no loading because the project already holds them.</param>
    /// <param name="reading">
    /// Told before each model how many came before it, and of how many. Once more when all are read.
    /// </param>
    public static ImportedField Load(DumpFolder dump, string? banc = null, bool includeAnimations = false,
        bool rebakeTerrain = false, Func<string, bool>? inProject = null, Action<int, int>? reading = null)
    {
        string relative = FindBanc(dump, banc)
            ?? throw new ImportException($"placement file is not in this dump: {banc ?? DefaultBanc}");
        var field = new ImportedField { Banc = relative };
        var placements = ReadPlacements(dump, relative);
        LoadModels(dump, placements, field, includeAnimations, inProject, reading);
        TryTerrain(dump, relative, placements, field, rebakeTerrain);
        field.Foliage = FoliageLeaves.Load(dump, relative, field.Notes);
        long geom = 0;
        long bc7 = 0;
        int drawables = 0;
        var seenTex = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var actor in field.Actors)
        {
            if (actor.Model is null) continue;
            drawables++;
            foreach (var part in actor.Model.Parts)
            {
                if (part.Lod > 1 || part.OmitReason.Length > 0) continue;
                geom += part.Positions.Count * 12L + part.Indices.Count * 4L;
            }
            foreach (var (name, image) in actor.Textures)
            {
                if (!seenTex.Add(actor.ModelPath + "|" + name)) continue;
                if (image.Codec == GpuCodec.Bc7) bc7 += image.Blocks.Length;
            }
        }
        if (field.Terrain is not null)
            geom += field.Terrain.Positions.Count * 12L + field.Terrain.Indices.Count * 4L;
        field.GeometryBytes = geom;
        field.Bc7Bytes = bc7;
        field.Drawables = drawables;
        foreach (string note in field.Notes)
            field.Report.AddReason(note);
        return field;
    }

    /// <summary>
    /// The models of actors on their own, without a map. Each is loaded as a map that places it would load it.
    /// An actor whose model cannot be found has no <see cref="FieldActor.Model"/>.
    /// </summary>
    /// <param name="animations">Also read the models' animations, which a picture of them does not need.</param>
    /// <param name="reading">Told before each model is read how many are and how many there are, and once more when all are.</param>
    public static ImportedField LoadActors(DumpFolder dump, IEnumerable<string> gyamls, bool animations = true, Action<int, int>? reading = null)
    {
        var field = new ImportedField();
        LoadModels(dump, gyamls.Select(gyaml => new ActorPlacement { Gyaml = gyaml, Draw = true }), field,
            includeAnimations: animations, reading: reading);
        return field;
    }

    static void LoadModels(DumpFolder dump, IEnumerable<ActorPlacement> placements, ImportedField field,
        bool includeAnimations, Func<string, bool>? inProject = null, Action<int, int>? reading = null)
    {
        var toRead = reading is null ? [] : placements.Where(placement => placement.Draw)
            .Select(placement => placement.Gyaml).ToHashSet(StringComparer.Ordinal);
        if (inProject is not null) toRead.RemoveWhere(gyaml => inProject(gyaml));
        int models = toRead.Count;
        var cache = new Dictionary<string, (string Path, ImportedModel Model)>(StringComparer.Ordinal);
        var texturesByModel = new Dictionary<string, Dictionary<string, CompressedTexture>>(StringComparer.Ordinal);
        var sourcesByModel = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
        var library = new TextureLibrary(dump);
        var animations = includeAnimations ? new AnimationLocator(dump) : null;
        foreach (var placement in placements)
        {
            if (!placement.Draw)
            {
                field.Report.ActorsSkipped++;
                field.Actors.Add(new FieldActor { Placement = placement, Note = placement.SkipReason });
                continue;
            }
            if (inProject?.Invoke(placement.Gyaml) == true)
            {
                field.Report.ActorsLoaded++;
                field.Actors.Add(new FieldActor { Placement = placement, InProject = true });
                continue;
            }
            if (!cache.TryGetValue(placement.Gyaml, out var resolved))
            {
                if (toRead.Remove(placement.Gyaml)) reading?.Invoke(models - toRead.Count - 1, models);
                var found = ModelLocator.Find(dump, placement.Gyaml, field.Notes);
                if (found is null)
                {
                    field.Report.Miss(placement.Gyaml);
                    field.Actors.Add(new FieldActor { Placement = placement, Note = $"no model for {placement.Gyaml}" });
                    continue;
                }
                foreach (string note in found.Model.Notes)
                {
                    field.Report.ShapesFailed++;
                    field.Report.AddReason(note);
                }
                animations?.Attach(placement.Gyaml, found, field.Notes);
                found.Model.Settle();
                resolved = (found.Path, found.Model);
                cache[placement.Gyaml] = resolved;
                foreach (var part in resolved.Model.Parts)
                {
                    if (part.OmitReason.Length == 0) continue;
                    if (part.OmitReason.Contains("slab", StringComparison.Ordinal)
                        || part.OmitReason.Contains("terrain proxy", StringComparison.Ordinal)
                        || part.OmitReason.Contains("bounds", StringComparison.Ordinal))
                        field.Report.NoteOmitted($"{placement.Gyaml} {part.Name}/{part.Material}: {part.OmitReason}");
                }
            }
            if (!texturesByModel.TryGetValue(placement.Gyaml, out var textures))
            {
                var (foundTextures, sources) = ReadTextures(library, resolved.Model, resolved.Path, placement.Gyaml, field.Report);
                textures = foundTextures;
                texturesByModel[placement.Gyaml] = textures;
                sourcesByModel[placement.Gyaml] = sources;
            }
            sourcesByModel.TryGetValue(placement.Gyaml, out var textureSources);
            field.Report.ActorsLoaded++;
            field.Actors.Add(new FieldActor
            {
                Placement = placement,
                ModelPath = resolved.Path,
                Model = resolved.Model,
                Textures = textures,
                TextureSources = textureSources ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase),
            });
        }
        reading?.Invoke(models, models);
    }

    public static (Dictionary<string, CompressedTexture> Textures, Dictionary<string, string> Sources) ReadTextures(
        TextureLibrary library, ImportedModel model, string path, string actor, LoadReport report)
    {
        foreach (string imageName in model.Images.Keys)
            model.ImageSources.TryAdd(imageName, path);
        library.AttachCompanions(model, path, actor);
        var textures = new Dictionary<string, CompressedTexture>(StringComparer.OrdinalIgnoreCase);
        var sources = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var hints = TextureLibrary.Hints(actor, path, model.Name);
        var metal = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        foreach (var part in model.Parts)
        {
            if (part.OmitReason.Length > 0 || part.Helper.Length > 0 || part.Lod != 0 && part.Lod != 1) continue;
            if (part.Texture.Length == 0)
            {
                report.MaterialsUnbound++;
                continue;
            }
            if (part.Metalness.Length > 0)
            {
                if (!metal.TryGetValue(part.Metalness, out bool found))
                    metal[part.Metalness] = found = library.Find(model, part.Metalness, hints) is { } map && MaterialMetal.HasMetal(map);
                if (!found || part.Mix is not null) part.Metalness = part.Roughness = "";
            }
            string[] pictures = [part.Texture, .. part.Mix?.Pictures ?? [], part.Metalness, part.Roughness];
            foreach (string texture in pictures.Where(name => name.Length > 0))
            {
                if (textures.ContainsKey(texture)) continue;
                var image = library.Find(model, texture, hints);
                if (image is null) report.MissTexture(texture);
                else
                {
                    textures[texture] = image;
                    sources[texture] = library.LastSource;
                }
            }
        }
        return (textures, sources);
    }

    static void TryTerrain(DumpFolder dump, string banc, List<ActorPlacement> placements, ImportedField field, bool rebakeTerrain)
    {
        Dictionary<string, object?>? document = null;
        foreach (string stem in TerrainMesh.LevelStems(banc))
        {
            foreach (string relative in ParamCandidates(stem))
            {
                if (!dump.Exists(relative)) continue;
                document = ReadParam(dump, relative, field.Notes, new HashSet<string>(), 0);
                if (document is not null) field.TerrainSources.Add(relative.Replace('\\', '/'));
                break;
            }
            if (document is not null) break;
        }
        string scene = document?.GetValueOrDefault("TerrainSceneName") as string ?? "";
        var scenes = new List<string>();
        foreach (string text in new[] { scene }.Concat(TerrainMesh.LevelStems(banc)))
            if (text.Length > 0 && !scenes.Contains(text)) scenes.Add(text);
        string tscb = "";
        foreach (string item in scenes)
        {
            foreach (string relative in TscbCandidates(item))
            {
                if (dump.Exists(relative)) { tscb = relative; break; }
            }
            if (tscb.Length > 0) break;
        }
        var clip = TerrainMesh.ActorClip(placements.Select(item => (item.X, item.Z)));
        var grounds = new List<GroundTiles>();
        if (tscb.Length > 0)
        {
            field.Scene = scene.Length > 0 ? scene : Path.GetFileNameWithoutExtension(tscb).Replace(".tscb", "");
            field.TerrainSources.Add(tscb.Replace('\\', '/'));
            string folder = Path.GetDirectoryName(tscb.Replace('\\', '/'))?.Replace('\\', '/') ?? "TerrainArc";
            grounds.Add(ReadTiles(dump, dump.Read(tscb), folder, field.Scene, Origin(document), clip, field));
        }
        else if (scene.Length > 0) field.Notes.Add($"GameBancParam names terrain scene {scene}, but no TSCB was found");
        int own = grounds.Count;
        foreach (var actor in placements)
        {
            if (TerrainOfActor(dump, actor.Gyaml, field.Notes) is not { } ground) continue;
            field.TerrainSources.Add(ground.Source);
            if (actor.Rx != 0 || actor.Ry != 0 || actor.Rz != 0 || actor.Sx != 1 || actor.Sy != 1 || actor.Sz != 1)
                field.Notes.Add($"{actor.Gyaml}: the ground is moved to its place, but not turned or scaled");
            grounds.Add(ReadTiles(dump, ground.Index, "TerrainArc", actor.Gyaml, (actor.X, actor.Y, actor.Z), clip, field));
        }
        if (grounds.All(ground => ground.Tiles.Count == 0)) return;
        // The finer heights are those of the map's own ground. One that an actor brings lies above or below it.
        ImportedPart Join(Func<double, double, double?>? baked) => TerrainMesh.Join(grounds
            .Select((ground, index) => TerrainMesh.Build(ground.Tiles, ground.Scale, ground.HeightScale, ground.Origin, clip, ground.Steps, index < own ? baked : null))
            .ToList());
        field.Terrain = Join(null);
        if (rebakeTerrain) field.RebuildTerrain = ground => Join(ground.Sample);
        int tiles = grounds.Sum(ground => ground.Tiles.Count), withGrid = grounds.Sum(ground => ground.WithGrid);
        if (withGrid == 0)
            field.Report.AddReason("terrain has no material grid; albedo stays the flat colour");
        else
        {
            // The finer ground has more points, and some have materials the coarse one never meets.
            var finer = rebakeTerrain && BakedFieldHeightMap.Sources(dump, banc).Length > 0 ? Join((_, _) => null) : null;
            AttachTerrainAlbedo(dump, field, finer, withGrid, tiles);
        }
    }

    sealed record GroundTiles(List<TerrainMesh.Tile> Tiles, double Scale, double HeightScale, (double X, double Y, double Z) Origin,
        IReadOnlyDictionary<string, int> Steps, int WithGrid);

    static GroundTiles ReadTiles(DumpFolder dump, byte[] index, string folder, string scene, (double X, double Y, double Z) origin,
        (double X0, double Z0, double X1, double Z1)? clip, ImportedField field)
    {
        var (scale, heightScale, tiles) = TerrainMesh.ReadTscb(index);
        var focus = clip is { } window ? ((window.X0 + window.X1) / 2, (window.Z0 + window.Z1) / 2) : (origin.X, origin.Z);
        var steps = TerrainMesh.SampleSteps(tiles, scale, origin, focus);
        var built = new List<TerrainMesh.Tile>();
        int withGrid = 0;
        foreach (var tile in tiles)
        {
            string path = HeightPath(dump, folder, scene, tile.Name);
            if (path.Length == 0) continue;
            field.TerrainSources.Add(path.Replace('\\', '/'));
            try
            {
                var payload = TerrainMesh.UnpackHght(dump.Read(path), dump.Dictionaries);
                TerrainMesh.MateGrid? mate = null;
                foreach (string matePath in new[]
                {
                    $"{folder}/{scene}/{tile.Name}.mate.zs",
                    $"{folder}/{scene}/{tile.Name}.mate",
                    $"TerrainArc/{scene}/{tile.Name}.mate.zs",
                    $"TerrainArc/{scene}/{tile.Name}.mate",
                })
                {
                    if (!dump.Exists(matePath)) continue;
                    field.TerrainSources.Add(matePath.Replace('\\', '/'));
                    try { mate = TerrainMesh.ReadMateGrid(dump.Read(matePath), dump.Dictionaries); }
                    catch (ImportException) { mate = null; }
                    break;
                }
                if (mate is not null) withGrid++;
                built.Add(new TerrainMesh.Tile
                {
                    Name = tile.Name,
                    CenterX = tile.X,
                    CenterZ = tile.Z,
                    Edge = tile.Edge,
                    Heights = TerrainMesh.DecodeHeights(payload),
                    Layers = mate?.Chosen,
                    LayerB = mate?.Other,
                    Blend = mate?.Weight,
                    Holes = mate?.Holes,
                });
            }
            catch (ImportException exc)
            {
                field.Notes.Add($"{tile.Name}: {exc.Message}");
            }
        }
        TerrainMesh.AddFloor(built, scale, heightScale);
        return new GroundTiles(built, scale, heightScale, origin, steps, withGrid);
    }

    /// <summary>
    /// The terrain an actor is, or null for any other actor: a map's further grounds, such as the bed of Zora's Domain, are
    /// placed like props. The actor's pack holds the index, and its tiles are in the folder of its name.
    /// </summary>
    static (byte[] Index, string Source)? TerrainOfActor(DumpFolder dump, string gyaml, List<string> notes)
    {
        if (gyaml.Length == 0 || !dump.Files($"TerrainArc/{gyaml}", "*.hght*").Any()) return null;
        string pack = $"Pack/Actor/{gyaml}.pack.zs", index = $"TerrainArc/{gyaml}.tscb";
        try
        {
            if (dump.Exists(pack) && new SarcArchive(dump.Read(pack)).TryRead(index, out byte[] data)) return (data, $"{pack}#{index}");
            notes.Add($"{gyaml}: no terrain index in its pack");
        }
        catch (ImportException exc) { notes.Add($"{gyaml}: {exc.Message}"); }
        return null;
    }

    static void AttachTerrainAlbedo(DumpFolder dump, ImportedField field, ImportedPart? finer, int withGrid, int tiles)
    {
        var part = field.Terrain;
        if (part?.MaterialLayers is null)
        {
            field.Report.AddReason($"terrain mate: {withGrid} of {tiles} tiles decoded, none of the drawn samples had a layer");
            return;
        }
        var used = new[] { part.MaterialLayers, part.MaterialLayerB, finer?.MaterialLayers, finer?.MaterialLayerB }
            .SelectMany(source => source ?? []).Where(layer => layer >= 0).Distinct().ToList();
        string path = GroundPictures.File(dump);
        if (path.Length > 0) field.TerrainSources.Add(path);
        if (path.Length == 0)
        {
            field.Report.AddReason("Tex/MaterialAlb.bntx is not in this dump");
            return;
        }
        List<CompressedTexture?> layers;
        try { layers = BntxReader.ReadLayers(dump.Read(path)); }
        catch (ImportException exc)
        {
            field.Report.AddReason($"MaterialAlb: {exc.Message}");
            return;
        }
        var chosen = new List<CompressedTexture>();
        var map = new Dictionary<int, int>();
        foreach (int index in used)
        {
            CompressedTexture? image = index >= 0 && index < layers.Count ? layers[index] : null;
            if (image is null)
            {
                map[index] = -1;
                continue;
            }
            map[index] = chosen.Count;
            chosen.Add(image);
        }
        field.NumberTerrainLayers(map);
        field.TerrainAlbedo = chosen;
        if (chosen.Count == 0)
            field.Report.AddReason("MaterialAlb had none of the layers the material grid asked for");
        else
            field.Report.AddReason($"terrain albedo: {chosen.Count} MaterialAlb layers, ASTC until transcode ({withGrid} of {tiles} tiles had a grid)");
    }

    static string HeightPath(DumpFolder dump, string folder, string scene, string name)
    {
        foreach (string relative in new[]
        {
            $"{folder}/{scene}/{name}.hght.zs",
            $"{folder}/{scene}/{name}.hght",
            $"TerrainArc/{scene}/{name}.hght.zs",
            $"TerrainArc/{scene}/{name}.hght",
        })
        {
            if (dump.Exists(relative)) return relative;
        }
        return "";
    }

    internal static Dictionary<string, object?>? ReadParam(DumpFolder dump, string relative, List<string> notes, HashSet<string> seen, int depth)
    {
        if (depth > 8 || !seen.Add(relative) || !dump.Exists(relative)) return null;
        if (dump.ReadByml(relative) is not Dictionary<string, object?> document) return null;
        if (document.GetValueOrDefault("$parent") is string parent && parent.Trim().Length > 0)
        {
            foreach (string path in ParentPaths(parent))
            {
                var loaded = ReadParam(dump, path, notes, seen, depth + 1);
                if (loaded is null) continue;
                document = Merge(loaded, document);
                break;
            }
        }
        return document;
    }

    static Dictionary<string, object?> Merge(Dictionary<string, object?> parent, Dictionary<string, object?> child)
    {
        var merged = new Dictionary<string, object?>(parent);
        foreach (var (key, value) in child)
        {
            if (key == "$parent") continue;
            if (value is Dictionary<string, object?> childDict && merged.GetValueOrDefault(key) is Dictionary<string, object?> parentDict)
                merged[key] = Merge(parentDict, childDict);
            else merged[key] = value;
        }
        return merged;
    }

    static List<string> ParentPaths(string text)
    {
        string path = text.Trim().Replace('\\', '/');
        if (path.StartsWith('?')) path = path[1..];
        if (path.StartsWith("Work/", StringComparison.Ordinal)) path = path[5..];
        path = path.TrimStart('/');
        if (path.EndsWith(".gyml", StringComparison.Ordinal)) path = path[..^5] + ".bgyml";
        var found = new List<string> { path };
        if (!path.EndsWith(".zs", StringComparison.Ordinal)) found.Add(path + ".zs");
        return found;
    }

    static (double X, double Y, double Z) Origin(Dictionary<string, object?>? document)
    {
        if (document?.GetValueOrDefault("TerrainScenePosition") is not Dictionary<string, object?> value)
            return (0, 0, 0);
        static double Num(object? item) => item is double number ? number : item is float numberf ? numberf : item is int numberi ? numberi : 0;
        return (Num(value.GetValueOrDefault("X")), Num(value.GetValueOrDefault("Y")), Num(value.GetValueOrDefault("Z")));
    }

    static IEnumerable<string> ParamCandidates(string stem)
    {
        string basis = $"Banc/GameBancParam/{stem}.game__banc__GameBancParam";
        yield return basis + ".bgyml";
        yield return basis + ".bgyml.zs";
        yield return basis + ".byml";
        yield return basis + ".byml.zs";
    }

    static IEnumerable<string> TscbCandidates(string scene)
    {
        string text = scene.Trim().Replace('\\', '/').TrimStart('/');
        if (text.StartsWith("Work/", StringComparison.Ordinal)) text = text[5..];
        if (text.EndsWith(".tscb.zs", StringComparison.Ordinal)) { yield return text; yield break; }
        if (text.EndsWith(".tscb", StringComparison.Ordinal)) { yield return text; yield return text + ".zs"; yield break; }
        yield return $"TerrainArc/{text}.tscb";
        yield return $"TerrainArc/{text}.tscb.zs";
        yield return $"Terrain/{text}.tscb";
        yield return $"Terrain/{text}.tscb.zs";
    }
}
