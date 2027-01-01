using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>An item on the mod's own page of the + menu.</summary>
/// <param name="Item">How the page's script names it: <c>:MoonDisc</c>.</param>
/// <param name="Name">What the player reads as its name.</param>
/// <param name="Text">What is said of it, or empty.</param>
/// <param name="Icon">Its picture in the mod, or null for the icon of <paramref name="From"/>.</param>
/// <param name="From">The game's item it is made from.</param>
/// <param name="Use">Link can hold it and use it. One he only has is shown, and no more.</param>
/// <param name="Quick">A script of the mod's does what it does (<see cref="OwnItemUse"/>). Only the player can choose one of those, in Quick Select Items.</param>
public sealed record PageItem(string Item, string Name, string Text, string? Icon, string From, bool Use, bool Quick = false);

/// <summary>
/// The page of the + menu that a mod has for its own items (<see cref="OwnItemEdits.OwnPage"/>), after the game's Items: a square
/// each, with a picture, the name and what is said of it beside them, and a button that puts one in Link's hand. The page is a
/// script Forge writes into the mod. A Longshot without such pages leaves it out, and the items are then in Quick Select Items alone.
/// </summary>
public static class OwnItemPage
{
    /// <summary>The page's script in the mod.</summary>
    public const string ScriptPath = "src/forge-items-page.tsx";

    /// <summary>What a Longshot has that a mod can give a page of its own.</summary>
    public const string Feature = "game.pauseMenu.addPage";

    /// <summary>What the script asks the player for: a page, what Link has, and putting an item in his hand.</summary>
    public static readonly IReadOnlyList<string> Permissions = ["items.read", "state.write", "ui.pausemenu"];

    /// <summary>The file with what the author says of the page, beside the items' folders, and its key.</summary>
    public const string File = "page.json", NameKey = "name";

    /// <summary>The longest name of a page, in bytes as Longshot counts them.</summary>
    public const int LongestName = 48;

    /// <summary>The widest a picture is on the page. Longshot has room for 16 MB of a mod's pictures at once, which a few large ones would fill.</summary>
    const int PictureSide = 256;

    static readonly JsonSerializerOptions Indented = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>The file as a message names it, below the project's folder.</summary>
    public const string Shown = $"{OwnItems.Folder}/{File}";

    static string Disk(string projectDir) => Path.Combine(projectDir, OwnItems.Folder, File);

    /// <summary>The name the author gave the page, or empty.</summary>
    /// <exception cref="InvalidDataException">The file could not be read.</exception>
    public static string NameOf(string projectDir) => OwnFolders.Text(Root(projectDir), NameKey);

    /// <summary>Gives the page a name. Null, or an empty one, gives it back the mod's.</summary>
    /// <exception cref="InvalidDataException">The file is there and could not be read, so it is left as it is.</exception>
    /// <exception cref="InvalidOperationException">The name is too long.</exception>
    public static void SetName(string projectDir, string? name)
    {
        if (name is not null && Encoding.UTF8.GetByteCount(name.Trim()) > LongestName)
            throw new InvalidOperationException($"A page's name is {LongestName} letters at most, and fewer of some alphabets.");
        var root = Root(projectDir);
        if (string.IsNullOrWhiteSpace(name)) root.Remove(NameKey);
        else root[NameKey] = name.Trim();
        string file = Disk(projectDir);
        if (root.Count == 0 && !System.IO.File.Exists(file)) return;
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        RunJournal.Writing(file);
        if (root.Count == 0) System.IO.File.Delete(file);
        else System.IO.File.WriteAllText(file, root.ToJsonString(Indented) + "\n");
    }

    static JsonObject Root(string projectDir)
    {
        string file = Disk(projectDir);
        if (!System.IO.File.Exists(file)) return [];
        try { return JsonNode.Parse(System.IO.File.ReadAllText(file)) as JsonObject ?? throw new InvalidDataException($"{Shown} is not the file of a page."); }
        catch (JsonException e) { throw new InvalidDataException($"{Shown} could not be read: {e.Message}"); }
    }

