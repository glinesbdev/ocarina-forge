using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// What finds a conversation of the game: by its name, by the character selected in the map, or among those of the open map.
/// It stands under the list of open documents, not on the page (<see cref="ForgeWorkspace"/>), and says what it has to say there.
/// </summary>
public partial class DialogWorkspace
{
    const int MostFound = 200;

    readonly LineEdit _search = new() { Name = "FindConversation", PlaceholderText = "Part of its name", ClearButtonEnabled = true };
    readonly Godot.Button _mine = ForgeUi.Button(ForgeButtonKind.Secondary, "My changes", "Edit", "The game's conversations that your project changes", "MyChanges");
    readonly Godot.Button _character = ForgeUi.Button(ForgeButtonKind.Secondary, "Selected actor", "Node",
        "The conversations of the character that is selected in the map", "TalksOfSelected");
    readonly ItemList _found = new() { Name = "Found", SizeFlagsVertical = SizeFlags.ExpandFill, AllowReselect = true, CustomMinimumSize = new Vector2(0, 70), Visible = false };
    readonly ItemList _actors = new() { Name = "Actors", SizeFlagsVertical = SizeFlags.ExpandFill, AllowReselect = true, CustomMinimumSize = new Vector2(0, 70) };
    readonly Godot.Button _refresh = ForgeUi.Button(ForgeButtonKind.Icon, "", "Reload", "Look in the open map again", "LookAgain");
    readonly Label _note = ForgeUi.Hint("");

    /// <summary>The characters of the open map with conversations, and the conversations of each.</summary>
    List<(string Gyaml, List<CharacterTalk> Talks)> _characters = [];
    /// <summary>The scene the list was made for, so that it is made again only when another opens.</summary>
    string? _scanned;
    bool _scanning;
    List<(string Flow, string Entry)> _listed = [];

    /// <summary>The controls, for the tab to place.</summary>
    internal VBoxContainer Finder { get; } = new() { Name = "Finder", SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };

    void BuildFinder()
    {
        Finder.AddThemeConstantOverride("separation", ForgeUi.Px(ForgeUi.Gap));
        var conversations = new VBoxContainer { Name = "Conversations", SizeFlagsVertical = SizeFlags.ExpandFill };
        conversations.AddChild(_search);
        var row = new HFlowContainer();
        foreach (var button in new[] { _mine, _character })
        {
            button.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            row.AddChild(button);
        }
        conversations.AddChild(row);
        conversations.AddChild(_found);
        Finder.AddChild(conversations);
        var characters = new VBoxContainer { Name = "Characters", SizeFlagsVertical = SizeFlags.ExpandFill };
        var head = new HBoxContainer();
        head.AddChild(new Label { Text = "In the open map", SizeFlagsHorizontal = SizeFlags.ExpandFill, ClipText = true });
        head.AddChild(_refresh);
        characters.AddChild(head);
        characters.AddChild(_actors);
        Finder.AddChild(characters);
        Finder.AddChild(_note);

        _character.Pressed += () => Find(FindCharacter);
        _refresh.Pressed += () => Find(() => ScanMap(force: true));
        _actors.ItemSelected += at => Find(() => ChooseCharacter((int)at));
        _search.TextSubmitted += _ => Find(Search);
        _mine.Pressed += () => Find(Mine);
        _found.ItemSelected += at => Find(() => OpenFound((int)at));
    }

    /// <summary>As <see cref="Try"/>, for what is said here and not on the page.</summary>
    void Find(Action work)
    {
        try { work(); }
        catch (Exception ex) when (ex is InvalidOperationException or ImportException or IOException) { _note.Text = ex.Message; }
    }

    /// <summary>The box to search in gets the keyboard.</summary>
    internal void FocusSearch()
    {
        _search.GrabFocus();
        _search.SelectAll();
    }

    /// <summary>Called as the tab is shown: the open map's characters are listed when another scene is open.</summary>
    public void Shown() => Find(() => { if (Finder.IsVisibleInTree()) ScanMap(force: false); });

    void FindCharacter()
    {
        var node = EditorInterface.Singleton.GetSelection().GetSelectedNodes().FirstOrDefault(node =>
            MapEditDock.IsActor(node) || node.HasMeta(PrefabPlacer.SourceMeta));
        if (node is null)
        {
            _note.Text = "Select a character in a map's Actors scene.";
            return;
        }
        var dump = Dump();
        var maps = ActorMaps.Open(_project);
        var placement = maps.PrefabSource(node) ?? maps.Placement(node);
        if (placement is null)
        {
            _note.Text = $"{node.Name}: its actor could not be told. Search for its conversation by name.";
            return;
        }
        var talks = CharacterTalks.Find(dump, placement.Gyaml, _sources);
        List(TalkItems(talks));
        _note.Text = talks.Count == 0
            ? $"The game names no conversation for {placement.Gyaml}. Search for one by name."
            : $"Conversations of {placement.Gyaml}. Choose one.";
    }

    static IEnumerable<(string Flow, string Entry, string Text, string Tip)> TalkItems(List<CharacterTalk> talks) =>
        talks.Select(talk =>
        {
            string name = talk.Entry.Length > 0 ? $"{talk.Flow} {talk.Entry}" : talk.Flow;
            // A character often starts one entry in many states of the story; the tooltip names them.
            string[] when = talk.When.Split("; ");
            string first = when.Length > 1 ? $"{when[0]} (and {when.Length - 1} more)" : when[0];
            return (talk.Flow, talk.Entry, $"{name}: {first}", $"{name}: {string.Join('\n', when)}");
        });

