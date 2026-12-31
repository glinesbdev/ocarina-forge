using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>The light of the project's maps: the game's, with what the author has changed of it.</summary>
public static class MapLights
{
    /// <summary>Reads the light files as the project has them, so that the editor shows what the mod will.</summary>
    /// <param name="game">The files of the dump with the project's own new maps (<see cref="NewMaps.Open"/>), without what the project changes.</param>
    /// <param name="look">The open map and the light chosen for it (<see cref="MapLooks"/>), or null.</param>
    /// <param name="why">Why it cannot have that light, or empty.</param>
    public static LightFiles Files(LightFiles game, string projectDir, (string Map, string Look)? look, out string why)
    {
        string mod = Path.Combine(projectDir, ModOverlay.Folder);
        var docs = new LightDocs(game);
        why = look is { } chosen ? MapLooks.Put(docs, projectDir, chosen.Map, chosen.Look, "view") : "";
        return docs.Files(path => DataEdits.Edited(game.Dump, mod, path) as Dictionary<string, object?>);
    }
}
