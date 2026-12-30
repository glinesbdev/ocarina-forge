using Godot;
using OcarinaForge.Import;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// The Game Library's page of the game's music and long sounds: to listen to, to see where each is played, and to put one of
/// the author's in its place (<see cref="OwnMusic"/>). What is heard is made of the game files as it is asked for.
/// </summary>
[Tool]
public partial class SoundLibraryDock : VBoxContainer, IModFileUser
{
    /// <summary>The most that a search shows. A list of thousands takes the editor a while.</summary>
    const int Most = 300;

    public EditorUndoRedoManager? UndoRedo { get; set; }

    Tree? _list;
    Label? _note;
    SoundPanel? _panel;
    IReadOnlyList<LibrarySound> _all = [];
    Dictionary<string, string> _own = [];
    string _search = "", _again = "";
    bool _asked;

    public override void _EnterTree() => AddToGroup(ModFileWatch.Group);

    public override void _Ready()
    {
        if (GetChildCount() > 0) return;
        _list = new Tree
        {
            Name = "List", HideRoot = true, SizeFlagsVertical = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, 160), Columns = 2,
            TooltipText = "The game's music and its long sounds. Double-click one to listen to it, and again to stop.",
        };
        _list.SetColumnExpandRatio(0, 3);
        _list.ItemSelected += Choose;
        _list.ItemActivated += Listen;
        _list.ItemCollapsed += Unfold;
        AddChild(_list);
        _note = ForgeUi.Hint("");
        _note.CustomMinimumSize = new Vector2(200, 0);
        AddChild(_note);
    }

    /// <summary>The page is shown: the game's sounds are read the first time, away from the editor's thread.</summary>
    public void ShowPage()
    {
        if (_asked || _note is null) return;
        if (ModFilePanel.Dump(ProjectSettings.GlobalizePath("res://")) is not { } dump)
        {
            _note.Text = "The game dump cannot be read, so its sounds are not shown.";
            return;
        }
        _asked = true;
        _note.Text = "The game's sounds are being read...";
        Task.Run(() =>
        {
            try
            {
                // (what a row of the page asks about, with it)
                GameStreams.Archives(dump);
                return (Sounds: SoundLibrary.Of(dump), Problem: "");
            }
            catch (Exception ex) { return (Sounds: [], Problem: $"The game's sounds cannot be read: {ex.Message}"); }
        }).ContinueWith(task => Callable.From(() =>
        {
            if (!IsInstanceValid(this)) return;
            _all = task.Result.Sounds;
            Fill();
            if (task.Result.Problem.Length > 0) _note!.Text = task.Result.Problem;
        }).CallDeferred());
    }

    /// <summary>Lists only what has every word, in its name or among the places it is played in.</summary>
    public void Find(string search)
    {
        if (search == _search) return;
        _search = search;
        if (_all.Count > 0) Fill();
    }

    /// <summary>The chosen sound, kept over a Build (<see cref="GameLibraryDock.Hold"/>).</summary>
    public string Held
    {
        get => _panel?.Sound?.Name ?? _again;
        set => _again = value;
    }

    /// <summary>A sound was put in the place of another, or an undo took it out.</summary>
    public void ModFileChanged(string path)
    {
        if (!path.EndsWith(OwnMusic.Shown, StringComparison.Ordinal) || _all.Count == 0) return;
        ReadOwn();
        _list!.SetColumnExpand(1, _own.Count > 0);
        foreach (var item in Items(_list.GetRoot())) Mark(item);
    }

    void ReadOwn()
    {
        try { _own = OwnMusic.Choices(ProjectSettings.GlobalizePath("res://")).ToDictionary(pair => pair.Key, pair => pair.Value.GetFile(), StringComparer.Ordinal); }
        catch (InvalidOperationException) { _own = []; }
    }

    void Fill()
    {
        if (_list is null || _note is null) return;
        string chosen = Held;
        ReadOwn();
        // (the names need the width)
        _list.SetColumnExpand(1, _own.Count > 0);
        _list.Clear();
        var root = _list.CreateItem();
        var words = _search.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var found = words.Length == 0 ? _all : _all.Where(sound => sound.Has(words)).ToList();
        int room = Most;
        // The groups are in the list's order, the music first.
        foreach (var group in found.GroupBy(sound => sound.Group))
        {
            int count = group.Count();
            var branch = _list.CreateItem(root);
            branch.SetText(0, $"{group.Key} ({count})");
            branch.SetSelectable(0, false);
            branch.SetSelectable(1, false);
            branch.SetMetadata(1, group.Key);
            if (words.Length == 0 && group.Key != SoundLibrary.Music)
            {
                // Filled when it is opened (Unfold).
                _list.CreateItem(branch);
                branch.Collapsed = true;
                continue;
            }
            foreach (var sound in group.Take(words.Length == 0 ? count : room)) Add(branch, sound);
            room = Math.Max(0, room - count);
        }
        _note.Text = _all.Count == 0 ? "Your game files have no sounds that Forge knows."
            : found.Count == 0 ? "No music or sound has this in its name or its places. Voices are not listed."
            : words.Length > 0 && found.Count > Most ? $"{Most} of {found.Count} are shown. Type more to see the others." : "";
        _note.Visible = _note.Text.Length > 0;
        if (chosen.Length == 0) return;
        _again = "";
        if (Items(root).FirstOrDefault(item => item.GetMetadata(0).AsString() == chosen) is { } same) same.Select(0);
        else if (_all.FirstOrDefault(sound => sound.Name == chosen) is { } hidden) Show(hidden);
    }

    void Unfold(TreeItem branch)
    {
        if (branch.Collapsed || branch.GetMetadata(1).VariantType != Variant.Type.String || branch.GetFirstChild() is not { } first
            || first.GetMetadata(0).VariantType == Variant.Type.String) return;
        first.Free();
        string group = branch.GetMetadata(1).AsString();
        foreach (var sound in _all.Where(sound => sound.Group == group)) Add(branch, sound);
    }

    void Add(TreeItem branch, LibrarySound sound)
    {
        var item = Line(branch, sound.Name, sound.Words, sound.Parts, sound.Name + (sound.Where.Length > 0 ? $"\n{sound.Where}" : ""));
        if (sound.Parts.Count < 2) return;
        foreach (var part in sound.Parts) Line(item, sound.Name, part.Words, [part], part.Stream);
        item.Collapsed = true;
    }

    TreeItem Line(TreeItem under, string name, string words, IReadOnlyList<MusicSound> parts, string tip)
    {
        var item = _list!.CreateItem(under);
        item.SetText(0, words);
        item.SetIcon(0, ForgeUi.Icon("AudioStreamPlayer"));
        item.SetTooltipText(0, tip);
        item.SetMetadata(0, name);
        item.SetMetadata(1, parts.Select(part => part.Stream).ToArray());
        item.SetSelectable(1, false);
        Mark(item);
        return item;
    }

    /// <summary>Beside each, the author's sound that is heard in its place.</summary>
    void Mark(TreeItem item)
    {
        if (item.GetMetadata(1).VariantType != Variant.Type.PackedStringArray) return;
        var own = item.GetMetadata(1).AsStringArray().Select(stream => _own.GetValueOrDefault(stream)).OfType<string>().Distinct().ToList();
        item.SetText(1, own.Count switch { 0 => "", 1 => own[0], _ => $"{own.Count} of yours" });
        item.SetTooltipText(1, own.Count == 0 ? "" : $"Yours in its place: {string.Join(", ", own)}");
    }

    static IEnumerable<TreeItem> Items(TreeItem? under) => under is null ? [] : under.GetChildren().SelectMany(item => Items(item).Prepend(item));

    void Choose()
    {
        if (_list!.GetSelected()?.GetMetadata(0).AsString() is { } name && _all.FirstOrDefault(sound => sound.Name == name) is { } sound) Show(sound);
    }

    void Show(LibrarySound sound)
    {
        if (_panel?.Sound == sound) return;
        if (_panel is not null)
        {
            RemoveChild(_panel);
            _panel.QueueFree();
        }
        AddChild(_panel = new SoundPanel { Name = "Sound", UndoRedo = UndoRedo, Sound = sound });
    }

    /// <summary>Plays the chosen piece or the part of it, or stops it.</summary>
    void Listen()
    {
        if (_list!.GetSelected() is not { } item || item.GetMetadata(1).VariantType != Variant.Type.PackedStringArray) return;
        string[] streams = item.GetMetadata(1).AsStringArray();
        var parts = _all.FirstOrDefault(sound => sound.Name == item.GetMetadata(0).AsString())?.Parts ?? [];
        MusicListener.Toggle(streams, [.. streams.Select(stream => parts.FirstOrDefault(part => part.Stream == stream)?.Until ?? 0)]);
    }
}

