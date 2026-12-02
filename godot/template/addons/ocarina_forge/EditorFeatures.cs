using Godot;

namespace OcarinaForge.Generated;

/// <summary>
/// Hides the parts of Godot that Longshot's game cannot take part in: the Script editor (GDScript and C# never run in
/// the game; Forge's Scripts tab writes its TypeScript), the Game view (it runs the project in Godot, not Longshot's
/// game), and the Asset Store. It uses an editor feature profile, which the editor keeps for every project: the profile
/// is put on when a Forge project opens and the one the user had is put back when it closes.
/// </summary>
static class EditorFeatures
{
    public const string ProfileName = "Ocarina Forge";
    const string Section = "ocarina_forge", Wanted = "hide_unsupported", Previous = "previous_profile";

    static EditorSettings Settings => EditorInterface.Singleton.GetEditorSettings();

    /// <summary>Whether the user wants the features hidden in this project (the default).</summary>
    public static bool IsWanted() => (bool)Settings.GetProjectMetadata(Section, Wanted, true);

    static string ProfilePath() => EditorInterface.Singleton.GetEditorPaths().GetConfigDir()
        .PathJoin("feature_profiles").PathJoin(ProfileName + ".profile");

    /// <summary>The profile as a file. It is written again each time, so that a new Forge's list of features reaches it.</summary>
    static void Write(string path)
    {
        var profile = new EditorFeatureProfile();
        profile.SetDisableFeature(EditorFeatureProfile.Feature.Script, true);
        profile.SetDisableFeature(EditorFeatureProfile.Feature.AssetLib, true);
        profile.SetDisableFeature(EditorFeatureProfile.Feature.Game, true);
        DirAccess.MakeDirRecursiveAbsolute(path.GetBaseDir());
        profile.SaveToFile(path);
    }

    /// <summary>Puts the profile on, when the user wants it and has not chosen a profile of their own.</summary>
    /// <returns>What to tell the user, or empty.</returns>
    public static string Apply()
    {
        if (!IsWanted()) return "";
        var editor = EditorInterface.Singleton;
        string current = editor.GetCurrentFeatureProfile();
        // The file is made whatever profile is on, so that Manage Feature Profiles lists it.
        string path = ProfilePath();
        bool known = Godot.FileAccess.FileExists(path);
        Write(path);
        if (current == ProfileName) return "";
        if (current.Length > 0)
            return $"Your editor feature profile \"{current}\" is on, so Forge left it. To hide Script, Game and Asset Store, "
                + $"choose \"{ProfileName}\" in Editor > Manage Feature Profiles (the editor lists it after a restart).";
        // The editor lists the profiles when it starts: a profile it has not seen cannot be switched to until it restarts.
        if (!known)
        {
            Ask();
            return "Forge made an editor feature profile that hides Script, Game and Asset Store. Restart the editor to use it.";
        }
        Settings.SetProjectMetadata(Section, Previous, current);
        editor.SetCurrentFeatureProfile(ProfileName);
        return "";
    }

    /// <summary>Puts back the profile the user had, if Forge's is the one on.</summary>
    public static void Release()
    {
        var editor = EditorInterface.Singleton;
        if (editor.GetCurrentFeatureProfile() != ProfileName) return;
        editor.SetCurrentFeatureProfile((string)Settings.GetProjectMetadata(Section, Previous, ""));
    }

    /// <summary>The checkbox of the dock.</summary>
    public static string Set(bool on)
    {
        Settings.SetProjectMetadata(Section, Wanted, on);
        if (on) return Apply() is { Length: > 0 } why ? why : "Script, Game and Asset Store are hidden.";
        Release();
        return "Script, Game and Asset Store are shown.";
    }

    static void Ask()
    {
        var dialog = new ConfirmationDialog
        {
            Title = "Restart the editor?",
            DialogText = "Ocarina Forge hides the Script, Game and Asset Store tabs, which Longshot's game cannot use. "
                + "The editor needs a restart the first time to take the profile in.",
            OkButtonText = "Restart now", CancelButtonText = "Later",
        };
        dialog.Confirmed += () => EditorInterface.Singleton.RestartEditor(true);
        dialog.Canceled += dialog.QueueFree;
        dialog.Confirmed += dialog.QueueFree;
        EditorInterface.Singleton.GetBaseControl().AddChild(dialog);
        dialog.PopupCentered();
    }
}
