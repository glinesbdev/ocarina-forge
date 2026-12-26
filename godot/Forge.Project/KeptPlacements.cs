using System.Globalization;
using System.Text;
using OcarinaForge.Import;
using static OcarinaForge.Project.LongshotPackage;

namespace OcarinaForge.Project;

/// <summary>
/// What a map adds for Link to open, take or beat once: chests, hearts, rupees and other items lying about, and gold
/// Skulltulas. The game remembers its own by the number of each placement, in lists that hold the game's alone, so a new
/// one would be there again after a load. The mod gives each of its new ones the same (<c>docs/formats/flags.md</c>, "What a
/// placement remembers"): Preview for all but the chests, whose switch was seen to hold in the game (2026-12-25).
/// </summary>
public static class KeptPlacements
{
    /// <summary>Metadata of an actor in a map that is to be there again after a load, though the mod could keep it.</summary>
    public const string ComesBackMeta = "ocarina_comes_back";

    /// <summary>One each of the game's own, whose switches the new ones get a copy of.</summary>
    const string GameChest = "4349272251343787229", GameSkulltula = "IsGoldSkullDead_16933078188088206331";

    const string Skulltula = "Enemy_Skulltula_Gold", Feature = "content.patch.flagItem";

    /// <summary>What the mod asks the player for to have them.</summary>
    static readonly string[] Permissions = ["content.patch", "save.flags"];

    /// <summary>When the game forgets such a switch: as those of its own hearts and rupees say (<c>ResetTypeValue</c>).</summary>
    const int Reset = 24;

    enum Kind { None, Chest, Item, Skulltula }

    /// <summary>
    /// The chest that an event brings in (<c>Obj_TBox_A_04</c>) is in none of the game's lists of chests, and remembers as an
    /// item does. Fairies are left out: the game's come back too.
    /// </summary>
    static Kind KindOf(string gyaml) => gyaml switch
    {
        Skulltula => Kind.Skulltula,
        "Obj_TBox_A_04" => Kind.Item,
        "Obj_Heart_Piece" or "Obj_Heart_Container" or "Obj_Heart" or "Obj_Heart_InWater" or "Obj_GerudoValley_Heart_Piece"
            or "Obj_Arrow_Fire" or "Obj_DekuNut" or "Obj_DekuSeed" or "Obj_DekuStick" or "Obj_Token_Gold" => Kind.Item,
        _ when gyaml.StartsWith("Obj_Rupee", StringComparison.Ordinal)
            || gyaml.StartsWith("Obj_MagicJar_", StringComparison.Ordinal)
            || gyaml.StartsWith("Obj_ArrowBundle_", StringComparison.Ordinal)
            || gyaml.StartsWith("Obj_Dungeon_SmallKey", StringComparison.Ordinal) => Kind.Item,
        _ => DropContents.IsChest(gyaml) ? Kind.Chest : Kind.None,
    };

    /// <summary>Whether Link opens, takes or beats an actor of this kind once, so that a new one is kept.</summary>
    /// <param name="gyaml">The game's actor, or the one an actor of the author's own is made from.</param>
    public static bool Is(string gyaml) => KindOf(gyaml) != Kind.None;

