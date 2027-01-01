using System.Globalization;
using System.Text;
using System.Text.Json;
using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>
/// The author's own items (<see cref="OwnItems"/>) in a mod: each is one of Longshot's <c>item()</c>, a copy of the game's it is
/// made from, with what is different. Every one that can be made is in the mod, used or not: a script can give it by its name.
/// </summary>
public static class OwnItemExport
{
    /// <summary>What an item in Link's bag asks the player for: the game keeps what he has in its save.</summary>
    public const string Permission = "save.flags";

    /// <summary>What a Longshot has that keeps an own item in the bag, and that gives one a square to itself.</summary>
    const string Kept = LongshotNeeds.KeptItems, OwnSquare = "content.item.independentSlot";

    /// <summary>The project's own items that can be made, by their ids. Why another cannot is said, and it is then nowhere in the mod.</summary>
    public static SortedDictionary<string, OwnItem> Usable(DumpFolder dump, string projectDir, ICollection<string>? warnings)
    {
        var usable = new SortedDictionary<string, OwnItem>(StringComparer.Ordinal);
        foreach (var (folder, id) in Misnamed(projectDir))
            warnings?.Add($"Your item in {OwnItems.Folder}/{folder} is left out: a folder's name is its item's id, of letters and digits with a letter first, {OwnIds.Longest} at most. Rename it, to {id} for example.");
        foreach (string id in OwnItems.Ids(projectDir))
            if (Problem(dump, projectDir, id) is { } problem) warnings?.Add($"Your item {id} is left out, wherever you gave it: {problem}.");
            else usable[id] = OwnItems.Read(projectDir, id);
        return usable;
    }

    /// <summary>Why the mod cannot have the item of an id, or null.</summary>
    public static string? Problem(DumpFolder? dump, string projectDir, string id)
    {
        if (!OwnItems.Ids(projectDir).Contains(id)) return $"your project has no item {id}";
        try { return Problem(dump, projectDir, OwnItems.Read(projectDir, id)); }
        catch (InvalidDataException e) { return e.Message.TrimEnd('.'); }
    }

    /// <summary>Why an item cannot be in the mod, or null.</summary>
    public static string? Problem(DumpFolder? dump, string projectDir, OwnItem own)
    {
        // (the ids of one mod are one list, and what is placed in a map is there already)
        bool Taken(IEnumerable<string> ids) => ids.Contains(own.Id, StringComparer.OrdinalIgnoreCase);
        if (Taken(OwnActors.Ids(projectDir))) return $"your actor in {OwnActors.Folder}/{own.Id} has the same name, and a mod can have only one thing of a name. Rename one of the two folders";
        if (Taken(OwnProps.Ids(projectDir))) return $"your object in {OwnProps.Folder}/{own.Id} has the same name, and a mod can have only one thing of a name. Rename one of the two folders";
        return dump is null ? null : OwnItemFacter.Read(dump, own.From).Problem;
    }

    /// <summary>The folders that hold an item's file under a name that is no id, each with an id made of its name.</summary>
    static List<(string Folder, string Id)> Misnamed(string projectDir)
    {
        string root = Path.Combine(projectDir, OwnItems.Folder);
        return !Directory.Exists(root) ? [] : [.. Directory.EnumerateDirectories(root).Select(Path.GetFileName).OfType<string>()
            .Where(name => !OwnIds.Valid(name) && File.Exists(OwnItems.Disk(projectDir, name, OwnItems.File)))
            .Order(StringComparer.Ordinal).Select(name => (name, OwnItems.NewId(projectDir, name)))];
    }

    /// <summary>
    /// The items of the project that share one square of the bag, for each square with more than one, with the game's item it is of.
    /// The square shows one at a time.
    /// </summary>
    public static List<(string With, IReadOnlyList<string> Ids)> Crowded(DumpFolder dump, string projectDir, IReadOnlyDictionary<string, OwnItem> items) =>
        [.. items.Select(item => (Id: item.Key, With: OwnItemFacter.SharedWith(dump, item.Value.From, OwnItemEdits.Read(projectDir, item.Key).Bag)))
            .Where(item => item.With is not null && OwnItemFacter.Square(dump, item.With) is { GamesOnly: false })
            .GroupBy(item => OwnItemFacter.Square(dump, item.With!)!.Place).Where(square => square.Count() > 1)
            .Select(square => (square.First().With!, (IReadOnlyList<string>)[.. square.Select(item => item.Id)]))];

