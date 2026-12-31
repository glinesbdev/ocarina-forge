using System.Text.RegularExpressions;
using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>What was seen of an effect in the game in a map that is not its own.</summary>
public enum EffectSeen { NotTried, Shows, ShowsNothing }

/// <summary>An effect of the game's: an actor that is only fire, mist, light, water and the like, with no model.</summary>
/// <param name="Actor">Its name in the game.</param>
/// <param name="Word">What it is, in words made of that name. Nothing else in the game's files says it.</param>
/// <param name="Place">The place it was made for, by its name, or empty.</param>
/// <param name="Number">Which it is of those with the same word and place, from 1.</param>
public sealed record MapEffect(string Actor, string Word, string Place, int Number)
{
    public string Label => Word + (Number > 1 ? $" {Number}" : "") + (Place.Length > 0 ? $", {Place}" : "");

    public EffectSeen Seen => MapEffects.Tried.GetValueOrDefault(Actor);

    public string SeenWords => Seen switch
    {
        EffectSeen.Shows when MapEffects.Shown.TryGetValue(Actor, out string? what) => $"Seen in the game in another place's map: {what}.",
        EffectSeen.Shows => "Seen in the game: it shows in another place's map too.",
        EffectSeen.ShowsNothing => "Seen in the game: it shows nothing in another place's map.",
        _ => "Not tried in another place's map. It may show nothing there.",
    };
}

/// <summary>
/// The effects of a map as markers in its scene, and all of the game's for the Game Library. Particles are not drawn: a marker
/// says where an effect is and what it is called.
/// </summary>
public static partial class MapEffects
{
    /// <summary>The node of a map's scene that holds them, and what kind of marker they are (<see cref="MapGroups.MarkerMeta"/>).</summary>
    public const string Group = "Effects", Kind = "effect";

    /// <summary>On a marker: the effect's name in the game. On the map: the game's effects were put there, so one that is gone was deleted.</summary>
    public const string ActorMeta = "ocarina_effect", FilledMeta = "ocarina_effects";

    /// <summary>What was seen in the game on 2026-12-30, each placed upright in Kokiri Forest. The first is of that forest, and stood elsewhere in it.</summary>
    public static readonly IReadOnlyDictionary<string, EffectSeen> Tried = new Dictionary<string, EffectSeen>(StringComparer.Ordinal)
    {
        ["EftLoc_KokiriForest_WaterFall_DryIce_00"] = EffectSeen.Shows,
        ["EftLoc_DeathMtTrail_Kakariko_Fire_00"] = EffectSeen.Shows,
        ["EftLoc_FairyFountain_DryIce_00"] = EffectSeen.Shows,
        ["EftLoc_SageRoom_LightPillar_00"] = EffectSeen.Shows,
        ["EftLoc_GreatFairyFountain_WaterFall_00"] = EffectSeen.Shows,
        ["EftLoc_DeathMtCrater_LavaFall_A_01"] = EffectSeen.Shows,
        ["EftLoc_HrlCity_TimeTemple_LightShaft_00"] = EffectSeen.Shows,
        ["EftLoc_InsideGanonCastle_SageRoom_Fire_00"] = EffectSeen.Shows,
        ["EftLoc_GoronCity_SteamSmoke_00"] = EffectSeen.Shows,
        ["EftLoc_IceCavern_Aurora"] = EffectSeen.ShowsNothing,
    };

