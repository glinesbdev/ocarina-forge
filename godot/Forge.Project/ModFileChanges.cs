using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>What came of files the author renamed, moved or deleted.</summary>
public sealed class ModFileOutcome
{
    /// <summary>What Forge did about it, for the author to know.</summary>
    public List<string> Done { get; } = [];

    /// <summary>What no longer works, by the reason, with the files it is true of (as <c>mod/src/door.ts</c>).</summary>
    public List<(string Why, List<string> Files)> Problems { get; } = [];

    /// <summary>The files a reason names that were renamed or moved: where each was, by where it is now.</summary>
    public Dictionary<string, string> Back { get; } = new(StringComparer.Ordinal);

    internal void Add(string why, string file, string? was = null)
    {
        if (Problems.FirstOrDefault(problem => problem.Why == why).Files is { } files) files.Add(file);
        else Problems.Add((why, [file]));
        if (was is not null) Back[file] = was;
    }

    /// <summary>The problems in words, each with some of its files.</summary>
    public string Said => string.Join("\n\n", Problems.Select(problem =>
        string.Join("\n", problem.Files.Take(6)) + (problem.Files.Count > 6 ? $"\nand {problem.Files.Count - 6} more" : "") + "\n" + problem.Why));
}

/// <summary>
/// What follows when the author renames, moves or deletes files of the mod in Godot's FileSystem dock. A name is often what a
/// file is about (<see cref="ModFiles"/>), so nothing is stopped, but what no longer works is said at once. The imports of
/// scripts follow, and a script Forge writes itself is written again.
/// </summary>
public static class ModFileChanges
{
    /// <param name="files">Where each file was and is now, below the project's folder.</param>
    /// <param name="open">The scenes (<c>res://</c>) the editor has open and changes itself.</param>
    public static ModFileOutcome Moved(string projectDir, IReadOnlyList<(string From, string To)> files, DumpFolder? dump, IReadOnlySet<string>? open = null)
    {
        var outcome = new ModFileOutcome();
        string? entry = ModScripts.EntryOf(projectDir);
        var own = OwnManifest.Of(projectDir);
        string mod = ModOverlay.Folder + "/";
        // (a script Forge writes is written again at its own place, which is where the others go on importing it)
        var forges = files.Where(file => file.From.StartsWith(mod, StringComparison.Ordinal) && ScriptImports.IsGenerated(file.From[mod.Length..])).ToList();
        var others = files.Except(forges).ToList();
        bool Follows((string From, string To) file) => file.To.StartsWith(mod, StringComparison.Ordinal)
            && (ScriptImports.IsScript(file.To) || !ScriptImports.IsScript(file.From));
        var followed = others.Where(file => file.From.StartsWith(mod, StringComparison.Ordinal) && Follows(file))
            .ToDictionary(file => file.From[mod.Length..], file => file.To[mod.Length..], StringComparer.Ordinal);
        if (ScriptImports.Follow(projectDir, followed) is { Count: > 0 } changed)
            outcome.Done.Add($"The imports in {string.Join(", ", changed)} follow the new {(files.Count == 1 ? "name" : "names")}.");
        WriteAgain(projectDir, forges.Select(file => file.From), outcome);
        OwnQuestUsers.Moved(projectDir, others, outcome);
        OwnTalkUsers.Moved(projectDir, others, outcome);
        OwnItemUsers.Moved(projectDir, others, outcome, open);
        OwnMusic.Moved(projectDir, others, outcome);
        Blocks.SoundsMoved(projectDir, others, outcome);
        Blocks.PicturesMoved(projectDir, others, outcome);
        OwnLightUsers.Moved(projectDir, others, outcome, open);

        foreach (var (from, to) in others)
        {
            // (out of the mod, or no longer a script)
            if (ModFiles.Of(from)?.Kind == ModFileKind.Script && !Follows((from, to)))
                foreach (string user in ScriptImports.ImportersOf(projectDir, from[mod.Length..])) outcome.Add(Missing, mod + user);
            if (WhyNot(ModFiles.Of(from), ModFiles.Of(to)) is { } why) outcome.Add(why, to, from);
            else if (ModFiles.Of(to) is { } file && ModFileSummary.NameProblem(file, dump) is { } unknown) outcome.Add(unknown, to, from);
        }
        return outcome;

        string? WhyNot(ModFile? was, ModFile? now)
        {
            if (was is null || was.Path == now?.Path) return null;
            string name = was.Path.StartsWith(mod, StringComparison.Ordinal) ? was.Path[mod.Length..] : "";
            switch (was.Kind)
            {
                case ModFileKind.Script when name == entry:
                    return $"The game starts your mod's scripts at {entry}, so without it none of them run.";
                case ModFileKind.Script when name == own?.Content:
                    return $"Your {OwnManifest.Shown} names {name} as its content module, which is no longer there.";
                case ModFileKind.Script when now?.Kind != ModFileKind.Script:
                    return "It is no longer a script of the mod: one is a .ts, .tsx, .mts or .js file in mod/src.";
                case ModFileKind.Script when InFolder(name) && !InFolder(now.Name):
                    return "The game runs it as before, but the Forge tab opens only the scripts directly in mod/src, and only those tick the permissions they need.";
                case ModFileKind.Conversation when now?.Kind != ModFileKind.Conversation:
                    return $"Forge reads a conversation's changes only from {mod}{Conversations.Folder}/<conversation>{Conversations.Suffix}, so an export leaves these out.";
                case ModFileKind.Talk when now?.Kind != ModFileKind.Talk:
                    return $"Forge reads your own conversations only from {mod}{OwnTalks.Folder}/<name>{OwnTalks.Suffix}, {OwnTalkUsers.NameRule}, so an export leaves this one out.";
                case ModFileKind.Quest when now?.Kind != ModFileKind.Quest:
                    return $"Forge reads your own quests only from {mod}{ModFiles.Quests}/<name>.json, {OwnTalkUsers.NameRule}, so an export leaves this one out.";
                case ModFileKind.Shop when now?.Kind != ModFileKind.Shop || now.Name != was.Name:
                    return Shops.Split(was.Name) is { Owner.Length: > 0 } split
                        ? $"The file of a shop is named for it, so the shopkeepers you added to {split.Owner} have the goods of the game's shop {split.List} now."
                        : $"The changes of a shop are named for it, so the shop {was.Name} is as in the game now.";
                case ModFileKind.Item when now?.Kind != ModFileKind.Item:
                    return $"Forge reads your own items only from {OwnItems.Folder}/<name>/{OwnItems.File}, {OwnTalkUsers.NameRule}, so an export leaves this one out.";
                case ModFileKind.Light when now?.Kind != ModFileKind.Light:
                    return $"Forge reads your own lights only from {OwnLights.Folder}/<name>.json, {OwnTalkUsers.NameRule}, so a map that has it keeps its own light.";
                // (what becomes of a renamed folder of an actor's, OwnActorFiles says)
                case ModFileKind.Actor when now?.Kind != ModFileKind.Actor && Path.GetFileName(files.First(file => file.From == was.Path).To) != OwnActors.File:
                    return $"Forge reads your own actors only from {OwnActors.Folder}/<name>/{OwnActors.File}, so an export leaves this one out, wherever you placed it.";
                case ModFileKind.Character when now?.Kind != ModFileKind.Character:
                    return $"Forge reads a character's changes only from {mod}{CharacterEdits.Folder}/<actor>{CharacterEdits.Suffix}, so an export leaves these out.";
                case ModFileKind.Look when now?.Kind != ModFileKind.Look:
                    return $"Forge reads a look only from {ActorLooks.Folder}/<actor>.json, so an export leaves it out.";
                case ModFileKind.Look when Directory.Exists(ActorLooks.Images(projectDir, was.Name)) && !Directory.Exists(ActorLooks.Images(projectDir, now.Name)):
                    return $"Its pictures are still in {ActorLooks.Folder}/{was.Name}/. Rename that folder to {now.Name} too.";
                case ModFileKind.LinkLook:
                    return $"Forge reads how Link looks only from {was.Path}, so he looks as in the game now.";
                case ModFileKind.Flags or ModFileKind.Texts:
                    return $"Forge reads {(was.Kind == ModFileKind.Flags ? "the mod's flags" : "the texts of Game texts")} only from {was.Path}, so the mod has none of these now.";
                case ModFileKind.Prefab when now?.Kind != ModFileKind.Prefab:
                    return $"The Game Library lists only the buildings of {PrefabRecipes.Folder}/. Those already placed in a map stay.";
                case ModFileKind.TextFile when name == LongshotManifest.Toml:
                    return $"An export uses only {OwnManifest.Shown} as your own manifest. Without it Forge writes one.";
                case ModFileKind.TextFile when name == ModScripts.SettingsFile:
                    return $"The Forge tab keeps the permissions you ticked in {was.Path}, so none are ticked now.";
                default:
                    return null;
            }
        }
    }

