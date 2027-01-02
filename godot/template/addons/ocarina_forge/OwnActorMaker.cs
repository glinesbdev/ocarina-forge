using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>Makes the author's own actors (<see cref="OwnActors"/>) and the scenes that show them in maps.</summary>
public static class OwnActorMaker
{
    /// <summary>The node of an actor's scene that is its model, an instance of the one the game's is placed with.</summary>
    public const string Body = "Model";

    /// <summary>
    /// Makes an actor from one of the game's: its file and its scene, with the model converted first if the project does not have
    /// it. Returns its id.
    /// </summary>
    /// <param name="name">The name its author gives it, which its id is made of, and which the player reads where the game shows one.</param>
    /// <param name="shop">The shop whose changes it begins with (<see cref="Shops"/>), for one made from a shopkeeper.</param>
    public static string Make(string project, DumpFolder dump, string from, string name, string? shop = null)
    {
        var facts = OwnActorFacter.Read(dump, from);
        if (facts.Problem is { } problem) throw new InvalidOperationException($"No actor can be made from it: {problem}.");
        string id = OwnActors.NewId(project, name);
        var body = Model(from);
        var root = new Node3D { Name = id };
        try
        {
            root.AddChild(body);
            body.Owner = root;
            OwnActors.Set(project, id, OwnActors.From, from);
            if (facts.Named is not null && name.Trim() is var shown && shown != facts.Name) OwnActors.Set(project, id, OwnActors.Name, shown);
            if (shop is not null && OwnShops.Like(dump, from) is { } kept) Shops.Copy(project, Shops.Shared(project, shop) ? kept.Id : shop, Shops.OfActor(id, kept.Id));
            string scene = OwnActors.Scene(id);
            RunJournal.Writing(OwnActors.Disk(project, id, id + ".tscn"));
            using var packed = new PackedScene();
            if (packed.Pack(root) is not Error.Ok and var why || (why = ResourceSaver.Save(packed, scene)) != Error.Ok)
                throw new IOException($"{scene} could not be written ({why}).");
        }
        finally { root.Free(); }
        return id;
    }

    /// <summary>The model of one of the game's actors as a node for an own actor's scene, converted if the project does not have it yet.</summary>
    internal static Node Model(string actor)
    {
        string scene = ProjectEmitter.ImportActor(actor);
        var node = ResourceLoader.Load<PackedScene>(scene)?.Instantiate(PackedScene.GenEditState.Instance)
            ?? throw new InvalidOperationException($"{scene} could not be opened.");
        node.Name = Body;
        return node;
    }

    /// <summary>A PNG of the project. One Godot has not imported yet is read as it is.</summary>
    internal static Texture2D? Picture(string path)
    {
        if (ResourceLoader.Exists(path)) return ResourceLoader.Load<Texture2D>(path);
        string file = ProjectSettings.GlobalizePath(path);
        using var image = new Image();
        return File.Exists(file) && image.LoadPngFromBuffer(File.ReadAllBytes(file)) == Error.Ok ? ImageTexture.CreateFromImage(image) : null;
    }

    /// <summary>The game's picture of a texture, as the project has it, or null.</summary>
    internal static Texture2D? GamePicture(string texture)
    {
        string path = ProjectPaths.Texture(texture);
        // (a name two sources share is the second's with its source's hash after it: ProjectPlan.ClaimTexture)
        if (!ResourceLoader.Exists(path))
            path = DirAccess.GetFilesAt("res://textures")?.FirstOrDefault(file => file.StartsWith(ProjectPaths.Safe(texture) + "_", StringComparison.Ordinal)
                && file.Length == ProjectPaths.Safe(texture).Length + "_01234567.res".Length) is { } other ? "res://textures/" + other : path;
        return ResourceLoader.Exists(path) ? ResourceLoader.Load<Texture2D>(path) : null;
    }

