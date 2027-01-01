using System.Text;
using OcarinaForge.Import;
using static OcarinaForge.Project.LongshotPackage;

namespace OcarinaForge.Project;

/// <summary>
/// An item only chests hold in the game, made something that lies on the ground and is picked up: the game's own
/// pickup of it where it has one (<c>Obj_Rupee_Red</c> for <c>TBox_Rupee_Red</c>), else a copy of the fire arrow's
/// pickup that gives the item (<see cref="GroundPickups"/>).
/// </summary>
/// <param name="Item">The value a chest holds, such as <c>Item_Range_Bow</c>.</param>
/// <param name="Gyaml">The actor dropped in its place: the game's pickup, or the copy's game name.</param>
/// <param name="Id">The copy's id in Forge's content module, or null for the game's own pickup.</param>
/// <param name="Name">The actor whose pack holds the item's name (<c>ActorNameRef</c>) for the copy to take, or null
/// to keep the fire arrow's.</param>
/// <param name="Table">The actor whose pack holds the item's parameter table (<c>GameParameterTableRef</c>), or null for
/// none.</param>
/// <param name="Animation">The actor whose pack holds the item's animations (<c>AnimationRef</c>), or null to keep the
/// fire arrow's.</param>
/// <param name="Gives">What the copy puts in the pouch, or null for the item itself: the item's name in the game's actor
/// table (<c>ActorInfo</c>'s <c>ActorName</c>), <c>Weapon_Range_Bow</c> for <c>Item_Range_Bow</c>.</param>
/// <param name="PouchRow">The copy's row in the pouch's table (<c>PouchActorInfo</c>), as an <c>item()</c> declares it:
/// the values of what it gives, or null when the dump has no row for it (an <c>actor()</c>, with none).</param>
/// <param name="Model">The actor whose model the copy has, or null for the item's: an item of the author's own is none of the
/// game's (<see cref="OwnItemDrops"/>).</param>
/// <param name="Again">It is dropped again after it was picked up, as what Link has many of is.</param>
public sealed record GroundPickup(string Item, string Gyaml, string? Id = null, string? Name = null,
    string? Table = null, string? Animation = null, string? Gives = null,
    IReadOnlyDictionary<string, object?>? PouchRow = null, string? Model = null, bool Again = false)
{
    /// <summary>What its own file says of the bag beside what it gives, for an item of the author's with a number of its own (<see cref="OwnItemUse"/>).</summary>
    public IReadOnlyDictionary<string, object>? Content { get; init; }

    /// <summary>The name and what is said when Link gets it, for one that gives several at once. Null: those of what it gives.</summary>
    public (string Name, string GetMessage)? Says { get; init; }

    /// <summary>The model of a sword or a shield with a shape of the author's own, as the content module makes it, with the files that takes. Null for one of the game's models.</summary>
    public GearBody? Shape { get; init; }

    /// <summary>The author's colours and pictures on a tunic of their own, and the first copy they go on: Longshot paints only the model a thing has already.</summary>
    public (GearCloth Cloth, string Base, string BaseName)? Painted { get; init; }

    /// <summary>The actor the pickup gives: <see cref="Gives"/>, else the item.</summary>
    public string Pouch => Gives ?? Item;

    /// <summary>Whether it is a copy that is dropped only until it is picked up, which a switch in the save keeps.</summary>
    public bool Once => Id is not null && !Again;
}

/// <summary>
/// Items only chests give, dropped by a pot, a plant, a rock or an enemy (<c>Drop__DropActor</c>). Dropped as they
/// are, they lie on the ground and cannot be picked up (a bow dropped by an enemy, the owner's run, 2026-12-17): an
/// <c>Item_</c> actor is a pouch actor with no pickup behaviour. The export puts a pickup in their place.
/// </summary>
/// <remarks>
/// A pickup names what it gives in its pack, never in its placement (<c>PouchContentParam.PouchActor</c>), so one for an
/// item the game has none for is a new actor: Longshot's <c>actor()</c> copy of <c>Obj_Arrow_Fire</c>, the fire arrow's
/// pickup, which has no behaviour of its own and gives <c>Item_Arrow_Fire</c> with the game's "Link holds it up" scene.
/// The copy names the item instead, with the item's model, animations and parameter table (docs/formats/ground-pickups.md, "Ground
/// pickups").
/// </remarks>
public static class GroundPickups
{
    /// <summary>The game's pickup every copy is made from.</summary>
    public const string Template = "Obj_Arrow_Fire";