    const string Missing = "It still imports a script that is not there, and at that the game stops the whole mod.";

    /// <summary>Whether a script is directly in <c>mod/src</c>.</summary>
    static bool InFolder(string script) => script.StartsWith(ModScripts.Folder + "/", StringComparison.Ordinal) && script.LastIndexOf('/') == ModScripts.Folder.Length;

    /// <param name="gone">The files, and the folders with a <c>/</c> at their end, below the project's folder.</param>
    public static ModFileOutcome Deleted(string projectDir, IReadOnlyList<string> gone)
    {
        var outcome = new ModFileOutcome();
        string mod = ModOverlay.Folder + "/", scripts = $"{mod}{ModScripts.Folder}/";
        // (a folder stands for what was in it)
        bool Gone(string path) => gone.Contains(path) || gone.Any(folder => folder.EndsWith('/') && path.StartsWith(folder, StringComparison.Ordinal));
        WriteAgain(projectDir, GeneratedScripts.Names
            .Select(name => scripts + name).Where(Gone), outcome);

        var names = gone.Where(path => path.StartsWith(mod, StringComparison.Ordinal) && path.Length > mod.Length).Select(path => path[mod.Length..]).ToList();
        var (changed, broken) = ScriptImports.Forget(projectDir, names);
        if (changed.Count > 0) outcome.Done.Add($"{string.Join(", ", changed)} no longer {(changed.Count == 1 ? "imports" : "import")} what was deleted.");
        foreach (string name in broken)
            outcome.Add(Missing, mod + name);
        OwnQuestUsers.Deleted(projectDir, gone, outcome);
        OwnTalkUsers.Deleted(projectDir, gone, outcome);
        OwnItemUsers.Deleted(projectDir, gone, outcome);
        OwnMusic.Deleted(projectDir, gone, outcome);
        OwnLightUsers.Deleted(projectDir, gone, outcome);
        if (ModScripts.EntryOf(projectDir) is { } entry && Gone(mod + entry) && ModScripts.Files(projectDir).Count > 0)
            outcome.Add($"The game starts your mod's scripts at {entry}, so without it none of them run.", mod + entry);
        return outcome;
    }

