using System.Text.RegularExpressions;

namespace OcarinaForge.Project;

/// <summary>
/// Blocks: "when / if / and / then" rows and "always" damage rules made in the Forge tab, kept in
/// <c>mod/.blocks/main.json</c> (Forge's own, not exported) and compiled one way to <c>mod/src/blocks-main.generated.ts</c>,
/// a script the entry module imports. The permissions follow the code like any script's. Nothing reads hand-written code
/// back into blocks.
/// </summary>
public static partial class Blocks
{
    public const string Folder = ".blocks";
    public const string FileName = "main.json";
    public const string Generated = "blocks-main.generated.ts";
    /// <summary>The functions the generated script calls (give an item, change Link's hearts...), apart from it so that it shows only the blocks.</summary>
    public const string GeneratedHelpers = "blocks-helpers.generated.ts";
    /// <summary>
    /// The file's format: 1 had one flag trigger, one condition and one log line to a row; 2 has lists and damage rules; 3
    /// changes Link's hearts and rupees with one action that sets, increases or decreases (2's <c>set-life</c> and <c>set-rupees</c>);
    /// 4 has conditions of many kinds and groups of them (3's <c>{ flag, op, value }</c> is a test of a flag); 5 makes an actor
    /// appear at a place (4's spawn, a number of metres from Link along x, is that place); 7 has functions (a row whose
    /// trigger is <c>function</c>, with its <c>inputs</c>) and the <c>run</c> action, and reads 6's files unchanged; 8 has trigger areas, time, songs, saves and the
    /// mod's own actors (<c>:PaleWolf</c>), and the actions wait, sound, message, Navi and travel, and reads 7's files unchanged;
    /// 9 has the mod's own conversations (the triggers <c>talk-begins</c> and <c>talk-ends</c>, the test and the action <c>talk</c>), and reads 8's files unchanged;
    /// 10 has the mod's own quests (the trigger, the test and the action <c>quest</c>) and its own items (<c>:MoonDisc</c>), and reads 9's files unchanged;
    /// 11 has boxes of several names (a trigger's, with <c>which</c>, the test <c>defeated</c>, and a function's inputs with <c>list</c>), and reads 10's files unchanged;
    /// 12 has a flag's number made more or less (<c>set-flag</c> with <c>add</c> or <c>sub</c>), an item of the mod's own that Link uses, sounds that come from somewhere, markers on the map and prompts at a button, and reads 11's files unchanged.
    /// </summary>
    public const int Format = 12;
    /// <summary>The line every generated file starts with. A file that lacks it is not Forge's to overwrite.</summary>
    public const string Marker = "// Written by Ocarina Forge from mod/.blocks/main.json. Do not edit: change the blocks.";
    /// <summary>The first line of the helpers' file.</summary>
    public const string HelpersMarker = "// Written by Ocarina Forge: the functions blocks-main.generated.ts uses. Do not edit: change the blocks.";
    /// <summary>Flags one mod listens to before Forge warns (Longshot's limit is 256, all mods together).</summary>
    public const int WarnFlags = 32;
    /// <summary>The most things one rule does, and the most "and" conditions it has.</summary>
    public const int MostActions = 8;
    /// <summary>The most tests a rule's conditions hold (groups not counted), and how deep groups go (a group in a group in a group).</summary>
    public const int MostConditions = 12, DeepestGroup = 3;

    /// <summary>The tests of conditions (groups not counted), in order.</summary>
    public static IEnumerable<BlockCondition> Tests(IEnumerable<BlockCondition> conditions) =>
        conditions.SelectMany(item => item.IsGroup ? Tests(item.Children) : [item]);

    /// <summary>The names a rule's name box holds, each once: the one, or any of several where it takes them (<see cref="BlockEvent.TakesList"/>). None for any.</summary>
    public static List<string> WaitsFor(BlockTrigger when) => BlockEvents.For(when.Kind).TakesList ? [.. NamesOf(when.Arg).Distinct(StringComparer.Ordinal)] : when.Arg.Trim() is { Length: > 0 } one ? [one] : [];

    /// <summary>Whether a rule waits until every one of its actors is defeated.</summary>
    static bool WaitsForAll(BlockTrigger when) => when is { Kind: "died", Which: "all" };

    const string ListNote = "Run in Longshot's fake game; not run in a game yet.";

