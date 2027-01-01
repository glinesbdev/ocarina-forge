using OcarinaForge.Import;
using static OcarinaForge.Project.LongshotPackage;

namespace OcarinaForge.Project;

/// <summary>
/// The author's own items where a map or an own actor names one (<c>:MoonDisc</c>): in a chest, dropped by an enemy or a pot, on the ground.
/// A chest hands over the item itself, or what Link holds up as he gets a sword, a shield or a tunic (<see cref="GearHeld"/>). What lies on the ground is a pickup that gives it, as for the game's items that only
/// chests hold (<see cref="GroundPickups"/>).
/// </summary>
/// <param name="modId">The mod's id in its manifest (<see cref="ModManifest.IdOr"/>).</param>
/// <param name="items">The items the mod has (<see cref="OwnItemExport.Usable"/>).</param>
/// <param name="actors">The own actors the mod has, which may drop one.</param>
public sealed class OwnItemDrops(DumpFolder dump, string projectDir, string modId, IReadOnlyDictionary<string, OwnItem> items, IEnumerable<OwnActor>? actors = null)
{
    /// <summary>What the own actors drop that is an item of the author's, with the actor that does.</summary>
    public IEnumerable<(string Actor, string Item)> ByActors => (actors ?? []).Select(actor => (actor.Id, OwnActorEdits.Read(projectDir, actor.Id).Drops))
        .Where(drop => OwnItems.IdOf(drop.Drops) is { } id && items.ContainsKey(id));

    /// <summary>The placements of the maps that are an item of the author's on the ground, by their hashes, with the item (<see cref="OwnItemGround"/>).</summary>
    public Dictionary<ulong, string> Lying { get; } = [];

    /// <summary>The swords and shields of the author's that a placement hands to Link, by their ids (<see cref="GearHeld"/>). Known after <see cref="Rename"/>.</summary>
    public SortedSet<string> HeldUp { get; } = new(StringComparer.Ordinal);

    /// <summary>Whether the mod has an item, which can then lie on the ground.</summary>
    public bool Has(string id) => items.ContainsKey(id);

    /// <summary>What the pickups of the items on the ground are copies of, by their names in the game.</summary>
    public IEnumerable<KeyValuePair<string, string>> LyingKinds => Lying.Values.Distinct().Select(id => KeyValuePair.Create(PickupName(projectDir, modId, id), GroundPickups.Template));

    /// <summary>The name in the game of the pickup that gives an own item.</summary>
    public static string PickupName(string projectDir, string modId, string item) => $"Obj_{GroundPickups.Word(modId)}_{CopyId(projectDir, "Pickup", item)}";

    /// <summary>
    /// The id of an actor of Forge's that the mod has for an own item, or for one of the game's: the same in every export, as a
    /// save may name it, and none of the author's own.
    /// </summary>
    internal static string CopyId(string projectDir, string kind, string item)
    {
        string id = GroundPickups.Id($"{kind}_{item}");
        // (an id of the author's own comes first)
        while (OwnItems.Ids(projectDir).Concat(OwnActors.Ids(projectDir)).Concat(OwnProps.Ids(projectDir)).Contains(id, StringComparer.OrdinalIgnoreCase))
            id = id[..Math.Min(id.Length, 16)] + GroundPickups.Word(id)[1..];
        return id;
    }

    /// <summary>The pickup that gives an own item, or null when the mod has no such item.</summary>
    /// <param name="named">As a map names it: <c>:MoonDisc</c>.</param>
    public GroundPickup? Pickup(string named)
    {
        if (OwnItems.IdOf(named) is not { } id || !items.TryGetValue(id, out var own) || GroundPickups.Pack(dump, own.From) is not { } pack) return null;
        var template = GroundPickups.Pack(dump, GroundPickups.Template);
        var facts = OwnItemFacter.Read(dump, own.From);
        var edits = OwnItemEdits.Read(projectDir, id);
        string? model = edits.Look.Model is { } other && ActorLooks.Fit(dump, own.From, other).Fits ? other : null;
        var rows = GroundPickups.PouchRows(dump);
        var row = GroundPickups.Row(rows.GetValueOrDefault(own.From), rows.GetValueOrDefault(GroundPickups.Template));
        string copy = PickupName(projectDir, modId, id), gives = OwnItems.GameName(modId, own);
        // (one with a number of its own: the pickup says it too, as the bag looks there)
        var counted = OwnItemUse.Read(projectDir, id).Pickup(facts, gives);
        if (row is not null)
            foreach (var (key, value) in counted?.Row ?? []) row[key] = value;
        if (facts.Gear is not null)
        {
            // (what puts it on him is the thing itself, which the pickup gives)
            foreach (string worn in new[] { "ChildEquipment", "AdultEquipment", "WeaponSheathName" }) row?.Remove(worn);
            string moves = OwnGearExport.Moving(GearHeld.LookOf(dump, projectDir, own)), first = CopyId(projectDir, "PickupBase", id);
            // (a tunic on him bends with his body. The one that lies there is another model, folded)
            if (facts.Gear == GearKind.Tunic && GroundPickups.Pack(dump, moves) is not null) model = moves;
            return new GroundPickup(named, copy, copy[(copy.LastIndexOf('_') + 1)..], GroundPickups.Donor(dump, template, own.From, pack, GroundPickups.NameRef), null,
                GroundPickups.Pack(dump, moves) is { } moving ? GroundPickups.Donor(dump, template, moves, moving, GroundPickups.AnimationRef) : null, gives, row, model ?? own.From)
            {
                Content = OwnItemFacter.Explains(dump, GroundPickups.Template) ? new Dictionary<string, object> { [OwnItemFacter.Card] = false } : null,
                Shape = OwnGearExport.Body(dump, projectDir, own, "Lying"),
                Painted = GearCloth.Of(dump, projectDir, own) is { } cloth ? (cloth, first, OwnFolders.GameName(modId, GroundPickups.Template, first)) : null,
            };
        }
        bool bundle = counted?.Row.ContainsKey("BundleActor") == true;
        var content = new SortedDictionary<string, object>(counted?.Content ?? [], StringComparer.Ordinal);
        // (it would explain the arrow it is a copy of)
        if (OwnItemFacter.Explains(dump, GroundPickups.Template)) content[OwnItemFacter.Card] = false;
        return new GroundPickup(named, copy, copy[(copy.LastIndexOf('_') + 1)..], GroundPickups.Donor(dump, template, own.From, pack, GroundPickups.NameRef),
            GroundPickups.Donor(dump, template, own.From, pack, GroundPickups.TableRef), GroundPickups.Donor(dump, template, own.From, pack, GroundPickups.AnimationRef),
            gives, row, model ?? own.From, Again: counted is { } said ? said.Content.Count > 0 : facts.CarriedIn.Length > 0)
        {
            Content = content.Count > 0 ? content : null,
            // (what gives several is a thing of its own to the game, and has to say its name itself)
            Says = bundle ? (OwnItemEdits.NameOf(own), edits.GetMessage) : null,
        };
    }

