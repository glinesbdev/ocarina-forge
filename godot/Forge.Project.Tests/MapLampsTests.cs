using System.Text;
using System.Text.Json.Nodes;
using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

/// <summary>What the light nodes of a map become in the mod (<see cref="MapLamps"/>).</summary>
[Trait("Area", "Visuals")]
public sealed class MapLampsTests : IDisposable
{
    readonly TempFolder _root = new("forge-map-lamps");
    readonly DumpFolder _dump;
    readonly LightFiles _files;
    readonly List<string> _said = [];

    public MapLampsTests()
    {
        _dump = DumpFolder.Open(SyntheticLight.Write(SyntheticDump.Write(_root.Path)));
        _files = new LightFiles(_dump);
    }

    public void Dispose() => _root.Dispose();

    const string Id = "local/lamps";
    static readonly string Word = GroundPickups.Word(Id);

    /// <summary>The nodes as Forge puts them in a map's scene.</summary>
    List<LampNode> Nodes(string map = SyntheticLight.Map) => [.. LampFiles.Lamps(_files, MapLightFiles.Of(_files, map)!.Lamps).Where(lamp => lamp.Kind != LampKind.Amplifier).Select(lamp =>
    {
        bool spot = lamp.Kind == LampKind.Spot;
        var shown = LampFiles.Setting(_files, lamp.Setting, spot) is { } setting ? EditorLamps.Of(setting, EditorLamps.Unit(setting.Steady, 8)) : new ShownLamp(LightColour.White, 0, 1, spot ? 45 : 0);
        return new LampNode($"Lamps/{lamp.Name}", lamp.Name, lamp.Key, spot, lamp.X, lamp.Y, lamp.Z, lamp.Latitude, lamp.Longitude, lamp.Setting, shown, shown, EditorLamps.Unit(LampFiles.Setting(_files, lamp.Setting, spot)?.Steady ?? true, 8));
    })];

    List<(string Path, byte[] Data)> Export(IEnumerable<LampNode> nodes, string map = SyntheticLight.Map, bool filled = true, List<(string, byte[])>? before = null)
    {
        var mod = new ModBuild(_dump, _root.Path, Id, true, before ?? [], _said) { Lights = [new MapLightNodes(map, "Map", filled, [.. nodes])] };
        ModParts.Add(mod, ModTurn.AfterMaps);
        return mod.Files;
    }

    /// <summary>The one patch, its target and its operations as text.</summary>
    static (string Target, List<string> Ops) Patch(IEnumerable<(string Path, byte[] Data)> files, string ending = "")
    {
        var patch = JsonNode.Parse(Encoding.UTF8.GetString(files.Single(file => file.Path.StartsWith(LightDocs.Folder) && file.Path.Contains(ending)).Data))!;
        return (patch["target"]!.GetValue<string>(), [.. patch["ops"]!.AsArray().Select(op => $"{op!["op"]} {op["path"]!.GetValue<string>().TrimStart('/')} {(op["value"] is JsonValue at && at.TryGetValue(out double number) ? number.ToString(System.Globalization.CultureInfo.InvariantCulture) : op["value"]?.ToJsonString())}".TrimEnd())]);
    }

    static Dictionary<string, object?> Own(IEnumerable<(string Path, byte[] Data)> files, string part) =>
        (Dictionary<string, object?>)Byml.Load(files.Single(file => file.Path.StartsWith("romfs/") && file.Path.Contains(part)).Data)!;

    static LampNode Change(List<LampNode> nodes, string name, Func<LampNode, LampNode> change)
    {
        int at = nodes.FindIndex(node => node.Name == name);
        return nodes[at] = change(nodes[at]);
    }

    [Fact]
    public void LampsLeftAloneAreNotInTheMod()
    {
        Assert.Empty(Export(Nodes()));
        Assert.Empty(Export(Nodes(SyntheticLight.Adult), SyntheticLight.Adult));
        Assert.Empty(Export([], filled: false));
        Assert.Empty(_said);
    }

    [Fact]
    public void AMovedOrTurnedLampSaysOnlyThat()
    {
        var nodes = Nodes();
        Change(nodes, "Fire", node => node with { Y = 50 });
        Change(nodes, "DoorA", node => node with { Latitude = 45 });
        var (target, ops) = Patch(Export(nodes));
        Assert.Equal(LampFiles.FileOf(SyntheticLight.Map), target);
        Assert.Equal(["set GroupSetting/Doors/PlacementSetting/DoorA/Latitude 45", "set GroupSetting/Doors/PlacementSetting/Fire/Position/Y 50"], ops);
    }

