using System.Text.Json.Nodes;
using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// The Inspector's rows for the author's own actors (<see cref="OwnActors"/>): all that is different of one, on its scene's
/// root, and for a placed actor the way to make one of it. The actor's file is the only store, read anew after each change,
/// and only what the game's actor has a value of its own for is shown, with that value as what it is now.
/// </summary>
public partial class ActorSettings
{
    const string Yours = "Your actor", Drops = "Drops", Look = "Look", Pictures = "Pictures", Holds = "Holds", Talk = "Conversation";
    const string InGame = "As in the game", Empty_ = "Nothing";

    /// <summary>The actor whose scene is open and whose root is shown, or null when placed actors are.</summary>
    string? _own;
    Node? _root;

    static string Project => ProjectSettings.GlobalizePath("res://");

    /// <summary>The own actor whose scene is open with this node as its root, or null.</summary>
    internal static string? OwnIdOf(Node node) => node == EditorInterface.Singleton.GetEditedSceneRoot()
        && OwnActors.IdOf(node.SceneFilePath) is { } id && System.IO.File.Exists(OwnActors.Disk(Project, id, OwnActors.File)) ? id : null;

    void EditOwn(Node root)
    {
        _actors.Clear();
        _root = root;
        ReadOwn();
    }

    bool ReadOwn()
    {
        if (_root is null || !IsInstanceValid(_root) || !_root.IsInsideTree()) return false;
        var fields = new List<ActorField>();
        try { AddOwn(fields, OwnActors.Read(Project, _own!)); }
        catch (Exception ex) when (ex is InvalidDataException or ImportException or IOException)
        {
            fields.Add(Note(Yours, "problem", $"{ex.Message.TrimEnd('.')}. It is not in your mod.", warning: true));
        }
        _fields = fields.ToDictionary(field => field.Path, StringComparer.Ordinal);
        return true;
    }

    void AddOwn(List<ActorField> fields, OwnActor own)
    {
        fields.Add(ActorField.Fixed(Yours, "made_from", "Made from", own.From, "The game's actor this one is a copy of. All that is not set here is as that one has it."));
        if (_maps is null)
        {
            fields.Add(Note(Yours, "dump", "The game dump cannot be read, so its settings are not shown.", warning: true) with { Tip = _problem });
            return;
        }
        var dump = _maps.Dump;
        var facts = OwnActorFacter.Read(dump, own.From);
        if (facts.Problem is { } problem)
        {
            fields.Add(Note(Yours, "problem", $"It is not in your mod: {problem}.", warning: true));
            return;
        }
        var notes = new List<string>();
        var edits = OwnActorEdits.Read(Project, own.Id, notes);

        if (facts.Named is not null)
            fields.Add(new ActorField(Yours, "name", "Name", facts.Named == OwnActorNaming.Character
                ? "What the player reads over what it says, in every language." : "What the player reads as its name, in every language.")
            {
                Get = () => own.Name.Length > 0 ? own.Name : facts.Name,
                Set = value => Keep("Change name", (OwnActors.Name, value.AsString().Trim() is var name && name != facts.Name ? name : null)),
                Revert = () => Keep("Change name", (OwnActors.Name, null)),
                Changed = () => own.Name.Length > 0,
            });
        Number(Yours, "health", "Health", "How much it takes to defeat it, as the game counts it.", OwnActorEdits.HealthKey,
            edits.Health, facts.Health, 1, OwnActorEdits.MostHealth);
        Number(Yours, "attack", "Attack power", "How much its hits take, as the game counts it.",
            OwnActorEdits.AttackKey, edits.Attack, facts.Attack, 0, OwnActorEdits.MostAttack);
        Number(Yours, "range", "Seen from", "How near the player must be for it to be there, in metres. Farther costs the game more.", OwnActorEdits.RangeKey,
            edits.Range, facts.Range, 1, OwnActorEdits.MostRange, ",1,suffix:m");
        if (facts.Falls is { } falls) fields.Add(Note(Yours, "falls", falls, warning: true));
        AddRefused(fields, Yours);

        if (facts.DropItems is { } items) AddDrops(fields, own, facts, edits, items);
        AddLook(fields, own, edits, dump);
        if (facts.Person) AddHands(fields, own, facts, edits, dump);
        if (facts.Schedules is not null) AddTalk(fields, own);
        for (int at = 0; at < notes.Count; at++) fields.Add(Note(Yours, $"unread_{at}", notes[at], warning: true));
        fields.Add(Note(Yours, "preview", "Preview: not seen in the game yet. Drag its scene from FileSystem into a map to place it."));

        void Number(string section, string name, string label, string tip, string key, int? now, int? game, int least, int most, string more = "")
        {
            if (game is not { } usual) return;
            fields.Add(new ActorField(section, name, label, tip)
            {
                Type = Variant.Type.Int, Hint = PropertyHint.Range, HintText = $"{least},{most}{more}",
                Get = () => now ?? usual,
                Set = value => Keep($"Change {label.ToLowerInvariant()}", (key, value.AsInt32() is var given && given != usual ? given : null)),
                Revert = () => Keep($"Change {label.ToLowerInvariant()}", (key, null)),
                Changed = () => now is not null,
            });
        }
    }

