using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>A light node of a map's scene.</summary>
/// <param name="Path">The node, to name it by.</param>
/// <param name="Name">The node's name.</param>
/// <param name="Key">Which lamp of the game's it is (<see cref="GameLamp.Key"/>), or empty for one that was added.</param>
/// <param name="Latitude">For a spot, as <see cref="GameLamp"/> has it.</param>
/// <param name="Setting">The game's light setting it was given, or empty.</param>
/// <param name="Now">What the node shows.</param>
/// <param name="Given">What Forge gave it for its setting, or null for a light that Forge gave nothing.</param>
/// <param name="Unit">What a strength of 1 was in Godot's energy then (<see cref="EditorLamps.Unit"/>).</param>
/// <param name="Attenuation">How the node lessens. The game has nothing for it, so any other than its own is only seen in Godot.</param>
/// <param name="Near">For a spot: how far from it its light is to be whole, or null when that was not set (<see cref="MapLamps.NearOf"/>).</param>
public sealed record LampNode(string Path, string Name, string Key, bool Spot, double X, double Y, double Z, double Latitude, double Longitude, string Setting,
    ShownLamp Now, ShownLamp? Given, double Unit, double Attenuation = EditorLamps.Attenuation, double? Near = null)
{
    /// <summary>The energy that counts. The game's lamps have no range, so one that Forge gave a light and that is to go further is a stronger one.</summary>
    public double Energy => Given is { } given && ShownLamp.Near(given.Energy, Now.Energy) && !ShownLamp.Near(given.Range, Now.Range) ? EditorLamps.EnergyOf(Now.Range) : Now.Energy;

    /// <summary>Whether it fades as the game's lamps do.</summary>
    public bool FadesRight => Math.Abs(Attenuation - EditorLamps.Attenuation) < 0.01;

    /// <summary>Whether its light ends in Godot where the game's is still seen: with more energy and the range as it was, or as Godot's own light comes.</summary>
    public bool EndsEarly => Now.Range * Seen < EditorLamps.RangeOf(Energy);

    /// <summary>Whether it is a stronger light in the game than the node is, or a weaker one (-1): its range was changed, and not its energy.</summary>
    public int Stronger => Energy > Now.Energy * Seen ? 1 : Energy * Seen < Now.Energy ? -1 : 0;

    /// <summary>How many times more is a difference that is seen.</summary>
    const double Seen = 1.5;
}

/// <summary>What a map's scene says of its light.</summary>
/// <param name="Map">The map, as the game names it.</param>
/// <param name="Path">The scene.</param>
/// <param name="Filled">The scene has been given the game's lamps, so one that is not there was taken out.</param>
/// <param name="Look">The light chosen for the map (<see cref="MapLooks.Meta"/>), or empty.</param>
public sealed record MapLightNodes(string Map, string Path, bool Filled, IReadOnlyList<LampNode> Lamps, string Look = "");

/// <summary>Turns the light nodes of the maps into the game's lamp files.</summary>
public static class MapLamps
{
    /// <summary>The group node of a map's lamps, and what the nodes in it say.</summary>
    public const string Group = "Lamps", FilledMeta = "ocarina_lamps", KeyMeta = "ocarina_lamp", SettingMeta = "ocarina_lamp_light", GivenMeta = "ocarina_lamp_given", UnitMeta = "ocarina_lamp_unit", NearMeta = "ocarina_lamp_near";

    /// <summary>The group the added lamps have in the game's file.</summary>
    const string Added = "Forge";

    const double Moved = 0.001, Turned = 0.05;

    /// <summary>The maps that take their lamps from the same file, without this one.</summary>
    public static List<string> Sharing(LightFiles files, string map, string lamps) => lamps.Length == 0 ? []
        : [.. files.All(MapLightFiles.Folder, MapLightFiles.Ending).Select(LightFiles.NameOf).Where(other => other != map && MapLightFiles.Of(files, other)?.Lamps == lamps)];

