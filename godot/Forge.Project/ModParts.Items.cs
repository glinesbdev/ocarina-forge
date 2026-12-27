namespace OcarinaForge.Project;

public static partial class ModParts
{
    static readonly IModPart[] Items = [new DataEditsPart(), new OwnItemPart(), new ShopPart()];
}

/// <summary>The game's data files the author edited (<c>mod/data</c>).</summary>
sealed class DataEditsPart : IModPart
{
    public ModTurn Turn => ModTurn.BeforeOwnFiles;
    public bool Any(string projectDir) => Directory.Exists(Path.Combine(ModOverlay.Path(projectDir), DataEdits.Folder));
    public void Add(ModBuild mod) =>
        mod.Files.AddRange(DataEdits.Collect(mod.Dump, ModOverlay.Path(mod.ProjectDir), mod.Warnings, mod.Copies));
}
