using System.Text;
using System.Text.Json;
using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>An item as the script that does the using has it.</summary>
/// <param name="Id">Its id.</param>
/// <param name="Name">What the player reads as its name.</param>
/// <param name="Kind">One of the constants of <see cref="OwnItemUse"/>.</param>
/// <param name="Thing">What Link takes out, as Longshot's <c>spawn</c> names it. Empty for one that takes out nothing.</param>
/// <param name="Ahead">How far before Link it is made, in metres.</param>
/// <param name="Grade">Who can lift it.</param>
/// <param name="Down">Link can set it down, and the author has the put-away button put it back.</param>
/// <param name="Fuse">It is a bomb.</param>
/// <param name="Uses">Using it takes one away.</param>
public sealed record UsedItem(string Id, string Name, string Kind, string Thing, double Ahead, LiftGrade Grade, bool Down, bool Fuse, bool Uses);

/// <summary>
/// The script Forge writes into a mod whose items do something of the author's choosing when Link uses them (<see cref="OwnItemUse"/>).
/// It reads ZR while the item is chosen in Quick Select Items. What he takes out is made before him and lifted by the game's own
/// button, so that he holds it as he does the game's things. Seen in the game with a bomb: what Link does with it once he has it is
/// the game's, but only while no item of a mod's is chosen, so the item puts itself away.
/// </summary>
public static class OwnItemUseScript
{
    /// <summary>The script in the mod.</summary>
    public const string ScriptPath = "src/forge-items-use.ts";

    /// <summary>What the script asks the player for.</summary>
    public static readonly IReadOnlyList<string> Permissions =
        ["actors.read", "actors.remove", "actors.spawn", "actors.write", "input.read", "input.write", "items.grant", "items.read", "state.read", "state.write", "storage", "ui.hud"];

    static readonly string[] Needs = [LongshotNeeds.KeptItems, "content.item.independentSlot", "items.registerUsable", "items.setUsableCount"],
        ThrowNeeds = ["actors.spawn", "actors.lifted", "items.selectNativeItem", "input.press"], AheadNeeds = ["actors.spawn", "actors.setVelocity", "actors.light"];

    /// <summary>The items the script is for. Why another does nothing is said.</summary>
    public static List<UsedItem> Items(DumpFolder dump, string projectDir, IReadOnlyDictionary<string, OwnItem> items, ICollection<string> warnings)
    {
        var used = new List<UsedItem>();
        foreach (var own in items.Values)
        {
            var use = OwnItemUse.Read(projectDir, own.Id);
            if (!use.Any) continue;
            string name = OwnItemEdits.NameOf(own).ReplaceLineEndings(" ");
            void Nothing(string why) => warnings.Add($"{own.Id}: nothing happens when Link uses it: {why}.");
            if (OwnItemUse.WhyNot(dump, own.From, OwnItemEdits.Read(projectDir, own.Id).Bag) is { } not) Nothing(not);
            else if (use.Kind == OwnItemUse.Yours) used.Add(new(own.Id, name, use.Kind, "", 0, LiftGrade.Anyone, false, false, use.UsesUp));
            else if (use.Thing(dump, projectDir, own, out string why) is not { } thing) Nothing(why);
            else
            {
                used.Add(new(own.Id, name, use.Kind, thing.Name, thing.Facts.Ahead, thing.Facts.Grade, use.PutsBack && thing.Facts.CanSetDown, thing.Facts.Fuse, use.UsesUp));
                if (thing.Own && use.Kind == OwnItemUse.Throws && thing.Facts.Grade != use.Lift)
                    warnings.Add($"{own.Id}: another item takes out {thing.Name.TrimStart(':')} too, and says that {LiftableThings.Who(thing.Facts.Grade).ToLowerInvariant()} can lift it. That holds for both.");
            }
        }
        return used;
    }

    /// <summary>Why the mod cannot have the script, or null when it can.</summary>
    public static string? WhyNot(ModBuild mod) => !mod.Current ? "the Longshot that reads this mods folder is too old for it"
        : ModOverlay.WhyNoScript(mod.Files, mod.Manifest, Permissions);

