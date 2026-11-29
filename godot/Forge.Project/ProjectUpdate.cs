namespace OcarinaForge.Project;

/// <summary>A project Forge already made: the dump it came from and the map banks it holds.</summary>
public sealed record ExistingProject(string Dump, IReadOnlyList<string> Banks, bool ModelsOnly);

public enum BuildKind
{
    /// <summary>The folder is new or empty.</summary>
    Create,
    /// <summary>The same maps again, to finish or refresh a build.</summary>
    Rebuild,
    /// <summary>More maps added to a project.</summary>
    AddMaps,
    /// <summary>The folder cannot take this build.</summary>
    Blocked,
}

/// <param name="Added">Banks the project does not hold yet.</param>
/// <param name="Replaced">
/// Banks already in the project whose generated scenes are certain to be written again: all of them when an older
/// Forge made the project, otherwise those whose other age is being added, since the two share actors. A change in a
/// map's game files also writes it again, which is only known during the build.
/// </param>
/// <param name="Outdated">An older Forge made the project.</param>
public sealed record BuildPlan(BuildKind Kind, ExistingProject? Existing, IReadOnlyList<string> Added,
    IReadOnlyList<string> Replaced, string Problem = "", bool Outdated = false);

/// <summary>Tells a new build from a change to a project that is already there.</summary>
public static class ProjectUpdate
{
    /// <summary>
    /// The project in a folder, or null when Forge did not make one there. Without the dump, a project made from one
    /// bank on the command line lists only that bank, not its paired age.
    /// </summary>
    public static ExistingProject? Detect(string projectDir, DumpFolder? dump = null)
    {
        if (!File.Exists(ProjectPaths.Disk(projectDir, ProjectPaths.Request))) return null;
        var request = ManifestStore.LoadRequest(projectDir);
        if (request.ModelsOnly) return new ExistingProject(request.Dump, [], true);
        IReadOnlyList<string> banks = request.SelectedBancs;
        if (banks.Count == 0)
        {
            // A project made with one bank holds both ages of that map.
            banks = dump is not null && SamePath(request.Dump, dump.Root)
                && FieldLoader.FindBanc(dump, request.Banc) is not null
                ? MapAreas.Read(dump, request.Banc).Bancs : [request.Banc];
        }
        return new ExistingProject(request.Dump, banks, false);
    }

    /// <summary>What building <paramref name="selected"/> into the folder would do.</summary>
    public static BuildPlan Plan(DumpFolder dump, string projectDir, IReadOnlyList<string> selected)
    {
        ExistingProject? existing;
        try
        {
            existing = Detect(projectDir, dump);
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.Text.Json.JsonException or ImportException)
        {
            return Blocked(null, $"The project in this folder cannot be read. {ex.Message}");
        }
        if (existing is null)
        {
            return Directory.Exists(projectDir) && Directory.EnumerateFileSystemEntries(projectDir).Any()
                ? Blocked(null, "Choose a new or empty folder, or the folder of a project Forge built.")
                : new BuildPlan(BuildKind.Create, null, selected, []);
        }
        if (existing.ModelsOnly)
            return Blocked(existing, "This folder holds a model catalog, which takes no maps. Choose another folder.");
        if (!SamePath(existing.Dump, dump.Root))
            return Blocked(existing, $"This project was built from another dump: {existing.Dump}");
        var missing = existing.Banks.Except(selected, StringComparer.Ordinal).ToArray();
        if (missing.Length > 0)
            return Blocked(existing, "Maps cannot be removed from a project. Keep these selected, or choose a new "
                + $"folder: {string.Join(", ", missing.Select(Describe))}");
        var added = selected.Except(existing.Banks, StringComparer.Ordinal).ToArray();

        ManifestDocument? manifest;
        try
        {
            manifest = ManifestStore.Load(projectDir);
        }
        catch (System.Text.Json.JsonException ex)
        {
            return Blocked(existing, $"The project in this folder cannot be read. {ex.Message}");
        }
        bool outdated = manifest is not null && manifest.Importer != ProjectPlan.ImporterVersion;
        var joined = added.Select(bank => MapPaths.ForBanc(bank).Name).ToHashSet(StringComparer.Ordinal);
        var replaced = existing.Banks.Where(bank => (outdated || joined.Contains(MapPaths.ForBanc(bank).Name))
            && manifest?.Files.ContainsKey(MapPaths.ForBanc(bank).Scene) == true).ToArray();
        return new BuildPlan(added.Length > 0 ? BuildKind.AddMaps : BuildKind.Rebuild, existing, added, replaced,
            Outdated: outdated);

        static BuildPlan Blocked(ExistingProject? project, string problem) =>
            new(BuildKind.Blocked, project, [], [], problem);
    }

    /// <summary>A bank as a person names it: the map and its age.</summary>
    public static string Describe(string bank)
    {
        var paths = MapPaths.ForBanc(bank);
        return $"{paths.Name} ({paths.Age})";
    }

    public static bool SamePath(string first, string second) =>
        first.Length > 0 && second.Length > 0
        && Path.GetRelativePath(Path.GetFullPath(first), Path.GetFullPath(second)) == ".";
}
