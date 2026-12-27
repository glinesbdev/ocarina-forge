using Godot;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>The export of the mod: Project > Export, the button beside Godot's play buttons, and the way there from the dock.</summary>
public partial class OcarinaPlugin
{
    const string ExportGroup = "ocarina_forge_export";

    LongshotPlatform? _platform;
    LongshotExportWindow? _exportWindow;
    Button? _again, _open;

    /// <summary>The one of the editor, found by its group, since what is static does not live through a rebuild of the scripts.</summary>
    internal static OcarinaPlugin? Current => EditorInterface.Singleton.GetBaseControl().GetTree()?.GetFirstNodeInGroup(ExportGroup) as OcarinaPlugin;

    internal static void AboutToExport() => Exporting?.Invoke();

    /// <summary>Why nothing can be exported at the moment, or null.</summary>
    internal string? WhyNoExport() => _maps?.Busy == true ? MapOpenDock.Wait : Importing() ? MapAddDock.Wait : null;

    void StartExport(string projectDir)
    {
        AddToGroup(ExportGroup);
        try { ExportPreset.MakeOnce(projectDir); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            GD.PushWarning($"The project's export preset could not be written: {ex.Message}");
        }
        // Godot reads the presets once it has the platform.
        AddExportPlatform(_platform = new LongshotPlatform());
        AddChild(_exportWindow = new LongshotExportWindow { Name = "LongshotExportWindow" });
        _again = new Button
        {
            Name = "ExportAgain", Icon = ForgeUi.Icon("ExternalLink"), ThemeTypeVariation = "FlatButton", FocusMode = Control.FocusModeEnum.None,
            TooltipText = "Export the mod again, with the Longshot Mod preset and folder of the last time.\nThe settings are in Project > Export.",
        };
        _again.Pressed += ExportAgain;
        AddControlToContainer(CustomControlContainer.Toolbar, _again);
        if (_again.GetParent() is { } bar && bar.GetChildren().FirstOrDefault(child => child.GetClass() == "EditorRunBar") is { } play)
            bar.MoveChild(_again, play.GetIndex() + 1);
        if (IsInstanceValid(_open)) _open!.Pressed += OpenExport;
    }

    void StopExport(bool rebuild)
    {
        if (_platform is null) return;
        RemoveFromGroup(ExportGroup);
        if (IsInstanceValid(_open)) _open!.Pressed -= OpenExport;
        if (_again is not null)
        {
            _again.Pressed -= ExportAgain;
            RemoveControlFromContainer(CustomControlContainer.Toolbar, _again);
            PluginParts.Drop(_again, rebuild);
        }
        PluginParts.Drop(_exportWindow, rebuild);
        RemoveExportPlatform(_platform);
        (_platform, _exportWindow, _again, _open) = (null, null, null, null);
    }

    /// <summary>The dock's line about the export.</summary>
    void AddExport(VBoxContainer root, bool modelsOnly)
    {
        var row = new HBoxContainer();
        row.AddChild(new Label { Text = "The mod for Longshot", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill });
        _open = new Button
        {
            Name = "OpenExport", Text = "Export...", Disabled = modelsOnly,
            TooltipText = "Opens Project > Export, where the Longshot Mod preset has the mod's ID and the other options.",
        };
        row.AddChild(_open);
        root.AddChild(row);
    }

    void OpenExport()
    {
        if (_platform is null) return;
        if (!LongshotExportWindow.Open(_platform)) ExportToast("Open Project > Export.", EditorToaster.Severity.Warning);
        else if (LongshotExportWindow.Last(_platform) is null)
            ExportToast("This project has no Longshot Mod preset. Add one here: Add... > Longshot Mod.", EditorToaster.Severity.Warning);
    }

    /// <summary>Exports as the last time, without a window. It opens when something has to be set first.</summary>
    void ExportAgain()
    {
        if (_platform is not { } platform) return;
        if (WhyNoExport() is { } wait) { ExportToast(wait, EditorToaster.Severity.Warning); return; }
        if (LongshotExportWindow.Last(platform) is not var (preset, path)) { OpenExport(); return; }
        if (LongshotPlatform.Problem(preset, path) is { } problem)
        {
            OpenExport();
            ExportToast(problem, EditorToaster.Severity.Error);
            return;
        }
        platform.ClearMessages();
        if (platform.ExportProject(preset, false, path) != Error.Ok)
            ExportToast($"The export failed. {platform.Summary}", EditorToaster.Severity.Error);
        else if (platform.Missing > 0)
            ExportToast($"Exported to {platform.Output}, without all of it: see the Output panel.{Files(platform)}", EditorToaster.Severity.Warning, platform.Summary);
        else ExportToast(platform.Wrote ? $"Exported to {platform.Output}{(platform.Files is null ? "" : ".")}{Files(platform)}" : platform.Summary, EditorToaster.Severity.Info, platform.Summary);
    }

    static string Files(LongshotPlatform platform) => platform.Files is { } files ? $"\n{files}" : "";

    static void ExportToast(string text, EditorToaster.Severity severity, string more = "") =>
        EditorInterface.Singleton.GetEditorToaster().PushToast(text, severity, more);
}
