namespace OcarinaForge.Project;

/// <summary>
/// The scripts Forge writes itself, from the mod's blocks, cutscenes, trigger areas, sounds in the maps, screens, conversations, quests, kept flags and items: their place and
/// their text are not the author's, and what they need is asked for without a question.
/// </summary>
public static class GeneratedScripts
{
    /// <summary>Their names in <c>mod/src</c>.</summary>
    public static readonly IReadOnlyList<string> Names =
        [Blocks.Generated, Blocks.GeneratedHelpers, Cutscenes.Generated, Cutscenes.GeneratedPlayer, TriggerAreas.Generated, OwnScreens.Generated,
            OwnTalks.Generated, OwnQuests.Generated, NewGame.Generated, KeptFlags.Generated, PlacedSounds.Generated, OwnItemEvents.Generated];

    /// <summary>Whether a file is one, by its path below <c>mod/</c>.</summary>
    public static bool Has(string path) => Names.Any(name => path == $"{ModScripts.Folder}/{name}");
}
