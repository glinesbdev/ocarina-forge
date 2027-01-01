namespace OcarinaForge.Project;

/// <summary>
/// What gives Link an item of the author's own where the item itself cannot be: a pickup on the ground, goods in a shop, and what he holds up
/// as he gets a sword or a shield. Each is a thing of its own to the game, and Longshot's "granted" names that and not the item.
/// </summary>
public sealed partial record BlockProject
{
    /// <summary>The ids of those, each with the item's. Null when the project is not known.</summary>
    public Lazy<IReadOnlyDictionary<string, string>>? ItemCopies { get; init; }

    static Dictionary<string, string> CopiesOf(string projectDir, IEnumerable<string> items)
    {
        var copies = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string id in items)
            foreach (string copy in new[] { OwnItemDrops.CopyId(projectDir, "Pickup", id), OwnItemDrops.CopyId(projectDir, "Offer", id), GearHeld.CopyId(projectDir, id) }) copies.TryAdd(copy, id);
        return copies;
    }
}

public static partial class Blocks
{
    /// <summary>Whether a rule asks for what Link gets in a way that one of the mod's own could be it.</summary>
    static bool GetsOwn(BlockRow row, BlockProject project) => row.When.Kind == "item" && project.ItemCopies is not null && project.Items.Count > 0
        && WaitsFor(row.When) is var names && (names.Count == 0 || names.Any(name => IsOwn(name, out _)));

    /// <summary>Has such a rule's event say the item and not what gave it.</summary>
    /// <param name="code">The code so far, whose last line starts to listen.</param>
    static void TellItself(List<string> code)
    {
        code[^1] = code[^1].Replace("((e) => {", "((got) => {", StringComparison.Ordinal);
        code.Add("  const e = { ...got, item: itself(got.item) };");
    }

    /// <summary>The function that turns what gave one of the mod's items into the item.</summary>
    static List<string> CopiesHelper(IReadOnlyList<BlockRow> rows, BlockProject project) => !rows.Any(row => GetsOwn(row, project)) ? [] :
    [
        "// What gives Link an item of this mod's on the ground, in a shop or out of a chest has a name of its own in the game: whose each is.",
        $"const copies: Record<string, () => string> = {{ {string.Join(", ", project.ItemCopies!.Value.OrderBy(copy => copy.Key, StringComparer.Ordinal).Select(copy => $"{copy.Key}: () => own({Quote(copy.Value)})"))} }};",
        "function itself(name: string): string {",
        "  const [, mod, ...rest] = name.split(\"_\"), item = copies[rest.join(\"_\")]?.();",
        "  return item && item.split(\"_\")[1] === mod ? item : name;",
        "}",
        "",
    ];
}
