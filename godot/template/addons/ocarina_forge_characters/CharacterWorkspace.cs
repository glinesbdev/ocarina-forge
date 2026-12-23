using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// The Character tab: pick a character of the game and read what it can do in one place. Its animations, the
/// conversations the game starts for it (with a link into the Dialog tab), the lines of the mod's scripts that name it
/// (with a link into the Scripts tab), and the maps that place it. Nothing here is edited: each section links to the tab
/// that edits it. The dump is read apart from the editor, so a long read does not stop it.
/// </summary>
[Tool]
public partial class CharacterWorkspace : HSplitContainer
{
    const int FirstLines = 5;

    readonly LineEdit _search = new() { PlaceholderText = "Part of a character's name", ClearButtonEnabled = true };
    readonly OptionButton _kind = new();
    readonly ItemList _list = new() { SizeFlagsVertical = SizeFlags.ExpandFill, AllowReselect = true };
    readonly Label _status = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(200, 0) };
    readonly VBoxContainer _page = new() { SizeFlagsHorizontal = SizeFlags.ExpandFill };
    readonly BlocksPanel _blocks = new() { Visible = false };
    readonly Button _blocksButton = new()
    {
        Text = "Blocks", ToggleMode = true,
        TooltipText = "Make behaviour of your own from sentences: when a flag changes, if the value is..., then write to the log. The code they make is shown beside them.",
    };
    ScrollContainer? _pageScroll;

    string _project = "", _dumpPath = "";
    DumpFolder? _dump;
    CharacterIndex? _index;
    List<EventScripts.Source> _sources = [];
    Dictionary<string, (string Flow, string Entry)>? _rows;
    bool _indexing;
    int _asked;
    /// <summary>The characters the list shows, in its order.</summary>
    List<string> _shown = [];
    string? _current;
    /// <summary>The Look section's search for models that fit, stopped when another character is shown.</summary>
    CancellationTokenSource? _fitSearch;

    static readonly (string Title, string Category)[] Kinds =
        [("All characters", ""), ("People", "npc"), ("Enemies", "enemy"), ("Animals", "animal"), ("Props", Props)];

    /// <summary>The list's kind for the things of the world (<see cref="CharacterIndex.IsProp"/>), apart from the characters.</summary>
    const string Props = "prop";

    public override void _Ready()
    {
        if (GetChildCount() > 0) return;
        Name = "Character";
        _project = ProjectSettings.GlobalizePath("res://");
        SizeFlagsVertical = SizeFlags.ExpandFill;
        SizeFlagsHorizontal = SizeFlags.ExpandFill;

        var left = new VBoxContainer { CustomMinimumSize = new Vector2(240, 0) };
        left.AddChild(_blocksButton);
        left.AddChild(new Label { Text = "Characters of the game" });
        left.AddChild(_search);
        foreach (var (title, _) in Kinds) _kind.AddItem(title);
        left.AddChild(_kind);
        left.AddChild(_list);
        left.AddChild(_status);
        AddChild(left);

        var scroll = new ScrollContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        scroll.AddChild(new MarginContainer { Name = "Pad", SizeFlagsHorizontal = SizeFlags.ExpandFill }.WithChild(_page));
        AddChild(scroll);
        _pageScroll = scroll;
        AddChild(_blocks);
        _blocksButton.Toggled += on => { if (on) ShowBlocks(); else HideBlocks(); };
        _page.AddChild(new Label { Text = "Choose a character or a prop on the left." });

        _search.TextChanged += _ => Fill();
        _kind.ItemSelected += _ => Fill();
        _list.ItemSelected += at => Try(() => Choose((int)at));
    }

    void Try(Action work)
    {
        try { work(); }
        catch (Exception ex) when (ex is InvalidOperationException or ImportException or IOException)
        {
            _status.Text = ex.Message;
        }
    }

    /// <summary>Called as the tab is shown: the characters are read from the maps the first time.</summary>
    public void Shown() => Try(ReadIndex);

    DumpFolder Dump()
    {
        string path = ManifestStore.LoadRequest(_project).Dump;
        if (_dump is not null && path == _dumpPath) return _dump;
        _dump = DumpFolder.Open(path);
        _dumpPath = path;
        _sources = EventScripts.Discover(_dump);
        _rows = null;
        _index = null;
        return _dump;
    }

    void ReadIndex()
    {
        var dump = Dump();
        if (_index is not null || _indexing) return;
        _indexing = true;
        _status.Text = "Reading the maps for their characters...";
        var work = Task.Run(() =>
        {
            var problems = new List<string>();
            return (Index: CharacterIndex.Read(dump, problems), Problems: problems, Rows: CharacterTalks.EventRows(dump));
        });
        work.ContinueWith(done => Callable.From(() => Indexed(done, dump)).CallDeferred());
    }

    void Indexed(Task<(CharacterIndex Index, List<string> Problems, Dictionary<string, (string Flow, string Entry)> Rows)> done,
        DumpFolder dump)
    {
        _indexing = false;
        if (done.IsFaulted)
        {
            _status.Text = "The characters could not be read. " + done.Exception?.GetBaseException().Message;
            return;
        }
        if (dump != _dump) return;
        _index = done.Result.Index;
        _rows = done.Result.Rows;
        Fill();
        if (done.Result.Problems.Count > 0)
            _status.Text += $" {done.Result.Problems.Count} maps could not be read: {done.Result.Problems[0]}";
    }

    void Fill()
    {
        _list.Clear();
        _shown = [];
        if (_index is null) return;
        string part = _search.Text.Trim();
        string category = Kinds[Math.Max(_kind.Selected, 0)].Category;
        var all = category == Props ? _index.Props : _index.Characters;
        _shown = all
            .Where(name => (category.Length == 0 || category == Props || ActorList.Category(name) == category)
                && (part.Length == 0 || name.Contains(part, StringComparison.OrdinalIgnoreCase))).ToList();
        foreach (string name in _shown)
        {
            _list.AddItem(name);
            if (name == _current) _list.Select(_list.ItemCount - 1);
        }
        _status.Text = $"{_shown.Count} of {all.Count} {(category == Props ? "props" : "characters")}.";
    }

    /// <summary>Shows the Blocks list in place of a character's page.</summary>
    void ShowBlocks()
    {
        _pageScroll!.Visible = false;
        _blocks.Visible = true;
        _blocksButton.SetPressedNoSignal(true);
        _blocks.Load(_project);
    }

    void HideBlocks()
    {
        _pageScroll!.Visible = true;
        _blocks.Visible = false;
        _blocksButton.SetPressedNoSignal(false);
    }

    void Choose(int at)
    {
        if (at < 0 || at >= _shown.Count || _index is null) return;
        HideBlocks();
        string gyaml = _current = _shown[at];
        var dump = Dump();
        int ask = ++_asked;
        var (index, sources, rows) = (_index, _sources, _rows);
        string project = _project;
        ClearPage();
        _page.AddChild(new Label { Text = $"Reading {gyaml}..." });
        var work = Task.Run(() => CharacterProfiles.Read(dump, project, gyaml, index!, sources, rows));
        work.ContinueWith(done => Callable.From(() => Show(done, ask, gyaml)).CallDeferred());
    }

    void ClearPage()
    {
        _fitSearch?.Cancel();
        _fitSearch = null;
        _section = null;
        _page.AddThemeConstantOverride("separation", ForgeUi.Px(ForgeUi.CardGap));
        foreach (var child in _page.GetChildren())
        {
            _page.RemoveChild(child);
            child.QueueFree();
        }
    }

    void Show(Task<CharacterProfile> done, int ask, string gyaml)
    {
        // Another character was chosen while this was read.
        if (ask != _asked) return;
        ClearPage();
        if (done.IsFaulted)
        {
            _page.AddChild(new Label { Text = $"{gyaml} could not be read. " + done.Exception?.GetBaseException().Message });
            return;
        }
        ShowProfile(done.Result);
    }

    void ShowProfile(CharacterProfile profile)
    {
        _page.AddChild(new Label { Text = profile.Gyaml, ThemeTypeVariation = "HeaderLarge" });
        Into.AddChild(Wrapped($"{Pretty(profile.Category)}. {Walking(profile)}"));

        Section($"Maps ({profile.Maps.Count})");
        if (profile.Maps.Count == 0) Into.AddChild(Wrapped("No map of the game places it."));
        foreach (var map in profile.Maps)
            Into.AddChild(Wrapped($"{map.Name} ({map.Age}){(map.Count > 1 ? $", placed {map.Count} times" : "")}"));

        Section($"Dialog ({profile.Conversations.Count} conversations)");
        if (profile.Conversations.Count == 0)
            Into.AddChild(Wrapped("The game names no conversation for this character. Search for a flow by name in the Dialog tab."));
        foreach (var talk in profile.Conversations) DrawConversation(talk);

        Section($"Scripts ({profile.Scripts.Count} places in your mod)");
        if (profile.Scripts.Count == 0)
            Into.AddChild(Wrapped("No script of your mod names this character or its conversations. The Scripts tab makes one."));
        foreach (var mention in profile.Scripts)
        {
            var open = new Godot.Button
            {
                Text = $"{mention.File}:{mention.Line}   {mention.Text}", Flat = true, Alignment = HorizontalAlignment.Left,
                ClipText = true, TooltipText = "Open in the Scripts tab",
            };
            open.Pressed += () => OpenIn("Scripts", "OpenScript", mention.File, mention.Line);
            Into.AddChild(open);
        }

        DrawBehaviour(profile);
        DrawLook(profile);
        DrawAnimations(profile);
        foreach (string note in profile.Notes) Into.AddChild(Wrapped("Note: " + note));
    }

    void DrawConversation(CharacterConversation talk)
    {
        var bar = new HBoxContainer();
        string title = talk.Talk.Entry.Length > 0 ? $"{talk.Talk.Flow}  {talk.Talk.Entry}" : talk.Talk.Flow;
        bar.AddChild(new Label { Text = title });
        var open = new Godot.Button { Text = "Open in Dialog" };
        open.Pressed += () => OpenIn("Dialog", "OpenFlow", talk.Talk.Flow, talk.Talk.Entry);
        bar.AddChild(open);
        if (talk.Changed) bar.AddChild(new Label { Text = "changed by your project" });
        Into.AddChild(bar);
        Into.AddChild(Wrapped($"Starts: {talk.Talk.When.Replace("; ", ", or ")}. {talk.LineCount} lines."));
        var rest = new VBoxContainer { Visible = false };
        for (int i = 0; i < talk.Lines.Count; i++)
        {
            var line = Wrapped($"  {talk.Lines[i].Text.ReplaceLineEndings(" ")}");
            line.TooltipText = talk.Lines[i].Step;
            (i < FirstLines ? Into : rest).AddChild(line);
        }
        if (talk.Lines.Count > FirstLines)
        {
            var more = new Godot.Button { Text = $"Show the other {talk.Lines.Count - FirstLines}", Flat = true };
            more.Pressed += () =>
            {
                rest.Visible = !rest.Visible;
                more.Text = rest.Visible ? "Show fewer" : $"Show the other {talk.Lines.Count - FirstLines}";
            };
            Into.AddChild(more);
            Into.AddChild(rest);
        }
        else rest.QueueFree();
        if (talk.LineCount > talk.Lines.Count)
            Into.AddChild(Wrapped($"  (the first {talk.Lines.Count} of {talk.LineCount} lines)"));
    }

    /// <summary>
    /// What the actor's behaviour trees (AINB files) do, outlined: where each can start, what its nodes do, and the game
    /// data it names. Read only. Many NPCs share trees (<c>NpcCommon</c>), so a change there would change them all.
    /// </summary>
    void DrawBehaviour(CharacterProfile profile)
    {
        Section($"Behaviour ({profile.Behaviour.Count} trees)");
        if (profile.Behaviour.Count == 0)
        {
            Into.AddChild(Wrapped("The dump names no behaviour tree for this actor."));
            return;
        }
        Into.AddChild(Wrapped("Read from the game's behaviour trees. Shared trees (from the shared AI pack) are used by many actors."));
        foreach (var tree in profile.Behaviour)
        {
            var body = new VBoxContainer { Visible = false };
            string title = $"{tree.Role}: {tree.File[(tree.File.LastIndexOf('/') + 1)..]}";
            var toggle = new Godot.Button
            {
                Text = $"▸ {title}  ({tree.Nodes} nodes, {tree.Commands.Count} commands)", Flat = true,
                Alignment = HorizontalAlignment.Left, TooltipText = tree.Source.Length > 0 ? $"From {tree.Source}" : "",
            };
            Control? editor = null;
            toggle.Pressed += () =>
            {
                body.Visible = !body.Visible;
                // The constants are read the first time the tree is opened.
                if (body.Visible && editor is null && tree.Source == "the actor's pack" && tree.Problem.Length == 0)
                    body.AddChild(editor = ConstantsEditor(profile.Gyaml, tree.File));
                toggle.Text = $"{(body.Visible ? "▾" : "▸")} {title}  ({tree.Nodes} nodes, {tree.Commands.Count} commands)";
            };
            Into.AddChild(toggle);
            if (tree.Problem.Length > 0) body.AddChild(Wrapped("  " + tree.Problem));
            if (tree.Commands.Count > 0)
                body.AddChild(Wrapped("  Can start at: " + string.Join(", ", tree.Commands.Take(14))
                    + (tree.Commands.Count > 14 ? $", and {tree.Commands.Count - 14} more" : "")));
            if (tree.Actions.Count > 0)
                body.AddChild(Wrapped("  Its nodes: " + string.Join("; ", tree.Actions.Take(12)
                    .Select(item => item.Count > 1 ? $"{item.Action} (x{item.Count})" : item.Action))));
            foreach (var item in tree.Data.Take(30))
            {
                var label = Wrapped($"  {item.What} {item.Kind} {item.Name}");
                // A flag or number can be heard by a script (flagChanged): the button makes the script.
                if (item.Kind is "flag" or "number" && FlagHooks.ValidFlag(item.Name))
                {
                    var line = new HBoxContainer();
                    var react = new Button
                    {
                        Text = "React in a script",
                        TooltipText = $"Makes a script in the Scripts tab that runs when the game's flag {item.Name} changes. "
                            + "A script of yours is never changed.",
                    };
                    string flag = item.Name;
                    react.Pressed += () => React(flag);
                    var block = new Button
                    {
                        Text = "React with a block",
                        TooltipText = $"Adds a row to the Blocks list: when the game's flag {item.Name} changes, write to the log. "
                            + "A block is edited as a sentence, and Forge writes the code.",
                    };
                    block.Pressed += () => ReactWithBlock(flag);
                    line.AddChild(label);
                    line.AddChild(react);
                    line.AddChild(block);
                    body.AddChild(line);
                }
                else body.AddChild(label);
            }
            if (tree.Data.Count > 30) body.AddChild(Wrapped($"  and {tree.Data.Count - 30} more"));
            Into.AddChild(body);
        }
    }

    /// <summary>
    /// The constants of one of the actor's own trees, to change one at a time. A change is kept in the project
    /// (<c>mod/characters</c>) and goes into the exported mod as the tree's file with only those values different.
    /// </summary>
    Control ConstantsEditor(string gyaml, string treeFile)
    {
        var box = new VBoxContainer();
        var status = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(300, 0) };
        box.AddChild(new HSeparator());
        box.AddChild(new Label { Text = "Change this tree's constants" });
        List<TreeConstant> constants;
        AinbFile tree;
        DumpFolder dump;
        try
        {
            dump = Dump();
            string pack = $"Pack/Actor/{gyaml}.pack.zs";
            var files = new SarcArchive(dump.Read(dump.Exists(pack) ? pack : pack[..^3]));
            tree = AinbFile.Read(files.Read(treeFile));
            constants = CharacterEdits.Constants(tree);
        }
        catch (Exception ex) when (ex is InvalidOperationException or ImportException or IOException or KeyNotFoundException)
        {
            box.AddChild(Wrapped("The tree could not be read: " + ex.Message));
            return box;
        }
        // A change is made in the tree's file, which every actor that has the same file shares.
        var reach = Wrapped("Finding the actors that have this file...");
        box.AddChild(reach);
        var carriers = Task.Run(() => CharacterExport.Carriers(dump, treeFile));
        carriers.ContinueWith(done => Callable.From(() =>
        {
            if (!IsInstanceValid(reach)) return;
            if (done.IsFaulted)
            {
                reach.Text = "Could not find the actors that have this file.";
                return;
            }
            var found = done.Result;
            reach.Text = $"A change is made in the tree's file, so it reaches all {found.Actors.Count} actors that have it: "
                + string.Join(", ", found.Actors.Take(10)) + (found.Actors.Count > 10 ? ", ..." : "")
                + (found.Identical ? "." : $". Their copies are not all the same ({string.Join(", ", found.Different.Take(4))} differ), "
                    + "so an export leaves the change out.")
                + " It goes into the exported mod as a changed copy of the game's file (with \"Use game files where patches cannot\" on). Not yet seen in the game.";
        }).CallDeferred());
        box.AddChild(Wrapped("Only a constant that has its own value can change. A text can only become a text this file already has."));

        var filter = new LineEdit { PlaceholderText = "Part of a node or constant's name", ClearButtonEnabled = true };
        var list = new ItemList { CustomMinimumSize = new Vector2(0, 220), SizeFlagsHorizontal = SizeFlags.ExpandFill };
        var value = new LineEdit { PlaceholderText = "New value", Editable = false, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        var set = new Godot.Button { Text = "Change", Disabled = true };
        var reset = new Godot.Button { Text = "Put back", Disabled = true, TooltipText = "Back to the game's value" };
        var shown = new List<TreeConstant>();
        var row = new HBoxContainer();
        row.AddChild(value);
        row.AddChild(set);
        row.AddChild(reset);

        void Refill()
        {
            var changed = CharacterEdits.Read(_project, gyaml).Edits.FirstOrDefault(edit => edit.Tree == treeFile)?.Changes ?? [];
            string part = filter.Text.Trim();
            shown = constants.Where(item => part.Length == 0
                    || item.Name.Contains(part, StringComparison.OrdinalIgnoreCase)
                    || item.NodeTitle.Contains(part, StringComparison.OrdinalIgnoreCase)).Take(300).ToList();
            list.Clear();
            foreach (var item in shown)
            {
                var mine = changed.FirstOrDefault(change => change.Node == item.Node && change.Kind == item.Kind && change.Name == item.Name);
                list.AddItem($"node {item.Node} {ActorBehaviour.Humanize(item.NodeTitle)}: {item.Name} = "
                    + (mine is null ? CharacterEdits.Show(item.Value) : $"{mine.Value}   (game: {CharacterEdits.Show(item.Value)})"));
            }
            status.Text = $"{changed.Count} changed. {constants.Count} constants" + (shown.Count < constants.Count && part.Length == 0 ? ", the first 300 shown." : ".");
        }

        filter.TextChanged += _ => Refill();
        list.ItemSelected += at =>
        {
            var item = shown[(int)at];
            var mine = CharacterEdits.Read(_project, gyaml).Edits.FirstOrDefault(edit => edit.Tree == treeFile)?.Changes
                .FirstOrDefault(change => change.Node == item.Node && change.Kind == item.Kind && change.Name == item.Name);
            value.Editable = true;
            value.Text = mine?.Value ?? CharacterEdits.Show(item.Value);
            value.PlaceholderText = $"A {item.Type}";
            set.Disabled = false;
            reset.Disabled = mine is null;
        };
        set.Pressed += () => Try(() => Apply(false));
        reset.Pressed += () => Try(() => Apply(true));
        value.TextSubmitted += _ => Try(() => Apply(false));

        void Apply(bool remove)
        {
            var at = list.GetSelectedItems();
            if (at.Length == 0) return;
            int keep = at[0];
            var item = shown[keep];
            if (!remove)
            {
                var (parsed, problem) = CharacterEdits.Parse(item.Type, value.Text);
                if (problem is null)
                {
                    try { tree.WithConstant(item.Node, item.Kind, item.Name, parsed!); }
                    catch (ImportException exc) { problem = exc.Message; }
                }
                if (problem is not null)
                {
                    status.Text = problem;
                    return;
                }
            }
            try
            {
                CharacterEdits.Put(_project, gyaml, treeFile, new TreeChange(item.Node, item.Kind, item.Name, value.Text.Trim()), remove);
            }
            catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException)
            {
                status.Text = ex.Message;
                return;
            }
            Refill();
            list.Select(keep);
            list.EmitSignal(ItemList.SignalName.ItemSelected, keep);
            status.Text += remove ? " Put back." : " Saved. Export the mod to try it.";
        }

        box.AddChild(filter);
        box.AddChild(list);
        box.AddChild(row);
        box.AddChild(status);
        Refill();
        return box;
    }

    /// <summary>
    /// The Look section (<see cref="ActorLooks"/>): another game model on every one of the actor, or the mod's PNGs in
    /// place of textures of its own model. Longshot's <c>changeActor</c> takes one or the other.
    /// </summary>
    void DrawLook(CharacterProfile profile)
    {
        string actor = profile.Gyaml;
        Section("Look");
        if (!profile.ModelFound)
        {
            Into.AddChild(Wrapped("The dump holds no model for this actor, so its look cannot be changed here."));
            return;
        }
        Into.AddChild(Wrapped($"How every {actor} looks, once the mod is exported and the game started again: another "
            + "character's model, or your own pictures in place of its model's textures. Longshot takes one or the other."));
        var state = Wrapped("");
        Into.AddChild(state);

        Into.AddChild(new Label { Text = "Another character's model" });
        var name = new LineEdit
        {
            PlaceholderText = "A character's or model's name, such as Enemy_Octorok", ClearButtonEnabled = true,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        var found = new ItemList { CustomMinimumSize = new Vector2(0, 100), SizeFlagsHorizontal = SizeFlags.ExpandFill };
        name.TextChanged += _ =>
        {
            found.Clear();
            string part = name.Text.Trim();
            if (part.Length < 2 || _index is null) return;
            foreach (string other in (CharacterIndex.IsCharacter(actor) ? _index.Characters : _index.Props).Where(other => other != actor
                && other.Contains(part, StringComparison.OrdinalIgnoreCase)).Take(50))
                found.AddItem(other);
        };
        found.ItemSelected += at => name.Text = found.GetItemMetadata((int)at).VariantType == Variant.Type.String
            ? found.GetItemMetadata((int)at).AsString() : found.GetItemText((int)at);
        var use = new Godot.Button
        {
            Text = "Use this model",
            TooltipText = $"Every {actor} the game places wears this model, with its own clips and behaviour. The model's "
                + $"skeleton must have every bone {actor}'s animations move and its components name: Longshot leaves out "
                + "a model that lacks one, and the actor's other changes with it.",
        };
        var back = new Godot.Button
        {
            Text = "Back to the game's look",
            TooltipText = $"Your pictures' files stay in {ActorLooks.Folder}/{actor}/.",
        };

        Into.AddChild(new Label { Text = "Your pictures on its own model" });
        var textures = new ItemList { CustomMinimumSize = new Vector2(0, 140), SizeFlagsHorizontal = SizeFlags.ExpandFill };
        string Chosen() => textures.GetSelectedItems() is { Length: > 0 } at ? textures.GetItemMetadata(at[0]).AsString() : "";

        void Refill()
        {
            if (!IsInstanceValid(state)) return;
            var look = ActorLooks.Read(_project, actor);
            state.Text = look.Model is { } model ? $"Now: {model}'s model."
                : look.Mesh is { } mesh ? $"Now: your own mesh ({ActorLooks.Folder}/{actor}/{mesh.File})"
                    + (ActorMeshes.Skinned(_project, actor, mesh)
                        ? ", skinned to the actor's bones" : mesh.Bone is null ? ", on the bone nearest the root" : $", moving with {mesh.Bone} ({mesh.Part})")
                    + (mesh.Texture is { } painted ? $", painted with {ActorLooks.Folder}/{actor}/{painted}." : ", in its part's own textures.")
                : look.Skin.Count > 0 ? $"Now: your pictures in place of {look.Skin.Count} of its textures."
                : "Now: the game's own look.";
            string chosen = Chosen();
            textures.Clear();
            foreach (string texture in profile.Textures)
            {
                string note = look.Model is null && look.Skin.TryGetValue(texture, out var file)
                    ? $"   yours: {ActorLooks.Folder}/{actor}/{file}{(look.FromGame.ContainsKey(texture) ? ", began as the game's" : "")}"
                    : "";
                textures.AddItem((ActorLooks.Kind(texture) is { } kind ? $"{texture}   ({kind})" : texture) + note);
                textures.SetItemMetadata(textures.ItemCount - 1, texture);
                if (texture == chosen) textures.Select(textures.ItemCount - 1);
            }
        }

        use.Pressed += () => Try(() =>
        {
            string model = name.Text.Trim();
            if (model.Length == 0) { _status.Text = "Write a character's name, or choose one below the box."; return; }
            var dump = Dump();
            _status.Text = $"Reading {model}'s model...";
            Task.Run(() => (Fit: ActorLooks.Fit(dump, actor, model), Variation: ActorLooks.Variation(dump, actor, model),
                Same: ActorLooks.SameModel(dump, actor, model))).ContinueWith(done => Callable.From(() => Try(() =>
            {
                if (done.IsFaulted)
                {
                    _status.Text = $"{model}'s model could not be read. {done.Exception?.GetBaseException().Message}";
                    return;
                }
                if (!done.Result.Fit.Fits)
                {
                    _status.Text = done.Result.Fit.Why(actor) + " Find models that fit lists the ones that have them.";
                    return;
                }
                bool pictures = ActorLooks.Read(_project, actor).Skin.Count > 0;
                ActorLooks.SetModel(_project, actor, model);
                _status.Text = $"{actor} wears {model}'s model in your mod."
                    + (done.Result.Same
                        ? done.Result.Variation.Components.Count + done.Result.Variation.Rows.Count > 0
                            ? $" It is the model {actor} already wears: only its colour variation changes, which may be hard to see."
                            : $" It is the model {actor} already wears, in the same colours: nothing will look different."
                        : done.Result.Variation.Components.Count + done.Result.Variation.Rows.Count > 0
                            ? $" Its colour variation comes with it, as {model}'s differs from {actor}'s." : "")
                    + string.Concat(done.Result.Variation.Notes.Select(note => $" {Capital(note)}."))
                    + (pictures ? " Your pictures are no longer used; their files stay." : "");
                Refill();
            })).CallDeferred());
        });
        var search = new Godot.Button
        {
            Text = "Find models that fit",
            TooltipText = $"Reads the model of every character the maps place and lists those whose skeleton has every bone {actor}'s "
                + "animations move and its components name, which Longshot asks of a model. It takes a while.",
        };
        search.Pressed += () => Try(() =>
        {
            if (_index is null) { _status.Text = "The characters are still being read."; return; }
            _fitSearch?.Cancel();
            var cancel = _fitSearch = new CancellationTokenSource();
            var dump = Dump();
            var candidates = (CharacterIndex.IsCharacter(actor) ? _index.Characters : _index.Props).ToList();
            search.Disabled = true;
            _status.Text = $"Looking at {candidates.Count} models...";
            Task.Run(() => ActorLooks.Fitting(dump, actor, candidates, looked =>
            {
                if (looked % 20 == 0)
                    Callable.From(() => { if (!cancel.IsCancellationRequested) _status.Text = $"Looked at {looked} of {candidates.Count} models..."; })
                        .CallDeferred();
            }, cancel.Token).Select(fit => (fit, ActorLooks.SameModel(dump, actor, fit))).ToList()).ContinueWith(done => Callable.From(() =>
            {
                if (cancel.IsCancellationRequested || !IsInstanceValid(found)) return;
                search.Disabled = false;
                if (done.IsFaulted)
                {
                    _status.Text = "The models could not be read. " + done.Exception?.GetBaseException().Message;
                    return;
                }
                found.Clear();
                foreach (var (fit, same) in done.Result)
                {
                    found.AddItem(same ? $"{fit}   (the same model: colours only)" : fit);
                    found.SetItemMetadata(found.ItemCount - 1, fit);
                }
                _status.Text = done.Result.Count == 0
                    ? $"No other character's model has every bone {actor} uses."
                    : $"{done.Result.Count} characters' models fit {actor}, {done.Result.Count(fit => !fit.Item2)} of them another model "
                        + "than its own (the others differ only in colour): choose one in the list, then Use this model.";
            }).CallDeferred());
        });
        back.Pressed += () => Try(() =>
        {
            ActorLooks.SetModel(_project, actor, null);
            _status.Text = $"{actor} has the game's own look again.";
            Refill();
        });

        var open = new EditorFileDialog
        {
            Title = "Choose a PNG image for the texture",
            Access = EditorFileDialog.AccessEnum.Filesystem, FileMode = EditorFileDialog.FileModeEnum.OpenFile,
            Filters = ["*.png ; PNG images"],
        };
        open.FileSelected += file => Try(() =>
        {
            string texture = Chosen();
            if (texture.Length == 0) return;
            bool hadModel = ActorLooks.Read(_project, actor).Model is not null;
            string saved = ActorLooks.SetSkin(_project, actor, texture, file);
            _status.Text = $"{texture} is your picture, copied to {ProjectRelative(saved)}."
                + (ActorLooks.Kind(texture) is { } kind and not "colour"
                    ? $" That texture holds the {kind}, not the colour, so you may not see the picture itself: the colours are first in the list." : "")
                + (hadModel ? " The other model is no longer used: Longshot takes a model or pictures, not both." : "");
            Refill();
        });
        var pick = new Godot.Button
        {
            Text = "Use a PNG for the chosen texture…",
            TooltipText = "Any size: the game's own is the one its model's UVs were painted for. The textures marked "
                + "(colour) are the ones a picture shows on; the others change how the light falls on it.",
        };
        pick.Pressed += () =>
        {
            if (Chosen().Length == 0) { _status.Text = "Choose one of its textures first."; return; }
            open.PopupCenteredRatio(0.6f);
        };
        var start = new Godot.Button
        {
            Text = "Start from the game's picture",
            TooltipText = "Saves the game's texture as a PNG in your project to paint over, and uses it. It is your game's "
                + "picture: a mod with it, even painted over, is not to share, and left unchanged it is left out.",
        };
        start.Pressed += () => Try(() =>
        {
            string texture = Chosen();
            if (texture.Length == 0) { _status.Text = "Choose one of its textures first."; return; }
            string res = ProjectPaths.Texture(texture);
            // (a name two sources share is the second's with its source's hash after it: ProjectPlan.ClaimTexture)
            if (!ResourceLoader.Exists(res) && DirAccess.GetFilesAt("res://textures") is { } names
                && names.FirstOrDefault(file => System.Text.RegularExpressions.Regex.IsMatch(file,
                    $@"\A{System.Text.RegularExpressions.Regex.Escape(ProjectPaths.Safe(texture))}_[0-9A-Za-z]{{8}}\.res\z")) is { } other)
                res = "res://textures/" + other;
            if (!ResourceLoader.Exists(res) || ResourceLoader.Load<Texture2D>(res)?.GetImage() is not { } image)
            {
                _status.Text = $"The project has no picture of {texture} yet: a map that places {actor} makes one.";
                return;
            }
            image = (Image)image.Duplicate();
            if (image.IsCompressed() && image.Decompress() != Error.Ok)
            {
                _status.Text = $"{texture}'s picture could not be decompressed.";
                return;
            }
            string temp = Path.Combine(Path.GetTempPath(), $"forge-look-{Guid.NewGuid():N}.png");
            try
            {
                if (image.SavePng(temp) != Error.Ok) throw new IOException($"{texture} could not be saved as a PNG.");
                bool hadModel = ActorLooks.Read(_project, actor).Model is not null;
                string saved = ActorLooks.SetSkin(_project, actor, texture, temp, fromGame: true);
                _status.Text = $"Saved {ProjectRelative(saved)}: paint over it, then export."
                    + (hadModel ? " The other model is no longer used." : "");
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
            Refill();
        });
        var remove = new Godot.Button { Text = "Give the chosen texture back the game's picture" };
        remove.Pressed += () => Try(() =>
        {
            string texture = Chosen();
            if (texture.Length == 0) { _status.Text = "Choose one of its textures first."; return; }
            ActorLooks.RemoveSkin(_project, actor, texture);
            _status.Text = $"{texture} is the game's picture again; your file stays in {ActorLooks.Folder}/{actor}/.";
            Refill();
        });
        var folder = new Godot.Button { Text = "Show the pictures' folder" };
        folder.Pressed += () =>
        {
            string path = ActorLooks.Images(_project, actor);
            Directory.CreateDirectory(path);
            OS.ShellShowInFileManager(path);
        };
        textures.ItemActivated += _ => pick.EmitSignal(BaseButton.SignalName.Pressed);

        // (your own mesh: written into the actor's model, moving with one of its bones: ActorMeshes)
        var anchors = new OptionButton { SizeFlagsHorizontal = SizeFlags.ExpandFill, Disabled = true,
            TooltipText = "The bone a rigid mesh moves with (and a skinned mesh's vertices with no bone of the skeleton), and the "
                + "part of the model it is written into: it takes that part's material and textures, through your mesh's UVs. "
                + "A skinned mesh, unless you choose, goes in the part that moves with the most bones, and its weights are kept to "
                + "those." };
        anchors.AddItem("Reading the model's bones...");
        List<MeshAnchor> anchorList = [];
        void FillAnchors()
        {
            var dump = Dump();
            Task.Run(() => ActorMeshes.Anchors(dump, actor)).ContinueWith(done => Callable.From(() =>
            {
                if (!IsInstanceValid(anchors)) return;
                anchors.Clear();
                anchorList = done.IsCompletedSuccessfully && done.Result is { } found ? found.Anchors : [];
                if (anchorList.Count == 0)
                {
                    anchors.AddItem(done.IsFaulted ? "The model could not be read." : "Its model cannot take your mesh: it has no part Forge can write into.");
                    anchors.Disabled = true;
                    return;
                }
                var chosen = ActorLooks.Read(_project, actor).Mesh;
                var pickAnchor = ActorMeshes.Choose(anchorList, chosen?.Part, chosen?.Bone);
                foreach (var item in anchorList)
                {
                    anchors.AddItem($"{item.Bone}   in {item.Part} ({item.Riders} of its {item.PartVertices} vertices ride on it)");
                    if (item == pickAnchor) anchors.Select(anchors.ItemCount - 1);
                }
                anchors.Disabled = false;
            }).CallDeferred());
        }
        anchors.ItemSelected += at => Try(() =>
        {
            if (at < 0 || at >= anchorList.Count) return;
            var item = anchorList[(int)at];
            if (ActorLooks.Read(_project, actor).Mesh is null)
            {
                _status.Text = $"Your mesh will move with {item.Bone} once you choose one.";
                return;
            }
            ActorMeshes.SetAnchor(_project, actor, item.Part, item.Bone);
            _status.Text = $"Your mesh moves with {item.Bone}, written into {item.Part}.";
            Refill();
        });
        var openMesh = new EditorFileDialog
        {
            Title = "Choose your mesh",
            Access = EditorFileDialog.AccessEnum.Filesystem, FileMode = EditorFileDialog.FileModeEnum.OpenFile,
            Filters = ["*.obj, *.glb, *.gltf ; Meshes (OBJ, glTF)"],
        };
        openMesh.FileSelected += file => Try(() =>
        {
            string obj = file;
            string? temp = null, picture = null, pictureNote = null;
            try
            {
                if (!file.EndsWith(".obj", StringComparison.OrdinalIgnoreCase))
                {
                    temp = Path.Combine(Path.GetTempPath(), $"forge-mesh-{Guid.NewGuid():N}.obj");
                    var made = GltfToObj(file);
                    File.WriteAllText(temp, made.Obj);
                    (picture, pictureNote) = (made.Picture, made.Note);
                    obj = temp;
                }
                var had = ActorLooks.Read(_project, actor);
                var (saved, geometry) = ActorMeshes.Set(_project, actor, obj, picture);
                if (anchors.Selected >= 0 && anchors.Selected < anchorList.Count && had.Mesh is null)
                    ActorMeshes.SetAnchor(_project, actor, anchorList[anchors.Selected].Part, anchorList[anchors.Selected].Bone);
                var size = new Vec3(geometry.Max.X - geometry.Min.X, geometry.Max.Y - geometry.Min.Y, geometry.Max.Z - geometry.Min.Z);
                _status.Text = $"{actor} wears your mesh in your mod: {geometry.Vertices.Count:N0} vertices, {geometry.Triangles:N0} "
                    + $"triangles, {size.X:0.##} by {size.Y:0.##} by {size.Z:0.##} m (copied to {ProjectRelative(saved)})."
                    + (size.Y > 20 || size.Y < 0.05 ? " Its size looks wrong for metres: check the file's units." : "")
                    + (had.Model is not null || had.Skin.Count > 0 ? " The other model or pictures are no longer used; their files stay." : "")
                    + (picture is not null ? $" Its picture paints it ({ActorLooks.Folder}/{actor}/{ActorMeshes.TextureName})." + pictureNote
                        : ActorLooks.Read(_project, actor).Mesh?.Texture is { } kept ? $" It keeps your picture {kept}." : "");
            }
            finally
            {
                if (temp is not null && File.Exists(temp)) File.Delete(temp);
                if (picture is not null && File.Exists(picture)) File.Delete(picture);
            }
            Refill();
        });
        var useMesh = new Godot.Button
        {
            Text = "Use your own mesh (OBJ, glTF)…",
            TooltipText = "Replaces the actor's model with your mesh: in metres, Y up, its feet at 0 and facing +Z, as the "
                + "game's models are. A glTF rigged to the actor's skeleton bends with its animations; any other mesh moves with "
                + "the bone chosen beside. It needs a Longshot from 2026-12-18 on.",
        };
        useMesh.Pressed += () => openMesh.PopupCenteredRatio(0.6f);
        var openPaint = new EditorFileDialog
        {
            Title = "Choose your mesh's picture",
            Access = EditorFileDialog.AccessEnum.Filesystem, FileMode = EditorFileDialog.FileModeEnum.OpenFile,
            Filters = ["*.png ; PNG pictures"],
        };
        openPaint.FileSelected += file => Try(() =>
        {
            var (width, height) = ActorMeshes.SetTexture(_project, actor, file);
            _status.Text = $"Your mesh is painted with {Path.GetFileName(file)} ({width} by {height}, copied to "
                + $"{ActorLooks.Folder}/{actor}/{ActorMeshes.TextureName}), by its texture coordinates.";
            Refill();
        });
        var paint = new Godot.Button
        {
            Text = "Paint your mesh with a PNG…",
            TooltipText = "Your picture as the mesh's colours, laid on by its texture coordinates (a glTF's own picture is "
                + "taken when you choose the glTF). The part's other maps (normals, roughness, shading) are made flat.",
        };
        paint.Pressed += () => Try(() =>
        {
            if (ActorLooks.Read(_project, actor).Mesh is null) throw new InvalidOperationException("Choose your mesh first.");
            openPaint.PopupCenteredRatio(0.6f);
        });
        var unpaint = new Godot.Button
        {
            Text = "Your mesh in its part's own textures",
            TooltipText = "Drops your picture: the mesh is drawn with the textures of the part it is written into.",
        };
        unpaint.Pressed += () => Try(() =>
        {
            if (ActorLooks.Read(_project, actor).Mesh is null) return;
            ActorMeshes.SetTexture(_project, actor, null);
            _status.Text = "Your mesh is drawn with its part's own textures; the picture's file stays.";
            Refill();
        });

        var fitCollision = new CheckBox
        {
            Text = "Fit its collision to your mesh", Visible = false,
            ButtonPressed = ActorLooks.Read(_project, actor).Mesh?.GameCollision != true,
            TooltipText = "Off: the prop is as wide and tall to touch, hit and lift as the game's.",
        };
        fitCollision.Toggled += on => Try(() =>
        {
            if (ActorLooks.Read(_project, actor).Mesh is null)
            {
                fitCollision.SetPressedNoSignal(true);
                throw new InvalidOperationException("Choose your mesh first.");
            }
            ActorMeshes.SetCollision(_project, actor, game: !on);
            _status.Text = on ? "Its collision is fitted to your mesh when you export." : "Its collision stays the game's.";
        });

        var modelRow = new HFlowContainer();
        modelRow.AddChild(use);
        modelRow.AddChild(search);
        modelRow.AddChild(back);
        Into.AddChild(name);
        Into.AddChild(found);
        Into.AddChild(modelRow);
        var pictureRow = new HFlowContainer();
        foreach (var button in new Control[] { pick, start, remove, folder }) pictureRow.AddChild(button);
        if (profile.Textures.Count == 0) Into.AddChild(Wrapped("Its model names no textures."));
        Into.AddChild(textures);
        Into.AddChild(pictureRow);
        Into.AddChild(open);
        Into.AddChild(new Label { Text = "Your own mesh" });
        Into.AddChild(Wrapped("A glTF rigged to this actor's skeleton bends with its animations: save the skeleton with \"Save "
            + "the model for Blender…\" under Animations, bind your mesh to its bones in your program (keep their names and rest "
            + "pose), and choose the glTF here. Any other mesh is rigid: it moves and turns with the bone chosen below. The "
            + "model's other parts are not drawn. A glTF's picture (its first material's) paints the mesh, or choose a PNG: "
            + "it is laid on by the mesh's texture coordinates."));
        if (!CharacterIndex.IsCharacter(actor))
        {
            Into.AddChild(Wrapped("Its collision is stretched to your mesh's size when the mod is exported: the shapes it has (boxes, "
                + "balls, hulls) keep their kind. Collision baked as a mesh, or into the map, stays the game's, and the export says so. "
                + "What it breaks into is still the game's."));
            fitCollision.Visible = true;
        }
        Into.AddChild(anchors);
        Into.AddChild(fitCollision);
        var meshRow = new HFlowContainer();
        meshRow.AddChild(useMesh);
        meshRow.AddChild(paint);
        meshRow.AddChild(unpaint);
        Into.AddChild(meshRow);
        Into.AddChild(openMesh);
        Into.AddChild(openPaint);
        FillAnchors();
        Refill();
    }

    /// <summary>
    /// A glTF's meshes as one OBJ (<see cref="ObjMesh"/>): each mesh placed by its nodes, in its rest pose, its triangles
    /// turned to OBJ's counter-clockwise (Godot's are clockwise from the front). A skinned mesh is placed as Godot draws it
    /// at its skeleton's rest (each vertex by its bones' rest and bind matrices, weighed), and keeps its bones by name and
    /// weights (<c>vw</c> lines) for the export to find in the actor's skeleton. A mesh with no skin, in a file with one,
    /// has no bones: it moves with the bone chosen for the mesh.
    /// </summary>
    static (string Obj, string? Picture, string? Note) GltfToObj(string path)
    {
        var document = new GltfDocument();
        // (its pictures kept in memory: extracted, Godot would write them beside the file)
        var state = new GltfState { HandleBinaryImageMode = GltfState.HandleBinaryImageModeEnum.EmbedAsUncompressed };
        if (document.AppendFromFile(path, state) != Error.Ok) throw new InvalidOperationException($"{Path.GetFileName(path)} could not be read as glTF.");
        var root = document.GenerateScene(state);
        var positions = new List<Vec3>();
        var normals = new List<Vec3>();
        var uvs = new List<Vec2>();
        var triangles = new List<int>();
        var bones = new List<IReadOnlyList<(string Bone, double Weight)>>();
        bool skinned = false;
        // (the picture: the first material's albedo texture, else its colour; how many materials there were)
        Image? picture = null;
        Color? colour = null;
        var materials = new HashSet<Material>();
        static Transform3D Placed(Node node)
        {
            var transform = Transform3D.Identity;
            for (var at = node; at is not null; at = at.GetParent())
                if (at is Node3D spatial) transform = spatial.Transform * transform;
            return transform;
        }
        try
        {
            // (in the editor, a glTF's meshes come as importer meshes: each made the mesh it stands for, in its place)
            void Convert(Node node)
            {
                foreach (var child in node.GetChildren()) Convert(child);
                if (node is not ImporterMeshInstance3D { Mesh: { } importer } from || node.GetParent() is not { } parent) return;
                var made = new MeshInstance3D
                {
                    Name = from.Name, Transform = from.Transform, Mesh = importer.GetMesh(), Skin = from.Skin,
                    Skeleton = from.SkeletonPath,
                };
                foreach (var child in from.GetChildren()) child.Reparent(made, keepGlobalTransform: false);
                int at = from.GetIndex();
                parent.RemoveChild(from);
                parent.AddChild(made);
                parent.MoveChild(made, at);
                from.Free();
            }
            Convert(root);

            void Walk(Node node, Transform3D parent)
            {
                var transform = node is Node3D spatial ? parent * spatial.Transform : parent;
                if (node is MeshInstance3D { Mesh: { } mesh })
                    for (int surface = 0; surface < mesh.GetSurfaceCount(); surface++)
                    {
                        var arrays = mesh.SurfaceGetArrays(surface);
                        if (((MeshInstance3D)node).GetActiveMaterial(surface) is BaseMaterial3D material && materials.Add(material))
                        {
                            if (picture is null && material.AlbedoTexture?.GetImage() is { } image)
                            {
                                picture = (Image)image.Duplicate();
                                if (picture.IsCompressed()) picture.Decompress();
                                picture.Convert(Image.Format.Rgba8);
                            }
                            colour ??= material.AlbedoColor;
                        }
                        // Forge's own material of several pictures: its base picture stands for it.
                        else if (((MeshInstance3D)node).GetActiveMaterial(surface) is ShaderMaterial layered && materials.Add(layered)
                            && layered.GetShaderParameter("base_picture").As<Texture2D>()?.GetImage() is { } basePicture)
                        {
                            if (picture is null)
                            {
                                picture = (Image)basePicture.Duplicate();
                                if (picture.IsCompressed()) picture.Decompress();
                                picture.Convert(Image.Format.Rgba8);
                            }
                            var tint = layered.GetShaderParameter("base_tint").AsVector3();
                            colour ??= new Color(tint.X, tint.Y, tint.Z).LinearToSrgb();
                        }
                        if (mesh is ArrayMesh array && array.SurfaceGetPrimitiveType(surface) != Mesh.PrimitiveType.Triangles) continue;
                        var vertices = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
                        var normal = arrays[(int)Mesh.ArrayType.Normal].AsVector3Array();
                        var uv = arrays[(int)Mesh.ArrayType.TexUV].AsVector2Array();
                        var index = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
                        int start = positions.Count;
                        var basis = transform.Basis.Inverse().Transposed();
                        // (a skin: each bind's bone name and its matrix at rest, from the skeleton's place in the file)
                        var instance = (MeshInstance3D)node;
                        var skeleton = instance.Skin is not null && !instance.Skeleton.IsEmpty
                            ? instance.GetNodeOrNull<Skeleton3D>(instance.Skeleton) : null;
                        var boneIds = skeleton is not null ? arrays[(int)Mesh.ArrayType.Bones].AsInt32Array() : [];
                        var boneWeights = skeleton is not null ? arrays[(int)Mesh.ArrayType.Weights].AsFloat32Array() : [];
                        int per = vertices.Length > 0 && boneIds.Length == boneWeights.Length ? boneIds.Length / vertices.Length : 0;
                        var bindNames = new List<string>();
                        var bindMatrices = new List<Transform3D>();
                        if (skeleton is not null && per > 0)
                        {
                            var skin = instance.Skin!;
                            var at = Placed(skeleton);
                            for (int bind = 0; bind < skin.GetBindCount(); bind++)
                            {
                                string bindName = skin.GetBindName(bind);
                                int bone = bindName.Length > 0 ? skeleton.FindBone(bindName) : skin.GetBindBone(bind);
                                bindNames.Add(bone >= 0 && bone < skeleton.GetBoneCount() ? skeleton.GetBoneName(bone) : bindName);
                                bindMatrices.Add(bone >= 0 && bone < skeleton.GetBoneCount()
                                    ? at * skeleton.GetBoneGlobalRest(bone) * skin.GetBindPose(bind) : transform);
                            }
                            skinned = true;
                        }
                        for (int i = 0; i < vertices.Length; i++)
                        {
                            var place = transform;
                            var weights = new List<(string, double)>();
                            if (bindNames.Count > 0)
                            {
                                // (the rest place, as Godot draws it: each bone's matrix, weighed)
                                var sum = new Transform3D(new Basis(Vector3.Zero, Vector3.Zero, Vector3.Zero), Vector3.Zero);
                                float total = 0;
                                for (int k = 0; k < per; k++)
                                {
                                    int bind = boneIds[i * per + k];
                                    float weight = boneWeights[i * per + k];
                                    if (weight <= 0 || bind < 0 || bind >= bindNames.Count) continue;
                                    var m = bindMatrices[bind];
                                    sum = new Transform3D(sum.Basis.X + m.Basis.X * weight, sum.Basis.Y + m.Basis.Y * weight,
                                        sum.Basis.Z + m.Basis.Z * weight, sum.Origin + m.Origin * weight);
                                    total += weight;
                                    weights.Add((bindNames[bind], weight));
                                }
                                if (total > 0)
                                    place = new Transform3D(sum.Basis.X / total, sum.Basis.Y / total, sum.Basis.Z / total, sum.Origin / total);
                            }
                            var p = place * vertices[i];
                            positions.Add(new Vec3(p.X, p.Y, p.Z));
                            var normalBasis = bindNames.Count > 0 ? place.Basis.Inverse().Transposed() : basis;
                            var n = i < normal.Length ? (normalBasis * normal[i]).Normalized() : Vector3.Up;
                            normals.Add(new Vec3(n.X, n.Y, n.Z));
                            uvs.Add(i < uv.Length ? new Vec2(uv[i].X, uv[i].Y) : new Vec2(0, 0));
                            bones.Add(weights);
                        }
                        int count = index.Length > 0 ? index.Length : vertices.Length;
                        for (int i = 0; i + 2 < count; i += 3)
                        {
                            int a = index.Length > 0 ? index[i] : i, b = index.Length > 0 ? index[i + 1] : i + 1,
                                c = index.Length > 0 ? index[i + 2] : i + 2;
                            triangles.AddRange([start + a, start + c, start + b]);
                        }
                    }
                foreach (var child in node.GetChildren()) Walk(child, transform);
            }
            Walk(root, Transform3D.Identity);
        }
        finally { root.Free(); }
        if (triangles.Count == 0) throw new InvalidOperationException($"{Path.GetFileName(path)} has no triangle meshes, so the mesh you had is kept. "
            + "Exporting from Blender with \"Selected Objects\", select the mesh as well as the armature.");
        string? png = null, note = null;
        if (picture is null && colour is { } plain && plain != Colors.White)
        {
            // (a material with a colour and no texture: a picture of that colour)
            picture = Image.CreateEmpty(4, 4, false, Image.Format.Rgba8);
            picture.Fill(plain);
        }
        if (picture is not null)
        {
            png = Path.Combine(Path.GetTempPath(), $"forge-picture-{Guid.NewGuid():N}.png");
            if (picture.SavePng(png) != Error.Ok) png = null;
            else if (materials.Count > 1)
                note = $" It has {materials.Count} materials: the mesh is painted with the first's picture, by its texture coordinates.";
        }
        return (ObjMesh.Write(positions, normals, uvs, triangles, $"Made by Ocarina Forge from {Path.GetFileName(path)}.",
            skinned ? bones : null), png, note);
    }

    static string Capital(string text) => text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text[1..];

    string ProjectRelative(string path) => Path.GetRelativePath(_project, path).Replace('\\', '/');

    void DrawAnimations(CharacterProfile profile)
    {
        Section($"Animations ({profile.Clips.Count})");
        if (!profile.ModelFound)
        {
            Into.AddChild(Wrapped("The dump holds no model for this actor, so it has no animations to list."));
            return;
        }
        if (profile.Clips.Count == 0)
        {
            Into.AddChild(Wrapped("The model has no animations."));
            return;
        }
        var filter = new LineEdit { PlaceholderText = "Part of an animation's name", ClearButtonEnabled = true };
        var clips = new ItemList { CustomMinimumSize = new Vector2(0, 260), SizeFlagsHorizontal = SizeFlags.ExpandFill };
        void Refill()
        {
            clips.Clear();
            foreach (var clip in profile.Clips.Where(clip =>
                filter.Text.Trim().Length == 0 || clip.Name.Contains(filter.Text.Trim(), StringComparison.OrdinalIgnoreCase)))
            {
                clips.AddItem($"{clip.Name}   {clip.Frames} frames, {clip.Frames / (double)ActorAnimations.Fps:0.#} s{(clip.Loop ? ", loops" : "")}");
                clips.SetItemMetadata(clips.ItemCount - 1, clip.Name);
            }
        }
        filter.TextChanged += _ => Refill();
        Refill();
        string scene = ProjectPaths.ModelScene(profile.Gyaml);
        if (Godot.FileAccess.FileExists(scene))
        {
            var preview = new Godot.Button
            {
                Text = "Play in Godot's animation editor", TooltipText = $"Opens {scene} and selects its AnimationPlayer, so the editor's own Animation panel plays the clips.",
            };
            preview.Pressed += () => Try(() => Preview(scene, ""));
            Into.AddChild(preview);
            Into.AddChild(Wrapped("Choose a clip below to open it in that panel."));
            clips.ItemActivated += at => Try(() => Preview(scene, clips.GetItemMetadata((int)at).AsString()));
        }
        else
            Into.AddChild(Wrapped("The project has no model of this actor yet (a map that places it makes one), so there is nothing to play."));
        Into.AddChild(filter);
        Into.AddChild(clips);
        Into.AddChild(Wrapped($"Lengths at the game's {ActorAnimations.Fps} frames a second."));
        if (Godot.FileAccess.FileExists(scene)) DrawOwnClips(profile, scene, clips);
    }

    /// <summary>
    /// The project's own clips of the actor (<see cref="ActorAnimations"/>). They are made, changed and played in Godot's
    /// own Animation panel, as the library <c>mod</c> of the model scene's AnimationPlayer; Forge adds only what Godot
    /// lacks: a game clip copied to change, clips of another program's file moved onto this skeleton by bone name, and
    /// the export to the game's files.
    /// </summary>
    void DrawOwnClips(CharacterProfile profile, string scene, ItemList gameClips)
    {
        string actor = profile.Gyaml;
        var names = profile.Clips.Select(clip => clip.Name).ToHashSet(StringComparer.Ordinal);
        Into.AddChild(new HSeparator());
        Into.AddChild(Wrapped($"Your clips. Each plays in place of the game's clip of its name, on every {actor}, once the mod is "
            + "exported and the game started again. Make and change them in Godot's Animation panel, in its library \"mod\": the "
            + "library \"\" is the game's, and a reimport writes it again. Only the bones' position, rotation and scale reach the game. "
            + "Save the scene (Ctrl+S) to keep them."));
        var own = new ItemList { CustomMinimumSize = new Vector2(0, 120), SizeFlagsHorizontal = SizeFlags.ExpandFill };
        void Refill()
        {
            own.Clear();
            string path = ActorAnimations.LibraryPath(actor);
            if (!ResourceLoader.Exists(path) || ResourceLoader.Load<AnimationLibrary>(path) is not { } library) return;
            foreach (var name in library.GetAnimationList().Select(item => item.ToString()).Order(StringComparer.Ordinal))
            {
                var clip = library.GetAnimation(name);
                string note = !names.Contains(name) ? "   not a clip the game plays: left out of the mod"
                    : clip.HasMeta(ActorAnimations.FromGameMeta) ? "   from the game's: not to share" : "";
                own.AddItem($"{name}   {clip.Length:0.##} s{(clip.LoopMode == Animation.LoopModeEnum.None ? "" : ", loops")}{note}");
                own.SetItemMetadata(own.ItemCount - 1, name);
            }
        }
        string Chosen(ItemList list) => list.GetSelectedItems() is { Length: > 0 } at ? list.GetItemMetadata(at[0]).AsString() : "";

        var edit = new Godot.Button
        {
            Text = "Edit your clips in Godot's animation editor",
            TooltipText = $"Opens {scene}, puts your library \"mod\" on its AnimationPlayer and selects it. New clips: the Animation "
                + "panel's Animation menu, New, in the library \"mod\"; key a bone by selecting it on the skeleton.",
        };
        edit.Pressed += () => Try(() => EditOwn(scene, actor, Chosen(own)));
        own.ItemActivated += at => Try(() => EditOwn(scene, actor, own.GetItemMetadata((int)at).AsString()));
        var copy = new Godot.Button
        {
            Text = "Copy the chosen game clip to yours",
            TooltipText = "A copy of the game's clip chosen above, under its name, to change. It holds the game's curves: a mod with it is not to share.",
        };
        copy.Pressed += () => Try(() =>
        {
            string clip = Chosen(gameClips);
            if (clip.Length == 0) { _status.Text = "Choose one of the game's clips above first."; return; }
            _status.Text = AnimationExport.CopyGameClip(actor, clip);
            Refill();
        });

        var open = new EditorFileDialog
        {
            Title = "Choose a file Godot imported: a glTF, FBX or Blender scene, or an animation library",
            Access = EditorFileDialog.AccessEnum.Resources, FileMode = EditorFileDialog.FileModeEnum.OpenFile,
            Filters = ["*.glb, *.gltf, *.fbx, *.blend ; Scenes", "*.tres, *.res ; Animations and animation libraries"],
        };
        var travel = new CheckBox
        {
            Text = "Keep a humanoid clip's travel",
            TooltipText = "A humanoid's clip moves the character's hips up and down only, so it stays where the game puts it. "
                + "Ticked, its movement across the ground is kept too.",
        };
        open.FileSelected += file => Try(() =>
        {
            var root = ResourceLoader.Load<PackedScene>(scene).Instantiate();
            try
            {
                var skeleton = root.FindChildren("*", "Skeleton3D", true, false).OfType<Skeleton3D>().FirstOrDefault()
                    ?? throw new InvalidOperationException($"{scene} has no skeleton.");
                string chosen = Chosen(gameClips);
                bool? loops = profile.Clips.FirstOrDefault(clip => clip.Name == chosen) is { } game ? game.Loop : null;
                _status.Text = AnimationExport.AddFromFile(skeleton, actor, file, chosen.Length > 0 ? chosen : null, loops,
                    travel.ButtonPressed);
            }
            finally { root.Free(); }
            Refill();
        });
        var add = new Godot.Button
        {
            Text = "Add clips from a file…",
            TooltipText = "Clips made in another program: put the file in the project, so Godot imports it, then choose it. "
                + "A humanoid's clips (Mixamo's, or a rig Godot's import maps to its humanoid profile with a BoneMap) are moved "
                + "onto this character's skeleton; a single one takes the name of the game clip chosen above, and loops as it "
                + "does. Other files' tracks are kept by bone name. A clip of a name you have replaces yours.",
        };
        add.Pressed += () => open.PopupCenteredRatio(0.6f);

        var save = new EditorFileDialog
        {
            Title = "Save the model for another program (a glTF)",
            Access = EditorFileDialog.AccessEnum.Resources, FileMode = EditorFileDialog.FileModeEnum.SaveFile,
            Filters = ["*.glb ; glTF binary"], CurrentFile = actor + ".glb", CurrentDir = ActorAnimations.Folder,
        };
        save.FileSelected += file => Try(() =>
        {
            var root = ResourceLoader.Load<PackedScene>(scene).Instantiate();
            try { _status.Text = AnimationExport.ExportForBlender(root, file); }
            finally { root.Free(); }
        });
        var blender = new Godot.Button
        {
            Text = "Save the model for Blender…",
            TooltipText = "Godot's glTF exporter: the model on its skeleton, in the bone names your clips use. It is your game's model: keep it on this PC.",
        };
        blender.Pressed += () =>
        {
            DirAccess.MakeDirRecursiveAbsolute(ProjectSettings.GlobalizePath(ActorAnimations.Folder));
            save.PopupCenteredRatio(0.6f);
        };

        var buttons = new HFlowContainer();
        foreach (var button in new Control[] { edit, copy, add, travel, blender }) buttons.AddChild(button);
        Into.AddChild(buttons);
        Into.AddChild(own);
        Into.AddChild(open);
        Into.AddChild(save);
        Refill();
    }

    /// <summary>
    /// Opens the model scene with the actor's library on its AnimationPlayer and selects the player, so Godot's own
    /// Animation panel edits the clips. The scene is marked changed, so saving it keeps the library's place and its clips.
    /// </summary>
    void EditOwn(string scene, string actor, string clip)
    {
        var editor = EditorInterface.Singleton;
        if (editor.GetEditedSceneRoot()?.SceneFilePath != scene) editor.OpenSceneFromPath(scene);
        Callable.From(() =>
        {
            var root = editor.GetEditedSceneRoot();
            var player = root?.FindChildren("*", "AnimationPlayer", true, false).OfType<AnimationPlayer>().FirstOrDefault();
            if (player is null)
            {
                _status.Text = "The model scene has no AnimationPlayer.";
                return;
            }
            if (!AnimationExport.Attach(player, actor))
            {
                _status.Text = $"The AnimationPlayer has another library named \"{ActorAnimations.Library}\". Remove it in the "
                    + "Animation panel's Manage Animations, then try again.";
                return;
            }
            editor.MarkSceneAsUnsaved();
            editor.SetMainScreenEditor("3D");
            string name = $"{ActorAnimations.Library}/{clip}";
            if (clip.Length > 0 && player.HasAnimation(name)) player.AssignedAnimation = name;
            editor.GetSelection().Clear();
            editor.GetSelection().AddNode(player);
            editor.EditNode(player);
            _status.Text = $"Your clips are the library \"{ActorAnimations.Library}\" in the Animation panel. Save the scene to keep them.";
        }).CallDeferred();
    }

    /// <summary>
    /// Opens the actor's model scene and selects its AnimationPlayer, which makes the editor's own Animation panel show
    /// and play the clips; nothing is drawn here. A clip name is made the player's current one.
    /// </summary>
    public void Preview(string scene, string clip)
    {
        var editor = EditorInterface.Singleton;
        if (editor.GetEditedSceneRoot()?.SceneFilePath != scene) editor.OpenSceneFromPath(scene);
        Callable.From(() =>
        {
            var root = editor.GetEditedSceneRoot();
            var player = root?.FindChildren("*", "AnimationPlayer", true, false).OfType<AnimationPlayer>().FirstOrDefault();
            if (player is null)
            {
                _status.Text = "The model scene has no AnimationPlayer.";
                return;
            }
            editor.SetMainScreenEditor("3D");
            if (clip.Length > 0 && player.HasAnimation(clip)) player.AssignedAnimation = clip;
            editor.GetSelection().Clear();
            editor.GetSelection().AddNode(player);
            editor.EditNode(player);
        }).CallDeferred();
    }

    static string Walking(CharacterProfile profile) => profile.Walking switch
    {
        RailWalking.NoSchedule => "No schedule moves it along a rail.",
        RailWalking.Never => "Its schedule never has it walk a rail.",
        RailWalking.Sometimes => "Its schedule has it walk a rail at some hours or states of the story"
            + (profile.Gait.Length > 0 ? $", as {profile.Gait}." : "."),
        _ => "Its schedule has it walk a rail" + (profile.Gait.Length > 0 ? $", as {profile.Gait}." : "."),
    };

    static string Pretty(string category) => category switch
    {
        "npc" => "A person", "enemy" => "An enemy", "animal" => "An animal", _ => "An actor",
    };

    /// <summary>Where the page's lines go: the open section's card, else the page itself.</summary>
    Control Into => _section ?? _page;

    Control? _section;

    /// <summary>A section of a character's page is a card of the design language (docs/research/editor-design-language.md).</summary>
    void Section(string title)
    {
        var card = new ForgeCard(title, editable: false) { Name = "Section" };
        _page.AddChild(card);
        _section = card.Body;
    }

    static Label Wrapped(string text) => new()
    {
        Text = text, AutowrapMode = TextServer.AutowrapMode.WordSmart, SizeFlagsHorizontal = SizeFlags.ExpandFill,
        CustomMinimumSize = new Vector2(300, 0),
    };

    /// <summary>Adds a row for a flag to the Blocks list and shows the list.</summary>
    void ReactWithBlock(string flag) => Try(() =>
    {
        ShowBlocks();
        _blocks.AddFlag(flag);
    });

    /// <summary>Makes (or finds) the script that reacts to a flag, and shows it in the Scripts tab.</summary>
    void React(string flag) => Try(() =>
    {
        var (name, created) = FlagHooks.Add(_project, flag);
        _status.Text = created ? $"Made {name}: change react() in it. The game runs it when {flag} changes."
            : $"{name} is already there: it is shown, not changed.";
        OpenIn("Scripts", "OpenScript", name, 0);
    });

    /// <summary>Shows another tab of Ocarina Forge and asks it to open something. Does nothing when the tab is not there.</summary>
    void OpenIn(string tab, string method, Variant first, Variant second)
    {
        var main = EditorInterface.Singleton.GetEditorMainScreen();
        var target = main.GetChildren().FirstOrDefault(node => node.HasMethod(method));
        if (target is null)
        {
            _status.Text = $"The {tab} tab is not in this project.";
            return;
        }
        EditorInterface.Singleton.SetMainScreenEditor(tab);
        target.Call(method, first, second);
    }
}
