using System.Diagnostics;
using System.Globalization;

namespace OcarinaForge.Project;

/// <summary>A map scene that is in a project, as a list names it.</summary>
/// <param name="Age">child, adult, shared, or empty for the scene projects made before there were ages.</param>
public sealed record ProjectMap(string Name, string Age, string Scene)
{
    public static readonly IReadOnlyList<string> Ages = ["child", "adult", "shared"];

    /// <summary>The name with the age, which tells apart the two maps of one place.</summary>
    public string Title => Age.Length > 0 ? $"{Name} ({Age})" : Name;

    /// <summary>The map scenes on disk, by age and then name. A large project's manifest is slow to read.</summary>
    public static IReadOnlyList<ProjectMap> List(string projectDir)
    {
        var maps = new List<ProjectMap>();
        foreach (string age in Ages)
        {
            string folder = ProjectPaths.Disk(projectDir, $"res://maps/{age}");
            if (!Directory.Exists(folder)) continue;
            maps.AddRange(Directory.EnumerateFiles(folder)
                .Where(file => file.EndsWith(".tscn", StringComparison.Ordinal))
                .Select(file => Path.GetFileNameWithoutExtension(file))
                .Select(stem => new ProjectMap(MapSelection.DisplayName(stem), age, new MapPaths(stem, age).Scene))
                .OrderBy(map => map.Name, StringComparer.OrdinalIgnoreCase));
        }
        if (File.Exists(ProjectPaths.Disk(projectDir, ProjectPaths.LegacyMapScene)))
            maps.Add(new ProjectMap("Hyrule Field", "", ProjectPaths.LegacyMapScene));
        return maps;
    }

    /// <summary>Whether a <c>res://</c> path is where <see cref="List"/> finds a map: <c>res://maps/&lt;age&gt;/&lt;map&gt;.tscn</c>.</summary>
    public static bool IsScene(string resPath)
    {
        if (resPath == ProjectPaths.LegacyMapScene) return true;
        const string root = "res://maps/";
        if (!resPath.StartsWith(root, StringComparison.Ordinal) || !resPath.EndsWith(".tscn", StringComparison.Ordinal))
            return false;
        string[] parts = resPath[root.Length..].Split('/');
        return parts.Length == 2 && Ages.Contains(parts[0]) && parts[1].Length > ".tscn".Length;
    }

    /// <summary>
    /// What to read ahead for a scene: a map, or a scene that is part of one and needs most of what the map does, as
    /// <c>res://maps/&lt;age&gt;/&lt;map&gt;/Actors.scn</c>. Null for any other scene.
    /// </summary>
    public static ProjectMap? Of(string resPath)
    {
        if (resPath == ProjectPaths.LegacyMapScene) return new ProjectMap("Hyrule Field", "", resPath);
        const string root = "res://maps/";
        if (!resPath.StartsWith(root, StringComparison.Ordinal)) return null;
        string[] parts = resPath[root.Length..].Split('/');
        if (IsScene(resPath)) return new ProjectMap(MapSelection.DisplayName(parts[1][..^".tscn".Length]), parts[0], resPath);
        if (parts.Length != 3 || !Ages.Contains(parts[0]) || Path.GetExtension(parts[2]) is not (".scn" or ".tscn")) return null;
        string part = Path.GetFileNameWithoutExtension(parts[2]);
        return part.Length == 0 ? null : new ProjectMap($"{MapSelection.DisplayName(parts[1])}, {part}", parts[0], resPath);
    }

    /// <summary>
    /// The editor's open scenes, split into the maps and their parts, which Forge reopens by reading ahead, and the
    /// rest, which the editor reopens itself, each in their order.
    /// </summary>
    public static (string[] Others, string[] Maps) SplitOpen(IEnumerable<string> open)
    {
        var list = open.Where(scene => scene.Length > 0).ToList();
        return ([.. list.Where(scene => Of(scene) is null)], [.. list.Where(scene => Of(scene) is not null)]);
    }
}

public enum MapRead { Running, Done, Failed }

/// <summary>What <see cref="MapOpening"/> asks of the editor. Scenes are <c>res://</c> paths.</summary>
public interface IMapEditor
{
    /// <summary>False where reading ahead must not be used, as in a headless Godot.</summary>
    bool CanReadAhead { get; }

    /// <summary>Whether the scene has a tab.</summary>
    bool IsOpen(string scene);

    /// <summary>Whether the scene is the one being edited.</summary>
    bool IsShown(string scene);

    /// <summary>The editor's own opening, which also switches to an open scene's tab.</summary>
    void Open(string scene);

    /// <summary>Starts reading the scene's files on other threads. False when the engine refuses.</summary>
    bool StartRead(string scene);

    /// <summary>How far a started read is.</summary>
    /// <param name="progress">From 0 to 1, or 0 while it is not known how much there is to read.</param>
    /// <param name="files">How many files are read.</param>
    MapRead Poll(string scene, out float progress, out int files);

    /// <summary>
    /// Ends a started read, waiting for what is on its way, and keeps what was read. False when the read failed or made
    /// nothing.
    /// </summary>
    bool Hold(string scene);

    /// <summary>Lets go of what <see cref="Hold"/> kept.</summary>
    void Release();
}

/// <summary>
/// Opens one map at a time: reads its files on loading threads while the editor stays in use, then asks the editor to
/// open it, and lets go of what was read once the map is shown. When the read cannot be used, the map is opened the
/// usual way. <see cref="Step"/> does the work, a little for each editor frame.
/// </summary>
public sealed class MapOpening(IMapEditor editor)
{
    /// <summary>How many steps the editor has to show a scene it was asked to open.</summary>
    public const int ShowSteps = 120;

