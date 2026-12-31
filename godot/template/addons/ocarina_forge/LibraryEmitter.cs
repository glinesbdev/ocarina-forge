using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>Imports actors from the dump into a project, without a map.</summary>
public static partial class ProjectEmitter
{
    sealed record LibraryResult(Dictionary<string, ManifestEntry> Files, List<string> Missing);

    /// <summary>
    /// Imports an actor's model into the project and records it, so later builds keep it. Returns the model scene.
    /// </summary>
    public static string ImportActor(string gyaml)
    {
        var result = ImportActors([gyaml]);
        return result.TryGetValue(gyaml, out string? scene) ? scene : throw new InvalidOperationException(
            $"{gyaml} has no model that can be read in this dump, or it could not be written. The Output panel may "
            + "have the reason.");
    }

    /// <summary>
    /// Imports the models of several actors in one pass and records them. Returns the model scene of each actor that
    /// has one; an actor without a model that can be read and written is left out.
    /// </summary>
    public static IReadOnlyDictionary<string, string> ImportActors(IReadOnlyList<string> actors)
    {
        var scenes = new Dictionary<string, string>(StringComparer.Ordinal);
        if (actors.Count == 0) return scenes;
        string projectDir = ProjectSettings.GlobalizePath("res://");
        if (ProjectImport.HeldMeanwhile is { } held) return Imported(actors, held, projectDir);
        // Undone with the maps when one is being added: the list of what the project holds goes back too.
        using var step = RunJournal.Step(projectDir);
        var request = ManifestStore.LoadRequest(projectDir);
        if (request.ModelsOnly) throw new InvalidOperationException("The asset library needs a map project.");
        var manifest = ManifestStore.Load(projectDir)
            ?? throw new InvalidOperationException("Generate the project before importing into it.");
        if (manifest.Importer != ProjectPlan.ImporterVersion)
            throw new InvalidOperationException("An older Forge made this project. Use Reimport from dump first.");
        string run = DateTime.Now.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture);
        var result = WriteLibrary(DumpFolder.Open(request.Dump), actors, manifest, projectDir,
            ProjectPlan.TextureOwners(manifest), run);
        foreach (string actor in actors)
        {
            string scene = ProjectPaths.ModelScene(actor);
            if (!result.Missing.Contains(actor) && result.Files.ContainsKey(scene)) scenes[actor] = scene;
        }
        if (scenes.Count == 0) return scenes;
        foreach (var (path, entry) in result.Files) manifest.Files[path] = entry;
        ManifestStore.Save(projectDir, manifest);
        var added = scenes.Keys.Except(request.LibraryActors).ToList();
        if (added.Count > 0)
        {
            request.LibraryActors.AddRange(added);
            request.LibraryActors.Sort(StringComparer.Ordinal);
            ManifestStore.SaveRequest(projectDir, request);
        }
        return scenes;
    }

    /// <summary>
    /// The model scenes of actors the project held before maps were being added. Another Godot writes the list of what
    /// the project holds meanwhile, so nothing can be imported, and a model that came with those maps may go again.
    /// </summary>
    static Dictionary<string, string> Imported(IReadOnlyList<string> actors, ManifestDocument held, string projectDir)
    {
        var scenes = actors.Distinct(StringComparer.Ordinal).ToDictionary(actor => actor, ProjectPaths.ModelScene, StringComparer.Ordinal);
        if (scenes.Values.Any(scene => !held.Files.ContainsKey(scene) || !File.Exists(ProjectPaths.Disk(projectDir, scene))))
            throw new InvalidOperationException(MapAddDock.Wait);
        return scenes;
    }

    /// <param name="told">What the import calls these models as it says how far it is, or null to say nothing.</param>
    static LibraryResult WriteLibrary(DumpFolder dump, IReadOnlyList<string> actors, ManifestDocument existing,
        string projectDir, Dictionary<string, string> textureOwners, string run, bool full = false, string? told = null)
    {
        var unchanged = new Dictionary<string, ManifestEntry>(StringComparer.Ordinal);
        if (!full)
        {
            var reuse = new Reuse(dump, existing, projectDir);
            var needed = new List<string>();
            foreach (string actor in actors)
            {
                if (reuse.Model(actor) is not { } kept)
                {
                    needed.Add(actor);
                    continue;
                }
                foreach (var (path, entry) in kept.Files) unchanged[path] = entry;
                GD.Print($"generate library unchanged {actor}");
            }
            if (needed.Count == 0) return new LibraryResult(unchanged, []);
            actors = needed;
        }
        var field = FieldLoader.LoadActors(dump, actors, reading: Counted(Stage.Reading));
        AstcTranscode.Apply(field, Counted(Stage.Converting));
        if (told is not null) Tell(told, Stage.Comparing);
        var job = ProjectPlan.Build(dump, field, existing, projectDir, textureOwners, library: true);
        var written = WriteModels(job, field, projectDir, run, Counted(Stage.Writing));
        var files = ProjectPlan.ToManifest(job);
        DropFailed(files, job, written.FailedTextures);
        foreach (string note in field.Notes) GD.Print($"library {note}");
        var found = job.Models.Select(model => model.Gyaml).ToHashSet(StringComparer.Ordinal);
        foreach (var (path, entry) in unchanged) files.Files[path] = entry;
        return new LibraryResult(files.Files, actors.Where(actor => !found.Contains(actor)).ToList());

        Action<int, int>? Counted(Stage stage) => told is null ? null : (part, parts) => Tell(told, stage, part, parts);
    }
}
