using System.Text;
using System.Text.Json.Nodes;
using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

/// <summary>A light of the author's own (<see cref="OwnLights"/>): its file, and the game's files an export makes of it.</summary>
[Trait("Area", "Visuals")]
public sealed class OwnLightsTests : IDisposable
{
    readonly TempFolder _root = new("forge-own-lights");
    readonly DumpFolder _dump;
    readonly LightFiles _game;
    readonly List<string> _said = [];

    public OwnLightsTests() => _game = new LightFiles(_dump = DumpFolder.Open(SyntheticLight.Write(SyntheticDump.Write(_root.Path))));

    public void Dispose() => _root.Dispose();

    const string Id = "local/lights", Noon = "clear/Noon", Night = "clear/Night";
    static readonly string Word = GroundPickups.Word(Id);

    void Save(string id, string from, params (string Time, string Path, object Value)[] changes)
    {
        var light = new OwnLight { From = from };
        foreach (var (time, path, value) in changes) light.Set(time, path, value);
        OwnLights.Save(_root.Path, id, light);
    }

    List<(string Path, byte[] Data)> Export(params (string Map, string Id)[] maps)
    {
        var mod = new ModBuild(_dump, _root.Path, Id, true, [], _said) { Lights = [.. maps.Select(map => new MapLightNodes(map.Map, map.Map, false, [], MapLooks.Named(map.Id)))] };
        ModParts.Add(mod, ModTurn.AfterMaps);
        return mod.Files;
    }

    static Dictionary<string, object?> File(List<(string Path, byte[] Data)> files, string path) => (Dictionary<string, object?>)Byml.Load(files.Single(file => file.Path == "romfs/" + path).Data)!;
    static string Packed(string path) => LightFiles.PalettePack + "/" + path;

    /// <summary>The files as the game has them with the mod.</summary>
    LightWorld InTheGame(List<(string Path, byte[] Data)> files, string map)
    {
        var own = files.Where(file => file.Path.StartsWith("romfs/")).ToDictionary(file => file.Path["romfs/".Length..].Replace(LightFiles.PalettePack + "/", ""), file => (Dictionary<string, object?>)Byml.Load(file.Data)!);
        var read = new LightFiles(_dump, own.GetValueOrDefault);
        string patch = Encoding.UTF8.GetString(files.Single(file => file.Path == $"{LightDocs.Folder}/{Path.GetFileName(MapLightFiles.FileOf(map))}.json").Data);
        string world = JsonNode.Parse(patch)!["ops"]!.AsArray().Single(op => op!["path"]!.GetValue<string>().Trim('/') == MapLightFiles.WorldKey)!["value"]!.GetValue<string>();
        return LightWorld.Read(read, LightFiles.FileOf(world))!;
    }

    [Fact]
    public void TheFileKeepsWhatIsChangedAndNothingElse()
    {
        Save("Pink", SyntheticLight.Map, (Noon, "BgDifColor", new LightColour(1, 0.4, 1)), (Noon, "BgDifIntensity", 3000d), (Night, "ExposureValue", 9.5));
        var light = OwnLights.Read(_root.Path, "Pink");
        Assert.Equal((SyntheticLight.Map, 3), (light.From, light.Count));
        Assert.Equal(new LightColour(1, 0.4, 1), light.Times[Noon]["BgDifColor"]);
        Assert.Equal(9.5, light.Times[Night]["ExposureValue"]);
        light.Set(Night, "ExposureValue", null);
        OwnLights.Save(_root.Path, "Pink", light);
        Assert.DoesNotContain("Night", System.IO.File.ReadAllText(OwnLights.Disk(_root.Path, "Pink")));
        Assert.Equal(["Pink"], OwnLights.Ids(_root.Path));
        Assert.Equal("Pink2", OwnLights.NewId(_root.Path, "pink"));
    }

    [Fact]
    public void AFileThatCannotBeReadSaysWhy()
    {
        Directory.CreateDirectory(Path.Combine(_root.Path, OwnLights.Folder));
        void Put(string text) => System.IO.File.WriteAllText(OwnLights.Disk(_root.Path, "Bad"), text);
        Put("{");
        Assert.Contains("cannot be read", Assert.Throws<InvalidOperationException>(() => OwnLights.Read(_root.Path, "Bad")).Message);
        Put("{}");
        Assert.Contains("which place", Assert.Throws<InvalidOperationException>(() => OwnLights.Read(_root.Path, "Bad")).Message);
        Put("""{"from": "Cave", "times": {"all": {"BgDifColor": "red"}}}""");
        Assert.Contains("BgDifColor", Assert.Throws<InvalidOperationException>(() => OwnLights.Read(_root.Path, "Bad")).Message);
        // A map that has it keeps its own light, and the export says why.
        Assert.Empty(Export((SyntheticLight.Map, "Bad")));
        Assert.Contains("BgDifColor", Assert.Single(_said));
    }

