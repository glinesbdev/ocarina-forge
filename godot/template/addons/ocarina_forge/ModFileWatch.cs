using Godot;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>An editor of Forge's that has files of the mod open. It joins <see cref="ModFileWatch.Group"/> to be told of them.</summary>
internal interface IModFileUser
{
    /// <summary>A file was changed, made or deleted on disk, by this editor itself or by anything else.</summary>
    void ModFileChanged(string path);

    /// <summary>The author renamed or moved a file in FileSystem, just now.</summary>
    void ModFileMoved(string from, string to) { }

    /// <summary>The author deleted a file, or a folder (with a <c>/</c> at its end), in FileSystem, just now.</summary>
    void ModFileRemoved(string path) { }
}

/// <summary>
/// Looks at the author's files on disk (<see cref="ModFiles"/>) while the editor runs, whoever writes them: a tab of Forge's,
/// git or another editor. Godot reads the disk only when its window comes to the front, so a file Forge makes would not be in
/// FileSystem until then, and Godot would hold on to an old copy of one it has open.
/// </summary>
[Tool]
internal partial class ModFileWatch : Node, ISerializationListener
{
    /// <summary>The group of the editors that have files of the mod open. (A rebuild of the scripts keeps it, unlike an event.)</summary>
    public const string Group = "forge_mod_files";

    const double Wait = 0.5;

    /// <summary>More new files than this are found by one look at the project: telling Godot of each takes longer.</summary>
    const int Most = 20, IconsAtOnce = 5;

    static readonly string[] Folders = [ModOverlay.Folder, $"{ModOverlay.Folder}/{Conversations.Folder}",
        $"{ModOverlay.Folder}/{OwnTalks.Folder}", $"{ModOverlay.Folder}/{ModFiles.Quests}", $"{ModOverlay.Folder}/{Shops.Folder}",
        $"{ModOverlay.Folder}/{CharacterEdits.Folder}", $"{ModOverlay.Folder}/{ModScripts.Folder}", ActorLooks.Folder, PrefabRecipes.Folder, OwnLights.Folder];

    /// <summary>What Forge's editors keep out of sight, but another program can change too.</summary>
    static readonly string[] OutOfSight = [$"{ModOverlay.Folder}/{Blocks.Folder}/{Blocks.FileName}", $"{ModOverlay.Folder}/{Cutscenes.Folder}/{Cutscenes.FileName}", OwnMusic.Shown];

    /// <summary>The files as they were at the last look.</summary>
    readonly Dictionary<string, (DateTime Written, long Length)> _seen = new(StringComparer.Ordinal);
    /// <summary>What Godot was already told of, so that a file it does not list is not told of again and again.</summary>
    readonly HashSet<string> _told = new(StringComparer.Ordinal);
    /// <summary>The files that are still to get their icons (<see cref="Icons"/>).</summary>
    readonly Queue<string> _plain = new();
    double _waited;
    bool _first = true, _iconsDone, _scanned;

    const string Itself = "forge_mod_file_watch";

    public static ModFileWatch? Current => EditorInterface.Singleton.GetBaseControl().GetTree()?.GetFirstNodeInGroup(Itself) as ModFileWatch;

    public override void _EnterTree() => AddToGroup(Itself);

    // ---- what the rows in the Inspector change (FileSettings)

    /// <summary>The files changed there, each as the last change, undo or redo left it.</summary>
    Godot.Collections.Dictionary<string, string> _put = [];

    // A build keeps this node, for the steps to undo that are its, and what is above of Godot's kind. The files are looked at as at the start.
    public void OnBeforeSerialize() { }

    public void OnAfterDeserialize() => _first = true;

    /// <summary>A change of the author's in the Inspector left a file with this text.</summary>
    internal void Keep(string path, string text) => _put[path] = text;

    /// <summary>Undoes or redoes such a change, unless something else has written the file since: that is not to be lost.</summary>
    /// <param name="path">Below the project's folder.</param>
    public void Put(string path, string text)
    {
        string disk = Path.Combine(ProjectSettings.GlobalizePath("res://"), path);
        try
        {
            // (a shop without changes has no file: it is kept here as an empty text)
            string now = Text(disk);
            bool kept = _put.TryGetValue(path, out string? known);
            if (now.Length == 0 && known is not "") { Tell($"{path} is not there any more, so nothing was undone in it."); return; }
            if (kept && now != known)
            {
                Tell($"{path} was changed by something else since, so it is left as it is.");
                return;
            }
            RunJournal.Writing(disk);
            if (text.Length == 0) File.Delete(disk);
            else
            {
                Directory.CreateDirectory(Path.GetDirectoryName(disk)!);
                File.WriteAllText(disk, text);
            }
            Keep(path, text);
            // (a placed shopkeeper shows the rows of a file too)
            foreach (var rows in Users(this).OfType<FieldsPanel>()) rows.Later();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Tell($"{path}: {ex.Message}"); }
    }

