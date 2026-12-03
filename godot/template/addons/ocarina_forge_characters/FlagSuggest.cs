using Godot;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// Makes a text box a searchable list of the game's flags: typing shows the flags whose name holds the text, each with
/// its kind and where it comes from; choosing one fills the box. Any other name can still be typed.
/// </summary>
public static class FlagSuggest
{
    const int Most = 80;

    /// <param name="catalog">Gives the flags as they are known now: the dump is read in the background.</param>
    /// <param name="chosen">Called with the name chosen, after the box is filled.</param>
    public static void Attach(LineEdit box, Func<FlagCatalog> catalog, Action chosen)
    {
        var popup = new PopupPanel { Unfocusable = true, Name = "FlagList" };
        var list = new ItemList { CustomMinimumSize = new Vector2(460, 240), AllowReselect = true };
        popup.AddChild(list);
        box.AddChild(popup);
        List<string> names = [];

        void Show()
        {
            string text = box.Text.Trim();
            var matches = catalog().Flags.Where(flag => text.Length == 0 || flag.Name.Contains(text, StringComparison.OrdinalIgnoreCase))
                .OrderBy(flag => flag.Name.StartsWith(text, StringComparison.OrdinalIgnoreCase) ? 0 : 1)
                .ThenBy(flag => flag.Group == "this mod" ? 0 : 1).Take(Most).ToList();
            list.Clear();
            names = [.. matches.Select(flag => flag.Name)];
            foreach (var flag in matches)
            {
                int at = list.AddItem($"{flag.Name}    [{flag.Kind} · {flag.Group}]");
                if (!flag.Listenable) list.SetItemCustomFgColor(at, new Color(1, 1, 1, 0.55f));
            }
            if (matches.Count == 0) { popup.Hide(); return; }
            if (!popup.Visible)
                popup.Popup(new Rect2I((Vector2I)box.GetScreenPosition() + new Vector2I(0, (int)box.Size.Y), new Vector2I(480, 260)));
        }

        box.TextChanged += _ => Show();
        box.FocusEntered += Show;
        void Pick(long index)
        {
            if (index < 0 || index >= names.Count) return;
            box.Text = names[(int)index];
            popup.Hide();
            chosen();
        }
        list.ItemSelected += Pick;
        list.ItemActivated += Pick;
    }
}
