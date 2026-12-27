using Godot;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>Asks for a new quest's title, makes it in <c>mod/quests</c> and shows it in the Inspector.</summary>
[Tool]
internal partial class NewQuestDialog : ConfirmationDialog
{
    readonly LineEdit _title = new() { Name = "QuestTitle", PlaceholderText = "The Lost Hat" };
    readonly Label _about = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart };

    static string Project => ProjectSettings.GlobalizePath("res://");

    public static void Ask()
    {
        var dialog = new NewQuestDialog();
        EditorInterface.Singleton.GetBaseControl().AddChild(dialog);
        dialog.PopupCentered(new Vector2I(ForgeUi.Px(420), 0));
    }

    public override void _Ready()
    {
        if (_title.GetParent() is not null) return;
        Name = "NewQuest";
        Title = "New quest";
        OkButtonText = "Create";
        var body = new VBoxContainer();
        body.AddThemeConstantOverride("separation", ForgeUi.Px(ForgeUi.Gap));
        body.AddChild(new Label { Text = "Its title in the game's quest log" });
        body.AddChild(_title);
        body.AddChild(_about);
        AddChild(body);
        RegisterTextEnter(_title);
        _title.TextChanged += Check;
        Confirmed += Make;
        VisibilityChanged += Closed;
        Check("");
        _title.GrabFocus();
    }

    void Check(string text)
    {
        bool empty = text.Trim().Length == 0;
        _about.Text = empty ? "Give it a title." : $"It is the file {OwnQuests.Shown(OwnQuests.NewId(Project, text))}.";
        GetOkButton().Disabled = empty;
    }

    void Make()
    {
        string path;
        try { path = "res://" + OwnQuests.Shown(OwnQuests.Create(Project, _title.Text)); }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            EditorInterface.Singleton.GetEditorToaster().PushToast(ex.Message, EditorToaster.Severity.Error);
            return;
        }
        var files = EditorInterface.Singleton.GetResourceFilesystem();
        // (a folder that is new is found by ModFileWatch)
        if (files.GetFilesystemPath(path.GetBaseDir()) is not null)
        {
            files.UpdateFile(path);
            EditorInterface.Singleton.SelectFile(path);
        }
        EditorInterface.Singleton.EditResource(ResourceLoader.Load(path));
    }

    void Closed()
    {
        if (!Visible) QueueFree();
    }
}
