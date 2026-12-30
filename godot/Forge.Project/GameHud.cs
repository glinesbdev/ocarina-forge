namespace OcarinaForge.Project;

/// <summary>
/// The game's own HUD: the hearts, the buttons, the minimap and all else it draws over its picture. Longshot hides the whole of it
/// or a few of its parts, which is what a rule hides and shows again (<see cref="Hides"/>), and what a screen of the mod's hides
/// while it is there (<see cref="OwnScreen.Hides"/>), so that it can take its place.
/// </summary>
public static class GameHud
{
    public const string Whole = "everything";

    /// <param name="Name">How a rule, a scene's list and the scripts have it.</param>
    /// <param name="Words">What a sentence calls it: "hide the minimap".</param>
    /// <param name="Note">What it is, for a list of the names.</param>
    /// <param name="Box">What the box to tick on a screen says.</param>
    /// <param name="Element">Longshot's name for it, or empty for the whole.</param>
    public sealed record Part(string Name, string Words, string Note, string Box, string Element);

    /// <summary>All of them, in the order the lists show them. A scene keeps the ones a screen hides as bits of a number, in this order.</summary>
    public static readonly IReadOnlyList<Part> All =
    [
        new(Whole, "the game's whole HUD", "the whole HUD: hearts, rupees, magic, buttons, minimap and the rest", "Everything", ""),
        new("minimap", "the game's minimap", "the small map in the corner", "Minimap", "minimap"),
        new("lockOn", "the game's lock-on arrows", "the arrows round what Link looks at", "Lock-on arrows", "lockOn"),
        new("mask", "the mask's picture on the D-pad", "the D-pad's upper picture, or the Lens of Truth's", "Mask on the D-pad", "dpadUp"),
        new("boots", "the boots' picture on the D-pad", "the D-pad's lower picture", "Boots on the D-pad", "dpadDown"),
        new("ocarina", "the ocarina's picture on the D-pad", "the D-pad's left picture", "Ocarina on the D-pad", "dpadLeft"),
        new("navi", "Navi's picture on the D-pad", "the D-pad's right picture", "Navi on the D-pad", "dpadRight"),
    ];

    public static Part? Of(string name) => All.FirstOrDefault(part => part.Name == name);
    public static bool Is(string name) => Of(name) is not null;

    /// <summary>Those a number has the bits of, as a scene keeps them, and the number with all.</summary>
    public static List<string> From(int bits) => [.. All.Where((_, at) => (bits & 1 << at) != 0).Select(part => part.Name)];
    public static readonly int Every = (1 << All.Count) - 1;

    /// <summary>What is said wherever one is chosen: what cannot be hidden alone, and when the whole comes back.</summary>
    public const string Limits = "The hearts, the rupees, the magic and the buttons go only with everything: Longshot hides none of them alone. "
        + "Everything comes back by itself in a conversation or a cutscene, since the game's text boxes are part of it, and is hidden again after.";

    /// <summary>What is said of a screen that hides the whole and is only ever there when that is not hidden; null when it is there at another time too.</summary>
    /// <param name="there">What the game is doing while the screen is there (<see cref="GameDoing"/>).</param>
    public static string? NeverHides(IEnumerable<string> hides, IReadOnlyCollection<string> there) =>
        !hides.Contains(Whole) || there.Count == 0 || there.Contains(GameDoing.Play) || there.Contains(GameDoing.Menu) ? null
            : "It never hides the game's whole HUD: that is there in a conversation, a cutscene and a load, and this screen is there at no other time. Tick when Link is in play too, under \"There while\".";

    // ---- in blocks ----

    const string FakeOnly = "Run in Longshot's fake game, not in a game yet. ";

