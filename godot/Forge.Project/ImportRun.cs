using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;

namespace OcarinaForge.Project;

/// <summary>How a <see cref="ImportRun"/> ended.</summary>
public enum ImportEnd { None, Done, Cancelled, Failed }

/// <summary>
/// Imports maps into the project that is open in the Godot editor while the editor stays in use. That takes minutes
/// for a large map and cannot leave the thread it runs on, so a second Godot without a window does it, as for the
/// builder, and everything else that takes long is done on another thread. <see cref="Step"/> follows it, once for each
/// editor frame, and never waits. When the run is cancelled or fails, the project is put back as it was
/// (<see cref="MapAdding.Undo"/>).
/// </summary>
/// <param name="godot">The Godot program.</param>
/// <param name="arguments">What it is started with, which makes it import the project's maps.</param>
public sealed class ImportRun(string projectDir, string godot, IReadOnlyList<string> arguments)
{
    enum Stage { Idle, Preparing, Importing, Finishing, Undoing }

    /// <summary>Lines kept to say why an import failed.</summary>
    const int Kept = 200;

    readonly Stopwatch _clock = new();
    readonly ConcurrentQueue<string> _heard = new();
    readonly ConcurrentQueue<string> _lines = new();
    readonly List<string> _errors = [];
    readonly List<string> _written = [];
    Stage _stage;
    Task? _work;
    Process? _process;
    RunJournal? _journal;
    ImportStep? _step;
    string _about = "";
    string _problem = "";
    bool _cancelled;
    bool _done;

    /// <summary>What a Godot is started with to import a project's maps and tell its steps.</summary>
    /// <param name="full">Whether to import again what is up to date.</param>
    public static IReadOnlyList<string> Arguments(string projectDir, bool full = false) =>
        ["--headless", "--path", projectDir, "--", "--generate", $"{Steps}{Environment.ProcessId}", .. full ? new[] { "--full" } : []];

    /// <summary>The argument that has an import tell its steps, with the ID of the program it does so for.</summary>
    const string Steps = "--steps=";

