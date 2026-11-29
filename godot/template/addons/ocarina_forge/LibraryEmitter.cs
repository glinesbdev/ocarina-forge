using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>Imports single actors from the dump into a project, without a map.</summary>
public static partial class ProjectEmitter
{
    sealed record LibraryResult(Dictionary<string, ManifestEntry> Files, List<string> Missing);

    /// <summary>
    /// Imports an actor's model into the project and records it, so later builds keep it. Returns the model scene.
    /// </summary>
    public static string ImportActor(string gyaml)
    {
        string projectDir = ProjectSettings.GlobalizePath("res://");
        var request = ManifestStore.LoadRequest(projectDir);
        if (request.ModelsOnly) throw new InvalidOperationException("The asset library needs a map project.");
        var manifest = ManifestStore.Load(projectDir)
            ?? throw new InvalidOperationException("Generate the project before importing into it.");
        if (manifest.Importer != ProjectPlan.ImporterVersion)
            throw new InvalidOperationException("An older Forge made this project. Use Reimport from dump first.");
        string scene = ProjectPaths.ModelScene(gyaml);
        string run = DateTime.Now.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture);
        var result = WriteLibrary(DumpFolder.Open(request.Dump), [gyaml], manifest, projectDir,
            ProjectPlan.TextureOwners(manifest), run);
        if (result.Missing.Count > 0 || !result.Files.ContainsKey(scene))
            throw new InvalidOperationException(result.Missing.Count > 0
                ? $"{gyaml} has no model that can be read in this dump."
                : $"{gyaml} could not be written. The Output panel has the reason.");
        foreach (var (path, entry) in result.Files) manifest.Files[path] = entry;
        ManifestStore.Save(projectDir, manifest);
        if (!request.LibraryActors.Contains(gyaml))
        {
            request.LibraryActors.Add(gyaml);
            request.LibraryActors.Sort(StringComparer.Ordinal);
            ManifestStore.SaveRequest(projectDir, request);
        }
        return scene;
    }

    static LibraryResult WriteLibrary(DumpFolder dump, IReadOnlyList<string> actors, ManifestDocument existing,
        string projectDir, Dictionary<string, string> textureOwners, string run, bool full = false)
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
        var field = FieldLoader.LoadActors(dump, actors);
        AstcTranscode.Apply(field);
        var job = ProjectPlan.Build(dump, field, existing, projectDir, textureOwners, library: true);
        var written = WriteModels(job, field, projectDir, run);
        var files = ProjectPlan.ToManifest(job);
        DropFailed(files, job, written.FailedTextures);
        foreach (string note in field.Notes) GD.Print($"library {note}");
        var found = job.Models.Select(model => model.Gyaml).ToHashSet(StringComparer.Ordinal);
        foreach (var (path, entry) in unchanged) files.Files[path] = entry;
        return new LibraryResult(files.Files, actors.Where(actor => !found.Contains(actor)).ToList());
    }
}
