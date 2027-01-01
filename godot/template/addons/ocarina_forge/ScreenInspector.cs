using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>Shows what the game makes of a node of a screen's scene (<c>res://ui/</c>) at the top of its Inspector, and on the topmost one what the screen is.</summary>
[Tool]
internal partial class ScreenInspector : EditorInspectorPlugin
{
    public EditorUndoRedoManager? UndoRedo { get; set; }

    public override bool _CanHandle(GodotObject? @object) => @object is Node node && RootOf(node) is not null;

    public override void _ParseBegin(GodotObject @object) => AddCustomControl(new ScreenPanel { UndoRedo = UndoRedo, Of = (Node)@object });

    /// <summary>The topmost node of the scene in <c>ui/</c> a node is in, or null for any other's.</summary>
    internal static Node? RootOf(Node node)
    {
        var root = node.Owner ?? node;
        return root.SceneFilePath.StartsWith($"res://{OwnScreens.Folder}/", StringComparison.Ordinal) ? root : null;
    }
}

[Tool]
internal partial class ScreenPanel : FieldsPanel
{
    public Node? Of { get; set; }

    readonly ScreenSettings _settings = new();

    protected override FieldSettings Settings => _settings;
    protected override string About => "This node's place in the game";

    protected override void Open()
    {
        if (Of is not null) _settings.Edit(Of);
    }
}

/// <summary>The rows of a screen's node. What they set is metadata of the node (<see cref="ScreenMeta"/>), which its scene keeps.</summary>
[Tool]
internal partial class ScreenSettings : FieldSettings
{
    const string Screen = "Screen", InGame = "In the game", Part = "A part of other screens", FromStart = "From the start", ByRule = "When a rule shows it", ByTaking = OwnScreens.ByTakingWords, ByGiving = OwnScreens.ByGivingWords, NoButton = "None, it is a text";

    Node? _node;

    static string Project => ProjectSettings.GlobalizePath("res://");

    internal void Edit(Node node)
    {
        _node = node;
        Read();
    }

    internal override bool Read()
    {
        if (!IsInstanceValid(_node) || ScreenInspector.RootOf(_node!) is not { } root) return false;
        var fields = new List<InspectorField>();
        string? kind = ScreenMeta.KindOf(root);
        if (_node == root) Whole(fields, root, kind);
        if (kind is not null || _node != root) Node(fields, _node!, kind);
        Show(fields);
        return true;
    }

    // ---- the screen ----

