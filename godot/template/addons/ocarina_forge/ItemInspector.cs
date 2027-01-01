using System.Text.Json.Nodes;
using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// The rows of an item of the author's own in the Inspector, when its <c>item.json</c> is selected or opened. What is not set
/// is as the game's item it is made from has it, and is shown so.
/// </summary>
[Tool]
public partial class ItemSettings : FileSettings
{
    const string Item = "Item", Look = "Look", Pictures = "Pictures", Bag = "Link's bag";
    const string InGame = "As in the game", Alone = "A square of its own", Page = "The mod's own page";

    List<string>? _users;

    private protected override IEnumerable<InspectorField> Rows()
    {
        var own = OwnItems.Read(Project, File.Name);
        var notes = new List<string>();
        var edits = OwnItemEdits.Read(Project, File.Name, notes);
        var fields = new List<InspectorField>
        {
            InspectorField.Fixed(Item, "from", "Made from", own.From, "The game's item it is a copy of, and is used like."),
        };
        if (OwnItemExport.Problem(Dump, Project, own) is { } problem)
            fields.Add(Note(Item, "problem", $"It is not in your mod: {problem}.", warning: true));
        var facts = Dump is null ? null : OwnItemFacter.Read(Dump, own.From);

        fields.Add(new InspectorField(Item, "name", "Name", "What the player reads as its name, in every language. Not given one, it is called by its folder's name.")
        {
            Get = () => OwnItemEdits.NameOf(own),
            Set = value => Set("Change name", OwnItems.Name, value.AsString().Trim() is var name && name != OwnItemEdits.Words(own.Id) ? name : null),
            Revert = () => Set("Change name", OwnItems.Name, null),
            Changed = () => own.Name.Length > 0,
        });
        Words("description", "Description", "What the bag says of it. The box around it when Link gets it says it too. Empty: its name.", OwnItemEdits.DescriptionKey, edits.Description, facts?.Description);
        Words("get_message", "When Link gets it", "What is said when Link gets it. Empty: its name.", OwnItemEdits.GetMessageKey, edits.GetMessage, facts?.GetMessage);
        fields.Add(new InspectorField(Item, "icon", "Icon", $"Its picture in Link's bag and on the buttons: a PNG as wide as it is high, copied into {OwnItems.Folder}/{own.Id}. "
            + $"The game's are 341 x 341. Empty: that of {own.From}.")
        {
            Type = Variant.Type.Object, Hint = PropertyHint.ResourceType, HintText = nameof(Texture2D),
            Get = () => edits.Icon.Length > 0 && OwnActorMaker.Picture($"res://{OwnItems.Folder}/{own.Id}/{edits.Icon}") is { } picture ? Variant.From(picture) : default,
            Set = value =>
            {
                string icon = OwnItemEdits.TakeIcon(Project, own.Id, Png(value));
                Set("Change icon", OwnItemEdits.IconKey, icon);
                EditorInterface.Singleton.GetResourceFilesystem().Scan();
            },
            Revert = () => Set("Change icon", OwnItemEdits.IconKey, null),
            Changed = () => edits.Icon.Length > 0,
        });
        if (facts?.Gear is not null) AddDrawn(fields, own);
        if (edits.Icon.Length > 0 && OwnItemEdits.IconProblem(OwnItems.Disk(Project, own.Id, edits.Icon)) is { } wrong)
            fields.Add(Note(Item, "icon_problem", $"{edits.Icon} is left out: {wrong}.", warning: true));
        for (int at = 0; at < notes.Count; at++) fields.Add(Note(Item, $"unread_{at}", notes[at], warning: true));
        AddRefused(fields, Item);
        if (Dump is null || facts is null)
        {
            fields.Add(Note(Item, "dump", "The game dump cannot be read, so its other settings are not shown.", warning: true));
            if (GearFacter.KindOf(own.From) is { } kind and not GearKind.Tunic) AddShape(fields, own, kind, Dump);
        }
        else if (facts.Problem is null)
        {
            if (!facts.Seen) fields.Add(Note(Item, "preview", $"Preview: an item made from {own.From} was not seen in the game yet."));
            if (facts.Gear is not null) AddGear(fields, own, edits, facts, Dump);
            else
            {
                AddUse(fields, own, edits, facts, Dump);
                AddBag(fields, own, edits, facts, Dump);
                AddLook(fields, own, edits, Dump);
            }
        }
        // (every map is gone through for it, so once for as long as it is shown)
        _users ??= [.. OwnItemUsers.Of(Project, own.Id, lying: true).Concat(OwnItemEvents.Named(Project, own.Id)).Distinct()];
        if (_users is { Count: > 0 } users) fields.Add(Note(Item, "users", $"Named by {string.Join(", ", users.Take(8))}{(users.Count > 8 ? $" and {users.Count - 8} more" : "")}."));
        else fields.Add(Note(Item, "nobody", "Nothing gives it yet: choose it in a chest, for what an enemy drops or in a shop, or put one on the ground."));
        AddGround(fields, own);
        return fields;

        // (the game's own texts cannot go in a mod, so they are only shown)
        void Words(string name, string label, string tip, string key, string now, string? game) =>
            fields.Add(new InspectorField(Item, name, label, tip + (string.IsNullOrEmpty(game) ? "" : $"\n{own.From} has: {game}"))
            {
                Hint = PropertyHint.MultilineText,
                Get = () => now,
                Set = value => Set($"Change {name.Replace('_', ' ')}", key, value.AsString().Trim()),
                Revert = () => Set($"Change {name.Replace('_', ' ')}", key, null),
                Changed = () => now.Length > 0,
            });
    }