    /// <summary>Whether a value is one only chests hand over: an item (<c>Item_</c>) or a chest's goods (<c>TBox_</c>).</summary>
    public static bool ChestOnly(string value) => value.StartsWith("Item_", StringComparison.Ordinal)
        || value.StartsWith("TBox_", StringComparison.OrdinalIgnoreCase);

    /// <summary>A mod's word, as Longshot names what it adds: <c>M</c> and the FNV-1a 32 of its id, lower-case hex.</summary>
    public static string Word(string modId)
    {
        uint hash = 2166136261;
        foreach (byte b in Encoding.UTF8.GetBytes(modId)) hash = (hash ^ b) * 16777619;
        return $"M{hash:x8}";
    }

    /// <summary>
    /// The copy's id: the item's name without its underscores (<c>ItemRangeBow</c>), or, past Longshot's 24 characters,
    /// its first 16 and 8 hex digits of its name's hash.
    /// </summary>
    public static string Id(string item)
    {
        string id = new([.. item.Where(char.IsAsciiLetterOrDigit)]);
        if (id.Length == 0 || !char.IsAsciiLetter(id[0])) id = "P" + id;
        return id.Length <= 24 ? id : id[..16] + Word(item)[1..];
    }

    /// <summary>The ground pickup for a value only chests hold, or null when the dump has no actor of that name.</summary>
    /// <param name="names">Each actor's name in the game's actor table (<see cref="ActorNames"/>), read when null.</param>
    /// <param name="pouchRows">The pouch's table by actor (<see cref="PouchRows"/>), read when null.</param>
    public static GroundPickup? For(DumpFolder dump, string modId, string item,
        IReadOnlyDictionary<string, string>? names = null,
        IReadOnlyDictionary<string, Dictionary<string, object?>>? pouchRows = null)
    {
        if (!ChestOnly(item) || Pack(dump, item) is not { } pack) return null;
        // The game's own pickup of it, named as the item without its first part: Obj_Rupee_Red, Obj_Dungeon_SmallKey.
        string own = "Obj_" + item[(item.IndexOf('_') + 1)..];
        if (Pack(dump, own) is not null) return new GroundPickup(item, own);
        var template = Pack(dump, Template);
        string id = Id(item);
        string? gives = (names ?? ActorNames(dump)).GetValueOrDefault(item) is { Length: > 0 } name && name != item
            ? name : null;
        pouchRows ??= PouchRows(dump);
        return new GroundPickup(item, $"Obj_{Word(modId)}_{id}", id, Donor(dump, template, item, pack, NameRef),
            Donor(dump, template, item, pack, TableRef), Donor(dump, template, item, pack, AnimationRef), gives,
            Row(pouchRows.GetValueOrDefault(gives ?? item), pouchRows.GetValueOrDefault(Template)));
    }

    /// <summary>
    /// The copy's pouch row: the values of what it gives, and, for each key of the fire arrow's row that it lacks, the
    /// value a row without it has (<c>None</c>, <c>Empty</c>, false, 0, ""). An <c>item()</c> copy's row starts as the
    /// fire arrow's, and Longshot sets keys but never takes one out: left alone, the bow's pickup would keep the fire
    /// arrow's <c>ExpansionAvility: MPMaxUP</c> and <c>MPMax: 24</c>. Null when the table has no row for what it gives.
    /// </summary>
    public static Dictionary<string, object?>? Row(IReadOnlyDictionary<string, object?>? gives,
        IReadOnlyDictionary<string, object?>? template)
    {
        if (gives is null) return null;
        var row = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var (key, value) in gives)
            if (key != "__RowId" && Plain(value)) row[key] = value;
        foreach (var (key, value) in template ?? new Dictionary<string, object?>())
            if (key != "__RowId" && !gives.ContainsKey(key) && Neutral(key, value) is { } neutral) row[key] = neutral;
        return row;

        static bool Plain(object? value) => value is string or bool or int or uint or long or float or double;

