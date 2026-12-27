using Godot;

namespace OcarinaForge.Generated;

/// <summary>
/// What a part of the Inspector shows, row by row, and how each value changes. What the rows are about is read anew after each
/// change (<see cref="Read"/>), so that is the only store.
/// </summary>
/// <remarks>
/// Godot's property editors ask it for the values, so it is an object of Godot's. (In a file of its own name: without one,
/// Godot puts a class that two others are made from in twice at a build, and says so in red.)
/// </remarks>
[Tool]
public abstract partial class FieldSettings : RefCounted
{
    // Why the last change of a section was not made. The next one clears it.
    readonly Dictionary<string, string> _refused = new(StringComparer.Ordinal);
    Dictionary<string, InspectorField> _fields = new(StringComparer.Ordinal);

    internal EditorUndoRedoManager? UndoRedo { get; set; }

    internal IEnumerable<InspectorField> Fields => _fields.Values;

    /// <summary>Makes the rows of what is there now (<see cref="Show"/>). False when that is gone.</summary>
    internal abstract bool Read();

    private protected void Show(IEnumerable<InspectorField> fields) => _fields = fields.ToDictionary(field => field.Path, StringComparer.Ordinal);

    public override Variant _Get(StringName property) =>
        _fields.TryGetValue(property.ToString(), out var field) ? field.Get() : default;

    public override bool _PropertyCanRevert(StringName property) =>
        _fields.TryGetValue(property.ToString(), out var field) && field.Revert is not null && field.Changed();

    /// <summary>No value stands for the game's: each thing shown goes back to its own (<see cref="Change"/>).</summary>
    public override Variant _PropertyGetRevert(StringName property) => default;

    /// <summary>A property editor's new value. None at all is what its revert arrow gives.</summary>
    internal void Change(string path, Variant value)
    {
        if (!_fields.TryGetValue(path, out var field)) return;
        _refused.Remove(field.Section);
        try
        {
            // An empty node field says the same as the arrow: what was set here goes.
            if (value.VariantType == Variant.Type.Nil) field.Revert?.Invoke();
            else field.Set?.Invoke(value);
        }
        catch (InvalidOperationException ex)
        {
            _refused[field.Section] = ex.Message;
        }
    }

    /// <summary>A button of a section is pressed, with what was chosen from its menu.</summary>
    internal void Press(string path, string chosen)
    {
        if (!_fields.TryGetValue(path, out var field)) return;
        _refused.Remove(field.Section);
        try { field.Press?.Invoke(chosen); }
        catch (Exception ex) when (ex is InvalidOperationException or IOException) { _refused[field.Section] = ex.Message; }
    }

    private protected static InspectorField Note(string section, string name, string text, bool warning = false) =>
        new(section, name, "", "") { Note = text, Warning = warning };

    /// <summary>Says why the last change of a section was not made, below its rows.</summary>
    private protected void AddRefused(List<InspectorField> fields, string section)
    {
        if (_refused.TryGetValue(section, out string? why)) fields.Add(Note(section, "refused", why, warning: true));
    }
}
