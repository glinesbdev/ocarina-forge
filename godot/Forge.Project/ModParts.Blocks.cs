namespace OcarinaForge.Project;

public static partial class ModParts
{
    static readonly IModPart[] Blocks = [new BlockTuningsPart(), new BlockSoundsPart(), new MarkerPicturesPart(), new PromptWordsPart()];
}

/// <summary>
/// The blocks' load-time changes of actors' data (most health, attack...): patches, and copies of the actor's file for
/// what a patch cannot say, which go into a pack by Longshot's pack-member rule (the current Longshot only).
/// </summary>
sealed class BlockTuningsPart : IModPart
{
    public ModTurn Turn => ModTurn.BeforeOwnFiles;
    public bool Any(string projectDir) => File.Exists(Blocks.Path(projectDir));
    public void Add(ModBuild mod) =>
        mod.Files.AddRange(BlockTunings.Collect(mod.Dump, mod.ProjectDir, mod.Warnings, mod.Current ? mod.Copies : null));
}
