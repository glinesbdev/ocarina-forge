using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>
/// Actors' schedules as a mod made from the project would have them: the game's, with the project's edited copies of
/// the files in <c>mod/data/</c>. Hand-written patches, replaced files, and scripts in the mod folder are not read.
/// </summary>
public sealed class ProjectSchedules(DumpFolder dump, string projectDir)
{
    readonly Dictionary<string, ActorSchedule> _read = new(StringComparer.Ordinal);

    public ActorSchedule Read(string actor)
    {
        if (!_read.TryGetValue(actor, out var found))
            _read.Add(actor, found = ActorSchedule.Read(dump, actor, Edited));
        return found;
    }

    /// <summary>What makes an actor whose schedule never walks a rail walk one.</summary>
    public string HowToWalk(string actor) => ActorSchedule.FileOf(dump, actor, Edited) is { } file
        ? $"To make it walk, use \"Edit a game file\" on {file} and set its action to Wander1 "
            + $"(ActionType {Murmur3.Hash32("Wander1")}), or use Longshot's patrol in a script."
        : "It names no schedule to edit.";

    object? Edited(string path) => DataEdits.Edited(dump, ModOverlay.Path(projectDir), path);
}
