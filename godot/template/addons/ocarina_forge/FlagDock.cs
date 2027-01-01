using Godot;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// The flags the project's mod adds. Which flag shows an actor is set in the Inspector (<see cref="ActorInspector"/>).
/// </summary>
[Tool]
public partial class FlagDock : VBoxContainer, IModFileUser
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
    readonly CheckBox _kept = new()
    {
        Name = "Kept", Text = "Kept in the save",
        TooltipText = "Each save slot keeps its value, and gives it back as play begins after that save loads. A script Forge writes "
            + "does this, so the game asks the player to let the mod keep data. Needs Longshot v4.3.0.",
    };
    readonly CheckBox _resets = new()
    {
        Name = "Resets", Text = "Resets on load",
        TooltipText = "Each time a save loads it starts again as it says above, also when the game was not quit in between. A script Forge writes "
            + "does this.",
    };
    readonly LineEdit _note = new() { PlaceholderText = "What it is for (kept in the project only)" };
    readonly Godot.Button _save = ForgeUi.Button(ForgeButtonKind.Primary, "Save flag", "Save", "", "SaveFlag");
    readonly Godot.Button _remove = new() { Text = "Remove flag" };
    readonly Label _status = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart };

    string _project = "";
    List<ProjectFlag> _listed = [];
    /// <summary>The flag chosen in the list, as the fields were filled with it.</summary>
    ProjectFlag? _chosen;

    public override void _Ready()
    {
        if (GetChildCount() > 0) return;
        Name = "Flags";
        _project = ProjectSettings.GlobalizePath("res://");

        AddChild(new Label { Text = "Project flags" });
        AddChild(new Label
        {
            Text = "A flag your mod adds lasts until the game quits, unless it is kept in the save or resets on load. To show an actor by one, "
                + "select the actor and set its Condition in the Inspector.",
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
        AddChild(_kept);
        AddChild(_resets);
        // (one or neither, never both)
        _kept.Toggled += on => { if (on) _resets.ButtonPressed = false; };
        _resets.Toggled += on => { if (on) _kept.ButtonPressed = false; };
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
        AddToGroup(ModFileWatch.Group);
        Refresh();
    }

    /// <summary>The flags' file was changed, here or by something else. Fields with nothing typed in them follow it.</summary>
    void IModFileUser.ModFileChanged(string path)
    {
        if (path != $"res://{ModOverlay.Folder}/{ProjectFlags.FileName}") return;
        bool untouched = _chosen is not null && Shown() == _chosen;
        Refresh();
        if (untouched && _listed.FindIndex(flag => flag.Name == _chosen!.Name) is >= 0 and var at) Choose(at);
    }

    /// <summary>The chosen flag and what its fields say, saved or not, for the dock that a Build puts in this one's place (<see cref="Hold"/>).</summary>
    public string[] Held()
    {
        _number.Apply();
        var flag = Shown();
        return [_chosen?.Name ?? "", flag.Name, flag.Number ? "1" : "0", $"{flag.Default}", _note.Text, flag.Kept ? "1" : "0", flag.Resets ? "1" : "0"];
    }

    /// <summary>Has them again.</summary>
    public void Hold(string[] held)
    {
        if (held is not [var chosen, var name, var number, var start, var note, var kept, .. var more]) return;
        if (_listed.FindIndex(flag => flag.Name == chosen) is >= 0 and var at)
        {
            _flags.Select(at);
            Choose(at);
        }
        int value = int.TryParse(start, out int read) ? read : 0;
        (_name.Text, _kind.Selected, _note.Text, _kept.ButtonPressed) = (name, number == "1" ? 1 : 0, note, kept == "1");
        if (number == "1") _number.Value = value;
        else _on.ButtonPressed = value != 0;
        _resets.ButtonPressed = more is ["1"];
        ShowStart();
    }

    /// <summary>The flag as the fields say it.</summary>
    ProjectFlag Shown()
    {
        bool number = _kind.Selected == 1;
        return new ProjectFlag(_name.Text.Trim(), number, number ? (int)_number.Value : _on.ButtonPressed ? 1 : 0, _note.Text.Trim(), _kept.ButtonPressed, _resets.ButtonPressed);
    }

    /// <summary>Reads the file again.</summary>
    public void Refresh()
    {
        var content = ProjectFlags.Read(_project);
        _listed = content.Flags;
        _flags.Clear();
        foreach (var flag in _listed)
            _flags.AddItem((flag.Number
                ? $"{flag.Name}: number, starts at {flag.Default}"
                : $"{flag.Name}: starts {(flag.Default != 0 ? "on" : "off")}") + (flag.Kept ? ", kept in the save" : flag.Resets ? ", resets on load" : ""));
        // Saving over entries that could not be read would lose them.
        _save.Disabled = _remove.Disabled = content.Problems.Count > 0;
        if (content.Problems.Count > 0)
            _status.Text = "Correct the file, then press Reload.\n" + string.Join("\n", content.Problems);
    }

    void Choose(int at)
    {
        if (at < 0 || at >= _listed.Count) return;
        var flag = _chosen = _listed[at];
        _name.Text = flag.Name;
        _kind.Selected = flag.Number ? 1 : 0;
        _on.ButtonPressed = !flag.Number && flag.Default != 0;
        _number.Value = flag.Number ? flag.Default : 0;
        _note.Text = flag.Note;
        _kept.ButtonPressed = flag.Kept;
        _resets.ButtonPressed = flag.Resets;
        ShowStart();
    }

    void ShowStart()
    {
        _on.Visible = _kind.Selected == 0;
        _number.Visible = _kind.Selected == 1;
    }

    void SaveFlag()
    {
        // A number typed and not yet entered counts too.
        _number.Apply();
        var flag = Shown();
        string name = flag.Name;
        string? taken = null;
        if (ProjectFlags.NameProblem(name) is null && GameHas(name))
            taken = " The game has a flag of that name already, so the export will not add this one.";
        // The flag was changed outside while its fields were typed in: they win, and the other is kept.
        if (_chosen?.Name == name && ProjectFlags.Read(_project).Flags.FirstOrDefault(held => held.Name == name) is { } held && held != _chosen && held != flag)
        {
            string file = ProjectFlags.File(_project);
            ModFileWatch.Tell($"{name} was changed outside this dock while you typed. What you typed was kept, and the other is in {OpenCopy.Keep(_project, file, File.ReadAllBytes(file))}.");
        }
        ProjectFlags.Put(_project, flag);
        _chosen = flag;
        Refresh();
        _status.Text = $"Saved {name} in mod/{ProjectFlags.FileName}. The next export adds it to the game.{taken}"
            + ((flag.Kept || flag.Resets) && KeptFlags.ChangedByHand(_project)
                ? $" {ModOverlay.Folder}/src/{KeptFlags.Generated} was changed by hand, so it was left as it is and does not see to this flag. Delete it and save the flag again to have it written anew." : "");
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
