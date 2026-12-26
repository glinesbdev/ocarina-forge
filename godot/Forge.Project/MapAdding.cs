namespace OcarinaForge.Project;

/// <summary>
/// Adding maps to a project from inside the Godot editor, without the builder. The decisions are here, with no
/// Godot types so that they can be tested without an editor: which maps the project lacks, what adding some would do,
/// and the change to the project's request that makes the editor's importer read them. The dock writes the maps
/// themselves, with the same writer the builder runs in a headless Godot.
/// </summary>
public static class MapAdding
{
    /// <summary>What the dock needs to offer a choice.</summary>
    /// <param name="Held">Banks the project already holds.</param>
    /// <param name="Available">Maps of the dump the project does not hold, in the builder's order.</param>
    public sealed record Offer(IReadOnlyList<string> Held, IReadOnlyList<MapChoice> Available);

    /// <summary>
    /// The maps of the project's own dump that it lacks. Throws <see cref="InvalidOperationException"/> with a
    /// sentence for the person when the folder holds no project Forge made for maps, or its dump is not there.
    /// </summary>
    public static Offer Read(string projectDir, out DumpFolder dump)
    {
        if (!File.Exists(ProjectPaths.Disk(projectDir, ProjectPaths.Request)))
            throw new InvalidOperationException("This is not a project Forge made, so it has no dump to add maps from.");
        var request = ManifestStore.LoadRequest(projectDir);
        if (request.ModelsOnly)
            throw new InvalidOperationException("This project is a model catalog, which takes no maps.");
        if (!Directory.Exists(request.Dump))
        {
            throw new InvalidOperationException(
                $"The dump this project was made from is not there: {request.Dump}. Put it back, or point the "
                + "dump field at it, to add maps.");
        }
        dump = NewMaps.Open(request);
        var held = ProjectUpdate.Detect(projectDir, dump)!.Banks;
        var heldSet = held.ToHashSet(StringComparer.Ordinal);
        // A bank of the dump is the same map as a held one when both name the same scene.
        var heldScenes = held.Select(bank => MapPaths.ForBanc(bank).Scene).ToHashSet(StringComparer.Ordinal);
        var available = MapSelection.Discover(dump)
            .Where(choice => !heldSet.Contains(choice.Banc) && !heldScenes.Contains(choice.Scene)).ToArray();
        return new Offer(held, available);
    }

    /// <summary>What adding these maps would do, before anything is written.</summary>
    public static BuildPlan Plan(string projectDir, DumpFolder dump, IEnumerable<string> add)
    {
        var held = ProjectUpdate.Detect(projectDir, dump)?.Banks ?? [];
        var selected = MapSelection.Resolve(dump, held.Concat(add).Distinct(StringComparer.Ordinal));
        return ProjectUpdate.Plan(dump, projectDir, selected);
    }

    /// <summary>
    /// Puts the maps in the project's request, which is what the importer reads, and returns the plan. Start a
    /// <see cref="RunJournal"/> first to be able to undo it. Throws when the project cannot take these maps, or when
    /// the maps in it would be written again and <paramref name="replaceExisting"/> is not set.
    /// </summary>
    public static BuildPlan Apply(string projectDir, DumpFolder dump, IReadOnlyList<string> add, bool replaceExisting)
    {
        if (add.Count == 0) throw new InvalidOperationException("Choose at least one map to add.");
        var plan = Plan(projectDir, dump, add);
        if (plan.Kind == BuildKind.Blocked) throw new InvalidOperationException(plan.Problem);
        if (plan.Kind != BuildKind.AddMaps) throw new InvalidOperationException("The project already holds these maps.");
        if (plan.Replaced.Count > 0 && !replaceExisting)
        {
            throw new InvalidOperationException(
                $"{string.Join(", ", plan.Replaced.Select(ProjectUpdate.Describe))} would be written again. "
                + "Tick Replace existing scenes to allow it, or reimport the project first.");
        }
        var request = ManifestStore.LoadRequest(projectDir);
        request.SelectedBancs = MapSelection.Resolve(dump, (plan.Existing?.Banks ?? []).Concat(plan.Added)
            .Distinct(StringComparer.Ordinal));
        ManifestStore.SaveRequest(projectDir, request);
        return plan;
    }

    /// <summary>
    /// Undoes a run that was adding maps in the editor. The project's request lists the maps and holds the export's
    /// choices too, so those the author changed meanwhile are kept. Returns what could not be undone.
    /// </summary>
    public static IReadOnlyList<string> Undo(string projectDir, RunJournal journal)
    {
        var now = Held();
        // First and at once, since an option of the export may be changed while the rest is undone.
        journal.PutBack(ProjectPaths.Disk(projectDir, ProjectPaths.Request));
        if (now is null || Held() is not { } before) return journal.Rollback();
        before.RemoveActors = now.RemoveActors;
        before.MoveCollision = now.MoveCollision;
        before.CopyCollision = now.CopyCollision;
        before.RomFsFiles = now.RomFsFiles;
        before.ShareNewMaps = now.ShareNewMaps;
        before.ModsFolder = now.ModsFolder;
        ManifestStore.SaveRequest(projectDir, before);
        return journal.Rollback();

        ProjectRequest? Held()
        {
            try { return ManifestStore.LoadRequest(projectDir); }
            catch (Exception ex) when (ex is InvalidOperationException or IOException or System.Text.Json.JsonException)
            {
                return null;
            }
        }
    }
}
