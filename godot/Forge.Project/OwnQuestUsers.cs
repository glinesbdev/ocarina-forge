using System.Text.RegularExpressions;

namespace OcarinaForge.Project;

/// <summary>
/// What of the project names an own quest: conversations, blocks and scripts by its id, and actors and changed conversations of the game
/// by its flags. The first follow or are said when its file is renamed or deleted (<see cref="ModFileChanges"/>). The flags are
/// made of a name the file keeps, so they stay as they are.
/// </summary>
public static class OwnQuestUsers
{
    /// <summary>The files that name a quest, below the project's folder.</summary>
    /// <param name="maps">The scenes too, for the actors that are there by it. A project has large ones.</param>
    public static List<string> Of(string projectDir, string id, bool maps = false)
    {
        string? key = null;
        try { key = OwnQuests.Key(projectDir, id, OwnQuests.Read(projectDir, id)); }
        catch (InvalidOperationException) { }
        return Of(projectDir, id, key, maps);
    }

    static List<string> Of(string projectDir, string id, string? key, bool maps)
    {
        var users = new List<string>();
        try { if (Blocks.NamesQuest(projectDir, id)) users.Add("a rule in Blocks"); }
        catch (InvalidOperationException) { if (Text(Blocks.Path(projectDir)).Contains($"\"{id}\"", StringComparison.Ordinal)) users.Add("a rule in Blocks"); }
        users.AddRange(Talks(projectDir).Where(talk => Named(talk.Talk).Any(step => step.Quest == id)).Select(talk => OwnTalks.Shown(talk.Id)));
        users.AddRange(Changed(projectDir).Where(edit => Named(edit).Any(step => step.Quest == id)).Select(edit => Conversations.Shown(edit.Flow)));
        users.AddRange(Scripts(projectDir, id));
        if (key is null) return users;
        string changed = Path.Combine(ModOverlay.Path(projectDir), Conversations.Folder);
        if (Directory.Exists(changed)) users.AddRange(Holding(Directory.EnumerateFiles(changed, "*" + Conversations.Suffix)).Where(file => !users.Contains(file)));
        if (maps) users.AddRange(Holding(Directory.EnumerateDirectories(projectDir).Where(folder => Path.GetFileName(folder) is var name && name[0] != '.' && name != "addons")
            .SelectMany(folder => Directory.EnumerateFiles(folder, "*.tscn", SearchOption.AllDirectories)).Concat(Directory.EnumerateFiles(projectDir, "*.tscn"))));
        return users;

        IEnumerable<string> Holding(IEnumerable<string> files) => files.Where(file => Text(file).Contains($"\"{key}_", StringComparison.Ordinal))
            .Select(file => Path.GetRelativePath(projectDir, file).Replace('\\', '/')).Order(StringComparer.Ordinal);
    }

    static List<(string Id, OwnTalk Talk)> Talks(string projectDir) => OwnTalks.All(projectDir);

    static IEnumerable<TalkStep> Named(OwnTalk talk) => talk.All().Where(step => step.Quest is not null);

    /// <summary>The changes of the game's conversations whose files can be read whole.</summary>
    static List<ConversationEdit> Changed(string projectDir) => [.. Conversations.Changed(projectDir).Select(flow => Conversations.Read(projectDir, flow)).Where(read => read.Problems.Count == 0).Select(read => read.Edit)];

    static IEnumerable<TalkStep> Named(ConversationEdit edit) => OwnTalk.Every(edit.Talks.SelectMany(item => item.Steps)).Where(step => step.Quest is not null);

    /// <summary>The author's scripts that name one.</summary>
    static List<string> Scripts(string projectDir, string id)
    {
        var users = new List<string>();
        foreach (string script in ModScripts.Files(projectDir))
        {
            string path = $"{ModScripts.Folder}/{script}";
            if (GeneratedScripts.Has(path)) continue;
            string code = Text(Path.Combine(ModScripts.Path(projectDir), script));
            // (its name may stand for something else in a script that has nothing to do with quests)
            if (code.Contains(Path.GetFileNameWithoutExtension(OwnQuests.Generated), StringComparison.Ordinal)
                && new[] { '"', '\'', '`' }.Any(quote => code.Contains($"{quote}{id}{quote}", StringComparison.Ordinal))) users.Add($"{ModOverlay.Folder}/{path}");
        }
        return users;
    }

    static string Text(string file)
    {
        try { return File.Exists(file) ? File.ReadAllText(file) : ""; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return ""; }
    }

