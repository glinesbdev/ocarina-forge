using Godot;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// The flags the project's mod adds. Which flag shows an actor is set in the Inspector (<see cref="ActorInspector"/>).
/// </summary>
[Tool]
public partial class FlagDock : VBoxContainer
{
    readonly ItemList _flags = new()
    {
        SizeFlagsVertical = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, 120),
    };
    readonly LineEdit _name = new() { PlaceholderText = "Flag name, such as MyMod_MetSaria" };
    readonly OptionButton _kind = new();
    readonly CheckBox _on = new() { Text = "Starts on" };
    readonly SpinBox _number = new()
    {
        MinValue = int.MinValue, MaxValue = int.MaxValue, Step = 1, Prefix = "Starts at", Visible = false,
    };
    readonly LineEdit _note = new() { PlaceholderText = "What it is for (kept in the project only)" };
    readonly Godot.Button _save = ForgeUi.Button(ForgeButtonKind.Primary, "Save flag", "Save", "", "SaveFlag");
    readonly Godot.Button _remove = new() { Text = "Remove flag" };
    readonly Label _status = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart };

    string _project = "";
    List<ProjectFlag> _listed = [];

    public override void _Ready()
    {
        if (GetChildCount() > 0) return;
        Name = "Flags";
        _project = ProjectSettings.GlobalizePath("res://");

        AddChild(new Label { Text = "Project flags" });
        AddChild(new Label
        {
            Text = "A flag your mod adds lasts until the game quits. No save keeps it. To show an actor by one, select "
                + "the actor and set its Condition in the Inspector.",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
        });
        AddChild(_flags);
        AddChild(_name);
        _kind.AddItem("On or off");
        _kind.AddItem("Number");
        _kind.ItemSelected += _ => ShowStart();
        AddChild(_kind);
        AddChild(_on);
        AddChild(_number);
        AddChild(_note);
        var edit = new HBoxContainer();
        edit.AddChild(_save);
        edit.AddChild(_remove);
        var reload = ForgeUi.Button(ForgeButtonKind.Secondary, "Reload", "Reload", "Reads mod/flags.json again.");
        reload.Pressed += Refresh;
        edit.AddChild(reload);
        AddChild(edit);
        _save.Pressed += () => Try(SaveFlag);
        _remove.Pressed += () => Try(RemoveFlag);
        _flags.ItemSelected += at => Choose((int)at);

        AddChild(_status);
        Refresh();
    }

    void Refresh()
    {
        var content = ProjectFlags.Read(_project);
        _listed = content.Flags;
        _flags.Clear();
        foreach (var flag in _listed)
            _flags.AddItem(flag.Number
                ? $"{flag.Name}: number, starts at {flag.Default}"
                : $"{flag.Name}: starts {(flag.Default != 0 ? "on" : "off")}");
        // Saving over entries that could not be read would lose them.
        _save.Disabled = _remove.Disabled = content.Problems.Count > 0;
        if (content.Problems.Count > 0)
            _status.Text = "Correct the file, then press Reload.\n" + string.Join("\n", content.Problems);
    }

    void Choose(int at)
    {
        if (at < 0 || at >= _listed.Count) return;
        var flag = _listed[at];
        _name.Text = flag.Name;
        _kind.Selected = flag.Number ? 1 : 0;
        _on.ButtonPressed = !flag.Number && flag.Default != 0;
        _number.Value = flag.Number ? flag.Default : 0;
        _note.Text = flag.Note;
        ShowStart();
    }

    void ShowStart()
    {
        _on.Visible = _kind.Selected == 0;
        _number.Visible = _kind.Selected == 1;
    }

    void SaveFlag()
    {
        string name = _name.Text.Trim();
        bool number = _kind.Selected == 1;
        // A number typed and not yet entered counts too.
        _number.Apply();
        var flag = new ProjectFlag(name, number, number ? (int)_number.Value : _on.ButtonPressed ? 1 : 0,
            _note.Text.Trim());
        string? taken = null;
        if (ProjectFlags.NameProblem(name) is null && GameHas(name))
            taken = " The game has a flag of that name already, so the export will not add this one.";
        ProjectFlags.Put(_project, flag);
        Refresh();
        _status.Text = $"Saved {name} in mod/{ProjectFlags.FileName}. The next export adds it to the game.{taken}";
        EditorInterface.Singleton.GetResourceFilesystem().Scan();
    }

    void RemoveFlag()
    {
        string name = _name.Text.Trim();
        bool removed = ProjectFlags.Remove(_project, name);
        Refresh();
        _status.Text = removed
            ? $"Removed {name}. Actors it shows keep their condition, and the export warns about them."
            : "Choose one of the project's flags in the list.";
    }

    bool GameHas(string name)
    {
        try
        {
            var dump = OcarinaForge.Import.DumpFolder.Open(ManifestStore.LoadRequest(_project).Dump);
            return ProjectFlags.Game(dump, out _).ContainsKey(OcarinaForge.Import.Murmur3.Hash32(name));
        }
        catch (Exception ex) when (ex is InvalidOperationException or OcarinaForge.Import.ImportException
            or IOException)
        {
            // The export checks the name again.
            return false;
        }
    }

    void Try(Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex)
        {
            _status.Text = ex.Message;
            GD.PushError(ex.ToString());
        }
    }
}
