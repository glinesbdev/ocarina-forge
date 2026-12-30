using System.Text.Json.Nodes;
using Godot;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// Keeps the files of the author's own actors (<see cref="OwnActors"/>) and props (<see cref="OwnProps"/>) right while the
/// editor is open: writes what the Inspector sets, as steps to undo, and follows their folders in the FileSystem dock. A
/// folder's name is the id of what is in it, so a renamed one takes its placements and the rules that name it along, and what
/// still stands for a deleted one is asked about.
/// </summary>
[Tool]
internal partial class OwnActorFiles : Node, ISerializationListener
{
    const string Group = "ocarina_own_actors";

    /// <summary>What stands in a map as a scene of its own folder.</summary>
    static readonly OwnFolders[] Kinds = [OwnActors.Files, OwnProps.Files, OwnItems.Files];

    readonly ConfirmationDialog _ask = new() { Name = "OwnActorAsk", DialogAutowrap = true };
    readonly Godot.Button _out = new() { Name = "TakeOut", Text = "Take them out" };
    /// <summary>Those there are, with what an actor is made from, which is still asked for once its folder is gone. A prop is made from nothing.</summary>
    readonly Dictionary<(OwnFolders Kind, string Id), string> _from = [];
    readonly List<(OwnFolders Kind, string Id)> _gone = [];
    /// <summary>The folders the FileSystem dock gave these places, which are looked at next.</summary>
    readonly HashSet<string> _moved = new(StringComparer.Ordinal);
    /// <summary>The questions still to ask, each a deleted actor or prop (its id) or a folder whose name is no id (and the id for it).</summary>
    readonly Queue<(OwnFolders Kind, string Name, string? Id)> _questions = new();
    /// <summary>The folders the author keeps under a name that is no id, which are not asked about again.</summary>
    readonly HashSet<(OwnFolders Kind, string Name)> _kept = [];
    bool _waiting, _asking;

    static string Project => ProjectSettings.GlobalizePath("res://");

    /// <summary>The one of the editor, found by its group, since what is static does not live through a rebuild of the scripts.</summary>
    public static OwnActorFiles? Current => EditorInterface.Singleton.GetBaseControl().GetTree()?.GetFirstNodeInGroup(Group) as OwnActorFiles;

    public override void _EnterTree()
    {
        AddToGroup(Group);
        Connect();
    }

    void Connect()
    {
        if (_ask.GetParent() is null)
        {
            AddChild(_ask);
            _out.Pressed += TakeOutAsked;
            _ask.GetOkButton().GetParent().AddChild(_out);
        }
        var dock = EditorInterface.Singleton.GetFileSystemDock();
        dock.FolderRemoved += Removed;
        dock.FileRemoved += RemovedFile;
        dock.FolderMoved += MovedFolder;
        EditorInterface.Singleton.GetResourceFilesystem().FilesystemChanged += Later;
        _ask.Confirmed += Answered;
        _ask.VisibilityChanged += Closed;
        Remember();
    }

    void Disconnect()
    {
        if (EditorInterface.Singleton.GetFileSystemDock() is { } dock && IsInstanceValid(dock))
        {
            dock.FolderRemoved -= Removed;
            dock.FileRemoved -= RemovedFile;
            dock.FolderMoved -= MovedFolder;
        }
        EditorInterface.Singleton.GetResourceFilesystem().FilesystemChanged -= Later;
        _ask.Confirmed -= Answered;
        _ask.VisibilityChanged -= Closed;
    }

    public override void _ExitTree() => Disconnect();

    // (this node stays through a build, for the steps to undo that are its, and makes its question anew)
    public void OnBeforeSerialize()
    {
        if (!IsInsideTree()) return;
        Disconnect();
        RemoveChild(_ask);
        _ask.Free();
    }

    public void OnAfterDeserialize() => Callable.From(() => { if (IsInsideTree()) Connect(); }).CallDeferred();

