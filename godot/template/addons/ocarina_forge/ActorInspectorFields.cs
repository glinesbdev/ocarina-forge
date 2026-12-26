using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>One line of a section of the Inspector: a property, or a remark.</summary>
/// <param name="Section">The section's title.</param>
/// <param name="Name">The property's name within its section.</param>
internal sealed record ActorField(string Section, string Name, string Label, string Tip)
{
    public Variant.Type Type { get; init; } = Variant.Type.String;
    public PropertyHint Hint { get; init; }
    public string HintText { get; init; } = "";
    public Func<Variant> Get { get; init; } = () => default;
    /// <summary>Changes it, or is null when it can only be read.</summary>
    public Action<Variant>? Set { get; init; }
    /// <summary>Goes back to the game's value.</summary>
    public Action? Revert { get; init; }
    /// <summary>Whether it differs from the game's value.</summary>
    public Func<bool> Changed { get; init; } = () => false;
    /// <summary>The values of a list, in groups with a heading each.</summary>
    public IReadOnlyList<(string Heading, IReadOnlyList<string> Values)>? Choices { get; init; }
    /// <summary>It names a flag, so the box offers them.</summary>
    public bool Flag { get; init; }
    /// <summary>A remark, or a warning, in place of a property.</summary>
    public string Note { get; init; } = "";
    public bool Warning { get; init; }
    /// <summary>It is a button with the label on it, in place of a property. Given what was chosen from its menu, if it has one.</summary>
    public Action<string>? Press { get; init; }
    public IReadOnlyList<string> Menu { get; init; } = [];

    public string Path => $"{Section}/{Name}";

    /// <summary>A text that can only be read. It may be longer than the Inspector is wide, so its tooltip has it whole.</summary>
    public static ActorField Fixed(string section, string name, string label, string text, string tip) =>
        new(section, name, label, $"{text}\n{tip}") { Get = () => text };
}

/// <summary>
/// What the Inspector shows of the selected placed actors, and how each value changes. Every value is read from and
/// written to the actors' metadata, which the scene saves and <see cref="MapEdits"/> exports, through the scene's undo
/// history. With several actors a value shown is the first one's, and a change goes to all of them.
/// </summary>
/// <remarks>Godot's property editors ask it for the values, so it is an object of Godot's.</remarks>
[Tool]
public partial class ActorSettings : RefCounted
{
    const string About = "Actor", Contents = "Contents", Condition = "Condition", Connections = "Connections";

    /// <summary>The choices of when an actor is there, as the list numbers them.</summary>
    const int AsInGame = 0, WhileOn = 1, WhileOff = 2, Always = 3;

    readonly List<PlacedActor> _actors = [];
    // Why the last change of a section was not made. The next one clears it.
    readonly Dictionary<string, string> _refused = new(StringComparer.Ordinal);
    Dictionary<string, ActorField> _fields = new(StringComparer.Ordinal);
    ActorMaps? _maps;
    string _problem = "";
    // "While flag is on" was chosen with no flag named yet, which the metadata cannot hold.
    int? _waiting;

    internal EditorUndoRedoManager? UndoRedo { get; set; }

    internal IEnumerable<ActorField> Fields => _fields.Values;

    /// <summary>Whether a node is something a map places: an actor, one of the author's props, or a building's part.</summary>
    internal static bool IsPlaced(Node node)
    {
        if (!MapEditDock.IsActor(node) && !node.HasMeta(PrefabPlacer.SourceMeta)) return false;
        // A model's own scene has the model as its root, and a cutscene's stage places nothing.
        var scene = EditorInterface.Singleton.GetEditedSceneRoot();
        return scene is not null && node != scene
            && !scene.SceneFilePath.StartsWith("res://cutscenes/", StringComparison.Ordinal)
            && !scene.SceneFilePath.StartsWith("res://game_cutscenes/", StringComparison.Ordinal);
    }

