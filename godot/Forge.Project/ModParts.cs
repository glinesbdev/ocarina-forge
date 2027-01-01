namespace OcarinaForge.Project;

/// <summary>When a part's turn comes in an export. Within a turn the parts go in the order of <see cref="ModParts.All"/>.</summary>
public enum ModTurn
{
    /// <summary>Before the author's own files in <c>mod/</c> are gathered.</summary>
    BeforeOwnFiles,

    /// <summary>With the author's own files and the project's flags in the mod, before the conversations.</summary>
    AfterOwnFiles,

    /// <summary>With the conversations and the author's cutscenes in the mod too, and its pictures.</summary>
    AfterTalk,

    /// <summary>
    /// With the maps' changes in the mod, last: the usual one. Only now is it known whether Forge can write a content
    /// module (<see cref="ModBuild.NoContent"/>), and only now is a change of an actor taken (<see cref="ModBuild.Actors"/>).
    /// </summary>
    AfterMaps,
}

/// <summary>One export, as a part finds it when its turn comes: what it may read, and what it adds to.</summary>
/// <param name="id">The mod's ID, which the names Longshot gives a mod's own things are made of.</param>
/// <param name="current">The Longshot that reads the mod is a current one, which takes <c>mod.toml</c>.</param>
public sealed class ModBuild(DumpFolder dump, string projectDir, string id, bool current,
    List<(string Path, byte[] Data)> files, List<string> warnings)
{
    public DumpFolder Dump => dump;
    public string ProjectDir => projectDir;
    public string Id => id;
    public bool Current => current;

    /// <summary>What the player reads as the mod's name. Its ID in words when the export gives no other.</summary>
    public string Name { get; init; } = ExportOptions.Words(id);

    /// <summary>The mod's files so far. A part sees which paths are taken, and adds its own.</summary>
    public List<(string Path, byte[] Data)> Files => files;

    /// <summary>What the author is told, in the order it is added.</summary>
    public List<string> Warnings => warnings;

    /// <summary>
    /// Changed copies of the game's files, for what no patch can say. Null when the mod is to hold none, and after the
    /// maps, when the copies are in the mod already: the part then says what it leaves out.
    /// </summary>
    public List<GameCopy>? Copies { get; init; }

    /// <summary>Changes of the game's actors: all that is said of one actor becomes one <c>changeActor</c>.</summary>
    public List<ActorChange> Actors { get; } = [];

    /// <summary>
    /// The mod's own conversations (<see cref="OwnTalks"/>), each with the name of the row that starts it in the game's
    /// table of events. They are in before the maps, so a part whose turn is after can give an actor one.
    /// </summary>
    public Dictionary<string, string> Talks { get; init; } = new(StringComparer.Ordinal);

    /// <summary>The author's swords and shields that Link is handed somewhere, by their ids: each needs what he then holds up (<see cref="GearHeld"/>).</summary>
    public SortedSet<string> HeldUp { get; init; } = new(StringComparer.Ordinal);

    /// <summary>What the mod changes in each of the game's maps, by the map's file. Known after the maps.</summary>
    public IReadOnlyDictionary<string, LongshotPackage.BankChanges> Banks { get; init; } = new Dictionary<string, LongshotPackage.BankChanges>();

    /// <summary>What the maps' scenes say of their light (<see cref="LightPart"/>).</summary>
    public IReadOnlyList<MapLightNodes> Lights { get; init; } = [];

    /// <summary>The shops of the mod's own (<see cref="Project.OwnShops"/>), whose shopkeepers' placements have their names already.</summary>
    public IReadOnlyList<OwnShop> OwnShops { get; init; } = [];

    /// <summary>The placed characters with a day of the author's (<see cref="CharacterDay"/>), as the maps' scenes have them.</summary>
    public IReadOnlyList<PlacedDay> Days { get; init; } = [];

    /// <summary>What the mod has of shops, once their part's turn was (<see cref="ShopExport"/>). The actors that keep them come after it.</summary>
    public ShopPlan Shops { get; set; } = ShopPlan.None;

    /// <summary>What the manifest has to say. <see cref="ModOverlay.AddContent"/> and <see cref="ModOverlay.AddScript"/> return the next one.</summary>
    public ModManifest Manifest { get; set; } = new();

    /// <summary>Why Forge cannot write a content module into this mod, or null when it can. Known after the maps.</summary>
    public string? NoContent { get; init; }
}

/// <summary>
/// Something of the project that goes into the mod, and needs nothing of the export but a <see cref="ModBuild"/>. A new
/// feature is one of these in a file of its own, named in its area's list (<c>ModParts.&lt;Area&gt;.cs</c>).
/// </summary>
public interface IModPart
{
    ModTurn Turn => ModTurn.AfterMaps;

    /// <summary>
    /// For a part that is nothing without Forge's content module: its name in "... are left out: why", such as "Your looks
    /// (looks)". Null for any other.
    /// </summary>
    string? NeedsContentAs => null;

    /// <summary>Whether the project has any of it. Without, the part is passed over and nothing is said.</summary>
    bool Any(string projectDir);

    /// <summary>The same, for a part that may have some without a file of the author's: what the maps of this export have.</summary>
    bool Any(ModBuild mod) => Any(mod.ProjectDir);

    void Add(ModBuild mod);
}

/// <summary>The parts of a mod, each area's in a file of its own, so that two areas never change the same list.</summary>
public static partial class ModParts
{
    /// <summary>
    /// Every part, in the order they go within a turn: it decides which of two files of one path is the mod's, and the
    /// order of the warnings.
    /// </summary>
    /// <param name="godot">The parts only the add-on can make, as they read Godot's own files. Their turn is after the maps.</param>
    public static IReadOnlyList<IModPart> All(IReadOnlyList<IModPart>? godot = null) =>
    [
        .. Items,
        .. Blocks,
        .. Quests,
        .. Dialogue,
        .. Actors,
        .. godot ?? [],
        .. Cutscenes,
        .. Audio,
        .. Visuals,
    ];

    /// <summary>Adds the parts whose turn it is to the mod, or says which of them it cannot hold.</summary>
    public static void Add(ModBuild mod, ModTurn turn, IReadOnlyList<IModPart>? godot = null)
    {
        foreach (var part in All(godot).Where(part => part.Turn == turn && part.Any(mod)))
            if (mod.NoContent is { } why && part.NeedsContentAs is { } name) mod.Warnings.Add($"{name} are left out: {why}.");
            else part.Add(mod);
    }
}
