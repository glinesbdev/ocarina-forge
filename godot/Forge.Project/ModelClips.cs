using System.Text.RegularExpressions;

namespace OcarinaForge.Project;

/// <summary>
/// The game's clips of a model. They are a file beside its scene (<see cref="ProjectPaths.Animations"/>) that the scene
/// does not name: a map that places the model would read them all, and plays none. The addon puts them on the scene's
/// AnimationPlayer when someone needs them.
/// </summary>
public static partial class ModelClips
{
    /// <summary>The clips of the model whose scene this is.</summary>
    public static string LibraryOf(string scene) => scene[..(scene.LastIndexOf('/') + 1)] + "animations.res";

    /// <summary>
    /// Takes the clips out of the model scenes from before 2026-12-22, and leaves the rest of each scene as it is, with
    /// what a person changed in it. Done once for a project, which its manifest then says. Returns how many had them.
    /// </summary>
    public static int Detach(string projectDir, ManifestDocument manifest)
    {
        if (manifest.ClipsApart) return 0;
        int detached = manifest.Files.Where(pair => pair.Value.Kind == "model" && pair.Key.EndsWith(".tscn", StringComparison.Ordinal))
            .Select(pair => pair.Key).AsParallel().Count(scene => Detach(projectDir, scene));
        manifest.ClipsApart = true;
        return detached;
    }

    static bool Detach(string projectDir, string scene)
    {
        string disk = ProjectPaths.Disk(projectDir, scene);
        if (!File.Exists(disk)) return false;
        if (Without(File.ReadAllText(disk), LibraryOf(scene)) is not { } changed) return false;
        RunJournal.Writing(disk);
        File.WriteAllText(disk, changed);
        return true;
    }

    /// <summary>A scene file's text without this library as its player's game clips, or null when it has none.</summary>
    public static string? Without(string scene, string library)
    {
        var resource = Libraries().Matches(scene).FirstOrDefault(match => match.Groups["path"].Value == library);
        if (resource is null) return null;
        string used = $"ExtResource(\"{resource.Groups["id"].Value}\")";
        var player = Game().Matches(scene).FirstOrDefault(match => match.Groups["value"].Value == used);
        if (player is null) return null;
        // (the later one first, so the place of the other stays true)
        string without = scene.Remove(player.Index, player.Length);
        return without.Contains(used, StringComparison.Ordinal) ? without : without.Remove(resource.Index, resource.Length);
    }

    [GeneratedRegex("""(?m)^\[ext_resource type="AnimationLibrary"[^\r\n]* path="(?<path>[^"]+)" id="(?<id>[^"]+)"\]\r?\n""")]
    private static partial Regex Libraries();

    [GeneratedRegex("""(?m)^libraries/ = (?<value>[^\r\n]+)(\r?\n|\z)""")]
    private static partial Regex Game();
}