    // ---- What the Inspector sets

    /// <summary>Writes one value of an actor's file: a step to do or to undo.</summary>
    /// <param name="json">The value, or nothing for the game's.</param>
    public void Put(string id, string key, string json)
    {
        try
        {
            OwnActors.Set(Project, id, key, json.Length == 0 ? null : JsonNode.Parse(json));
            // (what is placed of it shows some of this too, as a shopkeeper its goods)
            foreach (var rows in ModFileWatch.Users(this).OfType<FieldsPanel>()) rows.Later();
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            Toast(ex.Message, EditorToaster.Severity.Error);
        }
    }

    // ---- What happens to their folders

    void Remember()
    {
        foreach (var own in OwnActors.All(Project)) _from[(OwnActors.Files, own.Id)] = own.From;
        foreach (string id in OwnProps.Ids(Project)) _from[(OwnProps.Files, id)] = "";
        foreach (string id in OwnItems.Ids(Project)) _from[(OwnItems.Files, id)] = "";
    }

    static string Word(OwnFolders kind) => kind == OwnProps.Files ? "prop" : kind == OwnItems.Files ? "item" : "actor";

    void Removed(string folder)
    {
        folder = folder.TrimEnd('/') + "/";
        _gone.AddRange(_from.Keys.Where(own => $"res://{own.Kind.Folder}/{own.Id}/".StartsWith(folder, StringComparison.Ordinal) && !_gone.Contains(own)));
        Later();
    }

    void RemovedFile(string file)
    {
        _gone.AddRange(_from.Keys.Where(own => file == $"res://{own.Kind.Shown(own.Id)}" && !_gone.Contains(own)));
        Later();
    }

    void MovedFolder(string from, string to)
    {
        _moved.Add(to.TrimEnd('/'));
        Later();
    }

    /// <summary>Once for all that is changed in one go, after the dock has done it.</summary>
    void Later()
    {
        if (_waiting) return;
        _waiting = true;
        CallDeferred(MethodName.Settle);
    }

    void Settle()
    {
        _waiting = false;
        if (!IsInsideTree()) return;
        try
        {
            foreach (var kind in Kinds)
            {
                foreach (string id in kind.Ids(Project)) Adopt(kind, id);
                // (what a new name of an item means beside its scene is told with the mod's other files: ModFileMoves)
                if (kind == OwnItems.Files) continue;
                foreach (var (folder, id) in OwnActorPlaces.Misnamed(Project, kind))
                    if (!_kept.Contains((kind, folder)) && !_questions.Any(asked => asked.Kind == kind && asked.Name == folder)) _questions.Enqueue((kind, folder, id));
            }
            foreach (var (kind, id) in _gone.ToList())
                if (!File.Exists(kind.Disk(Project, id, kind.File))) _questions.Enqueue((kind, id, null));
            _gone.Clear();
            _moved.Clear();
            Remember();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Toast(ex.Message, EditorToaster.Severity.Error); }
        Next();
    }