    /// <summary>
    /// Adds to the mod what makes the game remember its new chests, items and gold Skulltulas. Says what it means for the
    /// player's saves, or why it cannot be done.
    /// </summary>
    /// <param name="own">The game's actor each actor of the author's own is made from, by its name in the game.</param>
    /// <param name="back">The placements that are to come back after a load.</param>
    /// <param name="noContent">Why the mod cannot have a content module, or null.</param>
    public static ModManifest Add(List<(string Path, byte[] Data)> files, ModManifest manifest, DumpFolder dump,
        IReadOnlyDictionary<string, List<PlacementAddition>> additions, IReadOnlyDictionary<string, string> own,
        IReadOnlySet<ulong> back, string? noContent, ICollection<string> warnings)
    {
        var found = additions.Values.SelectMany(list => list).Where(placed => !back.Contains(placed.Hash))
            .Select(placed => (placed.Hash, Kind: KindOf(own.GetValueOrDefault(placed.Gyaml, placed.Gyaml))))
            .Where(item => item.Kind != Kind.None).OrderBy(item => item.Hash).ToList();
        if (found.Count == 0) return manifest;
        string? list = GameDataDefaults.Newest(dump);
        string? why = noContent
            ?? (manifest.OwnRead?.OptionalPermissions.Intersect(Permissions).ToList() is { Count: > 0 } optional
                ? $"your own {OwnManifest.Shown} has {string.Join(", ", optional)} in optionalPermissions, and this needs it in permissions"
            : list is null ? "the dump has no GameData/GameDataList" : null);
        string named = Named(found.Select(item => item.Kind));
        if (why is not null)
        {
            warnings.Add($"{named} that the maps add will be there again after a load: {why}.");
            return manifest;
        }
        manifest = ModOverlay.AddContent(files, manifest, Module(list!, found));
        bool listed = found.Any(item => item.Kind is Kind.Chest or Kind.Skulltula);
        warnings.Add($"{named} that the maps add stay opened, taken or beaten after a load. For this the mod changes what the game "
            + "saves, so Longshot keeps the saves made with this mod in a folder of their own: the game starts without the "
            + "saves made before, and has them again without the mod. Turn on \"Comes back after a load\" in the Inspector for "
            + "each of them if you do not want that."
            + (listed ? $" New chests and gold Skulltulas need a Longshot that has {Feature}; with an older one they are there again after a load." : "")
            + (found.Any(item => item.Kind != Kind.Chest) ? " Preview: only chests were seen to stay so in the game." : ""));
        return manifest with { ForgePermissions = [.. (manifest.ForgePermissions ?? []).Concat(Permissions).Distinct()] };
    }

    /// <summary>The lines of the content module.</summary>
    static string Module(string list, List<(ulong Hash, Kind Kind)> found)
    {
        // (names of their own, as another part of the module may import the same)
        var module = new StringBuilder("import { patch as keep } from \"longshot/content\";\n");
        var flags = found.Where(item => item.Kind is Kind.Item or Kind.Skulltula).ToList();
        var listed = found.Where(item => item.Kind is Kind.Chest or Kind.Skulltula).ToList();
        if (listed.Count > 0) module.Append("import { has as keepHas } from \"longshot\";\n");
        if (flags.Count > 0)
        {
            module.Append("\n// What Link takes or beats once: each new placement's switch, by its number, kept with the save.\nkeep({\n")
                .Append("  target: \"").Append(list).Append("\",\n  flags: [\n");
            foreach (var (hash, _) in flags)
                module.Append(CultureInfo.InvariantCulture, $"    {{ op: \"add\", name: \"0x{hash:x16}\", kind: \"bool64\", reset: {Reset}, saved: true }},\n");
            module.Append("  ],\n});\n");
        }
        if (listed.Count > 0)
        {
            module.Append("\n// New chests and gold Skulltulas join the game's lists of them, each with a copy of the switch of one of the game's.\n")
                .Append("// (a Longshot that does not know \"item\" refuses the whole patch)\n")
                .Append("const kept: [string, string][] = [\n");
            foreach (var (hash, kind) in listed)
                module.Append(kind == Kind.Chest ? $"  [\"{hash}\", \"{GameChest}\"],\n"
                    : $"  [\"IsGoldSkullDead_{hash}\", \"{GameSkulltula}\"],\n");
            module.Append("];\n")
                .Append("for (const [name, from] of keepHas(\"").Append(Feature).Append("\") ? kept : []) keep({\n")
                .Append("  target: \"").Append(list).Append("\",\n")
                .Append("  flags: [{ op: \"item\", name, from, saved: true }],\n});\n");
        }
        return module.ToString();
    }

    static string Named(IEnumerable<Kind> kinds)
    {
        var parts = kinds.GroupBy(kind => kind).OrderBy(group => group.Key).Select(group => (group.Key, group.Count()) switch
        {
            (Kind.Chest, var n) => n == 1 ? "1 chest" : $"{n} chests",
            (Kind.Skulltula, var n) => n == 1 ? "1 gold Skulltula" : $"{n} gold Skulltulas",
            (_, var n) => n == 1 ? "1 item" : $"{n} items",
        }).ToList();
        return parts.Count == 1 ? parts[0] : $"{string.Join(", ", parts.SkipLast(1))} and {parts[^1]}";
    }
}
