using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// The doors of dungeons under "Switches and doors": what one is locked with, when the bars on either side open, and whose keys open it.
/// And under "Contents", whether what the game keeps by dungeon counts in this map.
/// </summary>
public partial class ActorSettings
{
    const string Nothing = "Nothing", WithSmallKey = "A small key", WithBossKey = "The boss key", NoDungeon = "no_dungeon", OwnDungeon = "own_dungeon";

    static string Held(DoorLock held) => held switch { DoorLock.SmallKey => WithSmallKey, DoorLock.BossKey => WithBossKey, _ => Nothing };

    /// <summary>The selected door, for the arrow in the 3D view, or null.</summary>
    internal PlacedDoor? Door { get; private set; }

    /// <returns>Whether the actor is a door of a dungeon, which has no other rows here.</returns>
    bool AddDoor(List<InspectorField> fields)
    {
        Door = null;
        var maps = ActorInspectorData.Maps(out _) ?? _maps!;
        if (DungeonDoors.Of(maps.Dump, First.Gyaml) is not { } kind) return false;
        var node = First.Node;
        bool said = MapEdits.LockedWith(node).Length > 0 || TiedNode.Waiting.Any(meta => node.HasMeta(meta));
        if (PlacedDoor.Of(First, maps) is not { Kind.Offered: true } door)
        {
            string not = node.HasMeta(PrefabPlacer.SourceMeta) ? $"It is a part of a building, which brings the logic the game gave it. Place {First.Gyaml} by itself from the Game Library, and set this on that one."
                : First.New ? $"This door does not open. {kind.Why}" : SwitchTies.Grouped;
            if (said)
            {
                if (MapEdits.LockedWith(node) is { Length: > 0 } held) AddLeft(fields, "lock_left", "Locked with", Held(DungeonDoors.LockNamed(held) ?? DoorLock.None), DungeonDoors.LockMeta);
                foreach (var (meta, name) in new[] { (DungeonDoors.FrontMeta, "front"), (DungeonDoors.BehindMeta, "behind") })
                    if (MapEdits.Barred(node, meta) is { Count: > 0 } flags) AddLeft(fields, $"barred_{name}_left", $"Barred {(name == "front" ? "in front" : name)} until", string.Join(", ", flags), meta);
            }
            fields.Add(Note(Switches, "none", said ? $"Nothing of this is exported. {not}" : not, warning: said || (First.New && !kind.Offered)));
            return true;
        }
        Door = door;
        _tied = Tied;
        if (kind.Locks.Count > 1)
        {
            // (a copy of a door of the game's begins with the lock of that)
            var begins = PlacedDoor.LockOfGame(First, maps) ?? kind.Begins;
            fields.Add(new InspectorField(Switches, "locked_with", "Locked with",
                "What Link opens it with. A lock opens from either side, and opens once: the door stays unlocked.")
            {
                Choices = [("", [.. kind.Locks.Order().Select(Held)])], Get = () => Held(door.Lock),
                Set = value =>
                {
                    var held = kind.Locks.First(item => Held(item) == value.AsString());
                    if (held != door.Lock) Edit("Change a door's lock", edit => edit.Set(node, DungeonDoors.LockMeta, held == begins ? (Variant?)null : DungeonDoors.Word(held)));
                },
                Revert = () => Edit("Change a door's lock", edit => edit.Set(node, DungeonDoors.LockMeta, null)), Changed = () => node.HasMeta(DungeonDoors.LockMeta),
            });
        }
        if (kind.Why.Length > 0) fields.Add(Note(Switches, "kind", kind.Why));
        if (door.Lock != DoorLock.None) AddKeys(fields, maps, door);

        const string bars = "Bars stand before the door until then, and the door is shut. With nothing here there are none. To have a room cleared first, choose an enemy counter.";
        if (kind.Front) AddWaits(fields, new Waiting(DungeonDoors.FrontMeta, "barred_front", "Barred in front until", $"{bars} In front is where the arrow on the floor begins."));
        if (kind.Behind) AddWaits(fields, new Waiting(DungeonDoors.BehindMeta, "barred_behind", "Barred behind until", $"{bars} Behind is where the arrow on the floor leads."));
        AddRefused(fields, Switches);
        bool barred = door.Front.Count + door.Behind.Count > 0;
        if (DungeonDoors.OneSide(kind, door.Lock))
        {
            if (door.Front.Count > 0 && door.Behind.Count > 0)
                fields.Add(Note(Switches, "one_side", "A locked gate has bars on one side alone, as in the game. Those behind it are exported, and those in front are not.", warning: true));
            else if (barred) fields.Add(Note(Switches, "one_side", "With bars, the lock is on the other side alone, as in the game."));
        }
        if (!barred && First.Placement(First.Ages[0]) is not null && (kind.Front || kind.Behind))
            fields.Add(Note(Switches, "copy", "A copy has the lock of the game's door it was made from, and none of its bars: say above what opens yours."));
        if (!DungeonDoors.Seen(First.Gyaml, kind, door.Lock, door.Front.Count, door.Behind.Count)) fields.Add(Note(Switches, "preview", "Preview. This door was not seen in the game yet. Its pieces and its logic are as in the game's own rooms."));
        return true;
    }