    /// <summary>Adds the script to the mod, and what the author's own scripts hear from it, once its items are in it.</summary>
    /// <param name="whyNot">What <see cref="WhyNot"/> said before they were.</param>
    internal static void Add(ModBuild mod, IReadOnlyDictionary<string, OwnItem> items, string? whyNot)
    {
        var chosen = OwnItemUse.Ids(mod.ProjectDir);
        if (chosen.Count == 0) return;
        if (whyNot is not null)
        {
            mod.Warnings.Add($"{string.Join(", ", chosen)}: nothing happens when Link uses {(chosen.Count == 1 ? "it" : "them")}: {whyNot}.");
            return;
        }
        var used = Items(mod.Dump, mod.ProjectDir, items, mod.Warnings);
        string events = $"{ModScripts.Folder}/{OwnItemEvents.Generated}";
        // (a project with no scripts of its own has none of Forge's yet)
        if (!mod.Files.Any(file => file.Path == events)) mod.Files.Add((events, Encoding.UTF8.GetBytes(OwnItemEvents.Compile(chosen))));
        if (OwnItemEvents.ChangedByHand(mod.ProjectDir))
            mod.Warnings.Add($"{ModOverlay.Folder}/{events} was changed by hand, so Forge leaves it as it is, and it may not know your items as they are now. Delete it to have Forge write it again.");
        if (used.Count == 0) return;
        mod.Manifest = ModOverlay.AddScript(mod.Files, mod.Manifest, ScriptPath, Script(used, Others(mod.Dump, mod.ProjectDir, items)), Permissions, []);
        mod.Manifest = mod.Manifest with
        {
            Requires = [.. (mod.Manifest.Requires ?? []).Concat(Needs).Concat(used.Any(item => item.Kind == OwnItemUse.Throws) ? ThrowNeeds : [])
                .Concat(used.Any(item => item.Kind == OwnItemUse.Ahead) ? AheadNeeds : []).Distinct()],
        };
        mod.Warnings.Add($"Preview: {string.Join(", ", used.Select(item => item.Id))}: Link chooses {(used.Count == 1 ? "it" : "them")} in Quick Select Items and presses ZR, and a script of Forge's does the rest."
            + (used.Any(item => item.Kind == OwnItemUse.Throws) ? " What he takes out puts the item away, so he chooses it again for the next one, and he needs one of the game's own items for that." : ""));
    }

    /// <summary>What Link can have chosen instead, for when an item puts itself away: the items of the mod's that work as the game's, and the game's.</summary>
    static IEnumerable<string> Others(DumpFolder dump, string projectDir, IReadOnlyDictionary<string, OwnItem> items) =>
        items.Values.Where(own => !OwnItemUse.Read(projectDir, own.Id).Any && OwnItemFacter.Read(dump, own.From) is { OwnSquare: true, UsedUp: false }).Select(own => OwnItems.Named(own.Id))
            .Concat(OwnItemFacter.Held(dump));

    /// <summary>The script, or empty when nothing needs it.</summary>
    /// <param name="others">What Link can have chosen instead of one of them.</param>
    public static string Script(IReadOnlyList<UsedItem> items, IEnumerable<string> others)
    {
        if (items.Count == 0) return "";
        static string Js(object? value) => JsonSerializer.Serialize(value);
        var data = new StringBuilder();
        foreach (var item in items)
            data.Append($"  {{ id: {Js(item.Id)}, name: {Js(item.Name)}, kind: {Js(item.Kind)}, thing: {Js(item.Thing)}, ahead: {Js(item.Ahead)}, grade: {(int)item.Grade}, ")
                .Append($"back: {Js(item.Down)}, fuse: {Js(item.Fuse)}, uses: {Js(item.Uses)} }},\n");
        return Text.ReplaceLineEndings("\n").Replace("/*ITEMS*/\n", data.ToString(), StringComparison.Ordinal)
            .Replace("/*OTHERS*/", string.Join(", ", others.Distinct().Select(Js)), StringComparison.Ordinal)
            .Replace("/*GAUNTLETS*/", string.Join(", ", LiftableThings.Gauntlets.Select(Js)), StringComparison.Ordinal);
    }