    /// <summary>
    /// Whether what is changed for a map goes into the game's own file. Otherwise another map that does not hang on this one has
    /// the same file, or the map has none, and it gets one of its own.
    /// </summary>
    static bool InPlace(LightFiles game, MapLightFiles of) => of.Lamps.Length > 0 && game.Raw(of.Lamps) is not null
        && !Sharing(game, of.Map, of.Lamps).Except(MapLightFiles.Below(game, of.Map)).Any();

    /// <summary>Which of the nodes that say they are one lamp is it. The others were copied: the name tells, as Godot gives a copy another.</summary>
    public static LampNode Original(IEnumerable<LampNode> same, GameLamp lamp) => same.FirstOrDefault(node => node.Name == ProjectPaths.Safe(lamp.Name)) ?? same.First();

    /// <summary>
    /// From how far away a spot's light is whole. Godot has nothing for it and shows the light bright up to the lamp, so one that
    /// an author chose is that in the game too until they set this. A lamp of the game's keeps what it has, and so does a copy of it.
    /// </summary>
    /// <param name="lamp">The game's lamp that the node is, or that it was copied from.</param>
    public static double NearOf(LightFiles game, LampNode node, GameLamp? lamp) => !node.Spot ? 0
        : node.Near ?? (lamp is { Kind: LampKind.Spot } && lamp.Setting == node.Setting ? LampFiles.Setting(game, node.Setting, true)?.Near ?? 0 : 0);

    /// <summary>Puts what a map's nodes changed into the files.</summary>
    /// <param name="word">The mod's word, for the names of its own files (<see cref="GroundPickups.Word"/>).</param>
    public static void Add(LightDocs docs, MapLightNodes map, string word, List<string> warnings)
    {
        var game = docs.Game;
        if (MapLightFiles.Of(game, map.Map) is not { } of)
        {
            if (map.Lamps.Count > 0) warnings.Add($"{map.Path}: the game has no parameter file for this map, so its lamps are not exported.");
            return;
        }
        var lamps = LampFiles.Lamps(game, of.Lamps);
        var known = lamps.ToDictionary(lamp => lamp.Key, StringComparer.Ordinal);
        bool inPlace = InPlace(game, of);
        Dictionary<string, object?>? file = null;
        foreach (var node in map.Lamps.Where(node => !node.FadesRight))
            warnings.Add($"{Where(node)}: its Attenuation is {Math.Round(node.Attenuation, 2).ToString(System.Globalization.CultureInfo.InvariantCulture)}, and the game's lamps have none. "
                + $"So it lights {(node.Attenuation < EditorLamps.Attenuation ? "less" : "more")} in the game than Godot shows. The lamp's Inspector has a button that shows it as it will be.");

        var stands = new HashSet<string>(StringComparer.Ordinal);
        var added = new List<LampNode>();
        foreach (var same in map.Lamps.GroupBy(node => known.ContainsKey(node.Key) ? node.Key : "").OrderBy(group => group.Key, StringComparer.Ordinal))
        {
            if (same.Key.Length == 0) { added.AddRange(same); continue; }
            var lamp = known[same.Key];
            var original = Original(same, lamp);
            stands.Add(same.Key);
            added.AddRange(same.Where(node => node != original));
            Changed(lamp, original);
        }
        if (map.Filled)
            foreach (var lamp in lamps.Where(lamp => lamp.Kind != LampKind.Amplifier && !stands.Contains(lamp.Key)))
            {
                var own = inPlace ? (File().GetValueOrDefault(LampFiles.Groups) as Dictionary<string, object?>)?.GetValueOrDefault(lamp.Group) as Dictionary<string, object?> : null;
                if (own?.GetValueOrDefault(LampFiles.Placed) is Dictionary<string, object?> placed && placed.Remove(lamp.Name)) continue;
                // It is in the file the map's own hangs on, of which nothing can be taken away. So it stays, and gives no light.
                string dark = $"Dark_{word}", none = LampFiles.SettingFile(dark, lamp.Kind == LampKind.Spot);
                if (!docs.Own.ContainsKey(none))
                    docs.Add(none, new(StringComparer.Ordinal) { ["Intensity"] = 0f, ["IsEnableExposure"] = false, ["Name"] = dark });
                Lamp(lamp.Group, lamp.Name)[lamp.Kind == LampKind.Spot ? LampFiles.SpotKey : LampFiles.PointKey] = LightFiles.ReferenceTo(none);
            }
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var node in added.OrderBy(node => node.Path, StringComparer.Ordinal))
        {
            string name = ProjectPaths.Safe(node.Name), one = name;
            for (int number = 2; !names.Add(one); number++) one = $"{name}_{number}";
            string setting = Setting(node);
            if (setting.Length == 0)
            {
                warnings.Add($"{Where(node)}: this lamp has no light, so it is not exported. Choose one in the Inspector.");
                continue;
            }
            var values = Lamp(Added, one);
            uint hash = Hash($"{map.Map}/{one}");
            if (node.Spot) values[LampFiles.KindKey] = LampFiles.SpotType;
            Light(values, node, setting);
            Place(values, node);
            if (node.Spot) Turn(values, node);
            values["RandomHash"] = hash;
        }
        return;

