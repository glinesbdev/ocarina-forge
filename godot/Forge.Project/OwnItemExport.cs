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
    const string Kept = "content.patch.flagItem", OwnSquare = "content.item.independentSlot";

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

    /// <summary>The content module's declarations, for <see cref="ModOverlay.AddContent"/>.</summary>
    /// <param name="modId">The mod's id in its manifest (<see cref="ModManifest.IdOr"/>).</param>
    /// <param name="files">Gets the items' icons and pictures.</param>
    public static string Module(DumpFolder dump, string projectDir, string modId, IReadOnlyDictionary<string, OwnItem> items,
        List<(string Path, byte[] Data)> files, List<string> warnings)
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

            // The game's own texts are not Forge's to put in a mod, and a chest waits for ever for an item without any.
            var fields = new List<string> { $"name: {Said(OwnItemEdits.NameOf(own))}" };
            if (edits.Description.Length > 0) fields.Add($"description: {Said(edits.Description)}");
            if (edits.GetMessage.Length > 0) fields.Add($"getMessage: {Said(edits.GetMessage)}");

            if (edits.Icon.Length > 0)
            {
                string png = OwnItems.Disk(projectDir, own.Id, edits.Icon);
                if (OwnItemEdits.IconProblem(png) is { } problem) LeftOut("its icon", $"{OwnItems.Folder}/{own.Id}/{edits.Icon}: {problem}");
                else
                {
                    string path = $"{OwnItems.Folder}/{own.Id}/icon.png";
                    files.Add((path, File.ReadAllBytes(png)));
                    fields.Add($"icon: {Quote(path)}");
                }
            }

            string with = from;
            bool alone = edits.Bag == OwnItemEdits.OwnSquare;
            if (alone && !facts.OwnSquare)
            {
                LeftOut("its own square in the bag", $"only something Link uses can have one, and {from} is something he only has. It shares {from}'s");
                alone = false;
            }
            else if (!alone && edits.Bag.Length > 0)
                if (OwnItemFacter.SquaresFor(dump, from).Contains(edits.Bag)) with = edits.Bag;
                else LeftOut("its place in the bag", $"{edits.Bag} is not one of the game's items whose square it can be in. It shares {from}'s");
            // (a Longshot without squares of their own refuses one, and with it the whole module)
            fields.Add(alone ? $"slot: ownItemHas({Quote(OwnSquare)}) ? {{ id: {Quote(own.Id)} }} : {{ with: {Quote(from)} }}" : $"slot: {{ with: {Quote(with)} }}");

            // What says by name what Link gets would still say the game's item.
            if (facts.GivesItself) Set(components, "PouchContent", "PouchActor", Work(OwnItems.GameName(modId, own)));

            var pouch = new List<string>();
            if (edits.BuyPrice is { } buy) pouch.Add($"BuyingPrice: {buy}");
            if (edits.SellPrice is { } sell) pouch.Add($"SellingPrice: {sell}");
            if (edits.Carry is { } carry)
                if (facts.Carry is null) LeftOut("how many Link can carry", $"{from} is no bag. {(facts.CarriedIn.Length > 0 ? $"Link's own bag says it ({facts.CarriedIn})" : "It is not counted")}");
                else pouch.Add($"AfterExpansionMaxNum: {carry}");
            if (pouch.Count > 0) fields.Add($"pouch: {{ {string.Join(", ", pouch)} }}");

            if (edits.Look.Model is { } model)
            {
                var fit = ActorLooks.Fit(dump, from, model);
                if (!fit.Fits) LeftOut("its look", fit.Lacks(from).TrimEnd('.'));
                else
                {
                    bool same = ActorLooks.SameModel(dump, from, model) && ActorLooks.ModelInfo(dump, model) is not null;
                    // (one body in other colours: the other's component says them, as own actors have it)
                    if (same) add.Add($"{{ ref: \"ModelInfoRef\", from: {Quote(model)} }}");
                    else fields.Add($"model: ownItemModel({Quote(model)})");
                    var variation = ActorLooks.Variation(dump, from, model, copy: true);
                    foreach (var (group, paths) in same ? [] : variation.Components)
                        foreach (var (path, value) in paths) Set(components, group, path, value);
                    foreach (var (group, paths) in variation.Rows)
                        foreach (var (path, value) in paths) Set(rows, group, path, value);
                    if (!same) foreach (string note in variation.Notes) warnings.Add($"{shown}: {note}.");
                }
            }
            else if (edits.Look.Skin.Count > 0)
            {
                var skin = ActorLooks.Pictures(dump, from, edits.Look, OwnItemEdits.Pictures(projectDir, own.Id), shown, $"{OwnItems.Folder}/{own.Id}", own.Id,
                    files, fromGame, warnings);
                if (skin.Count > 0) fields.Add($"skin: {{ {string.Join(", ", skin.Select(item => $"{Quote(item.Texture)}: {Quote(item.File)}"))} }}");
            }

            if (components.Count > 0) fields.Add($"components: {Groups(components)}");
            if (add.Count > 0) fields.Add($"add: [{string.Join(", ", add)}]");
            if (rows.Count > 0) fields.Add($"rows: {Groups(rows)}");
            return $"ownItem({{ id: {Quote(own.Id)}, from: {Quote(from)}, {string.Join(", ", fields)} }});";
        }
    }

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
            needed = [.. needed.Except(optional)];
        }
        else warnings.Add($"{what} is kept with the save. For this the mod changes what the game saves, so Longshot keeps the saves made with this mod "
            + "in a folder of their own: the game starts without the saves made before, and has them again without the mod. "
            + $"It needs a Longshot that has {Kept}: with an older one, 4.3.1 for example, Link's bag does not take it.");
        return manifest with { ForgePermissions = [.. (manifest.ForgePermissions ?? []).Concat(needed).Distinct()] };
    }

    internal static string Groups(SortedDictionary<string, Dictionary<string, object>> groups) => "{ " + string.Join(", ", groups.Select(group =>
        $"{group.Key}: {{ {string.Join(", ", group.Value.OrderBy(pair => pair.Key, StringComparer.Ordinal).Select(pair => $"{Quote(pair.Key)}: {Value(pair.Value)}"))} }}")) + " }";

    static string Value(object value) => value is double number ? number.ToString("R", CultureInfo.InvariantCulture) : JsonSerializer.Serialize(value);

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
        mod.Manifest = ModOverlay.AddContent(mod.Files, mod.Manifest,
            OwnItemExport.Module(mod.Dump, mod.ProjectDir, mod.Manifest.IdOr(mod.Id), items, mod.Files, mod.Warnings));
        mod.Manifest = OwnItemExport.Keep(mod.Manifest, mod.Warnings, [OwnItemExport.Permission], items.Count == 1 ? $"Your item {items.Keys.First()}" : "What Link has of your items");
        if (items.Values.Where(own => !OwnItemFacter.Read(mod.Dump, own.From).Seen).Select(own => own.Id).ToList() is { Count: > 0 } unseen)
            mod.Warnings.Add($"Preview: {string.Join(", ", unseen)}: only an item made from Item_Boomerang was seen to work in the game so far.");
        foreach (var own in items.Values)
            if (OwnItemFacter.Read(mod.Dump, own.From).CannotBeUsed is { } why) mod.Warnings.Add($"{own.Id}: {why}");
        if (items.Keys.Where(id => OwnItemEdits.Read(mod.ProjectDir, id).Bag == OwnItemEdits.OwnSquare
                && OwnItemFacter.Read(mod.Dump, items[id].From).OwnSquare).ToList() is { Count: > 0 } alone)
            mod.Warnings.Add($"{string.Join(", ", alone)}: an item with a square of its own is in the game's Quick Select Items, and not on the page of the + menu.");
    }
}
