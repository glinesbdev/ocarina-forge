using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>The parts of a mod that are read from Godot's own files, which only the add-on can: <see cref="ModParts.All"/> has their place.</summary>
internal static class GodotModParts
{
    public static readonly IModPart[] All = [new ClipsPart(), new ScreenPicturesPart()];
}

/// <summary>The clips made in Godot's animation editor, as the game's animation files.</summary>
internal sealed class ClipsPart : IModPart
{
    public string NeedsContentAs => $"Your clips ({ActorAnimations.Folder})";
    public bool Any(string projectDir) => ActorAnimations.Actors(projectDir).Count > 0;
    public void Add(ModBuild mod)
    {
        string builder = BuilderSetting.Entered(mod.ProjectDir);
        if (builder.Length == 0 || !LongshotBuilder.Has(builder, ActorAnimations.Command))
            builder = LongshotBuilder.Find(accept: found => LongshotBuilder.Has(found, ActorAnimations.Command))?.Program ?? "";
        var clips = AnimationExport.Collect(mod.Dump, mod.ProjectDir, builder, mod.Warnings);
        mod.Files.AddRange(clips.Files);
        mod.Actors.AddRange(clips.Changes);
    }
}
