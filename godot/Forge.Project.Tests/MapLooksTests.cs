using System.Text;
using System.Text.Json.Nodes;
using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

/// <summary>The light an author chooses for a map (<see cref="MapLooks"/>), in the mod and in the editor.</summary>
[Trait("Area", "Visuals")]
public sealed class MapLooksTests : IDisposable
{
    readonly TempFolder _root = new("forge-map-looks");
    readonly DumpFolder _dump;
    readonly List<string> _said = [];

    public MapLooksTests() => _dump = DumpFolder.Open(SyntheticLight.Write(SyntheticDump.Write(_root.Path)));

    public void Dispose() => _root.Dispose();

    List<(string Path, byte[] Data)> Export(params (string Map, string Look)[] maps) => Export([], maps);

    List<(string Path, byte[] Data)> Export(List<(string, byte[])> before, params (string Map, string Look)[] maps)
    {
        var mod = new ModBuild(_dump, _root.Path, "local/looks", true, before, _said) { Lights = [.. maps.Select(map => new MapLightNodes(map.Map, map.Map, false, [], map.Look))] };
        ModParts.Add(mod, ModTurn.AfterMaps);
        return mod.Files;
    }

    static List<string> Patch(IEnumerable<(string Path, byte[] Data)> files, string map)
    {
        var patch = JsonNode.Parse(Encoding.UTF8.GetString(files.Single(file => file.Path == $"{LightDocs.Folder}/{Path.GetFileName(MapLightFiles.FileOf(map))}.json").Data))!;
        Assert.Equal(MapLightFiles.FileOf(map), patch["target"]!.GetValue<string>());
        return [.. patch["ops"]!.AsArray().Select(op => $"{op!["op"]} {op["path"]!.GetValue<string>().TrimStart('/')} {op["value"]}")];
    }

    [Fact]
    public void ThePlacesAreThoseThatSayHowTheyAreLit() =>
        Assert.Equal([SyntheticLight.Cave, SyntheticLight.Adult, SyntheticLight.Map, SyntheticLight.Town], MapLooks.Places(new LightFiles(_dump)));

    [Fact]
    public void AMapGetsAnotherPlacesLightAndTheMapBelowItKeepsItsOwn()
    {
        var files = Export((SyntheticLight.Map, SyntheticLight.Town));
        Assert.Equal(2, files.Count);
        Assert.Equal(["set EnvSetName Town", $"set WorldMgrName {SyntheticLight.World("Town")}"], Patch(files, SyntheticLight.Map).Order());
        Assert.Equal(["add EnvSetName Meadow", $"add WorldMgrName {SyntheticLight.World("Meadow")}"], Patch(files, SyntheticLight.Adult).Order());
        Assert.Empty(_said);
    }

    [Fact]
    public void TheMapBelowMayHaveAChoiceOfItsOwn()
    {
        var files = Export((SyntheticLight.Map, SyntheticLight.Town), (SyntheticLight.Adult, SyntheticLight.Cave));
        Assert.Equal(["add EnvSetName Dungeon", $"add WorldMgrName {SyntheticLight.World("Cave")}"], Patch(files, SyntheticLight.Adult).Order());
        // For the adult's alone, the child's is as it was.
        Assert.Equal(["add EnvSetName Dungeon", $"add WorldMgrName {SyntheticLight.World("Cave")}"], Patch(Export((SyntheticLight.Adult, SyntheticLight.Cave)), SyntheticLight.Adult).Order());
    }

    [Fact]
    public void WhatIsTheSameIsNotInTheMod()
    {
        Assert.Empty(Export((SyntheticLight.Map, "")));
        Assert.Empty(Export((SyntheticLight.Adult, SyntheticLight.Map)));
        Assert.Empty(_said);
    }

    [Fact]
    public void APlaceThatIsNotThereIsSaid()
    {
        Assert.Empty(Export((SyntheticLight.Map, "Nowhere")));
        Assert.Contains("the game has no place Nowhere", Assert.Single(_said));
    }

    [Fact]
    public void TheAuthorsOwnPatchOfTheSameValueStays()
    {
        byte[] own = Encoding.UTF8.GetBytes($$"""{"target": "{{MapLightFiles.FileOf(SyntheticLight.Map)}}", "ops": [{"op": "set", "path": "EnvSetName", "value": "Mine"}]}""");
        var files = Export([("patches/mine.json", own)], (SyntheticLight.Map, SyntheticLight.Town));
        Assert.Equal([$"set WorldMgrName {SyntheticLight.World("Town")}"], Patch(files, SyntheticLight.Map));
        Assert.Contains("patches/mine.json", Assert.Single(_said));
    }

    [Fact]
    public void ANewMapHasTheLightInAFileOfItsOwn()
    {
        const string map = "Zz01_Valley_Child";
        var dump = NewMaps.Open(new ProjectRequest { Dump = Path.Combine(_root.Path, "romfs"), NewMaps = [new NewMapEntry { Name = map, Label = "Valley", From = SyntheticLight.Map }] });
        string file = "romfs/" + MapLightFiles.FileOf(map);
        // (as an export that is not to be shared has it, with what another part changed in it before)
        var had = (Dictionary<string, object?>)Byml.Load(dump.Read(MapLightFiles.FileOf(map)))!;
        had["SoundSceneryName"] = "Another";
        var mod = new ModBuild(dump, _root.Path, "local/looks", true, [(file, BymlWriter.Dump(had))], _said) { Lights = [new(map, map, false, [], SyntheticLight.Town)] };
        ModParts.Add(mod, ModTurn.AfterMaps);
        var values = (Dictionary<string, object?>)Byml.Load(Assert.Single(mod.Files).Data)!;
        Assert.Equal((file, SyntheticLight.World("Town"), "Town"), (mod.Files[0].Path, values[MapLightFiles.WorldKey], values[MapLightFiles.EnvSetKey]));
        Assert.Equal("Another", values["SoundSceneryName"]);
        Assert.DoesNotContain(map, MapLooks.Places(new LightFiles(dump)));
        Assert.Empty(_said);
    }

    [Fact]
    public void TheEditorShowsTheLightThatIsChosen()
    {
        var game = new LightFiles(_dump);
        string World((string, string)? look, out string why) => LightFiles.NameOf(MapLightFiles.Of(MapLights.Files(game, _root.Path, look, out why), SyntheticLight.Map)!.World);
        Assert.Equal("Meadow", World(null, out _));
        Assert.Equal("Town", World((SyntheticLight.Map, SyntheticLight.Town), out string why));
        Assert.Empty(why);
        Assert.Equal("Meadow", World((SyntheticLight.Map, "Nowhere"), out why));
        Assert.NotEmpty(why);
    }

    [Fact]
    public void WhatTheAuthorSaysInAFileOfTheirsIsMeant()
    {
        var game = new LightFiles(_dump);
        var docs = new LightDocs(game);
        MapLooks.Put(docs, _root.Path, SyntheticLight.Map, SyntheticLight.Town, "word");
        string path = MapLightFiles.FileOf(SyntheticLight.Map);
        var files = docs.Files(where => where == path ? new(game.Raw(path)!) { [MapLightFiles.EnvSetKey] = "Mine" } : null);
        var of = MapLightFiles.Of(files, SyntheticLight.Map)!;
        Assert.Equal(("Town", "Mine"), (LightFiles.NameOf(of.World), of.EnvSet));
    }
}