        string Where(LampNode node) => $"{map.Map}, {node.Path}";

        void Changed(GameLamp lamp, LampNode node)
        {
            if (node.Spot != (lamp.Kind == LampKind.Spot))
            {
                warnings.Add($"{Where(node)}: a lamp of the game's stays the kind it is, so this is as it was. Add a lamp of the other kind, and remove this one.");
                return;
            }
            bool moved = Math.Abs(node.X - lamp.X) > Moved || Math.Abs(node.Y - lamp.Y) > Moved || Math.Abs(node.Z - lamp.Z) > Moved;
            bool turned = node.Spot && Between(lamp.Direction, GameLamp.DirectionOf(node.Latitude, node.Longitude)) > Turned;
            string setting = Setting(node);
            bool other = setting.Length > 0 && setting != lamp.Setting;
            if (!moved && !turned && !other) return;
            var values = Lamp(lamp.Group, lamp.Name);
            if (other) Light(values, node, setting);
            if (moved) Place(values, node);
            if (turned) Turn(values, node);
        }

        // The file the map's changes go into, made when the first is.
        Dictionary<string, object?> File()
        {
            if (file is not null) return file;
            if (inPlace) return file = docs.Change(of.Lamps);
            string own = LampFiles.FileOf($"{map.Map}_{word}");
            file = new Dictionary<string, object?>(StringComparer.Ordinal);
            if (of.Lamps.Length > 0 && game.Raw(of.Lamps) is not null) file[LightFiles.Parent] = LightFiles.ReferenceTo(of.Lamps);
            else file["Hash"] = Hash(own);
            docs.Add(own, file);
            docs.Change(MapLightFiles.FileOf(map.Map))[MapLightFiles.LampsKey] = LightFiles.ReferenceTo(own);
            return file;
        }

        // A lamp's values in that file, for what is changed of it.
        Dictionary<string, object?> Lamp(string group, string name)
        {
            var groups = LightDocs.Group(File(), LampFiles.Groups);
            bool made = groups.GetValueOrDefault(group) is null;
            var held = LightDocs.Group(groups, group);
            if (made && !lamps.Any(lamp => lamp.Group == group))
            {
                held["EnableGroupOffset"] = false;
                held["Hash"] = (File().GetValueOrDefault("Hash") ?? game.Read(of.Lamps)?.GetValueOrDefault("Hash")) is { } hash ? hash : Hash(group);
            }
            return LightDocs.Group(LightDocs.Group(held, LampFiles.Placed), name);
        }

        void Light(Dictionary<string, object?> values, LampNode node, string setting) =>
            values[node.Spot ? LampFiles.SpotKey : LampFiles.PointKey] = LightFiles.ReferenceTo(LampFiles.SettingFile(setting, node.Spot));

        static void Place(Dictionary<string, object?> values, LampNode node)
        {
            var at = LightDocs.Group(values, "Position");
            (at["X"], at["Y"], at["Z"]) = ((float)node.X, (float)node.Y, (float)node.Z);
        }

