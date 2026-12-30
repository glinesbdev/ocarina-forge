using OcarinaForge.Import;

namespace OcarinaForge.Project;

public static partial class ModParts
{
    static readonly IModPart[] Visuals = [new LightPart()];
}

/// <summary>What the project changes of the maps' light: the light chosen for a map, and its lamps.</summary>
sealed class LightPart : IModPart
{
    public bool Any(string projectDir) => false;
    public bool Any(ModBuild mod) => mod.Lights.Count > 0;

    public void Add(ModBuild mod)
    {
        var docs = new LightDocs(new LightFiles(mod.Dump));
        string word = GroundPickups.Word(mod.Id);
        var maps = mod.Lights.OrderBy(map => map.Map, StringComparer.Ordinal).ToList();
        MapLooks.Add(docs, mod.ProjectDir, maps, word, mod.Warnings);
        foreach (var map in maps) MapLamps.Add(docs, map, word, mod.Warnings);
        docs.Into(mod);
    }
}