    // ---- names and badges ----

    /// <summary>The longest name a rule's card keeps.</summary>
    public const int MaxName = 80;

    /// <summary>A name as kept: one line, no control characters, trimmed, not longer than <see cref="MaxName"/>.</summary>
    public static string CleanName(string? name)
    {
        string one = new([.. (name ?? "").Where(c => !char.IsControl(c))]);
        one = one.Trim();
        return one.Length > MaxName ? one[..MaxName].TrimEnd() : one;
    }

    /// <summary>The title a rule's card shows: its name, else what it waits for, else "New rule".</summary>
    public static string NameOf(BlockRow row)
    {
        if (CleanName(row.Name) is { Length: > 0 } name) return name;
        if (row.When.Kind == "quest") return QuestTitle(row.When);
        string arg = row.When.Arg.Trim();
        var when = BlockEvents.For(row.When.Kind);
        if (WaitsForAll(row.When) && NamesOf(arg) is { Count: > 0 } all) return all.Count < 2 ? $"When every {ListWords(arg, "and")} is defeated" : $"When {ListWords(arg, "and")} are all defeated";
        return arg.Length > 0 && when.Title.Length > 0 ? when.Title.Replace("{0}", BlockEvents.ArgWords(when, arg), StringComparison.Ordinal) : when.AnyTitle;
    }

    /// <summary>The title of a damage rule's card: its name, else the side and who dealt the hits.</summary>
    public static string NameOf(DamageBlock rule)
    {
        if (CleanName(rule.Name) is { Length: > 0 } name) return name;
        string from = rule.From.Trim().Length > 0 ? " from " + rule.From.Trim() : "";
        string with = rule.With.Trim().Length > 0 ? " with " + Shown(rule.With) : "";
        return (rule.Side == "dealt" ? "Damage others take" : "Damage Link takes") + from + with;
    }

    /// <summary>
    /// The options a row uses, each with its own status, its words and why: the trigger, the value test, each condition's
    /// subject and each action. An action's status is the option's, not its kind's: setting Link's hearts was run in a
    /// game, increasing them was not; one world state was seen working, another failed.
    /// </summary>
    public static IEnumerable<(BlockStatus Status, string What, string Note)> StatusesOf(BlockRow row)
    {
        var trigger = TriggerKinds.FirstOrDefault(item => item.Kind == row.When.Kind).Block ?? FlagChanges;
        yield return (trigger.Status, trigger.Title, trigger.Note);
        if (row.When.Kind == "link-blocks" && row.When.Arg.Trim().Length > 0)
            yield return (BlockStatus.Proven, "Link blocks a hit from an actor", BlockEvents.NeedsGuardSource);
        if (BlockEvents.For(row.When.Kind).TakesList && (WaitsForAll(row.When) || WaitsFor(row.When).Count > 1))
            yield return (BlockStatus.Preview, WaitsForAll(row.When) ? "all of some actors are defeated" : "a rule for any of several names", ListNote);
        if (row.AllInputs.Any(IsList)) yield return (BlockStatus.Preview, "a function's input that is a list", ListNote);
        if (row.When.Kind == "flag" && row.If.Op != "any") yield return (NewValue.Status, NewValue.Title, NewValue.Note);
        foreach (var test in Tests(row.And))
            if (SubjectsFor(row.When.Kind).FirstOrDefault(item => item.Id == test.Subject).Block is { } block)
                yield return test.Subject == "link:shield" ? (BlockStatus.Proven, "Link's shield is",
                        "Run in a game by the owner (2026-12-23, Longshot nightly 1759): a rule for the Hylian Shield ran at his blocks with it.")
                    : test.Subject == "hit:with" && BlockEvents.HitItemOf(test.Value.Trim()) is { } item
                        ? item.Name == "Weapon_Sword_Master"
                            ? (BlockStatus.Proven, "hit with " + item.Name, "Run in a game by the owner (2026-12-24): a rule for the Master Sword ran at his hits with it.")
                            : (BlockStatus.Preview, "hit with " + Shown(item.Name), BlockEvents.HitItemNote)
                    : (block.Status, block.Title, block.Note);
        var fields = BlockEvents.For(row.When.Kind).Fields.Where(field => field.Testable).ToDictionary(field => field.Name);
        if (row.Then.Any(action => ShownNamesIn(action, row, "").Any())) yield return (ShownName.Status, ShownName.Title, ShownName.Note);
        foreach (string hole in row.Then.Where(HasText).SelectMany(action => ValuesIn(action, row)).Distinct().Where(fields.ContainsKey))
            yield return (fields[hole].Status, $"the log's {{{hole}}}", fields[hole].Note);
        foreach (string hole in ValueHolesOf(row))
        {
            var read = ReadBlock(SubjectOf(hole));
            yield return hole == "link:shield" ? (BlockStatus.Proven, "the log's {link:shield}",
                    "Seen in a game run (2026-12-23, Longshot nightly 1759): blocks with the Deku, Hylian and Mirror Shield each named it.")
                : (read.Status, $"the log's {{{hole}}}", read.Note);
        }
        foreach (string hole in LiveIn(row))
        {
            // What the game has then and a hit's size were seen in a game; the rest of what an event brings not yet.
            yield return hole == "hit:amount" ? (BlockStatus.Proven, "{hit:amount} given to a function",
                    "Run in a game by the owner (2026-12-24): a rule on Link's hits gave a function the hit's size, for his hearts.")
                : EventHole(row.When.Kind, hole) is not null
                ? (BlockStatus.Preview, $"{{{hole}}} given to a function", "What the event brought: run in Longshot's fake game; not run in a game yet.")
                : (BlockStatus.Proven, $"{{{hole}}} given to a function",
                    "Run in a game by the owner (2026-12-23): a rule on Link's block gave a function {link:hearts} and {link:magic}, for his hearts and rupees.");
            if (fields.TryGetValue(hole, out var field)) yield return (field.Status, $"the event's {{{hole}}}", field.Note);
            else if (hole != "link:magic" && EventHole(row.When.Kind, hole) is null && ReadBlock(SubjectOf(hole)) is { } read) yield return (read.Status, $"{{{hole}}}", read.Note);
        }
        foreach (var action in row.Then)
        {
            if (StatusOf(action) is { } status) yield return status;
            if (TargetStatus(action) is { } target) yield return target;
        }
    }

