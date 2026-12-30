using Godot;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// The blocks Longshot's API offers, read from its generated types: each with the permission it needs and a Preview mark
/// where the API says so. Only what the editor can build yet is marked as buildable; the rest is shown so people see
/// what is coming. "Show Preview blocks" hides the ones Longshot marks Preview. It is there to look things up in, so it is
/// folded until it is asked for: the rules have the room.
/// </summary>
public partial class BlocksPalette : FoldableContainer
{
    readonly CheckButton _preview = new() { Text = "Show Preview blocks", ButtonPressed = true,
        TooltipText = "Preview blocks are read from the game's code and not confirmed by a game run yet." };
    readonly ItemList _items = new() { CustomMinimumSize = new Vector2(0, 140), SizeFlagsVertical = SizeFlags.ExpandFill };
    readonly Label _note = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(300, 0) };
    BlocksData? _data;

    public override void _Ready()
    {
        if (GetChildCount() > 0) return;
        (Name, Title, Folded) = ("ApiList", "What Longshot's API offers", true);
        var body = new VBoxContainer();
        body.AddChild(_preview);
        body.AddChild(_items);
        body.AddChild(_note);
        AddChild(body);
        _preview.Toggled += _ => Fill();
    }

    public void Use(BlocksData data)
    {
        _data = data;
        data.Changed += Fill;
        Fill();
    }

    void Fill()
    {
        // (what the data reads can come in as the editor closes)
        if (_data is null || !IsInstanceValid(_items)) return;
        _items.Clear();
        bool shown = _preview.ButtonPressed;
        foreach (var entry in _data.Entries.Where(item => shown || !item.Preview))
        {
            string mark = entry.Preview ? "  [Preview]" : entry.Proven ? "  [Proven]" : entry.Buildable ? "  [Documented]" : "";
            int at = _items.AddItem($"{(entry.Kind == "trigger" ? "When" : "Then")}  {entry.Title}  - needs {entry.Permission}{mark}"
                + (entry.Buildable ? "" : "  (not buildable yet)"));
            _items.SetItemTooltip(at, $"{entry.Summary}\n{entry.Api}  ({entry.Feature})");
            if (!entry.Buildable) _items.SetItemCustomFgColor(at, new Color(1, 1, 1, 0.55f));
            if (entry.Preview) _items.SetItemCustomFgColor(at, new Color(1f, 0.85f, 0.45f));
        }
        _note.Text = _data.PaletteReady
            ? (_data.Entries.Count == 0 ? "The list is the three built-in blocks. " : $"{_data.Entries.Count} blocks read from the API. ") + _data.PaletteNote
            : "Reading the API...";
    }
}
