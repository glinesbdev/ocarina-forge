using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;

namespace OcarinaForge.Project;

/// <summary>
/// What a build changes in a project, so a cancelled build can put the project back as it was. A build starts a
/// journal in <c>.ocarina/run/</c>, and everything that writes a project file calls <see cref="Writing"/> first, in
/// whichever process it runs. <see cref="Commit"/> forgets the journal; <see cref="Rollback"/> undoes the run. A run in
/// the editor leaves the author free to work between its steps, so there only what is written inside a
/// <see cref="Step"/> is the build's.
/// </summary>
public sealed class RunJournal
{
    public const string Folder = ".ocarina/run";

    /// <summary>Godot's cache. Godot writes it on its own, so new files there are found by comparing.</summary>
    const string Cache = ".godot";

    /// <summary>
    /// The project the running code is writing to for a build, and the tasks it starts with it. What the author does in
    /// the editor at the same moment is not the build's.
    /// </summary>
    static readonly AsyncLocal<string?> Writer = new();

    readonly string _project;
    string Root => Path.Combine(_project, ".ocarina", "run");
    string State => Path.Combine(Root, "state");
    string Held => Path.Combine(Root, "files");
    string HeldFolders => Path.Combine(Root, "folders");
    string Originals => Path.Combine(Root, "original");
    string Created => Path.Combine(Root, "new");
    string EditorMark => Path.Combine(Root, "editor");

    RunJournal(string project) => _project = project;

    /// <summary>
    /// Starts a journal for a build into this folder, which need not exist yet. <paramref name="inEditor"/> is for a
    /// run inside the Godot editor that has the project open: the editor keeps writing to <c>.godot</c> on its own,
    /// so a rollback leaves that cache alone, where after a build by the builder it removes what the build added. It
    /// also undoes only what was written inside a <see cref="Step"/>.
    /// </summary>
    public static RunJournal Start(string projectDir, bool inEditor = false)
    {
        var journal = new RunJournal(Path.TrimEndingDirectorySeparator(Path.GetFullPath(projectDir)));
        string state = !Directory.Exists(journal._project) ? "new"
            : Directory.EnumerateFileSystemEntries(journal._project).Any() ? "project" : "empty";
        // A journal left by a build that never ended is of no further use.
        journal.Commit();
        WrittenScenes.Forget(journal._project);
        var files = new List<string>();
        var folders = new List<string>();
        if (state == "project")
        {
            files.AddRange(Directory.EnumerateFiles(journal._project, "*", Everything()).Select(journal.Relative));
            folders.AddRange(Directory.EnumerateDirectories(journal._project, "*", Everything()).Select(journal.Relative));
        }
        Directory.CreateDirectory(journal.Root);
        File.WriteAllLines(journal.Held, files);
        File.WriteAllLines(journal.HeldFolders, folders);
        if (inEditor) File.WriteAllText(journal.EditorMark, Mark(Process.GetCurrentProcess()));
        // Last: a journal counts once its lists are complete.
        File.WriteAllText(journal.State, state);
        return journal;
    }

    /// <summary>
    /// The journal of a run in an editor that crashed or was ended before it could undo the run, or null. A build, and a
    /// run in another editor that is still open, are not taken for one.
    /// </summary>
    public static RunJournal? Unfinished(string projectDir)
    {
        var journal = new RunJournal(Path.TrimEndingDirectorySeparator(Path.GetFullPath(projectDir)));
        if (!File.Exists(journal.State) || !File.Exists(journal.EditorMark)) return null;
        string mark = File.ReadAllText(journal.EditorMark);
        // (an earlier Forge left it empty, and what it began may be long past)
        if (!int.TryParse(mark.Split(' ')[0], NumberStyles.None, CultureInfo.InvariantCulture, out int id)) return null;
        try
        {
            using var editor = Process.GetProcessById(id);
            return Mark(editor) == mark ? null : journal;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or Win32Exception)
        {
            return journal;
        }
    }

    /// <summary>Names a program that runs. Its ID alone may be another's later.</summary>
    static string Mark(Process process) =>
        string.Create(CultureInfo.InvariantCulture, $"{process.Id} {process.StartTime.ToUniversalTime().Ticks}");

    /// <summary>
    /// Until it is disposed, what the calling code writes to the project is a build's, on whichever thread. What the
    /// author saves meanwhile stays when the run is undone. Does nothing without a journal.
    /// </summary>
    public static IDisposable Step(string projectDir) =>
        new OpenStep(Path.TrimEndingDirectorySeparator(Path.GetFullPath(projectDir)));

    sealed class OpenStep : IDisposable
    {
        readonly string? _before = Writer.Value;

        public OpenStep(string project) => Writer.Value = project;

        public void Dispose() => Writer.Value = _before;
    }

