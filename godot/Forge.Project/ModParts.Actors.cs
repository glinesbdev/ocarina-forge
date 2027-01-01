namespace OcarinaForge.Project;

public static partial class ModParts
{
    // (the clips made in Godot's animation editor come after the looks, from the add-on: GodotModParts.cs)
    static readonly IModPart[] Actors = [new BehaviourPart(), new LooksPart(), new LinkLookPart(), new LentWalkPart(), new OwnActorPart(), new DaysPart()];
}

/// <summary>
/// The project's changes to actors' behaviour trees, as changed files of the actors' packs, by Longshot's pack-member
/// rule. (An earlier export wrote them as a content module, which crashed the game: see docs/formats/behaviour-and-logic.md.)
/// </summary>
sealed class BehaviourPart : IModPart
{
    const string Shown = $"{ModOverlay.Folder}/{CharacterEdits.Folder}";

    public ModTurn Turn => ModTurn.AfterTalk;
    public bool Any(string projectDir) => CharacterEdits.Changed(projectDir).Count > 0;
    public void Add(ModBuild mod)
    {
        if (!mod.Current)
            mod.Warnings.Add($"{Shown}: changes to actors are not exported. The Longshot that "
                + "reads this mods folder does not take a file by its place in a pack.");
        else if (mod.Copies is null)
            mod.Warnings.Add($"{Shown}: changes to actors are not exported, because Use game files "
                + "where patches cannot is off. They are written as a changed copy of the game's behaviour tree.");
        else mod.Copies.AddRange(CharacterExport.Collect(mod.Dump, mod.ProjectDir, mod.Warnings));
    }
}

/// <summary>The looks of the game's actors: another game model, the mod's pictures, or the author's own mesh.</summary>
sealed class LooksPart : IModPart
{
    public string NeedsContentAs => $"Your looks ({ActorLooks.Folder})";
    public bool Any(string projectDir) => ActorLooks.Actors(projectDir).Count > 0;
    public void Add(ModBuild mod)
    {
        var looks = ActorLooks.Collect(mod.Dump, mod.ProjectDir, mod.Warnings, LinkLooks.Changed(mod.Dump, mod.ProjectDir));
        mod.Files.AddRange(looks.Files);
        mod.Actors.AddRange(looks.Changes);
    }
}

/// <summary>How Link looks: the colour of his clothes, the author's pictures, another of the game's models for the grown-up.</summary>
sealed class LinkLookPart : IModPart
{
    public string NeedsContentAs => $"The looks of Link ({LinkLooks.Shown})";
    public bool Any(string projectDir) => LinkLooks.Any(projectDir);
    public void Add(ModBuild mod)
    {
        var link = LinkLooks.Collect(mod.Dump, mod.ProjectDir, mod.Warnings);
        mod.Files.AddRange(link.Files);
        mod.Actors.AddRange(link.Changes);
    }
}