    /// <summary>Has the mod's blocks and conversations name quests by their new ids. All at once, so that two can swap theirs.</summary>
    /// <param name="names">The new id of each, by its old one.</param>
    /// <returns>What was changed, and what could not be and why.</returns>
    static (List<string> Changed, List<string> Problems) Follow(string projectDir, IReadOnlyDictionary<string, string> names)
    {
        var changed = new List<string>();
        var problems = new List<string>();
        if (names.Count == 0) return (changed, problems);
        try
        {
            if (Blocks.RenameQuests(projectDir, names) is { } sync)
            {
                changed.Add("Your blocks");
                if (!sync.Written) problems.Add(sync.Message);
            }
        }
        catch (InvalidOperationException ex)
        {
            if (names.Keys.Any(name => Text(Blocks.Path(projectDir)).Contains($"\"{name}\"", StringComparison.Ordinal)))
                problems.Add($"Any block that asks for it still has the old name: {ex.Message}");
        }
        foreach (var (id, talk) in Talks(projectDir))
        {
            var steps = Named(talk).Where(step => names.ContainsKey(step.Quest!)).ToList();
            if (steps.Count == 0) continue;
            foreach (var step in steps) step.Quest = names[step.Quest!];
            OwnTalks.Save(projectDir, id, talk.Write());
            changed.Add(OwnTalks.Shown(id));
        }
        foreach (var edit in Changed(projectDir))
        {
            var steps = Named(edit).Where(step => names.ContainsKey(step.Quest!)).ToList();
            if (steps.Count == 0) continue;
            foreach (var step in steps) step.Quest = names[step.Quest!];
            Conversations.Save(projectDir, edit.Flow, Conversations.Json(edit));
            changed.Add(Conversations.Shown(edit.Flow));
        }
        return (changed, problems);
    }

    internal static void Moved(string projectDir, IReadOnlyList<(string From, string To)> files, ModFileOutcome outcome)
    {
        var moved = files.Select(file => (file.To, Was: IdOf(file.From), Now: IdOf(file.To), file.From)).Where(file => file.Was is not null || file.Now is not null).ToList();
        if (moved.Count == 0) return;
        var renamed = moved.Where(file => file.Was is not null && file.Now is not null && file.Was != file.Now).ToList();
        foreach (var file in renamed)
            try
            {
                // (one made by hand has no name of its own yet, and goes on under the one its old file gave it)
                var quest = OwnQuests.Read(projectDir, file.Now!);
                if (quest.Key is { Length: > 0 }) continue;
                quest.Key = OwnQuests.KeyOf(projectDir, file.Was!);
                OwnQuests.Save(projectDir, file.Now!, quest);
            }
            catch (InvalidOperationException) { } // (said with the file)
        OwnQuestScript.Refresh(projectDir);
        var (changed, problems) = Follow(projectDir, renamed.ToDictionary(file => file.Was!, file => file.Now!, StringComparer.Ordinal));
        if (changed.Count > 0) outcome.Done.Add($"{string.Join(", ", changed)} {(changed is [var only] && only.EndsWith(OwnTalks.Suffix, StringComparison.Ordinal) ? "follows" : "follow")} the new {(renamed.Count == 1 ? "name" : "names")}.");
        foreach (string problem in problems)
            foreach (var file in renamed) outcome.Add(problem, file.To, file.From);
        foreach (var (to, was, _, from) in renamed)
            if (Scripts(projectDir, was!) is { Count: > 0 } users)
                outcome.Add($"{(users.Count == 1 ? "It is" : "They are")} still asked for as {was} by {string.Join(", ", users)}. Change the name there too, or put it back.", to, from);
    }

    internal static void Deleted(string projectDir, IReadOnlyList<string> gone, ModFileOutcome outcome)
    {
        string folder = $"{ModOverlay.Folder}/{OwnQuests.Folder}/";
        bool all = gone.Any(path => path.EndsWith('/') && folder.StartsWith(path, StringComparison.Ordinal));
        var names = gone.Select(IdOf).OfType<string>().ToList();
        if (names.Count == 0 && !all) return;
        // Only the script Forge wrote still knows what was in the files.
        var keys = Regex.Matches(Text(OwnQuestScript.Path(projectDir)), @"^  ""(\w+)"": quest\(""(\w+)""", RegexOptions.Multiline)
            .ToDictionary(found => found.Groups[1].Value, found => found.Groups[2].Value, StringComparer.Ordinal);
        if (all) names.AddRange(keys.Keys.Except(names).ToList());
        OwnQuestScript.Refresh(projectDir);
        foreach (string name in names)
            if (Of(projectDir, name, keys.GetValueOrDefault(name), maps: true) is { Count: > 0 } users)
                outcome.Add($"{string.Join(", ", users)} still {(users.Count == 1 ? "asks" : "ask")} for it. Choose another quest there, or none.", OwnQuests.Shown(name));
    }

    /// <summary>Files were put back under their old names.</summary>
    /// <param name="moved">Where each is now, by where it was a moment ago, in <c>mod/</c>.</param>
    internal static void PutBack(string projectDir, IReadOnlyDictionary<string, string> moved)
    {
        var quests = moved.Select(pair => (Then: OwnQuests.IdOf(pair.Key), Now: OwnQuests.IdOf(pair.Value))).ToList();
        if (quests.All(quest => quest.Now is null)) return;
        OwnQuestScript.Refresh(projectDir);
        Follow(projectDir, quests.Where(quest => quest.Then is not null && quest.Now is not null).ToDictionary(quest => quest.Then!, quest => quest.Now!, StringComparer.Ordinal));
    }

    static string? IdOf(string path) => path.StartsWith(ModOverlay.Folder + "/", StringComparison.Ordinal) ? OwnQuests.IdOf(path[(ModOverlay.Folder.Length + 1)..]) : null;
}
