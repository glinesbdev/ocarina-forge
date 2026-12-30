using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>The part of the Game Library's Actors with the author's own objects: made of a mesh, painted, and placed in the open map.</summary>
[Tool]
public partial class OwnPropsPanel : FoldableContainer
{
    static readonly string[] SlotNames = ["Colour", "Bumps (normal map)", "Roughness", "Metal"];

    public EditorUndoRedoManager? UndoRedo { get; set; }
    readonly OptionButton _props = new() { SizeFlagsHorizontal = SizeFlags.ExpandFill, ClipText = true };
    readonly Button _place = new() { Text = "Add to open map" };
    readonly Button _mesh = new() { Text = "Change mesh…", TooltipText = "Gives this prop another mesh, wherever it stands." };
    readonly OptionButton _slot = new() { SizeFlagsHorizontal = SizeFlags.ExpandFill, ClipText = true, FitToLongestItem = false };
    readonly Button _picture = new() { Text = "Choose…" };
    readonly Button _clear = new() { Text = "Remove" };
    readonly CheckBox _solid = new()
    {
        Text = "Solid",
        TooltipText = "A box the size of the mesh to stand on and walk around. The space under a table is solid too.",
    };
    readonly OptionButton _material = new() { SizeFlagsHorizontal = SizeFlags.ExpandFill, TooltipText = "What it sounds like to walk on and hit." };
    readonly VBoxContainer _chosen = new();
    readonly Label _status = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart };
    EditorFileDialog? _openMesh, _openPicture;
    bool _change;

    public OwnPropsPanel()
    {
        Title = "Your own props";
        Folded = true;
        var page = new VBoxContainer();
        AddChild(page);
        var make = new Button
        {
            Text = "New prop from your mesh…",
            TooltipText = "Adds an object the game does not have, from an OBJ or glTF file in metres with Y up. It stands on its "
                + "lowest point and does nothing by itself. It needs Longshot v4.3.0.",
        };
        make.Pressed += () => OpenMesh(change: false);
        page.AddChild(make);
        page.AddChild(_chosen);
        _chosen.AddChild(_props);
        _chosen.AddChild(Row(_place, _mesh));
        foreach (string name in SlotNames) _slot.AddItem(name);
        _chosen.AddChild(new Label { Text = "Pictures (PNG)" });
        _chosen.AddChild(Row(_slot, _picture, _clear));
        foreach (string material in OwnProps.Materials) _material.AddItem(material.Replace('_', ' '));
        _chosen.AddChild(Row(_solid, _material));
        page.AddChild(_status);

        _props.ItemSelected += _ => Show();
        _slot.ItemSelected += _ => Show();
        _place.Pressed += () => Try(id =>
        {
            if (!Godot.FileAccess.FileExists(OwnProps.Scene(id))) PropMaker.WriteScene(ProjectDir, id);
            _status.Text = AssetLibraryDock.Place(OwnProps.Scene(id), id, UndoRedo);
        });
        _mesh.Pressed += () => OpenMesh(change: true);
        _picture.Pressed += OpenPicture;
        _clear.Pressed += () => Paint(null);
        _solid.Toggled += _ => Collide();
        _material.ItemSelected += _ => Collide();
        FoldingChanged += folded => { if (!folded) Fill(Chosen); };
    }

    public override void _EnterTree() => EditorInterface.Singleton.GetResourceFilesystem().FilesystemChanged += Follow;

    public override void _ExitTree() => EditorInterface.Singleton.GetResourceFilesystem().FilesystemChanged -= Follow;

    /// <summary>Lists a prop whose folder was renamed, made or deleted in FileSystem.</summary>
    void Follow()
    {
        if (!Folded && !OwnProps.Ids(ProjectDir).SequenceEqual(Enumerable.Range(0, _props.ItemCount).Select(at => _props.GetItemText(at)))) Fill(Chosen);
    }

    static HFlowContainer Row(params Control[] controls)
    {
        var row = new HFlowContainer();
        foreach (var control in controls) row.AddChild(control);
        return row;
    }

    static string ProjectDir => ProjectSettings.GlobalizePath("res://");

    string? Chosen => _props.Selected >= 0 ? _props.GetItemText(_props.Selected) : null;

    string Slot => OwnProps.Slots[Math.Max(0, _slot.Selected)];

    void Fill(string? chosen)
    {
        _props.Clear();
        foreach (string id in OwnProps.Ids(ProjectDir))
        {
            _props.AddItem(id);
            if (id == chosen) _props.Select(_props.ItemCount - 1);
        }
        Show();
    }

    new void Show()
    {
        _chosen.Visible = Chosen is not null;
        Try(id =>
        {
            var prop = OwnProps.Read(ProjectDir, id);
            _solid.SetPressedNoSignal(prop.Solid);
            _material.Select(OwnProps.Materials.ToList().IndexOf(prop.Material));
            _material.Disabled = !prop.Solid;
            _clear.Disabled = !prop.Pictures.Contains(Slot);
            for (int i = 0; i < SlotNames.Length; i++)
                _slot.SetItemText(i, SlotNames[i] + (prop.Pictures.Contains(OwnProps.Slots[i]) ? "" : " (none)"));
        });
    }

    void Try(Action<string> action)
    {
        if (Chosen is not { } id) return;
        try { action(id); }
        catch (Exception ex) when (ex is IOException or InvalidDataException or InvalidOperationException or ImportException or UnauthorizedAccessException)
        {
            _status.Text = ex.Message;
        }
    }

    void Collide() => Try(id =>
    {
        OwnProps.SetCollision(ProjectDir, id, _solid.ButtonPressed, OwnProps.Materials[Math.Max(0, _material.Selected)]);
        _material.Disabled = !_solid.ButtonPressed;
        _status.Text = _solid.ButtonPressed ? $"{id} is solid." : $"{id} can be walked through.";
    });

    void Paint(string? png)
    {
        Try(id =>
        {
            OwnProps.SetPicture(ProjectDir, id, Slot, png);
            PropMaker.WriteScene(ProjectDir, id);
            _status.Text = png is null ? $"Removed the picture from {id}." : $"{Path.GetFileName(png)} is on {id}.";
            EditorInterface.Singleton.GetResourceFilesystem().Scan();
        });
        Show();
    }

    void OpenMesh(bool change)
    {
        _change = change;
        if (_openMesh is null)
        {
            _openMesh = Dialog("Choose your mesh", "*.obj, *.glb, *.gltf ; Meshes (OBJ, glTF)");
            _openMesh.FileSelected += file =>
            {
                // The builder may take a few seconds; show that it started.
                _status.Text = "Reading the mesh.";
                Callable.From(() => Make(file)).CallDeferred();
            };
        }
        _openMesh.PopupCenteredRatio(0.6f);
    }

    void Make(string file)
    {
        try
        {
            var (id, said) = PropMaker.Make(ProjectDir, file, _change ? Chosen : null);
            Fill(id);
            _status.Text = $"{id}: {said}";
            EditorInterface.Singleton.GetResourceFilesystem().Scan();
        }
        catch (Exception ex)
        {
            _status.Text = $"{Path.GetFileName(file)} was not used: {ex.Message}";
        }
    }

    void OpenPicture()
    {
        if (_openPicture is null)
        {
            _openPicture = Dialog("Choose the picture", "*.png ; PNG pictures");
            _openPicture.FileSelected += Paint;
        }
        _openPicture.PopupCenteredRatio(0.6f);
    }

    EditorFileDialog Dialog(string title, string filter)
    {
        // Made when first opened: an editor dialog cannot be made while the dock is made outside the editor.
        var dialog = new EditorFileDialog
        {
            Title = title, Access = EditorFileDialog.AccessEnum.Filesystem, FileMode = EditorFileDialog.FileModeEnum.OpenFile,
            Filters = [filter],
        };
        AddChild(dialog, false, InternalMode.Back);
        return dialog;
    }
}
