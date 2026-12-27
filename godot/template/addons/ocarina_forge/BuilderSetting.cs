using Godot;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// Where Longshot's builder is on this computer: Editor > Editor Settings > Ocarina Forge > Longshot Builder. It is empty
/// for most, since Forge looks where Longshot's docs install it. An earlier Forge kept the path in the project, which goes to
/// others with it; that one still counts while the setting is empty.
/// </summary>
internal static class BuilderSetting
{
    const string Key = "ocarina_forge/longshot_builder", Place = "Editor > Editor Settings > Ocarina Forge";

    /// <summary>Lists it in the Editor Settings.</summary>
    public static void Declare()
    {
        var settings = EditorInterface.Singleton.GetEditorSettings();
        if (!settings.HasSetting(Key)) settings.SetSetting(Key, "");
        settings.SetInitialValue(Key, "", false);
        settings.AddPropertyInfo(new() { ["name"] = Key, ["type"] = (int)Variant.Type.String, ["hint"] = (int)PropertyHint.GlobalFile, ["hint_string"] = "*.exe" });
    }

    /// <summary>The one that was entered, or empty. An export from the command line has no Editor Settings to look in.</summary>
    public static string Entered(string project)
    {
        if (!Engine.IsEditorHint()) return ModScripts.Program(project);
        var settings = EditorInterface.Singleton.GetEditorSettings();
        string set = settings.HasSetting(Key) ? settings.GetSetting(Key).AsString().Trim().Trim('"') : "";
        return set.Length > 0 ? set : ModScripts.Program(project);
    }

    /// <summary>The one that was entered, else one that has the command where Forge looks, or empty.</summary>
    public static string Find(string project, string command) => Entered(project) is { Length: > 0 } set ? set
        : LongshotBuilder.Find(accept: found => LongshotBuilder.Has(found, command))?.Program ?? "";

    public static string NotFound => $"The Longshot builder with the mod tools was not found. Enter its path in {Place}.\nForge looked in:\n  {string.Join("\n  ", LongshotBuilder.Places())}";
}
