using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>What an actor of the game's sounds like, on a placed one: the choice is for every one the game places.</summary>
[Tool]
internal partial class ActorSoundInspector : EditorInspectorPlugin
{
    public EditorUndoRedoManager? UndoRedo { get; set; }

    // (one of the author's own has it with the rest of its settings, in its scene)
    public override bool _CanHandle(GodotObject? @object) => @object is Node node && ActorSettings.IsPlaced(node)
        && OwnActors.IdOf(node.SceneFilePath) is null && OwnProps.IdOf(node.SceneFilePath) is null;

    public override void _ParseBegin(GodotObject? @object) =>
        AddCustomControl(new ActorSoundPanel { Name = "ActorSounds", UndoRedo = UndoRedo, Actor = Named((Node)@object!) });

    static string Named(Node node) => ActorInspectorData.Maps(out _) is { } maps
        && (maps.PrefabSource(node) ?? maps.Placement(node)) is { } placed ? placed.Gyaml
        : node.HasMeta(PrefabPlacer.ActorMeta) ? node.GetMeta(PrefabPlacer.ActorMeta).AsString() : node.SceneFilePath.GetFile().GetBaseName();
}

/// <summary>The rows of it, in the Inspector and on the actor's page in the Character tab.</summary>
[Tool]
internal partial class ActorSoundPanel : FieldsPanel, IModFileUser
{
    [Export] public string Actor { get; set; } = "";
    /// <summary>It says so too where an actor has no sounds. In the Inspector that would be on every rock.</summary>
    [Export] public bool Always { get; set; }

    ActorSoundSettings? _settings;

    protected override FieldSettings Settings => _settings ??= new ActorSoundSettings();
    protected override string About => "What this actor sounds like";

    public override void _EnterTree()
    {
        AddToGroup(ModFileWatch.Group);
        AddToGroup(ActorSoundNames.Group);
        base._EnterTree();
    }

    public void ModFileChanged(string path)
    {
        if (path.EndsWith(OwnMusic.Shown, StringComparison.Ordinal)) Later();
    }

    protected override void Open()
    {
        var settings = (ActorSoundSettings)Settings;
        (settings.Actor, settings.Always) = (Actor, Always);
        settings.Read();
    }
}

/// <summary>The game's actors that have sounds. Every actor of the dump is read for it, so in the background, once, and only when somebody looks for a name.</summary>
internal static class ActorSoundNames
{
    public const string Group = "ocarina_forge_actor_sounds";

    static string s_for = "";

    /// <summary>Why they cannot be read, or an empty text.</summary>
    public static string Problem { get; private set; } = "";

    public static ActorSounds? Of(DumpFolder dump)
    {
        if (s_for != dump.Romfs)
        {
            (s_for, Problem) = (dump.Romfs, "");
            Task.Run(() =>
            {
                try { ActorSounds.Of(dump); }
                catch (Exception ex) { Problem = $"The game's actors cannot be read: {ex.Message}"; }
                Callable.From(Told).CallDeferred();
            });
        }
        return ActorSounds.Known(dump.Romfs);
    }

    static void Told()
    {
        foreach (var panel in EditorInterface.Singleton.GetBaseControl().GetTree().GetNodesInGroup(Group).OfType<FieldsPanel>()) panel.Later();
    }

    /// <summary>The names a box offers for what an actor sounds like, each with the one whose sounds it has itself.</summary>
    /// <param name="own">What stands for the actor's own.</param>
    public static IEnumerable<(string Name, string Note, bool Dim)> Offered(DumpFolder dump, string actor, string own)
    {
        yield return (own, "", false);
        if (Of(dump) is not { } sounds) yield break;
        string? set = sounds.Sets.GetValueOrDefault(actor);
        foreach (var (name, its) in sounds.Sets)
            if (its != set) yield return (name, its == name ? "" : $"sounds as {its}", false);
    }
}

[Tool]
public partial class ActorSoundSettings : FileSettings
{
    const string Section = "Sounds of every one", AsInTheGame = "As the game has it";

    internal string Actor { get; set; } = "";
    internal bool Always { get; set; }

    public ActorSoundSettings() => File = new ModFile(ModFileKind.TextFile, OwnMusic.Shown, OwnMusic.FileName);

    internal override bool Read()
    {
        Dump ??= ModFilePanel.Dump(Project);
        try { Show(Rows()); }
        catch (InvalidOperationException ex) { Show([Note(Section, "problem", ex.Message, warning: true)]); }
        return true;
    }

