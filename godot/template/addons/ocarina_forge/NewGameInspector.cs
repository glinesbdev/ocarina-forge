using Godot;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>"A new game starts here", in the Inspector of a map's start point.</summary>
[Tool]
internal partial class NewGameInspector : EditorInspectorPlugin
{
    public EditorUndoRedoManager? UndoRedo { get; set; }

    public override bool _CanHandle(GodotObject? @object) => @object is Marker3D marker
        && marker.GetMeta(MapGroups.MarkerMeta, "").AsString() == MapGroups.Start;

    public override void _ParseBegin(GodotObject? @object) => AddCustomControl(new NewGamePanel { Name = "NewGame", UndoRedo = UndoRedo, Point = (Node)@object! });
}

[Tool]
internal partial class NewGamePanel : FieldsPanel, IModFileUser
{
    [Export] public Node? Point { get; set; }

    NewGameSettings? _settings;

    protected override FieldSettings Settings => _settings ??= new NewGameSettings();
    protected override string About => "Where a new game starts";

    public override void _EnterTree()
    {
        AddToGroup(ModFileWatch.Group);
        base._EnterTree();
    }

    /// <summary>An undo, or a change from outside.</summary>
    public void ModFileChanged(string path)
    {
        if (path.EndsWith("/" + NewGame.FileName, StringComparison.Ordinal)) Later();
    }

    protected override void Open() => Read();

    // (the rows outlive a build of the project's code, and what they are of does not)
    void Read()
    {
        ((NewGameSettings)Settings).Point = Point;
        Settings.Read();
    }
}

/// <summary>The one row. The project's choice is in <c>mod/new-game.json</c>, so another start point's goes as this one's comes.</summary>
[Tool]
public partial class NewGameSettings : FileSettings
{
    const string Section = "New game";

    internal Node? Point { get; set; }

    public NewGameSettings() => File = new ModFile(ModFileKind.TextFile, $"{ModOverlay.Folder}/{NewGame.FileName}", NewGame.FileName);

    internal override bool Read()
    {
        if (!IsInstanceValid(Point) || !Point!.IsInsideTree()) return false;
        try { Show(Rows()); }
        catch (InvalidDataException ex) { Show([Note(Section, "problem", ex.Message, warning: true)]); }
        return true;
    }

    private protected override IEnumerable<InspectorField> Rows()
    {
        string name = Point!.Name.ToString() is var node && node.StartsWith(MapGroups.StartPrefix, StringComparison.Ordinal) ? node[MapGroups.StartPrefix.Length..] : node;
        string map = EditorInterface.Singleton.GetEditedSceneRoot() is { } open && ActorMaps.Banc(Project, open) is { } banc ? Blocks.GameMapName(banc) : "";
        var held = NewGame.Read(Project);
        var here = new NewGame(map, name);
        if (map.Length == 0 || !NewExitChoices.Ages(map).Contains("child"))
        {
            return [Note(Section, "why", map.Length == 0 ? "A new game cannot start here: this scene is of no one map."
                : $"A new game cannot start here: Link begins as a child, and {map} is a map he comes to as an adult.")];
        }
        var fields = new List<InspectorField>
        {
            new(Section, "here", "A new game starts here", "On: after the game's own opening, a new game takes Link to this start point. Off: it goes on in Kokiri Forest, as the game has it.")
            {
                Type = Variant.Type.Bool, Get = () => held == here, Set = value => Put(value.AsBool() ? here : null), Revert = () => Put(null), Changed = () => held == here,
            },
        };
        if (held is not null && held != here) fields.Add(Note(Section, "other", $"It starts at {held.Start} in {held.Map} now."));
        if (held == here)
        {
            fields.Add(Note(Section, "story", "The story goes on from its beginning: what Link would have got and done in the forest he has not."));
            if (NewGame.Unseen(map) is { } unseen) fields.Add(Note(Section, "preview", unseen));
        }
        AddRefused(fields, Section);
        return fields;
    }

    void Put(NewGame? place)
    {
        // (a step to undo is from one text of the file to another)
        if (!System.IO.File.Exists(NewGame.Path(Project))) NewGame.Set(Project, null);
        // (each point is a step of its own: two alike that follow at once are one)
        Keep(place is null ? "Start a new game as the game does" : $"Start a new game at {place.Start}", () => NewGame.Set(Project, place));
    }
}