    /// <summary>What the page's tab says: the author's name for it, else the mod's with a capital, as the game's tabs have.</summary>
    /// <param name="modName">The mod's name.</param>
    public static string Title(string name, string modName)
    {
        string title = Line(name.Length > 0 ? name : modName);
        if (title.Length == 0) title = "Items";
        if (name.Length == 0) title = char.ToUpper(title[0], CultureInfo.InvariantCulture) + title[1..];
        // (cut between two letters, however many bytes they are)
        var shown = new StringBuilder();
        int bytes = 0;
        foreach (var rune in title.EnumerateRunes())
        {
            if ((bytes += rune.Utf8SequenceLength) > LongestName) break;
            shown.Append(rune.ToString());
        }
        return shown.ToString().Trim();
    }

    /// <summary>A text on one line, as Longshot refuses a name with a control character.</summary>
    static string Line(string text) => string.Concat(text.ReplaceLineEndings(" ").Select(c => char.IsControl(c) ? ' ' : c)).Trim();

    /// <summary>Those of the project's own items that are on the page.</summary>
    /// <param name="files">The mod's files, with the items' icons. Gets a smaller picture for one that is large.</param>
    public static List<PageItem> Items(DumpFolder dump, string projectDir, IReadOnlyDictionary<string, OwnItem> items, List<(string Path, byte[] Data)> files)
    {
        var page = new List<PageItem>();
        foreach (var own in items.Values)
        {
            var edits = OwnItemEdits.Read(projectDir, own.Id);
            if (edits.Bag != OwnItemEdits.OwnPage || GearFacter.KindOf(own.From) is not null) continue;
            var facts = OwnItemFacter.Read(dump, own.From);
            var use = OwnItemUse.Read(projectDir, own.Id);
            string icon = OwnItemExport.IconPath(own.Id);
            page.Add(new PageItem(OwnItems.Named(own.Id), Line(OwnItemEdits.NameOf(own)), edits.Description.ReplaceLineEndings("\n"),
                files.FirstOrDefault(file => file.Path == icon).Data is { } data ? Picture(own.Id, icon, data, files) : null, own.From, facts.OwnSquare && !facts.UsedUp && !use.Any, use.Any && facts.OwnSquare));
        }
        return page;
    }

    /// <summary>The picture of an item on the page: its icon, or for a large one a smaller copy.</summary>
    static string Picture(string id, string icon, byte[] png, List<(string Path, byte[] Data)> files)
    {
        try
        {
            var (rgba, width, height) = PngImage.Decode(png);
            if (width <= PictureSide && height <= PictureSide) return icon;
            string path = $"{OwnItems.Folder}/{id}/page.png";
            files.RemoveAll(file => file.Path == path);
            files.Add((path, PngImage.Encode(PngImage.Shrunk(rgba, width, height, PictureSide, PictureSide), PictureSide, PictureSide)));
            return path;
        }
        // (one Forge does not read may be one Longshot does)
        catch (ImportException) { return icon; }
    }

    /// <summary>Why the mod cannot have the page, or null when it can.</summary>
    public static string? WhyNot(ModBuild mod) => !mod.Current ? "the Longshot that reads this mods folder is too old for it"
        : ModOverlay.WhyNoScript(mod.Files, mod.Manifest, Permissions);

    /// <summary>Adds the page to the mod, once its items are in it.</summary>
    /// <param name="whyNot">What <see cref="WhyNot"/> said before they were.</param>
    public static void Add(ModBuild mod, IReadOnlyDictionary<string, OwnItem> items, string? whyNot)
    {
        var page = Items(mod.Dump, mod.ProjectDir, items, mod.Files);
        if (page.Count == 0) return;
        if (whyNot is not null)
        {
            mod.Warnings.Add($"Your mod's own page of the + menu is left out: {whyNot}. What Link uses of your items is in Quick Select Items alone.");
            return;
        }
        string name = "";
        try { name = NameOf(mod.ProjectDir); }
        catch (InvalidDataException e) { mod.Warnings.Add($"{e.Message} The page of your items has the mod's name."); }
        mod.Manifest = ModOverlay.AddScript(mod.Files, mod.Manifest, ScriptPath, Script(Title(name, mod.Name), page, OwnItemFacter.Held(mod.Dump)), Permissions, []);
    }

