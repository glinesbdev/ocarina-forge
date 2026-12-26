namespace OcarinaForge.Project;

public static partial class ModParts
{
    // (the changed conversations of the game go in by ModOverlay: they read and add flags, and give way to the author's own flow patches)
    static readonly IModPart[] Dialogue = [new TextsPart(), new OwnTalkExport()];
}

/// <summary>The Game texts page's words over the game's own texts (an area's name, a screen's text).</summary>
sealed class TextsPart : IModPart
{
    public ModTurn Turn => ModTurn.AfterOwnFiles;
    public bool Any(string projectDir) => File.Exists(TextEdits.File(projectDir));
    public void Add(ModBuild mod) =>
        mod.Files.AddRange(TextEdits.Collect(mod.Dump, mod.ProjectDir, tags: mod.Current, mod.Warnings));
}
