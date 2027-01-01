using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>An actor of the open scene with something set under "Switches and doors".</summary>
internal sealed record TiedNode(Node3D Node, string TurnsOn, List<string> Waits)
{
    /// <summary>The metadata that names flags an actor waits for: a gate's or a chest's, and those of a door's bars.</summary>
    public static readonly string[] Waiting = [SwitchTies.WaitsMeta, DungeonDoors.FrontMeta, DungeonDoors.BehindMeta];

    /// <summary>All of a scene's. Only the metadata of its actors is asked for, not what their models are made of.</summary>
    public static List<TiedNode> In(Node? scene)
    {
        var found = new List<TiedNode>();
        if (scene is not null) Walk(scene);
        return found;

        void Walk(Node at)
        {
            foreach (var child in at.GetChildren())
            {
                if (child is Node3D node && (node.HasMeta(SwitchTies.TurnsOnMeta) || Waiting.Any(meta => node.HasMeta(meta))))
                    found.Add(new TiedNode(node, MapEdits.Lit(node) ? "" : MapEdits.TurnsOn(node), [.. Waiting.SelectMany(meta => MapEdits.Names(node, meta)).Distinct(StringComparer.Ordinal)]));
                // (as PlacedInScene: of the scenes in a map only the map's own hold placed actors)
                if (child.SceneFilePath.Length == 0 || child.SceneFilePath.StartsWith("res://maps/", StringComparison.Ordinal)) Walk(child);
            }
        }
    }
}

/// <summary>
/// One change of switches and doors as one step to undo: what the actors have, the flags that come with it, and an enemy counter it adds.
/// Nothing is changed until <see cref="Commit"/>, so a refusal on the way leaves the scene as it was.
/// </summary>
internal sealed class SwitchEdit(ActorMaps maps, Node scene)
{
    public const string Counter = "Obj_EnemyCounter_A_01";

    readonly List<(Node Node, string Meta, Variant? Value)> _metas = [];
    readonly List<(string Name, FlagStay To, FlagStay From)> _flags = [];
    readonly List<(Node Parent, Node3D Node)> _nodes = [];
    readonly PlacedInScene _placed = new(scene);
    ProjectFlags.Content? _project;

    static string Project => ProjectSettings.GlobalizePath("res://");

    List<ProjectFlag> Flags => (_project ??= ProjectFlags.Read(Project)).Flags;

    public PlacedActor Placed(Node node) => new(node, maps, _placed);

    /// <summary>Why the game gives this very placement no logic of the mod's, or null.</summary>
    public static string? WhyNot(PlacedActor actor, ActorMaps maps)
    {
        foreach (string age in actor.Ages)
        {
            if (actor.Placement(age) is not { } placement) continue;
            bool dynamic = placement.Source.Contains("_Dynamic.", StringComparison.Ordinal);
            if (actor.Node.HasMeta(PrefabPlacer.SourceMeta))
            {
                if (dynamic) return "It is a part of a building that goes in the map's dynamic file, where no actor has logic. Place one by itself from the Game Library, and set this on that one.";
            }
            else if (!actor.New)
            {
                if (dynamic) return SwitchTies.Dynamic;
                if (SwitchData.Runs(maps.Dump, placement.Source, placement.Hash)) return SwitchTies.Grouped;
            }
        }
        return null;
    }

    public void Set(Node node, string meta, Variant? value) => _metas.Add((node, meta, value));

    /// <param name="meta">One of <see cref="TiedNode.Waiting"/>.</param>
    public void SetWaits(Node node, string meta, IEnumerable<string> flags)
    {
        string[] all = [.. flags.Distinct(StringComparer.Ordinal)];
        Set(node, meta, all.Length == 0 ? null : all);
    }

    /// <summary>Makes a flag, or changes how long one stays.</summary>
    public void Stay(string name, FlagStay stay)
    {
        if ((_project ??= ProjectFlags.Read(Project)).Problems is { Count: > 0 } problems)
            throw new InvalidOperationException($"Correct the project's flags first. {string.Join(" ", problems)}");
        var now = ModFileWatch.Stay(Flags.Find(flag => flag.Name == name));
        if (now != stay) _flags.Add((name, stay, now));
    }

