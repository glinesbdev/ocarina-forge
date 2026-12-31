using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

/// <summary>What Godot's own light nodes are given for the game's light (<see cref="EditorLight"/>).</summary>
[Trait("Area", "Visuals")]
public sealed class EditorLightTests : IDisposable
{
    readonly TempFolder _root = new("forge-editor-light");
    readonly LightFiles _files;

    public EditorLightTests() => _files = new LightFiles(DumpFolder.Open(SyntheticLight.Write(SyntheticDump.Write(_root.Path))));

    public void Dispose() => _root.Dispose();

    EditorLight At(string world, double hour, bool cloudy = false)
    {
        var read = LightWorld.Read(_files, LightWorld.FileOf(world))!;
        return EditorLight.Of(read.At(hour, cloudy), read.Sun(hour, cloudy));
    }

    [Fact]
    public void ThePlacesBrightnessIsInEachStrength()
    {
        // At noon 1000 at an exposure of 10; at night half of it, and a camera that is open four times as far.
        var noon = At("Meadow", 12);
        var night = At("Meadow", 23);
        Assert.Equal(1000 / (1.2 * 1024) / Math.PI, noon.SunStrength, 4);
        Assert.Equal(noon.SunStrength * 2, night.SunStrength, 4);
        Assert.False(noon.Moon);
        Assert.True(night.Moon);
        Assert.Equal(0.5, noon.Sun.G, 4);
        Assert.False(noon.FromModels);
    }

    [Fact]
    public void AStrengthThatWouldOnlyBeWhiteCountsLess()
    {
        static double Of(float strength) => EditorLight.Of(new LightValues(new Dictionary<string, object?> { ["BgDifIntensity"] = strength, ["ExposureValue"] = 10f }), (0, 45, false)).SunStrength;
        Assert.True(Of(20000) > Of(10000) || Of(20000) == 3);
        Assert.Equal(3, Of(1e6f));
        Assert.Equal(1.99, Of(7682), 2);
    }

    [Fact]
    public void ALowerNumberIsThickerMistAndSevenIsNone()
    {
        static EditorLight Of(float density, bool on = true) => EditorLight.Of(new LightValues(new Dictionary<string, object?>
        {
            ["VolumeFogIsEnabled"] = on,
            ["VolumeFogParams1"] = new Dictionary<string, object?> { ["EmissionDensity"] = density, ["EmissionColor"] = SyntheticLight.Colour(0.5f, 0, 0) },
        }), (0, 45, false));
        Assert.Equal(0, Of(7).FogDensity);
        Assert.Equal(0, Of(2, on: false).FogDensity);
        Assert.Equal(10, Of(2).FogDensity / Of(3).FogDensity, 3);
        Assert.Equal((1d, 0.5), (Of(3).Fog.R, Of(3).FogStrength));
        Assert.True(Of(-5).FogDensity <= 0.02);
    }

    [Fact]
    public void AnAzimuthGoesFromNorthByTheEast()
    {
        static (double X, double Y, double Z) To(double azimuth, double elevation) => EditorLight.Of(LightValues.None, (azimuth, elevation, false)).Toward;
        Assert.Equal(-1, To(0, 0).Z, 6);
        Assert.Equal(1, To(90, 0).X, 6);
        Assert.Equal(1, To(37, 90).Y, 6);
    }

    [Fact]
    public void ADarkPlaceIsStillSeen()
    {
        // The cave has no sun, and next to nothing from all sides.
        Assert.True(At("Cave", 12).FromModels);
        Assert.False(At("Town", 0).FromModels);
        var dark = EditorLight.Of(LightValues.None, (0, 90, false));
        Assert.True(dark.FromModels);
        Assert.Equal(0.12, dark.AmbientStrength, 6);
    }

    [Theory]
    [InlineData(0, "0:00"), InlineData(5.5, "5:30"), InlineData(23.75, "23:45"), InlineData(24, "0:00"), InlineData(11.9999, "12:00")]
    public void AnHourIsSaidAsAClockHasIt(double hour, string said) => Assert.Equal(said, LightWords.Clock(hour));

    [Fact]
    public void ATimeOfDayHasWords()
    {
        var day = LightWorld.Read(_files, LightWorld.FileOf("Meadow"))!.Clear!;
        Assert.Equal(["Day", "Night"], day.Times.Select(time => LightWords.Time(time, day)));
        var town = LightWorld.Read(_files, LightWorld.FileOf("Town"))!.Clear!;
        Assert.Equal("All day", LightWords.Time(town.Times[0], town));
    }
}