    void AddDrops(List<ActorField> fields, OwnActor own, OwnActorFacts facts, OwnActorEdits edits, int items)
    {
        var contents = ActorInspectorData.Contents(_maps!.Dump);
        string usual = facts.Drops is { } always ? $"{InGame} ({always.Actor}{(always.Count > 1 ? $" x{always.Count}" : "")})"
            : items > 1 ? $"{InGame} (one of {items} things)" : InGame;
        var (used, others) = contents.Choices(own.From, DropContents.Actor);
        fields.Add(new ActorField(Drops, "drops", "Drops", "What falls when it is defeated. What only chests hold in the game is not listed: "
            + "choose that on a placed one, under Contents. Defeated by ice or light, some enemies drop what they do in the game.")
        {
            Choices = [("", [usual, Empty_]), ("Things to pick up", [.. used.Concat(others).Concat(contents.Pickups(own.From, DropContents.Actor))
                .Where(item => !GroundPickups.ChestOnly(item)).Distinct().Order(StringComparer.Ordinal)])],
            Get = () => edits.Drops.Length == 0 ? usual : edits.Drops == OwnActorEdits.Nothing ? Empty_ : edits.Drops,
            Set = value =>
            {
                string chosen = value.AsString() == usual ? "" : value.AsString() == Empty_ ? OwnActorEdits.Nothing : value.AsString();
                if (chosen is not ("" or OwnActorEdits.Nothing) && OwnActorExport.Dropped(_maps.Dump, chosen) is { } why)
                    throw new InvalidOperationException($"It cannot drop {chosen}: {why}.");
                Keep("Change drops", (OwnActorEdits.DropsKey, chosen), (OwnActorEdits.DropCountKey, chosen is "" or OwnActorEdits.Nothing || edits.DropCount == 1 ? null : edits.DropCount));
            },
            Revert = () => Keep("Change drops", (OwnActorEdits.DropsKey, null), (OwnActorEdits.DropCountKey, null)),
            Changed = () => edits.Drops.Length > 0,
        });
        if (edits.Drops is not ("" or OwnActorEdits.Nothing))
            fields.Add(new ActorField(Drops, "drop_count", "How many", "How many of it fall at once.")
            {
                Type = Variant.Type.Int, Hint = PropertyHint.Range, HintText = $"1,{OwnActorEdits.MostDrops}",
                Get = () => edits.DropCount,
                Set = value => Keep("Change how many drop", (OwnActorEdits.DropCountKey, value.AsInt32() == 1 ? null : value.AsInt32())),
                Revert = () => Keep("Change how many drop", (OwnActorEdits.DropCountKey, null)),
                Changed = () => edits.DropCount != 1,
            });
        AddRefused(fields, Drops);
    }