    /// <summary>The values of the game a row's texts have (<c>{link:hearts}</c>, <c>{map:file}</c>), not the ones its trigger brings.</summary>
    public static IEnumerable<string> ValueHolesOf(BlockRow row) => row.Then.Where(HasText).SelectMany(action => ValuesIn(action, row))
        .Where(hole => EventHole(row.When.Kind, hole) is null && GameValues.Find(hole) is not null).Distinct();

    /// <summary>
    /// The values a text of a rule with this trigger can have, for a list: what the trigger brings, then what any rule can read. (One
    /// of a flag or an item that is named can be there too: <see cref="Knows"/>.)
    /// </summary>
    public static string[] AllHolesOf(string kind) => [.. HolesOf(kind), .. BlockValues.Holes.Where(hole => !HolesOf(kind).Contains(hole))];

    /// <summary>Whether a rule with this trigger can read a value.</summary>
    public static bool Knows(string kind, string hole) => EventHole(kind, hole) is not null || GameValues.Find(hole) is not null;

    /// <summary>The status of one action's option, with its words and why; null for an action of no known kind.</summary>
    public static (BlockStatus Status, string What, string Note)? StatusOf(BlockAction action)
    {
        bool zero = ValidNumber(action.Number, out double number) && number == 0;
        if (ShowsTaken(action)) return (ScreenBlocks.ShowsTaken.Status, ScreenBlocks.ShowsTaken.Title, ScreenBlocks.ShowsTaken.Note);
        if (ShowsGiven(action)) return (ScreenBlocks.ShowsGiven.Status, ScreenBlocks.ShowsGiven.Title, ScreenBlocks.ShowsGiven.Note);
        switch (action.Kind)
        {
            case "set-flag" when action.Op is "add" or "sub":
                return (BlockStatus.Preview, "increase or decrease a flag's number", $"{GameBlocks.Seen} By 1, for each of two enemies. Two rules that change it in the same frame both count.");
            case "link" when action.Name == "magic":
                return (ChangeMagic.Status, ChangeMagic.Title, ChangeMagic.Note);
            case "link" when action is { Name: "hearts", Op: "set" } && zero:
                return (BlockStatus.Proven, "set Link's hearts to 0",
                    "Defeats Link with Longshot's player.kill() (MagicBeanDev/Longshot#3143, in v4.0.0; an older Longshot leaves him at a "
                    + "quarter heart). Run in game runs (2026-12-07): Link fell at once, twice. The defeat reads as Link's own hit (whose hit player).");
            case "link" when action is { Name: "hearts", Op: "set" }:
                return (BlockStatus.Proven, "set Link's hearts", "Run in a game by the owner.");
            case "link" when action is { Name: "hearts", Op: "add" }:
                return (BlockStatus.Proven, "increase Link's hearts", "Run in a game by the owner (2026-12-04): Link's hearts went up at each hit on an Octorok.");
            case "link" when action is { Name: "rupees", Op: "set" }:
                return (BlockStatus.Proven, "set Link's rupees", "Run in a game by the owner (2026-12-04): his rupees were set to 10.");
            case "link" when action is { Name: "rupees", Op: "add" }:
                return (BlockStatus.Proven, "increase Link's rupees",
                    "Run in a game by the owner (2026-12-23, Longshot nightly 1759): given as a rupee he picks up, with the game's window over him. "
                    + "Needs Longshot v4.2.0.");
            case "link" when action is { Name: "rupees", Op: "sub" }:
                return (BlockStatus.Proven, "decrease Link's rupees", "Run in games by the owner (said 2026-12-07): his rupees went down.");
            case "link" when action is { Name: "hearts", Op: "sub" }:
                return (BlockStatus.Proven, "decrease Link's hearts", "Run in a game by the owner (2026-12-04): Link's hearts went down at each hit on a Tektite.");
            case "give-item" when IsOwn(action.Name, out _):
                return (BlockStatus.Preview, "give Link an item of yours", "Seen in a game run (2026-12-27, nightly-1947).");
            case "spawn" when action.Op == "alive":
                return (BlockStatus.Proven, "make at most a number of actors appear at a time",
                    "Run in a game by the owner (2026-12-04): at most 1 at a time, made again once the last was gone.");
            case "spawn" when action.Op == "total":
                return (BlockStatus.Proven, "make at most a number of actors appear in all",
                    "Run in a game by the owner (2026-12-04): at most 1 in all made one cow, and a second Octorok's hit made none.");
            case "spawn" when (action.At?.Kind ?? "link") == "link":
                return (BlockStatus.Proven, "make an actor appear near Link",
                    "Run in a game by the owner (2026-12-04): Npc_Hylia_Malon_Child was made 2 metres behind Link, facing him, as each Octorok appeared.");
            case "spawn":
                return (Spawn.Status, "make an actor appear at a point or a placed actor", Spawn.Note);
            // Seen in the owner's game runs (2026-12-23, Longshot nightly 1759). A given item is then put on by the same call as one he has.
            case "equip" when action is { Text: "shield" or "sword" or "boots", Op: "wear" or "give" } or { Text: "tunic", Op: "wear" or "off" }:
                return (BlockStatus.Proven, $"{BlockValues.ChangeWords(BlockValues.ValueOf(action)!, action.Op)}: Link's {action.Text}",
                    "Run in a game by the owner (2026-12-23): the Goron Tunic and Iron Boots he had were put on, the Mirror Shield, Broken Giant's Knife and "
                    + "Hover Boots he lacked were given and put on, the tunic was taken off, and child Link's sword and shield were refused for adult Link.");
            case "link":
                string property = LinkProperties.FirstOrDefault(item => item.Id == action.Name).Words ?? action.Name;
                string op = ChangeOps.FirstOrDefault(item => item.Op == action.Op).Words ?? action.Op;
                return (BlockStatus.Preview, $"{op} Link's {property}", "In Longshot's docs (writes.md); not run in a game yet.");
            case "actor" when action is { Text: "health", Op: "set" } && zero:
                return (BlockStatus.Proven, "defeat an actor (health 0)",
                    "Run in a game by the owner: Octoroks and Tektites fell at once, the game's death and drops played.");
            case "actor" when action is { Text: "health", Op: "sub" }:
                return (BlockStatus.Proven, "decrease an actor's health",
                    "Seen in a game run (2026-12-07, Longshot main f11da3bc8, the guard-test mod driven over the control bridge): each block took 3 of a Wolfos's 9, and the third, reaching 0, "
                    + "defeated it through the game's damage (its death played).");
            case "actor" when BlockProperties.Property(action.Text) is { } changed:
                return (changed.Status, $"change an actor's {changed.Words}", changed.Note);
            case "world" when BlockProperties.World(action.Name) is { } state:
                return (state.Status, "the world: " + state.Words, state.Note);
        }
        return ActionKinds.FirstOrDefault(item => item.Kind == action.Kind).Block is { } block ? (block.Status, block.Title, block.Note) : null;
    }

