using Godot;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>The Blocks panel's side of the mod's own screens: what its lists offer, and the notes about one that a rule names.</summary>
public partial class BlocksPanel : HSplitContainer
{
    IEnumerable<OwnScreen> Screens() => (OwnScreens.ByName(_project)?.Values ?? []).OrderBy(screen => screen.Name, StringComparer.OrdinalIgnoreCase);

    static (string Name, string Note, bool Dim) ScreenName(OwnScreen screen) => (screen.Name, OwnScreens.Kinds.FirstOrDefault(kind => kind.Kind == screen.Kind).Words ?? "", false);

    /// <summary>Those that a rule can show.</summary>
    IEnumerable<(string Name, string Note, bool Dim)> ScreenNames() => Screens().Where(OwnScreens.CanShow).Select(ScreenName);

    /// <summary>Those with a button that the player can get to.</summary>
    IEnumerable<(string Name, string Note, bool Dim)> PressableScreens() => Screens().Where(screen => OwnScreens.CanPress(screen) && OwnScreens.ButtonsOf(screen).Any()).Select(ScreenName);

    /// <summary>The buttons of the screen a rule waits for, or of all of them.</summary>
    IEnumerable<(string Name, string Note, bool Dim)> ScreenButtons(string on) => Screens().Where(screen => OwnScreens.CanPress(screen) && (on.Trim().Length == 0 || screen.Name == on.Trim()))
        .SelectMany(screen => OwnScreens.ButtonsOf(screen).Select(button => (Button: button, screen.Name))).GroupBy(item => item.Button, StringComparer.Ordinal)
        .Select(group => (group.Key, "of " + string.Join(", ", group.Select(item => item.Name)), false));

    /// <summary>What the screen that shows what was taken is called when a tick makes it.</summary>
    const string TakenScreen = "Taken";

    void MakeTakenScreen() => MakeScreen(TakenScreen, "taken", screen => screen.ByTaking, "shows what is taken from Link");

    /// <summary>Makes a screen that opens by itself for what a rule takes or gives, when the mod has none: its scene, or null. It is the author's from then on.</summary>
    string? MakeScreen(string called, string template, Func<OwnScreen, bool> isOne, string does)
    {
        if (Screens().Any(isOne)) return null;
        string name = called;
        for (int i = 2; OwnScreens.Scenes(_project).Any(scene => scene.Equals(OwnScreens.SceneOf(name), StringComparison.OrdinalIgnoreCase)); i++) name = $"{called} {i}";
        string made = ScreenExamples.Make(OwnScreens.Hud, name, ScreenTemplates.Of(OwnScreens.Hud, template));
        ScreenReader.Saved(made);
        if (!Engine.IsEditorHint()) return made;
        // (its folder may be new, so Godot has to look for it)
        EditorInterface.Singleton.GetResourceFilesystem().Scan();
        EditorInterface.Singleton.GetEditorToaster().PushToast($"{made} {does}. Open it to change how it looks.", EditorToaster.Severity.Info);
        return made;
    }

    /// <summary>The notes of a card, looking the screens up only when it names one.</summary>
    IEnumerable<string> ScreenNotes(BlockRow row) => Blocks.ScreenNotes(row, _rows, () => OwnScreens.ByName(_project)).Concat(Blocks.GiftNotes(row, _data.Gifts)).Select(note => "Note: " + note);
}