    internal void Edit(IEnumerable<Node> nodes)
    {
        _maps = ActorInspectorData.Maps(out _problem);
        _own = nodes.Take(2).ToList() is [var root] ? OwnIdOf(root) : null;
        if (_own is not null) { EditOwn(nodes.First()); return; }
        var scene = new PlacedInScene(EditorInterface.Singleton.GetEditedSceneRoot());
        _actors.Clear();
        _actors.AddRange(nodes.Select(node => new PlacedActor(node, _maps, scene)));
        Read();
    }

    /// <summary>Reads the actors' metadata again. False when a node is gone.</summary>
    internal bool Read()
    {
        if (_own is not null) return ReadOwn();
        if (_actors.Count == 0 || _actors.Any(actor => !IsInstanceValid(actor.Node) || !actor.Node.IsInsideTree())) return false;
        foreach (var actor in _actors) actor.Forget();
        var fields = new List<ActorField>();
        AddActor(fields);
        // Actors of one kind have the same contents and parameters to set.
        bool alike = _maps is not null
            && _actors.All(actor => actor.Gyaml == First.Gyaml && actor.Ages.SequenceEqual(First.Ages));
        var covered = alike ? AddContents(fields) : [];
        AddCondition(fields);
        AddConnections(fields);
        if (alike) foreach (string age in First.Ages) AddParameters(fields, age, covered);
        _fields = fields.ToDictionary(field => field.Path, StringComparer.Ordinal);
        return true;
    }

    PlacedActor First => _actors[0];

    public override Variant _Get(StringName property) =>
        _fields.TryGetValue(property.ToString(), out var field) ? field.Get() : default;

    public override bool _PropertyCanRevert(StringName property) =>
        _fields.TryGetValue(property.ToString(), out var field) && field.Revert is not null && field.Changed();

    /// <summary>No value stands for the game's: each actor, and each age, goes back to its own (<see cref="Change"/>).</summary>
    public override Variant _PropertyGetRevert(StringName property) => default;

    /// <summary>A property editor's new value. None at all is what its revert arrow gives.</summary>
    internal void Change(string path, Variant value)
    {
        if (!_fields.TryGetValue(path, out var field)) return;
        _refused.Remove(field.Section);
        try
        {
            // An empty node field says the same as the arrow: what was set here goes.
            if (value.VariantType == Variant.Type.Nil) field.Revert?.Invoke();
            else field.Set?.Invoke(value);
        }
        catch (InvalidOperationException ex)
        {
            _refused[field.Section] = ex.Message;
        }
    }

    // ---- Actor

    void AddActor(List<ActorField> fields)
    {
        if (_actors.Count > 1)
        {
            var kinds = _actors.GroupBy(actor => actor.Gyaml).OrderByDescending(group => group.Count())
                .Select(group => group.Count() == 1 ? group.Key : $"{group.Key} x{group.Count()}").ToArray();
            fields.Add(Shown("actors", "Actors", string.Join(", ", kinds.Take(8)) + (kinds.Length > 8 ? ", and more" : ""),
                "The selected actors. A change below goes to all of them."));
        }
        else
        {
            fields.Add(Shown("actor", "Actor", OwnActors.IdOf(First.Node.SceneFilePath) ?? First.Gyaml, First.Own is null
                ? "The actor, as the game names it." : "An actor of your own."));
            AddOwnPlaced(fields);
            foreach (string age in First.Shared ? First.Ages : [First.Ages[0]])
                fields.Add(Shown($"{age}placement", First.Shared ? $"{Title(age)} placement" : "Placement", Placement(age),
                    "Which of the game's placements it is. A new one is added to the game by your mod."));
        }
        if (_actors.Count == 1 && First.Problem.Length > 0) fields.Add(Note(About, "problem", First.Problem, warning: true));
        if (_maps is null)
            fields.Add(Note(About, "dump", "The game dump cannot be read, so contents and parameters are not shown.",
                warning: true) with { Tip = _problem });

        static ActorField Shown(string name, string label, string text, string tip) =>
            ActorField.Fixed(About, name, label, text, tip);

        string Placement(string age)
        {
            string where = First.Placement(age) is { } placement ? $"0x{placement.Hash:x} in {File(placement.Source)}"
                : First.Node is Node3D node && LongshotExport.PlacementHash(node, age) is var hash and not 0 && !First.New
                    ? $"0x{hash:x}" : "";
            return First.About == "New" ? First.About : First.About + where;
        }
    }