    /// <summary>What a row uses that no game run has confirmed yet, in words with why: the warning its badge carries.</summary>
    public static List<string> Unconfirmed(BlockRow row) =>
        StatusesOf(row).Where(item => item.Status != BlockStatus.Proven).Select(item => $"{item.What}: {item.Note}").Distinct().ToList();

    /// <summary>What a damage rule uses that no game run has confirmed yet, in words.</summary>
    public static List<string> Unconfirmed(DamageBlock rule)
    {
        // Seen in an owner's run (2026-12-05): both sides, with a kind of damage, multiply, add, at least and at most.
        var parts = new List<string>();
        if (rule.Target.Trim().Length > 0) parts.Add("only hits to " + rule.Target.Trim());
        if (BlockEvents.HitItemOf(rule.With.Trim()) is { } item) parts.Add($"hit with {Shown(item.Name)}: {BlockEvents.HitItemNote}");
        if (ActionsOf(rule) is { } then)
            parts.AddRange(StatusesOf(then).Where(item => item.Status != BlockStatus.Proven).Select(item => $"{item.What}: {item.Note}"));
        return parts.Distinct().ToList();
    }

    /// <summary>
    /// A damage rule's other actions as the hit row that does them: Link is hit (the damage Link takes) or an actor is hit (the
    /// damage others take), so they are checked, described and made as a row's are. Null when the rule has none. The rule's
    /// own filters (who dealt it, to whom, with what) are the listener's, made by <see cref="Compile"/>.
    /// </summary>
    public static BlockRow? ActionsOf(DamageBlock rule) => rule.AllThen.Count == 0 ? null
        : new BlockRow(new BlockTrigger(rule.Side == "dealt" ? "hit" : "link-hit", ""), new ValueCondition("any", "0"), [], rule.AllThen);