    [Fact]
    public void AMapGetsFilesOfItsOwnWithOnlyWhatDiffers()
    {
        Save("Pink", SyntheticLight.Map, (Noon, "BgDifColor", new LightColour(1, 0.4, 1)), (Noon, "VolumeFogParams1/EmissionDensity", 2d));
        var files = Export((SyntheticLight.Map, "Pink"));
        string word = "Pink_" + Word, palette = $"Pink_Noon_{Word}";
        var noon = File(files, Packed(SyntheticLight.PaletteFile(palette)));
        Assert.Equal(["$parent", "BgDifColor", "Name", "VolumeFogParams1"], noon.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(LightFiles.ReferenceTo(SyntheticLight.PaletteFile("Meadow_Noon")), noon["$parent"]);
        Assert.Equal(["EmissionDensity"], ((Dictionary<string, object?>)noon["VolumeFogParams1"]!).Keys);
        var table = File(files, Packed(SyntheticLight.TableFile(word)));
        Assert.Equal([LightFiles.ReferenceTo(SyntheticLight.PaletteFile(palette)), LightFiles.ReferenceTo(SyntheticLight.PaletteFile("Meadow_Night"))],
            ((List<object?>)table["TimeTableArray"]!).Select(entry => ((Dictionary<string, object?>)entry!)["EnvPalette"]));
        var world = File(files, LightWorld.FileOf(word));
        Assert.Equal(SyntheticLight.World("Meadow"), world["$parent"]);
        // Later in the story too.
        string own = LightFiles.ReferenceTo(SyntheticLight.TableFile(word));
        var later = (Dictionary<string, object?>)Assert.Single((List<object?>)world["ConditionEnvTimePalette"]!)!;
        Assert.Equal((own, own, own, own, "After"), (world["BasePalette_Bluesky"], world["BasePalette_Cloudy"], later["BasePalette_Bluesky"], later["BasePalette_Cloudy"], later["GameDataCondition"]));
        // (and the adult's, which is below the child's, keeps its light)
        Assert.Equal(5, files.Count);

        var read = InTheGame(files, SyntheticLight.Map);
        Assert.Equal(new LightColour(1, 0.4f, 1), read.At(12, false).Colour("BgDifColor"));
        Assert.Equal((2, 1000, 1), (read.At(12, false).Number("VolumeFogParams1/EmissionDensity"), read.At(12, false).Number("BgDifIntensity"), read.At(12, false).Number("VolumeFogParams1/NearDensity")));
        Assert.Equal(500, read.At(23, false).Number("BgDifIntensity"));
        Assert.Equal((330, 50), (read.Sun(12, false).Azimuth, read.Sun(12, false).Elevation));
        Assert.Empty(_said);
    }

    [Fact]
    public void TwoMapsShareOneLight()
    {
        Save("Pink", SyntheticLight.Map, (Night, "ExposureValue", 5d));
        var files = Export((SyntheticLight.Map, "Pink"), (SyntheticLight.Cave, "Pink"));
        Assert.Equal(3, files.Count(file => file.Path.StartsWith("romfs/")));
        Assert.Equal(5, InTheGame(files, SyntheticLight.Cave).At(23, false).Number("ExposureValue"));
    }

    [Fact]
    public void ACloudyDayIsChangedByItself()
    {
        Save("Wet", SyntheticLight.Town, ("cloudy/Common", "HemiLightIntensity", 7d));
        var read = InTheGame(Export((SyntheticLight.Map, "Wet")), SyntheticLight.Map);
        Assert.Equal((2, 7), (read.At(12, false).Number("HemiLightIntensity"), read.At(12, true).Number("HemiLightIntensity")));
        Assert.True(read.SunMoves);
    }

    [Fact]
    public void APlaceWithOneLightAllDay()
    {
        Save("Lit", SyntheticLight.Cave, (OwnLights.All, "BgDifIntensity", 50d));
        var files = Export((SyntheticLight.Cave, "Lit"));
        Assert.Equal(3, files.Count);
        Assert.Equal(50, InTheGame(files, SyntheticLight.Cave).At(3, false).Number("BgDifIntensity"));
    }

    [Fact]
    public void ALightWithNothingChangedIsThePlacesOwn()
    {
        Save("Same", SyntheticLight.Map);
        Assert.Empty(Export((SyntheticLight.Map, "Same")));
        Assert.DoesNotContain(Export((SyntheticLight.Cave, "Same")), file => file.Path.StartsWith("romfs/"));
        Assert.Empty(_said);
    }

    [Fact]
    public void WhatIsForATimeThatIsNotThereIsLeftOutAndSaid()
    {
        Save("Lost", SyntheticLight.Map, ("clear/Tea", "BgDifIntensity", 50d));
        Assert.Empty(Export((SyntheticLight.Map, "Lost")));
        Assert.Contains("clear/Tea", Assert.Single(_said));
    }

    [Fact]
    public void AColourPutsOutWhatWouldHideIt()
    {
        var before = new LightValues(new Dictionary<string, object?> { ["BgDifUseTemperature"] = true, ["VolumeFogIsEnabled"] = false });
        var values = OwnLights.Changed(before, new Dictionary<string, object> { ["BgDifColor"] = LightColour.White, ["VolumeFogParams1/MieDensity"] = 2d });
        Assert.Equal((false, true), (values["BgDifUseTemperature"], values["VolumeFogIsEnabled"]));
        Assert.DoesNotContain("SkySunColorNoUse", values.Keys);
        // And one with no strength is said to show nothing.
        var row = LightRows.All.Single(row => row.Path == "BgDifColor");
        Assert.True(LightRows.Unseen(before, row));
        Assert.False(LightRows.Unseen(new LightValues(new Dictionary<string, object?> { ["BgDifIntensity"] = 3f }), row));
        Assert.All(LightRows.All.Where(row => row.Colour), row => Assert.Contains(LightRows.All, strength => strength.Path == row.Strength && strength.Section == row.Section));
    }

    [Fact]
    public void TheTimesOfADayHaveNamesAndAnHour()
    {
        List<LightMoment> Of(string world) => OwnLights.Moments(LightWorld.Read(_game, LightWorld.FileOf(world))!);
        Assert.Equal([(Noon, "Day"), (Night, "Night")], Of("Meadow").Select(moment => (moment.Key, moment.Word)));
        Assert.Equal([("clear/Common", "All day", false), ("cloudy/Common", "All day, cloudy sky", true)], Of("Town").Select(moment => (moment.Key, moment.Word, moment.Cloudy)));
        Assert.Equal(OwnLights.All, Assert.Single(Of("Cave")).Key);
        var world = LightWorld.Read(_game, LightWorld.FileOf("Meadow"))!;
        foreach (var moment in Of("Meadow"))
        {
            Assert.Equal(1, world.Clear!.At(moment.Hour).Part);
            Assert.Equal(moment, OwnLights.At(Of("Meadow"), world, moment.Hour, cloudy: true));
        }
    }

    [Fact]
    public void MapsFollowARenamedLightAndADeletedOneIsSaid()
    {
        Save("Pink", SyntheticLight.Map);
        string scene = Path.Combine(_root.Path, "maps/child/Field.tscn"), open = Path.Combine(_root.Path, "maps/child/Open.tscn");
        Directory.CreateDirectory(Path.GetDirectoryName(scene)!);
        foreach (string file in new[] { scene, open }) System.IO.File.WriteAllText(file, "[node name=\"Field\" type=\"Node3D\"]\nmetadata/ocarina_light = \"lights/Pink\"\n");
        Assert.Equal(["maps/child/Field.tscn", "maps/child/Open.tscn"], OwnLightUsers.Maps(_root.Path, "Pink"));

        System.IO.File.Move(OwnLights.Disk(_root.Path, "Pink"), OwnLights.Disk(_root.Path, "Rose"));
        var outcome = ModFileChanges.Moved(_root.Path, [("lights/Pink.json", "lights/Rose.json")], _dump, new HashSet<string> { "res://maps/child/Open.tscn" });
        Assert.Contains("maps/child/Field.tscn follows the new name.", outcome.Done);
        Assert.Empty(outcome.Problems);
        Assert.Contains("lights/Rose", System.IO.File.ReadAllText(scene));
        Assert.Contains("lights/Pink", System.IO.File.ReadAllText(open));

        System.IO.File.Delete(OwnLights.Disk(_root.Path, "Rose"));
        Assert.Contains("maps/child/Field.tscn", ModFileChanges.Deleted(_root.Path, ["lights/Rose.json"]).Said);
        Assert.NotEmpty(ModFileChanges.Moved(_root.Path, [("lights/Pink.json", "lights/my pink.json")], _dump).Problems);
    }

    [Fact]
    public void ANewMapsLightIsMadeFromTheGamesMap()
    {
        const string map = "Zz01_Valley_Child";
        var game = new LightFiles(NewMaps.Open(new ProjectRequest { Dump = Path.Combine(_root.Path, "romfs"), NewMaps = [new NewMapEntry { Name = map, Label = "Valley", From = SyntheticLight.Map }] }));
        Assert.Equal((SyntheticLight.Map, SyntheticLight.Town), (OwnLights.Source(game, map), OwnLights.Source(game, SyntheticLight.Town)));
    }
}