    static string Title(string age) => age == "child" ? "Child" : "Adult";

    static string File(string bank) => bank[(bank.LastIndexOf('/') + 1)..].Split('.')[0];

    static ActorField Note(string section, string name, string text, bool warning = false) =>
        new(section, name, "", "") { Note = text, Warning = warning };

    void AddRefused(List<ActorField> fields, string section)
    {
        if (_refused.TryGetValue(section, out string? why)) fields.Add(Note(section, "refused", why, warning: true));
    }

    // ---- Contents

    /// <summary>What the actors hold or drop, chosen from what the game's actors do. Returns the parameters it covers.</summary>
    HashSet<string> AddContents(List<ActorField> fields)
    {
        var contents = ActorInspectorData.Contents(_maps!.Dump);
        string gyaml = First.Gyaml;
        var held = First.Held(First.Ages[0]);
        var covered = new HashSet<string>(StringComparer.Ordinal);
        foreach (string key in contents.KeysOf(gyaml, held))
        {
            covered.Add(key);
            string current = held.GetValueOrDefault(key) as string ?? "";
            bool holds = key == DropContents.Actor;
            var (own, others) = contents.Choices(gyaml, key);
            fields.Add(new ActorField(Contents, holds ? "holds" : "drops_from", holds ? "Holds" : "Drops from", holds
                ? "The one thing it holds or drops: an item, rupees, a key. What this kind of actor holds in the game is listed first."
                : "The table it picks a drop from. Those this kind of actor uses in the game are listed first.")
            {
                Choices = [("", own), ("Other actors use", others), ("The game's pickups", contents.Pickups(gyaml, key))],
                Get = () => First.Held(First.Ages[0]).GetValueOrDefault(key) as string ?? "",
                Set = value => Write("Change contents", (actor, age) =>
                    contents.Choose(actor.Held(age), key, value.AsString())),
                // The game's scene for the game's item comes back with it.
                Revert = () => Write("Change contents", (actor, age) => holds
                    ? WithGame(actor, age, DropContents.Actor, DropContents.Scene) : WithGame(actor, age, key)),
                Changed = () => Differs(First.Ages, key),
            });
            if (holds && !DropContents.IsChest(gyaml) && GroundPickups.ChestOnly(current))
                fields.Add(Note(Contents, "chest_only", $"Only chests hold {current} in the game. The export drops a pickup of it instead: the "
                    + "game's own where it has one (Obj_Rupee_Red for TBox_Rupee_Red), else a copy of the fire arrow's "
                    + "pickup that gives it, which Longshot makes as the game starts."));
            if (holds && contents.PlaysScenes(gyaml))
            {
                covered.Add(DropContents.Scene);
                fields.Add(new ActorField(Contents, "opening_scene", "Opening scene",
                    "The scene it plays as it is opened, which may set the item's story flags. None gives the item without one.")
                {
                    Choices = [("", [NoScene, .. contents.Scenes(current)])],
                    Get = () => First.Held(First.Ages[0]).GetValueOrDefault(DropContents.Scene) as string is { Length: > 0 } scene
                        ? scene : NoScene,
                    Set = value => Write("Change opening scene", (actor, age) => DropContents.ChooseScene(actor.Held(age),
                        value.AsString() == NoScene ? null : value.AsString())),
                    Revert = () => Write("Change opening scene", (actor, age) => WithGame(actor, age, DropContents.Scene)),
                    Changed = () => Differs(First.Ages, DropContents.Scene),
                });
            }
        }
        if (First.Ages.Count == 2 && covered.Any(key =>
                !PatchValues.Same(First.Held("child").GetValueOrDefault(key), First.Held("adult").GetValueOrDefault(key))))
            fields.Add(Note(Contents, "ages", "This is the child's. The adult's differs, and a choice here goes to both."));
        if (covered.Count > 0) AddRefused(fields, Contents);
        return covered;
    }