        static object? Neutral(string key, object? value) => value switch
        {
            bool => false,
            int => 0,
            uint => 0u,
            long => 0L,
            float => 0f,
            double => 0d,
            string text when text.StartsWith("Work/", StringComparison.Ordinal) => "",
            string when key == "AssignableItem" => "Empty",
            string => "None",
            _ => null,
        };
    }

    /// <summary>The pouch's table (<c>RSDB/PouchActorInfo</c>) by actor; empty when the dump has none.</summary>
    public static Dictionary<string, Dictionary<string, object?>> PouchRows(DumpFolder dump)
    {
        var rows = new Dictionary<string, Dictionary<string, object?>>(StringComparer.Ordinal);
        foreach (var row in Table(dump, "PouchActorInfo"))
            if (row.GetValueOrDefault("__RowId") is string id) rows[id] = row;
        return rows;
    }

    // A table of RSDB/ by its name, its rows; none when the dump has no such table or cannot read it.
    static List<Dictionary<string, object?>> Table(DumpFolder dump, string table)
    {
        string rsdb = Path.Combine(dump.Romfs, "RSDB");
        string? file = Directory.Exists(rsdb)
            ? Directory.EnumerateFiles(rsdb, $"{table}.Product.*.rstbl.byml*").Order(StringComparer.Ordinal).FirstOrDefault()
            : null;
        if (file is null) return [];
        try
        {
            return dump.ReadByml(Path.GetRelativePath(dump.Romfs, file).Replace('\\', '/')) is List<object?> rows
                ? [.. rows.OfType<Dictionary<string, object?>>()] : [];
        }
        catch (ImportException)
        {
            return [];
        }
    }

    /// <summary>
    /// Each actor's name in the game's actor table (<c>RSDB/ActorInfo</c>, <c>ActorName</c>), where it differs from the
    /// actor's own: the actor the pouch keeps. A chest's <c>Item_Range_Bow</c> is the pouch's <c>Weapon_Range_Bow</c>,
    /// and the game's pickups give that one (<c>Obj_Shield_Deku</c> gives <c>Weapon_Shield_Deku</c>) and are named as
    /// it in the table. Empty when the dump has no table.
    /// </summary>
    public static Dictionary<string, string> ActorNames(DumpFolder dump)
    {
        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var row in Table(dump, "ActorInfo"))
            if (row.GetValueOrDefault("__RowId") is string id && row.GetValueOrDefault("ActorName") is string name
                && name.Length > 0 && name != id)
                names[id] = name;
        return names;
    }

    public const string NameRef = "ActorNameRef";
    public const string TableRef = "GameParameterTableRef";
    // The fire arrow's animations move its model's bone Effect_0, which the bow's model lacks: Longshot left the copy
    // out ("its model is not Obj_Arrow_Fire's skeleton", the owner's run, 2026-12-17). The item's own animations are
    // made for its model.
    public const string AnimationRef = "AnimationRef";

    /// <summary>
    /// The actor Longshot can copy an item's component from: one whose pack holds the file the item's reference names,
    /// as a copy's <c>add</c> needs (else Longshot makes no pack: "is not in the pack it is copied from"). The item's
    /// own pack, else the actor the file is named for: <c>Item_Range_Bow</c>'s name is
    /// <c>ActorSystem/ActorName/Weapon_Range_Bow…</c>, which only <c>Weapon_Range_Bow</c>'s pack holds. Null when
    /// the item has no such component or no pack holds its file.
    /// </summary>
    public static string? Donor(DumpFolder dump, SarcArchive? template, string item, SarcArchive pack, string reference)
    {
        if (!ActorBehaviour.Components(pack, item).TryGetValue(reference, out var file)) return null;
        string member = ActorBehaviour.Member(file);
        string named = member[(member.LastIndexOf('/') + 1)..];
        if (named.Contains('.')) named = named[..named.IndexOf('.')];
        foreach (string donor in named == item ? [item] : (string[])[item, named])
        {
            var holds = donor == item ? pack : Pack(dump, donor);
            // The donor's reference must name the same file, and the file must be in its pack or the fire arrow's
            // (Longshot copies only what the new pack lacks).
            if (holds is null || !ActorBehaviour.Components(holds, donor).TryGetValue(reference, out var its)
                || ActorBehaviour.Member(its) != member) continue;
            if (holds.TryRead(member, out _) || (template?.TryRead(member, out _) ?? false)) return donor;
        }
        return null;
    }

    internal static SarcArchive? Pack(DumpFolder dump, string gyaml)
    {
        string path = $"Pack/Actor/{gyaml}.pack.zs";
        if (gyaml.Contains('/') || gyaml.Contains('\\')) return null;
        if (dump.Exists(path)) return new SarcArchive(dump.Read(path));
        return dump.Exists(path[..^3]) ? new SarcArchive(dump.Read(path[..^3])) : null;
    }

    /// <summary>
    /// Puts a pickup in place of each value only chests hold that an actor other than a chest drops, in the mod's new
    /// placements and its changes of the game's. Returns the pickups used.
    /// </summary>
    /// <param name="canCopy">Whether the mod can hold Forge's content module, which a copy needs.</param>
    /// <param name="why">Why it cannot, for the warning.</param>
    /// <param name="room">How many copies the author's own manifest has save flags left for, and what to say of more. Null for no limit.</param>
    /// <param name="own">The author's own items, which a map names as <c>:MoonDisc</c>. What a chest holds is left for <see cref="OwnItemDrops.Rename"/>.</param>
    public static List<GroundPickup> Replace(DumpFolder dump, string modId,
        Dictionary<string, List<PlacementAddition>> additions, IReadOnlyDictionary<string, BankChanges> banks,
        bool canCopy, string why, List<string> warnings, (int Most, string Why)? room = null, OwnItemDrops? own = null)
    {
        var used = new Dictionary<string, GroundPickup?>(StringComparer.Ordinal);
        Dictionary<string, string>? names = null;
        Dictionary<string, Dictionary<string, object?>>? pouchRows = null;
        foreach (var (bank, placed) in additions)
            for (int i = 0; i < placed.Count; i++)
                if (placed[i].Parameters is { } parameters && New(bank, placed[i].Gyaml, parameters) is { } changed)
                    placed[i] = placed[i] with { Parameters = changed };
        foreach (var (bank, changes) in banks)
        {
            Dictionary<ulong, string>? kinds = null;
            for (int i = 0; i < changes.Values.Count; i++)
            {
                var edit = changes.Values[i];
                if (edit.Change == ValueChange.Remove) continue;
                bool whole = edit.Path == PlacementParameters.Key && edit.Value is IReadOnlyDictionary<string, object?>;
                if (!whole && !(edit.Path == $"{PlacementParameters.Key}/{DropContents.Actor}"
                        && edit.Value is string value && Handed(value))) continue;
                kinds ??= Kinds(dump, bank);
                string gyaml = kinds.GetValueOrDefault(edit.Hash, "");
                if (whole)
                {
                    if (New(bank, gyaml, (IReadOnlyDictionary<string, object?>)edit.Value!) is { } changed)
                        changes.Values[i] = edit with { Value = changed };
                }
                else if (Pickup(bank, gyaml, (string)edit.Value!) is { } pickup)
                    changes.Values[i] = edit with { Value = pickup };
            }
        }
        foreach (var (actor, item) in own?.ByActors ?? []) Pickup($"{OwnActors.Folder}/{actor}/{OwnActors.File}", actor, item);
        // (what lies in a map is kept taken by its placement, not by the drop's switch)
        foreach (string id in own?.Lying.Values.Distinct() ?? [])
            if (!used.ContainsKey(OwnItems.Named(id)) && own!.Pickup(OwnItems.Named(id)) is { } lies) used[OwnItems.Named(id)] = lies with { Again = true };
        return [.. used.Values.OfType<GroundPickup>().DistinctBy(pickup => pickup.Item).OrderBy(pickup => pickup.Item,
            StringComparer.Ordinal)];

        Dictionary<string, object?>? New(string bank, string gyaml, IReadOnlyDictionary<string, object?> parameters)
        {
            if (parameters.GetValueOrDefault(DropContents.Actor) is not string value || !Handed(value)
                || Pickup(bank, gyaml, value) is not { } pickup) return null;
            return new Dictionary<string, object?>(parameters, StringComparer.Ordinal) { [DropContents.Actor] = pickup };
        }

        // The actor a dropper drops in place of a value, or null to leave it.
        string? Pickup(string bank, string gyaml, string value)
        {
            if (gyaml.Length == 0 || DropContents.IsChest(gyaml)) return null;
            if (OwnItems.IdOf(value) is not null) return Own(bank, gyaml, value);
            if (!used.TryGetValue(value, out var pickup))
            {
                names ??= ActorNames(dump);
                pouchRows ??= PouchRows(dump);
                used[value] = pickup = For(dump, modId, value, names, pouchRows);
                if (pickup is null)
                    warnings.Add($"{bank}: the game has no actor {value}, so nothing can be picked up where "
                        + $"{gyaml} drops it.");
                // (each copy has a switch of its own kept with the save)
                else if (pickup.Id is not null && canCopy && room is { } left && used.Values.Count(had => had?.Once == true) > left.Most)
                {
                    warnings.Add($"{bank}: {gyaml} drops {value}, which only chests give in the game. A pickup of it needs a save "
                        + $"flag, and {left.Why}, so it lies on the ground and cannot be picked up.");
                    used[value] = pickup = null;
                }
                else if (pickup.Id is not null && !canCopy)
                {
                    warnings.Add($"{bank}: {gyaml} drops {value}, which only chests give in the game. A pickup of it "
                        + $"needs Forge's content module, and {why}, so it lies on the ground and cannot be picked up.");
                    used[value] = pickup = null;
                }
            }
            return pickup?.Gyaml;
        }

        // The pickup of one of the author's own items. Without a switch in the save it is only dropped again.
        string? Own(string bank, string gyaml, string value)
        {
            if (used.TryGetValue(value, out var pickup) || own?.Pickup(value) is not { } made) return pickup?.Gyaml;
            used[value] = made;
            string? always = !made.Once ? null : !canCopy ? why : room is { } left && used.Values.Count(had => had?.Once == true) > left.Most ? left.Why : null;
            if (always is not null)
            {
                warnings.Add($"{bank}: {gyaml} drops your item {value[1..]} again each time, also when Link has it: that he took it is kept by a save flag, and {always}.");
                used[value] = made with { Again = true };
            }
            return made.Gyaml;
        }

        // What only a chest hands over as it is: an item of the game's, or one of the author's own.
        static bool Handed(string value) => ChestOnly(value) || OwnItems.IdOf(value) is not null;
    }

    // Each placement of a map's file by its hash, with its actor.
    static Dictionary<ulong, string> Kinds(DumpFolder dump, string bank)
    {
        var kinds = new Dictionary<ulong, string>();
        try
        {
            foreach (var placement in ActorList.Read(dump.ReadByml(bank), bank)) kinds.TryAdd(placement.Hash, placement.Gyaml);
        }
        catch (ImportException)
        {
            // A map's file the dump cannot read leaves its drops as they are.
        }
        return kinds;
    }

    /// <summary>The content module's declarations of the copies, for <see cref="ModOverlay.AddContent"/>.</summary>
    public static string Module(IEnumerable<GroundPickup> pickups)
    {
        var copies = pickups.Where(pickup => pickup.Id is not null).ToList();
        if (copies.Count == 0) return "";
        var module = new StringBuilder()
            .Append("\n// Items only chests give in the game, dropped by other actors: a copy of the fire arrow's pickup\n")
            .Append($"// ({Template}) for each, which gives the item, with its model, animations and parameter table.\n")
            .Append($"import {{ actor, item, modelOf{(copies.Any(pickup => pickup.Shape is not null) ? $", model as {GearBody.Word}" : "")} }} from \"longshot/content\";\n\n");
        foreach (var pickup in copies)
        {
            // An item(), with a row in the pouch's table as each of the game's pickups has: an actor() copy has none,
            // and the bow's gave nothing (the owner's run, 2026-12-17: the Insert menu's inv_bow stayed 0).
            if (pickup.Painted is { } first) module.Append($"item({{ id: \"{first.Base}\", from: \"{Template}\", model: modelOf(\"{pickup.Model ?? pickup.Item}\") }});\n");
            module.Append($"{(pickup.PouchRow is null ? "actor" : "item")}({{\n  id: \"{pickup.Id}\",\n  from: \"{pickup.Painted?.BaseName ?? Template}\",\n")
                .Append(pickup.Painted is { } painted ? $"  skin: {painted.Cloth.Skin},\n" : $"  model: {pickup.Shape?.Model ?? $"modelOf(\"{pickup.Model ?? pickup.Item}\")"},\n")
                .Append($"  components: {{ PouchContent: {{ PouchActor: \"Work/Actor/{pickup.Pouch}.engine__actor__ActorParam.gyml\"{string.Concat((pickup.Content ?? new Dictionary<string, object>()).Select(pair => $", {pair.Key}: {Js(pair.Value)}"))} }} }}");
            if (pickup.Says is { } says)
                module.Append($",\n  name: {OwnItemExport.Said(says.Name)}").Append(says.GetMessage.Length > 0 ? $", getMessage: {OwnItemExport.Said(says.GetMessage)}" : "");
            // Named in the actor table as what it gives, as the game's pickups are: the fire arrow's row, copied, names
            // the fire arrow, whose text the get scene showed (the owner's run, 2026-12-17).
            module.Append($",\n  rows: {{ ActorInfo: {{ ActorName: \"{(pickup.Says is null ? pickup.Pouch : pickup.Gyaml)}\" }} }}");
            if (pickup.PouchRow is not null)
                module.Append(",\n  pouch: { ").Append(string.Join(", ", pickup.PouchRow
                    .OrderBy(pair => pair.Key, StringComparer.Ordinal)
                    .Select(pair => $"{pair.Key}: {Js(pair.Value)}"))).Append(" }");
            // Each from an actor whose pack holds the file (Donor): Item_Range_Bow's name is Weapon_Range_Bow's.
            var adds = new List<string>();
            if (pickup.Name is not null) adds.Add($"{{ ref: \"{NameRef}\", from: \"{pickup.Name}\" }}");
            if (pickup.Animation is not null) adds.Add($"{{ ref: \"{AnimationRef}\", from: \"{pickup.Animation}\" }}");
            if (pickup.Table is not null) adds.Add($"{{ ref: \"{TableRef}\", from: \"{pickup.Table}\" }}");
            if (adds.Count > 0) module.Append($",\n  add: [{string.Join(", ", adds)}]");
            // The fire arrow's table, kept, would be the fire arrow's parameters.
            if (pickup.Table is null) module.Append($",\n  remove: [\"{TableRef}\"]");
            module.Append(",\n});\n");
        }
        return module.ToString();
    }

    /// <summary>The script that keeps a copy taken: Forge's own module beside the user's scripts.</summary>
    public const string ScriptPath = "src/forge-pickups.ts";

    /// <summary>What the script asks the player for: its save flags, the pickups it hears of, the drops it takes away.</summary>
    public static readonly IReadOnlyList<string> ScriptPermissions =
        ["actors.read", "actors.remove", "actors.write", "items.read", "storage"];

    /// <summary>A copy's switch kept with the save, set once it is picked up.</summary>
    public static string Flag(GroundPickup pickup) => $"pickup.{pickup.Id}";

    /// <summary>
    /// The script that keeps each copy taken once it is picked up: a drop has no placement of its own, so the game
    /// remembers nothing of it, and an enemy that comes back drops it again (the owner's run, 2026-12-17: the bow again
    /// after a map change, picked up without its get scene). Picked up (<c>granted</c>, <c>pickedUp</c>, of the copy,
    /// as the game names it, or of what it gives), its switch is set (<c>save.flags</c>, kept with the save); a copy that appears while its switch is
    /// set is taken away at once (<c>despawn</c>). Empty when there is no copy.
    /// </summary>
    public static string Script(IEnumerable<GroundPickup> pickups)
    {
        var copies = pickups.Where(pickup => pickup.Once).ToList();
        if (copies.Count == 0) return "";
        var script = new StringBuilder()
            .Append("// Written by Ocarina Forge. Keeps each item a dropper drops in place of a chest's taken once it is picked\n")
            .Append("// up: a drop has no placement, so the game remembers nothing of it, and an enemy that comes back drops it\n")
            .Append("// again. Each copy's switch is kept with the save (mod.toml's saveFlags).\n")
            .Append("import { despawn, list, removed, setVisible, spawned } from \"longshot/actors\";\n")
            .Append("import { every } from \"longshot/time\";\n")
            .Append("import { granted } from \"longshot/items\";\n")
            .Append("import { save } from \"longshot/storage\";\n")
            .Append("import log from \"longshot/log\";\n\n")
            .Append("// The pickup's game name, what it gives, its switch.\n")
            .Append("const pickups: [string, string, string][] = [\n");
        foreach (var pickup in copies)
            script.Append($"  [{Js(pickup.Gyaml)}, {Js(pickup.Pouch)}, {Js(Flag(pickup))}],\n");
        return script.Append("];\n\n")
            .Append("granted.on((e) => {\n")
            .Append("  if (e.reason !== \"pickedUp\" || e.currentSave === false) return;\n")
            // The game names a copy's pickup by the copy (an item() has its own pouch row): "granted
            // Obj_Med88d5f2_ItemRangeSlingShot x1 (pickedUp)", the owner's run, 2026-12-17.
            .Append("  for (const [actor, gives, flag] of pickups)\n")
            .Append("    if ((e.item === actor || e.item === gives) && !save.flags.get(flag)) {\n")
            .Append("      save.flags.set(flag, 1);\n")
            .Append("      log.info(`pickups: ${gives} picked up: ${actor} is not dropped again`);\n")
            .Append("    }\n")
            .Append("});\n\n")
            // A first ask, on the drop's first frame, was answered true and the game kept the drop (the owner's run,
            // 2026-12-17): ask again every 0.2 s while it is there (a timer needs no permission; update.on, state.read).
            .Append("// Each drop asked for, by its key: how many times.\n")
            .Append("const asked = new Map<string, number>();\n")
            .Append("function takeAway(actor: string) {\n")
            .Append("  for (const a of list({ file: actor })) {\n")
            // The game takes the delete about a second after the drop's first frame (6 asks, the owner's run,
            // 2026-12-18): hidden at once, it does not show meanwhile.
            // Hidden on every pass: one hide on the first frame left it showing (the owner's run, 2026-12-18).
            .Append("    const hidden = setVisible(a.actor, false);\n")
            .Append("    if (!asked.has(a.key)) log.info(`pickups: ${actor} hidden: ${hidden}`);\n")
            .Append("    if (!despawn(a.actor)) continue;\n")
            .Append("    const times = (asked.get(a.key) ?? 0) + 1;\n")
            .Append("    asked.set(a.key, times);\n")
            .Append("    if (times === 1) log.info(`pickups: ${actor} taken away: picked up before`);\n")
            .Append("    else if (times === 2 || times % 30 === 0) log.info(`pickups: ${actor} still there, asked ${times} times`);\n")
            .Append("  }\n")
            .Append("}\n\n")
            .Append("for (const [actor, , flag] of pickups)\n")
            .Append("  spawned.on(() => {\n")
            .Append("    if (save.flags.get(flag)) takeAway(actor);\n")
            .Append("  }, { file: actor });\n\n")
            .Append("// The game may let an ask go while the drop is thrown out: ask again while one is there.\n")
            .Append("every(0.2, () => {\n")
            .Append("  for (const [actor, , flag] of pickups) if (save.flags.get(flag)) takeAway(actor);\n")
            .Append("});\n\n")
            .Append("removed.on((e) => {\n")
            .Append("  const times = asked.get(e.key);\n")
            .Append("  if (times === undefined) return;\n")
            .Append("  asked.delete(e.key);\n")
            .Append("  log.info(`pickups: ${e.file} gone after ${times} ask${times === 1 ? \"\" : \"s\"}`);\n")
            .Append("});\n")
            .ToString();
    }

    // A row's value as TypeScript: a string quoted, a number as it is (a float keeps its point), a bool.
    static string Js(object? value) => value switch
    {
        string text => System.Text.Json.JsonSerializer.Serialize(text),
        bool flag => flag ? "true" : "false",
        float number => number == Math.Floor(number) ? $"{number:0}.0" : number.ToString("R", System.Globalization.CultureInfo.InvariantCulture),
        double number => number == Math.Floor(number) ? $"{number:0}.0" : number.ToString("R", System.Globalization.CultureInfo.InvariantCulture),
        IFormattable number => number.ToString(null, System.Globalization.CultureInfo.InvariantCulture),
        _ => "null",
    };
}
