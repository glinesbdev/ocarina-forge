using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>The Game Library's Effects: the game's fire, mist, light and water, to put in the open map by a button or by dragging.</summary>
[Tool]
public partial class EffectLibraryDock : VBoxContainer
{
    public EditorUndoRedoManager? UndoRedo { get; set; }

    ItemList? _list;
    Button? _place;
    Label? _count, _status;
    List<MapEffect>? _effects;
    string _search = "";

    /// <summary>The section with its controls. Not in a constructor, which a rebuild of the scripts runs again on this one.</summary>
    public static EffectLibraryDock Make(EditorUndoRedoManager undo)
    {
        var dock = new EffectLibraryDock { Name = "Effects", UndoRedo = undo };
        dock.AddChild(dock._count = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart });
        dock.AddChild(dock._list = new ItemList
        {
            Name = "Results", SizeFlagsVertical = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, 110),
            TooltipText = "Drag an effect into the 3D view to place it there.",
        });
        dock.AddChild(dock._place = new Button { Name = "Place", Text = "Add to open map", Disabled = true });
        dock.AddChild(dock._status = new Label { Name = "Status", AutowrapMode = TextServer.AutowrapMode.WordSmart });
        dock._list.SetDragForwarding(Callable.From<Vector2, Variant>(dock.Drag), default, default);
        dock._list.ItemSelected += dock.Chosen;
        dock._place.Pressed += dock.PlaceChosen;
        return dock;
    }

    public void ShowPage()
    {
        if (_effects is not null) return;
        try { _effects = MapEffects.All(DumpFolder.Open(ManifestStore.LoadRequest(ProjectSettings.GlobalizePath("res://")).Dump)); }
        catch (Exception ex) when (ex is ImportException or IOException or InvalidOperationException) { _count!.Text = $"The effects cannot be listed. {ex.Message}"; return; }
        Find(_search);
    }

    /// <summary>Lists the effects that have every word of the search, in our words or the game's name.</summary>
    public void Find(string search)
    {
        _search = search;
        if (_effects is null || _list is null) return;
        string? chosen = Selected?.Actor;
        var words = search.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var found = _effects.Where(effect => words.All(word => $"{effect.Label} {effect.Actor}".Contains(word, StringComparison.OrdinalIgnoreCase))).ToList();
        _list.Clear();
        foreach (var effect in found)
        {
            int row = _list.AddItem(effect.Label + effect.Seen switch { EffectSeen.Shows => "  (seen to show)", EffectSeen.ShowsNothing => "  (shows nothing)", _ => "" });
            _list.SetItemMetadata(row, effect.Actor);
            _list.SetItemTooltip(row, $"{effect.Actor}\n{effect.SeenWords}");
            if (effect.Actor == chosen) _list.Select(row);
        }
        _count!.Text = $"{found.Count} effect{(found.Count == 1 ? "" : "s")}. The words are made of the game's names for them. Those with nothing beside them were not tried in another map.";
        _place!.Disabled = Selected is null;
    }

    MapEffect? Selected => _list!.GetSelectedItems() is [var row, ..] ? At(row) : null;

    MapEffect? At(int row) => _effects?.Find(effect => effect.Actor == _list!.GetItemMetadata(row).AsString());

    void Chosen(long row)
    {
        _place!.Disabled = false;
        _status!.Text = At((int)row)?.SeenWords ?? "";
    }

    void PlaceChosen()
    {
        if (Selected is { } effect) Place(effect, null);
    }

    void Place(MapEffect effect, Vector3? at) => _status!.Text = MapPlaces.Add(MapEffectNodes.New(effect.Actor), MapEffects.Group, UndoRedo, at)
        ?? $"Added {effect.Label} {(at is null ? "where the middle of the view is" : "where you let it go")}. It is seen only in the game. {effect.SeenWords}";

    Variant Drag(Vector2 from)
    {
        int row = _list!.GetItemAtPosition(from, exact: true);
        return row >= 0 && At(row) is { } effect ? LibraryDrag.Start(_list, row, effect.Label, _status!, point => Place(effect, point(6))) : default;
    }
}