    const string NoScene = "None";

    // ---- Condition

    void AddCondition(List<ActorField> fields)
    {
        bool game = _actors.Any(actor => !actor.New);
        fields.Add(new ActorField(Condition, "shown", "Shown", game
            ? "When the actor is there. \"As in the game\" leaves it the game's own condition."
            : "When the actor is there. A new one is always there unless you say otherwise.")
        {
            Type = Variant.Type.Int, Hint = PropertyHint.Enum,
            HintText = (game ? $"As in the game:{AsInGame}," : "")
                + $"While flag is on:{WhileOn},While flag is off:{WhileOff},Always:{Always}",
            Get = () => _waiting ?? Shown(First),
            Set = value => SetShown(value.AsInt32()),
            Revert = () => { _waiting = null; Forget(); },
            Changed = () => _waiting is not null || _actors.Any(actor => actor.Node.HasMeta(PrefabPlacer.PresenceMeta)),
        });
        fields.Add(new ActorField(Condition, "flag", "Flag",
            "The flag it waits for: one of your project's, or any on/off flag of the game by its name.")
        {
            Flag = true,
            Get = () => Own(First)?.Flag ?? "",
            Set = value => SetFlag(value.AsString().Trim()),
        });
        if (_waiting is not null) fields.Add(Note(Condition, "waiting", "Name the flag. Nothing is changed until then."));
        AddRefused(fields, Condition);
        if (_actors.Count == 1)
        {
            var said = First.GameConditions().Select(item => (item.Age, Text: item.Condition is { } condition
                ? $"{condition.Flag} is {(condition.WhileOff ? "off" : "on")}" : "Always")).ToArray();
            // Worth a line only where the game has a condition.
            if (said.Any(item => item.Text != "Always"))
            {
                string text = said.Select(item => item.Text).Distinct().Count() == 1 ? said[0].Text
                    : string.Join(", ", said.Select(item => $"{Title(item.Age)}: {item.Text}"));
                fields.Add(ActorField.Fixed(Condition, "in_the_game", "In the game", text, First.New
                    ? "When the game shows the actor this one is made from. The new one does not take it over by itself."
                    : "When the game shows this actor."));
            }
            var warnings = new List<string>();
            MapEdits.Condition(First.Node, "", warnings);
            if (warnings.Count > 0)
                fields.Add(Note(Condition, "unread", "The condition kept here names no flag, so it is not exported. "
                    + "Choose one to replace it.", warning: true));
        }
    }

    /// <summary>The condition an actor was given here, or null.</summary>
    static PlacementCondition? Own(PlacedActor actor) => MapEdits.Condition(actor.Node, "", []).Condition;

    /// <summary>The condition it has in the game as the mod leaves it: its own, or the game's where it has none.</summary>
    static PlacementCondition? Now(PlacedActor actor)
    {
        var (said, condition) = MapEdits.Condition(actor.Node, "", []);
        return said || actor.New ? condition : actor.GameConditions().Select(item => item.Condition).FirstOrDefault(item => item is not null);
    }

    static int Shown(PlacedActor actor)
    {
        var (said, condition) = MapEdits.Condition(actor.Node, "", []);
        return condition is not null ? condition.WhileOff ? WhileOff : WhileOn
            : said || actor.New ? Always : AsInGame;
    }

    void Forget() => Commit("Change condition", _actors.Select(actor =>
        (actor.Node, PrefabPlacer.PresenceMeta, (Variant?)null)));

    void SetShown(int shown)
    {
        _waiting = null;
        if (shown == AsInGame) Forget();
        else if (shown == Always)
            // A new actor with nothing said is always there.
            Commit("Change condition", _actors.Select(actor => (actor.Node, PrefabPlacer.PresenceMeta,
                actor.New ? (Variant?)null : new Godot.Collections.Dictionary())));
        else
        {
            var had = _actors.Select(Now).ToArray();
            if (had.FirstOrDefault(item => item is not null)?.Flag is not { } flag) _waiting = shown;
            else Give(_actors.Select((actor, at) => (actor, had[at] is { } own ? own with { WhileOff = shown == WhileOff }
                : new PlacementCondition(flag, shown == WhileOff))));
        }
    }

