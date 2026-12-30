using Godot;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// Follows what the author renames, moves and deletes in Godot's FileSystem dock (<see cref="ModFileChanges"/>). What no
/// longer works under its new name is said in one question, whose answer can be to put it back.
/// </summary>
[Tool]
internal partial class ModFileMoves : Node
{
    /// <summary>Where files whose name no longer works were, by where they are now (<c>res://</c>): the Inspector offers to put one back too.</summary>
    static readonly Dictionary<string, string> s_former = new(StringComparer.Ordinal);

    readonly List<(string From, string To)> _moved = [];
    readonly List<string> _gone = [];

    /// <summary>The scenes of the mod's own screens, whose names are their files' (<c>res://</c>).</summary>
    readonly List<(string From, string To)> _screens = [];
    readonly List<string> _screensGone = [];
    readonly ConfirmationDialog _ask = new() { Name = "ModFilesMoved", DialogAutowrap = true };
    Dictionary<string, string> _back = [];
    bool _waiting;

    public override void _EnterTree()
    {
        var dock = EditorInterface.Singleton.GetFileSystemDock();
        dock.FilesMoved += Moved;
        dock.FileRemoved += Removed;
        dock.FolderRemoved += RemovedFolder;
        if (_ask.GetParent() is not null) return;
        AddChild(_ask);
        _ask.Confirmed += PutAllBack;
    }

    public override void _ExitTree()
    {
        var dock = EditorInterface.Singleton.GetFileSystemDock();
        if (!IsInstanceValid(dock)) return;
        dock.FilesMoved -= Moved;
        dock.FileRemoved -= Removed;
        dock.FolderRemoved -= RemovedFolder;
    }

    /// <summary>A file was renamed or moved. Those of a folder come one by one.</summary>
    void Moved(string from, string to)
    {
        if (IsScreen(from) || IsScreen(to))
        {
            _screens.Add((from, to));
            Later();
        }
        // (the scene of a cutscene, which its list names)
        if (from.StartsWith($"res://{Cutscenes.SceneFolder}/", StringComparison.Ordinal))
            foreach (var user in ModFileWatch.Users(this)) user.ModFileMoved(from, to);
        if (ModFiles.Of(from) is null && ModFiles.Of(to) is null && !InMod(from) && !OwnMusic.IsSound(from) && !IsMarker(from)) return;
        foreach (var user in ModFileWatch.Users(this)) user.ModFileMoved(from, to);
        if (s_former.Remove(from, out var was) && was != to) s_former[to] = was;
        _moved.Add((Below(from), Below(to)));
        Later();
    }

    void Removed(string file)
    {
        if (IsScreen(file))
        {
            _screensGone.Add(file);
            Later();
        }
        if (ModFiles.Of(file) is null && !InMod(file) && !OwnMusic.IsSound(file)) return;
        foreach (var user in ModFileWatch.Users(this)) user.ModFileRemoved(file);
        _gone.Add(Below(file));
        Later();
    }

    void RemovedFolder(string folder)
    {
        folder = folder.TrimEnd('/') + "/";
        if (folder == $"res://{OwnScreens.Folder}/")
        {
            _screensGone.Add(folder);
            Later();
        }
        if (!InMod(folder) && !folder.StartsWith($"res://{OwnItems.Folder}/", StringComparison.Ordinal)
            && folder != $"res://{OwnLights.Folder}/" && !OwnMusic.Uses(ProjectSettings.GlobalizePath("res://"), folder)) return;
        foreach (var user in ModFileWatch.Users(this)) user.ModFileRemoved(folder);
        _gone.Add(Below(folder));
        Later();
    }

    static bool InMod(string path) => path.StartsWith($"res://{ModOverlay.Folder}/", StringComparison.Ordinal);
    static bool IsScreen(string path) => path.StartsWith($"res://{OwnScreens.Folder}/", StringComparison.Ordinal) && path.EndsWith(".tscn", StringComparison.Ordinal);
    /// <summary>A picture that a rule puts on the map.</summary>
    static bool IsMarker(string path) => path.EndsWith(".png", StringComparison.OrdinalIgnoreCase) && Blocks.MarkerPictures(ProjectSettings.GlobalizePath("res://")).Contains(path);
    static string Below(string path) => path["res://".Length..];

    /// <summary>Once for all that is moved in one go, after the dock has done it.</summary>
    void Later()
    {
        if (_waiting) return;
        _waiting = true;
        CallDeferred(MethodName.Settle);
    }