    /// <summary>Gives a scene the name of its folder, once that is renamed or a copy of another, and says what goes along.</summary>
    void Adopt(OwnFolders kind, string id)
    {
        if (OwnActorPlaces.FormerScene(Project, kind, id) is not { } former) return;
        string folder = $"res://{kind.Folder}/{id}/", was = folder + former, scene = kind.Scene(id), old = former.GetBaseName();
        var open = OpenScenes();
        int placed = OwnActorPlaces.RenameScene(Project, kind, id, former, open);
        TakeOver(was, scene);
        // (what open maps show of a prop, which a new picture changes)
        if (kind.Beside.Length > 0) TakeOver(folder + old + kind.Beside, folder + id + kind.Beside);
        // (Godot saves a placement only of a scene that is there, so these come after it)
        placed += InBinary(was, scene, open);
        placed += InOpen(was, scene);
        // Renamed outside the editor, where nobody changed what names the folder's files. (Nor does the dock in a binary scene.)
        if (!Directory.Exists(Path.Combine(Project, kind.Folder, old)) && kind.Scene(old) is var first)
            placed += (_moved.Contains(folder.TrimEnd('/')) ? ReadAgain(first, scene) : 0)
                + OwnActorPlaces.Repoint(Project, first, scene, same: true, open) + InBinary(first, scene, open) + InOpen(first, scene);
        if (kind == OwnItems.Files)
        {
            if (placed > 0) Toast($"{Placements(placed)} of your item {id} went with its new name.", EditorToaster.Severity.Info);
            Scan();
            return;
        }
        // (the names of another one that is still there are its own)
        bool gone = !kind.Ids(Project).Contains(old), wrong = false;
        string rules = gone ? OwnActorPlaces.Follow(Project, old, id, out wrong) : "";
        var labels = gone ? OwnScreens.FollowActor(Project, old, id, open).Concat(LabelsInOpen(old, id)).ToList() : [];
        var named = gone ? OwnActorPlaces.Names(Project, old) : [];
        var taken = gone && kind == OwnActors.Files ? OwnItemUse.Follow(Project, old, id) : [];
        Toast((gone ? $"Your {Word(kind)} {old} is now {id}." : $"Your {Word(kind)} {id} is a copy of {old}.") + (placed > 0 ? $" {Placements(placed)} went with it." : "")
            + (rules.Length > 0 ? " " + rules : "") + (labels.Count > 0 ? $" {string.Join(", ", labels)} stay{(labels.Count == 1 ? "s" : "")} over it." : "")
            + (taken.Count > 0 ? $" Your item{(taken.Count == 1 ? "" : "s")} {string.Join(", ", taken)} still take{(taken.Count == 1 ? "s" : "")} it out." : "")
            + (named.Count > 0 ? $" {string.Join(", ", named)} still say{(named.Count == 1 ? "s" : "")} {old}: choose {id} there." : ""),
            wrong || named.Count > 0 ? EditorToaster.Severity.Warning : EditorToaster.Severity.Info);
        Scan();
    }

    /// <summary>What Godot has open of a file goes along with its new name.</summary>
    static void TakeOver(string was, string now)
    {
        if (ResourceLoader.HasCached(was)) ResourceLoader.Load(was).TakeOverPath(now);
        Moved(was, now);
    }

    /// <summary>The labels over an actor, in the scenes the editor has open (<see cref="OwnScreens.FollowActor"/> does the others).</summary>
    static List<string> LabelsInOpen(string from, string to) => OwnItemFiles.InOpen("Follow your actor's name", root =>
    {
        if (ScreenMeta.Text(root, OwnScreens.OverMeta) != ":" + from) return false;
        root.SetMeta(OwnScreens.OverMeta, ":" + to);
        return true;
    });

    /// <summary>
    /// Tells Godot where a file is now, which it otherwise learns at its next scan: it looks up what a map needs by its UID
    /// first, and a map read meanwhile would be without it.
    /// </summary>
    static void Moved(string was, string scene)
    {
        long uid = ResourceLoader.GetResourceUid(scene);
        // (a copy made outside the editor has the UID of the one it is of, which keeps it)
        if (uid != ResourceUid.InvalidId && ResourceUid.HasId(uid) && ResourceUid.GetIdPath(uid) is var known
            && (known == was || !Godot.FileAccess.FileExists(known))) ResourceUid.SetId(uid, scene);
    }

    /// <summary>What a scene needs and Godot would not find, or null.</summary>
    static string? Missing(string file) => ResourceLoader.GetDependencies(file).Select(needed =>
        {
            // The UID comes first where Godot wrote one, and the path last.
            string[] parts = needed.Split("::");
            long uid = parts[0].StartsWith("uid://", StringComparison.Ordinal) ? ResourceUid.TextToId(parts[0]) : ResourceUid.InvalidId;
            return uid != ResourceUid.InvalidId && ResourceUid.HasId(uid) ? ResourceUid.GetIdPath(uid) : parts[^1];
        }).FirstOrDefault(path => !ResourceLoader.HasCached(path) && !ResourceLoader.Exists(path));