    void AddBag(List<InspectorField> fields, OwnItem own, OwnItemEdits edits, OwnItemFacts facts, DumpFolder dump)
    {
        string usual = $"With {own.From}";
        var squares = OwnItemFacter.SquaresFor(dump, own.From);
        List<string> At(bool grown, bool young) => [.. squares.Where(item => item != own.From && OwnItemFacter.Square(dump, item) is { } square && square.Grown == grown && square.Young == young)];
        fields.Add(new InspectorField(Bag, "square", "Square", "Where the bag shows it. The mod's own page is one of the + menu, for all the items you put on it.")
        {
            Choices = [("", facts.OwnSquare ? [Page, usual, Alone] : [Page, usual]), ("With another of the game's items", At(true, true)), ("The same, shown to grown-up Link only", At(true, false)),
                ("The same, shown to young Link only", At(false, true))],
            Get = () => edits.Bag switch { OwnItemEdits.OwnPage => Page, OwnItemEdits.OwnSquare => Alone, "" => usual, var other => other },
            Set = value => Set("Change square", OwnItemEdits.BagKey, value.AsString() is var to && to == usual ? null : to == Page ? OwnItemEdits.OwnPage : to == Alone ? OwnItemEdits.OwnSquare : to),
            // (where a new item is: one from before there was such a page is with the item it is made from)
            Revert = () => Set("Change square", OwnItemEdits.BagKey, OwnItemEdits.OwnPage),
            Changed = () => edits.Bag != OwnItemEdits.OwnPage,
        });
        var use = OwnItemUse.Read(Project, own.Id);
        if (edits.Bag == OwnItemEdits.OwnPage) AddPage(fields, facts, use.Any);
        string? with = OwnItemFacter.SharedWith(dump, own.From, edits.Bag);
        var when = OwnItemFacter.WhenShown(dump, own.From, edits.Bag);
        if (edits.Bag is not ("" or OwnItemEdits.OwnSquare or OwnItemEdits.OwnPage) && with != edits.Bag)
            fields.Add(Note(Bag, "no_square", $"It cannot be in the square of {edits.Bag}, so it is in that of {own.From}.", warning: true));
        if (when is var (said, hidden)) fields.Add(Note(Bag, "when_shown", said, warning: hidden));
        if (when is not { Hidden: true } && edits.Bag != OwnItemEdits.OwnPage)
        {
            if (with is null) fields.Add(Note(Bag, "alone", "Link finds it in Quick Select Items, whatever else he has. It is not on the page of the + menu: only an item that shares a square is."));
            else fields.Add(Note(Bag, "shared", $"While Link has {with} too, the square and the button show that one."));
            if (OwnItemExport.Crowded(dump, Project, OwnItemExport.Usable(dump, Project, null)).FirstOrDefault(square => square.Ids.Contains(own.Id)).Ids is { } ids)
                fields.Add(Note(Bag, "crowded", $"{string.Join(", ", ids.Where(id => id != own.Id))} of yours {(ids.Count > 2 ? "are" : "is")} in the same square, which shows one of them at a time."));
        }
        AddPrices(fields, edits, facts);
        // (what he uses in a way of the author's has a number of its own, beside what happens then)
        if (!use.Any && facts.Carry is { } carry)
            fields.Add(Number(Bag, "carry", "How many he can carry", "How many of what goes in it Link can have.", OwnItemEdits.CarryKey, edits.Carry, carry, 1, OwnItemEdits.MostCarry));
        else if (!use.Any && facts.CarriedIn.Length > 0)
            fields.Add(Note(Bag, "carried_in", $"How many Link can carry is said by his {facts.CarriedIn}, and is the same as for {own.From}."));
        AddRefused(fields, Bag);
    }