    void Whole(List<InspectorField> fields, Node root, string? kind)
    {
        if (root is not Control)
        {
            fields.Add(Note(Screen, "class", $"The topmost node of a screen is a Control, and this is a {root.GetClass()}. Right-click it and choose Change Type to make it one.", true));
            return;
        }
        fields.Add(Choice(Screen, "kind", "What it is", "What the scene is in the game. One that is a part is only there where other screens have it in them.",
            [Part, .. OwnScreens.Kinds.Select(item => item.Words)], OwnScreens.Kinds.FirstOrDefault(item => item.Kind == kind).Words ?? Part,
            chosen => Keep("Change what a screen is", (ScreenMeta.Kind, Some(OwnScreens.Kinds.FirstOrDefault(item => item.Words == chosen).Kind)))));
        if (OwnScreens.NameOf(root.SceneFilePath) is null) fields.Add(Note(Screen, "name", $"The file's name is the screen's, and {OwnScreens.NameRule}. Rename the file in the FileSystem dock.", true));
        var (taking, giving) = ForAThing(root, kind);
        if (kind is OwnScreens.Hud or OwnScreens.Label)
            fields.Add(Choice(Screen, "shown", "Shown", "From the start of the game, or only from when a rule in Blocks shows it until one hides it. A piece of the HUD can also open by itself each time a rule takes something from Link, or gives him something, and has \"show it\" ticked.",
                kind == OwnScreens.Hud ? [FromStart, ByRule, ByTaking, ByGiving] : [FromStart, ByRule], taking ? ByTaking : giving ? ByGiving : ScreenMeta.On(root, ScreenMeta.ByRule) ? ByRule : FromStart,
                chosen => Keep("Change when a screen is shown", (ScreenMeta.ByRule, chosen == ByRule ? true : null), (ScreenMeta.ByTaking, chosen == ByTaking ? true : null), (ScreenMeta.ByGiving, chosen == ByGiving ? true : null))));
        if (taking || giving)
            fields.Add(Number(Screen, "stays", "Stays", "For how long it is there each time.", ScreenMeta.Stays, OwnScreens.UsualStay, $"0.5,{OwnScreens.LongestStay},0.1,suffix:s"));
        if (kind == OwnScreens.Hud)
            fields.Add(Flag(Screen, "overLink", "Moves with Link", "On, the middle of the scene is on the top of Link's head, and all of it goes where he goes, as the game's own window for what he picks up does. Off, it keeps its place on the screen.", ScreenMeta.OverLink));
        if (kind is OwnScreens.Hud or OwnScreens.Label)
        {
            fields.Add(There(root, kind));
            if (ScreenMeta.ThereIn(root) == 0) fields.Add(Note(Screen, "never", "Nothing is chosen, so it is never there.", true));
        }
        if (kind is OwnScreens.Hud or OwnScreens.Label or OwnScreens.Window) fields.Add(Hides(root));
        if (kind is OwnScreens.Hud or OwnScreens.Label && GameHud.NeverHides(GameHud.From(ScreenMeta.HidesIn(root)), GameDoing.From(ScreenMeta.ThereIn(root))) is { } never)
            fields.Add(Note(Screen, "hidesNever", never, true));
        switch (kind)
        {
            case null: fields.Add(Note(Screen, "about", "To have it in a screen, drag this scene into that screen's.")); break;
            case OwnScreens.Window:
                fields.Add(Note(Screen, "about", "A rule in Blocks shows it. The player's controller and keys go to it while it is open, and the game goes on behind it. "
                    + "A controller's A presses the button that is lit, and B closes the window. On the keyboard Enter or Space presses it, and Esc closes the window: Longshot does not hear the keys that the game's A and B are on there."));
                break;
            case OwnScreens.Page:
                fields.Add(Text(Screen, "tab", "Tab", $"What its tab says. Nothing is the screen's own name.", ScreenMeta.Tab));
                fields.Add(Choice(Screen, "after", "Comes after", "The game's tab it is beside. Map is the page of the - button's menu.", [.. OwnScreens.Tabs.Select(tab => tab.Words)],
                    OwnScreens.Tabs.FirstOrDefault(tab => tab.Tab == (ScreenMeta.Text(root, ScreenMeta.After) is { Length: > 0 } after ? after : "items")).Words ?? "Items",
                    chosen => Keep("Move a page", (ScreenMeta.After, Some(OwnScreens.Tabs.First(tab => tab.Words == chosen).Tab is var to && to != "items" ? to : null)))));
                if (root is Control { Size: var size } && ScreenScript.PageArea is var area && (Math.Abs(size.X - area.Width) > 1 || Math.Abs(size.Y - area.Height) > 1))
                {
                    fields.Add(Note(Screen, "size", $"A page is {area.Width} x {area.Height} here, below the menu's tabs. This is {size.X:0} x {size.Y:0}, so the game shows it in another size than you see.", true));
                    fields.Add(new InspectorField(Screen, "fit", "Give it a page's size", "Its place too: below the menu's tabs.") { Press = _ => Fit((Control)root) });
                }
                break;
            case OwnScreens.Label:
                fields.Add(Text(Screen, "over", "Over", "The actor it stands over, by its name: each one that is near has its own label.", ScreenMeta.Over) with { Names = GameNames.Actors });
                fields.Add(Number(Screen, "above", "Height", "How far above the actor's feet, in metres.", ScreenMeta.Above, OwnScreens.UsualHeight, "0,20,0.05,or_greater,suffix:m"));
                if (ActorBounds.SceneOf(ScreenMeta.Text(root, ScreenMeta.Over)) is { } model)
                    fields.Add(new InspectorField(Screen, "head", "Put it over the head", "Sets the height by the actor's model: a little above the top of it, where the game has what someone says.") { Press = _ => OverHead(model) });
                fields.Add(Choice(Screen, "stands", "Stands by", "What of it is over the actor. What someone says in the game begins over them, so that is its left end.", [.. OwnScreens.Ends.Select(end => end.Words)],
                    OwnScreens.Ends.FirstOrDefault(end => end.End == ScreenMeta.Text(root, ScreenMeta.Stands)).Words ?? OwnScreens.Ends[0].Words,
                    chosen => Keep("Change what a label stands by", (ScreenMeta.Stands, chosen == OwnScreens.Ends[0].Words ? null : Some(OwnScreens.Ends.First(end => end.Words == chosen).End)))));
                fields.Add(Number(Screen, "within", "Seen within", "How near Link has to be, in metres.", ScreenMeta.Within, 20, "1,1000,1,suffix:m"));
                fields.Add(Flag(Screen, "through", "Seen through things", "On, it is there too while something stands between.", ScreenMeta.Through));
                if (ScreenMeta.Text(root, ScreenMeta.Over).Length == 0) fields.Add(Note(Screen, "nobody", "Choose who it is over. Until then it is not in the game.", true));
                break;
        }
        AddRefused(fields, Screen);
    }

