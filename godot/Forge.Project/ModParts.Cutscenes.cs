namespace OcarinaForge.Project;

public static partial class ModParts
{
    // (the author's own cutscenes are scripts in mod/src and events ModOverlay adds: they add flags)
    static readonly IModPart[] Cutscenes = [new GameCutscenesPart()];
}

/// <summary>The game's own cutscenes whose cameras were changed on the Cutscenes tab: only the changes, as asset patches.</summary>
sealed class GameCutscenesPart : IModPart
{
    public string NeedsContentAs => "Your changes to the game's cutscenes";
    public bool Any(string projectDir) => GameCutscenes.Changed(projectDir).Count > 0;
    public void Add(ModBuild mod) =>
        mod.Files.AddRange(GameCutscenes.Collect(mod.Dump, mod.ProjectDir, mod.Files.Select(file => file.Path), mod.Warnings));
}
