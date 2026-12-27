using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// What the Inspector shows of a file of the author's mod opened in the FileSystem dock: what it holds, what keeps it out of
/// the mod, and the way into the Forge editor it belongs to. Godot's own rows are left out: they would show its copy of the
/// file, which goes stale as Forge writes the file, and a change there would put the old text back.
/// </summary>
[Tool]
internal partial class ModFileInspector : EditorInspectorPlugin
{
    public EditorUndoRedoManager? UndoRedo { get; set; }

    /// <summary>The file of the author's work that an object of Godot's stands for, or null.</summary>
    public static ModFile? FileOf(GodotObject? shown) => shown is Resource { ResourcePath: { Length: > 0 } path } ? ModFiles.Of(path) : null;

    public override bool _CanHandle(GodotObject? @object) => FileOf(@object) is not null;

    public override void _ParseBegin(GodotObject? @object)
    {
        if (FileOf(@object) is { } file) AddCustomControl(new ModFilePanel { File = "res://" + file.Path, UndoRedo = UndoRedo });
    }

    public override bool _ParseProperty(GodotObject? @object, Variant.Type type, string name, PropertyHint hintType, string hintString,
        PropertyUsageFlags usageFlags, bool wide) => true;
}

/// <summary>The summary of one file of the mod, in the Inspector.</summary>
[Tool]
internal partial class ModFilePanel : VBoxContainer
{
    /// <summary>The file, as <c>res://</c>.</summary>
    [Export] public string File { get; set; } = "";
    public EditorUndoRedoManager? UndoRedo { get; set; }

    public override void _Ready()
    {
        if (GetChildCount() > 0 || ModFiles.Of(File) is not { } file) return;
        Name = "ModFile";
        string project = ProjectSettings.GlobalizePath("res://");
        var title = ForgeUi.Title(file.File);
        title.AutowrapMode = TextServer.AutowrapMode.Arbitrary;
        AddChild(title);
        if (FileSettings.Of(file) is not null) AddChild(new FileFieldsPanel { File = File, Name = "Rows", UndoRedo = UndoRedo });
        else AddSummary(project, file);
        // (Godot adds its last ones after this)
        CallDeferred(MethodName.HideHeadings);
        if (ModFileMoves.Former(File) is not { } was) return;
        var back = ForgeUi.Button(ForgeButtonKind.Secondary, "Rename back", "UndoRedo", $"To {was["res://".Length..]}", "RenameBack");
        back.Pressed += PutBack;
        AddChild(back);
    }

    /// <summary>What a file with an editor of its own holds, in a few words, and the way into that editor.</summary>
    void AddSummary(string project, ModFile file)
    {
        var said = ModFileSummary.Of(project, file, Dump(project));
        foreach (string line in said.Lines) AddChild(new Label { Text = line, AutowrapMode = TextServer.AutowrapMode.WordSmart });
        if (said.Problems.Count > 0)
        {
            var problems = new ForgeError { Name = "Problems" };
            AddChild(problems);
            problems.Say(said.Problems);
        }
        var open = ForgeUi.Button(ForgeButtonKind.Primary, $"Open in {ModFiles.EditorOf(file.Kind)}", "ExternalLink", "", "OpenModFile");
        open.Pressed += Open;
        AddChild(open);
    }

    /// <summary>
    /// Godot's headings stay where all their rows are left out, and so does its Add Metadata. They are made anew for whatever is
    /// shown next, so hiding these hides no other's.
    /// </summary>
    void HideHeadings()
    {
        Node? inspector = GetParent();
        while (inspector is not null and not EditorInspector) inspector = inspector.GetParent();
        if (inspector is null) return;
        var pending = new Queue<Node>(inspector.GetChildren());
        while (pending.TryDequeue(out var node))
        {
            if (node == this || node is Control { Visible: false }) continue;
            if (node is Control part && (node is Godot.Button || node.GetClass() is "EditorInspectorCategory" or "EditorInspectorSection")) part.Visible = false;
            else foreach (var child in node.GetChildren()) pending.Enqueue(child);
        }
    }

    void PutBack() => ModFileMoves.PutBack(File);

    /// <summary>The project's dump, or null when it is not where the project says.</summary>
    internal static DumpFolder? Dump(string project)
    {
        try { return NewMaps.Open(ManifestStore.LoadRequest(project)); }
        catch (Exception ex) when (ex is InvalidOperationException or ImportException or IOException) { return null; }
    }

    /// <summary>As a double click in FileSystem: Godot asks Forge's plugins which of them opens it.</summary>
    void Open()
    {
        if (ResourceLoader.Exists(File)) EditorInterface.Singleton.EditResource(ResourceLoader.Load(File));
    }
}
