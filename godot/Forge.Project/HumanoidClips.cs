using System.Text.RegularExpressions;

namespace OcarinaForge.Project;

/// <summary>
/// A humanoid's clips (a Mixamo rig, or any rig Godot's importer maps to its humanoid profile with a BoneMap) put on a
/// game character: which humanoid bone drives which of the game's. The game's people share their main bones' names
/// (Malon, Kokiri, Gorons, Hylians, Gerudo, Zoras: all 51 here), so one map serves them all.
/// </summary>
public static partial class HumanoidClips
{
    /// <summary>Each humanoid bone (Mixamo's name, without its prefix) and the game's bone it drives.</summary>
    public static readonly IReadOnlyList<(string Humanoid, string Game)> Map = Build();

    /// <summary>The game's bones a character must have to take a humanoid clip: the body, without fingers or toes.</summary>
    public static readonly IReadOnlyList<string> Body =
    [
        "Skl_Root", "Spine_1", "Spine_2", "Neck", "Head", "Clavicle_L", "Arm_1_L", "Arm_2_L", "Wrist_L", "Clavicle_R",
        "Arm_1_R", "Arm_2_R", "Wrist_R", "Leg_1_L", "Leg_2_L", "Ankle_L", "Leg_1_R", "Leg_2_R", "Ankle_R",
    ];

    /// <summary>The game's bone whose movement a humanoid clip's hips give: the character's place and height.</summary>
    public const string Root = "Skl_Root";

    static List<(string, string)> Build()
    {
        var map = new List<(string, string)>
        {
            ("Hips", Root), ("Spine", "Spine_1"), ("Spine2", "Spine_2"), ("Neck", "Neck"), ("Head", "Head"),
        };
        foreach (var (side, s) in new[] { ("Left", "L"), ("Right", "R") })
        {
            map.Add(($"{side}Shoulder", $"Clavicle_{s}"));
            map.Add(($"{side}Arm", $"Arm_1_{s}"));
            map.Add(($"{side}ForeArm", $"Arm_2_{s}"));
            map.Add(($"{side}Hand", $"Wrist_{s}"));
            map.Add(($"{side}UpLeg", $"Leg_1_{s}"));
            map.Add(($"{side}Leg", $"Leg_2_{s}"));
            map.Add(($"{side}Foot", $"Ankle_{s}"));
            map.Add(($"{side}ToeBase", $"Toe_{s}"));
            foreach (var (finger, letter) in new[] { ("Thumb", "A"), ("Index", "B"), ("Middle", "C"), ("Ring", "D"), ("Pinky", "E") })
                for (int joint = 1; joint <= 3; joint++)
                    map.Add(($"{side}Hand{finger}{joint}", $"Finger_{letter}_{joint}_{s}"));
        }
        return map;
    }

    static readonly HashSet<string> Known = Map.Select(item => item.Humanoid).Append("Spine1").ToHashSet(StringComparer.Ordinal);

    /// <summary>Godot's humanoid profile (<c>SkeletonProfileHumanoid</c>) names, as Mixamo's.</summary>
    static readonly Dictionary<string, string> Profile = BuildProfile();

    static Dictionary<string, string> BuildProfile()
    {
        var profile = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Hips"] = "Hips", ["Spine"] = "Spine", ["Chest"] = "Spine1", ["UpperChest"] = "Spine2", ["Neck"] = "Neck",
            ["Head"] = "Head",
        };
        foreach (var side in new[] { "Left", "Right" })
        {
            profile[$"{side}Shoulder"] = $"{side}Shoulder";
            profile[$"{side}UpperArm"] = $"{side}Arm";
            profile[$"{side}LowerArm"] = $"{side}ForeArm";
            profile[$"{side}Hand"] = $"{side}Hand";
            profile[$"{side}UpperLeg"] = $"{side}UpLeg";
            profile[$"{side}LowerLeg"] = $"{side}Leg";
            profile[$"{side}Foot"] = $"{side}Foot";
            profile[$"{side}Toes"] = $"{side}ToeBase";
            profile[$"{side}ThumbMetacarpal"] = $"{side}HandThumb1";
            profile[$"{side}ThumbProximal"] = $"{side}HandThumb2";
            profile[$"{side}ThumbDistal"] = $"{side}HandThumb3";
            foreach (var (finger, as_) in new[] { ("Index", "Index"), ("Middle", "Middle"), ("Ring", "Ring"), ("Little", "Pinky") })
            {
                profile[$"{side}{finger}Proximal"] = $"{side}Hand{as_}1";
                profile[$"{side}{finger}Intermediate"] = $"{side}Hand{as_}2";
                profile[$"{side}{finger}Distal"] = $"{side}Hand{as_}3";
            }
        }
        return profile;
    }

    [GeneratedRegex("^mixamorig[0-9]*[:_]")]
    private static partial Regex MixamoPrefix();

    /// <summary>
    /// The humanoid bone a rig's bone is (Mixamo's name), or null: a Mixamo name with its prefix (<c>mixamorig:</c>, which
    /// Godot's import makes <c>mixamorig_</c>), or a name of Godot's humanoid profile, as a BoneMap gives a rig.
    /// </summary>
    public static string? Humanoid(string bone)
    {
        string plain = MixamoPrefix().Replace(bone, "");
        if (plain != bone) return Known.Contains(plain) ? plain : null;
        return Profile.TryGetValue(bone, out var mapped) ? mapped : Known.Contains(bone) ? bone : null;
    }

    /// <summary>Whether a rig is a humanoid's: its hips, spine, both upper arms and both upper legs are named as one's.</summary>
    public static bool IsHumanoid(IEnumerable<string> bones)
    {
        var named = bones.Select(Humanoid).OfType<string>().ToHashSet(StringComparer.Ordinal);
        return new[] { "Hips", "Spine", "LeftArm", "RightArm", "LeftUpLeg", "RightUpLeg" }.All(named.Contains);
    }

    /// <summary>
    /// For each of the game's bones the character has (<paramref name="has"/>), the index of the rig's bone that drives it.
    /// A rig with no second chest bone (Godot's profile without UpperChest) drives <c>Spine_2</c> with its chest.
    /// </summary>
    public static Dictionary<string, int> Match(IReadOnlyList<string> bones, Func<string, bool> has)
    {
        var byHumanoid = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < bones.Count; i++)
            if (Humanoid(bones[i]) is { } humanoid) byHumanoid.TryAdd(humanoid, i);
        if (!byHumanoid.ContainsKey("Spine2") && byHumanoid.TryGetValue("Spine1", out int chest)) byHumanoid["Spine2"] = chest;
        var match = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var (humanoid, game) in Map)
            if (has(game) && byHumanoid.TryGetValue(humanoid, out int index)) match[game] = index;
        return match;
    }

    /// <summary>The body bones (<see cref="Body"/>) a character lacks, so a humanoid clip cannot be put on it.</summary>
    public static List<string> MissingBody(Func<string, bool> has) => Body.Where(bone => !has(bone)).ToList();
}
