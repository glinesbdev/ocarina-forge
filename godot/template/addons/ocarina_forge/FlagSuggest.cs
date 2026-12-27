using Godot;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// Makes a text box a searchable list of the game's flags (or of other names, such as maps): typing shows the names
/// that hold the text, each with its kind and where it comes from; choosing one fills the box. Any other name can still be typed.
/// </summary>
/// <remarks>
/// The list is a control drawn over the rest of the window, not a popup window: a popup window takes the keyboard
/// focus when it is shown, which stopped the typing after one letter. The text box keeps the focus the whole time and
/// handles the keys itself: Up and Down move through the list, Enter picks the marked flag (or keeps what is typed
/// when none is marked), Escape closes the list, and leaving the box closes it and keeps the name typed.
/// </remarks>
public static class FlagSuggest
{
    const int Most = 120;

    /// <param name="catalog">Gives the flags as they are known now: the dump is read in the background.</param>
    /// <param name="chosen">Called after the box is filled by a choice.</param>
    /// <param name="first">Other names to offer before the flags (a function's inputs).</param>
    public static void Attach(LineEdit box, Func<FlagCatalog> catalog, Action chosen, Func<IEnumerable<(string Name, string Note, bool Dim)>>? first = null) =>
        AttachNames(box, "FlagList", () => (first?.Invoke() ?? []).Concat(catalog().Flags
            .OrderBy(flag => flag.Group == "this mod" ? 0 : 1)
            .Select(flag => (flag.Name, $"{flag.Kind} · {flag.Group}", !flag.Listenable))), chosen);

    /// <summary>
    /// The same searchable list over any names, each with words shown beside it (and dimmed when <c>Dim</c>), such as
    /// the game's maps. The order given is kept after the names that start with what is typed.
    /// </summary>
    /// <param name="listName">The list's node name (<c>FlagList</c>, <c>MapList</c>).</param>
    /// <param name="also">More words a name is found by, such as the scenes a sound is in.</param>
    public static void AttachNames(LineEdit box, string listName, Func<IEnumerable<(string Name, string Note, bool Dim)>> items, Action chosen, Func<string, string>? also = null)
    {
        var panel = new PanelContainer { Name = listName, TopLevel = true, ZIndex = 200, Visible = false, MouseFilter = Control.MouseFilterEnum.Stop };
        var list = new ItemList { CustomMinimumSize = new Vector2(460, 240), AllowReselect = true, FocusMode = Control.FocusModeEnum.None };
        panel.AddChild(list);
        box.AddChild(panel);
        List<string> names = [];

        void Show()
        {
            string text = box.Text.Trim();
            var matches = items().Where(item => text.Length == 0 || item.Name.Contains(text, StringComparison.OrdinalIgnoreCase)
                    || also?.Invoke(item.Name).Contains(text, StringComparison.OrdinalIgnoreCase) == true)
                .OrderBy(item => item.Name.StartsWith(text, StringComparison.OrdinalIgnoreCase) ? 0 : item.Name.Contains(text, StringComparison.OrdinalIgnoreCase) ? 1 : 2).Take(Most).ToList();
            list.Clear();
            names = [.. matches.Select(item => item.Name)];
            foreach (var item in matches)
            {
                int at = list.AddItem($"{item.Name}    [{item.Note}]");
                if (item.Dim) list.SetItemCustomFgColor(at, new Color(1, 1, 1, 0.55f));
            }
            if (matches.Count == 0) { panel.Hide(); return; }
            panel.Size = Vector2.Zero;
            panel.GlobalPosition = box.GlobalPosition + new Vector2(0, box.Size.Y);
            panel.Show();
        }

        void Pick(long index)
        {
            if (index < 0 || index >= names.Count) return;
            box.Text = names[(int)index];
            box.CaretColumn = box.Text.Length;
            panel.Hide();
            chosen();
        }

        void Move(int by)
        {
            if (list.ItemCount == 0) return;
            var marked = list.GetSelectedItems();
            int next = marked.Length == 0 ? (by > 0 ? 0 : list.ItemCount - 1) : Math.Clamp(marked[0] + by, 0, list.ItemCount - 1);
            list.Select(next);
            list.EnsureCurrentIsVisible();
        }

        box.TextChanged += _ => Show();
        box.FocusEntered += Show;
        box.FocusExited += panel.Hide;
        // (by its name, without code of ours: at a build the Inspector takes the box away when that code is gone already)
        box.Connect(CanvasItem.SignalName.VisibilityChanged, new Callable(panel, CanvasItem.MethodName.Hide));
        list.ItemSelected += Pick;
        list.ItemActivated += Pick;
        box.GuiInput += input =>
        {
            if (input is not InputEventKey { Pressed: true } key || !panel.Visible) return;
            switch (key.Keycode)
            {
                case Key.Down: Move(1); box.AcceptEvent(); break;
                case Key.Up: Move(-1); box.AcceptEvent(); break;
                case Key.Escape: panel.Hide(); box.AcceptEvent(); break;
                case Key.Enter or Key.KpEnter:
                    var marked = list.GetSelectedItems();
                    if (marked.Length > 0) { Pick(marked[0]); box.AcceptEvent(); }
                    else panel.Hide();
                    break;
            }
        };
    }
}