    void AddLook(List<ActorField> fields, OwnActor own, OwnActorEdits edits, DumpFolder dump)
    {
        var (same, others) = OwnActorFacter.Looks(dump, own.From);
        if (same.Count + others.Count > 0)
            fields.Add(new ActorField(Look, "looks_like", "Looks like", "Another of the game's models, with its colours. One whose skeleton lacks a bone "
                + $"{own.From} moves cannot be worn, which is looked up as you choose. The editor waits meanwhile.")
            {
                Choices = [("", [InGame]), ("The same body, other colours", same), ("Another body", others)],
                Get = () => edits.Look.Model ?? InGame,
                Set = value => Wear(own, edits, value.AsString() == InGame ? null : value.AsString(), dump),
                Revert = () => Wear(own, edits, null, dump),
                Changed = () => edits.Look.Model is not null,
            });
        AddRefused(fields, Look);
        // Longshot takes another model or pictures, not both.
        if (edits.Look.Model is not null) return;
        var textures = ActorLooks.TexturesOf(dump, own.From);
        var shown = textures.Where(name => ActorLooks.Kind(name) == "colour" || edits.Look.Skin.ContainsKey(name)).ToList();
        foreach (string texture in shown)
            fields.Add(new ActorField(Pictures, ProjectPaths.Safe(texture), texture, $"The picture {texture} of its model. Give it a PNG of yours: it is copied into "
                + $"{OwnActors.Folder}/{own.Id}.")
            {
                Type = Variant.Type.Object, Hint = PropertyHint.ResourceType, HintText = nameof(Texture2D),
                Get = () => (edits.Look.Skin.TryGetValue(texture, out var file) ? OwnActorMaker.Picture($"res://{OwnActors.Folder}/{own.Id}/{file}")
                    : OwnActorMaker.GamePicture(texture)) is { } picture ? Variant.From(picture) : default,
                Set = value =>
                {
                    string path = value.As<Texture2D>()?.ResourcePath ?? "";
                    if (!path.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException("Give it a PNG file of your project. For the game's own picture, use \"Paint over the game's picture\".");
                    Paint(own, texture, ProjectSettings.GlobalizePath(path), fromGame: false);
                },
                Revert = () => KeepLook("Change picture", edits.Look with
                    { Skin = edits.Look.Skin.Where(pair => pair.Key != texture).ToDictionary(StringComparer.Ordinal) }),
                Changed = () => edits.Look.Skin.ContainsKey(texture),
            });
        if (shown.Where(name => !edits.Look.Skin.ContainsKey(name) && OwnActorMaker.GamePicture(name) is not null).ToList() is { Count: > 0 } left)
            fields.Add(new ActorField(Pictures, "paint_over", "Paint over the game's picture", "Saves the game's picture as a PNG in the actor's folder, to paint "
                + "over in a program of yours. It is your game's: a mod with it, even painted over, is not to share, and left unchanged it is left out.")
            {
                Menu = left,
                Press = texture =>
                {
                    string png = OwnActorMaker.SaveGamePicture(texture);
                    try { Paint(own, texture, png, fromGame: true); }
                    finally { System.IO.File.Delete(png); }
                },
            });
        if (shown.Count > 0) fields.Add(Note(Pictures, "where", "Your pictures show in the game, not on the model here."));
        AddRefused(fields, Pictures);
    }

    void Paint(OwnActor own, string texture, string png, bool fromGame)
    {
        KeepLook("Change picture", OwnActorEdits.Painted(Project, own.Id, texture, png, fromGame));
        EditorInterface.Singleton.GetResourceFilesystem().Scan();
    }

    void KeepLook(string action, ActorLook look) => Keep(action, (OwnActorEdits.LookKey, OwnActorEdits.LookNode(look)));

    /// <summary>Gives the actor another model, in its scene too.</summary>
    void Wear(OwnActor own, OwnActorEdits edits, string? model, DumpFolder dump)
    {
        if (model == edits.Look.Model) return;
        if (model is not null && ActorLooks.Fit(dump, own.From, model) is { Fits: false } fit) throw new InvalidOperationException(fit.Lacks(own.From));
        // (with the pictures it had, which stay in its folder)
        var look = model is null ? ActorLook.None : ActorLook.None with { Model = model };
        var worn = OwnActorMaker.Model(model ?? own.From);
        var had = _root!.GetNodeOrNull(OwnActorMaker.Body);
        // One step each time: a step that changes nodes cannot be merged with the one before.
        Keep("Change look", Godot.UndoRedo.MergeMode.Disable, undo =>
        {
            if (had is not null) undo.AddDoMethod(_root, Node.MethodName.RemoveChild, had);
            undo.AddDoMethod(_root, Node.MethodName.AddChild, worn);
            undo.AddDoProperty(worn, Node.PropertyName.Owner, _root);
            undo.AddDoReference(worn);
            undo.AddUndoMethod(_root, Node.MethodName.RemoveChild, worn);
            if (had is null) return;
            undo.AddUndoMethod(_root, Node.MethodName.AddChild, had);
            undo.AddUndoProperty(had, Node.PropertyName.Owner, _root);
            undo.AddUndoReference(had);
        }, (OwnActorEdits.LookKey, OwnActorEdits.LookNode(look)));
    }

    void AddHands(List<ActorField> fields, OwnActor own, OwnActorFacts facts, OwnActorEdits edits, DumpFolder dump)
    {
        var (right, left) = OwnActorFacter.Hands(dump, edits.Look.Model ?? own.From);
        if (right) Hand("right_hand", "Right hand", OwnActorEdits.RightKey, edits.Right, facts.Right, to => edits with { Right = to });
        if (left) Hand("left_hand", "Left hand", OwnActorEdits.LeftKey, edits.Left, facts.Left, to => edits with { Left = to });
        AddRefused(fields, Holds);

        void Hand(string name, string label, string key, string? now, string game, Func<string?, OwnActorEdits> with)
        {
            string usual = $"{InGame} ({(game.Length > 0 ? game : "nothing")})";
            fields.Add(new ActorField(Holds, name, label, "What it holds: the game's things for a character's hand.")
            {
                Choices = [("", game.Length > 0 ? [usual, Empty_] : [usual]), ("The game's things for a hand", OwnActorFacter.HandActors(dump))],
                Get = () => now is null ? usual : now == OwnActorEdits.Nothing ? Empty_ : now,
                Set = value =>
                {
                    string? chosen = value.AsString() == usual || value.AsString() == game ? null : value.AsString() == Empty_ ? OwnActorEdits.Nothing : value.AsString();
                    if (chosen is not null && OwnActorExport.EmptyHands(facts, with(chosen)) is { } why) throw new InvalidOperationException(why + ".");
                    Keep("Change what it holds", (key, chosen));
                },
                Revert = () => Keep("Change what it holds", (key, null)),
                Changed = () => now is not null,
            });
        }
    }

    void AddTalk(List<ActorField> fields, OwnActor own)
    {
        var talks = OwnTalks.Ids(Project);
        fields.Add(new ActorField(Talk, "talk", "Says", "The conversation of your mod it has when the player talks to it, in place of all it says in the game.")
        {
            Choices = [("", [InGame]), ("Your conversations", talks)],
            Get = () => own.Talk.Length > 0 ? own.Talk : InGame,
            Set = value => Keep("Change conversation", (OwnActors.Talk, value.AsString() == InGame ? null : value.AsString())),
            Revert = () => Keep("Change conversation", (OwnActors.Talk, null)),
            Changed = () => own.Talk.Length > 0,
        });
        if (own.Talk.Length > 0 && !talks.Contains(own.Talk))
            fields.Add(Note(Talk, "missing", $"Your mod has no conversation {own.Talk}, so it says what {own.From} says.", warning: true));
        else if (talks.Count == 0) fields.Add(Note(Talk, "none", "Your mod has no conversation of its own yet."));
    }

    void Keep(string action, params (string Key, JsonNode? Value)[] values) => Keep(action, Godot.UndoRedo.MergeMode.Ends, null, values);

    /// <summary>Writes values of the actor's file as one step of its scene to undo.</summary>
    void Keep(string action, Godot.UndoRedo.MergeMode mode, Action<EditorUndoRedoManager>? more, params (string Key, JsonNode? Value)[] values)
    {
        if (UndoRedo is null || OwnActorFiles.Current is not { } files) return;
        var root = OwnActors.Root(Project, _own!);
        UndoRedo.CreateAction($"{action}: {_own}", mode, _root);
        foreach (var (key, value) in values)
        {
            UndoRedo.AddDoMethod(files, OwnActorFiles.MethodName.Put, _own!, key, value?.ToJsonString() ?? "");
            UndoRedo.AddUndoMethod(files, OwnActorFiles.MethodName.Put, _own!, key, root[key]?.ToJsonString() ?? "");
        }
        more?.Invoke(UndoRedo);
        UndoRedo.CommitAction();
    }

    // ---- A placed actor

    /// <summary>What a placed actor has to do with the author's own: the scene it is of, or the button that makes one of it.</summary>
    void AddOwnPlaced(List<ActorField> fields)
    {
        if (OwnActors.IdOf(First.Node.SceneFilePath) is { } id)
        {
            if (First.Own is null)
            {
                fields.Add(Note(About, "own_problem", $"{id} is not in your mod, so it is not placed: open its scene to see why.", warning: true));
            }
            else fields.Add(ActorField.Fixed(About, "made_from", "Made from", First.Own.From, $"The game's actor {id} is a copy of."));
            fields.Add(new ActorField(About, "open_own", $"Open {id}", "Its scene, where its name, health, look and the rest are set, for every one that is placed.")
                { Press = _ => EditorInterface.Singleton.OpenSceneFromPath(OwnActors.Scene(id)) });
        }
        else if (_maps is not null && OwnProps.IdOf(First.Node.SceneFilePath) is null && OwnActorFacter.Read(_maps.Dump, First.Gyaml).Problem is null)
            fields.Add(new ActorField(About, "make_own", "Make my own from this…",
                "Makes an actor of your own that begins as a copy of this one, with a name, health, look and more of its own.")
            {
                Press = _ => OwnActorDialog.Open(First.Gyaml, _maps.Dump, UndoRedo, First.Node as Node3D),
            });
        AddRefused(fields, About);
    }

    /// <summary>A button of a section is pressed, with what was chosen from its menu.</summary>
    internal void Press(string path, string chosen)
    {
        if (!_fields.TryGetValue(path, out var field)) return;
        _refused.Remove(field.Section);
        try { field.Press?.Invoke(chosen); }
        catch (Exception ex) when (ex is InvalidOperationException or IOException) { _refused[field.Section] = ex.Message; }
    }
}

/// <summary>A button among the properties of the Inspector, or one with a menu.</summary>
[Tool]
internal partial class ActorButton : MarginContainer
{
    readonly ActorSettings? _settings;
    readonly string _path = "";

    public ActorButton() { }

    public ActorButton(ActorSettings settings, ActorField field)
    {
        (_settings, _path, Name) = (settings, field.Path, field.Name);
        if (field.Menu.Count == 0)
        {
            var button = new Godot.Button { Name = "Button", Text = field.Label, TooltipText = field.Tip, ClipText = true };
            button.Pressed += Pressed;
            AddChild(button);
            return;
        }
        var menu = new MenuButton { Name = "Button", Text = field.Label, TooltipText = field.Tip, ClipText = true, Flat = false };
        foreach (string item in field.Menu) menu.GetPopup().AddItem(item);
        menu.GetPopup().IndexPressed += Chosen;
        AddChild(menu);
    }

    void Pressed() => Say("");
    void Chosen(long index) => Say(GetNode<MenuButton>("Button").GetPopup().GetItemText((int)index));

    void Say(string chosen)
    {
        Node? at = GetParent();
        while (at is not null and not ActorInspectorPanel) at = at.GetParent();
        _settings?.Press(_path, chosen);
        // A refused press changes no history, and shows why. (One that opens another scene takes the Inspector's rows along.)
        if (at is ActorInspectorPanel panel && IsInstanceValid(panel)) panel.Later();
    }
}