    [Fact]
    public void ALampTakenOutIsRemoved()
    {
        var nodes = Nodes();
        nodes.RemoveAll(node => node.Name == "Fire");
        Assert.Equal(["remove GroupSetting/Doors/PlacementSetting/Fire"], Patch(Export(nodes)).Ops);
    }

    [Fact]
    public void AnotherOfTheGamesLightsIsChosenByItsName()
    {
        var nodes = Nodes();
        Change(nodes, "Fire", node => node with { Setting = "White", Now = Shown("White"), Given = Shown("White") });
        var files = Export(nodes);
        Assert.Equal([$"set GroupSetting/Doors/PlacementSetting/Fire/PointLightSetting \"{LightFiles.ReferenceTo(LampFiles.SettingFile("White", false))}\""], Patch(files).Ops);
        Assert.Single(files);
    }

    ShownLamp Shown(string setting) => EditorLamps.Of(LampFiles.Setting(_files, setting, false)!, EditorLamps.Unit(true, 8));

    [Fact]
    public void AnotherColourIsALightOfTheModsOwn()
    {
        var nodes = Nodes();
        Change(nodes, "Fire", node => node with { Now = node.Now with { Colour = new(0, 0, 1) } });
        // Two lamps with the same light have one file.
        nodes.Add(nodes.Single(node => node.Name == "Fire") with { Name = "Fire2", X = 20 });
        var files = Export(nodes);
        var own = Own(files, "LocationalLightPointSetting");
        Assert.Equal(LightFiles.ReferenceTo(LampFiles.SettingFile("Flame", false)), own["$parent"]);
        Assert.Equal(false, own["IsUseColorTemperature"]);
        Assert.Equal(1f, ((Dictionary<string, object?>)own["Color"]!)["B"]);
        Assert.Equal($"Fire_{Word}", own["Name"]);
        Assert.False(own.ContainsKey("SourceRadius"));
        var ops = Patch(files).Ops;
        Assert.Contains(ops, op => op.StartsWith("set GroupSetting/Doors/PlacementSetting/Fire/PointLightSetting") && op.Contains(Word));
        string made = Assert.Single(ops, op => op.StartsWith("add GroupSetting/Forge {"));
        Assert.Contains("\"Fire2\":{", made);
        Assert.Contains($"Fire_{Word}", made);
        Assert.Contains("\"X\":20", made);
        Assert.Contains("\"Hash\":77", made);
    }

    [Fact]
    public void EnergyIsTheStrengthAndMoreRangeIsAStrongerLight()
    {
        var nodes = Nodes();
        Change(nodes, "Fire", node => node with { Now = node.Now with { Energy = node.Now.Energy * 2 } });
        var own = Own(Export(nodes), "LocationalLightPointSetting");
        Assert.Equal(18f, (float)own["Intensity"]!, 3);
        Assert.False(own.ContainsKey("Color"));

        nodes = Nodes();
        Change(nodes, "Fire", node => node with { Now = node.Now with { Range = node.Now.Range * 2 } });
        // Twice as far is four times as strong.
        Assert.Equal(36f, (float)Own(Export(nodes), "LocationalLightPointSetting")["Intensity"]!, 2);

        nodes = Nodes();
        Change(nodes, "DoorA", node => node with { Now = node.Now with { Angle = 50 } });
        own = Own(Export(nodes), "LocationalLightSpotSetting");
        Assert.Equal((50f, 20f), ((float)own["OuterAngle"]!, (float)own["InnerAngle"]!));
        Assert.False(own.ContainsKey("Intensity"));
    }

    [Fact]
    public void ALampThatFadesInAnotherWayIsSaid()
    {
        var nodes = Nodes();
        Change(nodes, "Fire", node => node with { Attenuation = 0.12 });
        // The game has nothing for it, so nothing is in the mod.
        Assert.Empty(Export(nodes));
        string said = Assert.Single(_said);
        Assert.StartsWith($"{SyntheticLight.Map}, Lamps/Fire: its Attenuation is 0.12, ", said);
        Assert.Contains("lights less in the game", said);

        _said.Clear();
        nodes = Nodes();
        nodes.Add(nodes.Single(node => node.Name == "Fire") with { Name = "Fire2", X = 20, Attenuation = 3 });
        Assert.NotEmpty(Export(nodes));
        Assert.Contains("lights more in the game", Assert.Single(_said));
    }