    /// <summary>The page's script, or empty when no item is on it.</summary>
    public static string Script(string title, IReadOnlyList<PageItem> items, IEnumerable<string> gamesItems)
    {
        if (items.Count == 0) return "";
        static string Js(object? value) => JsonSerializer.Serialize(value);
        var data = new StringBuilder();
        foreach (var item in items)
            data.Append($"  {{ id: {Js(item.Item)}, name: {Js(item.Name)}, text: {Js(item.Text)}, icon: {Js(item.Icon)}, from: {Js(item.From)}, use: {Js(item.Use)}{(item.Quick ? ", quick: true" : "")} }},\n");
        return (items.Any(item => item.Quick) ? WithQuick(Text) : Text).ReplaceLineEndings("\n").Replace("/*TITLE*/", Js(title), StringComparison.Ordinal)
            .Replace("/*GAMES*/", string.Join(", ", gamesItems.Select(Js)), StringComparison.Ordinal).Replace("/*ITEMS*/\n", data.ToString(), StringComparison.Ordinal);
    }

    /// <summary>The page with what it says of items only the player can choose. A mod without any has the script it had before there were such.</summary>
    static string WithQuick(string page) => page.Replace("use: boolean };", "use: boolean; quick?: boolean };", StringComparison.Ordinal)
        .Replace("{count > 1 ?", "{count > 1 || item.quick ?", StringComparison.Ordinal)
        .Replace(": shown.barred ?", ": shown.item.quick ? <Text key=\"note\" style={s.note}>Choose it in Quick Select Items.</Text> : shown.barred ?", StringComparison.Ordinal);

