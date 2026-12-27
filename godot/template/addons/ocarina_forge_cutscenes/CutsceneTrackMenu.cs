using Godot;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// What a cutscene can do, in the menu of the Animation panel's own + button, under Godot's kinds of track. Godot has no
/// call for that menu, so the button is looked for in the panel. Godot takes the number of an item pressed there for a kind
/// of track: ours are all in submenus, whose items it does not hear of.
/// (A node: what listens to Godot's own button has to be of Godot's kind, or it cannot be taken off it at a build.)
/// </summary>
[Tool]
internal partial class CutsceneTrackMenu : Node
{
    public sealed record Item(string Words, string Icon, string Tip, Action Do);
    public sealed record Group(string Name, string Words, string Icon, List<Item> Items);

    const string Heading = "In the game, at the playhead";
    readonly List<PopupMenu> _mine = [];
    MenuButton? _button;

    /// <summary>What can be done at the moment.</summary>
    public Func<IReadOnlyList<Group>> Offers { get; set; } = () => [];

    /// <summary>Looks for the button until it is there: the panel is made with the editor, but may come after this plugin.</summary>
    public void Attach()
    {
        if (_button is not null && IsInstanceValid(_button)) return;
        _button = EditorInterface.Singleton.GetBaseControl().FindChildren("*", "MenuButton", true, false).OfType<MenuButton>()
            .FirstOrDefault(button => button.GetParent()?.GetParent()?.GetClass() == "AnimationTimelineEdit");
        if (_button is not null) _button.AboutToPopup += Fill;
    }

    public void Detach()
    {
        if (_button is { } button && IsInstanceValid(button))
        {
            button.AboutToPopup -= Fill;
            Clear(button.GetPopup());
        }
        _button = null;
    }

    void Clear(PopupMenu menu)
    {
        for (int i = menu.ItemCount - 1; i >= 0; i--)
            if (menu.IsItemSeparator(i) && menu.GetItemText(i) == Heading || menu.GetItemSubmenuNode(i) is { } submenu && _mine.Contains(submenu)) menu.RemoveItem(i);
        foreach (var submenu in _mine.Where(IsInstanceValid))
        {
            menu.RemoveChild(submenu);
            submenu.QueueFree();
        }
        _mine.Clear();
    }

    void Fill()
    {
        if (_button is null) return;
        var menu = _button.GetPopup();
        Clear(menu);
        var groups = Offers();
        if (groups.Count == 0) return;
        menu.AddSeparator(Heading);
        foreach (var group in groups)
        {
            var submenu = new PopupMenu { Name = "Cutscene" + group.Name };
            for (int i = 0; i < group.Items.Count; i++)
            {
                submenu.AddIconItem(ForgeUi.Icon(group.Items[i].Icon), group.Items[i].Words, i);
                submenu.SetItemTooltip(i, group.Items[i].Tip);
            }
            submenu.IdPressed += id => group.Items[(int)id].Do();
            menu.AddSubmenuNodeItem(group.Words, submenu);
            menu.SetItemIcon(menu.ItemCount - 1, ForgeUi.Icon(group.Icon));
            _mine.Add(submenu);
        }
    }
}
