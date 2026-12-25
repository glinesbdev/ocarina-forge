namespace OcarinaForge.Project;

/// <summary>Keeps a copy of generated files that a person may have edited, before they are written again.</summary>
public static class Backups
{
    public const string Folder = ".ocarina/backups";

    /// <summary>The kinds of output that are edited by hand: scenes and materials.</summary>
    static readonly HashSet<string> Edited = new(StringComparer.Ordinal)
    {
        "map", "map-actors", "map-shared-actors", "map-foliage", "map-navigation", "model", "material",
    };

    /// <summary>
    /// Copies each of these outputs that exists to <c>.ocarina/backups/&lt;run&gt;/</c>, at its project path. A file
    /// already copied in this run is kept as it was. Returns how many were copied.
    /// </summary>
    public static int Save(string projectDir, string run, IEnumerable<PlannedOutput> outputs)
    {
        int copied = 0;
        foreach (var output in outputs.Where(output => Edited.Contains(output.Kind)))
        {
            string source = ProjectPaths.Disk(projectDir, output.ResPath);
            if (!File.Exists(source)) continue;
            string target = Path.Combine(projectDir, Folder, run,
                Path.GetRelativePath(Path.GetFullPath(projectDir), Path.GetFullPath(source)));
            if (File.Exists(target)) continue;
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            RunJournal.Writing(target);
            File.Copy(source, target);
            copied++;
        }
        return copied;
    }
}
