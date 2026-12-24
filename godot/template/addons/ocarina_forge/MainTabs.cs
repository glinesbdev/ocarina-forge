using Godot;

namespace OcarinaForge.Generated;

/// <summary>
/// Keeps the editor's top row in the window. Each tab of Forge's takes a place there, and a row wider than the window pushes the
/// docks on the right out of it. When it does not fit, Forge's own tabs show their pictures only, with the name as their tip.
/// </summary>
sealed class MainTabs
{
    static readonly string[] Ours = ["Dialog", "Scripts", "Character", "Cutscenes"];

    /// <summary>The room there has to be before the names come back, so that they do not come and go at one width.</summary>
    const float Spare = 24;

    readonly Control _bar, _row;
    readonly Window _window;
    bool _waiting;

    MainTabs(Control bar, Control row, Window window) => (_bar, _row, _window) = (bar, row, window);

    /// <summary>Null when this Godot has no such row.</summary>
    public static MainTabs? Start()
    {
        var root = EditorInterface.Singleton.GetBaseControl();
        if (root.FindChild("EditorMainScreenButtons", true, false) is not Control buttons || buttons.GetParent() is not Control bar) return null;
        var tabs = new MainTabs(bar, buttons, root.GetWindow());
        bar.MinimumSizeChanged += tabs.Later;
        tabs._window.SizeChanged += tabs.Later;
        tabs.Later();
        return tabs;
    }

    public void Stop()
    {
        if (GodotObject.IsInstanceValid(_bar)) _bar.MinimumSizeChanged -= Later;
        if (GodotObject.IsInstanceValid(_window)) _window.SizeChanged -= Later;
        if (GodotObject.IsInstanceValid(_row)) foreach (var button in Buttons()) button.ClipText = false;
    }

    void Later()
    {
        if (_waiting) return;
        _waiting = true;
        Callable.From(Fit).CallDeferred();
    }

    IEnumerable<Button> Buttons() => _row.GetChildren().OfType<Button>().Where(button => Ours.Contains(button.Text));

    void Fit()
    {
        _waiting = false;
        if (!GodotObject.IsInstanceValid(_row) || !_row.IsInsideTree()) return;
        var buttons = Buttons().ToList();
        // (the text stays, unseen: the editor finds a tab by it)
        float hidden = buttons.Where(button => button.ClipText && button.Visible).Sum(button =>
            button.GetThemeFont("font").GetStringSize(button.Text, fontSize: button.GetThemeFontSize("font_size")).X);
        float needs = _bar.GetCombinedMinimumSize().X + hidden;
        bool clip = needs + (hidden > 0 ? Spare : 0) > _window.Size.X;
        foreach (var button in buttons)
        {
            if (button.ClipText != clip) button.ClipText = clip;
            if (button.TooltipText.Length == 0) button.TooltipText = button.Text;
        }
    }
}