        static void Turn(Dictionary<string, object?> values, LampNode node) => (values["Latitude"], values["Longitude"]) = ((float)node.Latitude, (float)node.Longitude);

        string Setting(LampNode node) => OwnSetting(docs, node, word, NearOf(game, node, known.GetValueOrDefault(node.Key)));
    }

    /// <summary>
    /// The light setting of a node: the game's that was chosen, or one of the mod's own when the node shows another colour, energy,
    /// range or angle than that gives, or when its light is whole from another distance on. Two that are the same are one.
    /// </summary>
    static string OwnSetting(LightDocs docs, LampNode node, string word, double near)
    {
        var game = docs.Game;
        var chosen = LampFiles.Setting(game, node.Setting, node.Spot);
        if (chosen is null && node.Given is { } nothing && nothing.Same(node.Now)) return node.Setting;
        bool nearer = node.Spot && !ShownLamp.Near(chosen?.Near ?? 0, near);
        if (chosen is not null && !nearer && node.Given is { } same && same.Same(node.Now)) return node.Setting;
        double energy = node.Energy;
        double unit = node.Unit > 0 ? node.Unit : EditorLamps.Unit(true, 0);
        var values = new Dictionary<string, object?>(StringComparer.Ordinal);
        if (chosen is null)
        {
            values["IsEnableExposure"] = false;
            values["SourceRadius"] = 0.1f;
            unit = EditorLamps.Unit(true, 0);
        }
        else values[LightFiles.Parent] = LightFiles.ReferenceTo(LampFiles.SettingFile(node.Setting, node.Spot));
        if (chosen is null || node.Given is not { } was || !was.SameColour(node.Now))
        {
            var colour = LightColour.FromScreen(node.Now.Colour.R, node.Now.Colour.G, node.Now.Colour.B);
            values["Color"] = new Dictionary<string, object?> { ["R"] = (float)colour.R, ["G"] = (float)colour.G, ["B"] = (float)colour.B, ["A"] = 1f };
            if (chosen?.Temperature is not null) values["IsUseColorTemperature"] = false;
            values["Intensity"] = (float)(energy / unit);
        }
        else if (!ShownLamp.Near(was.Energy, energy)) values["Intensity"] = (float)(was.Energy > 0 ? chosen.Strength * energy / was.Energy : energy / unit);
        if (node.Spot && (chosen is null || node.Given is not { } before || !ShownLamp.Near(before.Angle, node.Now.Angle)))
        {
            values["OuterAngle"] = (float)node.Now.Angle;
            values["InnerAngle"] = (float)(chosen is { Outer: > 0 } ? chosen.Inner / chosen.Outer * node.Now.Angle : node.Now.Angle * 0.5);
        }
        if (nearer) values[LampFiles.NearKey] = (float)near;
        // Two lamps with the same light have one file.
        foreach (var (path, had) in docs.Own)
            if (path.StartsWith(node.Spot ? LampFiles.SpotFolder : LampFiles.PointFolder, StringComparison.Ordinal)
                && PatchDiff.Ops(had.Where(pair => pair.Key != "Name").ToDictionary(pair => pair.Key, pair => pair.Value), values).Count == 0) return LightFiles.NameOf(path);
        string name = $"{ProjectPaths.Safe(node.Name).Replace('.', '_')}_{word}", one = name;
        for (int number = 2; docs.Own.ContainsKey(LampFiles.SettingFile(one, node.Spot)); number++) one = $"{name}_{number}";
        values["Name"] = one;
        docs.Add(LampFiles.SettingFile(one, node.Spot), values);
        return one;
    }

    static double Between((double X, double Y, double Z) a, (double X, double Y, double Z) b) => Math.Acos(Math.Clamp(a.X * b.X + a.Y * b.Y + a.Z * b.Z, -1, 1)) * 180 / Math.PI;

    static uint Hash(string text) => Convert.ToUInt32(GroundPickups.Word(text)[1..], 16);
}
