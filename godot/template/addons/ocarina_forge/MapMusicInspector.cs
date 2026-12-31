using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>What a map sounds like, in the Inspector of its scene's root.</summary>
[Tool]
internal partial class MapMusicInspector : EditorInspectorPlugin
{
    public EditorUndoRedoManager? UndoRedo { get; set; }

    public override bool _CanHandle(GodotObject? @object) => @object is Node node && node == EditorInterface.Singleton.GetEditedSceneRoot()
        && ActorMaps.Banc(ProjectSettings.GlobalizePath("res://"), node) is not null;

    public override void _ParseBegin(GodotObject? @object) => AddCustomControl(new MapMusicPanel { Name = "MapMusic", UndoRedo = UndoRedo, Map = (Node)@object! });
}

[Tool]
internal partial class MapMusicPanel : FieldsPanel, IModFileUser
{
    [Export] public Node? Map { get; set; }

    MapMusicSettings? _settings;

    protected override FieldSettings Settings => _settings ??= new MapMusicSettings();
    protected override string About => "This map's music";

    public override void _EnterTree()
    {
        AddToGroup(ModFileWatch.Group);
        AddToGroup(GameMusicNames.Group);
        base._EnterTree();
    }

    /// <summary>An undo, or a change from outside.</summary>
    public void ModFileChanged(string path)
    {
        if (path.EndsWith(OwnMusic.Shown, StringComparison.Ordinal)) Later();
    }

    protected override void Open()
    {
        // (the rows outlive a build of the project's code, and what they are of does not)
        ((MapMusicSettings)Settings).Map = Map;
        Settings.Read();
    }
}

/// <summary>The rows of a map: which of the game's it sounds like, its own piece, and those of the areas in it.</summary>
[Tool]
public partial class MapMusicSettings : MusicSettings
{
    const string Section = "Music", Areas = "Music in its areas";

    internal Node? Map { get; set; }

    internal override bool Read() => IsInstanceValid(Map) && Map!.IsInsideTree() && base.Read();

    private protected override IEnumerable<InspectorField> Rows()
    {
        if (ActorMaps.Banc(Project, Map!) is not { } banc) return [];
        string map = Blocks.GameMapName(banc);
        if (Dump is null) return [Note(Section, "dump", "The game dump cannot be read, so the map's music is not shown.", warning: true)];
        var entry = ManifestStore.LoadRequest(Project).NewMaps.Find(entry => entry.Name == map);
        // What a new map has of the game's is that of the map it is made from.
        string game = entry?.From ?? map;
        if (GameMusicNames.Of(Dump, out string problem) is not { } music)
            return [Note(Section, "wait", problem.Length > 0 ? problem : "The game's music is being read...", warning: problem.Length > 0)];
        if (music.Scenery(game) is null) return [Note(Section, "none", "The game's table of maps does not have this one, so its music cannot be changed.")];

        var own = OwnMusic.Choices(Project);
        string? like = OwnMusic.Maps(Project).GetValueOrDefault(map);
        var piece = music.Own(like ?? game);
        var fields = new List<InspectorField>
        {
            new(Section, "sounds_like", "Sounds like", "Another of the game's maps, whose music is heard here then, with its background noises and its echo. "
                + "Type a part of its name, or of its music's. Empty: as the game has it.")
            {
                Names = () => new[] { (AsInTheGame, Heard(music, game), false) }.Concat(music.Maps.Where(NewMaps.Copyable).Where(name => name != game)
                    .Order(StringComparer.Ordinal).Select(name => (name, Heard(music, name), false))),
                Get = () => like ?? AsInTheGame,
                Set = value => SoundLike(music, map, game, value.AsString().Trim()),
                Revert = () => SoundLike(music, map, game, ""),
                Changed = () => like is not null,
            },
        };
        AddRefused(fields, Section);
        if (like is not null) fields.Add(Note(Section, "with", $"{like}'s background noises and echo are heard here too."));
        if (like is not null && entry is not null) fields.Add(Note(Section, "preview", "Preview: a new map that sounds like another was not heard in the game yet."));
        if (piece is null || piece.Parts.Count == 0)
            fields.Add(Note(Section, "silent", $"{(like is null ? "The game" : like)} has no music for the whole map{(like is null && music.In(game).Any() ? ": it is in areas of it" : "")}."));
        else
        {
            var also = piece.Parts.ToDictionary(part => part.Stream, part => music.Where(part.Stream).Say(like is null ? game : null));
            bool same = also.Values.Distinct().Count() == 1;
            string everywhere = same ? also.Values.First() : "";
            fields.Add(Note(Section, "piece", $"{piece.Words}{(piece.Parts.Count > 1 ? $", in {piece.Parts.Count} parts" : "")}."
                + (everywhere.Length > 0 ? $" Also heard in {everywhere}." : "")) with { Beside = () => ListenButton.Of(piece.Words, piece.Parts) });
            if (piece.Parts.Count(part => part.Until is not null) is > 0 and var cut)
                fields.Add(Note(Section, "cut", $"The game puts the piece together as it goes, and plays only the first seconds of {(cut == piece.Parts.Count ? "each part" : $"{cut} of the parts")}: "
                    + "a sound of yours that is longer is cut off there. A part's tooltip says how many."));
            foreach (var part in piece.Parts) fields.AddRange(Rows(Section, part.Stream, part.Words, part, also[part.Stream], music, own));
        }
        foreach (var zone in entry?.Blank == true ? [] : music.In(game))
            if (zone.Piece.Parts.Count > 0)
                foreach (var part in zone.Piece.Parts)
                    fields.AddRange(Rows(Areas, $"{zone.Actor}_{part.Stream}", $"{MusicWords.Of(zone.Actor)}{(part.Words.Length > 0 ? ": " + part.Words : "")}", part, music.Where(part.Stream).Say(game), music, own));
        AddRefused(fields, Areas);
        return fields;
    }

    static string Heard(GameMusic music, string map) => music.Own(map) is { Parts.Count: > 0 } piece ? $"music: {piece.Words}" : "no music for the whole map";

    void SoundLike(GameMusic music, string map, string game, string name)
    {
        string? like = name.Length == 0 || name == AsInTheGame || name == game ? null : name;
        if (like is not null && music.Scenery(like) is null)
            throw new InvalidOperationException($"The game has no map called {like}." + (Blocks.MapsLike(like, music.Maps) is { Count: > 0 } close ? $" Did you mean {string.Join(", ", close)}?" : ""));
        Keep(like is null ? $"Give {map} its own sound" : $"Have {map} sound like {like}", () => OwnMusic.SoundLike(Project, map, like));
    }
}