    /// <summary>Whose keys open the door, and whether there are enough.</summary>
    void AddKeys(List<InspectorField> fields, ActorMaps maps, PlacedDoor door)
    {
        var node = First.Node;
        if (AddDungeon(fields, Switches, maps, "no key opens it") is { } dungeon)
        {
            fields.Add(InspectorField.Fixed(Switches, "keys_go_to", "Keys go to", dungeon == NewMaps.OwnDungeon ? "Its own dungeon" : dungeon,
                "The dungeon this map belongs to. Keys found in its maps open the doors in its maps, and no others."));
            if (door.Lock == DoorLock.SmallKey && EditorInterface.Singleton.GetEditedSceneRoot() is { } scene)
            {
                var (doors, keys) = PlacedDoor.Count(scene, maps);
                string counted = $"{(doors == 1 ? "1 door here is" : $"{doors} doors here are")} locked with a small key, and {(keys == 1 ? "1 small key is" : $"{keys} small keys are")} to find here.";
                fields.Add(Note(Switches, "key_count", keys < doors ? $"{counted} Another map of the dungeon, a shop or a talk has to give the rest." : counted, warning: keys < doors));
            }
        }
        fields.Add(new InspectorField(Switches, "comes_back_locked", "Comes back locked after a load",
            "Off: the mod has the game remember that the door was unlocked. Longshot then keeps the saves made with the mod in a folder of their own. On: it is locked again each time a save is loaded.")
        {
            Type = Variant.Type.Bool, Get = () => node.GetMeta(KeptPlacements.ComesBackMeta, false),
            Set = value => Edit("Change what a load does", edit => edit.Set(node, KeptPlacements.ComesBackMeta, value.AsBool() ? true : null)),
            Revert = () => Edit("Change what a load does", edit => edit.Set(node, KeptPlacements.ComesBackMeta, null)), Changed = () => node.HasMeta(KeptPlacements.ComesBackMeta),
        });
    }

    /// <summary>The dungeon whose keys the open map counts, or null, with a line that says so and what to do.</summary>
    /// <param name="so">What comes of it: "no key opens it".</param>
    string? AddDungeon(List<InspectorField> fields, string section, ActorMaps maps, string so)
    {
        if (EditorInterface.Singleton.GetEditedSceneRoot() is not { } scene || maps.SourcesOf(scene)?.FirstOrDefault() is not { } bank) return null;
        if (DungeonKeys.DungeonOf(maps.Dump, bank) is { } dungeon) return dungeon;
        if (maps.Dump.NewMapOf(bank) is not { } made)
        {
            fields.Add(Note(section, NoDungeon, $"This map counts no keys, so {so}. Only a new map can be given a dungeon: make one in Import & options > New map, and choose {NewMaps.OwnDungeonWord} under Its dungeon.", warning: true));
            return null;
        }
        fields.Add(Note(section, NoDungeon, $"This map counts no keys, so {so}.", warning: true));
        fields.Add(new InspectorField(section, OwnDungeon, "Give this map its own dungeon", $"{NewMaps.OwnDungeonNote} It is the same as Its dungeon in Import & options > New map, where another can be chosen.")
        {
            Press = _ => ModFileWatch.Step(UndoRedo, $"Give {made.Name} its own dungeon", ProjectPaths.Request, () => NewMaps.SetDungeon(Project, made.Name, NewMaps.OwnDungeon)),
        });
        return null;
    }

    /// <summary>What to know of a chest with a key, a map or a compass: whether it counts here, and which chests the game keeps it in.</summary>
    void AddDungeonItem(List<InspectorField> fields, DropContents contents, string chest, string item)
    {
        if (!DungeonKeys.Is(item)) return;
        AddDungeon(fields, Contents, ActorInspectorData.Maps(out _) ?? _maps!, "what it gives is counted nowhere");
        if (!DropContents.IsChest(chest) || contents.ChestsOf(item) is not { Count: > 0 } chests || chests.Contains(chest)) return;
        // (the same chest is there twice, one of which has no light of its own)
        string fits = chest.EndsWith("_NoBake", StringComparison.Ordinal) && chests.Contains(chests[0] + "_NoBake") ? chests[0] + "_NoBake" : chests[0];
        fields.Add(Note(Contents, "other_chest", $"The game never has {item} in this chest. It has it in {fits}."));
        if (_actors.Count == 1 && First.Node is Node3D node && First.Own is null && OwnActorMaker.CannotTurn(node) is null)
            fields.Add(new InspectorField(Contents, "change_chest", $"Change it to {fits}", "Puts that chest in the place of this one, turned as it is and with the same settings. It is a new chest: whether this one was opened does not count for it.")
                { Press = _ => { if (UndoRedo is { } undo) OwnActorMaker.Change(fits, node, undo); } });
    }
}
