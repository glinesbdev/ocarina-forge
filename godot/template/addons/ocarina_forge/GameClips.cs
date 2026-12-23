using Godot;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>
/// Puts the game's clips on a model's AnimationPlayer when someone needs them. The model's scene does not name them, so
/// a map that places it opens without reading them (<see cref="ModelClips"/>).
/// </summary>
public static class GameClips
{
    /// <summary>The library the game's clips are, on the player; a person's own are <see cref="ActorAnimations.Library"/>.</summary>
    const string Library = "";

    /// <summary>The node that keeps the clips out of the scene's file while the editor has it open.</summary>
    const string Keeper = "ForgeClipsKeeper";

    /// <summary>Puts them on this player of the model scene, when the model has any and the player has no such library.</summary>
    public static void Attach(AnimationPlayer? player, string scene)
    {
        if (player is null || player.HasAnimationLibrary(Library)) return;
        string path = ModelClips.LibraryOf(scene);
        if (ResourceLoader.Exists(path) && ResourceLoader.Load<AnimationLibrary>(path) is { } clips)
            player.AddAnimationLibrary(Library, clips);
    }

    /// <summary>
    /// Shows a model scene's clips in the editor's Animation panel, when that is what this open scene is. Saving the
    /// scene does not write them into it. Returns the scene's player.
    /// </summary>
    public static AnimationPlayer? Show(Node? root)
    {
        var player = root?.FindChildren("*", "AnimationPlayer", true, false).OfType<AnimationPlayer>().FirstOrDefault();
        if (root is null || player is null || !IsModel(root.SceneFilePath)) return player;
        bool had = player.HasAnimationLibrary(Library);
        Attach(player, root.SceneFilePath);
        if (had || !player.HasAnimationLibrary(Library) || root.HasNode(Keeper)) return player;
        // Without an owner it is not part of the scene: the Scene dock does not list it and saving leaves it out.
        var keeper = new Node { Name = Keeper };
        keeper.SetScript(ResourceLoader.Load<Script>("res://addons/ocarina_forge/clips_keeper.gd"));
        keeper.Set("player", player);
        root.AddChild(keeper);
        return player;
    }

    static bool IsModel(string scene) => scene.StartsWith("res://models/", StringComparison.Ordinal)
        && scene.EndsWith(".tscn", StringComparison.Ordinal);
}