    /// <summary>Saves the game's picture of a texture as a PNG outside the project, for <see cref="OwnActorEdits.Painted"/>. Returns its path.</summary>
    internal static string SaveGamePicture(string texture)
    {
        if (GamePicture(texture)?.GetImage() is not { } held) throw new InvalidOperationException($"The project has no picture of {texture}.");
        using var image = (Image)held.Duplicate();
        if (image.IsCompressed() && image.Decompress() != Error.Ok) throw new InvalidOperationException($"{texture}'s picture could not be decompressed.");
        string file = Path.Combine(Path.GetTempPath(), $"forge-actor-{Guid.NewGuid():N}.png");
        return image.SavePng(file) == Error.Ok ? file : throw new IOException($"{texture} could not be saved as a PNG.");
    }

    /// <summary>
    /// Why a placed actor cannot become one of the author's own in one step, or null.
    /// </summary>
    internal static string? CannotTurn(Node3D placed)
    {
        if (placed.HasMeta(PrefabPlacer.SourceMeta)) return "It is a building's part, which stays as it is. Place the new actor beside it.";
        var map = EditorInterface.Singleton.GetEditedSceneRoot();
        return placed.Owner != map ? "It is in a scene inside this one: open that scene to turn it into the new actor."
            : placed.FindChildren("*", "", true, false).Any(child => child.Owner == map) ? "You put something of your own under it. Place the new actor beside it." : null;
    }

    /// <summary>
    /// Puts an own actor in the place of a placed one, as one step to undo: a new placement, with the settings this one has. What
    /// the game says of the old one is said by the new one itself, which has no placement of the game's to have it from.
    /// </summary>
    internal static void Turn(string id, Node3D placed, EditorUndoRedoManager undo)
    {
        Put(OwnActors.Scene(id), id, $"Turn {placed.Name} into {id}", placed, undo);
    }

    /// <summary>The same with one of the game's actors, as another kind of chest for one.</summary>
    internal static void Change(string actor, Node3D placed, EditorUndoRedoManager undo) =>
        Put(ProjectEmitter.ImportActor(actor), actor, $"Change {placed.Name} to {actor}", placed, undo);