    void AddPrices(List<InspectorField> fields, OwnItemEdits edits, OwnItemFacts facts)
    {
        fields.Add(Number(Bag, "buy_price", "Price in a shop", "What a shop asks for it, in rupees, unless the shop says another price.", OwnItemEdits.BuyPriceKey, edits.BuyPrice, facts.BuyPrice, 0, OwnItemEdits.MostPrice));
        fields.Add(Number(Bag, "sell_price", "Worth", "What the game's table has as the price Link gets for it.", OwnItemEdits.SellPriceKey, edits.SellPrice, facts.SellPrice, 0, OwnItemEdits.MostPrice));
    }

    /// <summary>A whole number of the item's file, which is the game's until it is set.</summary>
    InspectorField Number(string section, string name, string label, string tip, string key, int? now, int game, int least, int most) => new(section, name, label, tip)
    {
        Type = Variant.Type.Int, Hint = PropertyHint.Range, HintText = $"{least},{most}",
        Get = () => now ?? game,
        Set = value => Set($"Change {label.ToLowerInvariant()}", key, value.AsInt32() is var given && given != game ? given : null),
        Revert = () => Set($"Change {label.ToLowerInvariant()}", key, null),
        Changed = () => now is not null,
    };

    /// <summary>What there is to say of the mod's own page: its name, which is one for all the items on it.</summary>
    void AddPage(List<InspectorField> fields, OwnItemFacts facts, bool chosen)
    {
        string name = "", usual = OwnItemPage.Title("", ExportOptions.ModName(Project));
        try { name = OwnItemPage.NameOf(Project); }
        catch (InvalidDataException e) { fields.Add(Note(Bag, "page_problem", $"{e.Message.TrimEnd('.')}. The page has your mod's name.", warning: true)); }
        void Name(string? to) => ModFileWatch.Step(UndoRedo, "Change page's name", OwnItemPage.Shown, () => OwnItemPage.SetName(Project, to));
        fields.Add(new InspectorField(Bag, "page_name", "Page's name", "What the page's tab says, for all the items on it. Empty: your mod's name.")
        {
            Get = () => name.Length > 0 ? name : usual,
            Set = value => Name(value.AsString().Trim() is var to && to != usual ? to : null),
            Revert = () => Name(null),
            Changed = () => name.Length > 0,
        });
        fields.Add(Note(Bag, "on_page", "It is on this page of the + menu, right after Items, with its picture, its name and what is said of it."
            + (!facts.OwnSquare ? "" : chosen ? " Link chooses it in Quick Select Items, not there." : facts.UsedUp ? " Quick Select Items has it too." : " Hold puts it in Link's hand there, and Quick Select Items has it too.")));
    }

