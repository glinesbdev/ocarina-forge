using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>Asks which of the game's items a new one is made from and what it is called, makes it in <c>items/</c> and shows it in the Inspector.</summary>
[Tool]
internal partial class NewItemDialog : ConfirmationDialog
{
    readonly LineEdit _name = new() { Name = "ItemName", PlaceholderText = "Moon Disc" };
    readonly LineEdit _search = new() { Name = "Search", PlaceholderText = "Search the game's items", ClearButtonEnabled = true };
    readonly ItemList _items = new() { Name = "MadeFrom", SizeFlagsVertical = Control.SizeFlags.ExpandFill };
    readonly Label _about = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart };
    DumpFolder? _dump;
    string? _from;

    static string Project => ProjectSettings.GlobalizePath("res://");

    /// <param name="from">The game's item it is made from, when it was chosen already.</param>
    public static void Ask(string? from = null)
    {
        var dialog = new NewItemDialog { _from = from };
        EditorInterface.Singleton.GetBaseControl().AddChild(dialog);
        dialog.PopupCentered(new Vector2I(ForgeUi.Px(460), ForgeUi.Px(480)));
    }

    public override void _Ready()
    {
        if (_name.GetParent() is not null) return;
        Name = "NewItem";
        Title = "New item";
        OkButtonText = "Create";
        var body = new VBoxContainer();
        body.AddThemeConstantOverride("separation", ForgeUi.Px(ForgeUi.Gap));
        body.AddChild(new Label { Text = "Its name in the game" });
        body.AddChild(_name);
        body.AddChild(new Label { Text = "Made from, and used like" });
        body.AddChild(_search);
        body.AddChild(_items);
        body.AddChild(_about);
        AddChild(body);
        RegisterTextEnter(_name);
        _dump = ModFilePanel.Dump(Project);
        List();
        _name.TextChanged += _ => Check();
        _search.TextChanged += _ => List();
        _items.ItemSelected += Choose;
        Confirmed += Make;
        VisibilityChanged += Closed;
        Check();
        _name.GrabFocus();
    }

    void Choose(long index)
    {
        _from = _items.GetItemMetadata((int)index).AsString();
        Check();
    }

    /// <summary>The game's items with the words searched for in their name, or in the name the player reads.</summary>
    void List()
    {
        _items.Clear();
        if (_dump is null) return;
        string[] words = _search.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        // What Link wears is told apart from what he uses, where there is any.
        var worn = Group(GearFacter.Donors(_dump));
        if (worn.Count > 0) Head("Swords, shields and tunics, which Link wears");
        Put(worn);
        var used = Group(OwnItemFacter.Donors(_dump));
        if (worn.Count > 0 && used.Count > 0) Head("Items he uses or has");
        Put(used);

        List<(string Item, string Shown)> Group(IEnumerable<string> items) => [.. items.Select(item => (item, OwnItemFacter.NameOf(_dump, item) is { Length: > 0 } name ? $"{name} ({item})" : item))
            .Where(item => words.All(word => item.Item2.Contains(word, StringComparison.OrdinalIgnoreCase)))];
        void Head(string title)
        {
            int at = _items.AddItem(title, selectable: false);
            _items.SetItemDisabled(at, true);
        }
        void Put(List<(string Item, string Shown)> items)
        {
            foreach (var (item, shown) in items) Row(item, shown);
        }
        void Row(string item, string shown)
        {
            int at = _items.AddItem(shown);
            _items.SetItemMetadata(at, item);
            if (item != _from) return;
            _items.Select(at);
            _items.EnsureCurrentIsVisible();
        }
    }

    void Check()
    {
        bool named = _name.Text.Any(char.IsAsciiLetterOrDigit);
        // (one chosen in the Game Library may be none an item can be made from)
        string? wrong = _dump is null ? "The game dump cannot be read, so the game's items are not known."
            : _from is null ? "Choose the game's item it is made from."
            : OwnItemFacter.Read(_dump, _from).Problem is { } problem ? $"No item can be made from it: {problem}."
            : named ? null : "Give it a name with letters or digits.";
        string? unused = null, square = null;
        if (_dump is not null && _from is not null && OwnItemFacter.Read(_dump, _from) is { Problem: null } facts)
        {
            if (GearFacter.Read(_dump, _from) is { } gear)
                (unused, square) = ($"{gear.Does} {gear.Story}", gear.Kind == GearKind.Tunic ? $"Link puts it on on the Equipment page of the + menu, in the square of the {(OwnItemFacter.NameOf(_dump, _from) is { Length: > 0 } name ? name : _from)}. You can choose the other tunic's square."
                    : "Link puts it on on the Equipment page of the + menu, in a square where the game has nothing for him.");
            else
            {
                unused = OwnItemUse.For(_dump, _from) switch
                {
                    OwnItemUse.Throws => "Link takes it out over his head and throws it. The Inspector has more for him to do with it, at \"When Link uses it\".",
                    OwnItemUse.Yours => "Your mod cannot use it as the game does: what happens when Link uses it is for a script of yours, or for what you choose at \"When Link uses it\" in the Inspector.",
                    _ => facts.CannotBeUsed,
                };
                square = $"It is on your mod's own page of the + menu. {OwnItemFacter.WhenShown(_dump, _from, OwnItemEdits.OwnPage)?.Text}".TrimEnd();
            }
        }
        _about.Text = string.Join("\n", new[]
        {
            wrong ?? $"It is the file {OwnItems.Shown(OwnItems.NewId(Project, _name.Text))}. What is different of it you change in the Inspector.", unused, square,
        }.Where(line => !string.IsNullOrEmpty(line)));
        GetOkButton().Disabled = wrong is not null;
    }

    void Make()
    {
        if (_from is null) return;
        string name = _name.Text.Trim(), id = OwnItems.NewId(Project, name), path = "res://" + OwnItems.Shown(id);
        try
        {
            OwnItems.Set(Project, id, OwnItems.From, _from);
            if (name != OwnItemEdits.Words(id)) OwnItems.Set(Project, id, OwnItems.Name, name);
            // (what he wears is on the game's own page for that)
            bool worn = GearFacter.KindOf(_from) is not null;
            if (!worn) OwnItems.Set(Project, id, OwnItemEdits.BagKey, OwnItemEdits.OwnPage);
            if (!worn && _dump is not null && OwnItemUse.For(_dump, _from) is { Length: > 0 } use) OwnItems.Set(Project, id, OwnItemUse.Key, use);
            OwnItemEvents.Refresh(Project);
            OwnItemGroundMaker.Make(Project, id);
        }
        catch (Exception ex) when (ex is InvalidDataException or InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            EditorInterface.Singleton.GetEditorToaster().PushToast(ex.Message, EditorToaster.Severity.Error);
            return;
        }
        // (its folder is new, so Godot has to look for it)
        EditorInterface.Singleton.GetResourceFilesystem().Scan();
        EditorInterface.Singleton.EditResource(ResourceLoader.Load(path));
    }

    void Closed()
    {
        if (!Visible) QueueFree();
    }
}