    // The page as the game's Items has it (the owner's picture of 2026-12-27): the squares left, the chosen one's picture, name
    // and text right; white round the chosen one, gold behind the one in Link's hand.
    const string Text = """
        // Written by Ocarina Forge: the mod's own items on a page of the + menu, after the game's Items.
        // A Longshot without such pages has them in Quick Select Items alone.
        // (whole modules, so that this one also loads where they have less in them)
        import * as longshot from "longshot";
        import * as bag from "longshot/items";
        import log from "longshot/log";
        import * as time from "longshot/time";
        import * as ui from "longshot/ui";

        type Item = { id: string; name: string; text: string; icon: string | null; from: string; use: boolean };

        const title = /*TITLE*/;
        const items: Item[] = [
        /*ITEMS*/
        ];
        // The game's own items that Link can have in his hand.
        const games: string[] = [/*GAMES*/];

        const hasPage = longshot.has("game.pauseMenu.addPage");
        const canHold = longshot.has("game.pauseMenu.addFooterButton") && longshot.has("items.selectNativeItem")
          && longshot.has("items.nativeItemEligible") && longshot.has("items.nativeItemSelected") && items.some((item) => item.use);

        // ---- what Link has

        /** How many he has of each, and whether the game lets him hold it: as it was when it was last asked, since the game
         *  says neither what he can hold nor what he holds while a menu is open. */
        const have = new Map<string, number>(), can = new Map<string, boolean>();
        /** What is in his hand, one of the mod's or of the game's. */
        let hand = "";
        /** What he is to hold once the menu is closed, how often that was tried, and when the page was left. */
        let wanted = "", tries = 0, left = 0;

        /** The items the game does not know, each said once: those of a mod whose items could not be made. */
        const unknown = new Set<string>();

        /** Counts what he has of one. False for an item the game does not know. */
        function count(item: Item): boolean {
          try {
            const now = bag.held(item.id);
            if (now !== null) have.set(item.id, now);
            return true;
          } catch (problem) {
            if (!unknown.has(item.id)) log.warn(`items page: ${item.name} is not in the game: ${problem}`);
            unknown.add(item.id);
            return false;
          }
        }

        /** Looks in Link's hand. False while the game cannot say. */
        function look(): boolean {
          if (hand !== "") {
            const still = bag.nativeItemSelected(hand);
            if (still === null) return false;
            if (still) return true;
          }
          for (const name of [...items.filter((item) => item.use && !unknown.has(item.id)).map((item) => item.id), ...games]) {
            const now = bag.nativeItemSelected(name);
            if (now === null) return false;
            if (now) {
              hand = name;
              return true;
            }
          }
          hand = "";
          return true;
        }

        /** Puts what was chosen on the page in his hand, in the first moments of play after the menu. */
        function take() {
          // (no save is loaded: he went back to the title)
          if (bag.held(wanted) === null) {
            wanted = "";
            return;
          }
          const before = hand, ready = bag.nativeItemEligible(wanted);
          if (ready === null || !look()) return;
          // (he turned to another page after this one, and chose another item there)
          if (tries === 0 && hand !== before && hand !== wanted && time.now() - left > 1000) {
            wanted = "";
            return;
          }
          const done = ready && bag.selectNativeItem(wanted);
          if (!done && ++tries < 10) return;
          if (done) hand = wanted;
          else log.warn(`items page: the game does not let Link hold ${wanted} now`);
          wanted = "";
        }

        // ---- the page

        const { Box, Icon, Image, Pressable, Scroll, Text } = ui;
        const SIDE = 128;
        const s = ui.styles({
          page: { size: { width: "100%", height: "100%" }, flexDirection: "row", font: "game", color: "#f4ecdc" },
          left: { size: { width: "56%", height: "100%" }, flexShrink: 0, background: "#2a1c1066" },
          grid: { flexDirection: "row", flexWrap: "wrap", alignContent: "start", gap: 30, padding: { left: 80, right: 50, top: 60, bottom: 60 } },
          square: { size: { width: SIDE, height: SIDE }, flexShrink: 0, alignItems: "center", justifyContent: "center", background: "#120c06b0",
            border: 3, borderColor: "#5a452c" },
          has: { focus: { background: "#000000", borderColor: "#ffffff", boxShadow: { blur: 22, spread: 3, color: "#a9b8ff" } }, hover: { borderColor: "#d8c8a0" } },
          held: { background: "#8f6d12" },
          count: { position: "absolute", inset: { right: 8, bottom: 2 }, fontSize: 28, fontWeight: "bold", color: "#ffffff" },
          line: { size: { width: 2, height: "100%" }, background: "#6b5230", flexShrink: 0 },
          right: { flexGrow: 1, flexShrink: 1, flexBasis: 0, minSize: { width: 0 }, flexDirection: "column", alignItems: "center", justifyContent: "center",
            gap: 18, padding: { left: 40, right: 60 } },
          big: { size: { width: 320, height: 320 }, flexShrink: 0, alignItems: "center", justifyContent: "center" },
          name: { fontSize: 54, fontWeight: 500, textAlign: "center" },
          rule: { size: { width: 560, height: 2 }, background: "#8a765a", flexShrink: 0 },
          text: { fontSize: 31, lineHeight: 1.45, textAlign: "center" },
          note: { fontSize: 27, color: "#d8b25c" },
        });

        function Picture({ item, side }: { item: Item; side: number }) {
          // (an icon is a letter of the text to Longshot, 160 high at most)
          return item.icon !== null ? <Image src={item.icon} fit="contain" style={{ size: { width: side, height: side } }} />
            : <Icon item={item.from} style={{ fontSize: Math.min(160, side) }} />;
        }

        type Seen = { item: Item; count: number; held: boolean; barred: boolean };

        function Page({ all, chosen, onChoose, onHold }: { all: Seen[]; chosen: string; onChoose: (item: Item) => void; onHold: (item: Item) => void }) {
          const shown = all.find((one) => one.item.id === chosen);
          return (
            <Box style={s.page}>
              <Box style={s.left}>
                <Scroll style={{ size: { width: "100%", height: "100%" } }}>
                  <Box style={s.grid}>
                    {all.map(({ item, count, held }) => count < 1 ? <Box key={item.id} style={s.square} /> : (
                      <Pressable key={item.id} focusKey={item.id} autoFocus={item.id === chosen} label={item.name}
                        style={[s.square, s.has, held ? s.held : null]} onFocus={() => onChoose(item)} onPress={() => onHold(item)}>
                        <Picture item={item} side={SIDE - 24} />
                        {count > 1 ? <Text style={s.count}>{`${count}`}</Text> : null}
                      </Pressable>
                    ))}
                  </Box>
                </Scroll>
              </Box>
              <Box style={s.line} />
              <Box style={s.right}>
                {shown === undefined ? <Text style={s.text}>Nothing here yet.</Text> : [
                  <Box key="big" style={s.big}><Picture item={shown.item} side={320} /></Box>,
                  <Text key="name" style={s.name} maxLines={2}>{shown.item.name}</Text>,
                  <Box key="rule" style={s.rule} />,
                  shown.item.text === "" ? null : <Text key="text" style={s.text} maxLines={7}>{shown.item.text}</Text>,
                  shown.held ? <Text key="note" style={s.note}>In Link's hand</Text>
                    : shown.barred ? <Text key="note" style={s.note}>Link can't hold this now.</Text> : null,
                ]}
              </Box>
            </Box>
          );
        }

        function start() {
          const page = ui.createPausePage({ id: "forge-items", label: title }, { after: "items" });
          const button = canHold ? page.addFooterButton({ label: "Hold", button: "x" }) : null;
          let chosen = "", said = "";
          const inHand = () => wanted !== "" ? wanted : hand;
          const free = (item: Item | undefined): item is Item => canHold && item !== undefined && item.use && can.get(item.id) !== false && inHand() !== item.id;
          const now = () => items.find((item) => item.id === chosen);

          const element = () => {
            if ((have.get(chosen) ?? 0) < 1)
              chosen = (items.find((item) => item.id === inHand() && (have.get(item.id) ?? 0) > 0) ?? items.find((item) => (have.get(item.id) ?? 0) > 0))?.id ?? "";
            const all = items.map((item) => ({ item, count: have.get(item.id) ?? 0, held: item.use && item.id === inHand(),
              barred: canHold && item.use && can.get(item.id) === false }));
            return <Page all={all} chosen={chosen} onChoose={choose} onHold={hold} />;
          };
          const body = page.mount(element());
          function draw() {
            body.update(element());
            const item = now();
            button?.setVisible(item !== undefined && item.use);
            button?.setEnabled(free(item));
          }
          function choose(item: Item) {
            if (chosen === item.id) return;
            chosen = item.id;
            draw();
          }
          function hold(item: Item | undefined) {
            if (!free(item)) return;
            wanted = item.id;
            tries = 0;
            draw();
          }

          button?.pressed.on(() => hold(now()));
          page.onEnter.on(() => {
            for (const item of items) count(item);
            // (it opens on what Link holds, or on the first)
            chosen = "";
            draw();
          });
          page.onExit.on(() => { left = time.now(); });

          // One of the items at each turn: what the game is asked for goes through all Link has.
          let next = -1;
          time.every(0.1, () => {
            try {
              if (wanted !== "" && !page.isActive()) take();
              const item = items[++next % items.length];
              if (count(item) && canHold && wanted === "" && item.use) {
                const ready = bag.nativeItemEligible(item.id);
                if (ready !== null) can.set(item.id, ready);
              }
              // (what he holds is looked for among all the game has, so not at each turn)
              if (canHold && wanted === "" && next % 4 === 0) look();
              // (drawn before it is seen, so that it does not change as it comes)
              const all = JSON.stringify([[...have], [...can], inHand()]);
              if (all === said) return;
              said = all;
              draw();
            } catch (problem) {
              if (said !== "failed") log.error(`items page: ${problem}`);
              said = "failed";
            }
          });
        }

        if (hasPage) start();
        else log.info("items page: this Longshot has no pages for mods, so the items are in Quick Select Items alone");
        """;
}