    static void Put(string scene, string id, string action, Node3D placed, EditorUndoRedoManager undo)
    {
        var map = EditorInterface.Singleton.GetEditedSceneRoot();
        var parent = placed.GetParent();
        var made = ResourceLoader.Load<PackedScene>(scene)?.Instantiate<Node3D>(PackedScene.GenEditState.Instance)
            ?? throw new InvalidOperationException($"{scene} could not be opened.");
        ulong hash = AssetLibraryDock.NewHash();
        made.Name = $"{id}_{hash:x}";
        made.SetMeta(LongshotExport.NewHashMeta, $"{hash:x16}");
        made.Transform = placed.Transform;
        var was = new PlacedActor(placed, ActorInspectorData.Maps(out _), new PlacedInScene(map));
        foreach (string age in was.Ages)
            if (was.Held(age) is { Count: > 0 } held)
                made.SetMeta(age.Length == 0 ? MapEdits.ParametersMeta : MapEdits.AgeParametersMeta(age), MapEdits.ToVariant(held));
        if (placed.HasMeta(PrefabPlacer.PresenceMeta)) made.SetMeta(PrefabPlacer.PresenceMeta, placed.GetMeta(PrefabPlacer.PresenceMeta));
        else if (!was.New && was.GameConditions().Select(item => item.Condition).FirstOrDefault(item => item is not null) is { } condition)
            made.SetMeta(PrefabPlacer.PresenceMeta, MapEdits.ToVariant(condition.Value));
        foreach (string meta in new[] { MapEdits.LinkMeta, MapEdits.RailMeta, SwitchTies.TurnsOnMeta, SwitchTies.WaitsMeta, SwitchTies.LitMeta, KeptDay.Meta, DungeonDoors.LockMeta, DungeonDoors.FrontMeta, DungeonDoors.BehindMeta })
            if (placed.HasMeta(meta)) made.SetMeta(meta, placed.GetMeta(meta));

        // (what one of the game's doors is locked with is known by its placement alone)
        if (!made.HasMeta(DungeonDoors.LockMeta) && PlacedDoor.LockOfGame(was, ActorInspectorData.Maps(out _)) is { } locked) made.SetMeta(DungeonDoors.LockMeta, DungeonDoors.Word(locked));

        undo.CreateAction(action, Godot.UndoRedo.MergeMode.Disable, map);
        undo.AddDoMethod(parent, Node.MethodName.RemoveChild, placed);
        undo.AddDoMethod(parent, Node.MethodName.AddChild, made, true);
        undo.AddDoMethod(parent, Node.MethodName.MoveChild, made, placed.GetIndex());
        undo.AddDoProperty(made, Node.PropertyName.Owner, map);
        undo.AddDoReference(made);
        undo.AddUndoMethod(parent, Node.MethodName.RemoveChild, made);
        undo.AddUndoMethod(parent, Node.MethodName.AddChild, placed, true);
        undo.AddUndoMethod(parent, Node.MethodName.MoveChild, placed, placed.GetIndex());
        undo.AddUndoProperty(placed, Node.PropertyName.Owner, map);
        undo.AddUndoReference(placed);
        // What is linked to the old one is linked to the new one, which stands beside where it stood under another name.
        foreach (var (node, held, now) in Linked(map, placed, made.Name))
        {
            undo.AddDoMethod(node, GodotObject.MethodName.SetMeta, MapEdits.LinkMeta, now);
            undo.AddUndoMethod(node, GodotObject.MethodName.SetMeta, MapEdits.LinkMeta, held);
        }
        undo.CommitAction();
        var selection = EditorInterface.Singleton.GetSelection();
        selection.Clear();
        selection.AddNode(made);
    }

    static IEnumerable<(Node Node, Variant Held, Variant Now)> Linked(Node map, Node3D placed, string name)
    {
        foreach (var node in map.FindChildren("*", nameof(Node3D), true, false))
        {
            if (node == placed || !node.HasMeta(MapEdits.LinkMeta)) continue;
            var held = node.GetMeta(MapEdits.LinkMeta);
            bool list = held.VariantType == Variant.Type.Array, any = false;
            var paths = new Godot.Collections.Array();
            foreach (var item in list ? held.AsGodotArray() : [held])
            {
                string path = item.AsString();
                if (path.Length > 0 && node.GetNodeOrNull(path) == placed)
                {
                    path = path[..^placed.Name.ToString().Length] + name;
                    any = true;
                }
                paths.Add(new NodePath(path));
            }
            if (any) yield return (node, held, list ? paths : paths[0]);
        }
    }
}

/// <summary>Asks for the name of an actor of the author's own, and makes it.</summary>
[Tool]
internal partial class OwnActorDialog : ConfirmationDialog
{
    readonly LineEdit _name = new() { Name = "ActorName" };
    readonly Label _kept = new() { Name = "Kept", AutowrapMode = TextServer.AutowrapMode.WordSmart };
    readonly CheckBox _turn = new() { Name = "Turn", Text = "Turn the selected one into it" };
    readonly Label _about = new() { Name = "About", AutowrapMode = TextServer.AutowrapMode.WordSmart };
    readonly Label _problem = new() { Name = "Problem", AutowrapMode = TextServer.AutowrapMode.WordSmart };

    string _from = "";
    DumpFolder? _dump;
    EditorUndoRedoManager? _undo;
    Node3D? _placed;
    string? _shop;