    /// <summary>Has a label where the game has what someone says: over the top of the actor's model.</summary>
    void OverHead(string model)
    {
        if (ActorBounds.Top(model) is not { } top)
        {
            EditorInterface.Singleton.GetEditorToaster().PushToast($"The model of {model.GetFile().GetBaseName()} could not be measured, so the height stays as it is.", EditorToaster.Severity.Warning);
            return;
        }
        double above = Math.Round((top + ActorBounds.OverHead) / 0.05) * 0.05;
        Keep("Put a label over the head", (ScreenMeta.Above, Math.Round(Math.Clamp(above, 0, 1000), 2)));
    }

    void Fit(Control root)
    {
        var (width, height, x, y) = ScreenScript.PageArea;
        if (UndoRedo is null) return;
        UndoRedo.CreateAction("Give a page its size", Godot.UndoRedo.MergeMode.Disable, root);
        foreach (var (property, value) in new (StringName, Variant)[]
        {
            (Control.PropertyName.AnchorLeft, 0f), (Control.PropertyName.AnchorTop, 0f), (Control.PropertyName.AnchorRight, 0f), (Control.PropertyName.AnchorBottom, 0f),
            (Control.PropertyName.OffsetLeft, (float)x), (Control.PropertyName.OffsetTop, (float)y), (Control.PropertyName.OffsetRight, (float)(x + width)), (Control.PropertyName.OffsetBottom, (float)(y + height)),
        })
        {
            UndoRedo.AddDoProperty(root, property, value);
            UndoRedo.AddUndoProperty(root, property, root.Get(property));
        }
        UndoRedo.CommitAction();
    }

    /// <summary>Whether a screen opens by itself for what a rule takes, or for what it gives.</summary>
    static (bool Taking, bool Giving) ForAThing(Node root, string? kind) => kind != OwnScreens.Hud ? default
        : ScreenMeta.On(root, ScreenMeta.ByTaking) ? (true, false) : (false, ScreenMeta.On(root, ScreenMeta.ByGiving));

    // ---- any node ----

