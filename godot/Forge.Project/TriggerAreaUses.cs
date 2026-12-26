using System.Text.Json;

namespace OcarinaForge.Project;

/// <summary>Where the mod names a trigger area: its blocks, conversations, cutscenes and scripts.</summary>
public static class TriggerAreaUses
{
    /// <summary>
    /// The places that name an area, in words, by a look for its name in quotes: a line of a text that is the same word is
    /// found too, so these are places to look at.
    /// </summary>
    public static List<string> Of(string projectDir, string name)
    {
        string mod = ModOverlay.Path(projectDir);
        if (name.Length == 0 || !Directory.Exists(mod)) return [];
        string quoted = JsonSerializer.Serialize(name), single = $"'{name}'";
        var found = new SortedSet<string>(StringComparer.Ordinal);
        foreach (string file in Directory.EnumerateFiles(mod, "*", SearchOption.AllDirectories))
        {
            string inside = Path.GetRelativePath(mod, file).Replace('\\', '/');
            string ending = Path.GetExtension(file);
            // What Forge writes from the areas and from the blocks names it again.
            if (ending is not (".json" or ".ts" or ".tsx" or ".js") || inside.StartsWith(TriggerAreas.Folder + "/", StringComparison.Ordinal)
                || GeneratedScripts.Has(inside)) continue;
            string text;
            try { text = File.ReadAllText(file); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { continue; }
            if (text.Contains(quoted, StringComparison.Ordinal) || (ending != ".json" && text.Contains(single, StringComparison.Ordinal)))
                found.Add(inside.Split('/')[0] switch
                {
                    Blocks.Folder => "Blocks",
                    Cutscenes.Folder => "Cutscenes",
                    _ => $"{ModOverlay.Folder}/{inside}",
                });
        }
        return [.. found];
    }
}
