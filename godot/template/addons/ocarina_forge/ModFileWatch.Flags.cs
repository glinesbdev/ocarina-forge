using Godot;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>How long a flag of the project's keeps its value.</summary>
internal enum FlagStay
{
    /// <summary>There is no such flag.</summary>
    None = -1,
    /// <summary>Until the game quits.</summary>
    Session = 0,
    Kept = 1,
    Resets = 2,
}

/// <summary>Flags that come with a change of a scene, as one step to undo.</summary>
internal partial class ModFileWatch
{
    internal static FlagStay Stay(ProjectFlag? flag) => flag is null ? FlagStay.None : flag.Kept ? FlagStay.Kept : flag.Resets ? FlagStay.Resets : FlagStay.Session;

    /// <summary>
    /// Makes an on/off flag, takes one out or changes how long it stays, unless something else has changed it since: that is not to be
    /// lost. A step to undo has it both ways, so it is a method Godot can call.
    /// </summary>
    public void PutFlag(string name, int to, int from)
    {
        string project = ProjectSettings.GlobalizePath("res://"), file = $"{ModOverlay.Folder}/{ProjectFlags.FileName}";
        try
        {
            var now = ProjectFlags.Read(project).Flags.Find(flag => flag.Name == name);
            if (Stay(now) == (FlagStay)to) return;
            // (only one that is as it was made goes again)
            if (Stay(now) != (FlagStay)from || (to == (int)FlagStay.None && now != With(new ProjectFlag(name), from)))
            {
                Tell($"The flag {name} was changed since, so it is left as it is in {file}.");
                return;
            }
            if (to == (int)FlagStay.None) ProjectFlags.Remove(project, name);
            else ProjectFlags.Put(project, With(now ?? new ProjectFlag(name), to));
            Changed($"res://{file}");
            if (to > (int)FlagStay.Session && KeptFlags.ChangedByHand(project))
                Tell($"{ModOverlay.Folder}/src/{KeptFlags.Generated} was changed by hand, so it was left as it is and does not see to {name}. "
                    + "Delete it and save the flag again in the Flags dock to have it written anew.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException) { Tell($"{file}: {ex.Message}"); }

        static ProjectFlag With(ProjectFlag flag, int stay) => flag with { Kept = stay == (int)FlagStay.Kept, Resets = stay == (int)FlagStay.Resets };
    }
}
