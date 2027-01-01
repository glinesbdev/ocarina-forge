using OcarinaForge.Import;
using static OcarinaForge.Project.LongshotPackage;

namespace OcarinaForge.Project;

/// <summary>
/// Whose keys a map counts, and whether it has enough for its doors. Small keys, the map, the compass and the boss key are kept by dungeon,
/// so in a map that belongs to none nothing is counted and no key opens a door.
/// </summary>
public static class DungeonKeys
{
    public const string SmallKey = "Item_Dungeon_SmallKey", BossKey = "Item_Dungeon_BossKey", Map = "Item_Dungeon_Map", Compass = "Item_Dungeon_Compass";

    /// <summary>What the game keeps by dungeon, and only a map of a dungeon can take in.</summary>
    public static bool Is(string item) => item is SmallKey or BossKey or Map or Compass || item.StartsWith("Obj_Dungeon_SmallKey", StringComparison.Ordinal);

    public static bool IsSmall(string? item) => item is not null && (item == SmallKey || item.StartsWith("Obj_Dungeon_SmallKey", StringComparison.Ordinal));

    /// <summary>The dungeon whose keys a map counts, by the name of its record, or null for one that counts none.</summary>
    /// <param name="bank">One of the map's files.</param>
    public static string? DungeonOf(DumpFolder dump, string bank)
    {
        var made = dump.NewMapOf(bank);
        string? found = made?.Dungeon is { Length: > 0 } chosen ? chosen : NewMaps.DungeonOf(dump, made?.From ?? StartTable.MapOf(bank));
        return found is not null && NewMaps.Dungeons(dump).Contains(found, StringComparer.Ordinal) ? found : null;
    }

    /// <summary>
    /// Says where the mod's new locked doors find no key: in a map that counts none, and where a dungeon of the mod's has more doors than keys.
    /// </summary>
    /// <param name="additions">The new placements, with the doors' locks among them.</param>
    public static void Check(DumpFolder dump, IReadOnlyList<DoorTie> doors, IReadOnlyDictionary<string, List<PlacementAddition>> additions,
        IReadOnlyDictionary<string, BankChanges> changes, ICollection<string> warnings)
    {
        var locked = doors.Where(door => door.Lock != DoorLock.None && DungeonDoors.Of(dump, door.Actor)?.Locks.Contains(door.Lock) == true).ToList();
        var places = locked.GroupBy(door => StartTable.MapOf(door.Bank), StringComparer.Ordinal).OrderBy(group => group.Key, StringComparer.Ordinal).ToList();
        var counted = new HashSet<string>(StringComparer.Ordinal);
        foreach (var place in places)
        {
            string bank = place.First().Bank;
            if (DungeonOf(dump, bank) is not { } dungeon)
            {
                warnings.Add($"{place.Key}: {Doors(place.Count())} locked, and this map counts no keys, so no key opens {(place.Count() == 1 ? "it" : "them")}. "
                    + (dump.NewMapOf(bank) is not null ? "Give the map a dungeon: Its dungeon, in Import & options > New map." : "Only a new map can be given a dungeon."));
                continue;
            }
            // (the maps of one dungeon share its keys, and one of the game's has its own in places Forge does not read)
            if (dump.NewMapOf(bank) is null || !counted.Add(dungeon) || !place.Any(door => door.Lock == DoorLock.SmallKey)) continue;
            var maps = additions.Keys.Concat(places.Select(other => other.First().Bank)).Select(StartTable.MapOf).Distinct(StringComparer.Ordinal)
                .Where(map => Banks(map).FirstOrDefault() is { } own && dump.NewMapOf(own) is not null && DungeonOf(dump, own) == dungeon).ToList();
            int small = 0, keys = 0;
            foreach (string own in maps.SelectMany(Banks)) Count(own, ref small, ref keys);
            if (small > keys)
                warnings.Add($"{string.Join(", ", maps)}: {Doors(small)} locked with a small key, and {(keys == 0 ? "there is no small key" : keys == 1 ? "there is 1 small key" : $"there are {keys} small keys")} "
                    + "to find there. Unless a shop, a talk or a script gives the rest, a door stays shut.");
        }

        static string Doors(int count) => count == 1 ? "1 door is" : $"{count} doors are";

        IEnumerable<string> Banks(string map) => dump.NewMaps.FirstOrDefault(source => source.Name == map) is { } made ? dump.NewMapBanks(made) : additions.Keys.Where(bank => StartTable.MapOf(bank) == map);

        void Count(string bank, ref int small, ref int keys)
        {
            var change = changes.GetValueOrDefault(bank);
            var gone = (change?.Removals ?? []).Concat((change?.Hidden ?? []).Select(item => item.Hash)).ToHashSet();
            var changed = (change?.Values ?? []).Where(edit => edit.Path == $"{PlacementParameters.Key}/{DropContents.Actor}").ToLookup(edit => edit.Hash, edit => edit.Value as string);
            foreach (var placed in additions.GetValueOrDefault(bank) ?? [])
                if (IsSmall(placed.Gyaml) || IsSmall(placed.Parameters?.GetValueOrDefault(DropContents.Actor) as string)) keys++;
            small += (additions.GetValueOrDefault(bank) ?? []).Count(placed => Locks(DungeonDoors.Targets(placed.Extra?.GetValueOrDefault("Links")), additions[bank]));
            if (!dump.Exists(bank) || (dump.ReadByml(bank) as Dictionary<string, object?>)?.GetValueOrDefault("Actors") is not List<object?> list) return;
            foreach (var item in list.OfType<Dictionary<string, object?>>())
            {
                ulong hash = PlacementMap.Hash(item.GetValueOrDefault("Hash"));
                if (gone.Contains(hash)) continue;
                string? drop = changed.Contains(hash) ? changed[hash].Last() : (item.GetValueOrDefault(PlacementParameters.Key) as Dictionary<string, object?>)?.GetValueOrDefault(DropContents.Actor) as string;
                if (IsSmall(item.GetValueOrDefault("Gyaml") as string) || IsSmall(drop)) keys++;
                if (DungeonDoors.Linked(dump, bank).GetValueOrDefault(hash) && DungeonDoors.LockOf(dump, [bank], item.GetValueOrDefault("Gyaml") as string ?? "", hash) == DoorLock.SmallKey) small++;
            }
        }

        bool Locks(IEnumerable<ulong> links, List<PlacementAddition> list)
        {
            var to = links.ToHashSet();
            return to.Count > 0 && list.Any(placed => to.Contains(placed.Hash) && DungeonDoors.IsLock(placed.Gyaml) && placed.Gyaml is not ("Obj_DoorChainLock_A_02" or "Dm_Obj_DoorChainLock_A_01"));
        }
    }
}
