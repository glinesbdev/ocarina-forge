using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// Rows in the Inspector for a file of the author's mod that is edited there: an item, a quest. The file is the only store. A
/// change goes through the part of Forge that writes the file (<see cref="Keep"/>), and is a step to undo.
/// </summary>
[Tool]
public abstract partial class FileSettings : FieldSettings
{
    protected static string Project => ProjectSettings.GlobalizePath("res://");

    /// <summary>The kinds of file that are edited in the Inspector, each with its rows. Null for any other.</summary>
    internal static FileSettings? Of(ModFile file) => file.Kind switch
    {
        ModFileKind.Item => new ItemSettings { File = file },
        ModFileKind.Quest => new QuestSettings { File = file },
        _ => null,
    };

    /// <summary>The file, below the project's folder.</summary>
    internal ModFile File { get; init; } = null!;

    /// <summary>The project's dump, or null when it cannot be read.</summary>
    internal DumpFolder? Dump { get; set; }

    /// <summary>The rows of what the file says now.</summary>
    /// <exception cref="InvalidDataException">The file cannot be read.</exception>
    /// <exception cref="InvalidOperationException">The file cannot be read.</exception>
    private protected abstract IEnumerable<InspectorField> Rows();

    internal override bool Read()
    {
        if (!System.IO.File.Exists(Disk)) return false;
        try { Show(Rows()); }
        catch (Exception ex) when (ex is InvalidDataException or InvalidOperationException or ImportException or IOException)
        {
            Show([Note(File.Name, "problem", $"{ex.Message.TrimEnd('.')}. It is not in your mod.", warning: true)]);
        }
        return true;
    }

    string Disk => System.IO.Path.Combine(Project, File.Path);

    /// <summary>
    /// Makes a change to the file as one step to undo. Steps of one name right after each other are one: a number that is
    /// dragged, a text that is typed.
    /// </summary>
    /// <param name="change">Writes the file, by the part of Forge that owns it.</param>
    private protected void Keep(string action, Action change)
    {
        if (UndoRedo is null || ModFileWatch.Current is not { } watch) return;
        string before = System.IO.File.ReadAllText(Disk);
        try { change(); }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException) { throw new InvalidOperationException(ex.Message, ex); }
        string after = System.IO.File.ReadAllText(Disk);
        if (after == before) return;
        UndoRedo.CreateAction($"{action}: {File.Name}", Godot.UndoRedo.MergeMode.Ends, watch);
        UndoRedo.AddDoMethod(watch, ModFileWatch.MethodName.Put, File.Path, after);
        UndoRedo.AddUndoMethod(watch, ModFileWatch.MethodName.Put, File.Path, before);
        watch.Keep(File.Path, after);
        UndoRedo.CommitAction(execute: false);
    }
}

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