    void Node(List<InspectorField> fields, Node node, string? kind)
    {
        // (a part may be in any of them, with the values of each)
        var (taking, giving) = ScreenInspector.RootOf(node) is { } root ? ForAThing(root, kind) : default;
        var has = kind switch { null => ScreenValues.Has.All, OwnScreens.Label => ScreenValues.Has.Actor, _ => taking ? ScreenValues.Has.Taken : giving ? ScreenValues.Has.Given : ScreenValues.Has.None };
        if (node is Control control)
        {
            string name = ScreenReader.ClassOf(control);
            if (!ScreenScript.Known.Contains(name))
            {
                fields.Add(Note(InGame, "class", $"The game will not have this node, nor what is in it: Forge carries no {name} over.", true));
                return;
            }
            if (!control.Visible) fields.Add(Note(InGame, "hidden", "The eye beside it is closed, so the game will not have it. To show it at some time only, open the eye and use the two rows below.", true));
            const string how = "What the game is doing (state:menu), a flag, or a value of the game that is not 0. A value can be compared too: link:rupees >= 100. Nothing here is always.";
            fields.Add(Value("while", "Shown while", how, ScreenMeta.While, has, true));
            fields.Add(Value("unless", "Hidden while", how, ScreenMeta.Unless, has, true));
            switch (control)
            {
                case ProgressBar:
                    fields.Add(Value("shows", "Bar shows", "The value of the game it is as full as. Link's hearts and magic are full at their most, any other at the bar's Max Value.", ScreenMeta.Shows, has, false));
                    break;
                case TextureProgressBar:
                    fields.Add(Value("shows", "Bar shows", "The value of the game it is as full as: empty at its Min Value, full at its Max Value. So one of a row of hearts is from 2 to 3.", ScreenMeta.Shows, has, false));
                    break;
                case TextureRect rect:
                    if (kind is null || taking || giving || ScreenMeta.On(rect, ScreenMeta.Taken))
                        fields.Add(Flag(InGame, "taken", giving ? "Shows what was given" : "Shows what was taken", $"On, the game shows the picture of what the rule {(giving ? "gave" : kind is null ? "took or gave" : "took")} in its place. The one you see here is only for you.", ScreenMeta.Taken));
                    if (!ScreenMeta.On(rect, ScreenMeta.Taken)) fields.Add(Icon(rect));
                    else if (kind is not null && !taking && !giving) fields.Add(Note(InGame, "nothing taken", $"Only a screen whose \"Shown\" is \"{ByTaking}\" or \"{ByGiving}\" knows what that was, so this picture is not in the game.", true));
                    break;
                case Godot.Label:
                    fields.Add(Value("shows", "Shows", "A value of the game in place of the text, which is then only what you see in Godot. A text with values in braces is taken too: x{item:Item_Bomb:count}.", ScreenMeta.Shows, has, false, true));
                    fields.Add(Choice(InGame, "button", "Shows the button for", "The game shows the button that does this in place of the text: the one of the player's own controller or keyboard.",
                        [NoButton, .. ScreenScript.Prompts.Select(prompt => prompt.Words)], ScreenScript.Prompts.FirstOrDefault(prompt => prompt.Action == ScreenMeta.Text(control, ScreenMeta.Button)).Words ?? NoButton,
                        chosen => Keep("Change which button a text shows", (ScreenMeta.Button, Some(ScreenScript.Prompts.FirstOrDefault(prompt => prompt.Words == chosen).Action)))));
                    break;
                case Godot.Button:
                    if (kind is null or OwnScreens.Window) fields.Add(Flag(InGame, "closes", "Closes the window", "On, the window goes when the player presses it.", ScreenMeta.Closes));
                    if (kind is OwnScreens.Hud or OwnScreens.Label) fields.Add(Note(InGame, "reach", "The player cannot get to a button here. Use a window or a page.", true));
                    else if (kind is not null) fields.Add(Note(InGame, "pressed", $"In Blocks, \"when a button of a screen is pressed\" hears it as \"{node.Name}\"."));
                    break;
            }
            if (control is Godot.Label && (ScreenMeta.Text(control, ScreenMeta.Shows).Length > 0 || ScreenMeta.Text(control, ScreenMeta.Button).Length > 0))
                fields.Add(Note(InGame, "sample", $"\"{control.Get("text").AsString()}\" is only what you see here. The game shows {(ScreenMeta.Text(control, ScreenMeta.Button).Length > 0 ? "the button" : ScreenReader.SaidBy((Label)control))}."));
            else if (control is Godot.Label or Godot.Button)
            {
                fields.Add(new InspectorField(InGame, "value", "Add a value of the game to the text", "It stands in braces in the text, and the game shows what it is as it plays. Before the colon is whose it is, and after it what of it. A flag is {flag:Name}, and how many Link has of an item {item:Item_Bomb:count}.")
                {
                    Menu = [.. ScreenValues.In(has).Select(value => $"{{{value.Name}}}   {value.Words}")], Press = chosen => Insert(control, chosen),
                });
                if (ScreenValues.UnknownIn(control.Get("text").AsString(), has) is { Count: > 0 } unknown)
                    fields.Add(Note(InGame, "unknown", $"The game has no value called {string.Join(", ", unknown.Select(item => $"{{{item}}}"))}, so the text shows it as it is written.", true));
            }
        }
        else if (node is not AnimationPlayer)
        {
            fields.Add(Note(InGame, "class", $"The game will not have this node, nor what is in it: Forge carries no {node.GetClass()} over.", true));
            return;
        }
        else fields.Add(Note(InGame, "plays", $"The game plays \"{ScreenReader.EnterName}\" as the screen comes, and \"{ScreenReader.ExitName}\" as a piece of the HUD or a window goes: the modulate, the position and the scale of its nodes, and of the topmost one alone as it goes."));
        foreach (string left in ScreenReader.LeftOutOf(node) ?? []) fields.Add(Note(InGame, $"left {fields.Count}", $"Not in the game: {left}.", true));
        AddRefused(fields, InGame);
    }