    /// <summary>The content module's declarations, for <see cref="ModOverlay.AddContent"/>.</summary>
    /// <param name="modId">The mod's id in its manifest (<see cref="ModManifest.IdOr"/>).</param>
    /// <param name="files">Gets the items' icons and pictures.</param>
    /// <param name="page">The mod has a page for its items (<see cref="OwnItemPage"/>). Without, those on it are where a Longshot without pages has them.</param>
    public static string Module(DumpFolder dump, string projectDir, string modId, IReadOnlyDictionary<string, OwnItem> items,
        List<(string Path, byte[] Data)> files, List<string> warnings, bool page = true)
    {
        var fromGame = new List<string>();
        var lines = new List<string>();
        foreach (var own in items.Values)
        {
            int had = files.Count;
            try { lines.Add(Declare(own)); }
            // (its file or a picture of it changed since it was read)
            catch (Exception e) when (e is IOException or InvalidDataException or ImportException)
            {
                files.RemoveRange(had, files.Count - had);
                warnings.Add($"Your item {own.Id} is as {own.From}: {e.Message.TrimEnd('.')}.");
                lines.Add($"ownItem({{ id: {Quote(own.Id)}, from: {Quote(own.From)}, name: {Said(OwnItemEdits.NameOf(own))}, slot: {{ with: {Quote(own.From)} }} }});");
            }
        }
        if (fromGame.Count > 0)
            warnings.Add($"{string.Join(", ", fromGame)} began as the game's pictures painted over: do not share this mod.");
        if (lines.Count == 0) return "";
        bool Uses(string name) => lines.Any(line => line.Contains(name + "(", StringComparison.Ordinal));
        return "\n// The author's own items, each a copy of one of the game's. The rest of the mod names them as Longshot does.\n"
            // (under other names: other parts of this module import the same functions)
            + $"import {{ item as ownItem{(Uses("ownItemModel") ? ", modelOf as ownItemModel" : "")} }} from \"longshot/content\";\n"
            + (Uses("ownItemHas") ? "import { has as ownItemHas } from \"longshot\";\n" : "") + "\n"
            + string.Join("\n", lines) + "\n";

        string Declare(OwnItem own)
        {
            string shown = OwnItems.Shown(own.Id), from = own.From;
            var edits = OwnItemEdits.Read(projectDir, own.Id, warnings);
            var facts = OwnItemFacter.Read(dump, from);
            void LeftOut(string what, string why) => warnings.Add($"{shown}: {what} is left out: {why}.");
            var components = new SortedDictionary<string, Dictionary<string, object>>(StringComparer.Ordinal);
            var rows = new SortedDictionary<string, Dictionary<string, object>>(StringComparer.Ordinal);
            var add = new List<string>();
            void Set(SortedDictionary<string, Dictionary<string, object>> groups, string group, string path, object value) =>
                (groups.TryGetValue(group, out var paths) ? paths : groups[group] = new(StringComparer.Ordinal))[path] = value;

            var fields = Texts(projectDir, own, edits, files, LeftOut);

            string? with = OwnItemFacter.SharedWith(dump, from, edits.Bag);
            if (edits.Bag == OwnItemEdits.OwnSquare)
            {
                if (with is not null) LeftOut("its own square in the bag", $"only something Link uses can have one, and {from} is something he only has. It shares {from}'s");
            }
            else if (edits.Bag.Length > 0 && edits.Bag != OwnItemEdits.OwnPage && with != edits.Bag)
                LeftOut("its place in the bag", $"{edits.Bag} is not one of the game's items whose square it can be in. It shares {from}'s");
            // (a Longshot without squares of their own refuses one, and with it the whole module)
            fields.Add(with is not null ? $"slot: {{ with: {Quote(with)} }}"
                : facts.OwnSquare ? $"slot: ownItemHas({Quote(OwnSquare)}) ? {{ id: {Quote(own.Id)} }} : {{ with: {Quote(from)} }}"
                // (one he only has can have no square to itself: the mod's page alone shows it)
                : page ? $"...(ownItemHas({Quote(OwnItemPage.Feature)}) ? {{}} : {{ slot: {{ with: {Quote(from)} }} }})" : $"slot: {{ with: {Quote(from)} }}");

            // What says by name what Link gets would still say the game's item.
            var use = OwnItemUse.Read(projectDir, own.Id, warnings);
            var content = use.Content(facts);
            if (facts.GivesItself)
                if (content is null) Set(components, "PouchContent", "PouchActor", Work(OwnItems.GameName(modId, own)));
                else content["PouchActor"] = Work(OwnItems.GameName(modId, own));
            if (facts.Explained)
                if (content is null) Set(components, "PouchContent", OwnItemFacter.Card, false);
                else content[OwnItemFacter.Card] = false;
            // (a number of its own: seen in the game said in both places, its file and its row of the bag's table)
            if (content is not null) fields.Add($"params: {{ PouchContent: {{ {string.Join(", ", content.Select(pair => $"{pair.Key}: {Value(pair.Value)}"))} }} }}");
            if (OwnItemUse.GradeOf(projectDir, own.Id) is { } grade && LiftableThings.Of(dump, from) is not null) Set(components, "Liftable", "LiftGrade", LiftableThings.Hash(grade));

            var pouch = new List<string>();
            foreach (var (key, value) in use.Row(facts) ?? []) pouch.Add($"{key}: {Value(value)}");
            if (edits.BuyPrice is { } buy) pouch.Add($"BuyingPrice: {buy}");
            if (edits.SellPrice is { } sell) pouch.Add($"SellingPrice: {sell}");
            if (edits.Carry is { } carry)
                if (facts.Carry is null) LeftOut("how many Link can carry", $"{from} is no bag. {(facts.CarriedIn.Length > 0 ? $"Link's own bag says it ({facts.CarriedIn})" : "It is not counted")}");
                else pouch.Add($"AfterExpansionMaxNum: {carry}");
            if (pouch.Count > 0) fields.Add($"pouch: {{ {string.Join(", ", pouch)} }}");

            Look(dump, projectDir, own, edits.Look, "ownItemModel", fields, add, Set, components, rows, files, fromGame, warnings, LeftOut);

            if (components.Count > 0) fields.Add($"components: {Groups(components)}");
            if (add.Count > 0) fields.Add($"add: [{string.Join(", ", add)}]");
            if (rows.Count > 0) fields.Add($"rows: {Groups(rows)}");
            return $"ownItem({{ id: {Quote(own.Id)}, from: {Quote(from)}, {string.Join(", ", fields)} }});";
        }
    }

    /// <summary>What an item says of itself: its name, its texts and its icon.</summary>
    internal static List<string> Texts(string projectDir, OwnItem own, OwnItemEdits edits, List<(string Path, byte[] Data)> files, Action<string, string> leftOut)
    {
        // The game's own texts are not Forge's to put in a mod, and a chest waits for ever for an item without any.
        var fields = new List<string> { $"name: {Said(OwnItemEdits.NameOf(own))}" };
        if (edits.Description.Length > 0) fields.Add($"description: {Said(edits.Description)}");
        if (edits.GetMessage.Length > 0) fields.Add($"getMessage: {Said(edits.GetMessage)}");

        if (edits.Icon.Length > 0)
        {
            string png = OwnItems.Disk(projectDir, own.Id, edits.Icon);
            if (OwnItemEdits.IconProblem(png) is { } problem) leftOut("its icon", $"{OwnItems.Folder}/{own.Id}/{edits.Icon}: {problem}");
            else
            {
                string path = IconPath(own.Id);
                files.Add((path, File.ReadAllBytes(png)));
                string dark = OwnItems.Disk(projectDir, own.Id, ShadowOf(edits.Icon)), shadow = path[..^4] + "_shadow.png";
                if (OwnItemEdits.IconProblem(dark) is not null) fields.Add($"icon: {Quote(path)}");
                else
                {
                    files.Add((shadow, File.ReadAllBytes(dark)));
                    fields.Add($"icon: {{ file: {Quote(path)}, shadow: {Quote(shadow)} }}");
                }
            }
        }
        return fields;
    }

    /// <summary>What an item looks like: another model of the game's, or the author's pictures on its own.</summary>
    /// <param name="modelOf">What the module calls Longshot's <c>modelOf</c>.</param>
    internal static void Look(DumpFolder dump, string projectDir, OwnItem own, ActorLook look, string modelOf, List<string> fields, List<string> add,
        Action<SortedDictionary<string, Dictionary<string, object>>, string, string, object> set, SortedDictionary<string, Dictionary<string, object>> components,
        SortedDictionary<string, Dictionary<string, object>> rows, List<(string Path, byte[] Data)> files, List<string> fromGame, List<string> warnings, Action<string, string> leftOut)
    {
        string shown = OwnItems.Shown(own.Id), from = own.From;
        if (look.Model is { } model)
        {
            var fit = ActorLooks.Fit(dump, from, model);
            if (!fit.Fits) leftOut("its look", fit.Lacks(from).TrimEnd('.'));
            else
            {
                bool same = ActorLooks.SameModel(dump, from, model) && ActorLooks.ModelInfo(dump, model) is not null;
                // (one body in other colours: the other's component says them, as own actors have it)
                if (same) add.Add($"{{ ref: \"ModelInfoRef\", from: {Quote(model)} }}");
                else fields.Add($"model: {modelOf}({Quote(model)})");
                var variation = ActorLooks.Variation(dump, from, model, copy: true);
                foreach (var (group, paths) in same ? [] : variation.Components)
                    foreach (var (path, value) in paths) set(components, group, path, value);
                foreach (var (group, paths) in variation.Rows)
                    foreach (var (path, value) in paths) set(rows, group, path, value);
                if (!same) foreach (string note in variation.Notes) warnings.Add($"{shown}: {note}.");
            }
        }
        else if (look.Skin.Count > 0)
        {
            var skin = ActorLooks.Pictures(dump, from, look, OwnItemEdits.Pictures(projectDir, own.Id), shown, $"{OwnItems.Folder}/{own.Id}", own.Id,
                files, fromGame, warnings);
            if (skin.Count > 0) fields.Add($"skin: {{ {string.Join(", ", skin.Select(item => $"{Quote(item.Texture)}: {Quote(item.File)}"))} }}");
        }
    }

    /// <summary>The picture of an icon's shadow, beside the icon in the item's folder: the game draws it under the icon. Longshot makes one where there is none.</summary>
    public static string ShadowOf(string icon) => Path.GetFileNameWithoutExtension(icon) + "_shadow.png";

    /// <summary>An item's icon in the mod.</summary>
    internal static string IconPath(string id) => $"{OwnItems.Folder}/{id}/icon.png";

    /// <summary>How the game's files name an actor.</summary>
    internal static string Work(string actor) => $"Work/Actor/{actor}.engine__actor__ActorParam.gyml";

    /// <summary>
    /// The manifest asking for what an item in the bag needs, and what that means for the player's saves. An author who left that
    /// for the player to allow has it said instead.
    /// </summary>
    internal static ModManifest Keep(ModManifest manifest, ICollection<string> warnings, IEnumerable<string> permissions, string what)
    {
        var needed = permissions.ToList();
        if (manifest.OwnRead?.OptionalPermissions.Intersect(needed).ToList() is { Count: > 0 } optional)
        {
            warnings.Add($"{what} will not go in Link's bag: your own {OwnManifest.Shown} has {string.Join(", ", optional)} in optionalPermissions, and this needs it in permissions.");
            return manifest with { ForgePermissions = [.. (manifest.ForgePermissions ?? []).Concat(needed.Except(optional)).Distinct()] };
        }
        warnings.Add($"{what} is kept with the save. For this the mod changes what the game saves, so Longshot keeps the saves made with this mod "
            + "in a folder of their own: the game starts without the saves made before, and has them again without the mod. "
            + $"It needs a Longshot that has {Kept}, and the mod says so: an older one, 4.3.1 for example, whose bag does not take it, keeps the mod off.");
        return manifest with
        {
            ForgePermissions = [.. (manifest.ForgePermissions ?? []).Concat(needed).Distinct()],
            Requires = [.. (manifest.Requires ?? []).Append(Kept).Distinct()],
        };
    }

    internal static string Groups(SortedDictionary<string, Dictionary<string, object>> groups) => "{ " + string.Join(", ", groups.Select(group =>
        $"{group.Key}: {{ {string.Join(", ", group.Value.OrderBy(pair => pair.Key, StringComparer.Ordinal).Select(pair => $"{Quote(pair.Key)}: {Value(pair.Value)}"))} }}")) + " }";

    internal static string Value(object value) => value is double number ? number.ToString("R", CultureInfo.InvariantCulture) : JsonSerializer.Serialize(value);

    internal static string Quote(string text) => JsonSerializer.Serialize(text);

    /// <summary>
    /// A text the player reads, as Longshot takes one: what is in braces is a control tag, so a brace is written twice, and a
    /// control character other than a new line is refused, with the whole module.
    /// </summary>
    internal static string Said(string text) =>
        Quote(OwnEvents.Literal(string.Concat(text.ReplaceLineEndings("\n").Select(c => char.IsControl(c) && c != '\n' ? ' ' : c))));
}

/// <summary>The part of an export the own items are.</summary>
sealed class OwnItemPart : IModPart
{
    public string NeedsContentAs => $"Your own items ({OwnItems.Folder})";
    public bool Any(string projectDir) => OwnItems.Ids(projectDir).Count > 0;

