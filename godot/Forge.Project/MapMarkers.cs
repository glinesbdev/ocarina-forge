using System.Text.RegularExpressions;

namespace OcarinaForge.Project;

/// <summary>
/// The block of a marker on the game's map: a picture at a place of a map, an actor, a trigger area or Link, by a name of its own.
/// A class of its own because the catalogs (<see cref="Blocks"/>, <see cref="BlockEvents"/>) are made from it.
/// </summary>
public static partial class MapMarkers
{
    public const string Kind = "marker";

    /// <summary>The picture of a new marker: the game's own of a chest.</summary>
    public const string UsualIcon = "MapIconTreasure_00";

    /// <summary>The longest name: it is a part of the name Longshot knows the marker by, with the page of the map.</summary>
    public const int LongestName = 24;

    /// <summary>The longest words under a marker: more of them would cover the map.</summary>
    public const int LongestCaption = 40;

    public static readonly BlockKind Puts = new(Kind, "put a marker on the map", "layer(name).add({ id, at, icon }) and pageAt(position) of longshot/map; its words are a MapAnchor of longshot/ui", "map.draw, ui.hud with words", BlockStatus.Preview,
        "Run in Longshot's fake game, not in a game yet. On the map of the pause menu and on the minimap, its words on the pause menu's only. It is not in the save: it is gone when the game is started again, and at the title screen.");

    public static readonly (string Kind, string Words, BlockKind Block)[] ActionKinds = [(Kind, Puts.Title, Puts)];

    public static readonly (string Op, string Words)[] Ways = [("", "put it"), ("remove", "take it away")];

    /// <summary>Where a marker is put (<see cref="BlockAction.Which"/>): the words the choice shows.</summary>
    public static readonly (string Id, string Words)[] Places =
        [("point", "at a point of a map"), ("area", "at a trigger area"), ("event", "at the event's actor"), ("dealer", "at who dealt the hit"), ("nearest", "at the nearest to Link of"), ("link", "where Link is")];

    /// <summary>What there is to choose from in a rule with this trigger.</summary>
    public static string[] PlacesFor(string trigger) => ["point", "area", .. SoundBlocks.ActorsFor(trigger), "link"];

    [GeneratedRegex(@"^[A-Za-z][A-Za-z0-9_ ]*$")] private static partial Regex Name();
    [GeneratedRegex(@"^[A-Za-z0-9_]{1,55}$")] private static partial Regex GameName();

    public static bool IsName(string name) => name.Length <= LongestName && Name().IsMatch(name);

    /// <summary>Whether a picture is a file of the project, and not one of the game's by its name.</summary>
    public static bool OwnPicture(string icon) => icon.StartsWith("res://", StringComparison.Ordinal);

    /// <summary>What is wrong with a marker's picture in a box, or null.</summary>
    public static string? IconProblem(string icon) => icon.Length == 0 || (OwnPicture(icon) ? icon.EndsWith(".png", StringComparison.OrdinalIgnoreCase) : GameName().IsMatch(icon)) ? null
        : "the picture is one of the game's by its name, such as MapIconTreasure_00, or a .png file of your project: pick one from the list, or drag one here from FileSystem.";

    /// <summary>Where a picture of the project's is in the mod.</summary>
    public static string InMod(string picture) => "icons/markers/" + System.IO.Path.GetFileName(OwnScreens.PictureFile(picture));

    /// <summary>Whether one of the game's pictures is only the shadow of another, which the game draws under it by itself.</summary>
    public static bool IsShadow(string icon) => ShadowName().IsMatch(icon);
    [GeneratedRegex(@"Sh_\d+$")] private static partial Regex ShadowName();
}
