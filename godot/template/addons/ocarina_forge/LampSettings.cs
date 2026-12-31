using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>The rows of a lamp: which of the game's lights it has, and what the game's numbers of it are.</summary>
[Tool]
public partial class LampSettings : FieldSettings
{
    const string Section = "Lamp in the game", Own = "A light of its own";

    internal Light3D? Lamp { get; set; }

    internal override bool Read()
    {
        if (!IsInstanceValid(Lamp) || !Lamp!.IsInsideTree()) return false;
        Show(Rows());
        return true;
    }

    IEnumerable<InspectorField> Rows()
    {
        if (MapLightView.Current is not { GameFiles: { } game } view) return [Note(Section, "why", "The game's lights cannot be read.", warning: true)];
        if (MapLightView.Map(EditorInterface.Singleton.GetEditedSceneRoot()) is not { } map) return [];
        string name = MapLightView.NameOf(map);
        bool spot = Lamp is SpotLight3D;
        var of = MapLightFiles.Of(game, name);
        var now = MapLampNodes.Of(Lamp!, Lamp!.GlobalTransform, Lamp.Name);
        var lamp = now.Key.Length == 0 || of is null ? null : LampFiles.Lamps(game, of.Lamps).Find(lamp => lamp.Key == now.Key);
        double near = MapLamps.NearOf(game, now, lamp), plain = MapLamps.NearOf(game, now with { Near = null }, lamp);
        if (lamp is not null && MapLampNodes.IsCopy(map, Lamp, lamp)) lamp = null;
        var words = LampWords.All(game, spot);
        string word = now.Setting.Length == 0 ? Own : words.Find(item => item.Setting == now.Setting) is { Word: { } known } ? known : now.Setting;
        var setting = LampFiles.Setting(game, now.Setting, spot);
        bool other = now.Given is not { } given || !given.Same(now.Now), changed = other || now.Near is not null;
        var choices = new List<(string, IReadOnlyList<string>)>
        {
            ("From the game's places", [.. words.Where(item => item.Named).Select(item => item.Word)]), ("Others of the game", [.. words.Where(item => !item.Named).Select(item => item.Word)]),
        };
        if (now.Setting.Length == 0) choices.Insert(0, ("", [Own]));
        var fields = new List<InspectorField>
        {
            new(Section, "light", "Light", "One of the game's lights. Change the colour, the energy or the range below to give the lamp a light of its own, made from this one.")
            {
                Choices = choices, Get = () => word, Changed = () => lamp is null ? changed && setting is not null : changed || now.Setting != lamp.Setting,
                Set = value => { if (words.Find(item => item.Word == value.AsString()) is { Setting: { } chosen }) Give(map, game, of, chosen, spot); },
                Revert = lamp is null && setting is null ? null : () => Give(map, game, of, lamp?.Setting ?? now.Setting, spot),
            },
        };
        if (setting is not null) fields.Add(InspectorField.Fixed(Section, "numbers", "The game's numbers", LampWords.Numbers(setting), "The light this one is made from, as the game has it."));
        if (spot)
            fields.Add(new(Section, "near", "Fades in over", "Nearer to the lamp than this it gives less light in the game, and beside the lamp none. At 0 it is bright up to the lamp, as Godot shows it.")
            {
                Type = Variant.Type.Float, Hint = PropertyHint.Range, HintText = "0,30,0.1,or_greater,suffix:m", Get = () => near, Changed = () => !ShownLamp.Near(near, plain),
                Set = value => FadeIn(map, ShownLamp.Near(value.AsDouble(), plain) ? null : value.AsDouble()), Revert = () => FadeIn(map, null),
            });
        var (from, to) = EditorLamps.LightsWell(now.Energy, near);
        fields.Add(InspectorField.Fixed(Section, "lights", "Lights well", from >= to ? $"weak, brightest {Short(to)} m away" : from < 0.1 ? $"up to {Short(to)} m away" : $"from {Short(from)} to {Short(to)} m away",
            "As bright there as it is at the game's doors, under their lamps. Twice as far takes four times the energy."));
        if (near > 0) fields.Add(Note(Section, "nearer", $"Nearer than {Short(near)} m it gives less light in the game than you see here, and beside the lamp none. Godot cannot show that."));
        if (!now.FadesRight)
            fields.Add(Note(Section, "fades", $"Its Attenuation is {Short(now.Attenuation)}. The game's lamps have none, so this one lights {(now.Attenuation < EditorLamps.Attenuation ? "less" : "more")} there than you see here.", warning: true));
        if (now.Stronger != 0) fields.Add(Note(Section, "stronger", $"With this range it is a {(now.Stronger > 0 ? "stronger" : "weaker")} light in the game than you see here."));
        if (now.EndsEarly) fields.Add(Note(Section, "ends", $"Its light ends {Short(now.Now.Range)} m away here. In the game it goes further."));
        if (!now.FadesRight || now.Stronger != 0 || now.EndsEarly)
            fields.Add(new(Section, "fade", "Show It as in the Game", "Sets Attenuation to 2, and the energy and the range that go together. What the mod has of the lamp stays the same.") { Press = _ => ShowRight(map, spot, now) });
        if (now.Setting.Length > 0 && setting is null) fields.Add(Note(Section, "none", "The game has no such light, so this lamp gives none there. Choose another."));
        else if (setting is null || other || spot && !ShownLamp.Near(near, setting.Near))
            fields.Add(Note(Section, "own", setting is null ? "The mod gets a light of its own for this lamp, as it is here." : "The mod gets a light of its own for this lamp: the game's with what is set otherwise here."));
        if (setting is { Steady: false }) fields.Add(Note(Section, "day", "This light is lost in the sun: by day it is hardly seen. It is shown here as it is when the place is darkest."));
        if (setting is { Flicker: > 0 }) fields.Add(Note(Section, "flicker", "It flickers in the game, and not here."));
        // (the game's lamps mostly stand beside baked light of the same fire: docs/formats/lighting.md)
        if (lamp is not null) fields.Add(Note(Section, "baked", "This is the lamp's light only: the lantern or the fire you see in the game is a thing of the map, and stays when you move or remove this. Light that is baked into the map around it is not shown here."));
        // (what a range stood for is known only of a light that Forge gave)
        fields.Add(Note(Section, "range", now.Given is null ? "The game has no range for a lamp, so the energy counts for this one, and its range does not. It is close to the game here, and not the same."
            : "The game has no range for a lamp, so more range makes a stronger light. It is close to the game here, and not the same."));
        fields.Add(Note(Section, "without", "Godot's rows that the game has nothing for, such as Attenuation and Shadow, are left out below."));
        if (of is not null && MapLightFiles.Below(game, name) is { Count: > 0 } below)
            fields.Add(Note(Section, "shared", $"{string.Join(", ", below)} {(below.Count == 1 ? "has" : "have")} the lamps of this map too, so {(lamp is null ? "this one is there as well" : "what you change of it is changed there")}."));
        AddRefused(fields, Section);
        return fields;
    }