/// <summary>What there is to know of the chosen sound, and the author's own in its place.</summary>
[Tool]
internal partial class SoundPanel : FieldsPanel, IModFileUser
{
    public LibrarySound? Sound { get; set; }

    SoundSettings? _settings;

    protected override FieldSettings Settings => _settings ??= new SoundSettings();
    protected override string About => "This sound";

    public override void _EnterTree()
    {
        AddToGroup(ModFileWatch.Group);
        AddToGroup(GameMusicNames.Group);
        base._EnterTree();
    }

    public void ModFileChanged(string path)
    {
        if (path.EndsWith(OwnMusic.Shown, StringComparison.Ordinal)) Later();
    }

    protected override void Open()
    {
        ((SoundSettings)Settings).Sound = Sound;
        Settings.Read();
    }
}

/// <summary>The rows of a sound of the Game Library.</summary>
[Tool]
public partial class SoundSettings : MusicSettings
{
    internal LibrarySound? Sound { get; set; }

    internal override bool Read() => Sound is not null && base.Read();

    private protected override IEnumerable<InspectorField> Rows()
    {
        var sound = Sound!;
        string section = sound.Words;
        if (Dump is null) return [Note(section, "dump", "The game dump cannot be read.", warning: true)];
        if (GameMusicNames.Of(Dump, out string problem) is not { } music)
            return [Note(section, "wait", problem.Length > 0 ? problem : "The game's music is being read...", warning: problem.Length > 0)];
        var fields = new List<InspectorField>
        {
            Note(section, "where", (sound.Where.Length > 0 ? $"{sound.Where}." : "Forge does not know where the game plays it.")
                + (sound.Parts.Count > 1 ? $" It has {sound.Parts.Count} parts." : ""))
                with { Tip = sound.Name, Beside = sound.Parts.Count > 1 ? () => ListenButton.Of(sound.Words, sound.Parts) : null },
        };
        AddRefused(fields, section);
        var own = OwnMusic.Choices(Project);
        // Yours is heard in all of the places above, and in those of a part that other pieces have too.
        foreach (var part in sound.Parts)
        {
            var places = music.Where(part.Stream);
            fields.AddRange(Rows(section, part.Stream, sound.Parts.Count > 1 ? part.Words : "Your own in its place", part, SoundLibrary.HeardIn(places) == sound.Where ? "" : places.Say(), music, own));
        }
        return fields;
    }
}
