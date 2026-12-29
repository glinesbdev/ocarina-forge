using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// The mod's own screens: scenes of Control nodes in <c>ui/</c>, whose nodes have a section in the Inspector and which are kept as they
/// are saved. And the game's icons and letters to put in them, which a project that an older Forge made gets here.
/// </summary>
public partial class OcarinaPlugin
{
    ScreenInspector? _screens;
    CancellationTokenSource? _readingIcons;

    void StartScreens()
    {
        AddInspectorPlugin(_screens = new ScreenInspector { UndoRedo = GetUndoRedo() });
        SceneSaved += ScreenSaved;
        ReadIcons();
    }

    void StopScreens()
    {
        _readingIcons?.Cancel();
        _readingIcons = null;
        if (_screens is null) return;
        SceneSaved -= ScreenSaved;
        RemoveInspectorPlugin(_screens);
        _screens = null;
    }

    void ScreenSaved(string path) => ScreenReader.Saved(path);

    /// <summary>Writes the game's icons and fonts that the project has not got, with the editor going on meanwhile, and has Godot import them.</summary>
    void ReadIcons()
    {
        string project = ProjectSettings.GlobalizePath("res://");
        var stop = (_readingIcons = new CancellationTokenSource()).Token;
        Task.Run(() =>
        {
            int icons = 0, fonts = 0;
            try
            {
                var dump = NewMaps.Open(ManifestStore.LoadRequest(project));
                fonts = GameFonts.Write(project, dump);
                icons = GameIcons.Write(project, dump, stop);
            }
            // (a dump that is gone or cannot be read is said where it is chosen)
            catch (Exception ex) when (ex is InvalidOperationException or ImportException or IOException or UnauthorizedAccessException or OperationCanceledException) { }
            return (Icons: icons, Fonts: fonts);
        }).ContinueWith(done => Callable.From(() => { if (!stop.IsCancellationRequested) Look(done.IsFaulted ? 0 : done.Result.Icons, done.IsFaulted ? 0 : done.Result.Fonts); }).CallDeferred());
    }

    /// <summary>Waits until Godot has read and imported what it is at. False when the add-on goes meanwhile.</summary>
    async Task<bool> Settled()
    {
        var stop = _readingIcons;
        var files = EditorInterface.Singleton.GetResourceFilesystem();
        while (files.IsScanning() || files.IsImporting())
        {
            await ToSignal(GetTree().CreateTimer(0.5), SceneTreeTimer.SignalName.Timeout);
            if (stop is null || stop.IsCancellationRequested || !IsInsideTree()) return false;
        }
        return true;
    }

    /// <summary>
    /// Has Godot import what was written, and then puts right what an earlier Forge had wrong in the theme with the game's look, so
    /// that it is seen in Godot before the next export does it.
    /// </summary>
    async void Look(int icons, int fonts)
    {
        if (icons + fonts > 0) await ShowIcons(icons, fonts);
        if (!IsInsideTree() || !Godot.FileAccess.FileExists(GameLook.File)) return;
        // (a frame, in which Godot begins to read the project)
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (!IsInsideTree() || !await Settled()) return;
        try
        {
            if (GameLook.Renew() is not { } said) return;
            GD.Print(said);
            EditorInterface.Singleton.GetEditorToaster().PushToast(said);
        }
        catch (InvalidOperationException ex) { GD.PushWarning(ex.Message); }
    }

    /// <summary>Has Godot look for them once it is done with what it does: it takes no notice while it scans.</summary>
    async Task ShowIcons(int icons, int fonts)
    {
        if (!await Settled()) return;
        EditorInterface.Singleton.GetResourceFilesystem().Scan();
        var said = new List<string>();
        if (icons > 0) said.Add($"{icons} of the game's icons are in res://{GameIcons.Folder}");
        if (fonts > 0) said.Add($"its letters are in res://{GameFonts.Folder}");
        EditorInterface.Singleton.GetEditorToaster().PushToast($"{string.Join(" and ", said)}, for your screens.");
    }
}