    void Insert(Control control, string chosen)
    {
        if (UndoRedo is null || chosen.IndexOf('}') is var end && end < 0) return;
        string text = control.Get("text").AsString(), value = chosen[..(end + 1)];
        UndoRedo.CreateAction("Add a value to a text", Godot.UndoRedo.MergeMode.Disable, control);
        UndoRedo.AddDoProperty(control, "text", text.Length == 0 || char.IsWhiteSpace(text[^1]) ? text + value : $"{text} {value}");
        UndoRedo.AddUndoProperty(control, "text", text);
        UndoRedo.CommitAction();
    }

    // ---- rows ----

    /// <summary>What the game is doing while a screen is there, as Godot's own row of boxes to tick.</summary>
    InspectorField There(Node root, string kind) => new(Screen, "there", "There while",
        "What the game is doing while it is on the screen. Link in play alone is as the game's own HUD. A conversation and a cutscene are one here, since Longshot does not tell them apart.")
    {
        Type = Variant.Type.Int, Hint = PropertyHint.Flags,
        // (without a map there is no one to be over)
        HintText = string.Join(',', GameDoing.All.Select((item, at) => (item, at)).Where(entry => kind == OwnScreens.Hud || entry.item.Name is GameDoing.Play or GameDoing.Scene)
            .Select(entry => $"{char.ToUpperInvariant(entry.item.Words[0])}{entry.item.Words[1..]}:{1 << entry.at}")),
        Get = () => ScreenMeta.ThereIn(root), Changed = () => root.HasMeta(ScreenMeta.There) || root.HasMeta(ScreenMeta.WithoutHud),
        Set = value => Keep("Change when a screen is there", (ScreenMeta.There, value.AsInt32() is var bits && bits == 1 ? null : bits), (ScreenMeta.WithoutHud, null)),
        Revert = () => Keep("Clear when a screen is there", (ScreenMeta.There, null), (ScreenMeta.WithoutHud, null)),
    };

    /// <summary>What it takes the place of: the game's own HUD, or parts of it, for as long as the screen is there.</summary>
    InspectorField Hides(Node root) => new(Screen, "hides", "Hides of the game's HUD",
        "What the game does not show while this screen is there, so that it can take its place. A rule in Blocks can hide the same without a screen. " + GameHud.Limits)
    {
        Type = Variant.Type.Int, Hint = PropertyHint.Flags,
        HintText = string.Join(',', GameHud.All.Select((part, at) => $"{part.Box}:{1 << at}")),
        Get = () => ScreenMeta.HidesIn(root), Changed = () => root.HasMeta(ScreenMeta.Hides),
        Set = value => Keep("Change what a screen hides", (ScreenMeta.Hides, value.AsInt32() is var bits && bits == 0 ? null : bits)),
        Revert = () => Keep("Clear what a screen hides", (ScreenMeta.Hides, null)),
    };