    void SetFlag(string flag)
    {
        if (flag.Length == 0 && Own(First) is null) return;
        if (ProjectFlags.NameProblem(flag) is { } why) throw new InvalidOperationException(why);
        if (ProjectFlags.Read(ProjectSettings.GlobalizePath("res://")).Flags.Any(item => item.Name == flag && item.Number))
            throw new InvalidOperationException($"{flag} holds a number. Only an on/off flag can show an actor.");
        Give(_actors.Select(actor =>
        {
            var had = Now(actor);
            return (actor, had?.Flag == flag ? had with { WhileOff = _waiting is { } side ? side == WhileOff : had.WhileOff }
                : new PlacementCondition(flag, (_waiting ?? (had?.WhileOff == true ? WhileOff : WhileOn)) == WhileOff));
        }));
        _waiting = null;
    }

    void Give(IEnumerable<(PlacedActor Actor, PlacementCondition Condition)> conditions) => Commit("Change condition",
        conditions.Select(item => (item.Actor.Node, PrefabPlacer.PresenceMeta, (Variant?)MapEdits.ToVariant(item.Condition.Value))));

    // ---- Connections

    void AddConnections(List<ActorField> fields)
    {
        if (_actors.Count == 1)
        {
            var links = Paths(First.Node, MapEdits.LinkMeta);
            // One more than there are, to add with.
            for (int index = 0; index <= links.Count; index++)
                fields.Add(Reference("links_to", "Links to", index, MapEdits.LinkMeta, nameof(Node3D),
                    "An actor this one is linked to. The link takes the place of the game's to an actor of the same kind."));
        }
        int rails = _actors.Count == 1 ? Math.Max(1, Paths(First.Node, MapEdits.RailMeta).Count) : 1;
        for (int index = 0; index < rails; index++)
            fields.Add(Reference("follows_rail", "Follows rail", index, MapEdits.RailMeta, nameof(Path3D),
                "The rail its placement names. A character walks it only if its schedule walks one."));
        AddRefused(fields, Connections);
        int number = 0;
        foreach (string warning in (_actors.Count == 1 ? LinkWarnings(First) : []).Concat(RailWarnings()).Distinct())
            fields.Add(Note(Connections, $"warning_{number++}", warning, warning: true));
    }

    ActorField Reference(string name, string label, int index, string meta, string type, string tip)
    {
        string held = Paths(First.Node, meta).ElementAtOrDefault(index) ?? "";
        var reached = held.Length > 0 ? First.Node.GetNodeOrNull(held) : null;
        // A node field shows nothing for a node that is gone, so what is kept is shown as text, to clear or correct.
        bool broken = held.Length > 0 && reached is null;
        return new ActorField(Connections, index == 0 ? name : $"{name}_{index + 1}", index == 0 ? label : $"{label} ({index + 1})", tip)
        {
            Type = broken ? Variant.Type.String : Variant.Type.Object,
            Hint = broken ? PropertyHint.None : PropertyHint.NodeType, HintText = broken ? "" : type,
            Get = () => broken ? held : reached is null ? default : Variant.From(reached),
            Set = value =>
            {
                var target = value.VariantType != Variant.Type.String ? value.As<Node>()
                    : value.AsString().Length > 0 ? First.Node.GetNodeOrNull(value.AsString())
                        ?? throw new InvalidOperationException($"Nothing is at {value.AsString()}.") : null;
                if (target is not null && _actors.Any(actor => actor.Node == target))
                    throw new InvalidOperationException("An actor cannot be linked to itself.");
                Put(target);
            },
            Revert = () => Put(null),
            Changed = () => _actors.Any(actor => index < Paths(actor.Node, meta).Count),
        };

        void Put(Node? target) => Commit(meta == MapEdits.LinkMeta ? "Change link" : "Change rail", _actors.Select(actor =>
        {
            var paths = Paths(actor.Node, meta);
            if (target is null) { if (index < paths.Count) paths.RemoveAt(index); }
            else
            {
                string path = actor.Node.GetPathTo(target).ToString();
                if (index < paths.Count) paths[index] = path;
                else paths.Add(path);
                paths = [.. paths.Distinct()];
            }
            // One is kept as itself and several as a list, as Forge always wrote them.
            return (actor.Node, meta, paths.Count switch
            {
                0 => (Variant?)null,
                1 => new NodePath(paths[0]),
                _ => new Godot.Collections.Array(paths.Select(path => Variant.From(new NodePath(path)))),
            });
        }));
    }

