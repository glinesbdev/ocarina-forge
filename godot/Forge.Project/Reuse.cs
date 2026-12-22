using System.Globalization;
using System.Text.RegularExpressions;

namespace OcarinaForge.Project;

/// <summary>A model the project already holds, as the manifest lists it.</summary>
public sealed record KeptModel(string Hash, List<string> Sources, IReadOnlyDictionary<string, ManifestEntry> Files);

/// <summary>
/// Tells what a project already holds, without importing it again. A map or model is kept when the files it was made
/// from are unchanged and everything written for it is still there. Only recorded files are compared: a file added to
/// the dump that the import did not read before is not noticed.
/// </summary>
public sealed class Reuse
{
    readonly DumpFolder _dump;
    readonly ManifestDocument _existing;
    readonly string _project;
    readonly Dictionary<string, List<string>> _folders = new(StringComparer.Ordinal);
    readonly Dictionary<string, List<string>> _textures = new(StringComparer.Ordinal);
    readonly Dictionary<string, KeptModel?> _models = new(StringComparer.Ordinal);

    public Reuse(DumpFolder dump, ManifestDocument existing, string projectDir)
    {
        _dump = dump;
        _existing = existing;
        _project = projectDir;
        foreach (var (path, entry) in existing.Files)
        {
            if (entry.Kind == "texture" && entry.Sources.Count == 1) Add(_textures, entry.Sources[0], path);
            else if (ModelFolder(path) is { } folder) Add(_folders, folder, path);
        }

        static void Add(Dictionary<string, List<string>> index, string key, string path)
        {
            if (!index.TryGetValue(key, out var list)) index.Add(key, list = []);
            list.Add(path);
        }
    }

    bool Comparable => _existing.Importer == ProjectPlan.ImporterVersion;

    /// <summary>An actor's model, when it can be left as it is.</summary>
    public KeptModel? Model(string gyaml)
    {
        if (_models.TryGetValue(gyaml, out var known)) return known;
        KeptModel? kept = null;
        string scene = ProjectPaths.ModelScene(gyaml);
        // A manifest from before versions were recorded cannot say how the model's hash was made.
        if (Comparable && _existing.Files.TryGetValue(scene, out var entry) && entry is { Kind: "model", Version: { } version }
            && entry.Hash == SourceHash.Of(_dump, entry.Sources, version.Length == 0 ? null : version)
            && ModelFiles(scene, entry) is { } files && !Outdated(scene, entry, files)
            && (!version.Contains(ProjectPlan.WaterVersion, StringComparison.Ordinal) || Present(ProjectPaths.WaterMaterial)))
            kept = new KeptModel(entry.Hash, entry.Sources, files);
        _models.Add(gyaml, kept);
        return kept;
    }

    /// <summary>Everything the manifest holds for one map, when the map needs no import at all.</summary>
    public IReadOnlyDictionary<string, ManifestEntry>? Map(MapAreas areas, string banc)
    {
        var paths = MapPaths.ForBanc(banc);
        if (!Comparable || !_existing.Files.TryGetValue(paths.Scene, out var scene) || scene.Kind != "map"
            || !_existing.Files.TryGetValue(paths.Actors, out var actors) || actors.Hash != scene.Hash)
            return null;
        // A bank the map was not made from, such as its other age joining it, means it is written again.
        var sourced = scene.Sources.ToHashSet(StringComparer.Ordinal);
        var needed = areas.Sources.Concat(BakedFieldHeightMap.Sources(_dump, banc).Where(source => source.Length > 0))
            .Concat(HyruleFieldNavigation.Sources(_dump, banc).Select(tile => tile.Path));
        if (!needed.All(sourced.Contains)) return null;
        if (areas.Bancs[0] == banc && areas.SharedNames.Any(area =>
                !_existing.Files.TryGetValue(paths.SharedActors(area), out var shared) || shared.Hash != scene.Hash))
            return null;
        // A map written by an older writer is written again: that is what a new version in MapVersions is for.
        if (scene.Version is { } recorded && !ProjectPlan.MapVersions.Contains(recorded)) return null;
        string[] versions = scene.Version is { } version ? [version] : ProjectPlan.MapVersions;
        if (!versions.Any(item => SourceHash.Of(_dump, scene.Sources, item) == scene.Hash)) return null;

        var files = new Dictionary<string, ManifestEntry>(StringComparer.Ordinal);
        foreach (var (path, entry) in _existing.Files.Where(pair => pair.Value.Hash == scene.Hash))
        {
            if (!Present(path)) return null;
            files[path] = entry;
        }
        foreach (string gyaml in FieldLoader.ReadPlacements(_dump, banc).Where(actor => actor.Draw)
            .Select(actor => actor.Gyaml).Distinct(StringComparer.Ordinal))
        {
            string model = ProjectPaths.ModelScene(gyaml);
            if (_existing.Files.TryGetValue(model, out var entry))
            {
                if (ModelFiles(model, entry) is not { } held) return null;
                foreach (var (path, item) in held) files[path] = item;
            }
            // Written but not listed: a texture failed, so the model is to be tried again.
            else if (Present(model)) return null;
        }
        foreach (string source in scene.Sources)
        foreach (string path in _textures.GetValueOrDefault(source) ?? [])
        {
            if (!Present(path)) return null;
            files[path] = _existing.Files[path];
        }
        return files;
    }