    /// <param name="waits">What the node waits for, and not what it shows: a flag that is on and what the game is doing too.</param>
    /// <param name="words">It is shown as words, so it can be a name or the time of day, or a text with values in it.</param>
    InspectorField Value(string name, string label, string tip, string meta, ScreenValues.Has has, bool waits, bool words = false) => Text(InGame, name, label, tip, meta) with
    {
        Names = () => (waits ? GameDoing.All.Select(item => (ScreenValues.StateStart + item.Name, item.Words, false)) : [])
            .Concat(waits ? GameFlagNames.Bools(Project).Flags.Select(flag => (GameValues.FlagStart + flag.Name, $"{flag.Kind} · {flag.Group}", !flag.Listenable)) : [])
            .Concat(ScreenValues.In(has).Where(value => words || value.Number).Select(value => (value.Name, value.Words, false)))
            .Concat(OwnItems.All(Project).SelectMany(item => Counted(item.Id, "this mod's", false, CarryLimits.Has(item.From) || OwnItemUse.HasNumber(Project, item.Id), words)))
            .Concat(GameNames.Items().SelectMany(item => Counted(item.Name, item.Note, item.Dim, CarryLimits.Has(item.Name), words))),
        Set = value =>
        {
            string text = value.AsString().Trim();
            if (text.Length > 0 && !(waits ? ScreenValues.Waits(text, has) : words && text.Contains('{') ? ScreenValues.UnknownIn(text, has).Count == 0 : words ? ScreenValues.Find(text, has) is not null : ScreenValues.Counts(text, has)))
                throw new InvalidOperationException($"{text} is no value a screen can have.");
            Keep($"Set \"{label}\"", (meta, Some(text)));
        },
    };

    /// <summary>How many Link has of an item, how many he can carry where something limits it, and for a text its name.</summary>
    static IEnumerable<(string Name, string Note, bool Dim)> Counted(string item, string note, bool dim, bool limited, bool words)
    {
        yield return (GameValues.Count(item), $"how many Link has · {note}", dim);
        if (limited) yield return (GameValues.Total(item), $"how many Link can carry · {note}", dim);
        if (words) yield return (GameValues.NameOf(item), $"its name · {note}", dim);
    }

    /// <summary>One of the game's icons as the node's texture. (An older Forge kept an item's name in the node, and Godot showed nothing.)</summary>
    InspectorField Icon(TextureRect rect) => new(InGame, "item", "The game's icon",
        $"One of the game's own icons as this node's Texture: of its items, its map and its menus, and the pieces of its frames. They are in res://{GameIcons.Folder}, so you can also drag one onto Texture. The mod says its name, and the game shows its own.")
    {
        Names = () => GameIcons.Files(Project).Select(file => (Name: file.GetFile().GetBaseName(), Kind: file.GetBaseDir().GetFile()))
            .Select(icon => (icon.Name, icon.Kind switch { GameIcons.Items => $"{Blocks.ItemWords(icon.Name)} · an item", GameIcons.Map => "of the map", GameIcons.Frames => "a piece of a frame", _ => "of the menus" }, false))
            .DistinctBy(icon => icon.Name),
        Get = () => IconOf(rect) ?? "", Changed = () => IconOf(rect) is not null, Revert = () => Put(rect, null, null),
        Set = value =>
        {
            string name = value.AsString().Trim();
            if (name.Length == 0) Put(rect, null, null);
            else if (GameIcons.Find(Project, name) is { } file)
                Put(rect, ResourceLoader.Exists(file) ? ResourceLoader.Load<Texture2D>(file) : throw new InvalidOperationException("Godot is still importing the game's icons. Try again in a moment."), null);
            else if (GameIcons.Files(Project).Any()) throw new InvalidOperationException($"The game has no icon called {name}. They are in res://{GameIcons.Folder}.");
            // (without the game's files at hand Longshot still knows it)
            else Put(rect, null, name);
        },
    };

    static string? IconOf(TextureRect rect) => ScreenMeta.Text(rect, ScreenMeta.Item) is { Length: > 0 } item ? item : rect.Texture is { } texture ? ScreenReader.IconOf(texture)?.Name : null;