    /// <summary>The closed scenes in Godot's binary form that place a scene, which need not be there any more.</summary>
    static List<string> Binary(string scene, IReadOnlySet<string> open) => [.. OwnActorPlaces.Binary(Project).Select(file => "res://" + file)
        .Where(file => !open.Contains(file) && ResourceLoader.GetDependencies(file).Any(needed => needed.EndsWith(scene, StringComparison.Ordinal)))];

    /// <summary>Reads such scenes one by one. What is gone cannot be loaded, nor a scene that needs it, so an empty scene stands for it meanwhile.</summary>
    static void EachBinary(string scene, IReadOnlySet<string> open, Action<string, Node> look)
    {
        var files = Binary(scene, open);
        if (files.Count == 0) return;
        PackedScene? stand = null;
        if (!ResourceLoader.HasCached(scene) && !Godot.FileAccess.FileExists(scene))
        {
            var empty = new Node3D { Name = "Gone" };
            stand = new PackedScene();
            stand.Pack(empty);
            empty.Free();
            stand.TakeOverPath(scene);
        }
        try
        {
            foreach (string file in files)
            {
                // Saved again, it would have lost what stands for the missing one.
                if (Missing(file) is { } missing)
                {
                    Toast($"{file} needs {missing}, which is not there, so Forge left it as it is.", EditorToaster.Severity.Warning);
                    continue;
                }
                using var packed = ResourceLoader.Load<PackedScene>(file, cacheMode: ResourceLoader.CacheMode.Ignore)
                    ?? throw new IOException($"{file} could not be read.");
                var root = packed.Instantiate(PackedScene.GenEditState.Main);
                try { look(file, root); }
                finally { root.Free(); }
            }
        }
        finally { stand?.Dispose(); }
    }

    /// <summary>Changes the placements in those scenes as <see cref="InOpen"/> does.</summary>
    /// <param name="only">Changes none but these.</param>
    static int InBinary(string scene, string? to, IReadOnlySet<string> open, List<string>? only = null)
    {
        int changed = 0;
        EachBinary(scene, open, (file, root) =>
        {
            if (only?.Contains(file) == false) return;
            // (those Godot found by the scene's UID say its new place already)
            changed += (to is null ? 0 : Under(root).Count(node => node.SceneFilePath == to)) + Change(root, scene, to);
            using var packed = new PackedScene();
            RunJournal.Writing(ProjectSettings.GlobalizePath(file));
            if (packed.Pack(root) is not Error.Ok and var why || (why = ResourceSaver.Save(packed, file, ResourceSaver.SaverFlags.Compress)) != Error.Ok)
                throw new IOException($"{file} could not be written ({why}).");
        });
        return changed;
    }

    /// <summary>
    /// Has open maps back what they lost to a rename in the FileSystem dock. Godot saves them before it, and reads those that
    /// place something of the folder again in the middle of it, when it finds that neither by its UID nor by its path.
    /// </summary>
    static int ReadAgain(string scene, string to)
    {
        var without = EditorInterface.Singleton.GetOpenSceneRoots().Where(root => !Under(root).Any(node => node.SceneFilePath == scene || node.SceneFilePath == to))
            .Select(root => root.SceneFilePath).ToHashSet(StringComparer.Ordinal);
        var lost = Binary(scene, new HashSet<string>()).Where(without.Contains).ToList();
        if (lost.Count == 0) return 0;
        int changed = InBinary(scene, to, OpenScenes().Except(lost).ToHashSet(StringComparer.Ordinal), only: lost);
        foreach (string file in lost) EditorInterface.Singleton.ReloadSceneFromPath(file);
        return changed;
    }

    static HashSet<string> OpenScenes() => [.. EditorInterface.Singleton.GetOpenScenes()];

