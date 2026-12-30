using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

[Trait("Area", "Visuals")]
public class LightFilesTests
{
    static LightFiles Files(TempFolder folder, Func<string, Dictionary<string, object?>?>? over = null) =>
        new(DumpFolder.Open(SyntheticLight.Write(SyntheticDump.Write(folder.Path))), over);

    [Fact]
    public void AFileHasWhatItsParentsHaveBelowItsOwn()
    {
        using var folder = new TempFolder("light");
        var files = Files(folder);
        var noon = new LightValues(files.Read(SyntheticLight.PaletteFile("Meadow_Noon"))!);
        Assert.Equal(new LightColour(1, 0.5, 0.25), noon.Colour("BgDifColor"));
        Assert.Equal(1000, noon.Number("BgDifIntensity"));
        // (a layer of mist keeps the parent's colour when only its thickness is its own)
        Assert.Equal(3, noon.Number("VolumeFogParams1/EmissionDensity"));
        Assert.Equal(0.5, noon.Colour("VolumeFogParams1/EmissionColor")!.Value.G);
        Assert.False(noon.All.ContainsKey(LightFiles.Parent));
        Assert.False(files.Raw(SyntheticLight.PaletteFile("Meadow_Noon"))!.ContainsKey("BgDifIntensity"));
        Assert.Equal(1000, new LightValues(files.Read(SyntheticLight.PaletteFile("Parent"))!).Number("BgDifIntensity"));
        Assert.Null(files.Read(SyntheticLight.PaletteFile("Nowhere")));
    }

    [Fact]
    public void AFileIsFoundLooseAndInItsPack()
    {
        using var folder = new TempFolder("light");
        var files = Files(folder);
        Assert.Equal(LightWorld.FileOf("Town"), files.Where(LightWorld.FileOf("Town")));
        Assert.Equal($"Pack/Bootup.Test.pack.zs/{LightWorld.FileOf("Field")}", files.Where(LightWorld.FileOf("Field")));
        Assert.Equal($"{LightFiles.PalettePack}/{SyntheticLight.PaletteFile("Cave")}", files.Where(SyntheticLight.PaletteFile("Cave")));
        Assert.Null(files.Where("WorldMgr/Other.bgyml"));
        Assert.Equal(["Cave", "Field", "Meadow", "Town"], files.All(LightWorld.Folder, LightWorld.Ending).Select(LightFiles.NameOf).Order());
        Assert.Equal(SyntheticLight.PaletteFile("Cave"), LightFiles.FileOf(LightFiles.ReferenceTo(SyntheticLight.PaletteFile("Cave"))));
    }

    [Fact]
    public void TheAuthorsOwnChangeOfAFileIsRead()
    {
        using var folder = new TempFolder("light");
        var dump = DumpFolder.Open(SyntheticLight.Write(SyntheticDump.Write(folder.Path)));
        string mod = Path.Combine(folder.Path, "mod"), path = $"{LightFiles.PalettePack}/{SyntheticLight.PaletteFile("Parent")}";
        string copy = DataEdits.Create(dump, mod, path);
        File.WriteAllText(copy, File.ReadAllText(copy).Replace("1000.0", "250.0"));
        var files = new LightFiles(dump, where => DataEdits.Edited(dump, mod, where) as Dictionary<string, object?>);
        // (in the file changed, and in the one that has it as its parent)
        Assert.Equal(250, new LightValues(files.Read(SyntheticLight.PaletteFile("Parent"))!).Number("BgDifIntensity"));
        Assert.Equal(250, new LightValues(files.Read(SyntheticLight.PaletteFile("Meadow_Noon"))!).Number("BgDifIntensity"));
        Assert.Equal(1000, new LightValues(new LightFiles(dump).Read(SyntheticLight.PaletteFile("Parent"))!).Number("BgDifIntensity"));
    }

