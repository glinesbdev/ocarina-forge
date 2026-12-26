using System.Text.Json;
using System.Text.Json.Nodes;

namespace OcarinaForge.Project;

/// <summary>
/// What of the project names an own conversation: its own actors, and the scripts and blocks that start it. They go by its
/// name, so they are said when its file is renamed or deleted (<see cref="ModFileChanges"/>).
/// </summary>
public static class OwnTalkUsers
{
    /// <summary>What a conversation's file can be called, in words.</summary>
    public static readonly string NameRule = $"its name is letters and digits, a letter first, at most {OwnIds.Longest}";

    /// <summary>The files that name a conversation, below the project's folder.</summary>
    public static List<string> Of(string projectDir, string id)
    {
        var users = OwnActors.All(projectDir).Where(actor => actor.Talk == id).Select(actor => $"{OwnActors.Folder}/{actor.Id}/{OwnActors.File}").ToList();
        foreach (string script in ModScripts.Files(projectDir))
        {
            string path = $"{ModScripts.Folder}/{script}";
            if (GeneratedScripts.Has(path) || !Text(Path.Combine(ModScripts.Path(projectDir), script), out string code)) continue;
            // (its name may stand for something else in a script that has nothing to do with conversations)
            if (code.Contains(Path.GetFileNameWithoutExtension(OwnTalks.Generated), StringComparison.Ordinal)
                && new[] { '"', '\'', '`' }.Any(quote => code.Contains($"{quote}{id}{quote}", StringComparison.Ordinal))) users.Add($"{ModOverlay.Folder}/{path}");
        }
        if (Text(Path.Combine(ModOverlay.Path(projectDir), Blocks.Folder, Blocks.FileName), out string blocks) && Names(blocks, id)) users.Add("your blocks (the Blocks tab)");
        return users;
    }

    static bool Text(string file, out string text)
    {
        text = "";
        try { if (File.Exists(file)) text = File.ReadAllText(file); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return text.Length > 0;
    }

    /// <summary>Whether a value of a JSON text is a name.</summary>
    static bool Names(string json, string name)
    {
        try { return JsonNode.Parse(json) is { } root && In(root); }
        catch (JsonException) { return false; }

        bool In(JsonNode? node) => node switch
        {
            JsonObject item => item.Any(pair => In(pair.Value)),
            JsonArray list => list.Any(In),
            JsonValue value => value.TryGetValue<string>(out string? text) && text == name,
            _ => false,
        };
    }

    /// <summary>Follows conversations whose files were renamed, and says what still asks for the old name.</summary>
    internal static void Moved(string projectDir, IReadOnlyList<(string From, string To)> files, ModFileOutcome outcome)
    {
        var moved = files.Select(file => (file.To, Was: IdOf(file.From), Now: IdOf(file.To), file.From)).Where(file => file.Was is not null || file.Now is not null).ToList();
        if (moved.Count == 0) return;
        OwnTalkScript.Refresh(projectDir);
        foreach (var (to, was, now, from) in moved)
        {
            if (was is null || now is null) continue;
            if (Of(projectDir, was) is { Count: > 0 } users) outcome.Add($"{(users.Count == 1 ? "It is" : "They are")} still asked for as {was} by {string.Join(", ", users)}. Change the name there too, or put it back.", to, from);
            if (Remembers(projectDir, now)) outcome.Done.Add($"To the game {now} is a new conversation: in a save that knows {was}, its first time comes again.");
        }
    }

    internal static void Deleted(string projectDir, IReadOnlyList<string> gone, ModFileOutcome outcome)
    {
        string folder = $"{ModOverlay.Folder}/{OwnTalks.Folder}/";
        var names = gone.Select(IdOf).OfType<string>().ToList();
        // A folder was deleted with all that was in it, and only the script Forge wrote still knows what that was.
        bool all = gone.Any(path => path.EndsWith('/') && folder.StartsWith(path, StringComparison.Ordinal));
        if (names.Count == 0 && !all) return;
        if (all) names.AddRange(OwnActors.All(projectDir).Select(actor => actor.Talk).Where(talk => talk.Length > 0 && !names.Contains(talk)).Distinct());
        OwnTalkScript.Refresh(projectDir);
        foreach (string name in names)
            if (Of(projectDir, name) is { Count: > 0 } users) outcome.Add($"{string.Join(", ", users)} still {(users.Count == 1 ? "asks" : "ask")} for it. Choose another conversation there, or none.", OwnTalks.Shown(name));
    }

    static string? IdOf(string path) => path.StartsWith(ModOverlay.Folder + "/", StringComparison.Ordinal) ? OwnTalks.IdOf(path[(ModOverlay.Folder.Length + 1)..]) : null;

    static bool Remembers(string projectDir, string id)
    {
        try { return OwnTalks.Read(projectDir, id).All().Any(step => step.Do == TalkDo.Once); }
        catch (InvalidOperationException) { return false; }
    }
}
