using System.Text.Json;
using System.Text.Json.Serialization;

namespace OcarinaForge.Project;

public sealed class ManifestEntry
{
    [JsonPropertyName("kind")]
    public string Kind { get; set; } = "";

    [JsonPropertyName("sources")]
    public List<string> Sources { get; set; } = new();

    /// <summary>Hash of the source files and the importer version. Not a hash of the written Godot file.</summary>
    [JsonPropertyName("hash")]
    public string Hash { get; set; } = "";

    /// <summary>
    /// The writer version that went into a map or model hash, empty for none. Absent on other outputs, and in
    /// manifests from before it was recorded.
    /// </summary>
    [JsonPropertyName("version")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Version { get; set; }
}

public sealed class ManifestSummary
{
    [JsonPropertyName("geometryBytes")]
    public long GeometryBytes { get; set; }

    [JsonPropertyName("bc7Bytes")]
    public long Bc7Bytes { get; set; }

    [JsonPropertyName("actorsLoaded")]
    public int ActorsLoaded { get; set; }

    [JsonPropertyName("actorsMissing")]
    public int ActorsMissing { get; set; }

    [JsonPropertyName("actorsSkipped")]
    public int ActorsSkipped { get; set; }

    [JsonPropertyName("texturesOk")]
    public int TexturesOk { get; set; }

    [JsonPropertyName("texturesFailed")]
    public int TexturesFailed { get; set; }

    [JsonPropertyName("texturesMissing")]
    public int TexturesMissing { get; set; }

    [JsonPropertyName("materialsUnbound")]
    public int MaterialsUnbound { get; set; }

    [JsonPropertyName("shapesFailed")]
    public int ShapesFailed { get; set; }

    [JsonPropertyName("shapesOmitted")]
    public int ShapesOmitted { get; set; }
}

public sealed class ManifestDocument
{
    [JsonPropertyName("version")]
    public int Version { get; set; } = 1;

    [JsonPropertyName("importer")]
    public string Importer { get; set; } = ProjectPlan.ImporterVersion;

    [JsonPropertyName("dump")]
    public string Dump { get; set; } = "";

    [JsonPropertyName("banc")]
    public string Banc { get; set; } = "";

    [JsonPropertyName("summary")]
    public ManifestSummary Summary { get; set; } = new();

    /// <summary>Whether <see cref="MaterialColours.Correct"/> has been through the project's materials.</summary>
    [JsonPropertyName("coloursCorrected")]
    public bool ColoursCorrected { get; set; }
    /// <summary>Whether the maps from before there was a sky were given one (<see cref="MapSky"/>).</summary>
    [JsonPropertyName("skiesAdded")]
    public bool SkiesAdded { get; set; }

    /// <summary>Whether the model scenes that held their clips were changed not to (<see cref="ModelClips"/>).</summary>
    [JsonPropertyName("clipsApart")]
    public bool ClipsApart { get; set; }

    [JsonPropertyName("files")]
    public Dictionary<string, ManifestEntry> Files { get; set; } = new();
}

public sealed class ProjectRequest
{
    [JsonPropertyName("dump")]
    public string Dump { get; set; } = "";

    [JsonPropertyName("banc")]
    public string Banc { get; set; } = FieldLoader.DefaultBanc;

    // Empty for existing CLI projects, which retain automatic age pairing.
    [JsonPropertyName("selectedBancs")]
    public List<string> SelectedBancs { get; set; } = [];

    [JsonPropertyName("modelsOnly")]
    public bool ModelsOnly { get; set; }

    [JsonPropertyName("modelPrefix")]
    public string ModelPrefix { get; set; } = "";

    /// <summary>Actors imported from the asset library, whether or not a map places them.</summary>
    [JsonPropertyName("libraryActors")]
    public List<string> LibraryActors { get; set; } = [];

    /// <summary>Whether a mod takes out of the game the actors deleted from a map.</summary>
    [JsonPropertyName("removeActors")]
    public bool RemoveActors { get; set; }

    /// <summary>
    /// Whether a mod moves the collision baked into a map along with the actor it belongs to. On unless turned off.
    /// The mod then carries a changed copy of the map's collision file.
    /// </summary>
    [JsonPropertyName("moveCollision")]
    public bool MoveCollision { get; set; } = true;

