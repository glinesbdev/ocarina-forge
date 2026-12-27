using Godot;
using OcarinaForge.Project;
namespace OcarinaForge.Generated;

/// <summary>
/// Imports from the dump into the project that is open, for Add maps and Reimport from dump. A Godot of its own does
/// it (<see cref="ImportRun"/>, <see cref="ProjectEmitter.Generate"/>), so the editor stays in use. One runs at a time.
/// </summary>
public partial class ProjectImport : Node, ISerializationListener
{
    ImportRun? _run;
    Action<string>? _tell;
    Action<string, bool>? _ended;
    /// <summary>What not to work on meanwhile.</summary>
    string _leave = "";
    /// <summary>What the editor has still to do once the files are there.</summary>
    After _after;
    /// <summary>Maps that were written again and are open.</summary>
    readonly Queue<string> _reload = [];
    /// <summary>Those of them with changes that are not saved.</summary>
    readonly List<string> _kept = [];

    enum After { Nothing, Scan, Scanning, Reload }

    public bool Busy => _run is not null;

    /// <summary>Whether <see cref="Cancel"/> would do something.</summary>
    public bool CanCancel => _run?.CanCancel == true;

    /// <summary>From 0 to 1, or null while it is not known how much there is to do.</summary>
    public float? Progress => _run?.Progress;

    /// <summary>What the project held before the import that is running, or null when none is.</summary>
    internal static ManifestDocument? HeldMeanwhile { get; private set; }

    static string ProjectDir => ProjectSettings.GlobalizePath("res://");

    public override void _Ready()
    {
        SetProcess(Busy);
        if (RunJournal.Unfinished(ProjectDir) is not { } journal) return;
        var left = MapAdding.Undo(ProjectDir, journal);
        foreach (string item in left) GD.PushWarning($"Could not undo {item}");
        string text = "Godot ended while maps were being imported. "
            + (left.Count == 0 ? "The project is as it was before; start the import again."
                : $"{left.Count} files could not be put back; copies are under {Backups.Folder}. See the Output panel.");
        GD.Print(text);
        EditorInterface.Singleton.GetEditorToaster().PushToast(text);
        _after = After.Scan;
        SetProcess(true);
    }

    /// <param name="about">What to say until the import tells its first step.</param>
    /// <param name="change">Changes the project's request for the import. Runs on another thread.</param>
    /// <param name="again">Maps that are written again, which the author should leave alone if they are open.</param>
    /// <param name="tell">Told what the import is doing whenever that changes.</param>
    /// <param name="ended">Told what became of it, and whether the project holds what was asked for.</param>
    /// <param name="full">Whether to import again what is up to date.</param>
    public void Start(string about, Func<BuildPlan> change, IEnumerable<MapPaths> again, Action<string> tell,
        Action<string, bool> ended, bool full = false)
    {
        if (Busy) throw new InvalidOperationException(MapAddDock.Wait);
        string project = ProjectDir;
        var open = EditorInterface.Singleton.GetOpenScenes();
        var leave = again.Where(map => open.Contains(map.Scene)).Select(map => ProjectUpdate.Describe(map)).ToArray();
        _leave = leave.Length == 0 ? "" : $"\nLeave {string.Join(", ", leave)} alone until then: it is written again.";
        (_tell, _ended) = (tell, ended);
        _run = new ImportRun(project, OS.GetExecutablePath(), ImportRun.Arguments(project, full));
        _run.Start(about, change);
        // Until it is known, nothing the project holds is certain to stay.
        HeldMeanwhile = new ManifestDocument();
        SetProcess(true);
        tell(_run.Message + _leave);
    }

    public void Cancel()
    {
        if (_run is not { CanCancel: true } run) return;
        run.Cancel();
        _tell?.Invoke(run.Message);
    }

    /// <summary>
    /// Stops what is running and puts the project back, for when the editor closes or the addon is switched off.
    /// </summary>
    public void Close()
    {
        if (_run is not { } run) return;
        run.Close();
        _after = After.Scan;
        Rest();
    }

    void Rest()
    {
        (_run, _tell, _ended) = (null, null, null);
        _reload.Clear();
        _kept.Clear();
        HeldMeanwhile = null;
    }

    /// <summary>The scripts are about to be reloaded, which forgets what is running.</summary>
    public void OnBeforeSerialize() => StopForBuild();

    /// <summary>Stops the import that is running, for a build of the scripts.</summary>
    /// <returns>What became of it, or null when none was running.</returns>
    internal string? StopForBuild()
    {
        if (_run is not { } run) return null;
        var ended = _ended;
        Close();
        // It may have been over but for the last notes.
        bool done = run.End == ImportEnd.Done;
        string text = done ? "\nScene > Reload Saved Scene shows a map that was open and is written again."
            : "The project's scripts were built, which stopped the import. The project is as it was; start it again.";
        ended?.Invoke(text, done);
        return done ? "The import is finished." + text : text;
    }