    private protected override IEnumerable<InspectorField> Rows()
    {
        if (Dump is null) return Always ? [Note(Section, "dump", "The game dump cannot be read, so its sounds are not shown.", warning: true)] : [];
        if (ActorSounds.SetOf(Dump, Actor) is null) return Always ? [Note(Section, "none", $"{Actor} has no sounds of its own in the game, so it cannot sound like another.")] : [];
        var now = ActorSounds.Of(Dump, Project, Actor, out string at);
        var fields = new List<InspectorField>
        {
            new(Section, "sounds_like", "Sounds like", $"Another of the game's actors, whose sounds every {Actor} has then. It keeps its own for what that one has no sound for. Type a part of the name. "
                + "Empty: as the game has it.")
            {
                Names = () => ActorSoundNames.Offered(Dump, Actor, AsInTheGame),
                Get = () => now?.Like ?? AsInTheGame,
                Set = value => Choose(value.AsString().Trim() is var name && name is "" or AsInTheGame or null ? null : new ActorSound(name, now?.OwnVoice ?? true)),
                Revert = () => Choose(null),
                Changed = () => now is not null,
            },
        };
        if (now is not null)
        {
            fields.Add(new InspectorField(Section, "own_voice", "Its own voice too", "On: where the game has it cry out by itself, its own voice is heard beside the other's. Off: only the other's voice, and none where the other has none.")
            {
                Type = Variant.Type.Bool,
                Get = () => now.OwnVoice,
                Set = value => Voice(value.AsBool()),
                Revert = () => Voice(true),
                Changed = () => !now.OwnVoice,
            });
            if (at != Actor) fields.Add(Note(Section, "at", $"It was chosen for {at}, which has the same sounds."));
            var with = ActorSoundNames.Of(Dump)?.Sharing(Actor) ?? [];
            if (with.Count > 0) fields.Add(Note(Section, "with", $"{Listed(with)} {(with.Count == 1 ? "has" : "have")} the same sounds, and {(with.Count == 1 ? "changes" : "change")} with it."));
            if (now.OwnVoice) fields.Add(Note(Section, "preview", "Preview: the two voices together have not been heard in the game yet."));
        }
        if (ActorSoundNames.Problem.Length > 0) fields.Add(Note(Section, "unread", ActorSoundNames.Problem, warning: true));
        AddRefused(fields, Section);
        return fields;
    }

    static string Listed(IReadOnlyList<string> names) => names.Count <= 4 ? string.Join(", ", names) : $"{string.Join(", ", names.Take(3))} and {names.Count - 3} more";

    // (a name of its own: steps of one name right after each other are one)
    void Voice(bool own) => Keep(own ? $"Let {Actor} have its own voice" : $"Take {Actor}'s own voice away",
        () => ActorSounds.Put(Dump!, Project, Actor, ActorSounds.Of(Dump!, Project, Actor, out _)! with { OwnVoice = own }));

    void Choose(ActorSound? sound) => Keep(sound is null ? $"Give {Actor} its own sounds" : $"Have {Actor} sound like {sound.Like}", () => ActorSounds.Put(Dump!, Project, Actor, sound));
}

public partial class ActorSettings
{
    const string Sounds = "Sounds";

    /// <summary>What an actor of the author's own sounds like.</summary>
    void AddSounds(List<InspectorField> fields, OwnActor own, DumpFolder dump)
    {
        if (ActorSounds.SetOf(dump, own.From) is null) return;
        string? like = ActorSounds.OfOwn(Project, own.Id);
        string usual = $"{InGame} ({own.From})";
        fields.Add(new InspectorField(Sounds, "sounds_like", "Sounds like", $"Another of the game's actors, whose sounds it has in place of {own.From}'s. Type a part of the name. Empty: {own.From}'s.")
        {
            Names = () => ActorSoundNames.Offered(dump, own.From, usual),
            Get = () => like ?? usual,
            Set = value =>
            {
                string? name = value.AsString().Trim() is { Length: > 0 } text && text != usual && text != own.From ? text : null;
                if (name is not null && ActorSounds.Why(dump, own.From, name) is { } why) throw new InvalidOperationException(why + ".");
                Keep("Change sounds", (ActorSounds.Key, name));
            },
            Revert = () => Keep("Change sounds", (ActorSounds.Key, null)),
            Changed = () => like is not null,
        });
        if (like is not null)
        {
            if (ActorSounds.Why(dump, own.From, like) is { } why) fields.Add(Note(Sounds, "gone", $"It sounds like {own.From}: {why}.", warning: true));
            else fields.Add(Note(Sounds, "silent", $"Whatever {like} has no sound for is silent. Preview: this has not been heard in the game yet."));
        }
        AddRefused(fields, Sounds);
    }
}