    /// <summary>What was seen, where the word made of an effect's name has one think of something else.</summary>
    public static readonly IReadOnlyDictionary<string, string> Shown = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["EftLoc_DeathMtTrail_Kakariko_Fire_00"] = "a wide red light with low mist, and no flame",
    };

    public static bool IsEffect(string actor) => ActorList.Category(actor) == "effect";

    /// <summary>Every effect the game has, by what it is and then by place. Only the names of files are read.</summary>
    public static List<MapEffect> All(DumpFolder dump) => Named(dump.Files("Pack/Actor", "Eft*").Select(file => file[(file.LastIndexOf('/') + 1)..])
        .Where(file => file.Contains(".pack", StringComparison.Ordinal)).Select(file => file[..file.IndexOf(".pack", StringComparison.Ordinal)]).Where(IsEffect));

    /// <summary>Effects with their words, numbered where several have the same.</summary>
    public static List<MapEffect> Named(IEnumerable<string> actors) =>
        [.. actors.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).Select(actor => (Actor: actor, Words: Words(actor))).GroupBy(item => item.Words)
            .SelectMany(same => same.Select((item, at) => new MapEffect(item.Actor, item.Words.Word, item.Words.Place, at + 1)))
            .OrderBy(effect => effect.Word, StringComparer.Ordinal).ThenBy(effect => effect.Place, StringComparer.Ordinal).ThenBy(effect => effect.Number)];

    /// <summary>The placements of a map that are effects and can be told apart.</summary>
    public static List<ActorPlacement> In(IEnumerable<ActorPlacement> placements) =>
        [.. placements.Where(placement => placement.Hash != 0 && IsEffect(placement.Gyaml)).GroupBy(placement => placement.Hash).Where(same => same.Count() == 1)
            .Select(same => same.Single()).OrderBy(placement => placement.Gyaml, StringComparer.Ordinal).ThenBy(placement => placement.Hash)];

    /// <summary>What an effect is and where it is for, by its name.</summary>
    public static (string Word, string Place) Words(string actor)
    {
        string name = Before().Replace(actor, ""), place = "";
        int first = int.MaxValue;
        // (the first place in a name is whose it is: others are what it is seen toward. Longer names are first in the list)
        foreach (var (part, called) in Places)
        {
            int at = name.IndexOf(part, StringComparison.Ordinal);
            if (at < 0) continue;
            name = name.Replace(part, new string('_', part.Length), StringComparison.Ordinal);
            if (at < first) (first, place) = (at, called);
        }
        foreach (var (part, word) in Kinds)
            if (part.Split('+').All(needed => name.Contains(needed, StringComparison.OrdinalIgnoreCase))) return (word, place);
        // What is left of the name, as words.
        string left = Gaps().Replace(string.Join(' ', name.Split('_', StringSplitOptions.RemoveEmptyEntries).Where(part => part.Length > 1 && !part.All(char.IsAsciiDigit))), " ").ToLowerInvariant();
        return (left.Length > 0 ? char.ToUpperInvariant(left[0]) + left[1..] : "Effect", place);
    }

    [GeneratedRegex("^Eft[A-Za-z]*_")]
    private static partial Regex Before();

    [GeneratedRegex("(?<=[a-z])(?=[A-Z])")]
    private static partial Regex Gaps();

    /// <summary>Parts of a name and what they are called. The first that is there counts; a plus joins parts that are needed together.</summary>
    static readonly (string Part, string Word)[] Kinds =
    [
        ("Remove2d", "Clear air"), ("2dVolumeRemove", "Clear air"), ("Aurora", "Aurora"), ("LightPillar", "Pillar of light"), ("LightShaft", "Shaft of light"), ("Barrier+Light", "Light of a barrier"),
        ("Lightning", "Lightning"), ("Thunder", "Lightning"), ("Sandstorm", "Sandstorm"), ("SandFall", "Falling sand"), ("SandFog", "Haze of sand"), ("Wind", "Wind"),
        ("Firefly", "Fireflies"), ("Insect", "Insects"), ("Fish", "Shoal of fish"), ("LeafDrop", "Falling leaves"), ("Leaf", "Leaves"),
        ("LavaFall+Top", "Top of a lava fall"), ("LavaFall", "Lava fall"), ("Lava", "Lava"),
        ("WaterFall+DryIce", "Waterfall mist"), ("WaterFall+Fog", "Waterfall mist"), ("WaterFall+Mist", "Waterfall mist"), ("WaterFall+Basin", "Foot of a waterfall"), ("WaterFall+Bottom", "Foot of a waterfall"), ("WaterFall", "Waterfall"),
        ("WhirlPoolSplash", "Splash of a whirlpool"), ("WhirlPool", "Whirlpool"), ("Splash", "Splash"), ("Ripple", "Ripples"), ("WaterDrop", "Water drops"), ("WaterFlow", "Running water"), ("WaterSlope", "Running water"), ("WaterStream", "Running water"), ("WaterPlane", "Water"),
        ("PoisonBog", "Poison bubbles"), ("Bubble", "Bubbles"), ("Steam", "Steam"), ("Smoke", "Smoke"), ("Smk", "Smoke"), ("Volcano", "Volcano"),
        ("Snow+EnvEffect", "Snow in the air"), ("Snow+CameraEnv", "Snow in the air"), ("Cloud", "Clouds"), ("2dVolume", "Haze"), ("DryIce", "Low mist"), ("Mist", "Mist"), ("Fog", "Fog"),
        ("CameraEnv", "Air around the view"), ("EnvFx", "Air"), ("EnvEffect", "Air"), ("EnvSpark", "Sparks"), ("ShaftDust", "Dust"),
        ("GlassOfTruth", "Floor for the Lens of Truth"), ("SongOf", "Song"), ("ZeldaMagic", "Zelda's magic"), ("Crystal", "Crystal"), ("Fire", "Fire"), ("BlueLight", "Blue light"), ("Light", "Light"),
    ];

    /// <summary>The places as the names of effects write them, with the game's own slips.</summary>
    static readonly (string Part, string Called)[] Places =
    [
        ("InsideTheDekuTree", "Inside the Deku Tree"), ("DekunoKiSama", "Great Deku Tree"), ("DekuTree", "Great Deku Tree"),
        ("InsideGanonCastle", "Inside Ganon's Castle"), ("CrumblingGanonCastle", "Ganon's Castle"), ("GanonCastle", "Ganon's Castle"), ("GannonCastle", "Ganon's Castle"), ("FinalBattleField", "The last battle"),
        ("DeathMountainTrail", "Death Mountain Trail"), ("DeathMtTrail", "Death Mountain Trail"), ("DeathMtCrater", "Death Mountain Crater"), ("DeathMountain", "Death Mountain"), ("DeathMt", "Death Mountain"),
        ("DodongoCavern", "Dodongo's Cavern"), ("DodongoCave", "Dodongo's Cavern"), ("DodongoBoss", "Dodongo's Cavern"), ("DesertColossus", "Desert Colossus"), ("GoronCity", "Goron City"),
        ("KakarikoVillage", "Kakariko Village"), ("Kakariko", "Kakariko Village"), ("KokiriForest", "Kokiri Forest"), ("Kokiri", "Kokiri Forest"), ("LostForest", "Lost Woods"), ("SacredForestMeadow", "Sacred Forest Meadow"),
        ("HyruleCastle", "Hyrule Castle"), ("HyrlueCastle", "Hyrule Castle"), ("HrlCastle", "Hyrule Castle"), ("HrlCatsle", "Hyrule Castle"), ("HrlCity", "Castle town"), ("Market", "Castle town"),
        ("HyruleField", "Hyrule Field"), ("HrlField", "Hyrule Field"), ("Hyrule", "Hyrule Field"), ("ZoraDomain", "Zora's Domain"), ("ZoraRiver", "Zora's River"), ("ZoraFountain", "Zora's Fountain"), ("LakeHylia", "Lake Hylia"),
        ("DampeGrave", "Dampé's grave"), ("DampeRace", "Dampé's grave"), ("RoyalFamilyTomb", "Royal Family's Tomb"), ("RoyalFamily", "Royal Family's Tomb"), ("Graveyard", "Graveyard"), ("BottomOfTheWell", "Bottom of the Well"),
        ("ForestTemple", "Forest Temple"), ("FireTemple", "Fire Temple"), ("WaterTemple", "Water Temple"), ("ShadowTemple", "Shadow Temple"), ("SpiritTemple", "Spirit Temple"), ("TempleOfTime", "Temple of Time"), ("TimeTemple", "Temple of Time"),
        ("SageRoom", "Chamber of Sages"), ("GerudoFortress", "Gerudo's Fortress"), ("GerudoTrainingGround", "Gerudo Training Ground"), ("GerudoValley", "Gerudo Valley"), ("HountedWasteland", "Haunted Wasteland"), ("IceCavern", "Ice Cavern"),
        ("GreatFairyFountain", "Great Fairy's Fountain"), ("FairyFountain", "Fairy's Fountain"), ("HideHole", "A hiding hole"), ("HidingHole", "A hiding hole"),
    ];
}
