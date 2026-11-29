using Godot;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>Editor dock. Reimport reads <c>.ocarina/project.json</c> and runs the same writer as the CLI.</summary>
[Tool]
public partial class OcarinaPlugin : EditorPlugin
{
    Control? _dock;
    Control? _library;

    public override void _EnterTree()
    {
        var root = new VBoxContainer { Name = "OcarinaForge" };
        var path = new LineEdit { PlaceholderText = "Dump folder" };
        string projectDir = ProjectSettings.GlobalizePath("res://");
        ProjectRequest request;
        try
        {
            request = ManifestStore.LoadRequest(projectDir);
            path.Text = request.Dump;
        }
        catch (InvalidOperationException)
        {
            request = new ProjectRequest();
        }
        var button = new Button { Text = "Reimport from dump" };
        var status = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };
        button.Pressed += () =>
        {
            // The asset library writes the same file, so read it again before changing it.
            request = ManifestStore.LoadRequest(projectDir);
            request.Dump = path.Text.Trim();
            ManifestStore.SaveRequest(projectDir, request);
            status.Text = "Importing. Watch the Output panel. The editor waits until it finishes.";
            int code = ProjectEmitter.Generate(full: true);
            status.Text = code == 0
                ? "Import finished. New files are in FileSystem."
                : "Import failed. The Output panel has the reason.";
            EditorInterface.Singleton.GetResourceFilesystem().Scan();
        };
        root.AddChild(new Label { Text = "Ocarina Forge" });
        root.AddChild(path);
        root.AddChild(button);
        var text = new Button { Text = "Import game text", Disabled = request.ModelsOnly };
        text.Pressed += () =>
        {
            status.Text = ProjectEmitter.ImportText() == 0
                ? "Game text is in res://locale."
                : "Text import failed. The Output panel has the reason.";
            EditorInterface.Singleton.GetResourceFilesystem().Scan();
        };
        root.AddChild(text);
        var events = new Button { Text = "Import event flows", Disabled = request.ModelsOnly };
        events.Pressed += () =>
        {
            status.Text = ProjectEmitter.ImportEvents() == 0
                ? "Event scripts are in res://events. Build the project to compile them."
                : "Event import failed. The Output panel has the reason.";
            EditorInterface.Singleton.GetResourceFilesystem().Scan();
        };
        root.AddChild(events);
        var modId = new LineEdit
        {
            PlaceholderText = "Mod ID (owner/name)",
            Text = LongshotPackage.DefaultId(projectDir),
        };
        var export = new Button { Text = "Export Longshot Mod…", Disabled = request.ModelsOnly };
        var dialog = new EditorFileDialog
        {
            Title = "Choose Longshot's mods folder (newer builds: the profile's)",
            Access = EditorFileDialog.AccessEnum.Filesystem,
            FileMode = EditorFileDialog.FileModeEnum.OpenDir,
        };
        export.Pressed += () =>
        {
            string id = modId.Text.Trim();
            if (!LongshotPackage.ValidId(id))
            {
                status.Text = "Enter a mod ID such as local/my-map-mod.";
                return;
            }
            dialog.CurrentDir = Directory.Exists(request.ModsFolder) ? request.ModsFolder
                : LongshotPackage.FindModsFolder(path.Text.Trim()) ?? projectDir;
            dialog.PopupCenteredRatio(0.65f);
        };
        dialog.DirSelected += output =>
        {
            try
            {
                EditorInterface.Singleton.SaveAllScenes();
                var result = LongshotExport.Export(projectDir, output, modId.Text.Trim());
                foreach (string warning in result.Warnings) GD.PushWarning(warning);
                bool wrote = result.Changes > 0 || result.TextLines > 0;
                status.Text = wrote
                    ? $"Exported {result.Changes} placement changes across {result.Banks} banks, "
                        + $"and {result.TextLines} text lines in {result.Languages} languages.\n{result.Output}\nTurn the mod on in Longshot if it is off."
                    : "No placement or text changes to export.";
                if (wrote)
                {
                    request = ManifestStore.LoadRequest(projectDir);
                    request.ModsFolder = output;
                    ManifestStore.SaveRequest(projectDir, request);
                }
                if (!wrote && Directory.Exists(result.Output))
                    status.Text += $"\nThe mod folder was left as it is: {result.Output}";
                if (result.Warnings.Count > 0) status.Text += "\nSee the Output panel for export warnings.";
            }
            catch (Exception ex)
            {
                status.Text = $"Export failed. {ex.Message}";
                GD.PushError(ex.ToString());
            }
        };
        root.AddChild(new Label { Text = "Longshot mod ID" });
        root.AddChild(modId);
        root.AddChild(export);
        root.AddChild(dialog);
        root.AddChild(status);
        _dock = root;
#pragma warning disable CS0618 // Godot 4.7 prefers EditorDock. This dock still opens on the right.
        AddControlToDock(DockSlot.RightUl, root);
        if (!request.ModelsOnly)
        {
            _library = new AssetLibraryDock { UndoRedo = GetUndoRedo() };
            AddControlToDock(DockSlot.RightUl, _library);
        }
#pragma warning restore CS0618
    }

    public override void _ExitTree()
    {
#pragma warning disable CS0618
        if (_dock is not null) RemoveControlFromDocks(_dock);
        if (_library is not null) RemoveControlFromDocks(_library);
#pragma warning restore CS0618
        _dock?.QueueFree();
        _dock = null;
        _library?.QueueFree();
        _library = null;
    }
}