    /// <summary>
    /// Gives the own items their names in the game, wherever a new or changed placement has one among its settings. One the mod
    /// does not have is said, and the setting is then as the game has it.
    /// </summary>
    /// <param name="noContent">Why the mod can have no own items at all, or null.</param>
    public void Rename(IReadOnlyDictionary<string, List<PlacementAddition>> additions, IReadOnlyDictionary<string, BankChanges> banks, string? noContent, ICollection<string> warnings)
    {
        if (Lying.Count > 0)
            foreach (var placed in additions.Values)
                for (int i = 0; i < placed.Count; i++)
                    if (Lying.TryGetValue(placed[i].Hash, out string? lies)) placed[i] = placed[i] with { Gyaml = PickupName(projectDir, modId, lies) };
        foreach (var (bank, placed) in additions)
            for (int i = 0; i < placed.Count; i++)
                if (placed[i].Parameters is { } settings && Settings(bank, placed[i].Gyaml, settings, () => null) is { } named) placed[i] = placed[i] with { Parameters = named };
        foreach (var (bank, changes) in banks)
        {
            Dictionary<ulong, ActorPlacement>? game = null;
            ActorPlacement? Placement(ulong hash)
            {
                if (game is null)
                {
                    game = [];
                    try { foreach (var placement in ActorList.Read(dump.ReadByml(bank), bank)) game.TryAdd(placement.Hash, placement); }
                    catch (ImportException) { }
                }
                return game.GetValueOrDefault(hash);
            }
            for (int i = changes.Values.Count - 1; i >= 0; i--)
            {
                var edit = changes.Values[i];
                if (edit.Change == ValueChange.Remove) continue;
                string At() => Placement(edit.Hash)?.Gyaml ?? "a placement";
                if (edit.Path == PlacementParameters.Key && edit.Value is IReadOnlyDictionary<string, object?> settings)
                {
                    if (settings.Values.Any(value => value is string text && OwnItems.IdOf(text) is not null)
                        && Settings(bank, At(), settings, () => Placement(edit.Hash) is { } was ? PlacementParameters.Of(was) : null) is { } named) changes.Values[i] = edit with { Value = named };
                }
                else if (edit.Path.StartsWith(PlacementParameters.Key + "/", StringComparison.Ordinal) && edit.Value is string text && OwnItems.IdOf(text) is not null)
                    if (Named(bank, At(), edit.Path[(edit.Path.LastIndexOf('/') + 1)..], text) is { } name) changes.Values[i] = edit with { Value = name };
                    else changes.Values.RemoveAt(i);
            }
        }

        // The settings with the names in the game, or null when they name no own item.
        Dictionary<string, object?>? Settings(string bank, string gyaml, IReadOnlyDictionary<string, object?> settings, Func<IReadOnlyDictionary<string, object?>?> game)
        {
            Dictionary<string, object?>? changed = null;
            foreach (var (key, value) in settings)
            {
                if (value is not string text || OwnItems.IdOf(text) is null) continue;
                changed ??= new Dictionary<string, object?>(settings, StringComparer.Ordinal);
                if (Named(bank, gyaml, key, text) is { } name) changed[key] = name;
                else if (game()?.GetValueOrDefault(key) is { } was) changed[key] = was;
                else changed.Remove(key);
            }
            return changed;
        }

        string? Named(string bank, string gyaml, string setting, string named)
        {
            if ((GearHeld.Hands(setting) ? GearHeld.InGame(dump, projectDir, modId, items, named, HeldUp) : ItemChoices.InGame(modId, items, named)) is { } name) return name;
            string id = OwnItems.IdOf(named)!;
            warnings.Add($"{bank}: {gyaml} has your item {id}, which is left out there: "
                + (noContent ?? OwnItemExport.Problem(dump, projectDir, id) ?? "it is not in the mod") + ".");
            return null;
        }
    }
}
