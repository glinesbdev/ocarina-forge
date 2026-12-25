using OcarinaForge.Project;
using Xunit;

namespace OcarinaForge.Project.Tests;

[Trait("Area", "Actors")]
public class HumanoidClipsTests
{
    static readonly string[] Mixamo =
    [
        "mixamorig_Hips", "mixamorig_Spine", "mixamorig_Spine1", "mixamorig_Spine2", "mixamorig_Neck", "mixamorig_Head",
        "mixamorig_HeadTop_End", "mixamorig_LeftShoulder", "mixamorig_LeftArm", "mixamorig_LeftForeArm", "mixamorig_LeftHand",
        "mixamorig_LeftHandThumb1", "mixamorig_LeftHandThumb4", "mixamorig_RightShoulder", "mixamorig_RightArm",
        "mixamorig_RightForeArm", "mixamorig_RightHand", "mixamorig_LeftUpLeg", "mixamorig_LeftLeg", "mixamorig_LeftFoot",
        "mixamorig_LeftToeBase", "mixamorig_RightUpLeg", "mixamorig_RightLeg", "mixamorig_RightFoot", "mixamorig_RightToeBase",
    ];

    [Fact]
    public void A_mixamo_bone_is_known_by_its_name_without_the_prefix()
    {
        Assert.Equal("Hips", HumanoidClips.Humanoid("mixamorig_Hips"));
        Assert.Equal("LeftForeArm", HumanoidClips.Humanoid("mixamorig:LeftForeArm"));
        Assert.Equal("RightHandPinky2", HumanoidClips.Humanoid("mixamorig1:RightHandPinky2"));
        // (an end bone, and a name no humanoid has)
        Assert.Null(HumanoidClips.Humanoid("mixamorig_HeadTop_End"));
        Assert.Null(HumanoidClips.Humanoid("Skl_Root"));
    }

    [Fact]
    public void A_bone_of_godots_humanoid_profile_is_known_as_mixamos()
    {
        Assert.Equal("LeftArm", HumanoidClips.Humanoid("LeftUpperArm"));
        Assert.Equal("RightLeg", HumanoidClips.Humanoid("RightLowerLeg"));
        Assert.Equal("Spine1", HumanoidClips.Humanoid("Chest"));
        Assert.Equal("Spine2", HumanoidClips.Humanoid("UpperChest"));
        Assert.Equal("LeftHandThumb1", HumanoidClips.Humanoid("LeftThumbMetacarpal"));
        Assert.Equal("RightHandPinky3", HumanoidClips.Humanoid("RightLittleDistal"));
        Assert.Equal("LeftToeBase", HumanoidClips.Humanoid("LeftToes"));
    }

    [Fact]
    public void A_rig_is_a_humanoids_when_its_hips_spine_arms_and_legs_are_named_so()
    {
        Assert.True(HumanoidClips.IsHumanoid(Mixamo));
        Assert.True(HumanoidClips.IsHumanoid(["Hips", "Spine", "LeftUpperArm", "RightUpperArm", "LeftUpperLeg", "RightUpperLeg"]));
        Assert.False(HumanoidClips.IsHumanoid(Mixamo.Where(bone => bone != "mixamorig_RightUpLeg")));
        Assert.False(HumanoidClips.IsHumanoid(["Root", "Skl_Root", "Spine_1", "Arm_1_L"]));
    }

    [Fact]
    public void Each_game_bone_the_character_has_is_driven_by_its_humanoid_bone()
    {
        var game = new HashSet<string>(HumanoidClips.Map.Select(item => item.Game).Where(bone => bone != "Toe_R"));
        var match = HumanoidClips.Match(Mixamo, game.Contains);
        Assert.Equal(Array.IndexOf(Mixamo, "mixamorig_Hips"), match["Skl_Root"]);
        Assert.Equal(Array.IndexOf(Mixamo, "mixamorig_Spine2"), match["Spine_2"]);
        Assert.Equal(Array.IndexOf(Mixamo, "mixamorig_LeftForeArm"), match["Arm_2_L"]);
        Assert.Equal(Array.IndexOf(Mixamo, "mixamorig_LeftHandThumb1"), match["Finger_A_1_L"]);
        // (a bone the character lacks, and one the rig lacks, are left out)
        Assert.False(match.ContainsKey("Toe_R"));
        Assert.False(match.ContainsKey("Finger_B_1_L"));
        Assert.Empty(HumanoidClips.MissingBody(game.Contains));
    }

    [Fact]
    public void A_rig_without_an_upper_chest_drives_the_second_spine_with_its_chest()
    {
        string[] rig = ["Hips", "Spine", "Chest", "Neck", "Head", "LeftUpperArm", "RightUpperArm", "LeftUpperLeg", "RightUpperLeg"];
        var match = HumanoidClips.Match(rig, _ => true);
        Assert.Equal(2, match["Spine_2"]);
        Assert.Equal(1, match["Spine_1"]);
    }

    [Fact]
    public void A_character_without_a_humanoids_body_is_told_what_it_lacks()
    {
        var missing = HumanoidClips.MissingBody(bone => bone is "Skl_Root" or "Spine_1" or "Head");
        Assert.Contains("Arm_1_L", missing);
        Assert.Contains("Leg_1_R", missing);
        Assert.DoesNotContain("Head", missing);
    }

    /// <summary>An animation file's skeleton of one clip and three bones: their flags and the byte at 0x2D each.</summary>
    static byte[] File(params (uint Flags, byte Form)[] bones)
    {
        var file = new byte[0x300];
        "FRES    "u8.CopyTo(file);
        BitConverter.TryWriteBytes(file.AsSpan(0x58), 0x100L);
        "FSKA"u8.CopyTo(file.AsSpan(0x100));
        BitConverter.TryWriteBytes(file.AsSpan(0x100 + 0x28), 0x158L);
        BitConverter.TryWriteBytes(file.AsSpan(0x100 + 0x4C), (ushort)bones.Length);
        for (int i = 0; i < bones.Length; i++)
        {
            BitConverter.TryWriteBytes(file.AsSpan(0x158 + 0x38 * i + 0x28), bones[i].Flags);
            file[0x158 + 0x38 * i + 0x2D] = bones[i].Form;
        }
        return file;
    }

    static uint FlagsOf(byte[] file, int bone) => BitConverter.ToUInt32(file, 0x158 + 0x38 * bone + 0x28);

    [Fact]
    public void A_bone_rotated_by_a_quaternion_is_marked_so()
    {
        // (a quaternion rotation with a curve, one with a base value only, a bone with no rotation, an Euler rotation)
        var file = ActorAnimations.MarkQuaternions(File((0x1010, 4), (0x0010, 4), (0x2020, 4), (0x0E10, 6)));
        Assert.Equal(0x1010u | ActorAnimations.QuaternionFlag, FlagsOf(file, 0));
        Assert.Equal(0x0010u | ActorAnimations.QuaternionFlag, FlagsOf(file, 1));
        Assert.Equal(0x2020u, FlagsOf(file, 2));
        Assert.Equal(0x0E10u, FlagsOf(file, 3));
        // (marked again, it stays as it is)
        Assert.Equal(file, ActorAnimations.MarkQuaternions((byte[])file.Clone()));
    }

    [Fact]
    public void A_file_that_is_not_an_animation_is_left_as_it_is()
    {
        var other = new byte[0x80];
        Assert.Equal(new byte[0x80], ActorAnimations.MarkQuaternions(other));
    }
}
