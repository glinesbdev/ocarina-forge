using Godot;

namespace OcarinaForge.Generated;

/// <summary>
/// The Game Library dock, beside FileSystem: what the game has, to open, add and place. FileSystem is the mod. Its
/// sections are the maps (<see cref="MapOpenDock"/> and <see cref="MapAddDock"/>), the actors
/// (<see cref="AssetLibraryDock"/>), the buildings (<see cref="PrefabDock"/>), the sounds (<see cref="SoundLibraryDock"/>)
/// and the effects (<see cref="EffectLibraryDock"/>), under one search box. A section reads the dump only when it is first
/// shown, so the editor's start never does.
/// </summary>
[Tool]
public partial class GameLibraryDock : VBoxContainer
{
    LineEdit? _search;
    TabContainer? _sections;

    public MapOpenDock? Maps { get; private set; }
    public MapAddDock? Add { get; private set; }
    AssetLibraryDock? _actors;
    PrefabDock? _buildings;
    SoundLibraryDock? _sounds;
    EffectLibraryDock? _effects;

    /// <summary>The dock with its controls. Not in a constructor, which a rebuild of the scripts runs again on this one.</summary>
    public static GameLibraryDock Make(EditorUndoRedoManager undo, ProjectImport import)
    {
        var dock = new GameLibraryDock { Name = "GameLibrary" };
        dock.Build(undo, import);
        return dock;
    }

    void Build(EditorUndoRedoManager undo, ProjectImport import)
    {
        _search = new LineEdit { Name = "Search", ClearButtonEnabled = true };
        _search.TextChanged += _ => Find();
        AddChild(_search);
        _sections = new TabContainer { Name = "Sections", SizeFlagsVertical = SizeFlags.ExpandFill };
        AddChild(_sections);

        var maps = new VBoxContainer { Name = "Maps" };
        maps.AddChild(Maps = new MapOpenDock { Name = "OpenMap", SizeFlagsVertical = SizeFlags.ExpandFill });
        maps.AddChild(Add = new MapAddDock { Name = "AddMaps", Maps = Maps, Import = import });
        _actors = new AssetLibraryDock { UndoRedo = undo };
        _actors.Props.UndoRedo = undo;
        _buildings = new PrefabDock { UndoRedo = undo };
        _sounds = new SoundLibraryDock { Name = "Sounds", UndoRedo = undo };
        _effects = EffectLibraryDock.Make(undo);
        foreach (var page in new Control[] { maps, _actors, _buildings, _sounds, _effects }) _sections.AddChild(DockScroll.Around(page));
        _sections.TabChanged += _ => ShowSection();
    }

    public override void _Ready() => ShowSection();

    /// <summary>Shows a building saved in the project, by its file on disk.</summary>
    public void ShowRecipe(string file)
    {
        if (_sections is null || _search is null) return;
        _search.Text = "";
        _sections.CurrentTab = 2;
        ShowSection();
        _buildings!.ChooseNamed(System.IO.Path.GetFileName(file));
    }

    /// <summary>The section, what is searched for and what is chosen in each, for the dock that a Build puts in this one's place (<see cref="Hold"/>).</summary>
    public string[] Held() => _search is null || _sections is null ? [] : [$"{_sections.CurrentTab}", _search.Text, Maps?.Held ?? "", _actors?.Held ?? "", _buildings?.Held ?? "", _sounds?.Held ?? ""];

    /// <summary>Has all of it again. What a section did not read yet is chosen once it is read.</summary>
    public void Hold(string[] held)
    {
        if (_search is null || _sections is null || held is not [var section, var search, var map, var actor, var building, var sound]) return;
        _search.Text = search;
        (Maps!.Held, _actors!.Held, _buildings!.Held, _sounds!.Held) = (map, actor, building, sound);
        _sections.CurrentTab = int.TryParse(section, out int tab) ? Math.Clamp(tab, 0, _sections.GetTabCount() - 1) : 0;
        ShowSection();
    }

    void ShowSection()
    {
        if (_search is null || !IsInsideTree()) return;
        (_search.PlaceholderText, Action? shown) = _sections?.CurrentTab switch
        {
            1 => ("Filter actors, such as npc shop", _actors!.ShowPage),
            2 => ("Filter buildings, such as house", _buildings!.ShowPage),
            3 => ("Filter music and sounds, such as kokiri", _sounds!.ShowPage),
            4 => ("Filter effects, such as mist", _effects!.ShowPage),
            _ => ("Filter maps", (Action)Add!.ShowPage),
        };
        // What was typed before goes for this section too.
        Find();
        shown();
    }

    void Find()
    {
        if (_search is null) return;
        switch (_sections?.CurrentTab)
        {
            case 1: _actors?.Find(_search.Text); break;
            case 2: _buildings?.Find(_search.Text); break;
            case 3: _sounds?.Find(_search.Text); break;
            case 4: _effects?.Find(_search.Text); break;
            default: Maps?.Find(_search.Text); Add?.Find(_search.Text); break;
        }
    }

    public override void _Notification(int what)
    {
        if (_search is not null && (what == NotificationThemeChanged || what == NotificationEnterTree))
            _search.RightIcon = ForgeUi.Icon("Search");
    }
}
