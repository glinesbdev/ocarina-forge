namespace OcarinaForge.Project;

/// <summary>Stable output layout. Later phases (actors, audio, collision, mod export) add folders beside these.</summary>
public static class ProjectPaths
{
    public const string Manifest = ".ocarina/manifest.json";
    public const string BuildLog = ".ocarina/build.log";
    public const string Request = ".ocarina/project.json";
    public const string LegacyMapScene = "res://maps/HyruleField.tscn";
    public const string TerrainArray = "res://maps/HyruleField/albedo.res";
    public const string WaterMaterial = "res://materials/water.tres";
    /// <summary>Forge's shader for materials of several pictures, for faces seen from one side or from both.</summary>
    public static string LayeredShader(bool doubleSided, bool masked = false) => masked
        ? doubleSided ? "res://materials/layered_masked_double_sided.gdshader" : "res://materials/layered_masked.gdshader"
        : doubleSided ? "res://materials/layered_double_sided.gdshader" : "res://materials/layered.gdshader";

    public static string Safe(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "unnamed";
        var chars = new char[name.Length];
        int used = 0;
        foreach (char c in name)
        {
            if (char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-') chars[used++] = c;
            else if (used == 0 || chars[used - 1] != '_') chars[used++] = '_';
        }
        var text = new string(chars, 0, used).Trim('_', '.');
        if (text.Length == 0) return "unnamed";
        return text.Length > 80 ? text[..80].Trim('_', '.') : text;
    }

    public static string ModelScene(string gyaml)
    {
        string safe = Safe(gyaml);
        return $"res://models/{safe}/{safe}.tscn";
    }

    public static string Mesh(string gyaml, string part, int lod) =>
        $"res://models/{Safe(gyaml)}/meshes/{Safe(part)}_lod{lod}.res";

    public static string Animations(string gyaml) => $"res://models/{Safe(gyaml)}/animations.res";

    public static string Material(string gyaml, string name) =>
        $"res://models/{Safe(gyaml)}/materials/{Safe(name)}.tres";

    public static string Texture(string name) => $"res://textures/{Safe(name)}.res";

    public static string Disk(string projectDir, string resPath)
    {
        string relative = resPath.StartsWith("res://", StringComparison.Ordinal) ? resPath["res://".Length..] : resPath;
        return Path.Combine(projectDir, relative.Replace('/', Path.DirectorySeparatorChar));
    }

    public static bool Drawn(ImportedPart part) =>
        part.OmitReason.Length == 0 && part.Helper.Length == 0 && part.Lod <= 1
        && part.Positions.Count > 0 && part.Indices.Count >= 3;
}

public sealed record MapPaths(string Name, string Age)
{
    public string Scene => $"res://maps/{Age}/{Name}.tscn";
    public string Directory => $"res://maps/{Age}/{Name}";
    public string Actors => $"{Directory}/Actors.scn";
    public string Navigation => $"{Directory}/Navigation.scn";
    public string Foliage => $"{Directory}/Foliage.scn";
    public string TerrainShader => $"{Directory}/terrain.gdshader";
    public string TerrainMesh => $"{Directory}/terrain.res";
    public string TerrainMaterial => $"{Directory}/terrain.tres";
    public string TerrainOccluder => $"{Directory}/occluder.res";
    public string GroundHeightMap => $"{Directory}/ground_height.res";
    public string TerrainLayer(int index) => $"{Directory}/layer_{index}.png";
    public string NavigationTile(string name) => $"{Directory}/navigation/{name}.res";
    public string SharedActors(string area) => $"res://maps/shared/{Name}/actors/{area}.scn";

    /// <param name="scene">A <see cref="Scene"/>.</param>
    public static MapPaths ForScene(string scene)
    {
        string[] parts = scene.Split('/');
        return new(Path.GetFileNameWithoutExtension(parts[^1]), parts[^2]);
    }

    public static MapPaths ForBanc(string banc)
    {
        string stem = Path.GetFileName(banc.Replace('\\', '/')).Split('.')[0];
        foreach (string suffix in new[] { "_Static", "_Dynamic" })
            if (stem.EndsWith(suffix, StringComparison.Ordinal)) stem = stem[..^suffix.Length];
        var tokens = stem.Split('_');
        int age = Array.FindIndex(tokens, token => token is "Child" or "Adult");
        if (age < 0) return new(ProjectPaths.Safe(stem), "shared");
        string name = string.Join("_", tokens.Where((_, index) => index != age));
        return new(ProjectPaths.Safe(name), tokens[age].ToLowerInvariant());
    }
}
