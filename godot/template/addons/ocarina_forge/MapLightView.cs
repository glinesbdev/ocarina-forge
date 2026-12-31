using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// Shows the map scene that is open in the game's light, at the hour the author chose. It is only how the editor looks at the
/// map: the light is given to the view and to a sun that no file has, so the scene is not changed, saved or exported with it.
/// </summary>
/// <remarks>What it puts into the scene is of Godot's own kind. A script there would hold on to the project's code while a build replaces it.</remarks>
[Tool]
internal partial class MapLightView : Node, IModFileUser
{
    const string Section = "ocarina_forge_light", Itself = "forge_map_light", SunName = "ForgeGameSun";

    public static MapLightView? Current => EditorInterface.Singleton.GetBaseControl().GetTree()?.GetFirstNodeInGroup(Itself) as MapLightView;

    /// <summary>The game's light is shown, and not the editor's plain one.</summary>
    public bool Game { get; private set; } = true;
    public bool Mist { get; private set; } = true;
    public bool Cloudy { get; private set; }
    public double Hour { get; private set; } = 12;

    readonly Godot.Environment _air = new()
    {
        BackgroundMode = Godot.Environment.BGMode.Sky, AmbientLightSource = Godot.Environment.AmbientSource.Color, TonemapMode = Godot.Environment.ToneMapper.Aces,
        FogMode = Godot.Environment.FogModeEnum.Exponential, FogSkyAffect = 0.3f, GlowHdrThreshold = 1,
        Sky = new Sky { RadianceSize = Sky.RadianceSizeEnum.Size128, SkyMaterial = new ProceduralSkyMaterial { SunAngleMax = 3, EnergyMultiplier = 1 } },
    };
    LightFiles? _files, _game;
    string _why = "", _refused = "";

    // The map and the light chosen for it that the files were read with, and that are shown.
    (string Map, string Look) _of, _shown;

    public override void _EnterTree()
    {
        AddToGroup(Itself);
        AddToGroup(ModFileWatch.Group);
        var settings = EditorInterface.Singleton.GetEditorSettings();
        Game = settings.GetProjectMetadata(Section, "game", true).AsBool();
        Mist = settings.GetProjectMetadata(Section, "mist", true).AsBool();
        Cloudy = settings.GetProjectMetadata(Section, "cloudy", false).AsBool();
        Hour = settings.GetProjectMetadata(Section, "hour", 12.0).AsDouble();
    }

    /// <summary>The map scene that is open, or null.</summary>
    public static Node3D? Map(Node? root) => root is Node3D map && map.HasMeta("ocarina_banc") ? map : null;

    /// <summary>The map's name in the game.</summary>
    public static string NameOf(Node3D map) => Blocks.GameMapName(map.GetMeta("ocarina_banc").AsString());

    static Node3D? Open => Map(EditorInterface.Singleton.GetEditedSceneRoot());

    static string Project => ProjectSettings.GlobalizePath("res://");

    /// <summary>The light chosen for a map (<see cref="MapLooks"/>), or empty for its own.</summary>
    public static string LookOf(Node3D map) => map.GetMeta(MapLooks.Meta, "").AsString();

    static (string Map, string Look) Chosen => Open is { } map ? (NameOf(map), LookOf(map)) : ("", "");

    /// <summary>The files as the open map has them now, with what the project changes, or null and <see cref="Why"/>.</summary>
    public LightFiles? Files
    {
        get
        {
            if (_files is not null && _of == Chosen) return _files;
            if (GameFiles is not { } game) return null;
            _of = Chosen;
            try { return _files = MapLights.Files(game, Project, _of.Look.Length > 0 ? _of : null, out _refused); }
            catch (Exception ex) when (ex is InvalidOperationException or ImportException or IOException) { _why = ex.Message; return _files = null; }
        }
    }

    /// <summary>The game's files, without what the project changes, or null when they cannot be read.</summary>
    public LightFiles? GameFiles
    {
        get
        {
            if (_game is not null) return _game;
            try
            {
                _game = new LightFiles(NewMaps.Open(ManifestStore.LoadRequest(Project)));
                _why = "";
            }
            catch (Exception ex) when (ex is InvalidOperationException or ImportException or IOException) { _why = ex.Message; }
            return _game;
        }
    }

