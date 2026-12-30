using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>A sound of the author's in place of one of the game's, as a row of the Inspector (<see cref="OwnMusic"/>).</summary>
/// <remarks>(In a file of its own name: without one, Godot puts a class that two others are made from in twice at a build, and says so in red.)</remarks>
[Tool]
public abstract partial class MusicSettings : FileSettings
{
    protected const string AsInTheGame = "As the game has it";

    // Why a sound that was chosen could not be made, by the sound and what it was put in place of.
    readonly Dictionary<(string Stream, string Source), string> _unmade = [];

    protected MusicSettings() => File = new ModFile(ModFileKind.TextFile, OwnMusic.Shown, OwnMusic.FileName);

    internal override bool Read()
    {
        Dump ??= ModFilePanel.Dump(Project);
        try { Show(Rows()); }
        catch (InvalidOperationException ex) { Show([Note("Music", "problem", ex.Message, warning: true)]); }
        return true;
    }

    /// <summary>The rows of one of the game's sounds: Listen, the author's own in its place, and what there is to know of that.</summary>
    /// <param name="also">Where else the game plays it, or an empty text.</param>
    private protected IEnumerable<InspectorField> Rows(string section, string name, string label, MusicSound sound, string also, GameMusic music, IReadOnlyDictionary<string, string> own)
    {
        string stream = sound.Stream, piece = label.Length > 0 ? label : MusicWords.Of(stream);
        string? why = GameStreams.NotReplaced(Dump!, stream);
        string tip = $"Drop a sound of your project here ({string.Join(", ", OwnMusic.Kinds)}) to have the game play it in place of its own {stream}."
            + (also.Length > 0 ? $"\nThe game plays it in {also} too, where yours is heard then as well." : "")
            + (sound.Until is { } until ? $"\nThe game plays {until:0.#} seconds of it, and goes on to another part of the piece." : "")
            + (why is null ? "" : $"\nIt cannot be replaced: {why}.");
        string? source = own.GetValueOrDefault(stream);
        var yours = source is not null && ResourceLoader.Exists(source, nameof(AudioStream)) ? ResourceLoader.Load<AudioStream>(source) : null;
        yield return why is not null
            ? InspectorField.Fixed(section, name, piece, "The game's alone", tip) with { Beside = () => ListenButton.Of(piece, [sound]) }
            : new InspectorField(section, name, piece, tip)
            {
                Type = Variant.Type.Object, Hint = PropertyHint.ResourceType, HintText = "AudioStreamOggVorbis,AudioStreamWAV,AudioStreamMP3",
                Get = () => yours is null ? default : Variant.From(yours),
                Set = value => Replace(stream, value.As<AudioStream>()),
                Revert = () => Replace(stream, null),
                Changed = () => source is not null,
                Beside = () => ListenButton.Of(piece, [sound]),
            };
        if (source is null) yield break;
        if (yours is null) yield return Note(section, name + "_gone", $"{source} is not there, or Godot does not read it as a sound. The game's own is played.", warning: true);
        else if (_unmade.TryGetValue((stream, source), out var unmade)) yield return Note(section, name + "_unmade", $"{source.GetFile()} is not in your mod: {unmade}.", warning: true);
        else if (GameStreams.Header(Dump!, stream) is { LoopStart: not null } && !Loops(yours))
            yield return Note(section, name + "_once", $"{source.GetFile()} is played once, and then there is silence. Select it in FileSystem, turn on its loop in the Import tab, and press Reimport.", warning: true);
        if (sound.Until is { } end) yield return Note(section, name + "_until", $"The game plays {end:0.#} seconds of it, and goes on to another part.");
        if (also.Length > 0) yield return Note(section, name + "_also", $"It is heard in {also} too.");
    }

    static bool Loops(AudioStream stream) => stream switch
    {
        AudioStreamWav wav => wav.LoopMode != AudioStreamWav.LoopModeEnum.Disabled,
        AudioStreamOggVorbis ogg => ogg.Loop,
        AudioStreamMP3 mp3 => mp3.Loop,
        _ => true,
    };

    void Replace(string stream, AudioStream? sound)
    {
        string? path = null;
        if (sound is not null)
        {
            path = sound.ResourcePath;
            if (!path.StartsWith("res://", StringComparison.Ordinal) || !OwnMusic.IsSound(path))
                throw new InvalidOperationException($"Choose a sound file of your project: drag it here from FileSystem ({string.Join(", ", OwnMusic.Kinds)}).");
        }
        Keep(path is null ? $"Play the game's {stream}" : $"Play {path.GetFile()} in place of {stream}", () => OwnMusic.Put(Project, stream, path));
        if (path is null || OwnMusic.All(Project).Find(piece => piece.Stream == stream) is not { Chosen: true } chosen) return;
        _unmade.Remove((stream, path));
        MusicMaker.Later(Dump!, Project, chosen, why =>
        {
            if (why is null) return;
            _unmade[(stream, path)] = why;
            // (no history changed by it)
            foreach (var panel in EditorInterface.Singleton.GetBaseControl().GetTree().GetNodesInGroup(GameMusicNames.Group).OfType<FieldsPanel>()) panel.Later();
        });
    }
}
