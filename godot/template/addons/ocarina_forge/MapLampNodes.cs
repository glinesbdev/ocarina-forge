using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// The lamps of a map as Godot's own lights, in a group of the map's scene. The game's are put there the first time a map is
/// opened, and are the scene's from then on. Any light an author puts in a map is a lamp too.
/// </summary>
internal static class MapLampNodes
{
    /// <summary>
    /// Puts the game's lamps in a map that has not had them yet. It is no step to undo and does not mark the scene as changed:
    /// lamps that are as the game has them are nothing of the mod.
    /// </summary>
    public static void Fill(Node3D map, LightFiles game)
    {
        if (map.HasMeta(MapLamps.FilledMeta) || MapLightFiles.Of(game, MapLightView.NameOf(map)) is not { } of) return;
        var lamps = LampFiles.Lamps(game, of.Lamps).Where(lamp => lamp.Kind != LampKind.Amplifier).ToList();
        if (lamps.Count == 0) return;
        double exposure = EditorLamps.Exposure(game, of.World);
        if (map.GetNodeOrNull<Node3D>(MapLamps.Group) is not { } group)
        {
            map.AddChild(group = new Node3D { Name = MapLamps.Group });
            group.Owner = map;
        }
        foreach (var lamp in lamps)
        {
            bool spot = lamp.Kind == LampKind.Spot;
            Light3D node = spot ? new SpotLight3D() : new OmniLight3D();
            node.Name = ProjectPaths.Safe(lamp.Name);
            node.Position = new Vector3((float)lamp.X, (float)lamp.Y, (float)lamp.Z);
            if (spot)
            {
                var (x, y, z) = lamp.Direction;
                node.Basis = Basis.LookingAt(new Vector3((float)x, (float)y, (float)z), Math.Abs(y) > 0.99 ? Vector3.Forward : Vector3.Up);
            }
            node.SetMeta(MapLamps.KeyMeta, lamp.Key);
            foreach (var (property, value) in Values(game, lamp.Setting, spot, exposure)) node.Set(property, value);
            foreach (var (name, value) in Metas(game, lamp.Setting, spot, exposure)) node.SetMeta(name, value);
            group.AddChild(node, true);
            node.Owner = map;
        }
        map.SetMeta(MapLamps.FilledMeta, true);
    }

    /// <summary>A new lamp, with the light of a flame.</summary>
    public static OmniLight3D New(LightFiles? game, double exposure)
    {
        var lamp = new OmniLight3D { Name = "Lamp", Position = new Vector3(0, 1.5f, 0), OmniAttenuation = (float)EditorLamps.Attenuation, LightColor = new Color(1, 0.7f, 0.4f) };
        if (game is null || LampFiles.Setting(game, LampWords.Flame, false) is null) return lamp;
        foreach (var (property, value) in Values(game, LampWords.Flame, false, exposure)) lamp.Set(property, value);
        foreach (var (name, value) in Metas(game, LampWords.Flame, false, exposure)) lamp.SetMeta(name, value);
        return lamp;
    }

    static (ShownLamp Shown, double Unit) Given(LightFiles game, string setting, bool spot, double exposure)
    {
        // (some lamps of the game's name a light it does not have, and so give none)
        if (LampFiles.Setting(game, setting, spot) is not { } light) return (new ShownLamp(LightColour.White, 0, 1, spot ? 45 : 0), EditorLamps.Unit(true, 0));
        double unit = EditorLamps.Unit(light.Steady, exposure);
        return (EditorLamps.Of(light, unit), unit);
    }

    /// <summary>What Godot's node has for a light of the game's.</summary>
    public static List<(StringName Property, Variant Value)> Values(LightFiles game, string setting, bool spot, double exposure)
    {
        var (shown, _) = Given(game, setting, spot, exposure);
        List<(StringName, Variant)> values =
        [
            (Light3D.PropertyName.LightColor, new Color((float)shown.Colour.R, (float)shown.Colour.G, (float)shown.Colour.B)),
            (Light3D.PropertyName.LightEnergy, (float)shown.Energy),
        ];
        if (spot) values.AddRange([(SpotLight3D.PropertyName.SpotRange, (float)shown.Range), (SpotLight3D.PropertyName.SpotAttenuation, (float)EditorLamps.Attenuation), (SpotLight3D.PropertyName.SpotAngle, (float)shown.Angle)]);
        else values.AddRange([(OmniLight3D.PropertyName.OmniRange, (float)shown.Range), (OmniLight3D.PropertyName.OmniAttenuation, (float)EditorLamps.Attenuation)]);
        return values;
    }

