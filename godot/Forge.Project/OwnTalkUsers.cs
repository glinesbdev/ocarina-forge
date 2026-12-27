namespace OcarinaForge.Project;

/// <summary>
/// What of the project names an own conversation: its own actors, and the scripts and blocks that start it. They go by its
/// name, so they follow or are said when its file is renamed or deleted (<see cref="ModFileChanges"/>).
/// </summary>
public static class OwnTalkUsers
{
    /// <summary>What a conversation's file can be called, in words.</summary>
    public static readonly string NameRule = $"its name is letters and digits, a letter first, at most {OwnIds.Longest}";

    /// <summary>The files that name a conversation, below the project's folder.</summary>
    public static List<string> Of(string projectDir, string id)
    {
        var users = OwnActors.All(projectDir).Where(actor => actor.Talk == id).Select(actor => $"{OwnActors.Folder}/{actor.Id}/{OwnActors.File}").ToList();
        users.AddRange(Scripts(projectDir, id));
        try { if (Blocks.NamesTalk(projectDir, id)) users.Add("your blocks (the Blocks tab)"); }
        catch (InvalidOperationException) { }
        return users;
    }

    /// <summary>The author's scripts that name one.</summary>
    static List<string> Scripts(string projectDir, string id)
    {
        var users = new List<string>();
        foreach (string script in ModScripts.Files(projectDir))
        {
            string path = $"{ModScripts.Folder}/{script}";
            if (GeneratedScripts.Has(path) || !Text(Path.Combine(ModScripts.Path(projectDir), script), out string code)) continue;
            // (its name may stand for something else in a script that has nothing to do with conversations)
            if (code.Contains(Path.GetFileNameWithoutExtension(OwnTalks.Generated), StringComparison.Ordinal)
                && new[] { '"', '\'', '`' }.Any(quote => code.Contains($"{quote}{id}{quote}", StringComparison.Ordinal))) users.Add($"{ModOverlay.Folder}/{path}");
        }
        return users;
    }

    static bool Text(string file, out string text)
    {
        text = "";
        try { if (File.Exists(file)) text = File.ReadAllText(file); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return text.Length > 0;
    }

    /// <summary>
    /// Has the mod's blocks and its own actors ask for conversations by their new names. All at once, so that two can swap theirs.
    /// </summary>
    /// <param name="names">The new name of each, by its old one.</param>
    /// <returns>What was changed, and what could not be and why.</returns>
    internal static (List<string> Changed, List<string> Problems) Follow(string projectDir, IReadOnlyDictionary<string, string> names)
    {
        var changed = new List<string>();
        var problems = new List<string>();
        if (names.Count == 0) return (changed, problems);
        try
        {
            if (Blocks.RenameTalks(projectDir, names) is { } sync)
            {
                changed.Add("Your blocks");
                if (!sync.Written) problems.Add(sync.Message);
            }
        }
        catch (InvalidOperationException ex) when (Text(Blocks.Path(projectDir), out string kept) && names.Keys.Any(name => kept.Contains($"\"{name}\"", StringComparison.Ordinal)))
        {
            problems.Add($"Any block that asks for it still has the old name: {ex.Message}");
        }
        catch (InvalidOperationException) { }
        foreach (var actor in OwnActors.All(projectDir).Where(actor => names.ContainsKey(actor.Talk)))
        {
            string file = $"{OwnActors.Folder}/{actor.Id}/{OwnActors.File}";
            try
            {
                OwnActors.Set(projectDir, actor.Id, OwnActors.Talk, names[actor.Talk]);
                changed.Add(file);
            }
            catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException) { problems.Add($"{file} still has the old name: {ex.Message}"); }
        }
        return (changed, problems);
    }

    /// <summary>
    /// Follows conversations whose files were renamed: the blocks and the mod's own actors ask for the new name, and the
    /// author's scripts, which are left as they are, are said.
    /// </summary>
    internal static void Moved(string projectDir, IReadOnlyList<(string From, string To)> files, ModFileOutcome outcome)
    {
        var moved = files.Select(file => (file.To, Was: IdOf(file.From), Now: IdOf(file.To), file.From)).Where(file => file.Was is not null || file.Now is not null).ToList();
        if (moved.Count == 0) return;
        OwnTalkScript.Refresh(projectDir);
        var renamed = moved.Where(file => file.Was is not null && file.Now is not null && file.Was != file.Now).ToList();
        var (changed, problems) = Follow(projectDir, renamed.ToDictionary(file => file.Was!, file => file.Now!, StringComparer.Ordinal));
        if (changed.Count > 0)
            outcome.Done.Add($"{string.Join(", ", changed)} {(changed is [var only] && only.EndsWith(OwnActors.File, StringComparison.Ordinal) ? "follows" : "follow")} the new {(renamed.Count == 1 ? "name" : "names")}.");
        foreach (string problem in problems)
            foreach (var file in renamed) outcome.Add(problem, file.To, file.From);
        foreach (var (to, was, now, from) in renamed)
        {
            if (Scripts(projectDir, was!) is { Count: > 0 } users) outcome.Add($"{(users.Count == 1 ? "It is" : "They are")} still asked for as {was} by {string.Join(", ", users)}. Change the name there too, or put it back.", to, from);
            if (Remembers(projectDir, now!)) outcome.Done.Add($"To the game {now} is a new conversation: in a save that knows {was}, its first time comes again.");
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