    /// <summary>
    /// Finds the actors of the open scene, which a map or its Actors scene, and lists those the game gives a
    /// conversation. Which actor a node stands for is told here; the schedules are read apart from the editor.
    /// </summary>
    void ScanMap(bool force)
    {
        var root = EditorInterface.Singleton.GetEditedSceneRoot();
        string key = root?.SceneFilePath ?? "";
        if (_scanning || (!force && key == _scanned)) return;
        _scanned = key;
        _actors.Clear();
        _characters = [];
        if (root is null)
        {
            _note.Text = "Open a map's scene to list its characters.";
            return;
        }
        var dump = Dump();
        var maps = ActorMaps.Open(_project);
        var named = new SortedDictionary<string, List<string>>(StringComparer.Ordinal);
        var pending = new Stack<Node>();
        pending.Push(root);
        while (pending.TryPop(out var node))
        {
            if (MapEditDock.IsActor(node) || node.HasMeta(PrefabPlacer.SourceMeta))
            {
                if ((maps.PrefabSource(node) ?? maps.Placement(node)) is { } placement)
                {
                    if (!named.TryGetValue(placement.Gyaml, out var nodes)) named.Add(placement.Gyaml, nodes = []);
                    nodes.Add(node.Name);
                }
                continue;
            }
            foreach (var child in node.GetChildren()) pending.Push(child);
        }
        if (named.Count == 0)
        {
            _note.Text = "No actor of the game is in the open scene.";
            return;
        }
        _scanning = true;
        _note.Text = $"Looking for the conversations of {named.Count} kinds of actor in {root.Name}...";
        var sources = _sources;
        var work = Task.Run(() =>
        {
            var rows = CharacterTalks.EventRows(dump);
            return named.Keys.Select(gyaml => (Gyaml: gyaml, Talks: CharacterTalks.Find(dump, gyaml, sources, rows)))
                .Where(item => item.Talks.Count > 0).ToList();
        });
        string map = root.Name;
        work.ContinueWith(done => Callable.From(() => { if (IsInstanceValid(this)) Scanned(done, named, map); }).CallDeferred());
    }

    void Scanned(Task<List<(string Gyaml, List<CharacterTalk> Talks)>> done, SortedDictionary<string, List<string>> named,
        string map)
    {
        _scanning = false;
        if (done.IsFaulted)
        {
            _scanned = null;
            _note.Text = "The characters could not be listed. " + done.Exception?.GetBaseException().Message;
            return;
        }
        _characters = done.Result;
        foreach (var (gyaml, _) in _characters)
        {
            var nodes = named[gyaml];
            _actors.AddItem(nodes.Count > 1 ? $"{gyaml} (x{nodes.Count})" : gyaml);
            _actors.SetItemTooltip(_actors.ItemCount - 1,
                string.Join(", ", nodes.Take(8)) + (nodes.Count > 8 ? $" and {nodes.Count - 8} more" : ""));
        }
        _note.Text = _characters.Count == 0
            ? $"None of the {named.Count} kinds of actor in {map} has a conversation. Search for one by name."
            : $"{_characters.Count} of the {named.Count} kinds of actor in {map} have conversations. Choose one.";
    }

    /// <summary>Lists a character's conversations and opens the first, the one for talking to them.</summary>
    void ChooseCharacter(int at)
    {
        if (at < 0 || at >= _characters.Count) return;
        List(TalkItems(_characters[at].Talks));
        if (_found.ItemCount == 0) return;
        _found.Select(0);
        OpenFound(0);
    }

    void Search()
    {
        Dump();
        string part = _search.Text.Trim();
        if (part.Length == 0)
        {
            _note.Text = "Enter part of a conversation's name. A character's usually has the character's name.";
            return;
        }
        var names = _sources.Select(source => source.Name)
            .Where(name => name.Contains(part, StringComparison.OrdinalIgnoreCase)).ToList();
        List(names.Take(MostFound).Select(name => (name, "", name, name)));
        _note.Text = names.Count == 0 ? $"No conversation has {part} in its name."
            : names.Count > MostFound ? $"The first {MostFound} of {names.Count} conversations. Enter more of the name."
            : names.Count == 1 ? "1 conversation." : $"{names.Count} conversations.";
    }

    void Mine()
    {
        var names = Conversations.Changed(_project);
        List(names.Select(name => (name, "", name, name)));
        _note.Text = names.Count == 0 ? "The project changes no conversation of the game yet." : "The conversations you changed.";
    }

    void List(IEnumerable<(string Flow, string Entry, string Text, string Tip)> items)
    {
        _found.Clear();
        _listed = [];
        foreach (var (flow, entry, text, tip) in items)
        {
            _listed.Add((flow, entry));
            _found.AddItem(text);
            _found.SetItemTooltip(_found.ItemCount - 1, tip);
        }
        _found.Visible = _found.ItemCount > 0;
    }

    void OpenFound(int at)
    {
        if (at < 0 || at >= _listed.Count) return;
        var (flow, entry) = _listed[at];
        OpenGame(flow, entry);
    }

    /// <summary>Marks the conversation shown among those found.</summary>
    void MarkFound()
    {
        string entry = _entries.Selected >= 0 ? _entries.GetItemText(_entries.Selected) : "";
        int at = _flow is null ? -1 : _listed.FindIndex(item => item.Flow == _flow.Name && item.Entry == entry);
        if (at < 0 && _flow is not null) at = _listed.FindIndex(item => item.Flow == _flow.Name);
        if (at < 0) _found.DeselectAll();
        else _found.Select(at);
    }
}
