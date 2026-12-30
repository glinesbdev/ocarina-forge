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
        var words = LampWords.All(game, spot);
        string word = now.Setting.Length == 0 ? Own : words.Find(item => item.Setting == now.Setting) is { Word: { } known } ? known : now.Setting;
        var setting = LampFiles.Setting(game, now.Setting, spot);
        bool changed = now.Given is not { } given || !given.Same(now.Now);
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
        if (now.Setting.Length > 0 && setting is null) fields.Add(Note(Section, "none", "The game has no such light, so this lamp gives none there. Choose another."));
        else if (setting is null || changed) fields.Add(Note(Section, "own", setting is null ? "The mod gets a light of its own for this lamp, as it is here." : "The mod gets a light of its own for this lamp: the game's with what you changed."));
        if (setting is { Steady: false }) fields.Add(Note(Section, "day", "This light is lost in the sun: by day it is hardly seen. It is shown here as it is when the place is darkest."));
        if (setting is { Flicker: > 0 }) fields.Add(Note(Section, "flicker", "It flickers in the game, and not here."));
        // (the game's lamps mostly stand beside baked light of the same fire: docs/formats/lighting.md)
        if (lamp is not null) fields.Add(Note(Section, "baked", "Light that is baked into the map around it is not shown here, and should stay in the game when you move or remove this lamp."));
        // (what a range stood for is known only of a light that Forge gave)
        fields.Add(Note(Section, "range", now.Given is null ? "A lamp of the game only fades and has no end, so the energy counts for this one, and its range does not. It is close to the game here, and not the same."
            : "A lamp of the game only fades and has no end, so more range makes a stronger light. It is close to the game here, and not the same."));
        if (of is not null && lamp is not null && MapLightFiles.Below(game, name) is { Count: > 0 } below)
            fields.Add(Note(Section, "shared", $"{string.Join(", ", below)} {(below.Count == 1 ? "has" : "have")} the lamps of this map too, so what you change of it is changed there."));
        AddRefused(fields, Section);
        return fields;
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
        undo.CommitAction();
    }
}
