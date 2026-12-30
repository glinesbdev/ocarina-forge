using OcarinaForge.Import;
using static OcarinaForge.Project.LongshotPackage;

namespace OcarinaForge.Project;

/// <summary>A shopkeeper of the mod's own: a copy of one of the game's who has goods, prices and a stock apart from theirs.</summary>
/// <param name="Actor">The copy: an actor of the author's own, or one Forge makes for a map.</param>
/// <param name="Shop">Its shop (<see cref="Shops"/>).</param>
/// <param name="Facts">The game's shop that it begins as.</param>
public sealed record OwnShop(OwnActor Actor, string Shop, ShopFacts Facts)
{
    /// <summary>The map it is made for, or empty for an actor of the author's own.</summary>
    public string Map => Shops.Split(Shop).Owner is var owner && owner.StartsWith(':') ? "" : owner;
}

/// <summary>
/// The shops a mod has beside the game's. In the game a shopkeeper's goods are a list by their name, and what Link bought of each
/// is counted by it too, so two placements of one shopkeeper are one shop. A shopkeeper the author adds to a map is therefore a
/// copy with a name of its own, as is every actor of the author's own that is made from one.
/// </summary>
public static class OwnShops
{
    /// <summary>What Longshot must have to give the game's lists a new shopkeeper to count for.</summary>
    public const string Feature = "content.patch.flagItem";

    /// <summary>What the mod asks the player for to have them.</summary>
    public static readonly string[] Permissions = [ShopExport.Permission, "save.flags"];

    /// <summary>The shop of a shopkeeper of the game's that the mod can have one of its own like, or null.</summary>
    public static ShopFacts? Like(DumpFolder dump, string keeper) => ShopFacter.Of(dump, keeper) is { Problem: null } shop
        // (a copy that falls through the floor sells nothing)
        && OwnActorFacter.Read(dump, keeper) is { Problem: null, Falls: null } ? shop : null;

    /// <summary>Why a mod cannot have shops of its own, or null.</summary>
    /// <param name="noContent">Why it cannot have a content module, or null.</param>
    public static string? WhyNot(DumpFolder dump, OwnManifest? manifest, string? noContent) => noContent
        ?? (manifest?.OptionalPermissions.Intersect(Permissions).ToList() is { Count: > 0 } optional
            ? $"your own {OwnManifest.Shown} has {string.Join(", ", optional)} in optionalPermissions, and this needs it in permissions"
        : GameDataDefaults.Newest(dump) is null ? "the dump has no GameData/GameDataList" : null);

    /// <summary>
    /// Finds the shops of the mod's own, and gives the shopkeepers the author added to maps the names of their copies. Once all
    /// that is done for the game's shopkeepers is done for them too, as <see cref="OwnActorExport.Rename"/>.
    /// </summary>
    /// <param name="modId">The mod's id in its manifest (<see cref="ModManifest.IdOr"/>).</param>
    /// <param name="actors">The author's own actors the mod has.</param>
    /// <param name="why">Why the mod cannot have any (<see cref="WhyNot"/>), or null.</param>
    public static List<OwnShop> Take(DumpFolder dump, string projectDir, string modId, IEnumerable<OwnActor> actors,
        IReadOnlyDictionary<string, List<PlacementAddition>> additions, string? why, ICollection<string> warnings)
    {
        var shops = new List<OwnShop>();
        foreach (var actor in actors)
            if (Like(dump, actor.From) is { } facts) shops.Add(new OwnShop(actor, Shops.OfActor(actor.Id, facts.Id), facts));
        var made = new Dictionary<(string Map, string Keeper), OwnShop>();
        var left = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var (bank, placed) in additions.OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            string map = MapPaths.ForBanc(bank).Name;
            for (int i = 0; i < placed.Count; i++)
            {
                string keeper = placed[i].Gyaml;
                if (Like(dump, keeper) is not { } facts) continue;
                if (!made.TryGetValue((map, keeper), out var shop))
                {
                    string id = Shops.OfMap(map, facts.Id);
                    try { if (Shops.Shared(projectDir, id)) continue; }
                    catch (InvalidDataException ex)
                    {
                        Say(warnings, $"{ex.Message.TrimEnd('.')}. The shop is the game's.");
                        continue;
                    }
                    if (why is not null) { left.Add(map); continue; }
                    made[(map, keeper)] = shop = new OwnShop(new OwnActor(OwnItemDrops.CopyId(projectDir, "Shop", $"{map}/{keeper}"), keeper), id, facts);
                    if (Blocks.NamesActor(projectDir, keeper))
                        warnings.Add($"Your blocks name {keeper}, and the one you added to {map} is a copy of it with a shop of its own: they do not mean that one. "
                            + "Make an actor of your own from it (\"Make my own from this…\") and name that, or have it share the game's shop.");
                }
                placed[i] = placed[i] with { Gyaml = OwnActors.GameName(modId, shop.Actor) };
            }
        }
        if (why is not null && (left.Count > 0 || shops.Count > 0))
        {
            warnings.Add($"The shopkeepers you {(left.Count > 0 ? $"added to {string.Join(", ", left)}" : "made")} have the goods and the stock of the game's shops: {why}.");
            return [];
        }
        shops.AddRange(made.Values);
        return shops;
    }

    /// <summary>Adds a warning that is not among them yet.</summary>
    internal static void Say(ICollection<string>? warnings, string text)
    {
        if (warnings?.Contains(text) == false) warnings.Add(text);
    }
}