    /// <summary>What Forge makes scripts of.</summary>
    /// <param name="Script">The script the others import.</param>
    /// <param name="From">What it is made from, as said to the author, and how to be rid of it.</param>
    /// <param name="Again">Writes it again. False when the project has none of it, so that nothing needs the script.</param>
    sealed record Maker(string Script, string From, string ToBeRid, Func<string, bool> Again);

    static readonly Maker[] Makers =
    [
        new(Blocks.Generated, "blocks", "take the rules out in Blocks", project =>
        {
            var kept = Blocks.Read(project);
            if (kept.Rows.Count + kept.AllRules.Count == 0) return false;
            Blocks.Save(project, kept.Rows, kept.AllRules, kept.AllTunings);
            return true;
        }),
        new(Cutscenes.Generated, "cutscenes", "take the cutscenes out in the Cutscenes tab",
            project => Cutscenes.Read(project).Scenes.Count > 0 && Cutscenes.Refresh(project, needed: true)),
        new(TriggerAreas.Generated, "maps' trigger areas", "take the areas out of the maps",
            project => TriggerAreas.Read(project).Count > 0 && TriggerAreas.Refresh(project, needed: true)),
        new(PlacedSounds.Generated, "maps' sounds", "take the sounds out of the maps",
            project => PlacedSounds.Read(project).Count > 0 && PlacedSounds.Refresh(project, needed: true)),
        new(OwnScreens.Generated, "screens", "delete the scenes in ui",
            project => OwnScreens.Read(project).Count > 0 && OwnScreens.Refresh(project, needed: true)),
        new(OwnTalks.Generated, "conversations", "delete the files in mod/talks",
            project => OwnTalks.Ids(project).Count > 0 && OwnTalkScript.Refresh(project, needed: true)),
        new(OwnQuests.Generated, "quests", "delete the files in mod/quests",
            project => OwnQuests.Ids(project).Count > 0 && OwnQuestScript.Refresh(project, needed: true)),
        new(KeptFlags.Generated, "flags kept in the save or reset on load", "untick Kept in the save and Resets on load for each in Project flags, and take each \"first time\" out of your conversations", project =>
        {
            if (!KeptFlags.Any(project)) return false;
            // (the conversations' script may have written it already)
            KeptFlags.Refresh(project);
            return true;
        }),
    ];

