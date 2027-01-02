using Godot;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// The names the Blocks panel's boxes offer, and its notes about a name the game has not got.
/// </summary>
public partial class BlocksPanel : HSplitContainer
{
    IEnumerable<(string Name, string Note, bool Dim)> CutsceneNames() => Cutscenes.Names(_project).Select(item => (item.Name, item.Note, false));

    /// <summary>A name none of the mod's cutscenes has: it may still be made, so this is a warning and not an error.</summary>
    string? UnknownCutscene(string name) => name.Trim().Length == 0 || Blocks.InputOf(name) is not null || Cutscenes.Names(_project).Any(item => item.Name == name.Trim()) ? null
        : $"Note: this mod has no cutscene called {name.Trim()}. Make it in the Cutscenes tab, or pick one from the list.";

    /// <summary>A name that is not among the flags found in the dump: typed freely, so this is a warning and not an error.</summary>
    string? UnknownFlag(string name)
    {
        if (!_data.CatalogReady || name.Length == 0 || !FlagHooks.ValidFlag(name)) return null;
        if (_data.Catalog.Flags.Any(flag => flag.Name == name)) return null;
        return $"Note: {name} is not among the flags Forge found names for ({_data.Catalog.Named} of the game's {_data.Catalog.TableTotal}, "
            + "and Longshot's documented ones). It may still be a game flag; a flag the game does not have is refused when the mod starts listening, and the log says so.";
    }

    /// <summary>
    /// A map name the dump has no map for: the game compares the name exactly, so such a rule never runs. A warning, not
    /// an error, since the list comes from the dump and the name is still saved.
    /// </summary>
    string? UnknownMap(string name)
    {
        if (Blocks.InputOf(name) is not null || !_data.MapsReady || _data.Maps.Any(map => map.Name == name)) return null;
        var like = Blocks.MapsLike(name, _data.Maps.Select(map => map.Name));
        return $"Note: the game has no map called {name}, so this rule would never run (the name must match exactly, case too)."
            + (like.Count > 0 ? " Did you mean " + string.Join(" or ", like) + "?" : " Pick one from the list.");
    }

    /// <summary>An actor name the dump has no actor pack for: the game makes nothing of it.</summary>
    string? UnknownActor(string name)
    {
        if (Blocks.IsOwn(name, out _)) return UnknownOwn(name);
        if (Blocks.InputOf(name) is not null || !_data.MapsReady || _data.ActorNames.Count == 0 || _data.ActorNames.Contains(name)) return null;
        var like = Blocks.NamesLike(name, _data.Actors.Select(actor => actor.Name));
        return $"Note: the game has no actor called {name}, so nothing would appear (the name must match exactly, case too)."
            + (like.Count > 0 ? " Did you mean " + string.Join(" or ", like) + "?" : " Pick one from the list.");
    }

    /// <summary>
    /// Who can deal a hit, or (<paramref name="what"/>) what can hit: Link, his bombs, his sword at a block, the mod's own actors and the enemies. Any
    /// other type can be typed: an enemy's shot has a name of its own.
    /// </summary>
    IEnumerable<(string Name, string Note, bool Dim)> Dealers(bool what, string trigger) =>
    [
        ("Player", what && trigger is not ("blocks" or "link-blocks") ? "Link: a blow or a seed" : "Link", false),
        .. !what ? [] : BlockEvents.HitItems.Where(item => item.Source.Length > 0 || (trigger is "blocks" && item.Name.StartsWith("Weapon_Sword_", StringComparison.Ordinal)))
            .Select(item => (item.Name, item.Note, false)),
        .. what && trigger is "blocks" ? GearNames("hit:source") : [],
        .. Fighters(),
    ];

    /// <summary>Makes a box a searchable list of the items: the author's own, then the game's. The file of one of the author's can be dragged onto it too.</summary>
    void AttachItems(LineEdit box, Action commit, Func<IEnumerable<(string Name, string Note, bool Dim)>>? first = null)
    {
        FlagSuggest.AttachNames(box, "ItemList", () => (first?.Invoke() ?? []).Concat(ItemNames()), () => Try(commit));
        TakesFile(box, ItemOf, () => Try(commit));
    }

    /// <summary>
    /// An item name the dump has no item for: the game compares the name exactly, so such a rule never runs and such a
    /// gift is refused. A warning, not an error, as for maps.
    /// </summary>
    string? UnknownItem(string name)
    {
        // (what is wrong with one of the author's own, the rule's own check says)
        if (Blocks.InputOf(name) is not null || Blocks.IsOwn(name, out _) || !_data.MapsReady || _data.ItemNames.Count == 0 || Blocks.KnownItem(name, (IReadOnlyCollection<string>)_data.ItemNames)) return null;
        var like = Blocks.NamesLike(name, _data.ItemNames);
        return $"Note: the game has no item called {name} (the name must match exactly, case too)."
            + (like.Count > 0 ? " Did you mean " + string.Join(" or ", like) + "?" : " Pick one from the list.");
    }

    /// <summary>Makes a box a searchable list of what Link can wear: a slot's, or every one for the equipment event.</summary>
    void AttachEquipment(LineEdit box, string subject, Action commit, Func<IEnumerable<(string Name, string Note, bool Dim)>>? first = null) =>
        FlagSuggest.AttachNames(box, "EquipmentList", () => (first?.Invoke() ?? []).Concat(GearNames(subject)).Concat(BlockValues.EquipmentFor(subject)!.Select(item => (item.Name, item.Note, false))), () => Try(commit));

    /// <summary>The author's own swords, shields and tunics that a box takes.</summary>
    IEnumerable<(string Name, string Note, bool Dim)> GearNames(string subject) => Blocks.OwnGear(subject, BlockProject.GearIn(_project)).Select(item => (item.Name, item.Note, false));

    /// <summary>Makes a box a searchable list of what an action can put in one of Link's slots.</summary>
    void AttachWearable(LineEdit box, string value, Action commit, Func<IEnumerable<(string Name, string Note, bool Dim)>>? first = null) =>
        FlagSuggest.AttachNames(box, "EquipmentList", () => (first?.Invoke() ?? []).Concat(GearNames(value)).Concat(BlockValues.WearableFor(value).Select(item => (item.Name, item.Note, false))), () => Try(commit));

    /// <summary>A name the game has no equipment for. A note only: a mod's own copy of an item is not in the dump.</summary>
    string? UnknownEquipment(string name)
    {
        if (name.Length == 0 || Blocks.InputOf(name) is not null || Blocks.IsOwn(name, out _) || name is BlockValues.NoEquipment or BlockValues.NayrusLove || !_data.MapsReady || _data.ActorNames.Count == 0 || _data.ActorNames.Contains(name)) return null;
        var like = Blocks.NamesLike(name, BlockValues.Equipment.Select(item => item.Name));
        return $"Note: the game has nothing called {name} (the name must match exactly, case too; a mod's own copy is not known here)."
            + (like.Count > 0 ? " Did you mean " + string.Join(" or ", like) + "?" : " Pick one from the list.");
    }
}
