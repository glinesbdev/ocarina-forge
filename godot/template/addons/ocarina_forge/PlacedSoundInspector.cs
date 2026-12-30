using Godot;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>Says in the Inspector of an <c>AudioStreamPlayer3D</c> in a map what of it the game does.</summary>
[Tool]
internal partial class PlacedSoundInspector : EditorInspectorPlugin
{
    public EditorUndoRedoManager? UndoRedo { get; set; }

    // (its owner is the map's scene, or a scene of the author's own that is open by itself and says nothing of a map)
    public override bool _CanHandle(GodotObject? @object) => @object is AudioStreamPlayer3D player && player.IsInsideTree()
        && EditorInterface.Singleton.GetEditedSceneRoot()?.SceneFilePath.StartsWith("res://maps/", StringComparison.Ordinal) == true;

    public override void _ParseBegin(GodotObject? @object) =>
        AddCustomControl(new PlacedSoundPanel { Name = "PlacedSound", UndoRedo = UndoRedo, Player = (AudioStreamPlayer3D)@object! });
}

[Tool]
internal partial class PlacedSoundPanel : FieldsPanel
{
    [Export] public AudioStreamPlayer3D? Player { get; set; }

    PlacedSoundSettings? _settings;

    protected override FieldSettings Settings => _settings ??= new PlacedSoundSettings();
    protected override string About => "What the game does with this sound";

    protected override void Open()
    {
        ((PlacedSoundSettings)Settings).Player = Player;
        Settings.Read();
    }
}

/// <summary>What of Godot's settings is heard in the game, as remarks: the settings themselves are Godot's own rows.</summary>
[Tool]
public partial class PlacedSoundSettings : FieldSettings
{
    const string Section = "In the game";

    internal AudioStreamPlayer3D? Player { get; set; }

    internal override bool Read()
    {
        if (!IsInstanceValid(Player) || !Player!.IsInsideTree()) return false;
        Show(Say(Player));
        return true;
    }

    static IEnumerable<InspectorField> Say(AudioStreamPlayer3D player)
    {
        if (PlacedSounds.NotPlayed(player.Stream?.ResourcePath ?? "") is { } why)
        {
            yield return Note(Section, "none", $"Not heard: {why}.", warning: player.Stream is not null);
            yield break;
        }
        var sound = PlacedSoundMaps.Of(player, Transform3D.Identity, [""]).First();
        string name = player.Name, times = sound.Loops ? "again and again" : "once";
        yield return Note(Section, "when", sound.Starts ? $"It plays {times} from when the map opens until Link leaves it."
            : $"It is silent until a script of your mod plays it: sounds.play(\"{name}\") from ./{PlacedSounds.Generated}. Turn Autoplay on to have it play when the map opens.");
        yield return Note(Section, "where", $"At its loudest up to {sound.Near:0.#} m from the camera (Unit Size), quieter from there on, and silent from {sound.Far:0.#} m on ("
            + (player.MaxDistance > 0 ? "Max Distance)." : "ten times that, as Max Distance is not set)."));
        yield return Note(Section, "loop", sound.Loops ? "Its loop is on in Godot's Import tab." : "To have it play again and again, turn its loop on in Godot's Import tab.");
        if (LoopStart(player.Stream!)) yield return Note(Section, "start", "In the game it plays again from its very start, not from the place the loop goes back to here.", warning: true);
        if (sound.Volume > PlacedSounds.Loudest) yield return Note(Section, "loud", "The game plays it at +6 dB, the loudest there is for a mod's sounds.", warning: true);
        if (sound.Pitch is < PlacedSounds.LowestPitch or > PlacedSounds.HighestPitch)
            yield return Note(Section, "pitch", $"The game plays it at a Pitch Scale from {PlacedSounds.LowestPitch} to {PlacedSounds.HighestPitch}.", warning: true);
        var not = Not(player).ToList();
        if (not.Count > 0) yield return Note(Section, "not", $"Only in Godot, and not in the game: {string.Join(", ", not)}.", warning: true);
        yield return Note(Section, "preview", "Preview: a sound in a map has not been heard in the game yet.");
    }

    static bool LoopStart(AudioStream stream) => stream switch
    {
        AudioStreamWav { LoopMode: not AudioStreamWav.LoopModeEnum.Disabled } wav => wav.LoopBegin > 0,
        AudioStreamOggVorbis { Loop: true } ogg => ogg.LoopOffset > 0,
        AudioStreamMP3 { Loop: true } mp3 => mp3.LoopOffset > 0,
        _ => false,
    };

    /// <summary>The settings the author changed that have no like in the game, by the names Godot's Inspector has for them.</summary>
    static IEnumerable<string> Not(AudioStreamPlayer3D player)
    {
        if (player.AttenuationModel != AudioStreamPlayer3D.AttenuationModelEnum.InverseDistance) yield return "Attenuation Model (it is always Inverse)";
        if (player.EmissionAngleEnabled) yield return "Emission Angle";
        if (player.DopplerTracking != AudioStreamPlayer3D.DopplerTrackingEnum.Disabled) yield return "Doppler";
        if (player.Bus != "Master") yield return "Bus";
        foreach (string changed in new[] { "panning_strength", "attenuation_filter_cutoff_hz", "attenuation_filter_db", "area_mask", "max_polyphony" })
            if (!player.Get(changed).Equals(ClassDB.ClassGetPropertyDefaultValue(nameof(AudioStreamPlayer3D), changed))) yield return changed.Capitalize();
    }
}
