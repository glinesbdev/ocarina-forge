using Godot;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>Asks what a new screen is and what it is called, makes its scene in <c>ui/</c> and opens it in the 2D view.</summary>
[Tool]
internal partial class NewScreenDialog : ConfirmationDialog
{
    readonly LineEdit _name = new() { Name = "ScreenName", PlaceholderText = "Rupee Counter" };
    readonly OptionButton _kind = new() { Name = "Kind" };
    readonly OptionButton _starts = new() { Name = "StartsFrom", TooltipText = $"What its scene has in it at first. Those after the first look like the game's own, by the theme {GameLook.File}." };
    readonly Label _about = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart };
    readonly Label _problem = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart };

    static string Project => ProjectSettings.GlobalizePath("res://");

    public static void Ask()
    {
        var dialog = new NewScreenDialog();
        EditorInterface.Singleton.GetBaseControl().AddChild(dialog);
        dialog.PopupCentered(new Vector2I(ForgeUi.Px(420), 0));
    }

    public override void _Ready()
    {
        if (_name.GetParent() is not null) return;
        Name = "NewScreen";
        Title = "New screen";
        OkButtonText = "Create";
        var body = new VBoxContainer();
        body.AddThemeConstantOverride("separation", ForgeUi.Px(ForgeUi.Gap));
        body.AddChild(new Label { Text = $"Name (in {OwnScreens.Folder})" });
        body.AddChild(_name);
        body.AddChild(new Label { Text = "What it is" });
        foreach (var kind in OwnScreens.Kinds) _kind.AddItem(kind.Words);
        body.AddChild(_kind);
        body.AddChild(new Label { Text = "Starts as" });
        body.AddChild(_starts);
        body.AddChild(_about);
        _problem.Modulate = ForgeUi.ErrorColor;
        body.AddChild(_problem);
        AddChild(body);
        RegisterTextEnter(_name);
        _kind.ItemSelected += _ => Fill();
        _starts.ItemSelected += _ => Say();
        _name.TextChanged += Check;
        Confirmed += Make;
        VisibilityChanged += Closed;
        Fill();
        Check("");
        _name.GrabFocus();
    }

    string Kind => OwnScreens.Kinds[Math.Max(_kind.Selected, 0)].Kind;

    /// <summary>What of the game's own the new screen looks like, or null for the simple one of its kind.</summary>
    ScreenTemplates.Template? Template => _starts.Selected > 0 ? ScreenTemplates.All.Where(template => template.Kind == Kind).ElementAtOrDefault(_starts.Selected - 1) : null;

    void Fill()
    {
        _starts.Clear();
        _starts.AddItem("A simple one, in the look of your own");
        foreach (var template in ScreenTemplates.All.Where(template => template.Kind == Kind)) _starts.AddItem($"The game's: {char.ToLowerInvariant(template.Words[0])}{template.Words[1..]}");
        Say();
    }

    void Say() => _about.Text = $"{OwnScreens.Kinds[Math.Max(_kind.Selected, 0)].Note} {Template?.Note ?? ScreenExamples.About(Kind)}";

    void Check(string _)
    {
        string name = _name.Text.Trim();
        _problem.Text = name.Length == 0 ? "Give it a name."
            : !OwnScreens.IsName(name) ? $"\"{name}\" cannot be its name: {OwnScreens.NameRule}."
            // (Windows has one file for two names that differ in capitals)
            : OwnScreens.Scenes(Project).Any(scene => scene.Equals(OwnScreens.SceneOf(name), StringComparison.OrdinalIgnoreCase)) ? $"{OwnScreens.SceneOf(name)} is already there." : "";
        GetOkButton().Disabled = _problem.Text.Length > 0;
    }

    void Make()
    {
        string path;
        try { path = ScreenExamples.Make(Kind, _name.Text.Trim(), Template); }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            EditorInterface.Singleton.GetEditorToaster().PushToast(ex.Message, EditorToaster.Severity.Error);
            return;
        }
        ScreenReader.Saved(path);
        // (its folder may be new, so Godot has to look for it)
        EditorInterface.Singleton.GetResourceFilesystem().Scan();
        EditorInterface.Singleton.OpenSceneFromPath(path);
        EditorInterface.Singleton.SetMainScreenEditor("2D");
    }

    void Closed()
    {
        if (!Visible) QueueFree();
    }
}