    /// <summary>Gives a node an icon's picture or its name alone, or takes away the one it has. A picture of the author's own stays when there is none to give.</summary>
    void Put(TextureRect rect, Texture2D? texture, string? item)
    {
        if (UndoRedo is null || texture is null && item is null && IconOf(rect) is null) return;
        UndoRedo.CreateAction($"Set \"The game's icon\": {rect.Name}", Godot.UndoRedo.MergeMode.Ends, rect);
        if (texture is not null || rect.Texture is { } had && ScreenReader.IconOf(had) is not null)
        {
            UndoRedo.AddDoProperty(rect, TextureRect.PropertyName.Texture, texture!);
            UndoRedo.AddUndoProperty(rect, TextureRect.PropertyName.Texture, rect.Texture!);
        }
        SetMeta(rect, ScreenMeta.Item, Some(item));
        UndoRedo.CommitAction();
    }

    InspectorField Text(string section, string name, string label, string tip, string meta) => new(section, name, label, tip)
    {
        Get = () => ScreenMeta.Text(_node!, meta), Set = value => Keep($"Set \"{label}\"", (meta, Some(value.AsString().Trim()))),
        Revert = () => Keep($"Clear \"{label}\"", (meta, null)), Changed = () => _node!.HasMeta(meta),
    };

    InspectorField Flag(string section, string name, string label, string tip, string meta) => new(section, name, label, tip)
    {
        Type = Variant.Type.Bool, Get = () => ScreenMeta.On(_node!, meta), Set = value => Keep($"Set \"{label}\"", (meta, value.AsBool() ? true : null)),
        Revert = () => Keep($"Clear \"{label}\"", (meta, null)), Changed = () => ScreenMeta.On(_node!, meta),
    };

    InspectorField Number(string section, string name, string label, string tip, string meta, double usual, string range) => new(section, name, label, tip)
    {
        Type = Variant.Type.Float, Hint = PropertyHint.Range, HintText = range, Get = () => ScreenMeta.Number(_node!, meta, usual),
        Set = value => Keep($"Set \"{label}\"", (meta, Math.Abs(value.AsDouble() - usual) < 0.0001 ? null : value.AsDouble())),
        Revert = () => Keep($"Clear \"{label}\"", (meta, null)), Changed = () => _node!.HasMeta(meta),
    };

    static InspectorField Choice(string section, string name, string label, string tip, IReadOnlyList<string> values, string now, Action<string> chosen) => new(section, name, label, tip)
        { Choices = [("", values)], Get = () => now, Set = value => chosen(value.AsString()) };

    /// <summary>A text as a value to keep, or none for an empty one.</summary>
    static Variant? Some(string? text) => string.IsNullOrEmpty(text) ? (Variant?)null : Variant.From(text);

    /// <summary>Sets metadata of the node, or takes it off, as one step to undo.</summary>
    void Keep(string action, params (string Meta, Variant? Value)[] edits)
    {
        var node = _node!;
        if (UndoRedo is null || edits.All(edit => edit.Value is null && !node.HasMeta(edit.Meta))) return;
        UndoRedo.CreateAction($"{action}: {node.Name}", Godot.UndoRedo.MergeMode.Ends, node);
        foreach (var (meta, value) in edits) SetMeta(node, meta, value);
        UndoRedo.CommitAction();
    }

    /// <summary>The part of a step that sets one of a node's metadata or takes it off.</summary>
    void SetMeta(Node node, string meta, Variant? to)
    {
        bool had = node.HasMeta(meta);
        if (to is { } value) UndoRedo!.AddDoMethod(node, GodotObject.MethodName.SetMeta, meta, value);
        else if (had) UndoRedo!.AddDoMethod(node, GodotObject.MethodName.RemoveMeta, meta);
        else return;
        if (had) UndoRedo.AddUndoMethod(node, GodotObject.MethodName.SetMeta, meta, node.GetMeta(meta));
        else UndoRedo.AddUndoMethod(node, GodotObject.MethodName.RemoveMeta, meta);
    }
}
