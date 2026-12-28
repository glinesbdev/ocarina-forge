using Godot;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// A box for each of several names (the actors a rule waits for, the list a rule gives a function), with a + that adds one more
/// and a button that takes one away. The names are kept with commas in one hidden box, <see cref="Store"/>, which tells what is typed
/// and finished the way any text box does: who draws the card reads, wires and fills that box, and needs to know no more.
/// </summary>
public partial class NameList : GridContainer
{
    /// <summary>One name's box and its buttons. Where a button is not shown, an empty cell keeps its place, so the boxes are as wide as each other.</summary>
    sealed record Line(LineEdit Box, ForgeButton Remove, Control NoRemove, ForgeButton Add, Control NoAdd)
    {
        public Control[] Cells => [Box, Remove, NoRemove, Add, NoAdd];
    }

    /// <summary>All the names, with commas. Its signals say when one is typed in, finished, or has the focus.</summary>
    public LineEdit Store { get; } = new() { Name = "Store", Visible = false };

    /// <summary>The first name's box, for a row that keeps its other fields beside it.</summary>
    public LineEdit First => _lines[0].Box;

    readonly string _hint, _tip;
    readonly List<Line> _lines = [];
    /// <summary>The boxes are being changed: one that loses the focus by it has nothing to say.</summary>
    bool _drawing;
    readonly Action<LineEdit, Action> _suggest;

    /// <param name="hint">What an empty first box says.</param>
    /// <param name="suggest">Gives a box its list of names, and what to call when one is chosen.</param>
    public NameList(string text, string hint, string tip, Action<LineEdit, Action> suggest)
    {
        (_hint, _tip, _suggest) = (hint, tip, suggest);
        Name = "Names";
        Columns = 3;
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
        AddThemeConstantOverride("h_separation", ForgeUi.Px(4));
        AddThemeConstantOverride("v_separation", ForgeUi.Px(4));
        AddChild(Store);
        Show(text);
    }

    /// <summary>Shows these names, a box for each (and one empty box for none).</summary>
    public void Show(string text)
    {
        Store.Text = text;
        var names = Blocks.NamesOf(text);
        if (names.Count == 0) names.Add("");
        foreach (var line in _lines.ToList()) Remove(line);
        foreach (string name in names) Add(name);
        Buttons();
    }

    void Remove(Line line)
    {
        _drawing = true;
        _lines.Remove(line);
        foreach (var cell in line.Cells)
        {
            RemoveChild(cell);
            cell.QueueFree();
        }
        _drawing = false;
    }

    LineEdit Add(string name)
    {
        var line = new Line(new LineEdit { Text = name, TooltipText = _tip, SizeFlagsHorizontal = SizeFlags.ExpandFill },
            ForgeUi.Button(ForgeButtonKind.Icon, "", "Remove", "Take this name away", "RemoveName"), new Control(),
            ForgeUi.Button(ForgeButtonKind.Icon, "", "Add", "Add one more name", "AddName"), new Control());
        foreach (var cell in line.Cells) AddChild(cell);
        _lines.Add(line);
        _suggest(line.Box, Finish);
        line.Box.TextChanged += _ => { Take(); Store.EmitSignal(LineEdit.SignalName.TextChanged, Store.Text); };
        line.Box.TextSubmitted += _ => Finish();
        line.Box.FocusExited += Finish;
        line.Box.FocusEntered += () => Store.EmitSignal(Control.SignalName.FocusEntered);
        line.Remove.Pressed += () =>
        {
            Remove(line);
            Buttons();
            Finish();
        };
        line.Add.Pressed += () =>
        {
            var made = Add("");
            Buttons();
            if (made.IsInsideTree()) made.GrabFocus();
        };
        return line.Box;
    }

    /// <summary>One name has nothing to take away, and the + stands beside the last.</summary>
    void Buttons()
    {
        for (int k = 0; k < _lines.Count; k++)
        {
            var line = _lines[k];
            line.Box.PlaceholderText = k == 0 ? _hint : "one more";
            line.NoRemove.Visible = !(line.Remove.Visible = _lines.Count > 1);
            line.NoAdd.Visible = !(line.Add.Visible = k == _lines.Count - 1 && _lines.Count < Blocks.MostNames);
        }
    }

    void Take() => Store.Text = Blocks.Joined(_lines.SelectMany(line => Blocks.NamesOf(line.Box.Text)));

    void Finish()
    {
        // (a box taken away with its card still loses the focus)
        if (_drawing || !IsInsideTree() || IsQueuedForDeletion()) return;
        Take();
        // (several pasted into one box get a box each)
        if (_lines.Any(line => line.Box.Text.Contains(','))) Show(Store.Text);
        Store.EmitSignal(LineEdit.SignalName.TextSubmitted, Store.Text);
    }
}