    /// <summary>Whether a write to the project now is the build's own.</summary>
    bool Writes()
    {
        if (!File.Exists(EditorMark)) return true;
        return string.Equals(Writer.Value, _project,
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
    }

    /// <summary>Call before writing, replacing, or deleting a file. Does nothing outside a journalled project.</summary>
    public static void Writing(string path)
    {
        string full = Path.GetFullPath(path);
        WrittenScenes.Writing(full);
        for (string? folder = Path.GetDirectoryName(full); folder is not null; folder = Path.GetDirectoryName(folder))
        {
            var journal = new RunJournal(folder);
            if (!File.Exists(journal.State)) continue;
            if (journal.Writes()) journal.Keep(full);
            return;
        }
    }

    /// <summary>Whether a build into this folder is under way.</summary>
    internal static bool Running(string projectDir) =>
        File.Exists(new RunJournal(Path.TrimEndingDirectorySeparator(Path.GetFullPath(projectDir))).State);

    /// <summary>Calls <see cref="Writing"/> for every file in a folder, before something else writes there.</summary>
    public static void WritingFolder(string path)
    {
        if (!Directory.Exists(path)) return;
        foreach (string file in Directory.EnumerateFiles(path, "*", Everything())) Writing(file);
    }

    /// <summary>Keeps the project as the build left it.</summary>
    public void Commit()
    {
        if (!Directory.Exists(Root)) return;
        // First, so that a journal which cannot be removed whole no longer counts.
        File.Delete(State);
        Directory.Delete(Root, recursive: true);
    }

    /// <summary>
    /// Removes what the build wrote and puts back what it replaced. A folder that was new or empty is emptied, and a
    /// new one removed. Returns what could not be undone; copies of replaced files are then kept under
    /// <see cref="Backups.Folder"/>.
    /// </summary>
    public IReadOnlyList<string> Rollback()
    {
        if (!File.Exists(State)) return [];
        WrittenScenes.Forget(_project);
        var failed = new List<string>();
        string state = File.ReadAllText(State);
        if (state != "project")
        {
            // Nothing was there before, so everything there now came from the build.
            foreach (string file in Directory.EnumerateFiles(_project)) Delete(file, failed);
            foreach (string folder in Directory.EnumerateDirectories(_project))
                Try(folder, () => Directory.Delete(folder, recursive: true), failed);
            if (state == "new" && failed.Count == 0)
                Try(_project, () => Directory.Delete(_project), failed);
            return failed;
        }

        var comparer = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        var held = File.ReadAllLines(Held).ToHashSet(comparer);
        foreach (string marker in Files(Created))
        {
            string relative = Path.GetRelativePath(Created, marker);
            // Godot adds these beside a file it has seen.
            foreach (string suffix in new[] { "", ".uid", ".import" })
                if (!held.Contains(relative + suffix)) Delete(Path.Combine(_project, relative + suffix), failed);
        }
        if (!File.Exists(EditorMark))
            foreach (string file in Files(Path.Combine(_project, Cache)))
                if (!held.Contains(Relative(file))) Delete(file, failed);
        foreach (string copy in Files(Originals))
        {
            string target = Path.Combine(_project, Path.GetRelativePath(Originals, copy));
            if (copy.EndsWith(".part", StringComparison.Ordinal) && !held.Contains(Relative(target))) continue;
            Try(target, () =>
            {
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(copy, target, overwrite: true);
            }, failed);
        }

        // Folders the build made, deepest first.
        var folders = File.ReadAllLines(HeldFolders).ToHashSet(comparer);
        foreach (string folder in Directory.EnumerateDirectories(_project, "*", Everything())
            .OrderByDescending(path => path.Length).ToArray())
        {
            string relative = Relative(folder);
            if (folders.Contains(relative) || relative.StartsWith(Path.Combine(".ocarina", "run"), StringComparison.Ordinal))
                continue;
            if (Directory.Exists(folder) && !Directory.EnumerateFileSystemEntries(folder).Any())
                Try(folder, () => Directory.Delete(folder), failed);
        }

        if (failed.Count > 0 && Directory.Exists(Originals))
        {
            string kept = Path.Combine(_project, Backups.Folder,
                "cancelled-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture));
            Try(kept, () =>
            {
                Directory.CreateDirectory(Path.GetDirectoryName(kept)!);
                Directory.Move(Originals, kept);
            }, failed);
        }
        Try(Root, Commit, failed);
        string own = Path.GetDirectoryName(Root)!;
        if (!folders.Contains(".ocarina") && Directory.Exists(own) && !Directory.EnumerateFileSystemEntries(own).Any())
            Try(own, () => Directory.Delete(own), failed);
        return failed;
    }

    /// <summary>
    /// Puts one file back now and leaves it out of the rollback, for a file the author may write while the rest is undone.
    /// </summary>
    internal void PutBack(string path)
    {
        string relative = Relative(Path.GetFullPath(path)), original = Path.Combine(Originals, relative);
        if (!File.Exists(State) || !File.Exists(original)) return;
        File.Copy(original, Path.Combine(_project, relative), overwrite: true);
        File.Delete(original);
    }

    void Keep(string full)
    {
        string relative = Relative(full);
        if (relative.StartsWith(Path.Combine(".ocarina", "run"), StringComparison.Ordinal)) return;
        string created = Path.Combine(Created, relative), original = Path.Combine(Originals, relative);
        if (File.Exists(created) || File.Exists(original)) return;
        if (File.Exists(full))
        {
            // Through a second name, so a copy cut short is never taken for the original.
            Directory.CreateDirectory(Path.GetDirectoryName(original)!);
            File.Copy(full, original + ".part", overwrite: true);
            File.Move(original + ".part", original);
        }
        else
        {
            Directory.CreateDirectory(Path.GetDirectoryName(created)!);
            File.WriteAllBytes(created, []);
        }
    }

    string Relative(string path) => Path.GetRelativePath(_project, path);

    static EnumerationOptions Everything() => new() { RecurseSubdirectories = true, AttributesToSkip = 0 };

    static string[] Files(string folder) =>
        Directory.Exists(folder) ? Directory.GetFiles(folder, "*", Everything()) : [];

    static void Delete(string file, List<string> failed)
    {
        if (!File.Exists(file)) return;
        Try(file, () =>
        {
            File.SetAttributes(file, FileAttributes.Normal);
            File.Delete(file);
        }, failed);
    }

    /// <summary>Tries a few times: a process that was just stopped can hold a file for a moment.</summary>
    static void Try(string path, Action action, List<string> failed)
    {
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                action();
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                if (attempt == 5)
                {
                    failed.Add($"{path}: {ex.Message}");
                    return;
                }
                Thread.Sleep(200 * attempt);
            }
        }
    }
}