    [Fact]
    public void AFileThatIsItsOwnParentIsStillRead()
    {
        using var folder = new TempFolder("light");
        var files = Files(folder, where => where == LightWorld.FileOf("Town")
            ? new() { [LightFiles.Parent] = SyntheticLight.World("Town"), ["Name"] = "Round" } : null);
        Assert.Equal("Round", files.Read(LightWorld.FileOf("Town"))!["Name"]);
    }

    [Fact]
    public void AMapHasItsLightFilesByItsParentToo()
    {
        using var folder = new TempFolder("light");
        var files = Files(folder);
        var child = MapLightFiles.Of(files, SyntheticLight.Map)!;
        Assert.Equal((LightWorld.FileOf("Meadow"), "Meadow", LampFiles.FileOf(SyntheticLight.Map)), (child.World, child.EnvSet, child.Lamps));
        Assert.Equal(child with { Map = SyntheticLight.Adult }, MapLightFiles.Of(files, SyntheticLight.Adult));
        Assert.Equal([SyntheticLight.Adult], MapLightFiles.Below(files, SyntheticLight.Map));
        Assert.Empty(MapLightFiles.Below(files, SyntheticLight.Town));
        Assert.Equal("", MapLightFiles.Of(files, SyntheticLight.Town)!.Lamps);
        Assert.Null(MapLightFiles.Of(files, "Nowhere"));
    }

    [Fact]
    public void AnHourHasItsPaletteAndTheOneBeforeGoesOverToIt()
    {
        using var folder = new TempFolder("light");
        var world = LightWorld.Read(Files(folder), LightWorld.FileOf("Meadow"))!;
        Assert.Equal(["Noon", "Night"], world.Clear!.Times.Select(time => time.Name));
        Assert.Equal(5.5, world.Clear.Times[0].Hour);
        Assert.Equal(1000, world.At(12, false).Number("BgDifIntensity"));
        Assert.Equal(500, world.At(23, false).Number("BgDifIntensity"));
        // (after midnight it is still the last of the day before)
        Assert.Equal(500, world.At(2, false).Number("BgDifIntensity"));
        // (an hour to go over: half way at eight)
        var between = world.At(20, false);
        Assert.Equal(750, between.Number("BgDifIntensity"));
        Assert.Equal(new LightColour(0.5, 0.5, 0.625), between.Colour("BgDifColor"));
        Assert.False(world.HasCloudy);
        Assert.Equal("After", Assert.Single(world.Conditions).When);
        // (a table with only a parent has the parent's hours)
        Assert.Equal(2, LightWorld.Read(Files(folder, where => where == LightWorld.FileOf("Meadow")
            ? new() { ["BasePalette_Bluesky"] = LightFiles.ReferenceTo(SyntheticLight.TableFile("Meadow_Later")) } : null), LightWorld.FileOf("Meadow"))!.Clear!.Times.Count);
    }

    [Fact]
    public void ACloudyDayAndAPlaceUnderARoofHaveTheirs()
    {
        using var folder = new TempFolder("light");
        var files = Files(folder);
        var town = LightWorld.Read(files, LightWorld.FileOf("Town"))!;
        Assert.True(town.HasCloudy);
        Assert.Equal((1000d, 10d), (town.At(12, false).Number("BgDifIntensity"), town.At(12, true).Number("BgDifIntensity")));
        var cave = LightWorld.Read(files, LightWorld.FileOf("Cave"))!;
        Assert.Null(cave.Clear);
        Assert.Equal(3, cave.At(12, true).Number("ExposureValue"));
        Assert.Equal([SyntheticLight.PaletteFile("Cave")], cave.Palettes);
        Assert.Equal([SyntheticLight.PaletteFile("Town_Clear"), SyntheticLight.PaletteFile("Town_Cloudy")], town.Palettes);
        Assert.Equal((0, 90, false), cave.Sun(3, false));
    }