    static string Text(string disk) => File.Exists(disk) ? File.ReadAllText(disk) : "";

    /// <summary>
    /// Makes a change to a file as one step to undo. Steps of one name right after each other are one: a number that is
    /// dragged, a text that is typed. The file may come with the change, or go with it.
    /// </summary>
    /// <param name="path">Below the project's folder.</param>
    /// <param name="change">Writes the file, by the part of Forge that owns it.</param>
    /// <exception cref="InvalidOperationException">It cannot be, and why.</exception>
    internal static void Step(EditorUndoRedoManager? undo, string action, string path, Action change) => Step(undo, action, [path], change);

    /// <param name="paths">The files that may change, below the project's folder.</param>
    /// <param name="own">A value of an own actor's file that may change too. The file has more, which has steps of its own.</param>
    internal static void Step(EditorUndoRedoManager? undo, string action, string[] paths, Action change, (string Actor, string Key)? own = null)
    {
        if (undo is null || Current is not { } watch) return;
        string project = ProjectSettings.GlobalizePath("res://");
        string Now(string path) => Text(Path.Combine(project, path));
        string Value() => own is { } at ? OwnActors.Root(project, at.Actor)[at.Key]?.ToJsonString() ?? "" : "";
        var before = paths.Select(Now).ToList();
        string was, now;
        try
        {
            was = Value();
            change();
            now = Value();
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException) { throw new InvalidOperationException(ex.Message, ex); }
        var changed = paths.Select((path, at) => (Path: path, Before: before[at], After: Now(path))).Where(file => file.After != file.Before).ToList();
        if (changed.Count == 0 && now == was) return;
        undo.CreateAction(action, UndoRedo.MergeMode.Ends, watch);
        if (now != was && own is { } value && OwnActorFiles.Current is { } actors)
        {
            undo.AddDoMethod(actors, OwnActorFiles.MethodName.Put, value.Actor, value.Key, now);
            undo.AddUndoMethod(actors, OwnActorFiles.MethodName.Put, value.Actor, value.Key, was);
        }
        foreach (var file in changed)
        {
            undo.AddDoMethod(watch, MethodName.Put, file.Path, file.After);
            undo.AddUndoMethod(watch, MethodName.Put, file.Path, file.Before);
            watch.Keep(file.Path, file.After);
        }
        undo.CommitAction(execute: false);
    }

    public static IEnumerable<IModFileUser> Users(Node from) => from.GetTree().GetNodesInGroup(Group).OfType<IModFileUser>();

    /// <summary>Says something the author has to know wherever they are in the editor.</summary>
    public static void Tell(string? text)
    {
        if (text is not null) EditorInterface.Singleton.GetEditorToaster().PushToast(text, EditorToaster.Severity.Warning);
    }

    /// <summary>Takes the keyboard from a field of an editor, which keeps what is typed in it as at a click elsewhere.</summary>
    public static void Leave(Control editor)
    {
        if (editor.IsInsideTree() && editor.GetViewport()?.GuiGetFocusOwner() is { } field && editor.IsAncestorOf(field)) field.ReleaseFocus();
    }

    public override void _Process(double delta)
    {
        if ((_waited += delta) < Wait) return;
        _waited = 0;
        KeepText();
        // Telling Godot of a file draws FileSystem's list again, and a new name being typed in it would be lost.
        if (!HasWindowOpen(EditorInterface.Singleton.GetFileSystemDock())) Look();
    }

    /// <summary>Whether a menu, a question or the box for a new name is open in a part of the editor.</summary>
    static bool HasWindowOpen(Node part) =>
        part.GetChildren(true).Any(child => child is Window { Visible: true } || HasWindowOpen(child));