    /// <param name="placed">The placed actor it is asked for, which can become the new one.</param>
    /// <param name="shop">The shop that one keeps, if it does.</param>
    public static void Open(string from, DumpFolder dump, EditorUndoRedoManager? undo, Node3D? placed = null, string? shop = null)
    {
        var dialog = new OwnActorDialog { _from = from, _dump = dump, _undo = undo, _placed = placed, _shop = shop };
        EditorInterface.Singleton.GetBaseControl().AddChild(dialog);
        dialog.PopupCentered(new Vector2I(ForgeUi.Px(460), 0));
    }

    public override void _Ready()
    {
        if (_name.GetParent() is not null || _dump is null) return;
        Name = "OwnActorDialog";
        Title = "Make my own actor";
        OkButtonText = "Make";
        var facts = OwnActorFacter.Read(_dump, _from);
        var body = new VBoxContainer();
        body.AddThemeConstantOverride("separation", ForgeUi.Px(ForgeUi.Gap));
        body.AddChild(new Label { Text = $"A copy of {_from}{(facts.Name.Length > 0 ? $" ({facts.Name})" : "")}, to change as you like.", AutowrapMode = TextServer.AutowrapMode.WordSmart });
        body.AddChild(new Label { Text = "Name" });
        body.AddChild(_name);
        body.AddChild(_kept);
        if (_placed is not null)
        {
            string? cannot = OwnActorMaker.CannotTurn(_placed);
            (_turn.ButtonPressed, _turn.Disabled) = (cannot is null, cannot is not null);
            _turn.TooltipText = cannot ?? "The new actor stands where the selected one stood, with its settings and its condition. The links and the rail the game "
                + "gives the selected one are not carried over.";
            body.AddChild(_turn);
            if (cannot is not null) body.AddChild(new Label { Text = cannot, AutowrapMode = TextServer.AutowrapMode.WordSmart, Modulate = ForgeUi.Muted });
        }
        // (never part of the dialog, so nothing else would free it)
        else _turn.Free();
        _about.Text = facts.Falls ?? "";
        _about.Visible = _about.Text.Length > 0;
        body.AddChild(_about);
        _problem.Modulate = ForgeUi.ErrorColor;
        body.AddChild(_problem);
        AddChild(body);
        RegisterTextEnter(_name);
        _name.TextChanged += Check;
        Confirmed += Make;
        VisibilityChanged += Closed;
        _problem.Text = facts.Problem is { } problem ? $"No actor can be made from it: {problem}." : "";
        Check("");
        _name.GrabFocus();
    }

    static string Project => ProjectSettings.GlobalizePath("res://");

    void Check(string text)
    {
        bool named = text.Trim().Length > 0;
        _kept.Text = named ? $"Kept in {OwnActors.Folder}/{OwnActors.NewId(Project, text)}, in FileSystem." : "Give it a name. The player reads it where the game shows one.";
        GetOkButton().Disabled = !named || _problem.Text.Length > 0;
    }

    void Make()
    {
        try
        {
            string id = OwnActorMaker.Make(Project, _dump!, _from, _name.Text, _shop);
            string scene = OwnActors.Scene(id);
            var files = EditorInterface.Singleton.GetResourceFilesystem();
            files.Scan();
            if (_placed is not null && IsInstanceValid(_placed) && _placed.IsInsideTree() && _turn.ButtonPressed && _undo is not null)
            {
                OwnActorMaker.Turn(id, _placed, _undo);
                Toast($"{id} is made, and stands here. Its scene in {OwnActors.Folder}/{id} has its settings.", EditorToaster.Severity.Info);
            }
            // Its scene, where the Inspector has all that can be set.
            else EditorInterface.Singleton.OpenSceneFromPath(scene);
        }
        catch (Exception ex) when (ex is InvalidOperationException or ImportException or IOException or InvalidDataException or UnauthorizedAccessException)
        {
            Toast(ex.Message, EditorToaster.Severity.Error);
        }
    }

    static void Toast(string text, EditorToaster.Severity severity) => EditorInterface.Singleton.GetEditorToaster().PushToast(text, severity);

    void Closed()
    {
        if (!Visible) QueueFree();
    }
}
