using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// Rows in the Inspector for a file of the author's mod that is edited there: an item, a quest, a light. The file is the only store. A
/// change goes through the part of Forge that writes the file (<see cref="Keep"/>), and is a step to undo.
/// </summary>
/// <remarks>(In a file of its own name: without one, Godot puts a class that two others are made from in twice at a build, and says so in red.)</remarks>
[Tool]
public abstract partial class FileSettings : FieldSettings
{
    protected static string Project => ProjectSettings.GlobalizePath("res://");

    /// <summary>The kinds of file that are edited in the Inspector, each with its rows. Null for any other.</summary>
    internal static FileSettings? Of(ModFile file) => file.Kind switch
    {
        ModFileKind.Item => new ItemSettings { File = file },
        ModFileKind.Quest => new QuestSettings { File = file },
        ModFileKind.Shop => new ShopSettings { File = file },
        ModFileKind.Light => new LightFileSettings { File = file },
        ModFileKind.LinkLook => new LinkLookSettings { File = file },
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
    private protected void Keep(string action, Action change) => ModFileWatch.Step(UndoRedo, $"{action}: {File.Name}", File.Path, change);
}