    /// <summary>What a node keeps of a light of the game's: which it is, and what it was shown as, so that what an author changes is known.</summary>
    public static List<(StringName Name, Variant Value)> Metas(LightFiles game, string setting, bool spot, double exposure)
    {
        var (shown, unit) = Given(game, setting, spot, exposure);
        return
        [
            (MapLamps.SettingMeta, setting),
            (MapLamps.GivenMeta, new[] { shown.Colour.R, shown.Colour.G, shown.Colour.B, shown.Energy, shown.Range, shown.Angle }),
            (MapLamps.UnitMeta, unit),
        ];
    }

    /// <summary>What a light node is, as the export reads it.</summary>
    /// <param name="at">Where it is in the map.</param>
    public static LampNode Of(Light3D node, Transform3D at, string path)
    {
        var spot = node as SpotLight3D;
        var toward = (-at.Basis.Z).Normalized();
        var (latitude, longitude) = GameLamp.AnglesOf(toward.X, toward.Y, toward.Z);
        var colour = node.LightColor;
        var now = new ShownLamp(new LightColour(colour.R, colour.G, colour.B), node.LightEnergy, spot?.SpotRange ?? ((OmniLight3D)node).OmniRange, spot?.SpotAngle ?? 0);
        var kept = node.GetMeta(MapLamps.GivenMeta, System.Array.Empty<double>()).AsFloat64Array();
        ShownLamp? given = kept.Length == 6 ? new ShownLamp(new LightColour(kept[0], kept[1], kept[2]), kept[3], kept[4], kept[5]) : null;
        return new LampNode(path, node.Name, node.GetMeta(MapLamps.KeyMeta, "").AsString(), spot is not null, at.Origin.X, at.Origin.Y, at.Origin.Z, latitude, longitude,
            node.GetMeta(MapLamps.SettingMeta, "").AsString(), now, given, node.GetMeta(MapLamps.UnitMeta, 0.0).AsDouble(), spot?.SpotAttenuation ?? ((OmniLight3D)node).OmniAttenuation,
            node.HasMeta(MapLamps.NearMeta) ? Math.Max(0, node.GetMeta(MapLamps.NearMeta).AsDouble()) : null);
    }

    /// <summary>What a map's scene says of its light.</summary>
    public static MapLightNodes Read(Node3D map, string banc, string scene) =>
        new(Blocks.GameMapName(banc), scene, map.HasMeta(MapLamps.FilledMeta), Lamps(map), map.GetMeta(MapLooks.Meta, "").AsString());

    /// <summary>Whether a node was copied from the one that is a lamp of the game's, and so is one more.</summary>
    public static bool IsCopy(Node3D map, Light3D node, GameLamp lamp) => node.Name != ProjectPaths.Safe(lamp.Name)
        && Lamps(map).Where(other => other.Key == lamp.Key).ToList() is { Count: > 1 } same && MapLamps.Original(same, lamp).Path != map.GetPathTo(node).ToString();

    /// <summary>The lamps of a map's scene. Lights inside a model are the model's.</summary>
    static List<LampNode> Lamps(Node3D map)
    {
        var lamps = new List<LampNode>();
        // The export leaves out the root's own place too.
        foreach (var child in map.GetChildren()) Walk(child, Transform3D.Identity, child.Name);
        return lamps;

        void Walk(Node node, Transform3D parent, string path)
        {
            if (MapEditDock.IsActor(node)) return;
            var at = node is Node3D spatial ? spatial.TopLevel ? spatial.Transform : parent * spatial.Transform : parent;
            if (node is OmniLight3D or SpotLight3D) lamps.Add(Of((Light3D)node, at, path));
            foreach (var child in node.GetChildren()) Walk(child, at, $"{path}/{child.Name}");
        }
    }
}