    static List<string> Paths(Node node, string meta)
    {
        if (!node.HasMeta(meta)) return [];
        var held = node.GetMeta(meta);
        return [.. (held.VariantType == Variant.Type.Array ? held.AsGodotArray() : [held])
            .Select(item => item.VariantType is Variant.Type.NodePath or Variant.Type.String ? item.AsString() : "")];
    }

    /// <summary>The actors with what each links to and follows.</summary>
    internal IReadOnlyList<(Node3D From, Node3D To)> Connected() => [.. _actors.Select(actor => actor.Node).OfType<Node3D>()
        .SelectMany(from => Paths(from, MapEdits.LinkMeta).Concat(Paths(from, MapEdits.RailMeta))
            .Where(path => path.Length > 0).Select(path => from.GetNodeOrNull<Node3D>(path)).OfType<Node3D>()
            .Select(to => (from, to)))];

    /// <summary>Why a link would not be exported, or not surely.</summary>
    IEnumerable<string> LinkWarnings(PlacedActor actor)
    {
        foreach (string path in Paths(actor.Node, MapEdits.LinkMeta))
        {
            if (path.Length == 0 || actor.Node.GetNodeOrNull(path) is not { } target)
            {
                yield return $"No actor is at {(path.Length == 0 ? "a link's end" : path)}, so that link is not exported.";
                continue;
            }
            if (!IsPlaced(target))
            {
                yield return $"{target.Name} is not a placed actor, so the link to it is not exported.";
                continue;
            }
            if (_maps is null) continue;
            string? from = actor.Placement(actor.Ages[0])?.Source, to = _maps.Placement(target)?.Source;
            if (actor.Node.HasMeta(PrefabPlacer.SourceMeta) || from is null || to is null)
                yield return $"The link to {target.Name} is exported only if both end up in the same map file.";
            else if (from != to)
                yield return $"The link to {target.Name} is not exported: this actor is in {File(from)} and the other in "
                    + $"{File(to)}, and a link stays within one file.";
        }
    }

    /// <summary>Why a rail would not be exported or not walked.</summary>
    IEnumerable<string> RailWarnings()
    {
        ProjectSchedules? schedules = null;
        foreach (var actor in _actors)
        {
            var paths = Paths(actor.Node, MapEdits.RailMeta);
            if (paths.Count == 0) continue;
            foreach (string path in paths)
                if (path.Length == 0 || actor.Node.GetNodeOrNull(path) is not Path3D)
                    yield return $"No rail is at {(path.Length == 0 ? "the chosen place" : path)}, so {actor.Node.Name} follows none.";
            if (OwnProps.IdOf(actor.Node.SceneFilePath) is not null)
            {
                yield return "Your own props do not follow rails.";
                continue;
            }
            // A building's part goes in the file its rail needs.
            if (!actor.Node.HasMeta(PrefabPlacer.SourceMeta)
                && actor.Placement(actor.Ages[0])?.Source.Contains("_Dynamic", StringComparison.Ordinal) == true)
                yield return $"The rail is not exported for {actor.Node.Name}: only actors of the map's static file can follow one.";
            if (_maps is null) continue;
            // Read anew: the schedule may have been edited since, as the warning says to.
            schedules ??= new ProjectSchedules(_maps.Dump, ProjectSettings.GlobalizePath("res://"));
            if (schedules.Read(actor.Gyaml).Walking == RailWalking.Never)
                yield return $"{actor.Gyaml} will not walk it in the game: its schedule never walks a rail. "
                    + schedules.HowToWalk(actor.Gyaml);
        }
    }

