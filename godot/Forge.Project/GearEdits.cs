using System.Text.Json.Nodes;
using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>What is different of a sword, a shield or a tunic of the author's own, beside what every item has (<see cref="OwnItemEdits"/>).</summary>
/// <param name="Strength">How much a sword takes off, or null for the game's.</param>
/// <param name="Reach">How far from Link's hand a sword hits, in metres, or null where nobody chose it.</param>
/// <param name="Worn">Who wears it: <see cref="ByYoung"/>, <see cref="ByGrown"/>, <see cref="ByBoth"/>, or empty for who wears the game's.</param>
/// <param name="Square">The game's sword, shield or tunic whose square it is in too, or empty for one where the game has nothing.</param>
/// <param name="Sheath">The pictures the author gave the sheath of a sword that looks like one of the game's.</param>
/// <param name="Fits">Young Link holds a shield on his arm that is made from one too large for him (<see cref="GearFacts.Large"/>).</param>
public sealed record GearEdits(int? Strength, double? Reach, string Worn, string Square, ActorLook Sheath, bool Fits)
{
    /// <summary>It is in front of the game's in its square, so that Link finds it there and not the game's while he has both.</summary>
    public bool Before { get; init; }

    /// <summary>What a tunic does and does not, by <see cref="TunicEffect.Key"/>, where the author said so. What is not there is as in the one it is made from.</summary>
    public IReadOnlyDictionary<string, bool> Effects { get; init; } = new Dictionary<string, bool>();

    /// <summary>The colours of a tunic's cloth, by the game's pictures they take the place of.</summary>
    public IReadOnlyDictionary<string, string> Colours { get; init; } = new Dictionary<string, string>();

    /// <summary>The keys of <see cref="OwnItems.File"/>.</summary>
    public const string StrengthKey = "strength", ReachKey = "reach", WornKey = "wornBy", SquareKey = "square", SheathKey = "sheath", FitsKey = "fitsYoung", BeforeKey = "before", ColoursKey = "colours";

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
            Yes(FitsKey) is true)
        {
            Before = Yes(BeforeKey) is true,
            Effects = GearTunic.Effects.Select(effect => (effect.Key, So: Yes(effect.Key))).Where(effect => effect.So is not null).ToDictionary(effect => effect.Key, effect => effect.So!.Value, StringComparer.Ordinal),
            Colours = ClothPicture.Read(root[ColoursKey], OwnItems.Shown(id), warnings),
        };

        bool? Yes(string key)
        {
            if (root[key] is not { } node) return null;
            if (node is JsonValue value && value.TryGetValue<bool>(out bool so)) return so;
            warnings?.Add($"{OwnItems.Shown(id)}: \"{key}\" is neither true nor false, so it is left out.");
            return null;
        }
    }

    /// <summary>Who wears it.</summary>
    public (bool Grown, bool Young) Ages(GearFacts facts) => Worn.Length == 0 || facts.Kind == GearKind.Tunic ? (facts.Grown, facts.Young) : (Worn != ByYoung, Worn != ByGrown);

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