    /// <summary>Why a map's light cannot be shown, or empty.</summary>
    public string Why => _why;

    /// <summary>Why the open map cannot have the light chosen for it, or empty.</summary>
    public string Refused => Files is null ? "" : _refused;

    List<string>? _places;

    /// <summary>The game's places a map can have the light of. Read once.</summary>
    public IReadOnlyList<string> Places => GameFiles is not { } game ? [] : _places ??= MapLooks.Places(game);

    /// <summary>How a map is lit, or null when the game's files do not say.</summary>
    public LightWorld? World(Node3D map)
    {
        try
        {
            return Files is { } files && MapLightFiles.Of(files, NameOf(map)) is { World.Length: > 0 } of ? LightWorld.Read(files, of.World) : null;
        }
        catch (Exception ex) when (ex is ImportException or IOException or InvalidDataException) { _why = ex.Message; return null; }
    }

    /// <summary>A map's light as it is shown now, or null when there is none to show.</summary>
    public EditorLight? Light(Node3D map) => World(map) is { } world ? EditorLight.Of(world.At(Hour, Cloudy), world.Sun(Hour, Cloudy)) : null;

    /// <summary>A new lamp for the open map.</summary>
    public static OmniLight3D NewLamp()
    {
        var game = Current?.GameFiles;
        return MapLampNodes.New(game, game is not null && Open is { } map && MapLightFiles.Of(game, NameOf(map)) is { } of ? EditorLamps.Exposure(game, of.World) : 0);
    }

    /// <summary>Another way to look at the maps. It is kept for the project, and is no step to undo: nothing of the mod changes.</summary>
    /// <param name="keep">False while a slider is being dragged.</param>
    public void Look(bool? game = null, bool? mist = null, bool? cloudy = null, double? hour = null, bool keep = true)
    {
        (Game, Mist, Cloudy, Hour) = (game ?? Game, mist ?? Mist, cloudy ?? Cloudy, hour ?? Hour);
        Show();
        if (!keep) return;
        var settings = EditorInterface.Singleton.GetEditorSettings();
        settings.SetProjectMetadata(Section, "game", Game);
        settings.SetProjectMetadata(Section, "mist", Mist);
        settings.SetProjectMetadata(Section, "cloudy", Cloudy);
        settings.SetProjectMetadata(Section, "hour", Hour);
    }

    /// <summary>What the project says of the light may have changed: it is read again.</summary>
    public void Again()
    {
        (_files, _game) = (null, null);
        Show();
    }

    /// <summary>The open map has this light of the author's own.</summary>
    public bool Shows(string id) => MapLooks.OwnOf(Chosen.Look) == id;

    /// <summary>A light of the author's own is another now.</summary>
    public void LightChanged(string id)
    {
        if (!Shows(id)) return;
        _files = null;
        Show();
    }

    public void ModFileChanged(string path)
    {
        if (ModFiles.Of(path) is { Kind: ModFileKind.Light } light) LightChanged(light.Name);
    }

    /// <summary>The maps that are open follow lights that were renamed. (Those that are not are changed on the disk.)</summary>
    public static void FollowRenamed(IEnumerable<(string From, string To)> files)
    {
        foreach (var (from, to) in OwnLightUsers.Renamed(files))
            if (!System.IO.File.Exists(OwnLights.Disk(Project, from)))
                OwnItemFiles.InOpen("Follow your light's name", root =>
                {
                    if (Map(root) is not { } map || LookOf(map) != MapLooks.Named(from)) return false;
                    map.SetMeta(MapLooks.Meta, MapLooks.Named(to));
                    return true;
                });
        Current?.Follow();
    }

    /// <summary>A step was made, undone or redone: another light may be chosen for the open map.</summary>
    public void Follow()
    {
        if (Open is not null && _shown != Chosen) Show();
    }

    public void SceneOpened(Node root) => Callable.From(Opened).CallDeferred();