    // ---- Parameters

    void AddParameters(List<ActorField> fields, string age, HashSet<string> covered)
    {
        string section = age.Length == 0 ? "Parameters" : $"{Title(age)} parameters";
        var game = First.Game(age);
        var held = First.Held(age);
        int before = fields.Count;
        var names = new HashSet<string>(covered, StringComparer.Ordinal);
        foreach (var parameter in ActorParameters.Placeable(_maps!.Dump, First.Gyaml))
            Add(parameter.Name, game.GetValueOrDefault(parameter.Name) ?? parameter.Default, parameter);
        foreach (var (name, value) in game) Add(name, value, null);
        foreach (var (name, value) in held) Add(name, Empty(value), null);
        // What other placements of this actor have and nothing declares, to set here too.
        foreach (var (name, value) in _maps.Examples(OwnActors.IdOf(First.Node.SceneFilePath) is null ? First.Node.SceneFilePath : ProjectPaths.ModelScene(First.Gyaml))) Add(name, Empty(value), null);
        var gone = game.Keys.Where(key => !held.ContainsKey(key) && !covered.Contains(key)).ToArray();
        if (gone.Length > 0)
            fields.Add(Note(section, "left_out", $"Your mod takes out {string.Join(", ", gone)}. The arrow puts it back."));
        var warnings = new List<string>();
        MapEdits.Parameters(First.Node, age, "", warnings);
        if (warnings.Count > 0)
            fields.Add(Note(section, "unread", "The parameters kept here cannot be read, so they are not exported. A "
                + "change replaces them.", warning: true));
        if (fields.Count > before) AddRefused(fields, section);

        void Add(string name, object? model, ActorParameter? declared)
        {
            if (!names.Add(name)) return;
            // One that was given another kind of value by hand is shown as that.
            if (held.TryGetValue(name, out var now) && (model is null || PatchValues.As(model, now) is null)) model = now;
            var (type, hint, text) = Kind(model, declared);
            // A value Godot cannot show is left to the game.
            if (type == Variant.Type.Nil) return;
            // With its age, or a change of the child's and one of the adult's right after it would be one step to undo.
            string action = age.Length == 0 ? $"Set {name}" : $"Set {age} {name}";
            fields.Add(new ActorField(section, name, name.Capitalize(), declared?.Enum is null
                ? $"The game calls it {name}." : $"The game calls it {name}. It is one of a list whose names the dump does not have.")
            {
                Type = type, Hint = hint, HintText = text,
                Get = () => Show(First.Held(age).TryGetValue(name, out var own) ? own : declared?.Default ?? model, type),
                Set = value => Write(action, (actor, _) => With(actor, value), age),
                Revert = () => Write(action, (actor, _) => WithGame(actor, age, name), age),
                Changed = () => Differs([age], name),
            });

            Dictionary<string, object?> With(PlacedActor actor, Variant value)
            {
                var whole = new Dictionary<string, object?>(actor.Held(age), StringComparer.Ordinal);
                object? given = MapEdits.Value(value);
                // What the actor starts with needs no saying, unless the game says it.
                if (declared is not null && !actor.Game(age).ContainsKey(name) && PatchValues.Same(declared.Default, given))
                    whole.Remove(name);
                else whole[name] = given;
                return whole;
            }
        }
    }

    /// <summary>What a parameter nobody set shows: nothing, of its kind.</summary>
    static object? Empty(object? value) => value switch
    {
        bool => false,
        string => "",
        float or double or BymlF64 => 0f,
        int or uint or long or ulong or BymlU32 or BymlS64 or BymlU64 => 0,
        IReadOnlyDictionary<string, object?> => new Dictionary<string, object?>(),
        IList<object?> list => list.Select(Empty).ToList(),
        _ => null,
    };

