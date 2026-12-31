using System.Text.RegularExpressions;
using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

/// <summary>What the game's effects are called, and which of them are listed (<see cref="MapEffects"/>).</summary>
[Trait("Area", "Visuals")]
public sealed class MapEffectsTests
{
    [Theory]
    [InlineData("EftLoc_KokiriForest_WaterFall_DryIce_00", "Waterfall mist", "Kokiri Forest")]
    [InlineData("EftLoc_DeathMtTrail_Kakariko_Fire_00", "Fire", "Death Mountain Trail")]
    [InlineData("EftLoc_FairyFountain_DryIce_00", "Low mist", "Fairy's Fountain")]
    [InlineData("EftLoc_SageRoom_LightPillar_00", "Pillar of light", "Chamber of Sages")]
    [InlineData("EftLoc_IceCavern_Aurora", "Aurora", "Ice Cavern")]
    // A place whose name has another kind in it is not that kind.
    [InlineData("EftLoc_FireTemple_LargeRoom_EnvFx_00", "Air", "Fire Temple")]
    [InlineData("EftLoc_WaterTemple_WhirlPool_00", "Whirlpool", "Water Temple")]
    [InlineData("Eftloc_GoronCity_RiseSmoke_02", "Smoke", "Goron City")]
    [InlineData("EftLoci_WallWaterRipple_Shallow_S_00", "Ripples", "")]
    [InlineData("EftLoc_HrlField_Firefly_01", "Fireflies", "Hyrule Field")]
    // The first place is whose it is.
    [InlineData("EftLoc_HrlField_GannonCastle_Cloud_00", "Clouds", "Hyrule Field")]
    // What no word is known for is its own name.
    [InlineData("EftLoc_Made_UpThing_00", "Made up thing", "")]
    [InlineData("EftLoc_GerudoValley_00", "Effect", "Gerudo Valley")]
    public void AnEffectIsCalledWhatItsNameSays(string actor, string word, string place) => Assert.Equal((word, place), MapEffects.Words(actor));

    [Fact]
    public void ThoseWithTheSameWordsAreNumbered()
    {
        var named = MapEffects.Named(["EftLoc_KokiriForest_Fog_01", "EftLoc_KokiriForest_MidFog_00", "EftLoc_KokiriForest_Fog_01", "EftLoc_HyruleField_Fog_00"]);
        Assert.Equal(["Fog, Hyrule Field", "Fog, Kokiri Forest", "Fog 2, Kokiri Forest"], named.Select(effect => effect.Label));
    }

    [Fact]
    public void WhatWasSeenIsSaidAndTheRestWasNotTried()
    {
        Assert.Equal([EffectSeen.Shows, EffectSeen.ShowsNothing, EffectSeen.NotTried],
            new[] { "EftLoc_SageRoom_LightPillar_00", "EftLoc_IceCavern_Aurora", "EftLoc_ZoraDomain_DryIce_00" }.Select(actor => MapEffects.Named([actor]).Single().Seen));
    }

    [Fact]
    public void WhatLooksLikeSomethingElseThanItsNameIsSaid()
    {
        Assert.All(MapEffects.Shown.Keys, actor => Assert.Equal(EffectSeen.Shows, MapEffects.Tried[actor]));
        Assert.Equal("Seen in the game in another place's map: a wide red light with low mist, and no flame.",
            MapEffects.Named(["EftLoc_DeathMtTrail_Kakariko_Fire_00"]).Single().SeenWords);
    }

    [Fact]
    public void TheGamesEffectsAreFoundByTheirFiles()
    {
        using var root = new TempFolder("forge-effects");
        var dump = DumpFolder.Open(SyntheticDump.Write(root.Path));
        string folder = Path.Combine(dump.Romfs, "Pack", "Actor");
        Directory.CreateDirectory(folder);
        foreach (string file in new[] { "EftLoc_ZoraDomain_DryIce_00.pack.zs", "EftLoc_ZoraDomain_Fog.pack", "Enemy_Eft.pack.zs" }) File.WriteAllBytes(Path.Combine(folder, file), []);
        Assert.Equal(["EftLoc_ZoraDomain_Fog", "EftLoc_ZoraDomain_DryIce_00"], MapEffects.All(dump).Select(effect => effect.Actor));
    }

    [Fact]
    public void OnlyEffectsThatCanBeToldApartAreInAMap()
    {
        ActorPlacement At(string actor, ulong hash) => new() { Gyaml = actor, Hash = hash };
        Assert.Equal([5ul], MapEffects.In([At("EftLoc_A", 5), At("EftLoc_B", 6), At("EftLoc_B", 6), At("EftLoc_C", 0), At("Obj_Rock", 7)]).Select(placement => placement.Hash));
    }
}