    void Settle()
    {
        _waiting = false;
        string project = ProjectSettings.GlobalizePath("res://");
        var (moved, gone) = (_moved.ToList(), _gone.ToList());
        var (screens, screensGone) = (_screens.ToList(), _screensGone.ToList());
        _moved.Clear();
        _gone.Clear();
        _screens.Clear();
        _screensGone.Clear();
        try
        {
            if (screens.Count > 0)
            {
                foreach (string said in OwnScreens.Moved(project, screens, out bool wrong)) Toast(said, wrong ? EditorToaster.Severity.Warning : EditorToaster.Severity.Info);
                // (one that comes from elsewhere, or whose name could be no screen's)
                var kept = OwnScreens.Read(project).Select(screen => screen.Scene).ToHashSet(StringComparer.Ordinal);
                foreach (var (_, to) in screens.Where(item => OwnScreens.NameOf(item.To) is not null && !kept.Contains(item.To))) ScreenReader.Saved(to);
            }
            if (screensGone.Count > 0)
                foreach (string said in OwnScreens.Deleted(project, screensGone)) Toast(said, EditorToaster.Severity.Warning);
            if (moved.Count > 0)
            {
                var open = OwnItemFiles.OpenScenes();
                var outcome = ModFileChanges.Moved(project, moved, ModFilePanel.Dump(project), open);
                FollowItems(moved, open);
                MapLightView.FollowRenamed(moved);
                OwnItemEvents.Refresh(project);
                foreach (var (_, to) in moved)
                    if (!outcome.Back.ContainsKey(to)) s_former.Remove("res://" + to);
                Say(outcome, "Renamed files of your mod");
            }
            if (gone.Count > 0) Say(ModFileChanges.Deleted(project, gone), "Deleted files of your mod");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            Toast(ex.Message, EditorToaster.Severity.Error);
        }
    }

    /// <summary>The scenes Forge cannot change on the disk follow items that were renamed.</summary>
    static void FollowItems(IEnumerable<(string From, string To)> files, IReadOnlySet<string> open)
    {
        foreach (var (from, to) in OwnItemUsers.Renamed(files))
            if (!OwnItems.Ids(ProjectSettings.GlobalizePath("res://")).Contains(from) && OwnItemFiles.Follow(from, to, open) is { Count: > 0 } scenes)
                Toast($"{string.Join(", ", scenes)} {(scenes.Count == 1 ? "follows" : "follow")} your item's new name.", EditorToaster.Severity.Info);
    }

    void Say(ModFileOutcome outcome, string title)
    {
        foreach (string done in outcome.Done) Toast(done, EditorToaster.Severity.Info);
        foreach (var (now, was) in outcome.Back) s_former.TryAdd("res://" + now, "res://" + was);
        if (outcome.Problems.Count == 0) return;
        _back = outcome.Back;
        _ask.Title = title;
        _ask.DialogText = outcome.Said;
        _ask.OkButtonText = _back.Count > 0 ? "Put back" : "OK";
        _ask.CancelButtonText = "Keep";
        _ask.GetCancelButton().Visible = _back.Count > 0;
        _ask.PopupCentered(new Vector2I(ForgeUi.Px(520), 0));
    }

    static void Toast(string text, EditorToaster.Severity severity) => EditorInterface.Singleton.GetEditorToaster().PushToast(text, severity);

    void PutAllBack()
    {
        PutBack(_back);
        _back = [];
    }

    /// <summary>Where a file was before it got a name that does not work, or null.</summary>
    public static string? Former(string path) => s_former.GetValueOrDefault(path);

    /// <summary>Puts one file back, for the Inspector.</summary>
    public static void PutBack(string path)
    {
        if (Former(path) is { } was) PutBack(new Dictionary<string, string> { [Below(path)] = Below(was) });
    }

    static void PutBack(IReadOnlyDictionary<string, string> back)
    {
        if (back.Count == 0) return;
        var open = OwnItemFiles.OpenScenes();
        var (done, problems) = ModFileChanges.PutBack(ProjectSettings.GlobalizePath("res://"), back, open);
        FollowItems(done.Select(now => (now, back[now])), open);
        MapLightView.FollowRenamed(done.Select(now => (now, back[now])));
        var files = EditorInterface.Singleton.GetResourceFilesystem();
        foreach (string now in done)
        {
            string path = "res://" + now, was = "res://" + back[now];
            s_former.Remove(path);
            // What Godot has open of it goes along, as at a rename in the dock.
            if (ResourceLoader.HasCached(path)) ResourceLoader.Load(path).TakeOverPath(was);
            foreach (var user in ModFileWatch.Users(EditorInterface.Singleton.GetBaseControl())) user.ModFileMoved(path, was);
            files.UpdateFile(path);
            files.UpdateFile(was);
        }
        foreach (string problem in problems) Toast(problem, EditorToaster.Severity.Warning);
        if (EditorInterface.Singleton.GetInspector().GetEditedObject() is Resource shown) shown.NotifyPropertyListChanged();
    }
}