    void Look()
    {
        var files = EditorInterface.Singleton.GetResourceFilesystem();
        if (files.IsScanning()) return;
        string project = ProjectSettings.GlobalizePath("res://");
        var now = new Dictionary<string, (DateTime Written, long Length)>(StringComparer.Ordinal);
        var untold = new List<string>();
        bool newFolder = false;
        foreach (string folder in Folders)
        {
            var on = new DirectoryInfo(Path.Combine(project, folder));
            if (!on.Exists) continue;
            var listed = files.GetFilesystemPath($"res://{folder}/");
            foreach (var file in on.EnumerateFiles())
            {
                string path = $"res://{folder}/{file.Name}";
                if (ModFiles.Of(path) is null) continue;
                now[path] = (file.LastWriteTimeUtc, file.Length);
                if (listed is null) newFolder |= _told.Add(folder);
                else if (listed.FindFileIndex(file.Name) < 0) { if (_told.Add(path)) untold.Add(path); }
                else _told.Remove(path);
            }
            if (listed is null) continue;
            _told.Remove(folder);
            for (int i = 0; i < listed.GetFileCount(); i++)
                if (listed.GetFilePath(i) is var path && !now.ContainsKey(path) && ModFiles.Of(path) is not null && _told.Add(path)) untold.Add(path);
        }
        foreach (string path in OutOfSight)
            if (new FileInfo(Path.Combine(project, path)) is { Exists: true } file) now["res://" + path] = (file.LastWriteTimeUtc, file.Length);
        foreach (var (folder, name) in new[] { (OwnActors.Folder, OwnActors.File), (OwnItems.Folder, OwnItems.File) })
            if (new DirectoryInfo(Path.Combine(project, folder)) is { Exists: true } all)
                foreach (var own in all.EnumerateDirectories())
                    if (new FileInfo(Path.Combine(own.FullName, name)) is { Exists: true } file)
                        now[$"res://{folder}/{own.Name}/{name}"] = (file.LastWriteTimeUtc, file.Length);
        if (newFolder || untold.Count > Most) files.Scan();
        else foreach (string path in untold) files.UpdateFile(path);

        var changed = now.Where(file => !_seen.TryGetValue(file.Key, out var was) || was != file.Value).Select(file => file.Key).ToList();
        var gone = _seen.Keys.Where(path => !now.ContainsKey(path)).ToList();
        _seen.Clear();
        foreach (var (path, stamp) in now) _seen[path] = stamp;
        if (_first) _first = false;
        else foreach (string path in changed.Concat(gone))
            try { Changed(path); }
            // (the program that writes it still holds it: asked again at the next look)
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { _seen[path] = default; }
        Icons(files);
    }

    /// <summary>
    /// A project's first start with this Forge finds the files before it knows Forge's reader and its icons, and keeps them so.
    /// Once then, Godot looks at the project again and is told of each file, a few at a time as it takes a moment.
    /// </summary>
    void Icons(EditorFileSystem files)
    {
        const string section = "ocarina_forge", key = "file_icons";
        var settings = EditorInterface.Singleton.GetEditorSettings();
        if (!_iconsDone && _plain.Count == 0)
        {
            _iconsDone = (bool)settings.GetProjectMetadata(section, key, false);
            // (Godot knows the icons' classes only once it has read the project)
            if (_iconsDone || !ProjectSettings.GetGlobalClassList().Any(known => known["class"].AsString() == "ForgeFileLoader")) return;
            if (!_scanned)
            {
                _scanned = true;
                files.Scan();
                return;
            }
            foreach (string folder in new[] { ModOverlay.Folder, ActorLooks.Folder, PrefabRecipes.Folder, OwnActors.Folder, OwnItems.Folder, OwnLights.Folder }) Enqueue(files.GetFilesystemPath($"res://{folder}/"));
            _iconsDone = true;
            if (_plain.Count == 0) settings.SetProjectMetadata(section, key, true);
        }
        if (_plain.Count == 0) return;
        for (int i = 0; i < IconsAtOnce && _plain.TryDequeue(out string? path); i++)
            if (Godot.FileAccess.FileExists(path)) files.UpdateFile(path);
        if (_plain.Count == 0) settings.SetProjectMetadata(section, key, true);
    }

    void Enqueue(EditorFileSystemDirectory? folder)
    {
        if (folder is null) return;
        for (int i = 0; i < folder.GetFileCount(); i++)
            if (ModFiles.Of(folder.GetFilePath(i)) is not null) _plain.Enqueue(folder.GetFilePath(i));
        for (int i = 0; i < folder.GetSubdirCount(); i++) Enqueue(folder.GetSubdir(i));
    }

    /// <summary>
    /// Makes Godot's copy of a JSON file new in place, with its text. The Inspector has a button that saves the file it shows:
    /// an old copy would put the old text back, and one without its text is written in Godot's own form, each number as 1.0.
    /// </summary>
    static void Renew(Json held)
    {
        string file = ProjectSettings.GlobalizePath(held.ResourcePath);
        if (File.Exists(file)) held.Parse(File.ReadAllText(file), keepText: true);
    }

    /// <summary>Godot reads a changed file again itself when its window comes to the front, and its copy loses the text.</summary>
    static void KeepText()
    {
        if (EditorInterface.Singleton.GetInspector().GetEditedObject() is not Json held || held.GetParsedText().Length > 0 || ModFileInspector.FileOf(held) is null) return;
        try { Renew(held); }
        // (asked again at the next look)
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    void Changed(string path)
    {
        foreach (var user in Users(this)) user.ModFileChanged(path);
        if (path.EndsWith(".json", StringComparison.Ordinal) && ResourceLoader.HasCached(path) && ResourceLoader.GetCachedRef(path) is Json held) Renew(held);
        // What the Inspector says of the file is read again. (Rows to change there see to that themselves, or a text being typed would be lost.)
        if (EditorInterface.Singleton.GetInspector().GetEditedObject() is Resource shown && shown.ResourcePath == path
            && !Users(this).OfType<FileFieldsPanel>().Any(rows => rows.Shows(path))) shown.NotifyPropertyListChanged();
    }
}
