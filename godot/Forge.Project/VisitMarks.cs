namespace OcarinaForge.Project;

/// <summary>
/// The game's mark that Link was in a place (<c>IsVisitLocation.KokiriForest</c>). Without it the pause menu has no map of the place,
/// and so none of a mod's markers either. The game sets it in the scene of his first arrival, which does not play where a mod takes
/// him. (The Lost Woods and two other places have no such scene: there it comes with the name on the screen.)
/// Seen in the game on 2026-12-30: the mark alone opens the map.
/// </summary>
public static class VisitMarks
{
    /// <summary>
    /// The script's functions. A map is named for its place, with the age and the like after it. That holds for each of the game's
    /// maps that has a mark; a stage of a boss and a map of the mod's own have none, and nothing is done.
    /// </summary>
    public static readonly string[] Code =
    [
        "// The place a map is of: \"KokiriForest\" for \"KokiriForest_Child\".",
        "function placeOf(map: string) {",
        "  return map.replace(/_Alternative$/, \"\").replace(/_(Child|Adult)$/, \"\");",
        "}",
        "// Marks the place of a map as one Link was in, as his first arrival does: without it the pause menu has no map of it. In play only.",
        "function visited(map: string) {",
        "  const mark = `IsVisitLocation.${placeOf(map)}`;",
        "  if (flags.has(mark) && flags.get(mark) !== 1) flags.set(mark, 1);",
        "}",
    ];
}