    /// <summary>
    /// Changes the placements of a scene in the scenes the editor has open, and saves them, as Godot does after a rename:
    /// what is on disk would name a file that is gone. Read again, they show what is there now, with no step to undo that
    /// would bring back what is not.
    /// </summary>
    /// <param name="to">The scene they are of from now on, or null to take them out.</param>
    static int InOpen(string scene, string? to)
    {
        int changed = 0;
        var maps = new List<string>();
        var undo = EditorInterface.Singleton.GetEditorUndoRedo();
        foreach (var root in EditorInterface.Singleton.GetOpenSceneRoots())
        {
            // (the scene itself, when it is open)
            if (root.SceneFilePath == scene && to is not null) root.SceneFilePath = to;
            if (Change(root, scene, to) is var count and > 0)
            {
                changed += count;
                maps.Add(root.SceneFilePath);
                // Godot saves only the scenes that have a step it does not know to be saved.
                undo.CreateAction("Follow your actor's files", Godot.UndoRedo.MergeMode.Disable, root);
                undo.AddDoMethod(root, Node.MethodName.UpdateConfigurationWarnings);
                undo.CommitAction();
            }
        }
        if (maps.Count == 0) return 0;
        EditorInterface.Singleton.SaveAllScenes();
        foreach (string map in maps) EditorInterface.Singleton.ReloadSceneFromPath(map);
        return changed;
    }

    static int Change(Node root, string scene, string? to)
    {
        var placed = Under(root).Where(node => node.SceneFilePath == scene).ToList();
        foreach (var node in placed)
        {
            if (to is not null) node.SceneFilePath = to;
            else
            {
                node.GetParent().RemoveChild(node);
                node.QueueFree();
            }
        }
        return placed.Count;
    }

    static IEnumerable<Node> Under(Node node)
    {
        foreach (var child in node.GetChildren())
        {
            yield return child;
            foreach (var inner in Under(child)) yield return inner;
        }
    }

    static string Placements(int count) => count == 1 ? "1 placement" : $"{count} placements";

    void Next()
    {
        if (_asking) return;
        while (_questions.TryPeek(out var next))
        {
            if (next.Id is null ? AskGone(next.Kind, next.Name) : AskName(next.Kind, next.Name, next.Id)) return;
            _questions.Dequeue();
        }
    }

    // (a dialog hides itself before it says how it was answered)
    void Closed()
    {
        if (!_ask.Visible) CallDeferred(MethodName.Finish);
    }

    void Finish()
    {
        if (!_asking) return;
        _asking = false;
        if (_questions.TryDequeue(out var asked) && asked.Id is not null) _kept.Add((asked.Kind, asked.Name));
        Next();
    }

    bool AskName(OwnFolders kind, string folder, string id)
    {
        if (!File.Exists(kind.Disk(Project, folder, kind.File))) return false;
        Ask($"A folder of your own {Word(kind)}s", $"{kind.Folder}/{folder} is not in your mod under this name. The folder's name is the {Word(kind)}'s id: letters "
            + $"and digits, a letter first, {OwnIds.Longest} at most.", $"Rename it to {id}", "Keep", takeOut: false);
        return true;
    }