    /// <summary>The badge of a row: an error when it is not complete, else Proven only when every option it uses is.</summary>
    public static RowBadge BadgeOf(BlockRow row)
    {
        if (ProblemsOf(row).Count > 0) return RowBadge.Error;
        return StatusesOf(row).All(item => item.Status == BlockStatus.Proven) ? RowBadge.Proven : RowBadge.Preview;
    }

    /// <summary>The badge of a damage rule: Proven unless it limits the hits to one type of actor or does something else not run yet.</summary>
    public static RowBadge BadgeOf(DamageBlock rule)
    {
        if (ProblemsOf(rule).Count > 0) return RowBadge.Error;
        return Unconfirmed(rule).Count == 0 ? RowBadge.Proven : RowBadge.Preview;
    }

    /// <summary>
    /// The export's lines for the blocks that use what no game run has confirmed: one line naming each such rule and what
    /// in it, so the build output says it as the panel's badges do, and what the panel says under the code. Rules that are
    /// not complete are left out of the code and are not named here.
    /// </summary>
    public static void ExportWarnings(string projectDir, List<string> warnings)
    {
        BlockFile file;
        try { file = Read(projectDir); }
        catch (InvalidOperationException) { return; }
        var said = new List<string>();
        var project = BlockProject.Of(projectDir);
        var problems = AllProblems(file.Rows, file.AllRules, project);
        foreach (var (row, i) in file.Rows.Select((row, i) => (row, i)))
        {
            if (problems[i].Count > 0) continue;
            var parts = StatusesOf(row).Where(item => item.Status != BlockStatus.Proven).Select(item => item.What).Distinct().ToList();
            if (parts.Count > 0) said.Add($"\"{NameOf(row)}\" ({string.Join(", ", parts)})");
        }
        foreach (var (rule, j) in file.AllRules.Select((rule, j) => (rule, j)))
        {
            if (problems[file.Rows.Count + j].Count > 0) continue;
            var parts = Unconfirmed(rule);
            if (parts.Count > 0) said.Add($"\"{NameOf(rule)}\" ({string.Join(", ", parts)})");
        }
        if (said.Count > 0)
            warnings.Add("Blocks: these rules use what no game run has confirmed yet, so they may not work as their words say: "
                + string.Join("; ", said) + ".");
        // (what the panel says under the code: a rule that starts a conversation the mod has not got, and the like)
        warnings.AddRange(LeftOut(file.Rows, file.AllRules, project).Concat(Compile(file.Rows, file.AllRules, project).Warnings).Select(note => $"Blocks: {note}"));
    }

