using Godot;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// Godot's own export window while a "Longshot Mod" preset is chosen in it: what is only for games made with Godot is out of
/// sight, and a folder chosen on this computer stays out of the preset. Everything of the window is looked for as it is
/// needed, and left as it is where another Godot has it otherwise.
/// </summary>
[Tool]
internal partial class LongshotExportWindow : Node
{
    const string Section = "ocarina_forge", LastPreset = "export_preset", LastPath = "export_path";

    /// <summary>What was taken out of sight, to be put back.</summary>
    readonly Godot.Collections.Array<Control> _hidden = [];
    /// <summary>One of the options that have been given their words, which go when the window makes its options again.</summary>
    EditorProperty? _told;
    /// <summary>The window's file dialog while it is open for a mod, and the title it had.</summary>
    EditorFileDialog? _files;
    string _title = "";

    static string Project => ProjectSettings.GlobalizePath("res://");
    static EditorSettings Settings => EditorInterface.Singleton.GetEditorSettings();

    static Window? Dialog => EditorInterface.Singleton.GetBaseControl().GetTree()?.Root
        .FindChildren("*", "ProjectExportDialog", true, false).OfType<Window>().FirstOrDefault();

    static EditorExportPreset? Chosen(Window dialog) => dialog.HasMethod("get_current_preset") ? dialog.Call("get_current_preset").As<EditorExportPreset>() : null;

    // ---- The window as long as it is open

    Window? _dialog;

    public override void _Process(double delta)
    {
        if (!IsInstanceValid(_dialog) && (_dialog = Dialog) is null) return;
        var preset = _dialog!.Visible ? Chosen(_dialog) : null;
        if (!LongshotPlatform.IsOurs(preset))
        {
            if (_hidden.Count > 0) Restore();
            return;
        }
        if (_hidden.Count == 0) Tidy(_dialog);
        Tell(_dialog);
        Begin(_dialog, preset!);
        // (a copy of a preset, or a path typed where this Godot still shows it)
        if (!ExportPath.IsInside(Project, preset!.GetExportPath())) PutPath(_dialog, ExportPreset.AnyPath);
    }

    public override void _ExitTree() => Restore();

    static TabContainer? Sections(Window dialog) => dialog.FindChildren("*", "TabContainer", true, false).OfType<TabContainer>().FirstOrDefault();

    void Tidy(Window dialog)
    {
        // Advanced Options and Runnable are in a row of their own. The path is Mods Folder, or chosen as the export begins.
        if (dialog.FindChildren("*", "CheckButton", true, false).FirstOrDefault()?.GetParent() is HBoxContainer row) _hidden.Add(row);
        if (dialog.FindChildren("*", "EditorPropertyPath", true, false).FirstOrDefault() is Control path) _hidden.Add(path);
        // Export PCK/ZIP...
        if (dialog is AcceptDialog accept) _hidden.Add(accept.GetOkButton());
        foreach (var control in _hidden) control.Visible = false;
        // Resources, Patching, Features, Encryption and Scripts: how Godot packs a game's files.
        if (Sections(dialog) is not { } sections) return;
        sections.CurrentTab = 0;
        for (int tab = 1; tab < sections.GetTabCount(); tab++) sections.SetTabHidden(tab, true);
    }

    void Restore()
    {
        foreach (var control in _hidden) if (IsInstanceValid(control)) control.Visible = true;
        _hidden.Clear();
        if (!IsInstanceValid(_dialog) || Sections(_dialog!) is not { } sections) return;
        for (int tab = 1; tab < sections.GetTabCount(); tab++) sections.SetTabHidden(tab, false);
    }

    /// <summary>The options' words. Godot has none for the options of an add-on's platform, and no way to give it any.</summary>
    void Tell(Window dialog)
    {
        if (IsInstanceValid(_told) && _told!.IsInsideTree()) return;
        _told = null;
        foreach (var option in Sections(dialog)?.GetChild(0).FindChildren("*", "EditorProperty", true, false).OfType<EditorProperty>() ?? [])
        {
            if (LongshotPlatform.Tip(option.GetEditedProperty()) is not { Length: > 0 } tip) continue;
            _told = option;
            // The tip of a name in the inspector is one of Godot's help, which takes other words only in this form.
            option.TooltipText = $"local_variable||{option.Label}|{Json.Stringify(new Godot.Collections.Dictionary { ["description"] = tip })}";
            foreach (var field in option.FindChildren("*", "Control", true, false).OfType<Control>()) field.TooltipText = tip;
        }
    }

    /// <summary>The file dialog of Export Project... starts in Longshot's mods folder, or at the package exported last.</summary>
    void Begin(Window dialog, EditorExportPreset preset)
    {
        if (_files is not null)
        {
            if (IsInstanceValid(_files) && _files.Visible) return;
            if (IsInstanceValid(_files)) _files.Title = _title;
            _files = null;
        }
        _files = dialog.GetChildren().OfType<EditorFileDialog>().FirstOrDefault(files => files.Visible && files.Filters.Any(filter => filter.StartsWith("*.toml", StringComparison.Ordinal)));
        if (_files is null) return;
        _title = _files.Title;
        _files.Title = "Choose Longshot's mods folder (newer builds: the profile's), or a .lsmod file to write";
        string path = LastOf(preset);
        if (path.Length > 0) { _files.CurrentPath = path; return; }
        if (!ExportPath.IsAny(Project, preset.GetExportPath())) return;
        if (Start(preset) is { } folder) _files.CurrentDir = folder;
        _files.CurrentFile = ExportPreset.AnyPath;
    }