    public static readonly BlockKind Hides = new("hide-hud", "hide or show the game's HUD", "hideGameHud() and setHudVisibility(part, false) of longshot/ui",
        "camera.write for everything, ui.hud for a part", BlockStatus.Preview, FakeOnly + Limits + " At the title screen all is shown again.");
    public static readonly BlockKind IsHidden = new("hud-is", "the game's HUD is hidden", "what the mod's rules have hidden, read when the rule runs", "state.read", BlockStatus.Preview,
        FakeOnly + "What a rule of this mod has hidden and none has shown again. What a screen of yours hides while it is there, and what other mods hide, does not count.");

    /// <summary>What the action does with it: its change, and its words.</summary>
    public static readonly (string Op, string Words)[] Ways = [("", "hide it"), ("show", "show it again")];

    /// <summary>The words of the condition's two comparisons.</summary>
    public static string AskWords(string op) => op == "false" ? "is not hidden" : "is hidden";

    // ---- the code ----

    /// <summary>What a script that hides parts of it imports from <c>longshot/ui</c>.</summary>
    public static IEnumerable<string> Imports(IEnumerable<string> parts)
    {
        var names = parts.ToHashSet();
        if (names.Contains(Whole)) yield return "hideGameHud";
        if (names.Any(name => Of(name) is { Element.Length: > 0 })) yield return "setHudVisibility";
    }

    /// <summary>The script's function that hides parts of the HUD and lets go of the others. It needs the <c>doing</c> of <see cref="GameDoing.Code"/>, <c>log</c>, and the <c>NotAvailableError</c> of <c>longshot</c>.</summary>
    /// <param name="parts">Those the script ever hides, so that a mod asks for no more than it uses.</param>
    public static List<string> Code(IEnumerable<string> parts)
    {
        var names = parts.ToHashSet();
        return
        [
            "// What of the game's own HUD this script can hide, and what it holds hidden now.",
            "type HudHold = { release(): void };",
            $"const hudParts: Record<string, () => HudHold> = {{{string.Concat(All.Where(part => names.Contains(part.Name)).Select(part => $"\n  {part.Name}: () => {(part.Element.Length == 0 ? "hideGameHud()" : $"setHudVisibility(\"{part.Element}\", false)")},"))}{(names.Any(Is) ? "\n" : "")}}};",
            "const hudHeld = new Map<string, HudHold | null>();",
            "const hudTries = new Map<string, number>();",
            "",
            "// Hides these parts and shows again what is no longer among them. The game's text boxes are part of the whole HUD, so in a",
            "// conversation or a cutscene that is there; and while a map loads there may be no HUD to hide yet.",
            "function holdHud(parts: Iterable<string>, now: ReturnType<typeof doing>): void {",
            "  const wanted = new Set<string>();",
            $"  if (now !== \"{GameDoing.Title}\")",
            "    for (const part of parts)",
            $"      if (part !== \"{Whole}\" || (now !== \"{GameDoing.Scene}\" && (now !== \"{GameDoing.Loading}\" || hudHeld.has(part)))) wanted.add(part);",
            "  for (const [part, held] of [...hudHeld]) {",
            "    if (wanted.has(part)) continue;",
            "    hudHeld.delete(part);",
            "    try { held?.release(); } catch (err) { log.warn(`The game's HUD cannot be shown again (${part}): ${err}`); }",
            "  }",
            "  for (const part of wanted) {",
            "    const hide = hudParts[part];",
            "    if (!hide || hudHeld.has(part)) continue;",
            "    try { hudHeld.set(part, hide()); }",
            "    catch (err) {",
            "      // (what this Longshot cannot hide is said once; a HUD that is not there yet may be in a moment)",
            "      const never = err instanceof NotAvailableError, tries = (hudTries.get(part) ?? 0) + 1;",
            "      hudTries.set(part, tries);",
            "      if (never) hudHeld.set(part, null);",
            "      if (tries === (never ? 1 : 60)) log.warn(`The game's HUD cannot be hidden (${part}): ${err}`);",
            "    }",
            "  }",
            "}",
            "",
        ];
    }
}