    static (Variant.Type Type, PropertyHint Hint, string Text) Kind(object? value, ActorParameter? declared) =>
        (declared?.Type, value) switch
        {
            ("Vec3f", IList<object?> { Count: 3 }) => (Variant.Type.Vector3, PropertyHint.None, ""),
            ("U8", not string) => (Variant.Type.Int, PropertyHint.Range, "0,255,1"),
            ("U16", not string) => (Variant.Type.Int, PropertyHint.Range, "0,65535,1"),
            ("U32", not string) => (Variant.Type.Int, PropertyHint.Range, "0,4294967295,1"),
            (_, bool) => (Variant.Type.Bool, PropertyHint.None, ""),
            (_, string) => (Variant.Type.String, PropertyHint.None, ""),
            (_, float or double or BymlF64) => (Variant.Type.Float, PropertyHint.None, ""),
            (_, int or uint or long or ulong or BymlU32 or BymlS64 or BymlU64) => (Variant.Type.Int, PropertyHint.None, ""),
            (_, IReadOnlyDictionary<string, object?>) => (Variant.Type.Dictionary, PropertyHint.None, ""),
            (_, IList<object?>) => (Variant.Type.Array, PropertyHint.None, ""),
            _ => (Variant.Type.Nil, PropertyHint.None, ""),
        };

    static Variant Show(object? value, Variant.Type type)
    {
        var shown = MapEdits.ToVariant(value);
        return type == Variant.Type.Vector3 && shown.AsGodotArray() is { Count: 3 } axes
            ? new Vector3(axes[0].AsSingle(), axes[1].AsSingle(), axes[2].AsSingle()) : shown;
    }

    // ---- Writing

    bool Differs(IEnumerable<string> ages, string key) => ages.Any(age => _actors.Any(actor =>
    {
        bool had = actor.Game(age).TryGetValue(key, out var game), has = actor.Held(age).TryGetValue(key, out var now);
        return had != has || had && !PatchValues.Same(game, now);
    }));

    /// <summary>An actor's parameters with some of them as the game has them.</summary>
    static Dictionary<string, object?> WithGame(PlacedActor actor, string age, params string[] keys)
    {
        var whole = new Dictionary<string, object?>(actor.Held(age), StringComparer.Ordinal);
        foreach (string key in keys)
            if (actor.Game(age).TryGetValue(key, out var game)) whole[key] = game;
            else whole.Remove(key);
        return whole;
    }

    /// <summary>Gives every actor a changed set of parameters, in one age or in each it has.</summary>
    void Write(string action, Func<PlacedActor, string, IReadOnlyDictionary<string, object?>> change, string? only = null) =>
        Commit(action, _actors.SelectMany(actor => (only is null ? actor.Ages : [only]).Select(age =>
        {
            var (meta, value) = actor.Keep(age, change(actor, age));
            return (actor.Node, meta, value);
        })));

    /// <summary>
    /// Sets or removes metadata on the actors as one step to undo. As in Godot's own Inspector, changes of one property
    /// in quick succession, such as clicks on a number's arrows, are one step. So a step says all it is about, also what
    /// it leaves as it is: a later one merged into it brings no undo of its own.
    /// </summary>
    void Commit(string action, IEnumerable<(Node Node, string Meta, Variant? Value)> edits)
    {
        var list = edits.ToList();
        if (UndoRedo is null || !list.Any(edit => edit.Value is not null || edit.Node.HasMeta(edit.Meta))) return;
        UndoRedo.CreateAction($"{action}: {(_actors.Count == 1 ? First.Node.Name : $"{_actors.Count} actors")}",
            Godot.UndoRedo.MergeMode.Ends, list[0].Node);
        foreach (var (node, meta, value) in list)
        {
            if (value is { } given) UndoRedo.AddDoMethod(node, GodotObject.MethodName.SetMeta, meta, given);
            else UndoRedo.AddDoMethod(node, GodotObject.MethodName.RemoveMeta, meta);
            if (node.HasMeta(meta)) UndoRedo.AddUndoMethod(node, GodotObject.MethodName.SetMeta, meta, node.GetMeta(meta));
            else UndoRedo.AddUndoMethod(node, GodotObject.MethodName.RemoveMeta, meta);
        }
        UndoRedo.CommitAction();
        foreach (var actor in _actors) actor.Forget();
    }
}