    [Fact]
    public void HowFarALampLightsWellGoesWithItsEnergy()
    {
        // A lamp of the game's over a door: strength 10, three metres above its foot.
        Assert.Equal((0, 3.16), Well(10, 0));
        var fire = Nodes().Single(node => node.Name == "Fire");
        Assert.Equal(fire.Now.Energy, fire.Energy);
        // More range alone is a stronger light. Beside another energy it is not.
        Assert.Equal(4 * fire.Now.Energy, (fire with { Now = fire.Now with { Range = 2 * fire.Now.Range } }).Energy, 6);
        Assert.Equal(7, (fire with { Now = fire.Now with { Range = 2 * fire.Now.Range, Energy = 7 } }).Energy);
    }

    /// <summary>Between which distances a lamp of a strength lights well.</summary>
    static (double, double) Well(double strength, double near)
    {
        var (from, to) = EditorLamps.LightsWell(strength * EditorLamps.Unit(true, 0), near);
        return (Math.Round(from, 2), Math.Round(to, 2));
    }

    [Fact]
    public void ASpotThatFadesInGivesLittleLightNearTheLamp()
    {
        Assert.Equal((0, 1, 1), (EditorLamps.Share(0, 14), EditorLamps.Share(14, 14), EditorLamps.Share(30, 14)));
        Assert.Equal((1, 1), (EditorLamps.Share(0, 0), EditorLamps.Share(3, 0)));
        // Three metres below a lamp that is whole from fourteen on there is next to nothing.
        Assert.Equal(0.0006, EditorLamps.Share(3, 14), 4);
        Assert.Equal(0.27, EditorLamps.Share(9.4, 14), 2);

        var (from, to) = EditorLamps.LightsWell(400 * EditorLamps.Unit(true, 0), 14);
        Assert.Equal(20, to, 6);
        Assert.InRange(from, 7, 9);
        Assert.Equal(1, 400 / (from * from) * EditorLamps.Share(from, 14), 6);
        // One that lights well only in the part where it fades in.
        (from, to) = EditorLamps.LightsWell(190 * EditorLamps.Unit(true, 0), 14);
        Assert.InRange(from, 11, 13);
        Assert.InRange(to, 13.1, 14);
        // And one that does nowhere: that is where it is brightest.
        Assert.Equal((13.07, 13.07), Well(100, 14));
        Assert.Equal((0, 0), Well(0, 0));
    }

    [Fact]
    public void ASpotKeepsTheDistanceItFadesInOverOnlyWithTheGamesLight()
    {
        var door = Nodes().Single(node => node.Name == "DoorA");
        var lamp = LampFiles.Lamps(_files, MapLightFiles.Of(_files, SyntheticLight.Map)!.Lamps).Single(lamp => lamp.Key == door.Key);
        Assert.Equal(2, MapLamps.NearOf(_files, door, lamp));
        // Brighter, it is still the game's lamp.
        Assert.Equal(2, MapLamps.NearOf(_files, door with { Now = door.Now with { Energy = 50 } }, lamp));
        // Another light of the game's, a lamp that was added, and one that an author set.
        Assert.Equal(0, MapLamps.NearOf(_files, door with { Setting = "DoorWarm" }, lamp));
        Assert.Equal(0, MapLamps.NearOf(_files, door with { Key = "" }, null));
        Assert.Equal(5, MapLamps.NearOf(_files, door with { Near = 5 }, lamp));
        Assert.Equal(0, MapLamps.NearOf(_files, door with { Near = 0 }, lamp));
        // A light to all sides has none.
        Assert.Equal(0, MapLamps.NearOf(_files, Nodes().Single(node => node.Name == "Fire") with { Near = 5 }, null));
    }