    /// <summary>
    /// Whether a mod gives a copied or newly placed actor collision baked into its map, like the collision the map
    /// has for the actor it copies. Off unless turned on.
    /// </summary>
    [JsonPropertyName("copyCollision")]
    public bool CopyCollision { get; set; }

    /// <summary>
    /// Whether an export puts a changed copy of a game file in the mod for what no patch can say.
    /// </summary>
    [JsonPropertyName("romfsFiles")]
    public bool RomFsFiles { get; set; } = true;

    /// <summary>
    /// Whether an export writes new maps to be shared: the game's files as names Longshot copies on the player's PC
    /// (Longshot nightly-1427, 2026-12-10, or later), not as copies in the mod. Off unless turned on.
    /// </summary>
    [JsonPropertyName("shareNewMaps")]
    public bool ShareNewMaps { get; set; }

    /// <summary>The user's new maps, each made from one of the game's (see <see cref="NewMaps"/>).</summary>
    [JsonPropertyName("newMaps")]
    public List<NewMapEntry> NewMaps { get; set; } = [];

    /// <summary>The names of the new maps deleted from the project, whose numbers are not given out again.</summary>
    [JsonPropertyName("deletedNewMaps")]
    public List<string> DeletedNewMaps { get; set; } = [];

    /// <summary>The Longshot mods folder last exported to.</summary>
    [JsonPropertyName("modsFolder")]
    public string ModsFolder { get; set; } = "";
}

public static class ManifestStore
{
    static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static ManifestDocument? Load(string projectDir)
    {
        string path = Path.Combine(projectDir, ProjectPaths.Manifest.Replace('/', Path.DirectorySeparatorChar));
        // Every run reads the manifest before it writes. During a journalled one the editor may read it too.
        if (!RunJournal.Running(projectDir)) WrittenScenes.Forget(projectDir);
        if (!File.Exists(path)) return null;
        return JsonSerializer.Deserialize<ManifestDocument>(File.ReadAllText(path), Json);
    }

    public static void Save(string projectDir, ManifestDocument document)
    {
        string path = Path.Combine(projectDir, ProjectPaths.Manifest.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        RunJournal.Writing(path);
        RunJournal.Writing(temp);
        try
        {
            using (var stream = File.Create(temp)) JsonSerializer.Serialize(stream, document, Json);
            Replace(temp, path);
        }
        finally { File.Delete(temp); }
        // Scenes are saved before the manifest that lists them, so they are whole by now.
        WrittenScenes.Keep(projectDir);
    }

    /// <summary>Waits a moment for a reader: while maps are added, the editor reads what another Godot writes.</summary>
    static void Replace(string temp, string path)
    {
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                File.Move(temp, path, overwrite: true);
                return;
            }
            catch (Exception ex) when (attempt < 10 && ex is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(50 * attempt);
            }
        }
    }

    public static ProjectRequest LoadRequest(string projectDir)
    {
        string path = Path.Combine(projectDir, ProjectPaths.Request.Replace('/', Path.DirectorySeparatorChar));
        if (!File.Exists(path)) throw new InvalidOperationException($"missing {path}. Run ocarina-forge-godot new.");
        return JsonSerializer.Deserialize<ProjectRequest>(File.ReadAllText(path), Json)
            ?? throw new InvalidOperationException($"empty {path}");
    }

    public static void SaveRequest(string projectDir, ProjectRequest request)
    {
        string path = Path.Combine(projectDir, ProjectPaths.Request.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        RunJournal.Writing(path);
        File.WriteAllText(path, JsonSerializer.Serialize(request, Json) + "\n");
    }

    public static bool Current(ManifestDocument? existing, string resPath, string hash, string projectDir)
    {
        if (existing is null) return false;
        if (!string.Equals(existing.Importer, ProjectPlan.ImporterVersion, StringComparison.Ordinal)) return false;
        if (!existing.Files.TryGetValue(resPath, out var entry)) return false;
        if (!string.Equals(entry.Hash, hash, StringComparison.OrdinalIgnoreCase)) return false;
        return File.Exists(ProjectPaths.Disk(projectDir, resPath));
    }
}