    /// <summary>Says what still uses a deleted actor or prop. A map with a placement whose scene is gone does not open, so those need an answer.</summary>
    bool AskGone(OwnFolders kind, string id)
    {
        string scene = kind.Scene(id);
        var places = OwnActorPlaces.Scenes(Project, scene);
        EachBinary(scene, OpenScenes(), (file, root) => places[file["res://".Length..]] = Under(root).Count(node => node.SceneFilePath == scene));
        foreach (var root in EditorInterface.Singleton.GetOpenSceneRoots())
            if (Under(root).Count(node => node.SceneFilePath == scene) is var count and > 0) places[root.SceneFilePath["res://".Length..]] = count;
        var named = kind == OwnItems.Files ? [] : OwnActorPlaces.Names(Project, id);
        string names = named.Count == 0 ? "" : $"{string.Join(", ", named)} still name{(named.Count == 1 ? "s" : "")} it.";
        if (places.Count == 0)
        {
            if (names.Length > 0) Toast($"Your {Word(kind)} {id} is gone. {names}", EditorToaster.Severity.Warning);
            return false;
        }
        string from = _from.GetValueOrDefault((kind, id), "");
        bool back = from.Length > 0 && ResourceLoader.Exists(ProjectPaths.ModelScene(from));
        Ask($"{id} is deleted", $"{string.Join(", ", places.Select(place => $"{place.Key} ({Placements(place.Value)})"))} still place{(places.Count == 1 ? "s" : "")} {id}, "
            + $"and a map does not open with a placement of what is gone. {names}\n\n"
            + (back ? $"They can be {from} again, which {id} was made from, or be taken out." : "Take them out of the maps?")
            + " Forge changes the maps' files, and saves the scenes you have open where they place it.",
            back ? $"Make them {from}" : "Take them out", "Leave them", takeOut: back);
        return true;
    }

    void Ask(string title, string text, string ok, string cancel, bool takeOut)
    {
        (_ask.Title, _ask.DialogText, _ask.OkButtonText, _ask.CancelButtonText, _out.Visible) = (title, text, ok, cancel, takeOut);
        _asking = true;
        _ask.PopupCentered(new Vector2I(ForgeUi.Px(520), 0));
    }

    void Answered()
    {
        if (!_questions.TryPeek(out var asked)) return;
        if (asked.Id is { } id) Rename(asked.Kind, asked.Name, id);
        else Give(asked.Kind, asked.Name, _out.Visible);
    }

    void TakeOutAsked()
    {
        if (_questions.TryPeek(out var asked) && asked.Id is null) Give(asked.Kind, asked.Name, back: false);
        _ask.Hide();
    }

    /// <summary>Has the placements of a deleted actor stand for what it was made from, or takes them out.</summary>
    void Give(OwnFolders kind, string id, bool back)
    {
        string scene = kind.Scene(id), from = _from.GetValueOrDefault((kind, id), "");
        string? to = back ? ProjectPaths.ModelScene(from) : null;
        try
        {
            var open = OpenScenes();
            int changed = to is null ? OwnActorPlaces.TakeOut(Project, scene, open) : OwnActorPlaces.Repoint(Project, scene, to, same: false, open);
            changed += InBinary(scene, to, open) + InOpen(scene, to);
            Toast(to is null ? $"Took out {Placements(changed)} of {id}." : $"{Placements(changed)} of {id} {(changed == 1 ? "is" : "are")} {from} again.", EditorToaster.Severity.Info);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Toast(ex.Message, EditorToaster.Severity.Error); }
        Scan();
    }

    static void Rename(OwnFolders kind, string folder, string id)
    {
        string from = Path.Combine(Project, kind.Folder, folder), to = Path.Combine(Project, kind.Folder, id);
        var open = OpenScenes();
        try
        {
            Directory.Move(from, to);
            // Its placements name the folder as it was: they come along with the scene's new name (Adopt), from the scene's old place.
            if (OwnActorPlaces.FormerScene(Project, kind, id) is { } former)
            {
                string was = $"res://{kind.Folder}/{folder}/{former}", now = $"res://{kind.Folder}/{id}/{former}";
                OwnActorPlaces.Repoint(Project, was, now, same: true, open);
                Moved(was, now);
                InBinary(was, now, open);
                InOpen(was, now);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Toast(ex.Message, EditorToaster.Severity.Error); return; }
        Scan();
    }

    static void Scan() => EditorInterface.Singleton.GetResourceFilesystem().Scan();

    static void Toast(string text, EditorToaster.Severity severity) => EditorInterface.Singleton.GetEditorToaster().PushToast(text, severity);
}
