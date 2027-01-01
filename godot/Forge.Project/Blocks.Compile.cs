using System.Globalization;
using System.Text.Json;
using System.Text;
using System.Text.RegularExpressions;

namespace OcarinaForge.Project;

/// <summary>
/// The code the blocks make: the generated script and its helpers.
/// </summary>
public static partial class Blocks
{
    /// <summary>The code that lists the actors an actor change changes, when it runs (a function: the change waits for play).</summary>
    static string TargetCode(BlockAction action)
    {
        string file = NameCode(action.Name);
        return TargetOf(action) switch
        {
            "event" => $"() => actorsByKey(e.key, {file})",
            "dealer" => $"() => actorsByKey(e.ownerKey ?? e.sourceKey, {file})",
            "nearest" => $"() => actorsNear({file}, {FarthestNear.ToString(CultureInfo.InvariantCulture)}, true)",
            "near" => $"() => actorsNear({file}, {Number(action.Within ?? "")}, false)",
            _ => $"() => actors.list({{ file: {file}, limit: 1024 }})",
        };
    }

    static string Quote(string text) => JsonSerializer.Serialize(text);

    /// <summary>The log text as a template literal, with the holes filled from the event.</summary>
    static string Template(string text, string kind, string flag, BlockRow row)
    {
        var sb = new StringBuilder("`");
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '{')
            {
                var hole = GameValues.InBraces.Match(text, i);
                string name = hole.Success && hole.Index == i ? hole.Groups[1].Value : "";
                string? filled = name.Length == 0 ? null : FindInput(row, name) is { } input ? "${" + InputId(input.Name) + (IsList(input) ? ".join(\", \")" : "") + "}"
                    : kind == "flag" && name == "flag:name" ? Escape(flag)
                    : ValueCode(kind, name, flag) is { } code ? "${" + code + "}" : null;
                if (filled is not null)
                {
                    sb.Append(filled);
                    i += hole.Length - 1;
                    continue;
                }
            }
            sb.Append(Escape(c.ToString()));
        }
        return sb.Append('`').ToString();

        static string Escape(string s) => s.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("`", "\\`", StringComparison.Ordinal)
            .Replace("$", "\\$", StringComparison.Ordinal).Replace("\r", " ", StringComparison.Ordinal).Replace("\n", " ", StringComparison.Ordinal);
    }

    /// <summary>
    /// The code that reads a value where a rule runs: what its event brought, else what the game has then. Null for a name that is
    /// neither. (There are no braces in it: a text has it in its own.)
    /// </summary>
    static string? ValueCode(string kind, string name, string flag)
    {
        if (EventHole(kind, name) is { } field) return kind == "flag" && name == "flag:name" ? Quote(flag) : field.Shows is { } shows ? NameOfCode(shows, field.Code) : field.Code;
        if (GameValues.FlagOf(name) is { } read) return $"read({Quote(read)})";
        if (GameValues.ItemOf(name) is { } of) return of.What switch { "count" => $"held({OwnCode(ItemIn(of.Item))})", "total" => $"mostOf({OwnCode(ItemIn(of.Item))})", _ => NameOfCode("item", OwnCode(ItemIn(of.Item))) };
        return GameValues.Find(name) switch { null => null, { Shows: { } shown, Of: { } file } => NameOfCode(shown, BlockValues.HoleCode(file)), _ => BlockValues.HoleCode(name) };
    }

    static string NameOfCode(string kind, string file) => $"nameOf({Quote(kind)}, {file})";

    /// <summary>The item a value names (<c>item:Potion:count</c>) as a box has it: one of the mod's own with its colon.</summary>
    static string ItemIn(string item) => OwnItems.IsOwnId(item) ? ":" + item : item;

    /// <summary>The values that stand in a rule's texts and in what it gives the functions it runs, each once.</summary>
    static IEnumerable<string> ValuesIn(BlockRow row) => row.Then.SelectMany(action => ValuesIn(action, row)).Distinct(StringComparer.Ordinal);

    static IEnumerable<string> ValuesIn(BlockAction action, BlockRow row) => HasText(action) ? GameValues.NamesIn(action.Text).Where(name => FindInput(row, name) is null)
        : action.Kind == "run" ? LiveIn(row with { Then = [action] }) : [];

    /// <summary>
    /// What a rule reads of the game when it runs, by the names of <see cref="BlockValues"/>: what its conditions test, and the
    /// values in its texts and in what it gives functions. What its event brings is read from the event.
    /// </summary>
    static IEnumerable<string> ReadsOf(BlockRow row)
    {
        string kind = row.When.Kind;
        return Tests(row.And).Select(test => test.Subject).Where(subject => BlockEvents.Field(kind, subject) is null)
            .Concat(ValuesIn(row).Where(name => EventHole(kind, name) is null).Select(SubjectOf));
    }

    /// <summary>The value of <see cref="BlockValues"/> a name of <see cref="GameValues"/> is read as: a flag's is <c>flag</c>, and a shown name's the one it is the name of.</summary>
    static string SubjectOf(string name) => GameValues.FlagOf(name) is not null ? "flag" : GameValues.ItemOf(name) is { } item ? GameValues.ItemStart + item.What : GameValues.Find(name)?.Of ?? name;

    /// <summary>The names the game shows that an action's texts have, or that it gives a function, as the code asks for them: <c>["actor", e.file]</c>.</summary>
    static IEnumerable<string> ShownNamesIn(BlockAction action, BlockRow row, string flag) => ValuesIn(action, row)
        .Select(name => ValueCode(row.When.Kind, name, flag) ?? "").Where(code => code.StartsWith("nameOf(", StringComparison.Ordinal)).Select(code => $"[{code["nameOf(".Length..^1]}]").Distinct();

    // ---- compiling ----

    /// <summary>The test of a value: a switch reads 0 or 1, so on is "not 0" and off is "0".</summary>
    static string Check(string value, string op, string number) => CheckCode(value, op, NeedsNumber(op) ? Number(number) : "");

    /// <summary>The same test against a number that is code already.</summary>
    static string CheckCode(string value, string op, string number) => op switch
    {
        "true" => $"{value} !== 0", "false" => $"{value} === 0",
        "gt" => $"{value} > {number}", "lt" => $"{value} < {number}", "ne" => $"{value} !== {number}",
        "ge" => $"{value} >= {number}", "le" => $"{value} <= {number}", _ => $"{value} === {number}",
    };

    /// <summary>
    /// The ammunition Longshot keeps waiting while Link's bag is full (its <c>AMMO_BAGS</c>), and the bags that hold it with
    /// how many (<c>AfterExpansionMaxNum</c> of the game's <c>PouchActorInfo</c>), for when the game's own number
    /// (<see cref="CarryLimits"/>) is not there or 0.
    /// </summary>
    public static readonly (string Item, (string Bag, int Most)[] Bags)[] Ammunition =
    [
        ("Item_DekuStick", [("Item_StickBag_Small", 10), ("Item_StickBag_Medium", 20), ("Item_StickBag_Large", 30)]),
        ("Item_DekuNut", [("Item_NutBag_Small", 20), ("Item_NutBag_Medium", 30), ("Item_NutBag_Large", 40)]),
        ("Item_DekuSeed", [("Item_BulletBag_Small", 30), ("Item_BulletBag_Medium", 40), ("Item_BulletBag_Large", 50)]),
        ("Item_Arrow_Normal", [("Item_Quiver_Small", 30), ("Item_Quiver_Medium", 40), ("Item_Quiver_Large", 50)]),
        ("Item_Bomb", [("Item_BombBag_Small", 20), ("Item_BombBag_Medium", 30), ("Item_BombBag_Large", 40)]),
        ("Item_Bombchu", [("Item_BombBag_Small", 20), ("Item_BombBag_Medium", 30), ("Item_BombBag_Large", 40)]),
    ];

    /// <summary>An increase of Link's rupees is given as a rupee he picks up, so the game shows it; the other changes are written.</summary>
    static bool GivesRupees(BlockAction action) => action is { Kind: "link", Name: "rupees", Op: "add" };

    /// <summary>
    /// Whether a rule for an item Link gets gives him one it would run for again: it then runs only for what no mod gave
    /// (<c>e.mod</c>), or it would give without end.
    /// </summary>
    static bool GivesItself(BlockRow row, IReadOnlyList<BlockRow> rows)
    {
        var got = WaitsFor(row.When);
        return row.When.Kind == "item" && Unfold(row.Then, rows).Any(action => GivesRupees(action) ? got.Count == 0 || got.Any(item => item.StartsWith("Obj_Rupee_", StringComparison.Ordinal))
            : (action.Kind == "give-item" || action is { Kind: "equip", Op: "give" }) && (got.Count == 0 || got.Contains(action.Name.Trim()) || InputOf(action.Name) is not null));
    }

    /// <summary>The code of one thing a rule does.</summary>
    /// <param name="slot">The code of the text that tells a spawn with a limit from the others.</param>
    static string ActionCode(BlockAction action, BlockRow row, IReadOnlyList<BlockRow> rows, string flag, string slot) => action.Kind switch
    {
        "log" => $"log.info({Template(action.Text, row.When.Kind, flag, row)});",
        "set-flag" when action.Op is "add" or "sub" => FlagSumCode(action),
        "set-flag" => $"setFlag({NameCode(action.Name)}, {Number(action.Number)});",
        "give-item" => $"giveItem({NameCode(action.Name)}, {Number(action.Number)}{(ShowsGiven(action) ? ", true" : "")});",
        "take-item" => $"takeItem({NameCode(action.Name)}, {Number(action.Number)}{(ShowsTaken(action) ? ", true" : "")});",
        "equip" => action.Op == "off" ? $"takeOff({Quote(BlockValues.SlotOf("link:" + action.Text)!)});"
            : $"{(action.Op == "give" ? "giveAndPutOn" : "putOn")}({Quote(BlockValues.SlotOf("link:" + action.Text)!)}, {NameCode(action.Name)}{(ShowsGiven(action) ? ", true" : "")});",
        "spawn" => action.Op is "alive" or "total"
            ? $"spawnAt({SpawnCode(action.Name)}, () => {PlaceCode(action.At ?? new BlockPlace())}, {slot}, {Number(action.Number)}, {(action.Op == "alive" ? "true" : "false")});"
            : $"spawnAt({SpawnCode(action.Name)}, () => {PlaceCode(action.At ?? new BlockPlace())});",
        "link" when GivesRupees(action) => $"giveRupees({Number(action.Number)});",
        "link" => $"changeLink({Quote(action.Name switch { "hearts" => "life", "magic" => "magic", _ => "rupees" })}, {Quote(action.Op)}, "
            + $"{(action.Name == "hearts" ? Quarters(action.Number) : Number(action.Number))}{(ShowsTaken(action) ? ", true" : "")});",
        "actor" => action.Text == "shown"
            ? $"showActors({WordsCode(TargetWords(action))}, {TargetCode(action)}, {(action.Op == "off" ? "false" : "true")});"
            : $"changeActors({WordsCode(TargetWords(action))}, {TargetCode(action)}, {Quote(action.Op)}, {Number(action.Number)});",
        "cutscene" => $"cutscenes.play({NameCode(action.Name)});",
        "talk" => $"startTalk({NameCode(action.Name)});",
        "quest" => QuestCode(action),
        "screen" => ScreenCode(action),
        "hud" => HudCode(action),
        "map-sound" => MapSoundCode(action),
        "actor-sound" => ActorSoundCode(action),
        MapMarkers.Kind => MarkerCode(action),
        ButtonPrompts.Kind => PromptCode(action),
        "navi" or "sound" or "message" or "travel" => MoreCode(action, row, flag),
        "run" => RunCode(action, row, rows, flag),
        "world" => $"setWorld({Quote(action.Name)}, {(action.Op == "off" ? "false" : "true")});",
        _ => "",
    };

    /// <summary>The code of a condition: a test, or a group in brackets when it stands beside others.</summary>
    /// <param name="row">The card it is on: a function has inputs that are lists.</param>
    static string Expression(BlockCondition item, bool inner, BlockRow row)
    {
        if (item.IsGroup)
        {
            string text = string.Join(item.Group == "any" ? " || " : " && ", item.Children.Select(child => Expression(child, item.Children.Count > 1, row)));
            return inner && item.Children.Count > 1 ? "(" + text + ")" : text;
        }
        if (ListTest(item, row) is { } each) return each;
        string value = item.Value.Trim();
        if (item.Subject == "hit:with" && BlockEvents.HitItemOf(value) is { } dealt) return (item.Op == "ne" ? "!" : "") + "(" + dealt.Code + ")";
        if (BlockEvents.AnyField(item.Subject) is { } field)
            return field.Number ? Check(field.Code, item.Op, value) : $"{field.Code} {(item.Op == "ne" ? "!==" : "===")} {NameCode(value)}";
        return item.Subject switch
        {
            "flag" => Check($"read({NameCode(item.Arg)})", item.Op, value),
            "quest" => QuestCode(item),
            "screen" => $"{(item.Op == "false" ? "!" : "")}screens.isShown({NameCode(item.Arg)})",
            "hud" => $"{(item.Op == "false" ? "!" : "")}isHudHidden({NameCode(item.Arg)})",
            "map-sound" => $"{(item.Op == "false" ? "!" : "")}sounds.isPlaying({NameCode(item.Arg)})",
            "defeated" => $"defeated({Quote(item.Op)}, {ListCode(item.Arg, row)})",
            "area" => $"{(item.Op == "ne" ? "!" : "")}areas.isInside({NameCode(value)})",
            "world" => $"{(item.Op == "false" ? "!" : "")}worldIs({NameCode(item.Arg)})",
            "item:count" => Check($"held({NameCode(item.Arg)})", item.Op, value),
            "item:total" => Check($"mostOf({NameCode(item.Arg)})", item.Op, value),
            // (in quarters, as the game counts them)
            "link:hearts" => CheckCode(BlockValues.HoleCode("link:health"), item.Op, Quarters(value)),
            "link:maxHearts" => CheckCode(BlockValues.HoleCode("link:maxHealth"), item.Op, Quarters(value)),
            var name when BlockValues.Named(name) => $"{BlockValues.HoleCode(name)} {(item.Op == "ne" ? "!==" : "===")} {NameCode(value)}",
            var name => Check(BlockValues.HoleCode(name), item.Op, value),
        };
    }

    /// <summary>A place as the generated code's call that finds it when the change is made.</summary>
    static string PlaceCode(BlockPlace at) => at.Kind is "point" or "placement"
        ? $"at({Quote(at.Map.Trim())}, {Number(at.X)}, {Number(at.Y)}, {Number(at.Z)}, {Quote(at.Facing)})"
        : $"near({Quote(at.Side)}, {Number(at.Distance)}, {Quote(at.Facing)})";

    /// <summary>The generated script for the rows and rules. One that is not complete is left out of the code and says why.</summary>
    /// <param name="project">What the code needs to know of the project: its flags kept in the save, and its own actors.</param>
    public static BlocksCode Compile(IReadOnlyList<BlockRow> rows, IReadOnlyList<DamageBlock>? rules = null, BlockProject? project = null)
    {
        rules ??= [];
        project ??= BlockProject.None;
        (rows, rules) = (WithoutTwice(rows, project), WithoutTwice(rules, project));
        var problems = AllProblems(rows, rules, project);
        var lines = new List<(int From, int To)?>(Enumerable.Repeat<(int, int)?>(null, rows.Count + rules.Count));
        var warnings = new List<string>();
        var complete = Enumerable.Range(0, rows.Count).Where(i => problems[i].Count == 0).ToList();
        var completeRules = Enumerable.Range(0, rules.Count).Where(j => problems[rows.Count + j].Count == 0).ToList();
        var code = new List<string> { Marker };
        // What the blocks call is a file of its own, so that this one shows the blocks and nothing else.
        var help = new List<string>();
        if (complete.Count == 0 && completeRules.Count == 0)
        {
            code.Add("// No complete rows yet: this file does nothing until there is one.");
            return new BlocksCode(string.Join('\n', code) + "\n", lines, problems, warnings);
        }
        var done = complete.Select(i => rows[i])
            .Concat(completeRules.Select(j => ActionsOf(rules[j])).OfType<BlockRow>()).ToList();
        var actions = done.SelectMany(row => row.Then.Select(action => action.Kind)).ToHashSet();
        // Every action with the values it is run with (a function's inputs have them only from what runs it).
        var ran = done.Where(row => row.When.Kind != "function").SelectMany(row => Unfold(row.Then, rows)).ToList();
        // (a box that still holds a hole there is given what the event brought or the game has: its size is known only when it runs)
        bool live = ran.Any(action => action.Kind == "run" && (action.Inputs?.Values.Any(value => InputOf(value) is not null) ?? false));
        bool flagRows = done.Any(row => row.When.Kind == "flag");
        var tested = done.SelectMany(ReadsOf).ToHashSet();
        // What tells the items hits are dealt with apart: the sword he wears, the arrow he has ready, whether he has the Longshot.
        var dealtWith = done.SelectMany(row => Tests(row.And)).Where(test => test.Subject == "hit:with").Select(test => test.Value)
            .Concat(completeRules.Select(j => rules[j].With)).Select(name => BlockEvents.HitItemOf(name.Trim())?.Now ?? "").ToList();
        bool readsReady = dealtWith.Any(now => now.Contains("ready(")), readsOn = tested.Overlaps(["link:mask", "link:boots"]),
            holdsRules = completeRules.Any(j => BlockEvents.HitItemOf(rules[j].With.Trim()) is { Now.Length: > 0 });
        bool reads = tested.Contains("flag"), readsLink = tested.Overlaps(["link:hearts", "link:maxHearts", "link:health", "link:maxHealth", "link:rupees", "link:maxRupees"]), readsMagic = tested.Overlaps(["link:magic", "link:maxMagic"]),
            readsItems = tested.Contains("item:count") || dealtWith.Any(now => now.Contains("held(")),
            readsWorn = tested.Overlaps(["link:sword", "link:shield", "link:tunic"]) || dealtWith.Any(now => now.Contains("worn("))
                || done.Any(row => Tests(row.And).Select(test => test.Subject).Concat(ValuesIn(row)).Contains("hit:blocker")),
            showsNames = done.Any(row => row.Then.Any(action => ShownNamesIn(action, row, "").Any()));
        var flagChanges = done.SelectMany(row => row.Then).Where(action => action.Kind == "set-flag").ToList();
        bool setsFlags = flagChanges.Any(action => action.Op is not ("add" or "sub")), addsFlags = flagChanges.Any(action => action.Op is "add" or "sub"), spawns = actions.Contains("spawn"),
            setsLink = done.Any(row => row.Then.Any(action => action.Kind == "link" && !GivesRupees(action))),
            givesRupees = done.Any(row => row.Then.Any(GivesRupees)),
            writesRupees = done.Any(row => row.Then.Any(action => action is { Kind: "link", Name: "rupees" } && !GivesRupees(action))),
            changesMagic = done.Any(row => row.Then.Any(action => action is { Kind: "link", Name: "magic" })),
            killsLink = ran.Any(action => action is { Kind: "link", Name: "hearts", Op: "set" }
                && (InputOf(action.Number) is not null || (ValidNumber(action.Number, out double hearts) && hearts == 0))),
            gives = actions.Contains("give-item"), takes = actions.Contains("take-item");
        // What is taken and shown on a screen of the mod's own: an item, and rupees.
        bool showsItems = done.Any(row => row.Then.Any(action => action.Kind == "take-item" && ShowsTaken(action))),
            showsRupees = done.Any(row => row.Then.Any(action => action.Kind == "link" && ShowsTaken(action)));
        // What is given and shown on one, where the game does not show it.
        bool showsGifts = done.Any(row => row.Then.Any(action => action.Kind == "give-item" && ShowsGiven(action))),
            showsWorn = done.Any(row => row.Then.Any(action => action.Kind == "equip" && ShowsGiven(action)));
        var equips = done.SelectMany(row => row.Then).Where(action => action.Kind == "equip").ToList();
        bool givesWorn = equips.Any(action => action.Op == "give"), putsOn = equips.Any(action => action.Op != "off"),
            takesOff = equips.Any(action => action.Op == "off");
        var actorActions = done.SelectMany(row => row.Then).Where(action => action.Kind == "actor").ToList();
        // Who a sound comes from, or a marker is put at, is found as who a change is of.
        var heardFrom = done.SelectMany(row => row.Then).Where(action => FromActor(action) || MarksActor(action)).ToList();
        bool changesHealth = actorActions.Any(action => action.Text != "shown"), shows = actorActions.Any(action => action.Text == "shown"),
            setsWorld = actions.Contains("world"),
            byKey = actorActions.Concat(heardFrom).Any(action => TargetOf(action) is "event" or "dealer"),
            byNear = actorActions.Concat(heardFrom).Any(action => TargetOf(action) is "nearest" or "near");
        // The game queues a given item itself; the other changes it refuses outside play.
        bool waits = setsFlags || addsFlags || actions.Overlaps(["actor-sound", MapMarkers.Kind, ButtonPrompts.Kind]) || takes || spawns || setsLink || givesRupees || changesHealth || shows || setsWorld || equips.Count > 0 || actions.Overlaps(["navi", "travel"]);
        bool keeps = project.Kept.Count > 0 && (flagRows || reads || setsFlags || addsFlags);

        if (flagRows)
            help.AddRange(
            [
                "// A flag is listened to once the game has it (the game's flags exist after the first map), so this asks again at each map.",
                "// A flag has one listener, however many rows name it.",
                "type Change = { previous: number; value: number };",
                "const handlers: Record<string, Array<(e: Change) => void>> = {};",
                "const listening: Record<string, boolean> = {};",
                "",
                "function when(flag: string, run: (e: Change) => void) {",
                .. (keeps ? new[] { "  if (kept.has(flag)) { kept.changed(flag, run); return; }" } : []),
                "  if (!handlers[flag]) handlers[flag] = [];",
                "  handlers[flag].push(run);",
                "}",
                "",
                "function listen() {",
                "  for (const flag of Object.keys(handlers)) {",
                "    if (listening[flag]) continue;",
                "    try {",
                "      if (!flags.has(flag)) continue;",
                "      flagChanged.on((e) => { for (const run of handlers[flag]) run(e); }, { flag });",
                "      listening[flag] = true;",
                "    } catch (err) {",
                "      log.warn(`Cannot listen to ${flag}: ${err}`);",
                "    }",
                "  }",
                "}",
                "mapLoaded.on(() => listen());",
                "",
            ]);
        if (reads)
            help.AddRange(
            [
                "// A flag the game does not have reads as 0.",
                "function read(flag: string): number {",
                .. (keeps ? new[] { "  if (kept.has(flag)) return kept.get(flag);" } : []),
                $"  try {{ return flags.has(flag) ? {(addsFlags ? "flagNow(flag)" : "flags.get(flag)")} : 0; }} catch {{ return 0; }}",
                "}",
                "",
            ]);
        if (addsFlags) help.AddRange(FlagNowHelper);
        if (readsLink)
            help.AddRange(
            [
                "// Link's hearts (life, in quarters), most hearts, rupees or what his wallet holds now; no Link (the title screen) reads as 0.",
                "function stat(what: \"life\" | \"maxLife\" | \"rupees\" | \"maxRupees\"): number {",
                "  try { return player.state()?.[what] ?? 0; } catch { return 0; }",
                "}",
                "",
            ]);
        if (readsMagic)
            help.AddRange(
            [
                "// Link's magic is the game's PlayerStatus.MP counter (a full meter read 480), and his most its MPMax; a game without it reads as 0.",
                "function magic(most = false): number {",
                "  const flag = most ? \"PlayerStatus.MPMax\" : \"PlayerStatus.MP\";",
                "  try { return flags.has(flag) ? flags.get(flag) : 0; } catch { return 0; }",
                "}",
                "",
            ]);
        if (readsWorn) help.AddRange(BlockValues.WornCode);
        if (showsNames) help.AddRange(GameValues.NamesCode(waits: true));
        if (readsItems)
            help.AddRange(
            [
                "// How many of an item Link holds; none, or no save loaded, reads as 0.",
                "function held(item: string): number {",
                "  try { return items.held(item) ?? 0; } catch { return 0; }",
                "}",
                "",
            ]);
        if (readsOn) help.AddRange(BlockValues.PutOnCode);
        if (readsReady)
            help.AddRange(
            [
                "// Whether one of these is the item Link has ready now (on his item button).",
                "function ready(...names: string[]): boolean {",
                "  try { return names.some((name) => items.nativeItemSelected(name) === true); } catch { return false; }",
                "}",
                "",
            ]);
        if (holdsRules)
            help.AddRange(
            [
                "// A damage rule names a kind of damage, not an item: one for an item is there only while Link has that item.",
                "function onlyWhile(has: () => boolean, add: () => { remove(): boolean }) {",
                "  let rule: { remove(): boolean } | null = null;",
                "  update.on(() => {",
                "    if (has() === (rule !== null)) return;",
                "    if (rule) { rule.remove(); rule = null; } else rule = add();",
                "  });",
                "}",
                "",
            ]);
        if (waits)
            help.AddRange(
            [
                "// The game takes a change only in play: not in a conversation, a cutscene, a menu or a load. A change asked",
                "// for then waits here, and is made in order when play goes on. The title screen drops what waits.",
                "const waiting: Array<() => void> = [];",
                "function inPlay(change: () => void) {",
                "  if (waiting.length === 0 && state().mode === \"play\") change();",
                "  else waiting.push(change);",
                "}",
                "update.on(() => {",
                "  if (waiting.length === 0) return;",
                "  const mode = state().mode;",
                "  if (mode === \"title\") waiting.length = 0;",
                "  else if (mode === \"play\") for (const change of waiting.splice(0)) change();",
                "});",
                "",
            ]);
        if (setsFlags)
            help.AddRange(
            [
                "// A flag the game keeps read only is refused: the log says so.",
                "function setFlag(flag: string, value: number) {",
                .. (live ? new[] { "  value = Math.round(value);" } : []),
                "  inPlay(() => {",
                .. (keeps ? new[] { "    if (kept.has(flag)) { kept.set(flag, value); return; }" } : []),
                "    try {",
                "      if (!flags.set(flag, value)) log.warn(`${flag} was not set.`);",
                .. (addsFlags ? new[] { "      else flagWrites[flag] = [state().frame, value];" } : []),
                "    } catch (err) {",
                "      log.warn(`Cannot set ${flag}: ${err}`);",
                "    }",
                "  });",
                "}",
                "",
            ]);
        if (addsFlags) help.AddRange(FlagSumHelper(keeps, live));
        var given = ran.Where(action => action.Kind == "give-item").Select(action => action.Name.Trim()).ToHashSet();
        var ammunition = Ammunition.Where(entry => given.Contains(entry.Item) || given.Any(name => InputOf(name) is not null)).ToList();
        if (tested.Contains("item:total") || ammunition.Count > 0)
            help.AddRange(CarryLimits.Code((project.ItemFaces?.Value ?? []).Select(item => KeyValuePair.Create(item.Key, item.Value.From)), project.OwnMost?.Value));
        if (ammunition.Count > 0)
            help.AddRange(
            [
                "// The game's bags that hold each ammunition, and how many. What his has no room for is not given: Longshot would keep it",
                "// waiting, and fill the bag up later as he uses some. The game's own number comes first, which a bag of a mod's sets too.",
                "const bags: Record<string, Array<[string, number]>> = {",
                .. ammunition.Select(entry => $"  {entry.Item}: [{string.Join(", ", entry.Bags.Select(bag => $"[{Quote(bag.Bag)}, {bag.Most}]"))}],"),
                "};",
                "const onTheWay: Record<string, number> = {};",
                "function hasRoom(item: string): boolean {",
                "  const sizes = bags[item], has = items.held(item);",
                "  if (!sizes || has === null) return true;",
                "  let most = mostOf(item);",
                "  if (most === 0) for (const [bag, size] of sizes) if ((items.held(bag) ?? 0) > 0) most = Math.max(most, size);",
                "  if (has + (onTheWay[item] ?? 0) < most) return true;",
                "  log.info(most > 0 ? `${item} was not given: Link's bag is full (${most}).` : `${item} was not given: Link has no bag for it.`);",
                "  return false;",
                "}",
                "",
            ]);
        var countedGift = CountedGiftHelper(given, takes, project);
        bool countsTakes = showsItems || countedGift.Count > 0;
        help.AddRange(countedGift);
        if (showsGifts || showsWorn) help.AddRange(GiftHelper(ran, project));
        if (gives)
            help.AddRange(
            [
                showsGifts ? "// The item waits in the mod's queue until the game can take it. What has a number the game shows over Link as one he picks up."
                    : "// The item waits in the mod's queue until the game can take it, and is shown over Link as one he picks up.",
                $"function giveItem(item: string, count: number{(showsGifts ? ", show = false" : "")}) {{",
                .. (live ? new[] { "  count = Math.min(Math.round(count), 999);", "  if (!(count >= 1)) return;" } : []),
                .. (countedGift.Count > 0 ? new[] { "  if (countedMost(item) > 0) { giveCounted(item, count); return; }" } : []),
                "  try {",
                .. (ammunition.Count > 0 ?
                [
                    "    if (!hasRoom(item)) return;",
                    "    const given = items.grant(item, { count, show: true });",
                    "    onTheWay[item] = (onTheWay[item] ?? 0) + count;",
                    "    given.catch((err) => log.warn(`Cannot give ${item}: ${err}`)).then(() => { onTheWay[item] -= count; });",
                    .. (showsGifts ? new[] { "    if (show) given.then((result) => { if (result === \"given\") showGiven(item, count); }, () => {});" } : []),
                ] : showsGifts ? new[]
                {
                    "    items.grant(item, { count, show: true })",
                    "      .then((result) => { if (result === \"dropped\") log.warn(`The game cannot give ${item}.`); else if (show && result === \"given\") showGiven(item, count); })",
                    "      .catch((err) => log.warn(`Cannot give ${item}: ${err}`));",
                } : ["    items.grant(item, { count, show: true }).catch((err) => log.warn(`Cannot give ${item}: ${err}`));"]),
                "  } catch (err) {",
                "    log.warn(`Cannot give ${item}: ${err}`);",
                "  }",
                "}",
                "",
            ]);
        if (takes)
            help.AddRange(
            [
                .. (countsTakes ? new[]
                {
                    "// What is shown is what he had, down to none. The game counts a take a frame later, so a second one in the same frame starts from the first.",
                    "const leftOf: { [item: string]: [number, number] } = {};",
                } : []),
                $"function takeItem(item: string, count: number{(showsItems ? ", show = false" : "")}) {{",
                .. (live ? new[] { "  count = Math.min(Math.round(count), 999);", "  if (!(count >= 1)) return;" } : []),
                "  inPlay(() => {",
                "    try {",
                .. (countsTakes ? new[]
                {
                    "      const frame = player.state()?.frame ?? 0, before = leftOf[item];",
                    "      const had = before && before[0] === frame ? before[1] : items.held(item) ?? 0;",
                } : []),
                countsTakes ? "      if (!items.remove(item, { count })) { log.warn(`${item} was not taken.`); return; }" : "      if (!items.remove(item, { count })) log.warn(`${item} was not taken.`);",
                .. (countsTakes ? new[]
                {
                    "      const left = Math.max(had - count, 0);",
                    "      leftOf[item] = [frame, left];",
                } : []),
                .. (showsItems ? new[] { "      if (show) screens.took(item, had - left, left);" } : []),
                "    } catch (err) {",
                "      log.warn(`Cannot take ${item}: ${err}`);",
                "    }",
                "  });",
                "}",
                "",
            ]);
        if (equips.Count > 0)
            help.AddRange(["type Slot = \"weapon\" | \"shield\" | \"tunic\" | \"accessory\" | \"boots\";", ""]);
        if (putsOn)
            help.AddRange(
            [
                "// Longshot puts on only what Link has and can use at his age, and never gives it: otherwise the log says so.",
                "// Boots and a mask go to their button first, and are then switched on.",
                "function putOn(slot: Slot, item: string) {",
                "  inPlay(() => {",
                "    try {",
                .. OwnNotPutOn(project),
                "      if (!items.setEquipment(slot, item)) log.warn(`${item} was not put on: Link does not have it, or cannot use it now (his age).`);",
                "      else if ((slot === \"accessory\" || slot === \"boots\") && !items.setEquipmentWorn(slot, true)) log.warn(`${item} was not switched on.`);",
                "    } catch (err) {",
                "      log.warn(`Cannot put on ${item}: ${err}`);",
                "    }",
                "  });",
                "}",
                "",
            ]);
        if (givesWorn)
            help.AddRange(
            [
                showsWorn ? "// Gives what Link lacks, to keep, and puts it on once he has it. One on its way is not given twice."
                    : "// Gives what Link lacks, to keep (shown over him as one he picks up), and puts it on once he has it. One on its way is not given twice.",
                "const coming: Record<string, boolean> = {};",
                $"function giveAndPutOn(slot: Slot, item: string{(showsWorn ? ", show = false" : "")}) {{",
                "  inPlay(() => {",
                "    if (coming[item]) return;",
                "    try {",
                "      const has = items.held(item);",
                "      if (has === null) { log.warn(`${item} was not given: the game cannot say if Link has it.`); return; }",
                "      if (has > 0) { putOn(slot, item); return; }",
                "      coming[item] = true;",
                "      items.grant(item, { show: true })",
                showsWorn ? "        .then((result) => { coming[item] = false; if (result === \"dropped\") log.warn(`The game cannot give ${item}.`); else { if (show && result === \"given\") showGiven(item, 1); putOn(slot, item); } })"
                    : "        .then((result) => { coming[item] = false; if (result === \"dropped\") log.warn(`The game cannot give ${item}.`); else putOn(slot, item); })",
                "        .catch((err) => { coming[item] = false; log.warn(`Cannot give ${item}: ${err}`); });",
                "    } catch (err) {",
                "      coming[item] = false;",
                "      log.warn(`Cannot give ${item}: ${err}`);",
                "    }",
                "  });",
                "}",
                "",
            ]);
        if (takesOff)
            help.AddRange(
            [
                .. TakesOff(project),
                "// Boots and a mask are switched off and stay on their button; the rest is taken out of its slot.",
                "function takeOff(slot: Slot) {",
                "  inPlay(() => {",
                "    try {",
                "      const off = slot === \"accessory\" || slot === \"boots\"",
                $"        ? items.equipmentWorn(slot) === false || items.setEquipmentWorn(slot, false) : items.clearEquipment(slot){(HasTunic(project.Gear) ? " || (slot === \"tunic\" && clearTunic())" : "")};",
                "      if (!off) log.warn(`Link's ${slot} was not taken off.`);",
                "    } catch (err) {",
                "      log.warn(`Cannot take off Link's ${slot}: ${err}`);",
                "    }",
                "  });",
                "}",
                "",
            ]);
        if (spawns)
        {
            var places = done.SelectMany(row => row.Then).Where(action => action.Kind == "spawn").Select(action => action.At ?? new BlockPlace()).ToList();
            bool nearLink = places.Any(place => place.Kind == "link"), atPoint = places.Any(place => place.Kind != "link");
            help.AddRange(
            [
                "// A place: where an actor appears and the way it faces (yaw in degrees, 0 facing +z; null for the default way).",
                "type Spot = { position: { x: number; y: number; z: number }; yaw: number | null };",
                "",
                "// Link's position and the way he faces (from his actor's rotation; 0 when it cannot be read).",
                "function link(): { position: { x: number; y: number; z: number }; yaw: number } | null {",
                "  const position = player.state()?.position;",
                "  if (!position) return null;",
                "  let yaw = 0;",
                "  try { yaw = actors.list({ type: \"Player\" }).find((me) => me.rotation)?.rotation?.yaw ?? 0; } catch { yaw = 0; }",
                "  return { position, yaw };",
                "}",
                "",
                "function faced(position: { x: number; z: number }, facing: string, me: { position: { x: number; z: number }; yaw: number } | null): number | null {",
                "  if (facing === \"none\" || !me) return null;",
                "  if (facing === \"link\") return me.yaw;",
                "  return Math.atan2(me.position.x - position.x, me.position.z - position.z) * 180 / Math.PI;",
                "}",
                "",
            ]);
            if (nearLink)
                help.AddRange(
                [
                    "// Metres from Link: in front of him (the way he faces), behind, to his left or right, above, or along the map's x axis.",
                    "// Yaw 0 faces +z and 90 faces +x, and his right is +x at yaw 0 (as Longshot's camera rig on Link has x to his right).",
                    "function near(side: string, metres: number, facing: string): Spot | null {",
                    .. (live ? new[] { "  metres = Math.min(Math.max(metres, -1000), 1000);" } : []),
                    "  const me = link();",
                    "  if (!me) return null;",
                    "  const r = me.yaw * Math.PI / 180, ahead = { x: Math.sin(r), z: Math.cos(r) };",
                    "  const way = side === \"front\" ? { x: ahead.x, y: 0, z: ahead.z } : side === \"behind\" ? { x: -ahead.x, y: 0, z: -ahead.z }",
                    "    : side === \"right\" ? { x: ahead.z, y: 0, z: -ahead.x } : side === \"left\" ? { x: -ahead.z, y: 0, z: ahead.x }",
                    "    : side === \"above\" ? { x: 0, y: 1, z: 0 } : { x: 1, y: 0, z: 0 };",
                    "  const position = { x: me.position.x + way.x * metres, y: me.position.y + way.y * metres, z: me.position.z + way.z * metres };",
                    "  return { position, yaw: faced(position, facing, me) };",
                    "}",
                    "",
                ]);
            if (atPoint)
                help.AddRange(
                [
                    "// A point of one map, in the game's metres: nothing appears while another map is loaded.",
                    "function at(map: string, x: number, y: number, z: number, facing: string): Spot | null {",
                    "  if (state().map !== map) { log.warn(`Nothing made: the place is in ${map}, and the map is ${state().map}.`); return null; }",
                    "  const position = { x, y, z };",
                    "  return { position, yaw: faced(position, facing, facing === \"none\" ? null : link()) };",
                    "}",
                    "",
                ]);
            help.AddRange(
            [
                "// A spawn with a limit counts what its own action made (its slot: row and action): those still there for \"at a",
                "// time\" (an actor defeated, or gone with its map, makes room), or every one asked for \"in all\" while the mod runs.",
                "type Made = { asked: number; all: number; keys: string[] };",
                "const made: Record<string, Made> = {};",
                "function spawnAt(type: string, where: () => Spot | null, slot = \"\", most = 0, alive = true) {",
                // (at most none is none, and not as many as asked)
                .. (live ? new[] { "  if (slot !== \"\") {", $"    most = Math.min(Math.floor(most), {MostSpawned});", "    if (!(most >= 1)) return;", "  }" } : []),
                "  inPlay(() => {",
                "    const m = made[slot] ?? (made[slot] = { asked: 0, all: 0, keys: [] });",
                "    if (most > 0) {",
                "      if (alive) m.keys = m.keys.filter((key) => actors.list({ key }).length > 0);",
                "      if ((alive ? m.keys.length + m.asked : m.all) >= most) return;",
                "    }",
                "    const spot = where();",
                "    if (!spot) { log.warn(`Cannot make ${type} appear: there is no place for it (no Link, or another map).`); return; }",
                "    try {",
                "      m.asked++;",
                "      m.all++;",
                "      actors.spawn(spot.yaw === null ? { type, position: spot.position } : { type, position: spot.position, rotation: { yaw: spot.yaw } })",
                "        .then((key) => { m.asked--; if (key === null) log.warn(`${type} was not made.`); else m.keys.push(key); })",
                "        .catch((err) => { m.asked--; log.warn(`Cannot make ${type} appear: ${err}`); });",
                "    } catch (err) {",
                "      log.warn(`Cannot make ${type} appear: ${err}`);",
                "    }",
                "  });",
                "}",
                "",
            ]);
        }
        if (changesHealth || shows || heardFrom.Count > 0)
            help.AddRange(
            [
                "// The actors an actor change changes, listed when it runs: every one of a file, one by its key (the event's own",
                "// actor, or who dealt a hit: never Link), or those of a file near Link (the nearest, or each within some metres).",
                "type Actors = ReturnType<typeof actors.list>;",
                .. byKey ? new[]
                {
                    "function actorsByKey(key: string | null | undefined, file: string): Actors {",
                    "  if (!key) return [];",
                    "  return actors.list({ key, limit: 1 }).filter((a) => a.type !== \"Player\" && (file === \"\" || a.file === file));",
                    "}",
                } : [],
                .. byNear ? new[]
                {
                    "function actorsNear(file: string, within: number, nearest: boolean): Actors {",
                    (live ? "  within = Math.min(Math.max(within, 0), " + FarthestNear.ToString(CultureInfo.InvariantCulture) + ");\n" : "") + "  const at = player.state()?.position;",
                    "  if (!at) return [];",
                    "  // (the nearest still standing: one just defeated is near for a moment with no health left)",
                    "  if (nearest) return actors.list({ file, near: { position: at, within }, nearest: true, limit: 16 }).filter((a) => a.life == null || a.life > 0).slice(0, 1);",
                    "  return actors.list({ file, near: { position: at, within }, limit: 1024 });",
                    "}",
                } : [],
                "",
            ]);
        if (changesHealth)
            help.AddRange(
            [
                "// The health of every actor of one actor file that is here: set to, increased by or decreased by an amount, read",
                "// when the change is made and kept up to the actor's most. Set to 0, or a decrease that reaches 0, defeats it: a hit from",
                "// Link at or above its life through the game's own damage path, so its death and drops play (the mods' damage rules",
                "// apply to it too). An actor without health (no life component, or one that starts invincible, as town",
                "// characters do) is left as it is.",
                "// A hit the actor does not take (one just made is not ready for it: the game drops a hit not taken in three frames) is",
                "// given again every few frames until it falls, for about two seconds.",
                "type Falling = { file: string; tries: number; wait: number };",
                "const falling: Record<string, Falling> = {};",
                "let fallingWatch = false;",
                "function defeat(a: ReturnType<typeof actors.list>[number], file: string): boolean {",
                "  if (falling[a.key]) return true;",
                "  const source = actors.list({ type: \"Player\", limit: 1 })[0]?.actor ?? a.actor;",
                "  if (!actors.damage(a.actor, 65535, source)) return false;",
                "  falling[a.key] = { file, tries: 1, wait: 10 };",
                "  if (!fallingWatch) {",
                "    fallingWatch = true;",
                "    update.on(() => {",
                "      for (const key of Object.keys(falling)) {",
                "        const f = falling[key];",
                "        if (--f.wait > 0) continue;",
                "        try {",
                "          const [now] = actors.list({ key, limit: 1 });",
                "          if (!now || now.life == null || now.life < 1) { delete falling[key]; continue; }",
                "          if (f.tries >= 12) { log.warn(`A ${f.file} did not fall after ${f.tries} hits.`); delete falling[key]; continue; }",
                "          const source = actors.list({ type: \"Player\", limit: 1 })[0]?.actor ?? now.actor;",
                "          if (state().mode === \"play\" && actors.damage(now.actor, 65535, source)) f.tries++;",
                "          f.wait = 10;",
                "        } catch (err) {",
                "          log.warn(`Cannot defeat ${f.file}: ${err}`);",
                "          delete falling[key];",
                "        }",
                "      }",
                "    });",
                "  }",
                "  return true;",
                "}",
                "",
                "function changeActors(file: string, list: () => Actors, op: string, amount: number) {",
                .. (live ? new[] { "  amount = Math.max(0, Math.round(amount));" } : []),
                "  inPlay(() => {",
                "    let changed = 0, defeated = 0, refused = 0, seen = 0;",
                "    try {",
                "      for (const a of list()) {",
                "        seen++;",
                "        if (a.life == null || a.maxLife == null || a.life < 1 || a.maxLife < 1) continue;",
                "        const wanted = op === \"set\" ? amount : op === \"add\" ? a.life + amount : a.life - amount;",
                "        const value = Math.min(a.maxLife, Math.max(0, Math.round(wanted)));",
                "        if (value === 0) {",
                "          if (defeat(a, file)) defeated++; else refused++;",
                "          continue;",
                "        }",
                "        if (value === a.life) continue;",
                "        if (actors.setLife(a.actor, value)) changed++; else refused++;",
                "      }",
                "    } catch (err) {",
                "      log.warn(`Cannot change ${file}: ${err}`);",
                "      return;",
                "    }",
                "    // (Said every time, so the log tells whether the rule ran and what the game took.)",
                "    if (defeated > 0) log.info(`Hit ${defeated} to defeat it: ${file} (the game plays its death).`);",
                "    if (changed > 0) log.info(`Changed the health of ${changed}: ${file}.`);",
                "    if (refused > 0) log.warn(`The game did not take the change of ${refused}: ${file} (not in play, or it cannot be hurt now).`);",
                "    if (defeated + changed + refused === 0)",
                "      log.info(seen === 0 ? `Found none for ${file}.` : `None of ${seen} found for ${file} had health to change.`);",
                "  });",
                "}",
                "",
            ]);
        if (shows)
            help.AddRange(
            [
                "// Shows or hides every actor of one actor file that is here (a hidden one still collides and acts).",
                "function showActors(file: string, list: () => Actors, shown: boolean) {",
                "  inPlay(() => {",
                "    try {",
                "      for (const a of list()) actors.setVisible(a.actor, shown);",
                "    } catch (err) {",
                "      log.warn(`Cannot ${shown ? \"show\" : \"hide\"} ${file}: ${err}`);",
                "    }",
                "  });",
                "}",
                "",
            ]);
        if (setsWorld)
            help.AddRange(
            [
                "// A state of the world (Longshot's names): the game's own logic may write it back later.",
                "function setWorld(name: string, on: boolean) {",
                "  inPlay(() => {",
                "    try {",
                "      if (!world.setState(name, on)) log.warn(`${name} was not set.`);",
                "    } catch (err) {",
                "      log.warn(`Cannot set ${name}: ${err}`);",
                "    }",
                "  });",
                "}",
                "",
            ]);
        if (givesRupees)
        {
            help.AddRange(
            [
                "// Rupees are given as one Link picks up, so the game shows it over him with his new count: the rupee worth that much,",
                "// else as many green ones. The wallet's size holds it.",
                "const worth: Record<number, string> = { 5: \"Blue\", 20: \"Red\", 50: \"Purple\", 200: \"Gold\" };",
                .. (writesRupees ? new[]
                {
                    "// They reach him some frames later, so a change of his rupees asked for meanwhile waits for them: all are made in order.",
                    "let onTheirWay = 0;",
                    "const afterRupees: Array<() => void> = [];",
                    "function rupeesCame() {",
                    "  onTheirWay--;",
                    "  if (onTheirWay === 0) for (const change of afterRupees.splice(0)) change();",
                    "}",
                } : []),
                "function giveRupees(amount: number) {",
                .. (live ? new[] { "  amount = Math.round(amount);", "  if (!(amount >= 1)) return;" } : []),
                "  inPlay(() => {",
                .. (writesRupees ? new[] { "    if (afterRupees.length > 0) { afterRupees.push(() => giveRupees(amount)); return; }" } : []),
                "    const item = `Obj_Rupee_${worth[amount] ?? \"Green\"}`;",
                "    const count = worth[amount] ? 1 : Math.min(amount, 999);",
                "    try {",
                .. (writesRupees ? new[]
                {
                    "      const given = items.grant(item, { count, show: true });",
                    "      onTheirWay++;",
                    "      given.catch((err) => log.warn(`Cannot give Link rupees: ${err}`)).then(rupeesCame);",
                } : ["      items.grant(item, { count, show: true }).catch((err) => log.warn(`Cannot give Link rupees: ${err}`));"]),
                "    } catch (err) {",
                "      log.warn(`Cannot give Link rupees: ${err}`);",
                "    }",
                "  });",
                "}",
                "",
            ]);
        }
        if (setsLink)
        {
            // Magic is a pair of the game's counters, read and written as flags; hearts and rupees are Link's own fields.
            string kinds = changesMagic ? "\"life\" | \"rupees\" | \"magic\"" : "\"life\" | \"rupees\"";
            help.AddRange(
            [
                "// Link's hearts (life, in quarters)" + (changesMagic ? ", rupees or magic" : " or rupees") + ": set to, increased by or decreased by an amount.",
                "// (Hearts set to 0 is a life of 0: a trap's instant fall; a decrease stops at a quarter heart.)",
                "// Read when the change is made, so changes that waited add up. Hearts stay from a quarter heart to Link's most; rupees",
                "// from 0 to his wallet" + (changesMagic ? "; magic from 0 to PlayerStatus.MPMax (0 before he has magic)." : "."),
                "// The game makes a write after the frame, so a second change in the same frame starts from what the first wrote.",
                $"const written: {{ [what: string]: [number, number] }} = {{}};",
                $"function changeLink(what: {kinds}, op: \"set\" | \"add\" | \"sub\", amount: number{(showsRupees ? ", show = false" : "")}) {{",
                .. (live ? new[] { "  amount = Math.max(0, Math.round(amount));" } : []),
                "  inPlay(() => {",
                .. (givesRupees && writesRupees ? new[] { "    if (what === \"rupees\" && onTheirWay > 0) { afterRupees.push(() => changeLink(what, op, amount" + (showsRupees ? ", show" : "") + ")); return; }" } : []),
                "    try {",
                "      const now = player.state();",
                "      if (!now) { log.warn(\"Cannot change Link: there is no Link.\"); return; }",
                .. (killsLink ?
                new[]
                {
                    "      // Hearts set to 0 defeats him with the game's own deadly hit (player.kill), where this Longshot has it: his",
                    "      // death plays, then a fairy or the game over. A life of 0 written would leave him at a quarter heart.",
                    "      if (what === \"life\" && op === \"set\" && amount === 0) {",
                    "        const kill = (player as unknown as { kill?: () => boolean }).kill;",
                    "        // (an API with kill can still run on a game build without its hook: the call then throws, and the life is written)",
                    "        let killed: boolean | null = null;",
                    "        if (typeof kill === \"function\") {",
                    "          try { killed = kill.call(player); } catch { killed = null; }",
                    "        }",
                    "        if (killed !== null) {",
                    "          if (!killed) log.warn(\"Link was not defeated: not in play, or his life is 0 already.\");",
                    "          return;",
                    "        }",
                    "        log.warn(\"Cannot change Link: this game build has no player.kill, so he is left at a quarter heart.\");",
                    "      }",
                } : []),
                "      // A field this build of the game lacks reads null: the most falls back to 20 hearts and 999 rupees.",
                "      let range: [number | null, number, number];",
            ]);
            if (changesMagic)
                help.AddRange(
                [
                    "      if (what === \"magic\") {",
                    "        if (!flags.has(\"PlayerStatus.MP\") || !flags.has(\"PlayerStatus.MPMax\")) { log.warn(\"Cannot change Link's magic: this game has no PlayerStatus.MP.\"); return; }",
                    "        range = [flags.get(\"PlayerStatus.MP\"), 0, flags.get(\"PlayerStatus.MPMax\")];",
                    "      } else if (what === \"life\") range = [now.life, op === \"set\" ? 0 : 1, now.maxLife ?? 80];",
                ]);
            else help.Add("      if (what === \"life\") range = [now.life, op === \"set\" ? 0 : 1, now.maxLife ?? 80];");
            help.AddRange(
            [
                "      else range = [now.rupees, 0, now.maxRupees ?? 999];",
                "      const before = written[what];",
                "      const current = before && before[0] === now.frame ? before[1] : range[0];",
                "      if (current === null) { log.warn(`Cannot change Link: this game does not tell his ${what}.`); return; }",
                "      const wanted = op === \"set\" ? amount : op === \"add\" ? current + amount : current - amount;",
                "      const value = Math.min(Math.max(wanted, range[1]), range[2]);",
                "      if (value === current) return;",
                changesMagic
                    ? "      const done = what === \"magic\" ? flags.set(\"PlayerStatus.MP\", value) : player.set(what === \"life\" ? { life: value } : { rupees: value });"
                    : "      const done = player.set(what === \"life\" ? { life: value } : { rupees: value });",
                .. (showsRupees ? new[]
                {
                    "      if (!done) { log.warn(\"Link was not changed.\"); return; }",
                    "      written[what] = [now.frame, value];",
                    "      if (show && what === \"rupees\") screens.took(\"Obj_Rupee_Green\", current - value, value);",
                } : ["      if (done) written[what] = [now.frame, value];", "      else log.warn(\"Link was not changed.\");"]),
                "    } catch (err) {",
                "      log.warn(`Cannot change Link: ${err}`);",
                "    }",
                "  });",
                "}",
                "",
            ]);
        }

        help.AddRange(MoreHelpers(done, actions, tested, ran, live, project, warnings));

        // (the functions first, then the rules that run them, each in the order of its cards)
        foreach (int i in complete.OrderBy(i => rows[i].When.Kind == "function" ? 0 : 1))
        {
            var row = rows[i];
            string kind = row.When.Kind;
            var names = WaitsFor(row.When);
            string arg = Joined(names);
            int from = code.Count + 1;
            code.Add(CleanName(row.Name) is { Length: > 0 } name
                ? $"// Row {i + 1}, {name}: {Describe(row)}." : $"// Row {i + 1}: {Describe(row)}.");
            bool function = kind == "function";
            var checks = new List<string>();
            if (kind == "flag" && row.If.Op != "any") checks.Add(Check("e.value", row.If.Op, row.If.Value));
            var when = BlockEvents.For(kind);
            // (Longshot's own filter takes one name: any of several is a test of what the event brought)
            bool all = WaitsForAll(row.When), each = when.Listen.Contains("{0}") && names.Count > 1;
            if (names.Count > 0 && !all && !each && (when.Test.Length > 0 || (when.Filter.Length > 0 && names.Count > 1))) checks.Add(NamesTest(when, names));
            // (what this rule gives is an item Link gets too: it does not run for that)
            if (GivesItself(row, done)) checks.Add("!e.mod");
            bool beside = row.And.Count > 1 || checks.Count > 0;
            checks.AddRange([.. row.And.Select(item => Expression(item, beside, row))]);
            code.Add(function ? FunctionCode(row, rows) : all ? $"allDefeated({ListCode(arg, row)}, (e) => {{"
                : each ? $"for (const one of {ListCode(arg, row)}) {when.Listen.Replace("{0}", "one", StringComparison.Ordinal)}"
                : when.Listen.Replace("{0}", ArgCode(when, arg), StringComparison.Ordinal)
                .Replace("{1}", Quote((row.When.Step ?? "").Trim()), StringComparison.Ordinal));
            if (GetsOwn(row, project)) TellItself(code);
            string indent = checks.Count > 0 ? "    " : "  ";
            if (checks.Count > 0) code.Add($"  if ({string.Join(" && ", checks)}) {{");
            code.AddRange(ThenCode(row, rows, arg, $"{i + 1}", indent));
            if (checks.Count > 0) code.Add("  }");
            string filter = all ? "" : when.Filter.Length > 0 && names.Count == 1 ? when.Filter.Replace("{0}", NameCode(names[0]), StringComparison.Ordinal) : when.Fixed;
            code.Add(function ? "}" : filter.Length > 0 ? $"}}, {filter});" : "});");
            lines[i] = (from, code.Count);
            code.Add("");
        }
        foreach (int j in completeRules)
        {
            var rule = rules[j];
            int from = code.Count + 1;
            code.Add(CleanName(rule.Name) is { Length: > 0 } name
                ? $"// Damage rule {j + 1}, {name}: {Describe(rule)}." : $"// Damage rule {j + 1}: {Describe(rule)}.");
            var item = BlockEvents.HitItemOf(rule.With.Trim(), project);
            bool held = item is { Now.Length: > 0 };
            code.Add((held ? $"onlyWhile(() => {item!.Now}, () => " : "") + (rule.Side == "dealt" ? "damageDealt" : "damageTaken") + ".add({");
            if (rule.Scale.Trim().Length > 0) code.Add($"  scale: {Number(rule.Scale)},");
            if (rule.Add.Trim().Length > 0) code.Add($"  add: {Number(rule.Add)},");
            if (rule.Min.Trim().Length > 0) code.Add($"  min: {Number(rule.Min)},");
            if (rule.Max.Trim().Length > 0) code.Add($"  max: {Number(rule.Max)},");
            var where = new List<string>();
            if (rule.Target.Trim().Length > 0) where.Add($"target: {NameCode(rule.Target)}");
            var source = new List<string>();
            if (item is { Source.Length: > 0 }) source.Add($"type: {Quote(item.Source)}");
            if (rule.From.Trim().Length > 0) source.Add($"owner: {NameCode(rule.From)}");
            if (item is not null) where.Add("sourceKind: \"player\"");
            if (source.Count > 0) where.Add($"source: {{ {string.Join(", ", source)} }}");
            if (rule.With.Trim().Length > 0) where.Add($"damageType: {Quote(item?.Kind ?? rule.With.Trim())}");
            if (where.Count > 0) code.Add($"  where: {{ {string.Join(", ", where)} }},");
            code.Add(held ? "}));" : "});");
            if (ActionsOf(rule) is { } then)
            {
                // What else it does waits for the hit to land, with the rule's filters (a hit's first kind of damage is
                // the one the event names, where the rule's with holds for any of the hit's kinds).
                var checks = new List<string>();
                string filter = rule.Side == "dealt"
                    ? rule.Target.Trim().Length > 0 ? $"{{ type: {NameCode(rule.Target)} }}" : ""
                    : "{ type: \"Player\" }";
                if (rule.Side == "dealt" && rule.Target.Trim().Length == 0) checks.Add("e.type !== \"Player\"");
                if (rule.From.Trim().Length > 0) checks.Add($"e.ownerType === {NameCode(rule.From)}");
                if (rule.With.Trim().Length > 0) checks.Add(item?.Code ?? $"e.damageType === {Quote(rule.With.Trim())}");
                code.Add("actors.damaged.on((e) => {");
                string indent = checks.Count > 0 ? "    " : "  ";
                if (checks.Count > 0) code.Add($"  if ({string.Join(" && ", checks)}) {{");
                code.AddRange(ThenCode(then, rows, "", $"rule {j + 1}", indent));
                if (checks.Count > 0) code.Add("  }");
                code.Add(filter.Length > 0 ? $"}}, {filter});" : "});");
            }
            lines[rows.Count + j] = (from, code.Count);
            code.Add("");
        }
        if (flagRows)
        {
            code.Add("listen();");
        }
        else if (code[^1].Length == 0) code.RemoveAt(code.Count - 1);
        int flagCount = complete.Where(i => rows[i].When.Kind == "flag").Select(i => rows[i].When.Arg.Trim()).Distinct().Count();
        if (flagCount > WarnFlags)
            warnings.Add($"The blocks listen to {flagCount} flags. Longshot watches 256 at most, all mods together.");
        if (completeRules.Count > MostRules) warnings.Add($"A mod has at most {MostRules} damage rules at once.");
        warnings.AddRange(TalkWarnings(rows, rules, complete, completeRules, project));
        warnings.AddRange(ScreenWarnings(rows, rules, complete, completeRules, project));
        warnings.AddRange(HudWarnings(rows, rules, complete, completeRules));
        warnings.AddRange(OrderWarnings(rows, complete));
        if (project.Gear.Count > 0) for (int n = 0; n < code.Count; n++) code[n] = BlockEvents.WithOwnSwords(code[n], project);
        var own = OwnNamesIn(code.Concat(help));
        if (own.Count > 0) help.AddRange(OwnHelper(own, project, warnings));
        string helpers = "";
        if (help.Count > 0)
        {
            for (int n = 0; n < help.Count; n++)
                if (Regex.Match(help[n], @"^function (\w+)\(") is { Success: true } made && HelperNames.Contains(made.Groups[1].Value))
                    help[n] = "export " + help[n];
            if (help[^1].Length == 0) help.RemoveAt(help.Count - 1);
            helpers = string.Join('\n', [HelpersMarker, .. ImportsOf(help), "", .. help]) + "\n";
        }
        // The imports go in under the marker once it is known what the code uses, and every block's lines move down with them.
        List<string> imports = [.. ImportsOf(code), .. HelperImport(code, help), ""];
        code.InsertRange(1, imports);
        for (int n = 0; n < lines.Count; n++)
            if (lines[n] is { } span) lines[n] = (span.From + imports.Count, span.To + imports.Count);
        return new BlocksCode(string.Join('\n', code) + "\n", lines, problems, warnings, helpers);
    }
}