    /// <summary>The script that is written with this one: a helper goes with the script that imports it.</summary>
    static string MainOf(string script) => script == Blocks.GeneratedHelpers ? Blocks.Generated
        : script == Cutscenes.GeneratedPlayer ? Cutscenes.Generated : script;

    /// <summary>
    /// Writes a script again that Forge makes from something of the project (<see cref="Makers"/>) and that is no longer at
    /// its place: other scripts import it, and the game stops the whole mod at one that is not there. A mod that has no
    /// blocks has no need of it.
    /// </summary>
    static void WriteAgain(string projectDir, IEnumerable<string> gone, ModFileOutcome outcome)
    {
        var scripts = gone.Select(path => MainOf(path[(path.LastIndexOf('/') + 1)..])).ToHashSet(StringComparer.Ordinal);
        foreach (var maker in Makers.Where(maker => scripts.Contains(maker.Script)))
        {
            string script = $"{ModScripts.Folder}/{maker.Script}";
            try
            {
                if (maker.Again(projectDir))
                    outcome.Done.Add($"Forge makes {script} from the mod's {maker.From}, so it wrote it again. To be rid of it, {maker.ToBeRid}.");
            }
            catch (InvalidOperationException ex) { outcome.Add($"Forge cannot write it again: {ex.Message}", $"{ModOverlay.Folder}/{script}"); }
        }
    }

    /// <summary>Puts files back where they were, and the imports with them. One whose old place is taken stays.</summary>
    /// <param name="back">Where each was, by where it is now.</param>
    /// <returns>Those that were put back, and why others were not.</returns>
    /// <param name="open">As for <see cref="Moved"/>.</param>
    public static (List<string> Back, List<string> Problems) PutBack(string projectDir, IReadOnlyDictionary<string, string> back, IReadOnlySet<string>? open = null)
    {
        var done = new List<string>();
        var problems = new List<string>();
        var moved = new Dictionary<string, string>(StringComparer.Ordinal);
        string mod = ModOverlay.Folder + "/";
        foreach (var (now, was) in back)
        {
            string from = Path.Combine(projectDir, now), to = Path.Combine(projectDir, was);
            // (a name that differs only in its case is the same file to Windows)
            if (File.Exists(to) && !string.Equals(now, was, StringComparison.OrdinalIgnoreCase)) problems.Add($"{was} is there again, so {now} stays.");
            else
                try
                {
                    RunJournal.Writing(from);
                    RunJournal.Writing(to);
                    // (an item's pictures are beside its file, and its folder has its name)
                    if (ModFiles.Of(was)?.Kind == ModFileKind.Item && Path.GetFileName(now) == OwnItems.File && !Directory.Exists(Path.GetDirectoryName(to)))
                        Directory.Move(Path.GetDirectoryName(from)!, Path.GetDirectoryName(to)!);
                    else
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                        File.Move(from, to);
                    }
                    done.Add(now);
                    if (now.StartsWith(mod, StringComparison.Ordinal) && was.StartsWith(mod, StringComparison.Ordinal)) moved[now[mod.Length..]] = was[mod.Length..];
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { problems.Add($"{now}: {ex.Message}"); }
        }
        ScriptImports.Follow(projectDir, moved);
        OwnQuestUsers.PutBack(projectDir, moved);
        if (moved.Values.Any(was => OwnTalks.IdOf(was) is not null)) OwnTalkScript.Refresh(projectDir);
        problems.AddRange(OwnTalkUsers.Follow(projectDir, moved.Select(pair => (Now: OwnTalks.IdOf(pair.Key), Was: OwnTalks.IdOf(pair.Value)))
            .Where(talk => talk.Now is not null && talk.Was is not null).ToDictionary(talk => talk.Now!, talk => talk.Was!, StringComparer.Ordinal)).Problems);
        foreach (var (now, was) in OwnItemUsers.Renamed(done.Select(file => (file, back[file])))) problems.AddRange(OwnItemUsers.Follow(projectDir, now, was, open).Problems);
        OwnLightUsers.Follow(projectDir, OwnLightUsers.Renamed(done.Select(file => (file, back[file]))), open);
        return (done, problems);
    }
}