    public static BlockAction Log(string text) => new("log", Text: text);

    public static BlockRow NewRow(string flag = "", string? name = null) =>
        new(new BlockTrigger("flag", flag), new ValueCondition("any", "0"), [], [Log(BlockEvents.For("flag").Log)], name);

    /// <summary>A new rule for the kind of trigger, with a log line that suits it.</summary>
    public static BlockRow NewRow(string kind, string arg, string? name) =>
        new(new BlockTrigger(kind, arg), new ValueCondition("any", "0"), [],
            [Log(BlockEvents.For(kind).Log)], name);

    /// <summary>A new action of the kind. A log line is one that suits the rule's trigger, as a new rule's is.</summary>
    public static BlockAction NewAction(string kind, string trigger = "flag") => kind switch
    {
        "log" => Log(BlockEvents.For(trigger).Log),
        "set-flag" => new BlockAction(kind, Name: "", Number: "1"),
        "give-item" or "take-item" => new BlockAction(kind, Name: "Item_Bomb", Number: "1"),
        "spawn" => new BlockAction(kind, Name: "", At: new BlockPlace()),
        "link" => new BlockAction(kind, Name: "hearts", Number: "1", Op: "add"),
        "actor" => new BlockAction(kind, Name: "", Text: "health", Number: "1", Op: "sub"),
        "world" => new BlockAction(kind, Name: "openForest", Op: "on"),
        "run" or "cutscene" or "talk" or "quest" or "screen" or "travel" => new BlockAction(kind),
        "hud" => new BlockAction(kind, Name: GameHud.Whole),
        "wait" => new BlockAction(kind, Number: "2"),
        "navi" => new BlockAction(kind, Name: GameBlocks.NaviLines[0].Name),
        "sound" or "map-sound" => new BlockAction(kind),
        "actor-sound" => new BlockAction(kind, Which: TargetsFor(trigger).Contains("event") ? "event" : "nearest"),
        MapMarkers.Kind => new BlockAction(kind, At: new BlockPlace("point"), Which: "point"),
        ButtonPrompts.Kind => new BlockAction(kind, Which: ButtonPrompts.UsualButton),
        "message" => new BlockAction(kind, Text: "Something happened"),
        "equip" => BlockValues.NewChange("link:shield"),
        "change" => BlockValues.NewChange("link:hearts"),
        _ => throw new ArgumentException("No such action: " + kind),
    };

    public static DamageBlock NewRule(string side = "taken") => new(side, "", "", "2", "", "", "");

    /// <summary>A new load-time change: an Octorok's most health set to 4.</summary>
    public static ActorTuning NewTuning() => new("Enemy_Octorok", "max-health", "set", "4");

    /// <summary>
    /// The row waiting for another kind of trigger: its name cleared, its value condition dropped, and a log line that used
    /// values the new trigger does not have (such as {flag:previous} for a map) given one that suits it.
    /// </summary>
    public static BlockRow WithTrigger(BlockRow row, string kind)
    {
        var made = NewRow(kind, "", row.Name);
        var then = row.Then.Select(action => HasText(action)
            && GameValues.NamesIn(action.Text).Any(hole => !Knows(kind, hole))
                ? action with { Text = made.Then[0].Text } : action).ToList();
        return row with { When = made.When, If = made.If, And = KeepFor(row.And, kind), Then = then, Inputs = kind == "function" ? row.Inputs : null };

        // (a test of what the old event brought means nothing for the new one: it goes, and an emptied group with it)
        static List<BlockCondition> KeepFor(List<BlockCondition> items, string kind) =>
        [
            .. items.Select(item => item.IsGroup ? item with { Items = KeepFor(item.Children, kind) } : item)
                .Where(item => item.IsGroup ? item.Children.Count > 0 : BlockEvents.AnyField(item.Subject) is null || BlockEvents.Field(kind, item.Subject) is not null),
        ];
    }