    void AddLook(List<InspectorField> fields, OwnItem own, OwnItemEdits edits, DumpFolder dump)
    {
        var (same, others) = OwnActorFacter.Looks(dump, own.From);
        string usual = $"{InGame} ({own.From})";
        fields.Add(new InspectorField(Look, "looks_like", "Looks like", $"Another of the game's items, with its colours. One whose skeleton lacks a bone {own.From} moves cannot be, "
            + "which is looked up as you choose. The editor waits meanwhile.")
        {
            Choices = [("", [usual]), ("The same shape, other colours", same), ("Another shape", others)],
            Get = () => edits.Look.Model ?? usual,
            Set = value =>
            {
                string? model = value.AsString() == usual ? null : value.AsString();
                if (model is not null && ActorLooks.Fit(dump, own.From, model) is { Fits: false } fit) throw new InvalidOperationException(fit.Lacks(own.From));
                // (Longshot takes another model or pictures, not both)
                Shape(own, model is null ? ActorLook.None : ActorLook.None with { Model = model });
            },
            Revert = () => Shape(own, ActorLook.None),
            Changed = () => edits.Look.Model is not null,
        });
        AddRefused(fields, Look);
        if (edits.Look.Model is not null) return;
        AddPictures(fields, Pictures, own, dump, own.From, edits.Look, (texture, png, fromGame) => Paint(own, texture, png, fromGame), look => KeepLook("Change picture", look));
    }

    /// <summary>The pictures of a model of the game's, each to be replaced by one of the author's.</summary>
    /// <param name="paint">Takes a PNG in place of a texture, and whether it is the game's own to paint over.</param>
    void AddPictures(List<InspectorField> fields, string section, OwnItem own, DumpFolder dump, string actor, ActorLook look, Action<string, string, bool> paint, Action<ActorLook> keep)
    {
        var shown = ActorLooks.TexturesOf(dump, actor).Where(name => ActorLooks.Kind(name) == "colour" || look.Skin.ContainsKey(name)).ToList();
        foreach (string texture in shown)
            fields.Add(new InspectorField(section, ProjectPaths.Safe(texture), texture, $"The picture {texture} of its model. Give it a PNG of yours: it is copied into {OwnItems.Folder}/{own.Id}.")
            {
                Type = Variant.Type.Object, Hint = PropertyHint.ResourceType, HintText = nameof(Texture2D),
                Get = () => (look.Skin.TryGetValue(texture, out var file) ? OwnActorMaker.Picture($"res://{OwnItems.Folder}/{own.Id}/{file}")
                    : OwnActorMaker.GamePicture(texture)) is { } picture ? Variant.From(picture) : default,
                Set = value => paint(texture, Png(value), false),
                Revert = () => keep(look with { Skin = look.Skin.Where(pair => pair.Key != texture).ToDictionary(StringComparer.Ordinal) }),
                Changed = () => look.Skin.ContainsKey(texture),
            });
        if (shown.Where(name => !look.Skin.ContainsKey(name) && OwnActorMaker.GamePicture(name) is not null).ToList() is { Count: > 0 } left)
            fields.Add(new InspectorField(section, "paint_over", "Paint over the game's picture", "Saves the game's picture as a PNG in the item's folder, to paint "
                + "over in a program of yours. It is your game's: a mod with it, even painted over, is not to share, and left unchanged it is left out.")
            {
                Menu = left,
                Press = texture =>
                {
                    string png = OwnActorMaker.SaveGamePicture(texture);
                    try { paint(texture, png, true); }
                    finally { System.IO.File.Delete(png); }
                },
            });
        AddRefused(fields, section);
    }

    static string Png(Variant value) => value.As<Texture2D>()?.ResourcePath is { } path && path.EndsWith(".png", StringComparison.OrdinalIgnoreCase)
        ? ProjectSettings.GlobalizePath(path) : throw new InvalidOperationException("Give it a PNG file of your project.");

    void Paint(OwnItem own, string texture, string png, bool fromGame)
    {
        KeepLook("Change picture", OwnItemEdits.Painted(Project, own.Id, texture, png, fromGame));
        EditorInterface.Singleton.GetResourceFilesystem().Scan();
    }

    void KeepLook(string action, ActorLook look) => Set(action, OwnItemEdits.LookKey, OwnItemEdits.LookNode(look));

    void Set(string action, string key, JsonNode? value) => Keep(action, () => OwnItems.Set(Project, File.Name, key, value));
}