    // (why one of them is not in the mod is said when the maps are gone through, which leaves out what holds it)
    public void Add(ModBuild mod)
    {
        var items = OwnItemExport.Usable(mod.Dump, mod.ProjectDir, null);
        if (items.Count == 0) return;
        var gear = items.Where(item => OwnItemFacter.Read(mod.Dump, item.Value.From).Gear is not null).ToDictionary(item => item.Key, item => item.Value);
        mod.Manifest = OwnGearExport.Add(mod, gear);
        string whose = items.Count == 1 ? $"Your item {items.Keys.First()}" : "What Link has of your items";
        // (what is not on the Equipment page is in the bag)
        foreach (string id in gear.Keys) items.Remove(id);
        string? noPage = OwnItemPage.WhyNot(mod), noUse = OwnItemUseScript.WhyNot(mod), noCards = OwnItemCards.WhyNot(mod);
        if (items.Count > 0) mod.Manifest = ModOverlay.AddContent(mod.Files, mod.Manifest,
            OwnItemExport.Module(mod.Dump, mod.ProjectDir, mod.Manifest.IdOr(mod.Id), items, mod.Files, mod.Warnings, page: noPage is null));
        mod.Manifest = OwnItemExport.Keep(mod.Manifest, mod.Warnings, [OwnItemExport.Permission, .. gear.Count > 0 ? new[] { OwnGearExport.Permission } : []], whose);
        if (items.Count == 0) return;
        if (items.Values.Where(own => !OwnItemFacter.Read(mod.Dump, own.From).Seen).Select(own => own.Id).ToList() is { Count: > 0 } unseen)
            mod.Warnings.Add($"Preview: {string.Join(", ", unseen)}: no item made from the same one of the game's was seen in the game yet.");
        foreach (var own in items.Values)
            if (OwnItemFacter.Read(mod.Dump, own.From).CannotBeUsed is { } why && !OwnItemUse.Read(mod.ProjectDir, own.Id).Any) mod.Warnings.Add($"{own.Id}: {why}");
        var bags = items.ToDictionary(item => item.Key, item => (item.Value.From, OwnItemEdits.Read(mod.ProjectDir, item.Key).Bag));
        foreach (var (id, (from, bag)) in bags)
            if (OwnItemFacter.WhenShown(mod.Dump, from, bag) is (var hidden, true)) mod.Warnings.Add($"{id}: {hidden}");
        foreach (var (with, ids) in OwnItemExport.Crowded(mod.Dump, mod.ProjectDir, items))
            mod.Warnings.Add($"{string.Join(", ", ids)} are all in the square of {with}: Link's bag shows one of them at a time.");
        if (bags.Where(item => item.Value.Bag == OwnItemEdits.OwnSquare && OwnItemFacter.SharedWith(mod.Dump, item.Value.From, item.Value.Bag) is null)
            .Select(item => item.Key).ToList() is { Count: > 0 } alone)
            mod.Warnings.Add($"{string.Join(", ", alone)}: an item with a square of its own is in the game's Quick Select Items, and not on the page of the + menu.");
        OwnItemPage.Add(mod, items, noPage);
        OwnItemUseScript.Add(mod, items, noUse);
        OwnItemCards.Add(mod, items, noCards);
    }
}