    void Opened()
    {
        Again();
        if (!IsInsideTree() || Open is not { } map || GameFiles is not { } game) return;
        try { MapLampNodes.Fill(map, game); }
        catch (Exception ex) when (ex is ImportException or IOException or InvalidDataException) { GD.PushWarning($"The lamps of this map cannot be read: {ex.Message}"); }
        try { MapEffectNodes.Fill(map, game.Dump); }
        catch (Exception ex) when (ex is ImportException or IOException or InvalidDataException) { GD.PushWarning($"The effects of this map cannot be read: {ex.Message}"); }
    }

    /// <summary>Gives the open map the light, or its own back.</summary>
    public void Show()
    {
        if (!IsInsideTree() || Open is not { } map || !map.IsInsideTree()) return;
        _shown = Chosen;
        if (Game && Light(map) is { } light) Put(map, light);
        else Plain(map);
    }

    void Put(Node3D map, EditorLight light)
    {
        var sun = map.GetNodeOrNull<DirectionalLight3D>(SunName);
        // (a place that is only lit from its models has nothing here to see it by, so the editor's light stays there)
        if (light.FromModels)
        {
            Drop(sun);
            OwnSun(map, true);
        }
        else
        {
            if (sun is null) map.AddChild(sun = new DirectionalLight3D { Name = SunName }, false, InternalMode.Back);
            sun.LightColor = Screen(light.Sun);
            sun.LightEnergy = (float)light.SunStrength;
            sun.Visible = light.SunStrength > 0;
            var toward = new Vector3((float)light.Toward.X, (float)light.Toward.Y, (float)light.Toward.Z);
            sun.Basis = Basis.LookingAt(-toward, Math.Abs(toward.Y) > 0.99f ? Vector3.Forward : Vector3.Up);
            OwnSun(map, false);
        }
        bool plain = light.FromModels;
        _air.AmbientLightColor = plain ? new Color(EditorRig.AmbientR, EditorRig.AmbientG, EditorRig.AmbientB) : Screen(light.Ambient);
        _air.AmbientLightEnergy = plain ? EditorRig.AmbientEnergy : (float)light.AmbientStrength;
        var sky = (ProceduralSkyMaterial)_air.Sky.SkyMaterial;
        (sky.SkyTopColor, sky.SkyHorizonColor) = (Screen(light.SkyTop), Screen(light.SkyHorizon));
        (sky.GroundBottomColor, sky.GroundHorizonColor) = (Screen(light.Ground), Screen(light.SkyHorizon));
        _air.FogEnabled = Mist && light.FogDensity > 0;
        _air.FogLightColor = Screen(light.Fog);
        _air.FogLightEnergy = (float)light.FogStrength;
        _air.FogDensity = (float)light.FogDensity;
        _air.GlowEnabled = light.Glow > 0;
        _air.GlowIntensity = (float)light.Glow;
        _air.GlowHdrThreshold = (float)light.GlowFrom;
        map.GetWorld3D().Environment = _air;
    }

    static Color Screen(LightColour colour)
    {
        var seen = colour.Screen();
        return new Color((float)seen.R, (float)seen.G, (float)seen.B);
    }

    void Plain(Node3D map)
    {
        Drop(map.GetNodeOrNull<Node>(SunName));
        OwnSun(map, true);
        if (map.GetWorld3D().Environment == _air) map.GetWorld3D().Environment = map.GetNodeOrNull<WorldEnvironment>("WorldEnvironment")?.Environment;
    }

    static void Drop(Node? sun)
    {
        if (sun is null) return;
        sun.GetParent().RemoveChild(sun);
        sun.QueueFree();
    }

    /// <summary>The sun the map scene has for the editor. It is only left out of the picture: the node stays as it is.</summary>
    static void OwnSun(Node3D map, bool shown)
    {
        if (map.GetNodeOrNull<DirectionalLight3D>("Sun") is { } own) RenderingServer.InstanceSetVisible(own.GetInstance(), shown && own.IsVisibleInTree());
    }

    /// <summary>The add-on goes, or its code is built again: the map is as it was.</summary>
    public void Close()
    {
        if (Open is { } map && map.IsInsideTree()) Plain(map);
    }
}