    const string Text = """
        // Written by Ocarina Forge: what Link's own items of this mod do when he uses them. One is chosen in Quick Select Items, and
        // ZR uses it. What he takes out is made before him, and the script presses A, so that the game itself has him lift it.
        import type { Actor, ActorInfo, Vec3 } from "longshot";
        import * as actors from "longshot/actors";
        import { state, update } from "longshot/game";
        import { pad, press } from "longshot/input";
        import * as bag from "longshot/items";
        import log from "longshot/log";
        import * as player from "longshot/player";
        import { save } from "longshot/storage";
        import { every, now } from "longshot/time";
        import { notify } from "longshot/ui";
        import { items as told } from "./items.generated.ts";

        type Item = { id: string; name: string; kind: string; thing: string; ahead: number; grade: number; back: boolean; fuse: boolean; uses: boolean };

        const items: Item[] = [
        /*ITEMS*/
        ];
        // What Link can have chosen instead.
        const others: string[] = [/*OTHERS*/];
        // What lets him lift a thing of a grade, the weakest first.
        const gauntlets: string[] = [/*GAUNTLETS*/];

        // Longshot keeps ZL and ZR from the game while an item of a mod's is chosen, also while Link holds something over his head: he
        // could not throw it. So the item puts itself away. For a Longshot that leaves them to the game then, this is true, and
        // the item stays chosen. No released Longshot does yet.
        const STAYS_CHOSEN: boolean = false;

        /** People, chests, doors and signs: with one before him, A would talk, open or read. */
        const ANSWERS = /^Npc_|^Shop_|TBox|Door|Shutter|Sign_?[bB]oard|GuidePost|MessageBoard|StoneTablet|Tombstone|Monument|GossipStone/;
        /** And what only has such a name. Navi is one: she is with Link wherever he goes. */
        const SILENT = /^Npc_(Navi|EventStarter|Narrator|Animal|Invisible|Equipment|Fairy)|^Land_|^EftLoc|Locator|_Voice|Frame|Hinge|Pillar|Pedestal|KeepAway|AirWall|Dictionary|Generator/;
        const NEAR = 1.6;
        /** The one that is out of the bag and not used yet, in the save's data: a load gives it back. */
        const OWED = "forge.item-out";

        type Out = {
          item: Item; key: string; actor: Actor | null; map: string | null; life: number | null;
          at: "making" | "laid" | "carried" | "away"; tries: number; next: number; lets: number; letAt: number;
          lifted: boolean; back: number; asked: boolean; until: number; missing: number;
        };
        let out: Out | null = null;
        let owed = "", giving = false;
        /** How long he has played, in seconds: it stands still in a menu. */
        let clock = 0, last = 0;
        /** The item of the game's he had chosen before one of these. */
        let before = "";

        const ref = (item: Item) => `:${item.id}`;
        const held = (id: string) => bag.held(id) ?? 0;
        const round = (value: number) => Math.round(value * 1000) / 1000;

        function say(text: string): void {
          log.info(`items: ${text}`);
          notify(text, { key: "forge-items", seconds: 3 });
        }

        for (const item of items) {
          try { bag.registerUsable(ref(item)); }
          catch (problem) { log.error(`items: ${item.name} cannot be used: ${problem}`); }
        }

        // ---- the bag

        /** Puts one that was taken out back in the bag, once Link is in play. */
        function giveBack(item: Item): void {
          if (item.uses) owed = item.id;
        }

        function settle(): void {
          if (owed === "" || giving) return;
          const id = owed;
          giving = true;
          bag.grant(`:${id}`, { count: 1 }).then((end) => {
            log.info(`items: one ${id} is back in the bag: ${end}`);
          }, (problem) => log.error(`items: ${id} could not be put back in the bag: ${problem}`)).then(() => {
            giving = false;
            if (owed === id) owed = "";
            save.remove(OWED);
          });
        }

        /** It is used: nothing is owed. */
        function done(): void {
          out = null;
          save.remove(OWED);
        }

        let loads = 0;
        save.loaded.on(() => {
          loads++;
          // (what was out belongs to the play before the load; what this save says is out is what it lacks)
          out = null;
          const id = save.get(OWED);
          owed = typeof id === "string" ? id : "";
        });

        const shown = new Map<string, string>();
        function counts(): void {
          for (const item of items) {
            const n = item.uses ? Math.max(0, Math.min(99, held(ref(item)))) : -1, as = `${loads}:${n}`;
            if (shown.get(item.id) === as) continue;
            shown.set(item.id, as);
            bag.setUsableCount(ref(item), n);
          }
        }

        // ---- what he had chosen before

        const chosen = () => items.find((item) => bag.isSelected(ref(item)));

        every(0.5, () => {
          if (STAYS_CHOSEN || state().mode !== "play" || !items.some((item) => item.kind === "throws") || chosen()) return;
          if (before !== "" && bag.nativeItemSelected(before) === true) return;
          before = others.find((other) => bag.nativeItemSelected(other) === true) ?? before;
        });

        /** The item to choose instead: the one he had, or any the game lets him hold. */
        function instead(): string {
          return [...(before === "" ? [] : [before]), ...others].find((other) => bag.nativeItemEligible(other) === true) ?? "";
        }

        // ---- Link

        type Link = { position: Vec3; yaw: number };

        function standing(): Link | null {
          const link = player.actor();
          return link?.position && link.onGround !== false ? { position: link.position, yaw: link.rotation?.yaw ?? 0 } : null;
        }

        function around(position: Vec3): ActorInfo[] {
          return actors.list({ near: { position, within: 2.5 } });
        }

        const inHand = (actor: ActorInfo) => actor.lift === "lifting" || actor.lift === "carried";

        /** What A would do something with instead of lifting the thing: someone to talk to, a chest, a door, a sign. Empty for nothing. */
        function answers(link: Link): string {
          const turn = (link.yaw * Math.PI) / 180;
          const far = (actor: ActorInfo) => actor.position ? Math.hypot(actor.position.x - link.position.x, actor.position.y - link.position.y, actor.position.z - link.position.z) : 99;
          // (half a metre behind him still counts: a door's place is at its edge)
          const before = (actor: ActorInfo) => actor.position !== null && actor.key !== out?.key
            && (actor.position.x - link.position.x) * Math.sin(turn) + (actor.position.z - link.position.z) * Math.cos(turn) > -0.5;
          const named = (actor: ActorInfo, why: string) => `${actor.file} (${why}, ${far(actor).toFixed(1)} m)`;
          const seen = player.attention();
          // (1 is someone to talk to and 2 a sign. 3 is an enemy, to whom A does not speak, and 0 is no kind at all)
          if (seen && (seen.kind === 1 || seen.kind === 2) && !SILENT.test(seen.target.file) && before(seen.target) && far(seen.target) < 2.5)
            return named(seen.target, `Navi's kind ${seen.kind}`);
          const one = around(link.position).find((actor) => ANSWERS.test(actor.file) && !SILENT.test(actor.file) && before(actor) && far(actor) < NEAR);
          return one ? named(one, "by its name") : "";
        }

        /** Whether there is such a one, which the log then names. */
        function answered(link: Link): boolean {
          const what = answers(link);
          if (what !== "") log.info(`items: A is for ${what}`);
          return what !== "";
        }

        // ---- using one

        function use(item: Item): void {
          const link = standing();
          if (!link || around(link.position).some(inHand)) return;
          if (held(ref(item)) < 1) return say(`No ${item.name} left.`);
          const throws = item.kind === "throws";
          if (throws && item.grade > 0 && !gauntlets.slice(item.grade - 1).some((name) => held(name) > 0)) return say(`${item.name}: too heavy for Link.`);
          if (throws && answered(link)) return say("Not here: something else is too close.");
          if (throws && !STAYS_CHOSEN && instead() === "") return say(`Link needs another item to put ${item.name} away for.`);
          const listens = told[item.id as keyof typeof told];
          if (item.kind === "yours" && !listens?.heard()) {
            log.warn(`items: Link used ${item.name}, and no script of the mod listens for it`);
            return;
          }
          if (listens?.tell({ id: item.id, item: ref(item), position: link.position, yaw: link.yaw }) === false) return;
          if (item.kind !== "yours")
            make(item, link).catch((problem) => {
              log.error(`items: ${problem}`);
              if (out?.at === "making") out = null;
            });
          else if (item.uses) bag.remove(ref(item), { count: 1 });
        }

        async function make(item: Item, link: Link): Promise<void> {
          const turn = (link.yaw * Math.PI) / 180, way = { x: Math.sin(turn), z: Math.cos(turn) }, throws = item.kind === "throws";
          const far = throws ? item.ahead : 0.6, high = throws ? 0.15 : 0.9;
          const mine: Out = {
            item, key: "", actor: null, map: state().map, life: null, at: "making", tries: 0, next: 0, lets: 0, letAt: 0,
            lifted: false, back: 0, asked: false, until: 0, missing: 0,
          };
          out = mine;
          let key: string | null = null;
          try {
            key = await actors.spawn({ type: item.thing, position: { x: round(link.position.x + way.x * far), y: round(link.position.y + high), z: round(link.position.z + way.z * far) },
              rotation: { yaw: link.yaw } });
          } catch (problem) { log.error(`items: ${item.thing} could not be made: ${problem}`); }
          const it = key === null ? undefined : actors.list({ key })[0];
          // (a load meanwhile)
          const late = out !== mine;
          if (key === null || !it || late || item.uses && !bag.remove(ref(item), { count: 1 })) {
            if (key !== null) actors.remove(key);
            if (!late) {
              out = null;
              say(`${item.name}: it did not work here.`);
            }
            return;
          }
          if (!throws) {
            out = null;
            actors.setVelocity(it.actor, { x: way.x * 8, y: 4, z: way.z * 8 });
            let lit = false;
            try { lit = actors.light(it.actor); }
            catch (problem) { log.error(`items: ${problem}`); }
            if (!lit) log.warn(`items: ${item.name} could not be lit`);
            return;
          }
          if (item.uses) save.set(OWED, item.id);
          Object.assign(mine, { key, actor: it.actor, life: it.life, at: "laid", next: clock + 0.35 });
        }

        // ---- the one that is out

        /** Has the thing go, and one back in the bag once it has. */
        function takeAway(mine: Out): void {
          Object.assign(mine, { at: "away", next: clock, until: clock + 3 });
        }

        function follow(mine: Out, b: boolean): void {
          const { item } = mine;
          const it = actors.list({ key: mine.key })[0];
          if (!it) {
            // One that went off in his hand is used. One that went with its map is not: a load follows then, or another map.
            if (mine.missing === 0) mine.missing = clock;
            const elsewhere = state().map !== mine.map;
            if (!elsewhere && mine.lifted && !mine.asked && clock - mine.missing < 1) return;
            if (elsewhere || !mine.lifted || mine.asked) giveBack(item);
            else save.remove(OWED);
            out = null;
            return;
          }
          if (mine.at === "laid") {
            if (inHand(it)) Object.assign(mine, { at: "carried", lifted: true, letAt: clock + 0.3 });
            else if (clock >= mine.next) {
              const link = standing(), other = link !== null && around(link.position).some((actor) => actor.key !== mine.key && inHand(actor));
              if (mine.tries >= 3 || other || link !== null && answered(link)) {
                if (!other) say(`Link could not lift ${item.name} here.`);
                takeAway(mine);
                return;
              }
              mine.tries++;
              mine.next = clock + 0.6;
              press("a", { seconds: 0.1 });
            }
          } else if (mine.at === "carried") {
            if (it.lift === "thrown" || it.lift === "fell") return done();
            if (!inHand(it) && it.lift !== "puttingDown" && it.lift !== "puttingAway") {
              // He set it down. With the put-away button it goes back in the bag, unless it was hit meanwhile.
              if (mine.back > 0 && it.life === mine.life) takeAway(mine);
              else done();
              return;
            }
            if (mine.back > 0 && clock - mine.back > 2) mine.back = 0;
            if (b && item.back && mine.back === 0 && it.lift === "carried") {
              mine.back = clock;
              press("a", { seconds: 0.1 });
            }
            if (!STAYS_CHOSEN && clock >= mine.letAt && mine.lets < 10 && chosen()) {
              mine.lets++;
              mine.letAt = clock + 0.3;
              const other = instead();
              if (other !== "") bag.selectNativeItem(other);
              if (mine.lets === 10) log.warn(`items: ${item.name} could not put itself away, so ZR does not throw it`);
            }
          } else if (mine.at === "away") {
            if (clock > mine.until) {
              log.warn(`items: ${item.name} could not be taken away, so it stays where it is`);
              return done();
            }
            if (clock < mine.next) return;
            mine.next = clock + 0.1;
            // (the game keeps what is in his hands or being put down)
            if (actors.remove(mine.key) || actors.despawn(it.actor)) mine.asked = true;
          }
        }

        const down = { zr: true, b: true };
        let failed = "";
        update.on(() => {
          try {
            const { mode } = state(), time = now(), buttons = pad.state()?.buttons;
            const zr = buttons?.zr === true && !down.zr, b = buttons?.b === true && !down.b;
            down.zr = buttons?.zr ?? true;
            down.b = buttons?.b ?? true;
            if (mode === "loading" && out) {
              // (its map goes, and it with it)
              if (out.key !== "") giveBack(out.item);
              out = null;
            }
            const passed = Math.min(0.1, (time - last) / 1000);
            last = time;
            if (mode !== "play" || !player.state()?.position) return;
            clock += passed;
            counts();
            settle();
            if (out) {
              if (out.at !== "making") follow(out, b);
            } else if (zr && owed === "") {
              const item = chosen();
              if (item) use(item);
            }
          } catch (problem) {
            if (failed !== `${problem}`) log.error(`items: ${problem}`);
            failed = `${problem}`;
          }
        });

        """;
}