    [Fact]
    public void TheSunStandsWhereTheTableSaysOrGoesOverTheSky()
    {
        using var folder = new TempFolder("light");
        var files = Files(folder);
        var meadow = LightWorld.Read(files, LightWorld.FileOf("Meadow"))!;
        Assert.Equal((330, 50, false), meadow.Sun(12, false));
        Assert.True(meadow.Sun(22, false).Moon);
        var town = LightWorld.Read(files, LightWorld.FileOf("Town"))!;
        Assert.True(town.SunMoves);
        Assert.Equal((90, 10, false), town.Sun(6, false));
        Assert.Equal(180, town.Sun(12, false).Azimuth, 6);
        Assert.Equal(40, town.Sun(12, false).Elevation, 6);
        Assert.True(town.Sun(0, false) is { Moon: true, Elevation: > 29.9 and < 30.1 });
    }

    [Fact]
    public void LampsAreReadWithTheirKindTheirWayAndTheirLight()
    {
        using var folder = new TempFolder("light");
        var files = Files(folder);
        var lamps = LampFiles.Lamps(files, LampFiles.FileOf(SyntheticLight.Map));
        Assert.Equal(["Doors/DoorA", "Doors/Fire", "Doors/Lost", "Doors/Tone"], lamps.Select(lamp => lamp.Key));
        Assert.Equal([LampKind.Spot, LampKind.Point, LampKind.Point, LampKind.Amplifier], lamps.Select(lamp => lamp.Kind));
        Assert.Equal((4, 5, 6), (lamps[1].X, lamps[1].Y, lamps[1].Z));
        var (x, y, z) = lamps[0].Direction;
        Assert.Equal((1, 0, 0), (Math.Round(x, 9), Math.Round(y, 9), Math.Round(z, 9)));
        var door = LampFiles.Setting(files, lamps[0].Setting, true)!;
        Assert.Equal((10, 10, 25, 2, true), (door.Strength, door.Inner, door.Outer, door.StartsAt, door.Steady));
        var flame = LampFiles.Setting(files, lamps[1].Setting, false)!;
        Assert.Equal((2000, 0.5, 0.25), (flame.Temperature, flame.SourceRadius, flame.Flicker));
        // (glowing at 2000 it is redder than its colour alone)
        Assert.True(flame.Shown.G / flame.Shown.R < 0.5);
        Assert.Null(LampFiles.Setting(files, lamps[2].Setting, false));
        Assert.Equal((3000d, 10d), (LampFiles.Setting(files, "DoorWarm", true)!.Temperature, LampFiles.Setting(files, "DoorWarm", true)!.Strength));
        Assert.Equal(["Flame", "Sun", "White"], LampFiles.Settings(files, false));
        Assert.Empty(LampFiles.Lamps(files, ""));
        Assert.Empty(LampFiles.Lamps(files, LampFiles.FileOf(SyntheticLight.Cave)));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(35, -120)]
    [InlineData(90, 45)]
    [InlineData(180, 0)]
    public void ASpotsWayGoesBackAndForth(double latitude, double longitude)
    {
        var (x, y, z) = GameLamp.DirectionOf(latitude, longitude);
        var back = GameLamp.AnglesOf(x, y, z);
        Assert.Equal(latitude, back.Latitude, 5);
        Assert.Equal(longitude, back.Longitude, 5);
    }

    [Fact]
    public void ATemperatureIsAHueOfTheSameBrightness()
    {
        var warm = LightColour.OfTemperature(2000);
        var plain = LightColour.OfTemperature(6500);
        var cold = LightColour.OfTemperature(12000);
        Assert.Equal((1, 1, 1), (Math.Round(plain.R, 6), Math.Round(plain.G, 6), Math.Round(plain.B, 6)));
        Assert.True(warm.R > warm.G && warm.G > warm.B && cold.B > cold.G && cold.G > cold.R);
        Assert.Equal(1, warm.Brightness, 6);
        var colour = LightColour.FromScreen(0.2, 0.4, 0.8);
        Assert.Equal(0.4, colour.Screen().G, 6);
    }
}