    enum Stage { Idle, Reading, Opening, Showing }

    readonly Stopwatch _clock = new();
    Stage _stage;
    ProjectMap? _map;
    /// <summary>A read was started and what it read has not been taken yet.</summary>
    bool _unclaimed;
    /// <summary>The editor may draw frames, and so step again, from inside a call to it.</summary>
    bool _inside;
    int _waited;

    /// <summary>A map was asked for and is not open yet.</summary>
    public bool Busy => _stage != Stage.Idle;

    /// <summary>The files are being read, and the editor can be used meanwhile.</summary>
    public bool Reading => _stage == Stage.Reading;

    /// <summary>From 0 to 1, and 0 while it is not yet known how much there is to read.</summary>
    public float Progress { get; private set; }

    /// <summary>What to tell the user.</summary>
    public string Message { get; private set; } = "";

    public void Request(ProjectMap map)
    {
        if (_inside) return;
        // Switching to a tab costs nothing, and leaves a read of another map to finish.
        if (_map?.Scene != map.Scene && editor.IsOpen(map.Scene))
        {
            _inside = true;
            try
            {
                editor.Open(map.Scene);
            }
            finally
            {
                _inside = false;
            }
            if (!Busy) Message = $"Switched to {map.Title}.";
            return;
        }
        if (Busy)
        {
            // One at a time: two maps read together would take their memory together.
            Message = _map!.Scene == map.Scene
                ? $"{map.Title} is already being opened."
                : $"{_map.Title} is still being opened. Open {map.Title} after it.";
            return;
        }
        _map = map;
        _waited = 0;
        Progress = 0;
        _clock.Restart();
        if (!editor.CanReadAhead)
            Usual($"Reading ahead needs a Godot with a window. Opening {map.Title} the usual way.");
        else if (!editor.StartRead(map.Scene))
            Usual($"{map.Title} could not be read ahead. Opening it the usual way; the editor waits until it is open.");
        else
        {
            _unclaimed = true;
            _stage = Stage.Reading;
            Message = Reads(0);
        }
    }

    /// <summary>
    /// Gives up reading ahead and opens the map the usual way, which keeps what is read by then. The editor waits.
    /// </summary>
    public void OpenUsualWay()
    {
        if (_stage != Stage.Reading || _inside) return;
        Usual($"Stopped reading ahead. Opening {_map!.Title} the usual way; the editor waits until it is open.");
    }

    public void Step()
    {
        if (_inside || _stage == Stage.Idle) return;
        _inside = true;
        try
        {
            if (_stage == Stage.Reading) Follow();
            // A step later than the message, so that it is drawn before the editor stops to open the scene.
            else if (_stage == Stage.Opening) Show();
            else Check();
        }
        catch (Exception ex)
        {
            string title = _map!.Title;
            Close();
            Message = $"Could not open {title}. {ex.Message}";
        }
        finally
        {
            _inside = false;
        }
    }

    /// <summary>
    /// Stops without opening anything, as when the editor closes or the addon is switched off. Waits for the files on
    /// their way, so that nothing of a read is left behind.
    /// </summary>
    public void Close()
    {
        if (_stage == Stage.Idle) return;
        _stage = Stage.Idle;
        try
        {
            Claim();
        }
        finally
        {
            editor.Release();
            _map = null;
            Message = "";
        }
    }

    void Follow()
    {
        // Opened another way meanwhile: there is nothing left to read it for, and switching to it would be a surprise.
        if (editor.IsOpen(_map!.Scene))
        {
            string title = _map.Title;
            Close();
            Message = $"{title} is open.";
            return;
        }
        var state = editor.Poll(_map.Scene, out float progress, out int files);
        Progress = Math.Max(Progress, progress);
        if (state == MapRead.Running)
        {
            Message = Reads(files);
            return;
        }
        if (state == MapRead.Done && Claim())
        {
            Progress = 1;
            _stage = Stage.Opening;
            Message = $"Opening {_map.Title}. The editor waits until it is open.";
            return;
        }
        Usual($"Reading {_map.Title} ahead failed. Opening it the usual way; the Output panel may say why.");
    }

    void Show()
    {
        // Still unclaimed when reading ahead was given up: wait for it here, with the message on screen.
        Claim();
        _stage = Stage.Showing;
        editor.Open(_map!.Scene);
        Check();
    }

    void Check()
    {
        if (editor.IsShown(_map!.Scene))
            Finish(string.Create(CultureInfo.InvariantCulture,
                $"Opened {_map.Title} in {_clock.Elapsed.TotalSeconds:0.0} s."));
        else if (++_waited >= ShowSteps)
            Finish($"The editor did not show {_map.Title}. The Output panel may say why.");
    }

    void Finish(string message)
    {
        // The open scene holds what it needs. Anything else that was read would only take memory.
        editor.Release();
        _stage = Stage.Idle;
        _map = null;
        Message = message;
    }

    void Usual(string message)
    {
        _stage = Stage.Opening;
        Message = message;
    }

    /// <summary>Takes what a started read made. False when there is no read or it made nothing.</summary>
    bool Claim()
    {
        if (!_unclaimed) return false;
        _unclaimed = false;
        return editor.Hold(_map!.Scene);
    }

    // The count shows that the read moves while it is not yet known how much there is.
    string Reads(int files)
    {
        string count = files > 0 ? $", {files.ToString("N0", CultureInfo.InvariantCulture)} files so far" : "";
        return $"Reading {_map!.Title}{count}. You can keep working; it opens when it is read.";
    }
}
