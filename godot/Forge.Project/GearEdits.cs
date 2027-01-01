using System.Text.Json.Nodes;
using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>What is different of a sword or a shield of the author's own, beside what every item has (<see cref="OwnItemEdits"/>).</summary>
/// <param name="Strength">How much a sword takes off, or null for the game's.</param>
/// <param name="Reach">How far from Link's hand a sword hits, in metres, or null where nobody chose it.</param>
/// <param name="Worn">Who wears it: <see cref="ByYoung"/>, <see cref="ByGrown"/>, <see cref="ByBoth"/>, or empty for who wears the game's.</param>
/// <param name="Square">The game's sword or shield whose square it is in too, or empty for one where the game has nothing.</param>
/// <param name="Sheath">The pictures the author gave the sheath of a sword that looks like one of the game's.</param>
/// <param name="Fits">Young Link holds a shield on his arm that is made from one too large for him (<see cref="GearFacts.Large"/>).</param>
public sealed record GearEdits(int? Strength, double? Reach, string Worn, string Square, ActorLook Sheath, bool Fits)
{
    /// <summary>The keys of <see cref="OwnItems.File"/>.</summary>
    public const string StrengthKey = "strength", ReachKey = "reach", WornKey = "wornBy", SquareKey = "square", SheathKey = "sheath", FitsKey = "fitsYoung";

    public const string ByYoung = "young", ByGrown = "grownUp", ByBoth = "both";

    /// <summary>The most a sword can take off: more than any enemy of the game's has.</summary>
    public const int MostStrength = 100;

    public const double LeastReach = 0.3, MostReach = 10;

    /// <summary>What an item's file says. A value that cannot be is as if it were not there, and is said.</summary>
    /// <exception cref="InvalidDataException">The file could not be read.</exception>
    public static GearEdits Read(string projectDir, string id, ICollection<string>? warnings = null)
    {
        var root = OwnItems.Root(projectDir, id);
        double? Number(string key, double least, double most, bool whole)
        {
            if (root[key] is not { } node) return null;
            if (node is JsonValue value && value.TryGetValue<double>(out var number) && number >= least && number <= most && (!whole || number == Math.Floor(number))) return number;
            warnings?.Add(FormattableString.Invariant($"{OwnItems.Shown(id)}: \"{key}\" is no {(whole ? "whole number" : "number of metres")} from {least} to {most}, so it is left out."));
            return null;
        }
        string worn = OwnFolders.Text(root, WornKey), square = OwnFolders.Text(root, SquareKey);
        if (worn is not ("" or ByYoung or ByGrown or ByBoth))
        {
            warnings?.Add($"{OwnItems.Shown(id)}: \"{WornKey}\" is none of {ByYoung}, {ByGrown} and {ByBoth}, so it is left out.");
            worn = "";
        }
        return new GearEdits((int?)Number(StrengthKey, 1, MostStrength, whole: true), Number(ReachKey, LeastReach, MostReach, whole: false), worn, square,
            root[SheathKey] is JsonObject sheath ? ActorLooks.Parse(sheath) with { Mesh = null, Model = null } : ActorLook.None,
            root[FitsKey] is JsonValue fits && fits.TryGetValue<bool>(out bool so) && so);
    }

    /// <summary>Who wears it.</summary>
    public (bool Grown, bool Young) Ages(GearFacts facts) => Worn.Length == 0 ? (facts.Grown, facts.Young) : (Worn != ByYoung, Worn != ByGrown);

    /// <summary>What <see cref="WornKey"/> says for two ages.</summary>
    public static string WornBy(bool grown, bool young) => grown && young ? ByBoth : grown ? ByGrown : ByYoung;

    /// <summary>The sheath's pictures with a PNG in place of a texture, copied into the item's folder.</summary>
    /// <exception cref="InvalidOperationException">Longshot does not take the picture.</exception>
    public static ActorLook Painted(string projectDir, string id, string texture, string png, bool fromGame) =>
        ActorLooks.Painted(Read(projectDir, id).Sheath, OwnItemEdits.Pictures(projectDir, id), texture, png, fromGame, out _);

    /// <summary>How far a sword of the author's hits: what he chose, else as the game's, and with a shape of its own as far past its tip as the game's does past the game's.</summary>
    public double? ReachOf(DumpFolder dump, string projectDir, string id, GearFacts facts) => facts.Hit is not { } hit ? null : Reach ?? Usual(dump, projectDir, id, facts, hit);

    static double Usual(DumpFolder dump, string projectDir, string id, GearFacts facts, GearHit hit)
    {
        if (GearShape.Mesh(projectDir, id, GearShape.Sword) is not { } mesh || GearModel.Of(dump, facts.From) is not { } model) return hit.Reach;
        return Math.Round(Math.Clamp(hit.Reach + mesh.Max.Z - model.Tip, LeastReach, MostReach), 2);
    }
}