    /// <summary>The words that can be put in a log line for a kind of trigger.</summary>
    public static string[] HolesOf(string kind) => BlockEvents.For(kind).Holes;

    /// <summary>
    /// The game's name for a map, as <c>mapLoaded</c>'s <c>e.map</c> and <c>state().map</c> give it: the banc file's stem
    /// without <c>_Static</c> or <c>_Dynamic</c>, such as <c>KokiriForest_Child</c> (seen in a run; docs/formats/lighting.md).
    /// </summary>
    public static string GameMapName(string banc)
    {
        string stem = System.IO.Path.GetFileName(banc.Replace('\\', '/')).Split('.')[0];
        foreach (string suffix in new[] { "_Static", "_Dynamic" })
            if (stem.EndsWith(suffix, StringComparison.Ordinal)) return stem[..^suffix.Length];
        return stem;
    }

    /// <summary>The maps whose game name is like a typed one that is not a map: the same but for case, or holding it.</summary>
    public static List<string> MapsLike(string typed, IEnumerable<string> maps) => NamesLike(typed, maps);

    /// <summary>The names like a typed one that is not among them: the same but for case, or holding it (at most four).</summary>
    public static List<string> NamesLike(string typed, IEnumerable<string> names)
    {
        typed = typed.Trim();
        if (typed.Length == 0) return [];
        return [.. names.Where(name => name.Contains(typed, StringComparison.OrdinalIgnoreCase))
            .OrderBy(name => name.StartsWith(typed, StringComparison.OrdinalIgnoreCase) ? 0 : 1)
            .ThenBy(name => name, StringComparer.Ordinal).Take(4)];
    }

    /// <summary>
    /// The game's items by the name the mod API takes and gives them (<c>items.grant</c>, <c>items.granted</c>): the
    /// name of the item's actor, such as <c>Item_Bomb</c>, read from the dump's actor packs (<c>Pack/Actor/Item_*.pack.zs</c>).
    /// His swords, shields, tunics, boots, Bow and Slingshot are held by names of their own (<c>Weapon_Shield_Hylian</c>).
    /// </summary>
    public static List<string> GameItemNames(IEnumerable<string> packFiles) =>
        [.. packFiles.Select(file => System.IO.Path.GetFileName(file.Replace('\\', '/')).Split('.')[0])
            .Where(name => (name.StartsWith("Item_", StringComparison.Ordinal) && name.Length > "Item_".Length) || HeldGear.ContainsKey(name))
            .Distinct().Order(StringComparer.Ordinal)];

    /// <summary>
    /// The kinds of actor the spawn list offers, by the start of the actor's name, with the word shown beside each. The
    /// rest (map pieces <c>Land_*</c>, effects, sounds, music, cutscene pieces) can still be typed.
    /// </summary>
    public static readonly (string Prefix, string Kind)[] SpawnKinds =
    [
        ("Enemy_", "enemy"), ("Npc_", "character"), ("Animal_", "animal"), ("EnvironmentalAnimal_", "animal"), ("Obj_", "object"),
        ("FldObj_", "object"), ("TBox_", "chest"), ("Item_", "item"), ("Weapon_", "weapon"), ("Armor_", "armour"), ("Shop_", "shop"),
    ];

    /// <summary>Every actor of the game by the name <c>actors.spawn</c> takes: the dump's actor packs (<c>Pack/Actor/&lt;type&gt;.pack</c>).</summary>
    public static List<string> GameActorNames(IEnumerable<string> packFiles) =>
        [.. packFiles.Select(file => System.IO.Path.GetFileName(file.Replace('\\', '/')).Split('.')[0])
            .Where(name => TypeName.IsMatch(name)).Distinct().Order(StringComparer.Ordinal)];

    /// <summary>The kind an actor is listed under for spawning ("enemy", "character" …), or null when the list leaves it out.</summary>
    public static string? SpawnKind(string actor) =>
        SpawnKinds.FirstOrDefault(entry => actor.StartsWith(entry.Prefix, StringComparison.Ordinal)).Kind;

