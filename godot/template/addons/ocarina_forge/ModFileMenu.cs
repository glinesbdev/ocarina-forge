using Godot;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>"Mod Script...", "Conversation...", "Quest...", "Screen...", "Item..." and "Link's Look" under Create New in the FileSystem dock's menu, for the mod's folders and the project's own; the last three for their own folders too.</summary>
[Tool]
internal partial class ModFileMenu : EditorContextMenuPlugin
{
    const string Item = "Mod Script...", Talk = "Conversation...", Quest = "Quest...", OwnScreen = "Screen...", OwnItem = "Item...", LinkLook = "Link's Look";

    public override void _PopupMenu(string[] paths)
    {
        // (no path is the project's own folder, where a click beside the files lands)
        string folder = paths.Length == 0 ? "res://" : paths[0];
        // (the dock names some folders without the slash at their end)
        if (!folder.EndsWith('/')) folder += "/";
        bool items = folder.StartsWith($"res://{OwnItems.Folder}/", StringComparison.Ordinal);
        bool screens = folder.StartsWith($"res://{OwnScreens.Folder}/", StringComparison.Ordinal);
        bool looks = folder.StartsWith($"res://{ActorLooks.Folder}/", StringComparison.Ordinal);
        if (folder != "res://" && !looks && !items && !screens && !folder.StartsWith($"res://{ModOverlay.Folder}/", StringComparison.Ordinal)) return;
        if (!items && !screens && !looks)
        {
            AddContextMenuItem(Item, new Callable(this, MethodName.Ask), ResourceLoader.Load<Texture2D>("res://addons/ocarina_forge/files/script.svg"));
            AddContextMenuItem(Talk, new Callable(this, MethodName.AskTalk), ResourceLoader.Load<Texture2D>("res://addons/ocarina_forge/files/talk.svg"));
            AddContextMenuItem(Quest, new Callable(this, MethodName.AskQuest), ResourceLoader.Load<Texture2D>("res://addons/ocarina_forge/files/quest.svg"));
        }
        if (!items && !looks) AddContextMenuItem(OwnScreen, new Callable(this, MethodName.AskScreen), ResourceLoader.Load<Texture2D>("res://addons/ocarina_forge/files/screen.svg"));
        if (!screens && !looks) AddContextMenuItem(OwnItem, new Callable(this, MethodName.AskItem), ResourceLoader.Load<Texture2D>("res://addons/ocarina_forge/files/item.svg"));
        // (there is one of him, so nothing is asked)
        if (!items && !screens) AddContextMenuItem(LinkLook, new Callable(this, MethodName.MakeLinkLook), ResourceLoader.Load<Texture2D>("res://addons/ocarina_forge/files/link_look.svg"));
    }

    void MakeLinkLook(string[] _) => LinkLookSettings.Open();

    void AskQuest(string[] _) => NewQuestDialog.Ask();

    void AskItem(string[] _) => NewItemDialog.Ask();

    void AskScreen(string[] _) => NewScreenDialog.Ask();

    void AskTalk(string[] _) => NewTalkDialog.Ask();

    void Ask(string[] _) => NewScriptDialog.Ask();
}

/// <summary>Asks for a new script's name and what it starts as, makes it in <c>mod/src</c> and opens it.</summary>
[Tool]
internal partial class NewScriptDialog : ConfirmationDialog
{
    readonly LineEdit _name = new() { Name = "ScriptName", SelectAllOnFocus = true };
    readonly OptionButton _starts = new() { Name = "StartsAs" };
    readonly Label _about = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart };
    readonly Label _problem = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart };

    public static void Ask()
    {
        var dialog = new NewScriptDialog();
        EditorInterface.Singleton.GetBaseControl().AddChild(dialog);
        dialog.PopupCentered(new Vector2I(ForgeUi.Px(420), 0));
    }

    public override void _Ready()
    {
        if (_name.GetParent() is not null) return;
        Name = "NewModScript";
        Title = "New mod script";
        OkButtonText = "Create";
        var body = new VBoxContainer();
        body.AddThemeConstantOverride("separation", ForgeUi.Px(ForgeUi.Gap));
        body.AddChild(new Label { Text = $"Name (in {ModOverlay.Folder}/{ModScripts.Folder})" });
        body.AddChild(_name);
        body.AddChild(new Label { Text = "Starts as" });
        foreach (var template in ModScripts.Templates) _starts.AddItem(template.Title);
        body.AddChild(_starts);
        body.AddChild(_about);
        _problem.Modulate = ForgeUi.ErrorColor;
        body.AddChild(_problem);
        AddChild(body);
        RegisterTextEnter(_name);
        _starts.ItemSelected += Suggest;
        _name.TextChanged += Check;
        Confirmed += Make;
        VisibilityChanged += Closed;
        Suggest(0);
        _name.GrabFocus();
    }

    static string Project => ProjectSettings.GlobalizePath("res://");
    ScriptTemplate Template => ModScripts.Templates[Math.Max(_starts.Selected, 0)];

    void Suggest(long _)
    {
        // The game starts a mod's scripts at one place, so the first of a mod is that one.
        bool first = !ModScripts.HasEntry(Project);
        _name.Text = first ? System.IO.Path.GetFileName(ModScripts.Entry) : ModScripts.FreeName(Project, Template.File);
        _name.Editable = !first;
        _about.Text = Template.Description + (first ? $" The game starts your mod's scripts at {ModScripts.Entry}, so the first one has that name."
            : $" {ModScripts.Entry} imports it, since the game runs only what that script imports.");
        Check(_name.Text);
    }

    /// <summary>The name with its ending, which need not be typed.</summary>
    string FileName => _name.Text.Trim() is var name && name.Contains('.') ? name : name + ".ts";

    void Check(string _)
    {
        _problem.Text = _name.Text.Trim().Length == 0 ? "Give it a name."
            : !ModScripts.ValidName(FileName) ? $"\"{FileName}\" is not a file name for a script: letters, digits, _ and -, then .ts (or .tsx, .mts, .js)."
            : File.Exists(System.IO.Path.Combine(ModScripts.Path(Project), FileName)) ? $"{FileName} is already there." : "";
        GetOkButton().Disabled = _problem.Text.Length > 0;
    }

    void Make()
    {
        string path = $"res://{ModOverlay.Folder}/{ModScripts.Folder}/{FileName}";
        try { ModScripts.Create(Project, Template, FileName); }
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
        if (ResourceLoader.Exists(path)) EditorInterface.Singleton.EditResource(ResourceLoader.Load(path));
        // (while Godot first looks through the project it has no reader for a script: Forge's own editor needs none)
        else if (ModFiles.Of(path) is { } file && EditorInterface.Singleton.GetEditorMainScreen().GetChildren().OfType<ForgeWorkspace>().FirstOrDefault() is { } forge)
        {
            EditorInterface.Singleton.SetMainScreenEditor("Forge");
            forge.OpenModFile(file);
        }
    }

    void Closed()
    {
        if (!Visible) QueueFree();
    }
}
