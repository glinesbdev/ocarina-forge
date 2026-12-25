using OcarinaForge.Project;
using Xunit;

namespace OcarinaForge.Project.Tests;

[Trait("Area", "Maps")]
public sealed class CollisionWarningsTests
{
    const string File = "Phive/StaticCompoundBody/Market/Zz01.bphsc.zs";
    const string Room = "Actors/Zz01/Prefab_Well_Room_A_13";

    static string Shared(string actor) => $"{File}: {actor} has no collision in this file to copy, and bringing it "
        + "from another map failed: its shape, a hknpConvexShape, uses data it shares with others";

    [Fact]
    public void ActorsFailingForOneReasonShareOneWarning()
    {
        var warnings = CollisionWarnings.CopyFailed([
            ($"{Room}/Furnishing/Land_Candle_c1", "Land_Candle", Shared("Land_Candle")),
            ($"{Room}/Pickups/Obj_TBox_c2", "Obj_TBox", Shared("Obj_TBox")),
            ($"{Room}/Furnishing/Land_Candle_c3", "Land_Candle", Shared("Land_Candle")),
            ("Actors/Zz01/Prefab_Well_Room_A_01/Furnishing/Land_Candle_c4", "Land_Candle", Shared("Land_Candle")),
            // Another reason, had by one actor alone, keeps its own line.
            ($"{Room}/Occupants/Leaf_c5", "Leaf", $"{File}: Leaf has no collision in this file to copy, and bringing it "
                + "from another map failed: this part of the map does not describe the data of its shape"),
        ]);

        Assert.Equal(2, warnings.Count);
        Assert.Equal($"4 new actors get no baked collision, because Forge cannot copy them ({Shared("it")}): "
            + $"Land_Candle x3, Obj_TBox, under Actors/Zz01/Prefab_Well_Room_A_01, {Room}.", warnings[0]);
        Assert.Equal($"{Room}/Occupants/Leaf_c5: it gets no baked collision, because Forge cannot copy it ({File}: Leaf "
            + "has no collision in this file to copy, and bringing it from another map failed: this part of the map "
            + "does not describe the data of its shape).", warnings[1]);
    }
}
