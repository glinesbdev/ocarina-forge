using Godot;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>The rows of an effect's marker: what it is, and what is known of it.</summary>
[Tool]
public partial class EffectSettings : FieldSettings
{
    const string Section = "Effect";

    internal Marker3D? Marker { get; set; }

    internal override bool Read()
    {
        if (!IsInstanceValid(Marker)) return false;
        Show(Rows(Marker!.GetMeta(MapEffects.ActorMeta, "").AsString()));
        return true;
    }

    IEnumerable<InspectorField> Rows(string actor)
    {
        var game = MapLightView.Current?.GameFiles;
        if (game is null) return [Note(Section, "why", "The game's effects cannot be read.", warning: true)];
        if (MapEffects.All(game.Dump).Find(item => item.Actor == actor) is not { } effect) return [Note(Section, "why", "The game has no effect of this name, so it is not exported.", warning: true)];
        bool own = Marker!.HasMeta("ocarina_hash");
        return
        [
            InspectorField.Fixed(Section, "what", "What it is", effect.Label, $"{actor} in the game. The words are made of that name: the picture of an effect is not in the editor."),
            Note(Section, "seen", own ? "The game has it in this map. Move it, copy it or delete it as any node. An effect is seen only in the game." : effect.SeenWords, warning: !own && effect.Seen == EffectSeen.ShowsNothing),
        ];
    }
}
