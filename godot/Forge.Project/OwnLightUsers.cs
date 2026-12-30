namespace OcarinaForge.Project;

/// <summary>
/// The maps that have a light of the author's own (<see cref="OwnLights"/>). Their scenes name it by its file, so they follow when
/// that is renamed. Those the editor has open are the add-on's to change.
/// </summary>
public static class OwnLightUsers
{
    static string Line(string id) => $"metadata/{MapLooks.Meta} = \"{MapLooks.Named(id)}\"";

    /// <summary>The scenes of the maps that have it, below the project's folder.</summary>
    public static List<string> Maps(string projectDir, string id) => [.. OwnActorPlaces.TextScenes(projectDir)
        .Where(scene => scene.StartsWith("maps/", StringComparison.Ordinal) && Text(Path.Combine(projectDir, scene)).Contains(Line(id), StringComparison.Ordinal)).Order(StringComparer.Ordinal)];

    static string Text(string file)
    {
        try { return File.ReadAllText(file); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return ""; }
    }

    /// <summary>The lights among renamed files, by their names before and now.</summary>
    public static List<(string From, string To)> Renamed(IEnumerable<(string From, string To)> files) =>
        [.. files.Select(file => (From: OwnLights.IdOf(file.From), To: OwnLights.IdOf(file.To))).Where(light => light.From is not null && light.To is not null && light.From != light.To)
            .Select(light => (light.From!, light.To!)).Distinct()];

    /// <summary>Has the maps name lights by their new names. Returns the scenes that were changed.</summary>
    /// <param name="not">Scenes left alone (<c>res://</c>): those the editor has open.</param>
    public static List<string> Follow(string projectDir, IEnumerable<(string From, string To)> lights, IReadOnlySet<string>? not = null)
    {
        var changed = new List<string>();
        foreach (var (from, to) in lights)
            foreach (string scene in Maps(projectDir, from).Where(scene => not?.Contains("res://" + scene) != true))
            {
                string disk = Path.Combine(projectDir, scene), text = Text(disk);
                try
                {
                    RunJournal.Writing(disk);
                    File.WriteAllText(disk, text.Replace(Line(from), Line(to), StringComparison.Ordinal));
                    changed.Add(scene);
                }
                // (it goes on naming the old one, which its Inspector and an export say)
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
        return changed;
    }

    internal static void Moved(string projectDir, IReadOnlyList<(string From, string To)> files, ModFileOutcome outcome, IReadOnlySet<string>? not)
    {
        // (a copy, or a name that another has now: what names a light that is still there goes on meaning that)
        var renamed = Renamed(files).Where(light => !File.Exists(OwnLights.Disk(projectDir, light.From)));
        if (Follow(projectDir, renamed, not) is { Count: > 0 } changed) outcome.Done.Add($"{string.Join(", ", changed)} {(changed.Count == 1 ? "follows" : "follow")} the new name.");
    }

    internal static void Deleted(string projectDir, IReadOnlyList<string> gone, ModFileOutcome outcome)
    {
        foreach (string id in gone.Select(OwnLights.IdOf).OfType<string>().Distinct())
            if (!File.Exists(OwnLights.Disk(projectDir, id)) && Maps(projectDir, id) is { Count: > 0 } maps)
                outcome.Add($"{string.Join(", ", maps)} still {(maps.Count == 1 ? "has" : "have")} it. An export gives {(maps.Count == 1 ? "that map" : "those maps")} the game's light: choose another at Looks like.", OwnLights.Shown(id));
    }
}
