using System.Text.Json;
using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>What the Inspector says of a file of the author's work (<see cref="ModFiles"/>), in place of its text.</summary>
/// <param name="Lines">What it holds and what the mod does with it.</param>
/// <param name="Problems">What keeps it, or a part of it, out of the mod.</param>
public sealed record ModFileSummary(IReadOnlyList<string> Lines, IReadOnlyList<string> Problems)
{
    /// <param name="dump">The project's dump, to look its name up in; null when there is none.</param>
    public static ModFileSummary Of(string projectDir, ModFile file, DumpFolder? dump)
    {
        var lines = new List<string>();
        var problems = new List<string>();
        if (NameProblem(file, dump) is { } unknown) problems.Add(unknown);
        try { Tell(projectDir, file, dump, lines, problems); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or InvalidOperationException or JsonException)
        {
            problems.Add(ex.Message);
        }
        return new ModFileSummary(lines, problems);
    }

    /// <summary>
    /// Why a file whose name says what it changes changes nothing: the game has no conversation or actor of that name. Null
    /// for one the game has, and for every other file.
    /// </summary>
    public static string? NameProblem(ModFile file, DumpFolder? dump)
    {
        if (dump is null || file.Kind is not (ModFileKind.Conversation or ModFileKind.Character or ModFileKind.Look)) return null;
        // (as the export looks them up: Windows would take npc_mido for Npc_Mido)
        if (file.Kind == ModFileKind.Conversation)
            return EventScripts.Discover(dump).Any(flow => flow.Name == file.Name) ? null
                : $"The game has no conversation called {file.Name}, so an export leaves these changes out.";
        bool pack = CharacterEdits.ValidName(file.Name)
            && dump.Files("Pack/Actor", file.Name + ".pack*").Any(path => path[(path.LastIndexOf('/') + 1)..].Split('.')[0] == file.Name);
        if (pack || file.Kind == ModFileKind.Look && ActorLooks.Row(dump, "ActorInfo", file.Name) is not null) return null;
        return $"The game has no actor called {file.Name}, so "
            + (file.Kind == ModFileKind.Look ? "nothing in the game wears this look." : "an export leaves these changes out.");
    }

    /// <summary>What is said of an own actor whose scene is gone.</summary>
    public static string NoScene(string actor) => $"{OwnActors.Folder}/{actor}/{actor}.tscn is not there, so {actor} cannot be opened or placed in a map.";

