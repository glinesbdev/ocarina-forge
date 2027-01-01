using System.Text;
using System.Text.Json;
using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>One of the game's cards that an item of the mod's would be explained on.</summary>
/// <param name="Name">What the game calls it: as the button's value (<see cref="OwnItemFacts.Button"/>).</param>
/// <param name="Games">The game's items it is right for.</param>
/// <param name="Ours">The mod's, as its scripts name them.</param>
public sealed record ItemCard(string Name, IReadOnlyList<string> Games, IReadOnlyList<string> Ours);

/// <summary>
/// The script that keeps the game from explaining an item of the mod's as one of its own. As the game puts something on the button, it
/// asks for a card of how that is used, once in a save. It picks the card by the button's value alone, which a copy has from the item
/// it is made from, so a disc made from the boomerang was explained as "Boomerang" (seen in the game 2026-12-31). No file of the copy
/// changes that. The game keeps which cards it has shown in flags of its save, and the script has the card count as shown until Link
/// has the game's own item. It cannot wait for the mod's to come: out of a chest the game asks while its event still runs, when no
/// script can write a flag, and once asked for the card comes (seen 2026-12-31). For the same reason the game's own item is not
/// explained as it comes, but the next time it is chosen for the button or the + menu's item page closes, when the game asks again.
/// </summary>
public static class OwnItemCards
{
    /// <summary>The script in the mod.</summary>
    public const string ScriptPath = "src/forge-items-cards.ts";

    /// <summary>What the script asks the player for.</summary>
    public static readonly IReadOnlyList<string> Permissions = ["items.read", "state.read", "state.write", "storage"];

    /// <summary>
    /// The values of the button that have a card of the same name, from the two lists in the game's program. (It leaves out the
    /// amiibo's, and has one card for the bottles, which no item is made from.)
    /// </summary>
    static readonly HashSet<string> Named =
    [
        "AlarmCucco", "Bomb", "Bombchu", "Boomerang", "Bow", "DekuNut", "DekuStick", "DinFire", "FaroreWind", "FireArrow", "FishingRod", "Hammer", "Hookshot",
        "IceArrow", "LightArrow", "Longshot", "MagicBean", "NayruLove", "ScrubBusinessSeed", "SheikahWarp", "SlingShot", "ZeldaLetter",
    ];

    /// <summary>The cards the mod's items would come with, in the order of their names. One whose use the author chose has no value of the game's, so none.</summary>
    public static List<ItemCard> Cards(DumpFolder dump, string projectDir, IReadOnlyDictionary<string, OwnItem> items) =>
        [.. items.Values.Where(own => !OwnItemUse.Read(projectDir, own.Id, null).Any).GroupBy(own => OwnItemFacter.Read(dump, own.From).Button).Where(card => Named.Contains(card.Key)).OrderBy(card => card.Key, StringComparer.Ordinal)
            .Select(card => new ItemCard(card.Key, OwnItemFacter.OnButton(dump, card.Key), [.. card.Select(own => OwnItems.Named(own.Id))]))];

    /// <summary>Why the mod cannot have the script, or null when it can.</summary>
    public static string? WhyNot(ModBuild mod) => !mod.Current ? "the Longshot that reads this mods folder is too old for it"
        : ModOverlay.WhyNoScript(mod.Files, mod.Manifest, Permissions);

    /// <summary>Adds the script to the mod, once its items are in it.</summary>
    /// <param name="whyNot">What <see cref="WhyNot"/> said before they were.</param>
    internal static void Add(ModBuild mod, IReadOnlyDictionary<string, OwnItem> items, string? whyNot)
    {
        var cards = Cards(mod.Dump, mod.ProjectDir, items);
        if (cards.Count == 0) return;
        if (whyNot is null) mod.Manifest = ModOverlay.AddScript(mod.Files, mod.Manifest, ScriptPath, Script(cards), Permissions, []);
        else foreach (var card in cards)
            mod.Warnings.Add($"{string.Join(", ", card.Ours.Select(id => id.TrimStart(':')))}: the game explains {(card.Ours.Count == 1 ? "it" : "them")} once, on a card with the name of its own item: {whyNot}.");
    }

    /// <summary>The script, or empty when nothing needs it.</summary>
    public static string Script(IReadOnlyList<ItemCard> cards)
    {
        if (cards.Count == 0) return "";
        static string Js(IEnumerable<string> names) => $"[{string.Join(", ", names.Select(name => JsonSerializer.Serialize(name)))}]";
        var data = new StringBuilder();
        foreach (var card in cards) data.Append($"  {{ name: {JsonSerializer.Serialize(card.Name)}, games: {Js(card.Games)}, ours: {Js(card.Ours)} }},\n");
        return Text.ReplaceLineEndings("\n").Replace("/*CARDS*/\n", data.ToString(), StringComparison.Ordinal);
    }

    const string Text = """
        // Written by Ocarina Forge: keeps the game from explaining an item of this mod as one of its own. The first time something comes
        // to the button, the game shows at the lower left how it is used, on a card that it picks by what the thing works as. So
        // an item made from the boomerang would be explained as "Boomerang". Until Link has the game's own, the card counts as shown:
        // from the start, since out of a chest the game asks for it before a script can write. Once he has the game's own, it is as
        // it was before, and the game explains that one the next time he chooses it for the button or closes the + menu's item page.
        import { flags, state, update } from "longshot/game";
        import * as bag from "longshot/items";
        import log from "longshot/log";
        import { save } from "longshot/storage";

        type Card = { name: string; games: string[]; ours: string[] };
        const cards: Card[] = [
        /*CARDS*/
        ];

        /** The cards held back in this save. The save remembers them, so that the game's own item is explained in a later session too. */
        const held = new Set<string>();
        /** The items the game does not know, each said once: those of a mod whose items could not be made. */
        const unknown = new Set<string>();

        function read() {
          held.clear();
          for (const { name } of cards) {
            try { if (save.get(`card ${name}`) === true) held.add(name); } catch (problem) { log.warn(`Cannot read the card ${name} from the save: ${problem}`); }
          }
        }

        function keep(name: string, on: boolean) {
          if (on) held.add(name);
          else held.delete(name);
          try { save.set(`card ${name}`, on); } catch (problem) { log.warn(`Cannot keep the card ${name} in the save: ${problem}`); }
        }

        /** How many of an item Link has, or null for one the game does not know. */
        function count(item: string): number | null {
          if (unknown.has(item)) return null;
          try { return bag.held(item) ?? 0; } catch (problem) {
            unknown.add(item);
            log.warn(`item cards: ${item} is not in the game: ${problem}`);
            return null;
          }
        }

        /** Whether Link has one of some items. */
        const has = (items: string[]) => items.some((item) => (count(item) ?? 0) > 0);
        /** Whether the game knows one of some items. */
        const known = (items: string[]) => items.some((item) => count(item) !== null);

        read();
        save.loaded.on(() => read());
        update.on(() => {
          // (the game's flags are written in play only)
          if (state().mode !== "play") return;
          for (const { name, games, ours } of cards) {
            const flag = `ActionGuide_IsEnd.${name}`;
            if (held.has(name)) {
              if (has(games) && flags.set(flag, 0)) keep(name, false);
            } else if (flags.has(flag) && flags.get(flag) === 0 && known(ours) && !has(games) && flags.set(flag, 1)) keep(name, true);
          }
        });

        """;
}
