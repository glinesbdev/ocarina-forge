namespace OcarinaForge.Project;

/// <summary>
/// An own item that lies on the ground in a map. In the editor it is the scene in the item's folder, placed like any actor's; in the
/// game it is the pickup that gives the item (<see cref="OwnItemDrops"/>), taken once and then gone for good, or there again after
/// a load where the author wants that (<see cref="KeptPlacements"/>).
/// </summary>
public static class OwnItemGround
{
    public static string Scene(string id) => OwnItems.Files.Scene(id);

    /// <summary>The item a scene is of, or null.</summary>
    public static string? IdOf(string scene) =>
        scene.Split('/') is ["res:", "", OwnItems.Folder, var id, _] && OwnIds.Valid(id) && scene == Scene(id) ? id : null;
}