    static void Tell(string projectDir, ModFile file, DumpFolder? dump, List<string> lines, List<string> problems)
    {
        switch (file.Kind)
        {
            case ModFileKind.Conversation:
                var (talk, unread) = Conversations.Read(projectDir, file.Name);
                problems.AddRange(unread);
                lines.Add($"Your changes to the game's conversation {file.Name}: "
                    + (talk.IsEmpty ? "none yet." : string.Join(", ", new[]
                    {
                        talk.Talks.Count == 0 ? talk.Steps.Count > 0 ? Count(talk.Steps.Count, "changed step") : "" : $"steps of yours at {Count(talk.Steps.Select(step => new TalkSpot(TalkAt.Step, step.Step)).Concat(talk.Talks.Select(item => item.At)).Distinct().Count(), "place")}",
                        talk.Here.Count > 0 ? $"{Count(talk.Here.Count, "text")} of your own" : "", talk.Values.Count > 0 ? $"{Count(talk.Values.Count, "step")} of the game's with other values" : "", talk.Texts.Count > 0 ? $"{Count(talk.Texts.Count, "text")} written over" : "",
                    }.Where(part => part.Length > 0)) + "."));
                break;
            case ModFileKind.Talk:
                var own = OwnTalks.Read(projectDir, file.Name);
                var steps = own.All().ToList();
                lines.Add($"A conversation of your own: {Count(steps.Count, "step")}, {Count(steps.Count(step => step.Do == TalkDo.Ask), "question")}.");
                if (own.Characters is { Count: > 0 } sayers) lines.Add($"Said by the game's {string.Join(", ", sayers)}.");
                if (own.Maps is { Count: > 0 } maps) lines.Add($"Can start by itself in {string.Join(", ", maps)}.");
                var users = OwnTalkUsers.Of(projectDir, file.Name);
                if (users.Count > 0) lines.Add($"Named by {string.Join(", ", users)}.");
                else if (own.Characters is not { Count: > 0 }) lines.Add("Nobody says it yet: give it to a character, or start it from a script or a block.");
                problems.AddRange(OwnTalkCheck.Problems(own, TalkWorld.Of(projectDir, dump)).Where(problem => problem.Stops)
                    .Select(problem => $"An export leaves it out: {OwnTalkExport.Where(own, problem.Step)}{problem.Text}"));
                break;
            case ModFileKind.Character:
                var (trees, left) = CharacterEdits.Read(projectDir, file.Name);
                problems.AddRange(left);
                lines.Add($"Your changes to what the game's {file.Name} does: {Count(trees.Sum(tree => tree.Changes.Count), "value")}.");
                break;
            case ModFileKind.Look:
                var look = ActorLooks.Read(projectDir, file.Name);
                lines.Add($"How {file.Name} looks: " + (look.Model is { } model ? $"as the game's {model}." : look.Mesh is { } mesh ? $"your own mesh, {mesh.File}."
                    : $"{Count(look.Skin.Count, "picture")} of your own, in {ActorLooks.Folder}/{file.Name}/."));
                break;
            case ModFileKind.Actor:
                var actor = OwnActors.Read(projectDir, file.Name);
                lines.Add($"An actor of your own, made from the game's {actor.From}. Its name in Blocks and scripts is {file.Name}, as its folder's.");
                if (actor.Name.Length > 0) lines.Add($"The player reads its name as {actor.Name}.");
                if (actor.Talk.Length > 0) lines.Add($"Says your conversation {actor.Talk}.");
                lines.Add("Open its scene and select its root to change it in the Inspector.");
                if (!File.Exists(OwnActors.Disk(projectDir, file.Name, file.Name + ".tscn"))) problems.Add(NoScene(file.Name));
                break;
            case ModFileKind.Item:
                var item = OwnItems.Read(projectDir, file.Name);
                lines.Add($"An item of your own, made from the game's {item.From}. Its name in Forge and in scripts is {file.Name}, as its folder's.");
                if (item.Name.Length > 0) lines.Add($"The player reads its name as {item.Name}.");
                break;
            case ModFileKind.Light:
                var light = OwnLights.Read(projectDir, file.Name);
                lines.Add($"A light of your own, made from that of the game's {light.From}: {Count(light.Count, "value")} changed.");
                lines.Add(OwnLightUsers.Maps(projectDir, file.Name) is { Count: > 0 } lit ? $"It is the light of {string.Join(", ", lit)}."
                    : "No map has it yet: open one, select its first node, and choose it at Looks like.");
                break;
            case ModFileKind.LinkLook:
                var link = LinkLooks.Read(projectDir, problems);
                lines.Add(link.Values.All(part => part.IsEmpty) ? "How Link looks: as in the game." : "How Link looks: " + string.Join(", ", LinkLooks.Parts
                    .Where(part => link.TryGetValue(part.Key, out var said) && !said.IsEmpty).Select(part => part.Label)) + " not as in the game.");
                break;
            case ModFileKind.Shop:
                var (map, list) = Shops.Split(file.Name);
                string changed = Count(Shops.Read(projectDir, file.Name, problems).Count, "of its goods", "of its goods");
                lines.Add(map.Length == 0 ? $"Your changes to what the game's shop {list} sells: {changed}. They are the shop's, so every placement of its shopkeeper in the game's maps has them. "
                        + "A shopkeeper you add to a map has them too, until you change something in that shop. You also find them on a shopkeeper placed in a map."
                    : Shops.Shared(projectDir, file.Name) ? $"The shopkeepers you added to {map} keep the game's shop {list}, with its goods and its stock."
                    : $"The shop of the shopkeepers you added to {map}, which is apart from the game's shop {list}: {changed} are not the game's. You also find it on the shopkeeper in the map.");
                break;
            case ModFileKind.Quest:
                var quest = OwnQuests.Read(projectDir, file.Name);
                lines.Add($"A quest of your own, with {Count(quest.Steps.Count, "step")}. Its name in Forge and in scripts is {file.Name}, as its file's.");
                var movers = OwnQuestUsers.Of(projectDir, file.Name);
                lines.Add(movers.Count > 0 ? $"Named by {string.Join(", ", movers)}."
                    : $"Nothing moves it yet: add \"A quest to move on\" to a conversation or \"move a quest on\" to a rule in Blocks, or call quests.advance(\"{file.Name}\", \"a step\") in a script.");
                problems.AddRange(OwnQuestCheck.Problems(projectDir, file.Name, quest, OwnQuests.All(projectDir)).Where(problem => problem.Stops)
                    .Select(problem => $"An export leaves it out: {OwnQuestCheck.Where(quest, problem.Step)}{problem.Text}"));
                break;
            case ModFileKind.Script:
                TellScript(projectDir, file, lines, problems);
                break;
            case ModFileKind.Blocks:
                var blocks = Blocks.Read(projectDir);
                lines.Add($"Forge writes this script from the mod's blocks ({Count(blocks.Rows.Count + blocks.AllRules.Count, "rule")}). Change them in Blocks: "
                    + "a script changed by hand is kept, but no longer follows them.");
                break;
            case ModFileKind.Cutscenes:
                lines.Add($"Forge writes this script from the mod's cutscenes ({Cutscenes.Read(projectDir).Scenes.Count}). Change them in the Cutscenes tab: "
                    + "a script changed by hand is kept, but no longer follows them.");
                break;
            case ModFileKind.Flags:
                var flags = ProjectFlags.Read(projectDir);
                problems.AddRange(flags.Problems);
                lines.Add($"The flags your mod adds: {(flags.Flags.Count == 0 ? "none yet" : string.Join(", ", flags.Flags.Take(12).Select(flag => flag.Name)))}"
                    + (flags.Flags.Count > 12 ? $" and {flags.Flags.Count - 12} more." : "."));
                break;
            case ModFileKind.Texts:
                var (texts, wrong) = TextEdits.Read(projectDir);
                problems.AddRange(wrong);
                lines.Add($"{Count(texts.Count, "text")} of the game written over: names of places, screens and items.");
                break;
            case ModFileKind.Prefab:
                var recipe = PrefabRecipes.Load(System.IO.Path.Combine(projectDir, file.Path));
                lines.Add($"The building {recipe.Name}: " + (recipe.Variants.Count == 0 ? "no parts" : string.Join(", ", recipe.Variants.Select(variant =>
                    $"{Count(variant.Parts.Count(part => part.On), "part")} from {variant.Map}")) + "."));
                break;
            default:
                TellText(file, lines, problems);
                break;
        }
    }

