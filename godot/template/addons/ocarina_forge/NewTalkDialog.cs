using Godot;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>Asks for a new conversation's name, makes it in <c>mod/talks</c> and opens it in the Dialog tab.</summary>
[Tool]
internal partial class NewTalkDialog : ConfirmationDialog
{
    readonly LineEdit _name = new() { Name = "TalkName", PlaceholderText = "lost sword" };
    readonly Label _about = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart };

    static string Project => ProjectSettings.GlobalizePath("res://");

    public static void Ask()
    {
        var dialog = new NewTalkDialog();
        EditorInterface.Singleton.GetBaseControl().AddChild(dialog);
        dialog.PopupCentered(new Vector2I(ForgeUi.Px(420), 0));
    }

    public override void _Ready()
    {
        if (_name.GetParent() is not null) return;
        Name = "NewConversation";
        Title = "New conversation";
        OkButtonText = "Create";
        var body = new VBoxContainer();
        body.AddThemeConstantOverride("separation", ForgeUi.Px(ForgeUi.Gap));
        body.AddChild(new Label { Text = "What it is about" });
        body.AddChild(_name);
        body.AddChild(_about);
        AddChild(body);
        RegisterTextEnter(_name);
        _name.TextChanged += Check;
        Confirmed += Make;
        VisibilityChanged += Closed;
        Check("");
        _name.GrabFocus();
    }

    void Check(string text)
    {
        bool empty = !text.Any(char.IsAsciiLetterOrDigit);
        _about.Text = empty ? "Give it a name of letters and digits." : $"It is the file {OwnTalks.Shown(OwnTalks.NewId(Project, text))}.";
        GetOkButton().Disabled = empty;
    }

    void Make()
    {
        string id = OwnTalks.NewId(Project, _name.Text), path = "res://" + OwnTalks.Shown(id);
        try { OwnTalks.Save(Project, id, OwnTalk.New()); }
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
        // (as a double click in FileSystem: the Dialog tab comes up with it)
        EditorInterface.Singleton.EditResource(ResourceLoader.Load(path));
    }

    void Closed()
    {
        if (!Visible) QueueFree();
    }
}