    /// <summary>Whether Godot is still to be told of the files an import left.</summary>
    internal bool Scans => _after != After.Nothing;

    public void OnAfterDeserialize()
    {
    }

    public override void _Process(double delta)
    {
        bool scanning = EditorInterface.Singleton.GetResourceFilesystem().IsScanning();
        if (_after != After.Nothing && !scanning) Next();
        if (_run is not { } run)
        {
            SetProcess(_after != After.Nothing);
            return;
        }
        if (run.End == ImportEnd.Done) return;
        run.Step(scanning);
        foreach (string line in run.TakeLines()) Print(line);
        if (run.Held is { } held) HeldMeanwhile = held;
        if (run.Busy)
        {
            _tell?.Invoke(run.Message + (run.CanCancel ? _leave : ""));
            return;
        }
        _after = After.Scan;
        if (run.End == ImportEnd.Done)
        {
            TakeTranslations();
            return;
        }
        var ended = _ended;
        Rest();
        ended?.Invoke(Undone(run), false);
    }

    /// <summary>
    /// Has the editor take over what the import wrote or put back, one thing for each frame. A large map that is loaded
    /// while the files are being listed takes several times as long, and stops the editor for all of it.
    /// </summary>
    void Next()
    {
        var editor = EditorInterface.Singleton;
        if (_after == After.Scan)
        {
            editor.GetResourceFilesystem().Scan();
            // After an import that was undone there is nothing more to do.
            _after = _run?.End == ImportEnd.Done ? After.Scanning : After.Nothing;
            return;
        }
        if (_after == After.Scanning)
        {
            var open = editor.GetOpenScenes();
            foreach (string scene in _run!.Written.Where(open.Contains)) _reload.Enqueue(scene);
            _after = After.Reload;
            if (_reload.Count > 0)
            {
                // Said a frame before, as the editor stops for it.
                _tell?.Invoke($"The files are written. Loading {string.Join(", ", _reload.Select(Name))} again, as it is open.");
                return;
            }
        }
        if (_reload.TryDequeue(out string? next))
        {
            if (editor.GetUnsavedScenes().Contains(next)) _kept.Add(next);
            else if (editor.GetOpenScenes().Contains(next)) editor.ReloadSceneFromPath(next);
            if (_reload.Count > 0) return;
        }
        var ended = _ended;
        string kept = _kept.Count == 0 ? "" : $"\n{string.Join(", ", _kept.Select(Name))} was written again, and has changes of yours "
            + "that are not saved. Saving them puts the old map back; Scene > Reload Saved Scene shows the new one.";
        _after = After.Nothing;
        Rest();
        ended?.Invoke(kept, true);

        static string Name(string scene) => ProjectUpdate.Describe(MapPaths.ForScene(scene));
    }

    /// <summary>What the other Godot says, in the Output panel.</summary>
    static void Print(string line)
    {
        const string warning = "WARNING: ", error = "ERROR: ";
        // The first line of every Godot, and where in the engine a warning came from.
        if (line.StartsWith("Godot Engine v", StringComparison.Ordinal) || line.StartsWith("   ", StringComparison.Ordinal)) return;
        if (line.StartsWith(warning, StringComparison.Ordinal)) GD.PushWarning(line[warning.Length..]);
        else if (line.StartsWith(error, StringComparison.Ordinal)) GD.PushError(line[error.Length..]);
        else GD.Print(line);
    }

    /// <summary>
    /// The import can add languages to project.godot. The editor would write its own list over them when it next saves.
    /// </summary>
    static void TakeTranslations()
    {
        using var file = new ConfigFile();
        if (file.Load("res://project.godot") != Error.Ok) return;
        foreach (string setting in new[] { "internationalization/locale/translations", GameText.OneLanguageSetting })
        {
            int slash = setting.IndexOf('/');
            if (file.HasSectionKey(setting[..slash], setting[(slash + 1)..]))
                ProjectSettings.SetSetting(setting, file.GetValue(setting[..slash], setting[(slash + 1)..]));
        }
    }

    /// <summary>The project is as it was. Says why.</summary>
    static string Undone(ImportRun run)
    {
        // Refused before anything was imported: there is nothing to say but the reason.
        if (run.End == ImportEnd.Failed && run.Plan is null && run.Left.Count == 0) return run.Problem;
        if (run.End == ImportEnd.Failed) GD.PushError($"The import failed: {run.Problem}");
        foreach (string item in run.Left) GD.PushWarning($"Could not undo {item}");
        string why = run.End == ImportEnd.Cancelled ? "Cancelled." : $"The import failed. {run.Problem}";
        return run.Left.Count > 0
            ? $"{why} {run.Left.Count} files could not be put back; copies are under {Backups.Folder}. See the Output panel."
            : $"{why} The project is as it was, with what you saved meanwhile.";
    }
}