    static void TellScript(string projectDir, ModFile file, List<string> lines, List<string> problems)
    {
        string? start = ModScripts.EntryOf(projectDir);
        if (file.Name == start)
        {
            lines.Add("The game starts your mod's scripts here.");
            return;
        }
        var imports = ScriptImports.ImportersOf(projectDir, file.Name);
        if (imports.Count > 0) lines.Add($"Imported by {string.Join(", ", imports)}.");
        if (!ScriptImports.Running(projectDir).Contains(file.Name))
            problems.Add("The game does not run it: " + (start is null ? $"{OwnManifest.Shown} names no entry." : $"it runs {start} and what that imports."));
    }

    static void TellText(ModFile file, List<string> lines, List<string> problems)
    {
        string folder = file.Name.Split('/')[0];
        if (folder == Conversations.Folder)
            problems.Add($"Forge does not read this file, and an export leaves it out. A conversation's changes are "
                + $"{ModOverlay.Folder}/{Conversations.Folder}/<conversation>{Conversations.Suffix}, directly in that folder.");
        else if (folder == CharacterEdits.Folder)
            problems.Add($"Forge does not read this file. A character's changes are "
                + $"{ModOverlay.Folder}/{CharacterEdits.Folder}/<actor>{CharacterEdits.Suffix}, directly in that folder.");
        else if (folder == OwnTalks.Folder)
            problems.Add($"Forge does not read this file, and an export leaves it out. A conversation of your own is "
                + $"{ModOverlay.Folder}/{OwnTalks.Folder}/<name>{OwnTalks.Suffix}, directly in that folder: {OwnTalkUsers.NameRule}.");
        else if (folder == Shops.Folder)
            problems.Add($"Forge does not read this file, and an export leaves it out. The changes of a shop are "
                + $"{ModOverlay.Folder}/{Shops.Folder}/<shop>.json, directly in that folder: Forge makes the file as you change a shop on its shopkeeper.");
        else lines.Add(file.Name switch
        {
            LongshotManifest.Toml => "Your own manifest. The mod's copy of it also gets what Forge's parts of the mod need; this file is never changed.",
            LongshotManifest.Json => "Your own manifest, for a Longshot that reads mod.json.",
            ModScripts.SettingsFile => "What the Forge tab keeps: the permissions ticked there. An export writes them into the manifest, not this file.",
            "README.md" => "What each folder here is for. It is not in the mod.",
            _ => "An export copies it into the mod as it is.",
        });
    }

    static string Count(int count, string what, string? many = null) => $"{count} {(count == 1 ? what : many ?? what + "s")}";
}
