using System.Collections.Concurrent;

namespace OcarinaForge.Project;

/// <summary>What <see cref="ReadAhead"/> asks of the engine. Files are <c>res://</c> paths.</summary>
public interface IFileLoader
{
    /// <summary>The files this one needs. Called on another thread than the rest.</summary>
    IEnumerable<string> Needs(string file);

    /// <summary>Starts reading one file on a loading thread. False when the engine refuses.</summary>
    bool Request(string file);

    /// <summary>How far a requested file is.</summary>
    MapRead Poll(string file);

    /// <summary>Ends a request, waiting if it still runs, and keeps what was read. False for nothing.</summary>
    bool Take(string file);

    /// <summary>Lets go of everything <see cref="Take"/> kept.</summary>
    void Release();
}

/// <summary>
/// Reads a scene and everything it needs, many files at once, each with a request of its own. Another thread lists the
/// files, and the editor's thread asks for each one once all it needs has been read, takes what is done, and keeps it.
/// <para>
/// Two shorter ways do not hold up in Godot 4.7.2. One request for the scene with sub-threads is a little quicker, but
/// nothing it reads is ever freed, so a map stays in memory after its scene is closed. Asking for every file at once,
/// or reading them on threads of our own, makes loading threads wait for one another, and the editor hung when its file
/// list opened the map being read.
/// </para>
/// </summary>
public sealed class ReadAhead(IFileLoader files)
{
    /// <summary>The most files asked for and not yet taken: all that giving up has to wait for.</summary>
    public const int AtOnce = 512;

    sealed record Listed(string File, string[] Needs);

    /// <summary>A file that cannot be asked for yet.</summary>
    sealed class Blocked(string file)
    {
        public string File => file;
        public int Missing;
    }

    readonly List<string> _asked = [];
    readonly Queue<string> _ready = new();
    readonly HashSet<string> _read = new(StringComparer.Ordinal);
    /// <summary>For a file not read yet, those that wait for it.</summary>
    readonly Dictionary<string, List<Blocked>> _waiting = new(StringComparer.Ordinal);
    ConcurrentQueue<Listed> _found = new();
    CancellationTokenSource? _stop;
    Task _listing = Task.CompletedTask;
    int _listed;
    bool _failed;

    /// <summary>How many files are read.</summary>
    public int Count => _read.Count;

    public void Start(string scene)
    {
        Release();
        var found = _found;
        _stop = new CancellationTokenSource();
        var stop = _stop.Token;
        _listing = Task.Run(() => List(scene, found, stop));
    }

    /// <summary>Takes what has been read and asks for more. Call it until it no longer says the read runs.</summary>
    /// <param name="progress">The share of the files that is read, or 0 while they are still being listed.</param>
    public MapRead Poll(out float progress)
    {
        // Looked at before the queue, so that a file listed just now is not taken for the end.
        bool listed = _listing.IsCompleted;
        if (_listing.IsFaulted) _failed = true;
        for (int i = _asked.Count - 1; i >= 0; i--)
        {
            var state = files.Poll(_asked[i]);
            if (state == MapRead.Running) continue;
            // A failed request is taken too: that is what ends it.
            Take(_asked[i]);
            if (state == MapRead.Failed) _failed = true;
            _asked.RemoveAt(i);
        }
        while (_found.TryDequeue(out var found)) Sort(found);
        while (!_failed && _asked.Count < AtOnce && _ready.TryDequeue(out string? file))
        {
            if (files.Request(file)) _asked.Add(file);
            else _failed = true;
        }
        int count = Volatile.Read(ref _listed);
        progress = listed && !_failed ? (float)_read.Count / Math.Max(1, count) : 0;
        // One file that cannot be read is enough: the editor's own opening says what is wrong.
        if (_failed) return MapRead.Failed;
        return listed && _read.Count == count ? MapRead.Done : MapRead.Running;
    }

    /// <summary>
    /// Asks for no more files, waits for those asked for, and keeps all that was read. True when something was read and
    /// nothing failed.
    /// </summary>
    public bool Hold()
    {
        Stop();
        foreach (string file in _asked) Take(file);
        _asked.Clear();
        return !_failed && _read.Count > 0;
    }

    /// <summary>Ends any read and lets go of it.</summary>
    public void Release()
    {
        Hold();
        files.Release();
        _ready.Clear();
        _read.Clear();
        _waiting.Clear();
        _found = new ConcurrentQueue<Listed>();
        _listed = 0;
        _failed = false;
    }

    /// <summary>Makes a listed file ready to ask for, or notes what it waits for.</summary>
    void Sort(Listed found)
    {
        var blocked = new Blocked(found.File);
        foreach (string need in found.Needs)
        {
            if (_read.Contains(need)) continue;
            if (!_waiting.TryGetValue(need, out var waiting)) _waiting.Add(need, waiting = []);
            waiting.Add(blocked);
            blocked.Missing++;
        }
        if (blocked.Missing == 0) _ready.Enqueue(found.File);
    }

    void Take(string file)
    {
        if (!files.Take(file))
        {
            _failed = true;
            return;
        }
        _read.Add(file);
        if (!_waiting.Remove(file, out var waiting)) return;
        foreach (var blocked in waiting)
            if (--blocked.Missing == 0) _ready.Enqueue(blocked.File);
    }

    void Stop()
    {
        if (_stop is null) return;
        _stop.Cancel();
        try
        {
            _listing.Wait();
        }
        catch (AggregateException)
        {
            _failed = true;
        }
        _stop.Dispose();
        _stop = null;
        _listing = Task.CompletedTask;
    }

    /// <summary>Lists each file once, after the ones it needs.</summary>
    void List(string scene, ConcurrentQueue<Listed> found, CancellationToken stop)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var listed = new HashSet<string>(StringComparer.Ordinal);
        Visit(scene);

        void Visit(string file)
        {
            if (stop.IsCancellationRequested || !seen.Add(file)) return;
            string[] needs = files.Needs(file).Distinct(StringComparer.Ordinal).ToArray();
            foreach (string need in needs) Visit(need);
            if (stop.IsCancellationRequested) return;
            // A file that needs this one back is not listed yet, and is not waited for: neither would ever be read.
            found.Enqueue(new Listed(file, needs.Where(listed.Contains).ToArray()));
            listed.Add(file);
            Interlocked.Increment(ref _listed);
        }
    }
}