    static string? Start(EditorExportPreset preset)
    {
        try
        {
            string folder = ExportPath.Mods(Project, preset.Get(LongshotPlatform.ModsKey).AsString());
            if (Directory.Exists(folder)) return folder;
        }
        catch (InvalidOperationException) { } // (none, or one that is no mods folder: the window says so)
        try { return LongshotPackage.FindModsFolder(ManifestStore.LoadRequest(Project).Dump); }
        catch (InvalidOperationException) { return null; }
    }

    // ---- What is chosen, and kept on this computer only

    static bool ByCommand => OS.GetCmdlineArgs().Any(word => word.StartsWith("--export-", StringComparison.Ordinal));

    /// <summary>
    /// As an export begins: takes a path outside the project out of the preset, which others get. False when the path was not
    /// chosen here but given on the command line.
    /// </summary>
    public static bool Take(EditorExportPreset preset, string path)
    {
        if (ByCommand) return false;
        if (!ExportPath.IsInside(Project, preset.GetExportPath()) && Dialog is { } dialog
            && Chosen(dialog)?.GetInstanceId() == preset.GetInstanceId()) PutPath(dialog, ExportPreset.AnyPath);
        return true;
    }

    static void PutPath(Window dialog, string path) => dialog.Set("export_path", path);

    /// <summary>After an export: its folder is the preset's mods folder from now on, and the button exports there again.</summary>
    public static void Remember(EditorExportPreset preset, string path, string output, ExportOptions options)
    {
        bool folder = !ExportPath.IsPackage(output), shared = ExportPath.IsInside(Project, path);
        if (folder && !shared && preset.Get(LongshotPlatform.ModsKey).AsString() != output) preset.Set(LongshotPlatform.ModsKey, output);
        Settings.SetProjectMetadata(Section, LastPreset, preset.GetPresetName());
        Settings.SetProjectMetadata(Section, LastPath, folder || shared ? "" : output);
        // An older Forge that opens the project, and a preset made anew, go on with the same.
        var request = ManifestStore.LoadRequest(Project);
        options.Into(request);
        if (folder && !shared) request.ModsFolder = output;
        ManifestStore.SaveRequest(Project, request);
    }

    /// <summary>The package a preset was last exported to, when that is a path of this computer; else empty.</summary>
    static string LastOf(EditorExportPreset preset) => Settings.GetProjectMetadata(Section, LastPreset, "").AsString() == preset.GetPresetName()
        ? Settings.GetProjectMetadata(Section, LastPath, "").AsString() : "";

    /// <summary>The preset exported last, or the project's first, with the path to export it to again.</summary>
    public static (EditorExportPreset Preset, string Path)? Last(LongshotPlatform platform)
    {
        var presets = platform.GetCurrentPresets().Select(preset => preset.As<EditorExportPreset>()).ToList();
        string name = Settings.GetProjectMetadata(Section, LastPreset, "").AsString();
        if ((presets.FirstOrDefault(preset => preset.GetPresetName() == name) ?? presets.FirstOrDefault()) is not { } last) return null;
        return (last, LastOf(last) is { Length: > 0 } path ? path : last.GetExportPath());
    }

    // ---- To the window

    /// <summary>Opens Project > Export... at the preset. False when this Godot has no such entry.</summary>
    public static bool Open(LongshotPlatform platform)
    {
        if (Dialog is not { } dialog) return false;
        if (!dialog.Visible && !Press()) return false;
        if (Last(platform)?.Preset is { } preset) Choose(dialog, preset);
        return true;
    }

    /// <summary>Godot offers no call that opens the window, so the menu's entry is used, found by its shortcut and not its words.</summary>
    static bool Press()
    {
        var shortcut = Settings.HasShortcut("editor/export") ? Settings.GetShortcut("editor/export") : null;
        foreach (var menu in EditorInterface.Singleton.GetBaseControl().FindChildren("*", "PopupMenu", true, false).OfType<PopupMenu>())
            for (int item = 0; item < menu.ItemCount; item++)
            {
                if (shortcut is null ? menu.GetItemText(item) != "Export..." : menu.GetItemShortcut(item)?.GetInstanceId() != shortcut.GetInstanceId()) continue;
                menu.EmitSignal(PopupMenu.SignalName.IdPressed, menu.GetItemId(item));
                return true;
            }
        return false;
    }

    static void Choose(Window dialog, EditorExportPreset preset)
    {
        if (dialog.FindChildren("*", "ItemList", true, false).OfType<ItemList>().FirstOrDefault() is not { } list) return;
        for (int item = 0; item < list.ItemCount && Chosen(dialog)?.GetInstanceId() != preset.GetInstanceId(); item++)
        {
            // (the list adds "(Runnable)" to a name, in the editor's language)
            if (!list.GetItemText(item).StartsWith(preset.GetPresetName(), StringComparison.Ordinal)) continue;
            list.Select(item);
            list.EmitSignal(ItemList.SignalName.ItemSelected, item);
        }
    }
}
