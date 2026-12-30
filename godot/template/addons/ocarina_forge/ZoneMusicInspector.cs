using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>The music in a trigger area, in the Inspector of its node.</summary>
[Tool]
internal partial class ZoneMusicInspector : EditorInspectorPlugin
{
    public EditorUndoRedoManager? UndoRedo { get; set; }

    public override bool _CanHandle(GodotObject? @object) => @object is Node node && TriggerAreaMaps.Is(node);

    public override void _ParseBegin(GodotObject? @object) => AddCustomControl(new ZoneMusicPanel { Name = "ZoneMusic", UndoRedo = UndoRedo, Area = (Node)@object! });
}

[Tool]
internal partial class ZoneMusicPanel : FieldsPanel, IModFileUser
{
    [Export] public Node? Area { get; set; }

    ZoneMusicSettings? _settings;

    protected override FieldSettings Settings => _settings ??= new ZoneMusicSettings();
    protected override string About => "The music in this area";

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
        ((ZoneMusicSettings)Settings).Area = Area;
        Settings.Read();
    }
}

/// <summary>Which of the game's pieces is heard in an area, and the author's own in the place of its sounds.</summary>
[Tool]
public partial class ZoneMusicSettings : MusicSettings
{
    const string Section = "Music here", None = "None";

    internal Node? Area { get; set; }

    internal override bool Read() => IsInstanceValid(Area) && Area!.IsInsideTree() && base.Read();

    private protected override IEnumerable<InspectorField> Rows()
    {
        string actor = Area!.GetMeta(ZoneMusic.Meta, "").AsString();
        if (Dump is null) return [Note(Section, "dump", "The game dump cannot be read, so the music is not shown.", warning: true)];
        if (GameMusicNames.Of(Dump, out string problem) is not { } music)
            return [Note(Section, "wait", problem.Length > 0 ? problem : "The game's music is being read...", warning: problem.Length > 0)];
        var zone = music.Zones.FirstOrDefault(zone => zone.Actor == actor);
        var parts = zone?.Piece.Parts ?? [];
        var fields = new List<InspectorField>
        {
            new(Section, "piece", "Music", "A piece of the game's that is heard while Link is in this area, in place of the map's. Outside, the map's own is heard again. "
                + "Type a part of its name. The game has these pieces for areas: any other of its music is a whole map's.")
            {
                Names = () => new[] { (None, "the map's own music", false) }.Concat(ZoneMusic.Offered(music).Select(zone => (MusicWords.Of(zone.Actor), Heard(zone), false))),
                Get = () => actor.Length == 0 ? None : MusicWords.Of(actor),
                Set = value => Choose(value.AsString().Trim() is var name && (name.Length == 0 || name == None) ? null : ZoneMusic.Find(music, name).Actor),
                Revert = () => Choose(null),
                Changed = () => actor.Length > 0,
                Beside = zone is null ? null : () => ListenButton.Of(MusicWords.Of(actor), parts),
            },
        };
        AddRefused(fields, Section);
        if (actor.Length == 0) return fields;
        if (zone is null)
        {
            fields.Add(Note(Section, "gone", "The game has no such music for an area. Choose another.", warning: true));
            return fields;
        }
        if (ZoneMusic.IsSilence(zone)) fields.Add(Note(Section, "silence", "No music is heard in this area."));
        fields.Add(Note(Section, "preview", "Preview: an area made by hand worked in the game, and it was a round one. This one is a box, as most of the game's own are."));
        var own = OwnMusic.Choices(Project);
        foreach (var part in parts)
            fields.AddRange(Rows(Section, part.Stream, parts.Count > 1 ? part.Words : "Your own in its place", part, music.Where(part.Stream).Say(), music, own));
        return fields;
    }

    static string Heard(MusicZone zone) => ZoneMusic.IsSilence(zone) ? "no music at all" : $"heard in {new MusicPlaces([], zone.Maps, []).Say()}";

    /// <summary>One step to undo, in the scene.</summary>
    void Choose(string? actor)
    {
        string had = Area!.GetMeta(ZoneMusic.Meta, "").AsString();
        if (had == (actor ?? "")) return;
        UndoRedo!.CreateAction(actor is null ? $"Take the music out of {Area.Name}" : $"Play {MusicWords.Of(actor)} in {Area.Name}", Godot.UndoRedo.MergeMode.Disable, Area);
        Step(UndoRedo.AddDoMethod, actor);
        Step(UndoRedo.AddUndoMethod, had.Length == 0 ? null : had);
        UndoRedo.CommitAction();

        void Step(Method add, string? value)
        {
            if (value is null) add(Area, GodotObject.MethodName.RemoveMeta, ZoneMusic.Meta);
            else add(Area, GodotObject.MethodName.SetMeta, ZoneMusic.Meta, value);
        }
    }

    delegate void Method(GodotObject node, StringName method, params Variant[] args);
}
