using OcarinaForge.Import;

namespace OcarinaForge.Project.Tests;

/// <summary>Light files for the made-up dump, with none of the game's values: a meadow with day and night, a town with a moving sun, and a cave.</summary>
static class SyntheticLight
{
    public const string Map = "HyruleField_Child", Adult = "HyruleField_Adult", Town = "Town_Child", Cave = "Cave";

    public static string World(string name) => LightFiles.ReferenceTo(LightWorld.FileOf(name));
    public static string PaletteFile(string name) => $"WorldMgr/ResEnvPalette/{name}.game__wm__ResEnvPalette.bgyml";
    public static string TableFile(string name) => $"WorldMgr/ResEnvPaletteTimeTable/{name}.game__wm__ResEnvPaletteTimeTable.bgyml";
    static string Palette(string name) => LightFiles.ReferenceTo(PaletteFile(name));
    static string Table(string name) => LightFiles.ReferenceTo(TableFile(name));

    public static Dictionary<string, object?> Colour(float r, float g, float b) => new() { ["R"] = r, ["G"] = g, ["B"] = b, ["A"] = 1f };

    /// <summary>Puts them into the dump at <paramref name="root"/> (<see cref="SyntheticDump.Write"/>).</summary>
    public static string Write(string root)
    {
        string romfs = Path.Combine(root, "romfs");
        void Put(string path, byte[] data)
        {
            string disk = Path.Combine(romfs, path);
            Directory.CreateDirectory(Path.GetDirectoryName(disk)!);
            File.WriteAllBytes(disk, data);
        }
        void PutMap(string map, string? parent, string? world, string? set, string? lamps, bool terrain = false)
        {
            var values = new Dictionary<string, object?>();
            if (terrain) { values["TerrainSceneName"] = "Field"; values["TerrainScenePosition"] = new Dictionary<string, object?> { ["X"] = 0f, ["Y"] = 0f, ["Z"] = 0f }; }
            if (parent is not null) values["$parent"] = LightFiles.ReferenceTo(MapLightFiles.FileOf(parent));
            if (world is not null) values[MapLightFiles.WorldKey] = World(world);
            if (set is not null) values[MapLightFiles.EnvSetKey] = set;
            if (lamps is not null) values[MapLightFiles.LampsKey] = LightFiles.ReferenceTo(LampFiles.FileOf(lamps));
            Put(MapLightFiles.FileOf(map), BymlWriter.Dump(values));
        }
        PutMap(Map, null, "Meadow", "Meadow", Map, terrain: true);
        PutMap(Adult, Map, null, null, null);
        PutMap(Town, null, "Town", "Town", null);
        PutMap(Cave, null, "Cave", "Dungeon", Cave);

        Dictionary<string, byte[]> members = [];
        void Pack(string path, Dictionary<string, object?> values) => members[path] = BymlWriter.Dump(values);
        Pack(PaletteFile("Parent"), new()
        {
            ["BgDifColor"] = Colour(1, 1, 1), ["BgDifIntensity"] = 1000f, ["HemiLightColorTop"] = Colour(0.5f, 0.5f, 1), ["HemiLightColorBottom"] = Colour(0.25f, 0.25f, 0.25f),
            ["HemiLightIntensity"] = 1f, ["ExposureValue"] = 10f, ["BloomIntensity"] = 0.25f, ["WhiteBalanceTemperature"] = 6500f, ["VolumeFogIsEnabled"] = true,
            ["VolumeFogParams1"] = new Dictionary<string, object?> { ["EmissionColor"] = Colour(0, 0.5f, 0.5f), ["EmissionDensity"] = 5f, ["NearDensity"] = 1f },
        });
        Pack(PaletteFile("Meadow_Noon"), new() { ["$parent"] = Palette("Parent"), ["Name"] = "Meadow_Noon", ["BgDifColor"] = Colour(1, 0.5f, 0.25f), ["VolumeFogParams1"] = new Dictionary<string, object?> { ["EmissionDensity"] = 3f } });
        Pack(PaletteFile("Meadow_Night"), new() { ["$parent"] = Palette("Parent"), ["Name"] = "Meadow_Night", ["BgDifColor"] = Colour(0, 0.5f, 1), ["BgDifIntensity"] = 500f, ["ExposureValue"] = 8f });
        Pack(PaletteFile("Town_Clear"), new() { ["$parent"] = Palette("Parent"), ["Name"] = "Town_Clear", ["HemiLightIntensity"] = 2f });
        Pack(PaletteFile("Town_Cloudy"), new() { ["$parent"] = Palette("Town_Clear"), ["Name"] = "Town_Cloudy", ["BgDifIntensity"] = 10f });
        Pack(PaletteFile("Cave"), new() { ["$parent"] = Palette("Parent"), ["Name"] = "Cave", ["BgDifIntensity"] = 0f, ["ExposureValue"] = 3f });
        Dictionary<string, object?> Time(string name, string palette, int? hour, int? minute, float blend)
        {
            var entry = new Dictionary<string, object?> { ["Name"] = name, ["EnvPalette"] = Palette(palette), ["BlendTime"] = blend };
            if (hour is { } h) entry["Hour"] = h;
            if (minute is { } m) entry["Min"] = m;
            return entry;
        }
        Pack(TableFile("Meadow"), new()
        {
            ["Name"] = "Meadow", ["IsForceMainLight"] = true, ["MainLight_Azimuth"] = 330f, ["MainLight_Elevation"] = 50f,
            ["TimeTableArray"] = new List<object?> { Time("Noon", "Meadow_Noon", 5, 30, 60), Time("Night", "Meadow_Night", 19, 30, 60) },
        });
        Pack(TableFile("Meadow_Later"), new() { ["$parent"] = Table("Meadow"), ["Name"] = "Meadow_Later" });
        Pack(TableFile("Town_Clear"), new() { ["Name"] = "Town_Clear", ["TimeTableArray"] = new List<object?> { Time("Common", "Town_Clear", null, null, 0) } });
        Pack(TableFile("Town_Cloudy"), new() { ["Name"] = "Town_Cloudy", ["TimeTableArray"] = new List<object?> { Time("Common", "Town_Cloudy", null, null, 0) } });
        Put(LightFiles.PalettePack, SarcArchive.Pack(members));
        Put("Pack/Bootup.Test.pack.zs", SarcArchive.Pack(new Dictionary<string, byte[]>
        {
            [LightWorld.FileOf("Field")] = BymlWriter.Dump(new Dictionary<string, object?>
            {
                ["IsSolarMotion"] = true, ["SunRiseAzimuth"] = 90f, ["SunriseHoure"] = 6, ["SunsetHoure"] = 18, ["SunElevation"] = 40f, ["MoonElevation"] = 30f, ["MainLightMinElevation"] = 10f,
            }),
        }));
        Put(LightWorld.FileOf("Meadow"), BymlWriter.Dump(new Dictionary<string, object?>
        {
            ["Name"] = "Meadow", ["BasePalette_Bluesky"] = Table("Meadow"), ["BasePalette_Cloudy"] = Table("Meadow"), ["DefaultEnvPalette"] = "", ["MainLightAzimuth"] = 10f, ["MainLightElevation"] = 20f,
            ["ConditionEnvTimePalette"] = new List<object?> { new Dictionary<string, object?> { ["GameDataCondition"] = "After", ["BasePalette_Bluesky"] = Table("Meadow_Later"), ["BasePalette_Cloudy"] = Table("Meadow_Later") } },
        }));
        Put(LightWorld.FileOf("Town"), BymlWriter.Dump(new Dictionary<string, object?>
            { ["$parent"] = World("Field"), ["Name"] = "Town", ["BasePalette_Bluesky"] = Table("Town_Clear"), ["BasePalette_Cloudy"] = Table("Town_Cloudy") }));
        Put(LightWorld.FileOf("Cave"), BymlWriter.Dump(new Dictionary<string, object?> { ["Name"] = "Cave", ["DefaultEnvPalette"] = Palette("Cave"), ["MainLightElevation"] = 90f }));

        Dictionary<string, object?> At(float x, float y, float z) => new() { ["X"] = x, ["Y"] = y, ["Z"] = z };
        const uint hash = 77;
        Put(LampFiles.FileOf(Map), BymlWriter.Dump(new Dictionary<string, object?>
        {
            ["Hash"] = hash,
            [LampFiles.Groups] = new Dictionary<string, object?>
            {
                ["Doors"] = new Dictionary<string, object?>
                {
                    ["EnableGroupOffset"] = false, ["Hash"] = hash,
                    [LampFiles.Placed] = new Dictionary<string, object?>
                    {
                        ["DoorA"] = new Dictionary<string, object?>
                        {
                            [LampFiles.KindKey] = LampFiles.SpotType, ["Position"] = At(1, 2, 3), ["Latitude"] = 90f, ["Longitude"] = 90f, ["RandomHash"] = 5u,
                            [LampFiles.SpotKey] = LightFiles.ReferenceTo(LampFiles.SettingFile("Door", true)), [LampFiles.PointKey] = "",
                        },
                        ["Fire"] = new Dictionary<string, object?>
                            { ["Position"] = At(4, 5, 6), ["RandomHash"] = 6u, [LampFiles.PointKey] = LightFiles.ReferenceTo(LampFiles.SettingFile("Flame", false)) },
                        ["Tone"] = new Dictionary<string, object?> { [LampFiles.KindKey] = LampFiles.AmplifierType, ["Position"] = At(0, 0, 0), ["RandomHash"] = 7u },
                        ["Lost"] = new Dictionary<string, object?>
                            { ["Position"] = At(7, 8, 9), ["RandomHash"] = 8u, [LampFiles.PointKey] = LightFiles.ReferenceTo(LampFiles.SettingFile("Gone", false)) },
                    },
                },
            },
        }));
        Put(LampFiles.FileOf(Cave), BymlWriter.Dump(new Dictionary<string, object?> { ["Hash"] = 78u }));
        Put(LampFiles.SettingFile("Flame", false), BymlWriter.Dump(new Dictionary<string, object?>
        {
            ["Name"] = "Flame", ["Color"] = Colour(1, 0.5f, 0), ["ColorTemperature"] = 2000f, ["IsUseColorTemperature"] = true, ["Intensity"] = 9f, ["IsEnableExposure"] = false,
            ["SourceRadius"] = 0.5f, ["IsEnableFlickering"] = true, ["FlickeringIntensityRate"] = 0.25f, ["FlickeringSpeed"] = 0.1f,
        }));
        Put(LampFiles.SettingFile("White", false), BymlWriter.Dump(new Dictionary<string, object?> { ["Name"] = "White", ["Intensity"] = 3f, ["IsEnableExposure"] = false }));
        Put(LampFiles.SettingFile("Sun", false), BymlWriter.Dump(new Dictionary<string, object?> { ["Name"] = "Sun", ["Intensity"] = 500f }));
        Put(LampFiles.SettingFile("Door", true), BymlWriter.Dump(new Dictionary<string, object?>
            { ["Name"] = "Door", ["Intensity"] = 10f, ["IsEnableExposure"] = false, ["InnerAngle"] = 10f, ["OuterAngle"] = 25f, ["SourceAttenuationDistance"] = 2f }));
        Put(LampFiles.SettingFile("DoorWarm", true), BymlWriter.Dump(new Dictionary<string, object?>
            { ["$parent"] = LightFiles.ReferenceTo(LampFiles.SettingFile("Door", true)), ["Name"] = "DoorWarm", ["ColorTemperature"] = 3000f, ["IsUseColorTemperature"] = true }));
        return root;
    }
}