    [Fact]
    public void ALightChosenForASpotIsBrightUpToTheLampInTheGameToo()
    {
        const string spots = "LocationalLightSpotSetting";
        // One that was added, with a light of the game's as it is.
        var nodes = Nodes();
        var door = nodes.Single(node => node.Name == "DoorA");
        nodes.Add(door with { Name = "Mine", Key = "", X = 30 });
        var own = Own(Export(nodes), spots);
        Assert.Equal([LightFiles.Parent, "Name", LampFiles.NearKey], own.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(LightFiles.ReferenceTo(LampFiles.SettingFile("Door", true)), own[LightFiles.Parent]);
        Assert.Equal(0f, own[LampFiles.NearKey]);

        // A copy of a lamp of the game's, given another of its lights.
        nodes = Nodes();
        nodes.Add(door with { Name = "DoorA2", X = 30, Setting = "DoorWarm" });
        own = Own(Export(nodes), spots);
        Assert.Equal((LightFiles.ReferenceTo(LampFiles.SettingFile("DoorWarm", true)), 0f), (own[LightFiles.Parent], own[LampFiles.NearKey]));

        // A copy that has the light it was copied with has the game's.
        nodes = Nodes();
        nodes.Add(door with { Name = "DoorA2", X = 30 });
        Assert.DoesNotContain(Export(nodes), file => file.Path.Contains(spots));
        nodes[^1] = nodes[^1] with { Now = door.Now with { Energy = 2 * door.Now.Energy } };
        own = Own(Export(nodes), spots);
        Assert.Equal(20f, (float)own["Intensity"]!, 3);
        Assert.False(own.ContainsKey(LampFiles.NearKey));

        // Set by the author, on a lamp of the game's: nothing else of it changes.
        nodes = Nodes();
        Change(nodes, "DoorA", node => node with { Near = 0 });
        var files = Export(nodes);
        Assert.Equal(0f, Own(files, spots)[LampFiles.NearKey]);
        Assert.StartsWith("set GroupSetting/Doors/PlacementSetting/DoorA/SpotLightSetting", Assert.Single(Patch(files).Ops));
        // (as the game has it, it is no change)
        nodes = Nodes();
        Change(nodes, "DoorA", node => node with { Near = 2 });
        Assert.Empty(Export(nodes));
    }

    [Fact]
    public void ALampThatGodotShowsOtherwiseIsKnown()
    {
        var fire = Nodes().Single(node => node.Name == "Fire");
        Assert.Equal((false, 0), (fire.EndsEarly, fire.Stronger));
        // Four times the energy goes twice as far in the game, and Godot's range stays.
        var more = fire with { Now = fire.Now with { Energy = 4 * fire.Now.Energy } };
        Assert.Equal((true, 0), (more.EndsEarly, more.Stronger));
        Assert.False((more with { Now = more.Now with { Range = 2 * fire.Now.Range } }).EndsEarly);
        // (a little more is not seen)
        Assert.False((fire with { Now = fire.Now with { Energy = 2 * fire.Now.Energy } }).EndsEarly);
        // Another range alone is another strength, which Godot does not show.
        var wide = fire with { Now = fire.Now with { Range = 2 * fire.Now.Range } };
        Assert.Equal((false, 1), (wide.EndsEarly, wide.Stronger));
        Assert.Equal(-1, (fire with { Now = fire.Now with { Range = fire.Now.Range / 2 } }).Stronger);
        // Shown with the energy that counts, it is the same light.
        var shown = wide with { Now = wide.Now with { Energy = wide.Energy } };
        Assert.Equal((false, 0, wide.Energy), (shown.EndsEarly, shown.Stronger, shown.Energy));
        // A light as Godot makes them.
        Assert.True((fire with { Given = null, Setting = "", Now = fire.Now with { Energy = 60, Range = 5 } }).EndsEarly);
    }

    [Fact]
    public void AnyLightOfTheAuthorsIsALamp()
    {
        // As an OmniLight3D of Godot's is: no setting, and nothing that Forge gave it.
        var omni = new LampNode("OmniLight3D", "OmniLight3D", "", false, 1, 2, 3, 0, 0, "", new ShownLamp(new(1, 1, 1), 1, 5, 0), null, 0);
        var spot = new LampNode("Spot", "Spot", "", true, 4, 5, 6, 90, 180, "", new ShownLamp(new(1, 1, 1), 2, 5, 30), null, 0);
        // The town has no lamps of its own.
        Assert.False(Own(Export([spot], SyntheticLight.Town, filled: false), "LocationalLightSpotSetting").ContainsKey(LampFiles.NearKey));
        Assert.Equal(4f, Own(Export([spot with { Near = 4 }], SyntheticLight.Town, filled: false), "LocationalLightSpotSetting")[LampFiles.NearKey]);
        var files = Export([omni, spot], SyntheticLight.Town, filled: false);
        var light = Own(files, "LocationalLightPointSetting");
        Assert.Equal((float)Math.PI, (float)light["Intensity"]!, 4);
        Assert.Equal(false, light["IsEnableExposure"]);
        var lamps = Own(files, "LocationalLightScenePlacement");
        Assert.False(lamps.ContainsKey("$parent"));
        Assert.True(lamps.ContainsKey("Hash"));
        var (target, ops) = Patch(files);
        Assert.Equal(MapLightFiles.FileOf(SyntheticLight.Town), target);
        Assert.Equal([$"add LocationalLightScenePlacement \"{LightFiles.ReferenceTo(LampFiles.FileOf($"{SyntheticLight.Town}_{Word}"))}\""], ops);

        // Read as the game would.
        var read = LampFiles.Lamps(new LightFiles(_dump, path => path.Contains("LocationalLightScenePlacement") ? lamps : null), LampFiles.FileOf(SyntheticLight.Town));
        Assert.Equal([LampKind.Point, LampKind.Spot], read.Select(lamp => lamp.Kind));
        Assert.Equal((90, 180), (read[1].Latitude, read[1].Longitude));
        Assert.StartsWith("Spot_", read[1].Setting);
    }

    [Fact]
    public void AMapThatSharesItsLampsGetsAFileOfItsOwn()
    {
        var nodes = Nodes(SyntheticLight.Adult);
        Change(nodes, "Fire", node => node with { X = 40 });
        nodes.RemoveAll(node => node.Name == "DoorA");
        var files = Export(nodes, SyntheticLight.Adult);
        var own = Own(files, "LocationalLightScenePlacement");
        Assert.Equal(LightFiles.ReferenceTo(LampFiles.FileOf(SyntheticLight.Map)), own["$parent"]);
        Assert.Equal(MapLightFiles.FileOf(SyntheticLight.Adult), Patch(files).Target);
        // What is taken out of one of two maps that share a file is there and gives no light.
        Assert.Equal(0f, Own(files, "LocationalLightSpotSetting/Dark_")["Intensity"]);
        Assert.Contains("Dark_", (string)new LightValues(own).Value("GroupSetting/Doors/PlacementSetting/DoorA/SpotLightSetting")!);
        Assert.Empty(_said);
    }

    [Fact]
    public void ThePatchOfTheAuthorsOwnCounts()
    {
        var nodes = Nodes();
        Change(nodes, "Fire", node => node with { X = 40, Z = 41 });
        byte[] theirs = Encoding.UTF8.GetBytes($$"""{"target":"{{LampFiles.FileOf(SyntheticLight.Map)}}","ops":[{"op":"set","path":"GroupSetting/Doors/PlacementSetting/Fire/Position/X","value":9.5}]}""");
        var files = Export(nodes, before: [("patches/user/mine.json", theirs)]);
        Assert.Equal(["set GroupSetting/Doors/PlacementSetting/Fire/Position/Z 41"], Patch(files).Ops);
        Assert.Contains("patches/user/mine.json", Assert.Single(_said));
    }

    [Fact]
    public void EnergyAndRangeAreTheSameLight()
    {
        var flame = LampFiles.Setting(_files, "Flame", false)!;
        var shown = EditorLamps.Of(flame, EditorLamps.Unit(true, 0));
        Assert.Equal(shown.Energy, EditorLamps.EnergyOf(shown.Range), 6);
        Assert.Equal(1, Math.Max(shown.Colour.R, Math.Max(shown.Colour.G, shown.Colour.B)), 6);
        // One that goes with the place's brightness is weaker by day.
        var sun = LampFiles.Setting(_files, "Sun", false)!;
        Assert.Equal(500 / (1.2 * 256) / Math.PI, EditorLamps.Of(sun, EditorLamps.Unit(sun.Steady, 8)).Energy, 6);
        Assert.Equal(8, EditorLamps.Exposure(_files, LightWorld.FileOf("Meadow")));
    }
}
