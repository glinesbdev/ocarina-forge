#nullable enable
using Godot;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace OcarinaForge.Events;

/// <summary>
/// A scene that plays one entry point of a converted event flow: pick the flow, the entry, and a language, then
/// click or press Enter to move through the dialogue. Flags keep their values until the scene closes.
/// </summary>
public partial class EventPlayer : Control, IDialogueView
{
    /// <summary>The flow shown first. A short talk with two answers and a game flag.</summary>
    [Export] public string Flow { get; set; } = "Npc_Kokiri_008_Child";
    [Export] public string Entry { get; set; } = "SwordOnly_Choice";

    LineEdit _flow = null!;
    OptionButton _entries = null!;
    OptionButton _languages = null!;
    Button _play = null!;
    PanelContainer _box = null!;
    Label _speaker = null!;
    RichTextLabel _text = null!;
    VBoxContainer _answers = null!;
    Label _hint = null!;
    RichTextLabel _log = null!;
    ColorRect _shade = null!;
    Tween? _fading;
    DialogueEventHost? _host;
    TaskCompletionSource? _next;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var page = new VBoxContainer();
        page.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect, LayoutPresetMode.Minsize, 16);
        AddChild(page);

        var bar = new HBoxContainer();
        page.AddChild(bar);
        _flow = new LineEdit { Text = Flow, CustomMinimumSize = new Vector2(320, 0), PlaceholderText = "Flow name" };
        _flow.TextChanged += _ => ListEntries();
        _entries = new OptionButton { CustomMinimumSize = new Vector2(320, 0), FitToLongestItem = false };
        _languages = new OptionButton();
        _play = new Button { Text = "Play" };
        _play.Pressed += Play;
        bar.AddChild(_flow);
        bar.AddChild(_entries);
        bar.AddChild(_languages);
        bar.AddChild(_play);

        _log = new RichTextLabel { SizeFlagsVertical = SizeFlags.ExpandFill, ScrollFollowing = true };
        page.AddChild(_log);
        // A fade covers the space above the dialogue box.
        _shade = new ColorRect { Color = Colors.Black, Modulate = Colors.Transparent, MouseFilter = MouseFilterEnum.Ignore };
        _log.AddChild(_shade);
        _shade.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        _box = new PanelContainer { Visible = false, CustomMinimumSize = new Vector2(0, 220) };
        _box.GuiInput += input =>
        {
            if (input is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }) Advance();
        };
        page.AddChild(_box);
        var margin = new MarginContainer { MouseFilter = MouseFilterEnum.Ignore };
        foreach (string side in new[] { "margin_left", "margin_top", "margin_right", "margin_bottom" })
            margin.AddThemeConstantOverride(side, 12);
        _box.AddChild(margin);
        var inside = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        margin.AddChild(inside);
        _speaker = new Label { Modulate = new Color(1, 0.85f, 0.4f) };
        _text = new RichTextLabel
        {
            BbcodeEnabled = true, FitContent = true, SizeFlagsVertical = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        _answers = new VBoxContainer();
        _hint = new Label { Text = "Click or press Enter", HorizontalAlignment = HorizontalAlignment.Right };
        inside.AddChild(_speaker);
        inside.AddChild(_text);
        inside.AddChild(_answers);
        inside.AddChild(_hint);

        foreach (string locale in TranslationServer.GetLoadedLocales().Distinct().OrderBy(item => item, StringComparer.Ordinal))
            _languages.AddItem(locale);
        for (int i = 0; i < _languages.ItemCount; i++)
            if (_languages.GetItemText(i) == "en_US") _languages.Select(i);
        if (_languages.ItemCount == 0) Note("No game text. Use Import event flows in the Ocarina Forge dock.");
        ListEntries();
    }

    public override void _UnhandledInput(InputEvent input)
    {
        if (!input.IsActionPressed("ui_accept")) return;
        Advance();
        GetViewport().SetInputAsHandled();
    }

    public Task ShowPage(string speaker, string bbcode)
    {
        _box.Visible = true;
        _speaker.Text = speaker;
        _text.Text = bbcode;
        _hint.Visible = true;
        _next = new TaskCompletionSource();
        return _next.Task;
    }

    public Task<int> Choose(string[] answers)
    {
        var picked = new TaskCompletionSource<int>();
        _box.Visible = true;
        _hint.Visible = false;
        for (int i = 0; i < answers.Length; i++)
        {
            int index = i;
            var button = new Button { Alignment = HorizontalAlignment.Left };
            var label = new RichTextLabel { BbcodeEnabled = true, FitContent = true, MouseFilter = MouseFilterEnum.Ignore };
            label.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect, LayoutPresetMode.Minsize, 4);
            label.Text = answers[i];
            button.CustomMinimumSize = new Vector2(0, 32);
            button.AddChild(label);
            button.Pressed += () =>
            {
                foreach (var child in _answers.GetChildren()) child.QueueFree();
                picked.TrySetResult(index);
            };
            _answers.AddChild(button);
            if (i == 0) button.CallDeferred(Control.MethodName.GrabFocus);
        }
        return picked.Task;
    }

    public void Close() => _box.Visible = false;

    public async Task Fade(bool cover, bool white, double seconds)
    {
        _fading?.Kill();
        _fading = null;
        _shade.Color = white ? Colors.White : Colors.Black;
        // Uncovering starts from a covered picture.
        _shade.Modulate = cover ? new Color(1, 1, 1, _shade.Modulate.A) : Colors.White;
        float alpha = cover ? 1 : 0;
        if (seconds <= 0)
        {
            _shade.Modulate = new Color(1, 1, 1, alpha);
            return;
        }
        _fading = CreateTween();
        _fading.TweenProperty(_shade, "modulate:a", alpha, seconds);
        // A timer rather than the tween's signal: a later fade stops this tween, and this call must still return.
        await Wait(seconds);
    }

    void Advance()
    {
        var waiting = _next;
        _next = null;
        waiting?.TrySetResult();
    }

    void ListEntries()
    {
        _entries.Clear();
        var flow = Create(_flow.Text.Trim());
        if (flow is not null)
        {
            foreach (string entry in flow.EntryPoints) _entries.AddItem(entry);
            for (int i = 0; i < _entries.ItemCount; i++)
                if (_entries.GetItemText(i) == Entry) _entries.Select(i);
        }
        _play.Disabled = _entries.ItemCount == 0;
    }

    static EventFlow? Create(string name)
    {
        var type = typeof(EventFlow).Assembly.GetType($"OcarinaForge.Events.{name}");
        return type is not null && type.IsSubclassOf(typeof(EventFlow)) ? (EventFlow?)Activator.CreateInstance(type) : null;
    }

    async void Play()
    {
        var flow = Create(_flow.Text.Trim());
        if (flow is null || _entries.Selected < 0) return;
        string entry = _entries.GetItemText(_entries.Selected);
        if (_languages.Selected >= 0) TranslationServer.SetLocale(_languages.GetItemText(_languages.Selected));
        if (_host is null)
        {
            _host = new DialogueEventHost(this, Wait);
            _host.Noted += Note;
        }
        _play.Disabled = true;
        _play.ReleaseFocus();
        Note($"--- {flow.GetType().Name} {entry}");
        try
        {
            var result = await flow.Run(_host, entry);
            Note(result is { } value ? $"--- ended with 0x{value:x8}" : "--- ended");
        }
        catch (Exception ex)
        {
            Note($"--- stopped: {ex.Message}");
            GD.PushError(ex.ToString());
        }
        Close();
        _fading?.Kill();
        _shade.Modulate = Colors.Transparent;
        _play.Disabled = false;
    }

    async Task Wait(double seconds) => await ToSignal(GetTree().CreateTimer(seconds), SceneTreeTimer.SignalName.Timeout);

    void Note(string line) => _log.AddText(line + "\n");
}