    /// <summary>What Link holds under another name than <c>Item_...</c>, with its words. (Masks are lent, so they are not here.)</summary>
    static readonly Dictionary<string, string> HeldGear = BlockValues.Equipment.Where(item => item.Slot != "accessory")
        .Select(item => (item.Name, item.Note)).Concat([("Weapon_Range_SlingShot", "the Slingshot"), ("Weapon_Range_Bow", "the Bow")])
        .ToDictionary(item => item.Item1, item => item.Item2, StringComparer.Ordinal);

    /// <summary>The words shown beside an item's name: <c>Item_BombBag_Large</c> is "Bomb Bag Large".</summary>
    public static string ItemWords(string item) => IsOwn(item, out string own) ? own : HeldGear.TryGetValue(item, out string? gear) ? gear : MapSelection.DisplayName(item.StartsWith("Item_", StringComparison.Ordinal) ? item[5..] : item);

    /// <summary>
    /// Whether a name is one of the items: the item itself, or a dungeon's item named with its dungeon after it, as the
    /// API takes them (<c>Item_Dungeon_SmallKey_ForestTemple</c> for the pack <c>Item_Dungeon_SmallKey</c>).
    /// </summary>
    public static bool KnownItem(string name, IReadOnlyCollection<string> items) =>
        items.Contains(name) || (name.StartsWith("Item_Dungeon_", StringComparison.Ordinal)
            && name.Split('_') is { Length: > 3 } parts && items.Contains(string.Join('_', parts[..3])));

    /// <summary>A new test of a subject, with a comparison and a value that suit it.</summary>
    public static BlockCondition NewTest(string subject = "flag") => subject switch
    {
        _ when BlockEvents.AnyField(subject) is { } field => field.Number ? new(subject, "", "ge", "1") : new(subject, "", "eq", ""),
        "map:file" => new(subject, "", "eq", "KokiriForest_Child"),
        "cutscene:playing" or "talk:open" => new(subject, "", "eq", BlockValues.NoEquipment),
        "quest" => new("quest", "", "done"),
        "screen" => new("screen", "", "true", ""),
        "hud" => new("hud", GameHud.Whole, "true", ""),
        "map-sound" => new("map-sound", "", "true", ""),
        "defeated" => new("defeated", Op: "all"),
        "link:age" => new(subject, "", "eq", "child"),
        "game:doing" => new(subject, "", "eq", GameDoing.Menu),
        "area" => new("area", "", "eq", ""),
        "time:hour" => new(subject, "", "ge", "18"),
        "world" => new("world", "openForest", "true", ""),
        "link:hearts" or "link:maxHearts" => new(subject, "", "ge", "3"),
        "item:count" or "item:total" => new(subject, "Item_Bomb", "ge", "1"),
        _ when BlockValues.SlotOf(subject) is { } slot => new(subject, "", "eq", BlockValues.Equipment.First(item => item.Slot == slot).Name),
        "flag" => new("flag", "", "eq", "1"),
        _ when BlockValues.Of(subject) is null => throw new ArgumentException($"No condition is called {subject}."),
        _ => new(subject, "", "ge", "1"),
    };

    /// <summary>
    /// The conditions with the one at <paramref name="path"/> (indexes from the top, then into groups) changed, or
    /// taken away when <paramref name="change"/> gives null.
    /// </summary>
    public static List<BlockCondition> ChangeAt(IReadOnlyList<BlockCondition> items, IReadOnlyList<int> path, Func<BlockCondition, BlockCondition?> change)
    {
        var list = items.ToList();
        if (path.Count == 0 || path[0] < 0 || path[0] >= list.Count) return list;
        if (path.Count == 1)
        {
            if (change(list[path[0]]) is { } changed) list[path[0]] = changed;
            else list.RemoveAt(path[0]);
            return list;
        }
        var group = list[path[0]];
        list[path[0]] = group with { Items = ChangeAt(group.Children, [.. path.Skip(1)], change) };
        return list;
    }

    /// <summary>The conditions with one more at the end of the group at <paramref name="path"/> (the top when the path is empty).</summary>
    public static List<BlockCondition> AddAt(IReadOnlyList<BlockCondition> items, IReadOnlyList<int> path, BlockCondition item) =>
        path.Count == 0 ? [.. items, item] : ChangeAt(items, path, group => group with { Items = [.. group.Children, item] });
}
