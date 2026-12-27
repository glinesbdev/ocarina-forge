namespace OcarinaForge.Project;

public static partial class ModParts
{
    // (the project's flags go in by ModOverlay, as the conversations after them have to know them)
    static readonly IModPart[] Quests = [new OwnQuestExport(), new NewGameExport()];
}
