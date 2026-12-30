using Godot;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

// What an import says about where it is, for the editor that started it (ProjectImport). The builder does not ask.
public static partial class ProjectEmitter
{
    /// <summary>What a map goes through, each with how much of a map's time has gone when it begins, in percent.</summary>
    enum Stage { Reading = 0, Terrain = 28, Converting = 30, Comparing = 56, Writing = 58, Scenes = 92, End = 100 }

    static bool s_tells;
    static ImportStep? _at;

    static void Tell(string message, int done, int total)
    {
        var step = new ImportStep(message, done, total);
        if (!s_tells || step == _at) return;
        _at = step;
        GD.Print(step.Line);
    }

    /// <summary>Says how far a stage of a map is, or of the models that are no map's.</summary>
    /// <param name="whose">The map as the author knows it.</param>
    static void Tell(string whose, Stage stage, int part = 0, int parts = 0)
    {
        if (!s_tells || _at is null) return;
        var stages = Enum.GetValues<Stage>();
        int from = (int)stage, to = (int)stages[Array.IndexOf(stages, stage) + 1];
        string count = parts > 0 ? $" {Math.Min(part + 1, parts)} of {parts}" : "";
        var step = _at with
        {
            Message = $"{whose}: " + stage switch
            {
                Stage.Reading => $"reading model{count}.",
                Stage.Terrain => "reading its ground and foliage.",
                Stage.Converting => $"converting texture{count}.",
                Stage.Comparing => "comparing it with the project.",
                Stage.Writing => $"writing file{count}.",
                _ => "writing its scenes.",
            },
            Percent = parts > 0 ? from + (to - from) * part / parts : from,
        };
        if (step == _at) return;
        _at = step;
        GD.Print(step.Line);
    }
}
