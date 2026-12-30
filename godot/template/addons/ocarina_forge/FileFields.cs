using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>The rows of a file in the Inspector.</summary>
[Tool]
internal partial class FileFieldsPanel : FieldsPanel, IModFileUser
{
    /// <summary>The file, as <c>res://</c>. It is all that outlives a build of the project's code.</summary>
    [Export] public string File { get; set; } = "";

    FileSettings? _settings;

    // (one that Godot carried over a build has lost its file)
    FileSettings Rows => _settings is { File: not null } ? _settings
        : _settings = FileSettings.Of(ModFiles.Of(File)!) ?? throw new InvalidOperationException($"{File} is not edited here.");

    protected override FieldSettings Settings => Rows;
    protected override string About => File;

    public override void _EnterTree()
    {
        AddToGroup(ModFileWatch.Group);
        base._EnterTree();
    }

    internal bool Shows(string path) => path == File;

    /// <summary>Any file may be one that a row lists: a conversation, a flag.</summary>
    public void ModFileChanged(string path) => Later();

    protected override void Open()
    {
        Rows.Dump = ModFilePanel.Dump(ProjectSettings.GlobalizePath("res://"));
        Rows.Read();
    }
}