    /// <summary>
    /// For the Godot that imports: whether it is to tell its steps. It then ends with the program that started it. After
    /// a crash of the editor nobody would be left to stop it, and the next editor could start another beside it.
    /// </summary>
    public static bool TellsSteps(IEnumerable<string> arguments)
    {
        if (arguments.FirstOrDefault(argument => argument.StartsWith(Steps, StringComparison.Ordinal)) is not { } asked
            || !int.TryParse(asked[Steps.Length..], NumberStyles.None, CultureInfo.InvariantCulture, out int id)) return false;
        new Thread(() =>
        {
            try
            {
                using var starter = Process.GetProcessById(id);
                starter.WaitForExit();
            }
            // (it has ended already)
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException) { }
            Process.GetCurrentProcess().Kill();
        }) { IsBackground = true }.Start();
        return true;
    }

    /// <summary>From the start until the project holds the maps or is as it was.</summary>
    public bool Busy => _stage != Stage.Idle;

    /// <summary>Whether <see cref="Cancel"/> would do something.</summary>
    public bool CanCancel => !_cancelled && _stage is Stage.Preparing or Stage.Importing;

    /// <summary>From 0 to 1, or null while it is not known how much there is to do.</summary>
    public float? Progress => _stage == Stage.Importing ? _step?.Progress : null;

    /// <summary>What to tell the user while it runs.</summary>
    public string Message => _stage switch
    {
        Stage.Undoing => _cancelled ? "Cancelled. Putting the project back as it was." : "Putting the project back as it was.",
        Stage.Finishing => "The files are written. Noting them for the editor.",
        Stage.Importing when _step is { } step => string.Create(CultureInfo.InvariantCulture,
            $"{step.Message}\n{(step.Total > 1 ? $"Map {Math.Min(step.Done + 1, step.Total)} of {step.Total}, " : "")}{Time}. {Free}"),
        _ => $"{_about}\n{Time}. {Free}",
    };

    const string Free = "You can go on working.";

    string Time => string.Create(CultureInfo.InvariantCulture, $"{(int)_clock.Elapsed.TotalMinutes}:{_clock.Elapsed.Seconds:00}");

    public ImportEnd End { get; private set; }

    /// <summary>Why it failed.</summary>
    public string Problem => _problem;

    /// <summary>The map scenes the import wrote.</summary>
    public IReadOnlyList<string> Written => _written;

    /// <summary>What the import is to do, once it is known.</summary>
    public BuildPlan? Plan { get; private set; }

    /// <summary>What the project held before, which a cancelled run leaves.</summary>
    public ManifestDocument? Held { get; private set; }

    /// <summary>What could not be undone.</summary>
    public IReadOnlyList<string> Left { get; private set; } = [];

    /// <param name="about">What to say until the import tells its first step.</param>
    /// <param name="change">Puts the maps in the project's request. Runs on another thread.</param>
    public void Start(string about, Func<BuildPlan> change)
    {
        if (Busy) throw new InvalidOperationException("Maps are being added.");
        (_about, _problem, _cancelled, _done, _step, End, Plan, Held, Left) =
            (about, "", false, false, null, ImportEnd.None, null, null, []);
        _errors.Clear();
        _written.Clear();
        _lines.Clear();
        _heard.Clear();
        _clock.Restart();
        _stage = Stage.Preparing;
        _work = Task.Run(() =>
        {
            _journal = RunJournal.Start(projectDir, inEditor: true);
            using var step = RunJournal.Step(projectDir);
            Held = ManifestStore.Load(projectDir);
            Plan = change();
        });
    }

    public void Cancel()
    {
        if (!CanCancel) return;
        _cancelled = true;
        // A started change of the request ends first; it is short.
        if (_stage == Stage.Importing) Undo();
    }

    /// <summary>What the import said since the last call, without its steps and the names of the files it wrote.</summary>
    public IEnumerable<string> TakeLines()
    {
        while (_lines.TryDequeue(out string? line)) yield return line;
    }

    /// <param name="scanning">Whether the editor is reading the project's files, and will write its list of them itself.</param>
    public void Step(bool scanning = false)
    {
        Listen();
        switch (_stage)
        {
            case Stage.Preparing when _work!.IsCompleted:
                if (_work.Exception?.InnerException is { } refused) Fail(refused.Message);
                else if (_cancelled) Undo();
                else Launch();
                break;
            // It counts as ended some seconds before Windows has taken its memory back, and its last lines can come then.
            case Stage.Importing when _process!.HasExited && (_work ??= _process.WaitForExitAsync()).IsCompleted:
                Listen();
                int code = _process.ExitCode;
                Release();
                if (code == 0 && _done) Finish(scanning);
                else Fail(_errors.Count > 0 ? _errors[0] : $"The import ended early (code {code}).");
                break;
            case Stage.Finishing when _work!.IsCompleted:
                End = ImportEnd.Done;
                Rest();
                break;
            case Stage.Undoing when _work!.IsCompleted:
                if (_work.Exception?.InnerException is { } kept) Left = [.. Left, kept.Message];
                End = _cancelled ? ImportEnd.Cancelled : ImportEnd.Failed;
                Rest();
                break;
        }
    }

    /// <summary>
    /// Stops at once and puts the project back, for when the editor closes. Waits until that is done. Maps that are
    /// written whole stay.
    /// </summary>
    public void Close()
    {
        if (!Busy) return;
        if (_stage == Stage.Preparing)
        {
            _cancelled = true;
            Wait();
        }
        if (_stage is Stage.Preparing or Stage.Importing) Undo();
        Wait();
        End = _stage == Stage.Finishing ? ImportEnd.Done : ImportEnd.Cancelled;
        Rest();

        void Wait()
        {
            try { _work?.Wait(); }
            catch (AggregateException) { }
        }
    }

    void Launch()
    {
        var start = new ProcessStartInfo(godot)
        {
            WorkingDirectory = projectDir, UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = System.Text.Encoding.UTF8, StandardErrorEncoding = System.Text.Encoding.UTF8,
        };
        foreach (string argument in arguments) start.ArgumentList.Add(argument);
        try
        {
            _process = Process.Start(start) ?? throw new InvalidOperationException("Godot did not start.");
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            Fail($"{Path.GetFileName(godot)} could not be started. {ex.Message}");
            return;
        }
        // The editor goes first: the import uses what it leaves.
        try { _process.PriorityClass = ProcessPriorityClass.BelowNormal; }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or PlatformNotSupportedException) { }
        _process.OutputDataReceived += (_, line) => { if (line.Data is { } text) _heard.Enqueue(text); };
        _process.ErrorDataReceived += (_, line) => { if (line.Data is { } text) _heard.Enqueue(text); };
        _process.BeginOutputReadLine();
        _process.BeginErrorReadLine();
        _work = null;
        _stage = Stage.Importing;
    }

    void Listen()
    {
        while (_heard.TryDequeue(out string? line))
        {
            // What Godot says as it closes is of no use to the user.
            if (_done || line.Trim().Length == 0) continue;
            if (ImportStep.Read(line) is { } step) _step = step;
            else if (line.StartsWith(Finished, StringComparison.Ordinal)) _done = true;
            else if (!EachFile(line)) _lines.Enqueue(line);
            if (line.StartsWith(MapWritten, StringComparison.Ordinal)) _written.Add(line[MapWritten.Length..].Trim());
            if (_errors.Count < Kept && Exception(line) is { } error) _errors.Add(error);
        }
    }

    /// <summary>What the import says last, when it went well.</summary>
    const string Finished = "generate done";

    const string MapWritten = "generate map written ";

    static bool EachFile(string line) =>
        line.StartsWith("generate texture ", StringComparison.Ordinal) || line.StartsWith("generate model ", StringComparison.Ordinal);

    /// <summary>The message of an exception the import printed: <c>System.InvalidOperationException: could not ...</c></summary>
    static string? Exception(string line)
    {
        int at = line.IndexOf("Exception: ", StringComparison.Ordinal);
        return at < 0 || line[..at].Contains(' ') && !line.StartsWith("ERROR: ", StringComparison.Ordinal)
            ? null : line[(at + "Exception: ".Length)..].Trim();
    }

    void Finish(bool scanning)
    {
        _stage = Stage.Finishing;
        _work = Task.Run(() =>
        {
            _journal?.Commit();
            // A scan under way writes the same file when it ends.
            if (!scanning) EditorScanCache.Note(projectDir, _lines.Enqueue);
        });
    }

    void Fail(string problem)
    {
        _problem = problem;
        Undo();
    }

    void Undo()
    {
        _stage = Stage.Undoing;
        var process = _process;
        _process = null;
        _work = Task.Run(() =>
        {
            Stop(process);
            Left = _journal is { } journal ? MapAdding.Undo(projectDir, journal) : [];
        });
    }

    /// <summary>Ends the Godot this run started, with what it started, and waits until its files are free.</summary>
    static void Stop(Process? process)
    {
        if (process is null) return;
        using (process)
        {
            try
            {
                process.Kill(entireProcessTree: true);
                process.WaitForExit(10_000);
            }
            catch (Exception ex) when (ex is InvalidOperationException or Win32Exception or AggregateException) { }
        }
    }

    void Release()
    {
        _process?.Dispose();
        _process = null;
    }

    void Rest()
    {
        _stage = Stage.Idle;
        _work = null;
        _journal = null;
        _clock.Stop();
    }
}