    static string Short(double number) => number.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Has the lamp look as it will in the game, as one step to undo. The light it is there stays the same.</summary>
    void ShowRight(Node3D map, bool spot, LampNode now)
    {
        if (UndoRedo is not { } undo) return;
        undo.CreateAction($"Show {Lamp!.Name} as in the game", Godot.UndoRedo.MergeMode.Disable, map);
        Put(spot ? SpotLight3D.PropertyName.SpotAttenuation : OmniLight3D.PropertyName.OmniAttenuation, EditorLamps.Attenuation, now.FadesRight);
        Put(Light3D.PropertyName.LightEnergy, now.Energy, now.Stronger == 0);
        Put(spot ? SpotLight3D.PropertyName.SpotRange : OmniLight3D.PropertyName.OmniRange, EditorLamps.RangeOf(now.Energy), !now.EndsEarly);
        undo.CommitAction();

        void Put(StringName property, double value, bool right)
        {
            if (right) return;
            undo.AddDoProperty(Lamp, property, (float)value);
            undo.AddUndoProperty(Lamp, property, Lamp.Get(property));
        }
    }

    /// <summary>Sets from how far away the light is whole, as one step to undo. Null leaves that to <see cref="MapLamps.NearOf"/>.</summary>
    void FadeIn(Node3D map, double? near)
    {
        if (UndoRedo is not { } undo) return;
        undo.CreateAction($"Set where {Lamp!.Name} fades in", Godot.UndoRedo.MergeMode.Ends, map);
        PutNear(undo, near);
        undo.CommitAction();
    }

    void PutNear(EditorUndoRedoManager undo, double? near)
    {
        // (a value of nothing takes it away, also where there is none)
        undo.AddDoMethod(Lamp!, GodotObject.MethodName.SetMeta, MapLamps.NearMeta, near is { } value ? value : default(Variant));
        undo.AddUndoMethod(Lamp!, GodotObject.MethodName.SetMeta, MapLamps.NearMeta, Lamp!.HasMeta(MapLamps.NearMeta) ? Lamp.GetMeta(MapLamps.NearMeta) : default);
    }

    /// <summary>Gives the lamp one of the game's lights, as one step to undo.</summary>
    void Give(Node3D map, LightFiles game, MapLightFiles? of, string setting, bool spot)
    {
        if (UndoRedo is not { } undo) return;
        double exposure = EditorLamps.Exposure(game, of?.World ?? "");
        undo.CreateAction($"Choose the light of {Lamp!.Name}", Godot.UndoRedo.MergeMode.Disable, map);
        foreach (var (property, value) in MapLampNodes.Values(game, setting, spot, exposure))
        {
            undo.AddDoProperty(Lamp, property, value);
            undo.AddUndoProperty(Lamp, property, Lamp.Get(property));
        }
        foreach (var (name, value) in MapLampNodes.Metas(game, setting, spot, exposure))
        {
            undo.AddDoMethod(Lamp, GodotObject.MethodName.SetMeta, name, value);
            if (Lamp.HasMeta(name)) undo.AddUndoMethod(Lamp, GodotObject.MethodName.SetMeta, name, Lamp.GetMeta(name));
            else undo.AddUndoMethod(Lamp, GodotObject.MethodName.RemoveMeta, name);
        }
        PutNear(undo, null);
        undo.CommitAction();
    }
}