    /// <summary>A new flag for what a node turns on, named after it.</summary>
    public string NewFlag(string node, SwitchKind kind)
    {
        string name = SwitchTies.NewName(ExportOptions.ModId(Project), node, taken => Flags.Exists(flag => flag.Name == taken)
            || _flags.Exists(flag => flag.Name == taken) || SwitchData.GameFlag(maps.Dump, taken) is not null);
        Stay(name, Usual(kind));
        return name;
    }

    /// <summary>What is done once stays done in the save. What goes off by itself is off again after a load.</summary>
    public static FlagStay Usual(SwitchKind kind) => kind == SwitchKind.Once ? FlagStay.Kept : FlagStay.Resets;

    /// <summary>The flag an actor turns on. One that turns nothing on yet gets one, named after its node.</summary>
    /// <exception cref="InvalidOperationException">It can turn nothing on, and why.</exception>
    public string FlagOf(Node node)
    {
        if (!ActorSettings.IsPlaced(node)) throw new InvalidOperationException($"{node.Name} is not a placed actor.");
        var actor = Placed(node);
        var use = SwitchUses.Of(maps.Dump, actor.Gyaml, out string why);
        if (use?.Turns is null) throw new InvalidOperationException($"{node.Name} turns nothing on. {(why.Length > 0 ? why : "Nothing the game's logic says of this kind of actor is an end to wait for.")}");
        if (WhyNot(actor, maps) is { } not) throw new InvalidOperationException($"{node.Name} cannot turn anything on. {not}");
        if (use.Lights && MapEdits.Lit(node)) throw new InvalidOperationException($"{node.Name} burns from the start, so there is nothing to wait for. Untick \"Lit from the start\" there.");
        if (MapEdits.TurnsOn(node) is { Length: > 0 } flag) return flag;
        flag = NewFlag(node.Name, use.Turns.Kind);
        Set(node, SwitchTies.TurnsOnMeta, flag);
        return flag;
    }

    /// <summary>Why a flag cannot be one of these ties, or null. A flag of the game's can be waited for and not turned on.</summary>
    public string? Problem(string name, bool set)
    {
        if (Flags.Find(flag => flag.Name == name) is { } own)
            return own.Number ? $"{name} holds a number. Only an on/off flag can be a switch." : null;
        if (SwitchData.GameFlag(maps.Dump, name) is { } kind)
            return !kind.Equals("bool", StringComparison.OrdinalIgnoreCase) ? $"{name} is no on/off flag."
                : set ? $"{name} is a flag of the game's own, and turning it on would change the game's story. Use one of your own." : null;
        return set ? ProjectFlags.NameProblem(name) : $"There is no flag {name}. Name the switch itself above and its flag is made, or make one under Project flags.";
    }

    /// <summary>
    /// Adds an enemy counter among enemies, linked to each. The game's own rooms are cleared by one: it asks who is beaten now, where a
    /// flag of an enemy stays on though the enemy comes back.
    /// </summary>
    /// <exception cref="InvalidOperationException">One of them cannot be counted, and why.</exception>
    public Node3D AddCounter(IReadOnlyList<Node3D> enemies)
    {
        if (enemies.Count == 0) throw new InvalidOperationException("Select the enemies to count.");
        foreach (var enemy in enemies)
        {
            var actor = Placed(enemy);
            if (!IsEnemy(enemy)) throw new InvalidOperationException($"{enemy.Name} is no enemy.");
            if (!actor.New && actor.Ages.Any(age => actor.Placement(age)?.Source.Contains("_Dynamic.", StringComparison.Ordinal) == true))
                throw new InvalidOperationException($"{enemy.Name} cannot be counted. {SwitchTies.Dynamic.Replace("set this on the copy", "count the copy", StringComparison.Ordinal)}");
        }
        string model = ProjectEmitter.ImportActor(Counter);
        var counter = ResourceLoader.Load<PackedScene>(model)?.Instantiate<Node3D>(PackedScene.GenEditState.Instance)
            ?? throw new InvalidOperationException($"{model} could not be opened.");
        ulong hash = AssetLibraryDock.NewHash();
        counter.Name = $"{Counter}_{hash:x}";
        counter.SetMeta(LongshotExport.NewHashMeta, $"{hash:x16}");
        var parent = enemies[0].GetParent();
        // (beside the first, so a path from it starts at their parent)
        var links = enemies.Select(enemy => new NodePath($"../{parent.GetPathTo(enemy)}")).ToList();
        counter.SetMeta(MapEdits.LinkMeta, links.Count == 1 ? links[0] : new Godot.Collections.Array(links.Select(link => Variant.From(link))));
        var centre = enemies.Aggregate(Vector3.Zero, (sum, enemy) => sum + enemy.GlobalPosition) / enemies.Count;
        counter.Position = parent is Node3D above ? above.GlobalTransform.AffineInverse() * centre : centre;
        _nodes.Add((parent, counter));
        return counter;
    }

    /// <summary>Whether a node is an enemy that can be beaten, by the actor's name. Cheap enough for a menu.</summary>
    public static bool IsEnemy(Node node) => node is Node3D && ActorSettings.IsPlaced(node)
        && (PlacedActor.OwnOf(node)?.From ?? node.SceneFilePath.GetFile().GetBaseName()).StartsWith("Enemy_", StringComparison.Ordinal);

    /// <summary>Does it all, as one step to undo of the scene.</summary>
    public void Commit(EditorUndoRedoManager? undo, string action)
    {
        if (undo is null || _metas.Count + _flags.Count + _nodes.Count == 0) return;
        undo.CreateAction(action, UndoRedo.MergeMode.Disable, scene);
        foreach (var (parent, node) in _nodes)
        {
            undo.AddDoMethod(parent, Node.MethodName.AddChild, node, true);
            undo.AddDoProperty(node, Node.PropertyName.Owner, scene);
            undo.AddDoReference(node);
            undo.AddUndoMethod(parent, Node.MethodName.RemoveChild, node);
        }
        // (the flags first: the Inspector's rows are asked for again when they change, and when the actors do)
        if (ModFileWatch.Current is { } watch)
            foreach (var (name, to, from) in _flags)
            {
                undo.AddDoMethod(watch, ModFileWatch.MethodName.PutFlag, name, (int)to, (int)from);
                undo.AddUndoMethod(watch, ModFileWatch.MethodName.PutFlag, name, (int)from, (int)to);
            }
        foreach (var (node, meta, value) in _metas)
        {
            if (value is { } given) undo.AddDoMethod(node, GodotObject.MethodName.SetMeta, meta, given);
            else undo.AddDoMethod(node, GodotObject.MethodName.RemoveMeta, meta);
            if (node.HasMeta(meta)) undo.AddUndoMethod(node, GodotObject.MethodName.SetMeta, meta, node.GetMeta(meta));
            else undo.AddUndoMethod(node, GodotObject.MethodName.RemoveMeta, meta);
        }
        undo.CommitAction();
    }

    /// <summary>Adds a counter of enemies and selects it: what the scene tree's menu and an enemy's own row do.</summary>
    public static void Count(EditorUndoRedoManager? undo, IReadOnlyList<Node3D> enemies)
    {
        if (ActorInspectorData.Maps(out string problem) is not { } maps) throw new InvalidOperationException(problem);
        if (EditorInterface.Singleton.GetEditedSceneRoot() is not { } scene) return;
        var edit = new SwitchEdit(maps, scene);
        var counter = edit.AddCounter(enemies);
        edit.Commit(undo, $"Count {(enemies.Count == 1 ? enemies[0].Name.ToString() : $"{enemies.Count} enemies")}");
        var selection = EditorInterface.Singleton.GetSelection();
        selection.Clear();
        selection.AddNode(counter);
    }
}

/// <summary>"Add Enemy Counter" in the Scene dock's menu, for selected enemies.</summary>
[Tool]
internal partial class SwitchMenu : EditorContextMenuPlugin
{
    public EditorUndoRedoManager? UndoRedo { get; set; }

    static List<Node3D> Enemies() => [.. EditorInterface.Singleton.GetSelection().GetSelectedNodes().Where(SwitchEdit.IsEnemy).OfType<Node3D>()];

    public override void _PopupMenu(string[] paths)
    {
        if (Enemies().Count > 0) AddContextMenuItem("Add Enemy Counter", new Callable(this, MethodName.Add));
    }

    void Add(Godot.Collections.Array _)
    {
        try { SwitchEdit.Count(UndoRedo, Enemies()); }
        catch (Exception ex) when (ex is InvalidOperationException or ImportException or IOException) { ModFileWatch.Tell(ex.Message); }
    }
}