    /// <summary>
    /// The actors among these files whose models are to be imported again for
    /// <see cref="ProjectPlan.TintVersion"/> or <see cref="ProjectPlan.RigVersion"/>.
    /// </summary>
    public IEnumerable<string> Outdated(IReadOnlyDictionary<string, ManifestEntry> files) => files
        .Where(pair => pair.Value.Kind == "model" && ModelFolder(pair.Key) is not null && Outdated(pair.Key, pair.Value, files))
        .Select(pair => ModelFolder(pair.Key)!.Split('/')[^1])
        .ToList();

    /// <summary>
    /// Whether a model was written before the current way of writing colours, or before that of writing rigs and is
    /// one that way changes. The second is told from what the project holds, since a manifest from before versions were recorded says nothing.
    /// </summary>
    bool Outdated(string scene, ManifestEntry model, IReadOnlyDictionary<string, ManifestEntry> files)
    {
        if (model.Version?.Contains(ProjectPlan.TintVersion, StringComparison.Ordinal) != true) return true;
        if (model.Version.Contains(ProjectPlan.RigVersion, StringComparison.Ordinal)) return false;
        string folder = ModelFolder(scene)!;
        if (files.ContainsKey(ProjectPaths.Animations(folder.Split('/')[^1]))) return true;
        string disk = ProjectPaths.Disk(_project, scene);
        if (!File.Exists(disk)) return false;
        string text = File.ReadAllText(disk);
        if (!text.Contains("bones/0/name", StringComparison.Ordinal)) return false;
        // A mesh Forge wrote beside the skeleton instead of under it: its weights could not be read.
        if (RootMesh.Matches(text).Any(match => files.ContainsKey($"{folder}/meshes/{match.Groups[1].Value}_lod0.res")))
            return true;
        return BoneScale.Matches(text).Any(match =>
        {
            var axes = Enumerable.Range(1, 3)
                .Select(i => double.Parse(match.Groups[i].Value, CultureInfo.InvariantCulture)).ToArray();
            return axes.Max() - axes.Min() > 1e-3;
        });
    }

    static readonly Regex RootMesh = new("\\[node name=\"([^\"]+)\" type=\"MeshInstance3D\" parent=\"\\.\"[ \\]]",
        RegexOptions.Compiled);
    static readonly Regex BoneScale = new(@"(?m)^bones/\d+/scale = Vector3\(([-+.\deE]+), ([-+.\deE]+), ([-+.\deE]+)\)",
        RegexOptions.Compiled);

    /// <summary>A model's listed files and textures, or null when one of them is gone.</summary>
    Dictionary<string, ManifestEntry>? ModelFiles(string scene, ManifestEntry model)
    {
        var files = new Dictionary<string, ManifestEntry>(StringComparer.Ordinal);
        var paths = (_folders.GetValueOrDefault(ModelFolder(scene)!) ?? [])
            .Where(path => _existing.Files[path].Hash == model.Hash)
            .Concat(model.Sources.SelectMany(source => _textures.GetValueOrDefault(source) ?? []));
        foreach (string path in paths)
        {
            if (!Present(path)) return null;
            files[path] = _existing.Files[path];
        }
        return files.ContainsKey(scene) ? files : null;
    }

    bool Present(string path) => File.Exists(ProjectPaths.Disk(_project, path));

    static string? ModelFolder(string path)
    {
        const string root = "res://models/";
        if (!path.StartsWith(root, StringComparison.Ordinal)) return null;
        int end = path.IndexOf('/', root.Length);
        return end < 0 ? null : path[..end];
    }
}
