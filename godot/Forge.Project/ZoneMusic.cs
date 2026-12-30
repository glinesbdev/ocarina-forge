using OcarinaForge.Import;
using static OcarinaForge.Project.LongshotPackage;

namespace OcarinaForge.Project;

/// <summary>
/// A trigger area with one of the game's pieces in it, made as the game makes its own: an <c>Area</c> for each box, and one of
/// its music actors, which links to them (<c>docs/formats/sounds.md</c>, "Zones with their own music"). All of it goes in one
/// file of the map, the static one, as a link does not reach into another.
/// </summary>
public static class ZoneMusic
{
    /// <summary>The metadata of an area's node with the actor that plays in it: <c>BGM_Shop_KokiriForest</c>.</summary>
    public const string Meta = "ocarina_zone_music";

    /// <summary>How far above the first box the actor stands, in metres: as in the one that was seen in the game.</summary>
    const float Above = 4;

    /// <summary>The game's zones that can be put into an area: those it has with areas alone, and that Forge knows the sound of.</summary>
    public static IEnumerable<MusicZone> Offered(GameMusic music) => music.Zones.Where(zone => Refuse(zone) is null);

    /// <summary>Why one of the game's zones is not offered, in words that follow its name, or null when it is.</summary>
    public static string? Refuse(MusicZone zone) =>
        !zone.Alone ? "the game never plays it by an area alone: it comes through a door, or along a path"
        : zone.Piece.Parts.Count == 0 && !IsSilence(zone) ? "what it plays was not found in your game files" : null;

    /// <summary>Whether a zone is there to have no music in it.</summary>
    public static bool IsSilence(MusicZone zone) => zone.Actor == "BGM_Silence";

    /// <summary>Finds an offered zone by its words, or by the game's name for it.</summary>
    /// <exception cref="InvalidOperationException">There is none, or it cannot be in an area. The message says so.</exception>
    public static MusicZone Find(GameMusic music, string name)
    {
        var zone = music.Zones.FirstOrDefault(zone => zone.Actor == name || string.Equals(MusicWords.Of(zone.Actor), name, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException($"The game has no piece for an area called {name}. Type a part of its name and choose from the list.");
        return Refuse(zone) is { } why ? throw new InvalidOperationException($"{MusicWords.Of(zone.Actor)} cannot be in an area: {why}.") : zone;
    }

    /// <summary>Adds an area's music to a map.</summary>
    /// <param name="modId">The mod, which the hashes are made from with the node's path, to be the same at every export.</param>
    /// <param name="target">The map's static file, or its only one.</param>
    /// <param name="path">The area's node, to speak of it by.</param>
    /// <param name="boxes">Its boxes: the middle of each, and its size as the scale.</param>
    /// <param name="used">The hashes that are taken.</param>
    /// <returns>Why it is not in the mod, or null when it is.</returns>
    public static string? Add(DumpFolder dump, string modId, string target, string path, string actor, IReadOnlyList<ExitPose> boxes,
        HashSet<ulong> used, Dictionary<string, List<PlacementAddition>> additions)
    {
        if (!actor.StartsWith(GameMusic.Prefix, StringComparison.Ordinal) || !dump.Files("Pack/Actor", actor + ".pack*").Any())
            return $"the game has no music for an area called {actor}. Choose it again in the Inspector";
        if (boxes.Count == 0) return "it has no box to be heard in";
        if (!additions.TryGetValue(target, out var list)) additions.Add(target, list = []);
        ulong own = Hash("music");
        var links = new List<object?>();
        for (int i = 0; i < boxes.Count; i++)
        {
            ulong area = Hash($"area {i}");
            // (with no form named, an area is a box)
            list.Add(new PlacementAddition(area, MapGroups.TriggerActor, boxes[i].Translate, boxes[i].Rotate, boxes[i].Scale));
            links.Add(new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["Dst"] = new BymlU64(area), ["Gyaml"] = "Reference", ["Name"] = "Reference", ["Src"] = new BymlU64(own),
            });
        }
        var at = boxes[0].Translate;
        list.Add(new PlacementAddition(own, actor, [at[0], at[1] + Above, at[2]], [0, 0, 0], [1, 1, 1],
            Extra: new Dictionary<string, object?>(StringComparer.Ordinal) { ["Links"] = links }));
        return null;

        ulong Hash(string part) => NewPlacements.NewHash($"{modId}\n{target}\n{path}\n{part}", used);
    }
}
