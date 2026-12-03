using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace OcarinaForge.Project;

/// <summary>
/// Blocks: "when / if / and / then" rows and "always" damage rules made in the Character tab, kept in
/// <c>mod/.blocks/main.json</c> (Forge's own, not exported) and compiled one way to <c>mod/src/blocks-main.generated.ts</c>,
/// a script the entry module imports. The permissions follow the code like any script's. Nothing reads hand-written code
/// back into blocks.
/// </summary>
public static class Blocks
{
    public const string Folder = ".blocks";
    public const string FileName = "main.json";
    public const string Generated = "blocks-main.generated.ts";
    /// <summary>
    /// The file's format: 1 had one flag trigger, one condition and one log line to a row; 2 has lists and damage rules; 3
    /// changes Link's hearts and rupees with one action that sets, increases or decreases (2's <c>set-life</c> and <c>set-rupees</c>);
    /// 4 has conditions of many kinds and groups of them (3's <c>{ flag, op, value }</c> is a test of a flag); 5 makes an actor
    /// appear at a place (4's spawn, a number of metres from Link along x, is that place).
    /// </summary>
    public const int Format = 5;
    /// <summary>The line every generated file starts with. A file that lacks it is not Forge's to overwrite.</summary>
    public const string Marker = "// Written by Ocarina Forge from mod/.blocks/main.json. Do not edit: change the blocks.";
    /// <summary>Flags one mod listens to before Forge warns (Longshot's limit is 256, all mods together).</summary>
    public const int WarnFlags = 32;
    /// <summary>The most things one rule does, and the most "and" conditions it has.</summary>
    public const int MostActions = 8;
    /// <summary>The most tests a rule's conditions hold (groups not counted), and how deep groups go (a group in a group in a group).</summary>
    public const int MostConditions = 12, DeepestGroup = 3;

    // ---- the palette ----

    public static readonly BlockKind FlagChanges = new("flag-changes", "a game flag changes",
        "flagChanged.on(fn, { flag }) of longshot/game, guarded by flags.has and tried again at mapLoaded", "state.read",
        BlockStatus.Proven, "Heard in a game run for PlayerStatus.* and the Shop_* flags of the Kokiri shop. A change and its change back within one frame are not seen.");
    public static readonly BlockKind MapLoads = new("map-loaded", "a map has loaded",
        "mapLoaded.on(fn) of longshot/game", "state.read", BlockStatus.Documented,
        "In Longshot's docs; not run by us. The game says a map is loading, then loaded; a map with no name given means any map.");
    public static readonly BlockKind ItemGranted = new("item-granted", "Link gets an item",
        "items.granted.on(fn) of longshot/items", "items.read", BlockStatus.Documented,
        "In Longshot's docs; not run by us. It fires for the game's own gifts and for this mod's grants alike.");
    public static readonly BlockKind NewValue = new("new-value", "the new value is more than / less than / equal to",
        "e.value > N (a plain comparison of the flag's new value)", "none", BlockStatus.Proven, "No permission of its own.");
    public static readonly BlockKind FlagIs = new("flag-is", "a flag is more than / less than / equal to",
        "flags.get(name) of longshot/game, read when the rule runs", "state.read", BlockStatus.Documented,
        "In Longshot's docs; not run by us. A flag the game does not have reads as 0.");
    public static readonly BlockKind GameIs = new("game-is", "the map / Link's age is",
        "state().map and state().age of longshot/game, read when the rule runs", "state.read", BlockStatus.Documented,
        "In Longshot's docs; not run by us. The map by the game's own name, such as KokiriForest_Child (as the map list gives it).");
    public static readonly BlockKind LinkIs = new("link-is", "Link's hearts / most hearts / rupees is",
        "player.state() of longshot/player, read when the rule runs", "state.read", BlockStatus.Documented,
        "In Longshot's docs; not run by us. Hearts in hearts (2.5 is two and a half); no Link (the title screen) reads as 0.");
    public static readonly BlockKind MagicIs = new("magic-is", "Link's magic is",
        "flags.get(\"PlayerStatus.MP\") of longshot/game, read when the rule runs", "state.read", BlockStatus.Preview,
        "Not in Longshot's docs: the game's PlayerStatus.MP counter (a full meter read 480). Reading it was not checked in a game.");
    public static readonly BlockKind ItemHeld = new("item-held", "how many of an item Link holds",
        "items.held(item) of longshot/items, read when the rule runs", "items.read", BlockStatus.Documented,
        "In Longshot's docs; not run by us. An item Link does not have, or no save loaded, reads as 0.");
    public static readonly BlockKind WriteLog = new("write-log", "write to the log",
        "log.info(text) of longshot/log", "none", BlockStatus.Proven, "The line goes to the game's log (start-log.txt). {value}, {previous} and {flag} are filled in.");
    public static readonly BlockKind SetFlag = new("set-flag", "set a flag",
        "flags.set(name, value) of longshot/game", "state.write", BlockStatus.Documented,
        "In Longshot's docs; not run by us. Only a switch or a counter can be written, only in play, and not a flag on Longshot's deny list: otherwise the log says so.");
    public static readonly BlockKind GiveItem = new("give-item", "give Link an item",
        "items.grant(item, { count }) of longshot/items", "items.grant", BlockStatus.Documented,
        "In Longshot's docs; not run by us. The item waits until the game can take it (in play, not in a cutscene). The game's own name, such as Item_Bomb.");
    public static readonly BlockKind TakeItem = new("take-item", "take an item from Link",
        "items.remove(item, { count }) of longshot/items", "items.grant", BlockStatus.Documented,
        "In Longshot's docs; not run by us. Only in play; it takes what Link has, down to none.");
    public static readonly BlockKind Spawn = new("spawn", "make an actor appear",
        "actors.spawn({ type, position, rotation }) of longshot/actors, at a place: near Link (player.state() and his facing from "
        + "actors.list), a point of a map, or a placed actor's point", "actors.spawn", BlockStatus.Documented,
        "In Longshot's docs; not run by us. Needs play; a mod has at most 64 spawned or waiting at once and asks for at most 32 in "
        + "60 frames, and the game makes it up to a second after the ask. A spawned actor goes when its map is left (it is not a "
        + "lasting change). Link's facing comes from his actor's yaw; his left and right follow Longshot's camera docs (x is his "
        + "right); neither was checked in a game.");
    public static readonly BlockKind ChangeLink = new("change-link", "change Link's hearts or rupees",
        "player.state() then player.set({ life } or { rupees }) of longshot/player", "state.write", BlockStatus.Documented,
        "In Longshot's docs; setting hearts was seen working by the owner, increase and decrease were not run. Read and changed when "
        + "play goes on: hearts stay from a quarter heart to Link's most, rupees from 0 to what his wallet holds.");
    /// <summary>
    /// Link's magic: not in Longshot's docs. The game's flag list holds the counters <c>PlayerStatus.MP</c> and
    /// <c>PlayerStatus.MPMax</c> (found by their hashes in the dump, 2026-12-03), and Longshot lets a mod write any counter
    /// not on its deny list.
    /// </summary>
    public static readonly BlockKind ChangeMagic = new("change-magic", "change Link's magic",
        "flags.get(\"PlayerStatus.MP\") and flags.get(\"PlayerStatus.MPMax\"), then flags.set(\"PlayerStatus.MP\", n) of longshot/game",
        "state.write", BlockStatus.Preview,
        "Not in Longshot's docs. The game's flag list has PlayerStatus.MP and PlayerStatus.MPMax, which a mod may write like any "
        + "counter; a full meter read 480. The flag is only a mirror: the game keeps Link's magic in a record among his "
        + "components and sets the flag back to it on the next frame, so a write of the flag alone does not hold. Longshot's "
        + "pull request MagicBeanDev/Longshot#3123 writes that record too; until a Longshot with it is used, this change does not hold.");
    public static readonly BlockKind DamageTaken = new("damage-taken", "the damage Link takes",
        "rules.damageTaken.add({ scale, add, min, max, where }) of longshot/rules", "state.write", BlockStatus.Proven,
        "Multiplying (scale) a hit by the type that dealt it was run in a game by the owner (the damage script). add, min and max are in the docs, not run by us.");
    public static readonly BlockKind DamageDealt = new("damage-dealt", "the damage others take",
        "rules.damageDealt.add({ scale, add, min, max, where }) of longshot/rules", "state.write", BlockStatus.Documented,
        "In Longshot's docs; not run by us. The hits every actor but Link takes.");

    public static IReadOnlyList<BlockKind> Triggers { get; } = [FlagChanges, MapLoads, ItemGranted];
    public static IReadOnlyList<BlockKind> Conditions { get; } = [NewValue, FlagIs, GameIs, LinkIs, MagicIs, ItemHeld];
    public static IReadOnlyList<BlockKind> Actions { get; } = [WriteLog, SetFlag, GiveItem, TakeItem, Spawn, ChangeLink, ChangeMagic];

    /// <summary>The kinds a rule's trigger takes, in the order the choice shows them: kind id and the words after "When".</summary>
    public static readonly (string Kind, string Words, BlockKind Block)[] TriggerKinds =
        [("flag", "a game flag changes", FlagChanges), ("map", "a map has loaded", MapLoads), ("item", "Link gets an item", ItemGranted)];

    /// <summary>The kinds of thing a rule does: kind id, the words after "Then", and the block it is.</summary>
    public static readonly (string Kind, string Words, BlockKind Block)[] ActionKinds =
    [
        ("log", "write to the log", WriteLog), ("set-flag", "set a flag", SetFlag), ("give-item", "give Link an item", GiveItem),
        ("take-item", "take an item from Link", TakeItem), ("spawn", "make an actor appear", Spawn),
        ("link", "change Link's", ChangeLink),
    ];

    /// <summary>
    /// What of Link an action can change: id, the words the choice shows, and the limits checked in the editor (the game's own
    /// limits, Link's most hearts and his wallet, are read when the change runs). Hearts are in hearts here, quarters in the game.
    /// </summary>
    public static readonly (string Id, string Words, double Least, double Most)[] LinkProperties =
        [("hearts", "hearts", 0.25, 20), ("rupees", "rupees", 0, 9999), ("magic", "magic", 0, 1000)];

    /// <summary>How a property is changed: id, the words the choice shows, and the operator the row's line of code shows.</summary>
    /// <summary>The kinds of place: id and the words the choice shows.</summary>
    public static readonly (string Id, string Words)[] PlaceKinds =
        [("link", "near Link"), ("point", "at a point of a map"), ("placement", "at a placed actor")];

    /// <summary>Which side of Link: id, the words, and the code's direction name.</summary>
    public static readonly (string Id, string Words)[] Sides =
        [("front", "in front of him"), ("behind", "behind him"), ("left", "to his left"), ("right", "to his right"), ("above", "above him"),
         ("x", "along the map's x axis")];

    /// <summary>Which way a made actor faces: id and the words.</summary>
    public static readonly (string Id, string Words)[] Facings =
        [("none", "facing the default way"), ("link", "facing the way Link faces"), ("toward", "facing Link")];

    public static readonly (string Op, string Words, string Code)[] ChangeOps =
        [("set", "set to", "="), ("add", "increase by", "+="), ("sub", "decrease by", "-=")];

    public static readonly (string Op, string Words)[] Ops =
        [("any", "has any value"), ("gt", "is more than"), ("lt", "is less than"), ("eq", "is equal to"),
         ("true", "is on (true)"), ("false", "is off (false)"),
         ("ne", "is not equal to"), ("ge", "is at least"), ("le", "is at most")];

    /// <summary>Whether a comparison has a number to compare with (on and off do not).</summary>
    public static bool NeedsNumber(string op) => op is "gt" or "lt" or "eq" or "ne" or "ge" or "le";

    /// <summary>
    /// What a condition can test: id, the words the choice shows, the placeholder of its name box (empty when it has
    /// none), and the block it is.
    /// </summary>
    public static readonly (string Id, string Words, string Arg, BlockKind Block)[] Subjects =
    [
        ("flag", "a flag", "flag", FlagIs), ("map", "the map", "", GameIs), ("age", "Link's age", "", GameIs),
        ("hearts", "Link's hearts", "", LinkIs), ("max-hearts", "Link's most hearts", "", LinkIs),
        ("rupees", "Link's rupees", "", LinkIs), ("magic", "Link's magic", "", MagicIs),
        ("item", "how many Link holds of", "item", ItemHeld),
    ];

    /// <summary>The comparisons a subject takes, in the order its choice shows them.</summary>
    public static string[] OpsFor(string subject) => subject switch
    {
        "flag" => ["eq", "ne", "gt", "ge", "lt", "le", "true", "false"],
        "map" or "age" => ["eq", "ne"],
        _ => ["eq", "ne", "gt", "ge", "lt", "le"],
    };

    /// <summary>The words of a comparison for a subject: a map or an age "is" or "is not" one.</summary>
    public static string OpWords(string subject, string op) => (subject, op) switch
    {
        ("map" or "age", "eq") => "is",
        ("map" or "age", "ne") => "is not",
        _ => Ops.FirstOrDefault(item => item.Op == op).Words ?? op,
    };

    /// <summary>The operator a comparison shows in a condition's line of code.</summary>
    static string OpCode(string op) => op switch
    {
        "ne" => "!=", "gt" => ">", "ge" => ">=", "lt" => "<", "le" => "<=", _ => "==",
    };

    /// <summary>The tests of conditions (groups not counted), in order.</summary>
    public static IEnumerable<BlockCondition> Tests(IEnumerable<BlockCondition> conditions) =>
        conditions.SelectMany(item => item.IsGroup ? Tests(item.Children) : [item]);

    static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
    };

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
        string arg = row.When.Arg.Trim();
        return row.When.Kind switch
        {
            "map" => arg.Length > 0 ? "When " + arg + " loads" : "When a map loads",
            "item" => arg.Length > 0 ? "When Link gets " + arg : "When Link gets an item",
            _ => arg.Length > 0 ? arg : "New rule",
        };
    }

    /// <summary>The title of a damage rule's card: its name, else the side and who dealt the hits.</summary>
    public static string NameOf(DamageBlock rule)
    {
        if (CleanName(rule.Name) is { Length: > 0 } name) return name;
        string from = rule.From.Trim().Length > 0 ? " from " + rule.From.Trim() : "";
        return (rule.Side == "dealt" ? "Damage others take" : "Damage Link takes") + from;
    }

    /// <summary>The blocks a row is made of, so its badge can say how far they have been seen to work.</summary>
    static IEnumerable<BlockKind> BlocksOf(BlockRow row)
    {
        yield return TriggerKinds.FirstOrDefault(item => item.Kind == row.When.Kind).Block ?? FlagChanges;
        if (row.When.Kind == "flag" && row.If.Op != "any") yield return NewValue;
        foreach (var test in Tests(row.And))
            if (Subjects.FirstOrDefault(item => item.Id == test.Subject).Block is { } block) yield return block;
        foreach (var action in row.Then)
            if (action is { Kind: "link", Name: "magic" }) yield return ChangeMagic;
            else if (ActionKinds.FirstOrDefault(item => item.Kind == action.Kind).Block is { } block) yield return block;
    }

    /// <summary>The badge of a row: an error when it is not complete, else the least proven of the blocks it uses.</summary>
    public static RowBadge BadgeOf(BlockRow row)
    {
        if (ProblemsOf(row).Count > 0) return RowBadge.Error;
        return BadgeFor(BlocksOf(row).Select(kind => kind.Status));
    }

    /// <summary>The badge of a damage rule: scale and who dealt it are proven for the hits Link takes; the rest is in the docs only.</summary>
    public static RowBadge BadgeOf(DamageBlock rule)
    {
        if (ProblemsOf(rule).Count > 0) return RowBadge.Error;
        bool proven = rule.Side == "taken" && rule.Target.Trim().Length == 0
            && rule.Add.Trim().Length == 0 && rule.Min.Trim().Length == 0 && rule.Max.Trim().Length == 0;
        return proven ? RowBadge.Proven : RowBadge.Documented;
    }

    static RowBadge BadgeFor(IEnumerable<BlockStatus> statuses) => statuses.DefaultIfEmpty(BlockStatus.Proven).Max() switch
    {
        BlockStatus.Proven => RowBadge.Proven, BlockStatus.Documented => RowBadge.Documented, _ => RowBadge.Preview,
    };

    public static string Path(string projectDir) => System.IO.Path.Combine(ModOverlay.Path(projectDir), Folder, FileName);

    public static string GeneratedPath(string projectDir) => System.IO.Path.Combine(ModScripts.Path(projectDir), Generated);

    public static BlockAction Log(string text) => new("log", Text: text);

    public static BlockRow NewRow(string flag = "", string? name = null) =>
        new(new BlockTrigger("flag", flag), new ValueCondition("any", "0"), [], [Log("{flag}: {previous} -> {value}")], name);

    /// <summary>A new rule for the kind of trigger, with a log line that suits it.</summary>
    public static BlockRow NewRow(string kind, string arg, string? name) =>
        new(new BlockTrigger(kind, arg), new ValueCondition("any", "0"), [],
            [Log(kind switch { "map" => "{map} loaded (from {from})", "item" => "got {count} of {item}", _ => "{flag}: {previous} -> {value}" })], name);

    public static BlockAction NewAction(string kind) => kind switch
    {
        "log" => Log("{flag}: {previous} -> {value}"),
        "set-flag" => new BlockAction(kind, Name: "", Number: "1"),
        "give-item" or "take-item" => new BlockAction(kind, Name: "Item_Bomb", Number: "1"),
        "spawn" => new BlockAction(kind, Name: "", At: new BlockPlace()),
        "link" => new BlockAction(kind, Name: "hearts", Number: "1", Op: "add"),
        _ => throw new ArgumentException("No such action: " + kind),
    };

    public static DamageBlock NewRule(string side = "taken") => new(side, "", "", "2", "", "", "");

    /// <summary>
    /// The row waiting for another kind of trigger: its name cleared, its value condition dropped, and a log line that used
    /// words the new trigger does not have (such as {previous} for a map) given one that suits it.
    /// </summary>
    public static BlockRow WithTrigger(BlockRow row, string kind)
    {
        var made = NewRow(kind, "", row.Name);
        var then = row.Then.Select(action => action.Kind == "log"
            && Regex.Matches(action.Text, @"\{(\w+)\}").Any(hole => !HolesOf(kind).Contains(hole.Groups[1].Value))
                ? made.Then[0] : action).ToList();
        return row with { When = made.When, If = made.If, Then = then };
    }

    // ---- the file ----

    /// <summary>The mod's blocks; none when the file is not there or is not one Forge can read. A file of format 1 is read as format 2.</summary>
    public static BlockFile Read(string projectDir)
    {
        string file = Path(projectDir);
        if (!File.Exists(file)) return new BlockFile(Format, [], null, []);
        try
        {
            var node = JsonNode.Parse(File.ReadAllText(file)) as JsonObject
                ?? throw new InvalidOperationException($"{Folder}/{FileName} is not a file of blocks, so it is left as it is.");
            if ((int?)node["format"] > Format)
                throw new InvalidOperationException($"{Folder}/{FileName} is of a newer Forge than this one, so it is left as it is.");
            return Normalise(Migrate(node).Deserialize<BlockFile>(Json));
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException)
        {
            if (ex is InvalidOperationException && ex.Message.StartsWith(Folder, StringComparison.Ordinal)) throw;
            throw new InvalidOperationException($"{Folder}/{FileName} is not a file of blocks, so it is left as it is.");
        }
    }

    static BlockFile Normalise(BlockFile? read)
    {
        if (read is null || read.Rows is null) throw new InvalidOperationException($"{Folder}/{FileName} is not a file of blocks, so it is left as it is.");
        return read with
        {
            Format = Format,
            Rows = [.. read.Rows.Where(row => row?.When is not null && row.If is not null).Select(Fill)],
            Rules = [.. (read.Rules ?? []).Where(rule => rule is not null)],
        };
    }

    static BlockRow Fill(BlockRow row) => row with { And = row.And ?? [], Then = row.Then ?? [] };

    /// <summary>
    /// Format 1 had <c>when: { flag }</c> and <c>then: { text }</c>; format 2 has a kind of trigger and a list of things to do,
    /// and its <c>set-life</c> / <c>set-rupees</c> are format 3's <c>link</c> action with <c>set</c>.
    /// </summary>
    static JsonObject Migrate(JsonObject file)
    {
        int format = (int?)file["format"] ?? 1;
        if (format >= Format || file["rows"] is not JsonArray rows) return file;
        foreach (var row in rows.OfType<JsonObject>())
        {
            if (format == 1)
            {
                if (row["when"] is JsonObject when && when["kind"] is null)
                {
                    string flag = (string?)when["flag"] ?? "";
                    row["when"] = new JsonObject { ["kind"] = "flag", ["arg"] = flag };
                }
                if (row["then"] is JsonObject then)
                    row["then"] = new JsonArray(new JsonObject { ["kind"] = "log", ["text"] = (string?)then["text"] ?? "" });
            }
            // Format 3's conditions were all flags; a test names its subject now. (Undo's text has no format, and its
            // tests already have a subject, so they are left as they are.)
            if (row["and"] is JsonArray ands)
                foreach (var test in ands.OfType<JsonObject>())
                    if (test["subject"] is null && test["flag"] is not null)
                    {
                        test["subject"] = "flag";
                        test["arg"] = (string?)test["flag"] ?? "";
                        test.Remove("flag");
                    }
            if (row["then"] is JsonArray actions)
                foreach (var action in actions.OfType<JsonObject>())
                    if ((string?)action["kind"] == "spawn" && action["at"] is null)
                        action["at"] = new JsonObject { ["kind"] = "link", ["side"] = "x", ["distance"] = (string?)action["number"] ?? "0", ["facing"] = "none" };
                    else if ((string?)action["kind"] is "set-life" or "set-rupees")
                    {
                        action["name"] = (string?)action["kind"] == "set-life" ? "hearts" : "rupees";
                        action["kind"] = "link";
                        action["op"] = "set";
                    }
        }
        file["format"] = Format;
        return file;
    }

    /// <summary>The rows and rules as text, for undo and for comparing.</summary>
    public static string Serialize(IReadOnlyList<BlockRow> rows, IReadOnlyList<DamageBlock>? rules = null) =>
        JsonSerializer.Serialize(new { rows, rules = rules ?? [] }, Json);

    /// <summary>The rows of a <see cref="Serialize"/> text.</summary>
    public static List<BlockRow> Deserialize(string text) => DeserializeAll(text).Rows;

    /// <summary>The rows and rules of a <see cref="Serialize"/> text.</summary>
    public static (List<BlockRow> Rows, List<DamageBlock> Rules) DeserializeAll(string text)
    {
        var read = Normalise(Migrate(JsonNode.Parse(text) as JsonObject ?? new JsonObject()).Deserialize<BlockFile>(Json));
        return (read.Rows, read.AllRules);
    }

    // ---- checking ----

    public static bool ValidNumber(string text, out double value) =>
        double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value) && double.IsFinite(value);

    static bool ValidWhole(string text, long least, long most, out long value)
    {
        value = 0;
        if (!ValidNumber(text, out double number) || number != Math.Floor(number) || number < least || number > most) return false;
        value = (long)number;
        return true;
    }

    static readonly Regex TypeName = new(@"^[A-Za-z0-9_]{1,63}$", RegexOptions.Compiled);
    static readonly Regex MapName = new(@"^[A-Za-z0-9_.\-]{1,63}$", RegexOptions.Compiled);

    /// <summary>The words that can be put in a log line for a kind of trigger.</summary>
    public static string[] HolesOf(string kind) => kind switch
    {
        "map" => ["map", "from"], "item" => ["item", "count"], _ => ["value", "previous", "flag"],
    };

    /// <summary>
    /// The game's name for a map, as <c>mapLoaded</c>'s <c>e.map</c> and <c>state().map</c> give it: the banc file's stem
    /// without <c>_Static</c> or <c>_Dynamic</c>, such as <c>KokiriForest_Child</c> (seen in a run; docs/formats.md).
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
    /// </summary>
    public static List<string> GameItemNames(IEnumerable<string> packFiles) =>
        [.. packFiles.Select(file => System.IO.Path.GetFileName(file.Replace('\\', '/')).Split('.')[0])
            .Where(name => name.StartsWith("Item_", StringComparison.Ordinal) && name.Length > "Item_".Length)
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

    /// <summary>The words shown beside an item's name: <c>Item_BombBag_Large</c> is "Bomb Bag Large".</summary>
    public static string ItemWords(string item) => MapSelection.DisplayName(item.StartsWith("Item_", StringComparison.Ordinal) ? item[5..] : item);

    /// <summary>
    /// Whether a name is one of the items: the item itself, or a dungeon's item named with its dungeon after it, as the
    /// API takes them (<c>Item_Dungeon_SmallKey_ForestTemple</c> for the pack <c>Item_Dungeon_SmallKey</c>).
    /// </summary>
    public static bool KnownItem(string name, IReadOnlyCollection<string> items) =>
        items.Contains(name) || (name.StartsWith("Item_Dungeon_", StringComparison.Ordinal)
            && name.Split('_') is { Length: > 3 } parts && items.Contains(string.Join('_', parts[..3])));

    static void CheckNumber(List<string> problems, string label, string text, double least, double most, bool whole = false, bool quarters = false)
    {
        if (!ValidNumber(text, out double number)) problems.Add($"{label}: the number is not a number.");
        else if (number < least || number > most) problems.Add($"{label}: the number is from {least.ToString(CultureInfo.InvariantCulture)} to {most.ToString(CultureInfo.InvariantCulture)}.");
        else if (whole && number != Math.Floor(number)) problems.Add($"{label}: the number is a whole number.");
        else if (quarters && number * 4 != Math.Floor(number * 4)) problems.Add($"{label}: hearts go by quarters (0.25).");
    }

    /// <summary>What is wrong with one row, in the words the row shows; empty when it is complete.</summary>
    public static List<string> ProblemsOf(BlockRow row)
    {
        var problems = new List<string>();
        string arg = row.When.Arg.Trim();
        switch (row.When.Kind)
        {
            case "flag":
                if (arg.Length == 0) problems.Add("Name the flag.");
                else if (!FlagHooks.ValidFlag(arg))
                    problems.Add("A flag's name has letters, digits, _ and . only (a struct path such as PlayerStatus.Life is fine).");
                if (row.If.Op != "any")
                {
                    if (!Ops.Any(item => item.Op == row.If.Op)) problems.Add("Choose how the new value is compared.");
                    else if (NeedsNumber(row.If.Op) && !ValidNumber(row.If.Value, out _)) problems.Add("The number to compare with is not a number.");
                }
                break;
            case "map":
                if (arg.Length > 0 && !MapName.IsMatch(arg)) problems.Add("A map's name has letters, digits, _, . and - only (or leave it empty for any map).");
                break;
            case "item":
                if (arg.Length > 0 && !TypeName.IsMatch(arg)) problems.Add("An item's name has letters, digits and _ only, such as Item_Bomb (or leave it empty for any item).");
                break;
            default:
                problems.Add("Choose what the rule waits for.");
                break;
        }
        int tests = Tests(row.And).Count();
        if (tests > MostConditions) problems.Add($"At most {MostConditions} conditions.");
        int number = 0;
        void CheckAll(List<BlockCondition> items, int depth)
        {
            foreach (var item in items)
            {
                if (item.IsGroup)
                {
                    if (item.Group is not ("any" or "all")) problems.Add("Choose whether a group needs any or all of its conditions.");
                    if (item.Children.Count == 0) problems.Add("A group has no conditions: add one, or take the group away.");
                    if (depth >= DeepestGroup) problems.Add($"Groups go at most {DeepestGroup} deep.");
                    CheckAll(item.Children, depth + 1);
                    continue;
                }
                number++;
                string label = $"Condition {number}";
                problems.AddRange(ProblemsOf(item).Select(text => $"{label}: {text}"));
            }
        }
        CheckAll(row.And, 1);
        if (row.Then.Count == 0) problems.Add("Add something to do.");
        if (row.Then.Count > MostActions) problems.Add($"At most {MostActions} things to do.");
        for (int i = 0; i < row.Then.Count; i++)
        {
            var action = row.Then[i];
            string label = row.Then.Count > 1 ? $"Action {i + 1}" : "";
            void Say(string text) => problems.Add(label.Length == 0 ? char.ToUpperInvariant(text[0]) + text[1..] : $"{label}: {text}");
            switch (action.Kind)
            {
                case "log":
                    if (action.Text.Trim().Length == 0) Say($"write what the log line says.");
                    foreach (Match hole in Regex.Matches(action.Text, @"\{(\w+)\}"))
                        if (!HolesOf(row.When.Kind).Contains(hole.Groups[1].Value))
                            problems.Add((label.Length == 0 ? "" : label + ": ") + $"{{{hole.Groups[1].Value}}} is not known here: use {string.Join(", ", HolesOf(row.When.Kind).Select(item => "{" + item + "}"))}.");
                    break;
                case "set-flag":
                    if (action.Name.Trim().Length == 0) Say($"name the flag to set.");
                    else if (!FlagHooks.ValidFlag(action.Name.Trim())) Say($"a flag's name has letters, digits, _ and . only.");
                    if (!ValidWhole(action.Number, int.MinValue, int.MaxValue, out _)) Say($"the value is a whole number (1 turns a switch on, 0 off).");
                    break;
                case "give-item" or "take-item":
                    if (!TypeName.IsMatch(action.Name.Trim())) Say($"name the item, such as Item_Bomb (letters, digits and _).");
                    if (!ValidWhole(action.Number, 1, 999, out _)) Say($"how many is a whole number from 1 to 999.");
                    break;
                case "spawn":
                    if (!TypeName.IsMatch(action.Name.Trim())) Say($"name the actor's type, such as Enemy_Octorok (letters, digits and _).");
                    var at = action.At ?? new BlockPlace();
                    if (!Facings.Any(item => item.Id == at.Facing)) Say("choose which way it faces.");
                    if (at.Kind == "link")
                    {
                        if (!Sides.Any(item => item.Id == at.Side)) Say("choose which side of Link.");
                        CheckNumber(problems, label.Length == 0 ? "Metres" : label + " (metres)", at.Distance, at.Side == "x" ? -1000 : 0, 1000);
                    }
                    else if (at.Kind is "point" or "placement")
                    {
                        if (!MapName.IsMatch(at.Map.Trim()))
                            Say(at.Kind == "point" ? "pick the point: select a node in a map's Actors scene, then Use the selected."
                                : "pick the actor: select one in a map's Actors scene, then Use the selected.");
                        else if (!ValidNumber(at.X, out _) || !ValidNumber(at.Y, out _) || !ValidNumber(at.Z, out _)) Say("the point is not three numbers.");
                    }
                    else Say("choose where it appears.");
                    break;
                case "link":
                    var property = LinkProperties.FirstOrDefault(item => item.Id == action.Name);
                    if (property.Id is null) { Say("choose what of Link to change."); break; }
                    if (!ChangeOps.Any(item => item.Op == action.Op)) { Say("choose to set, increase or decrease."); break; }
                    string what = char.ToUpperInvariant(property.Words[0]) + property.Words[1..];
                    // A set can be any value Link can have; a change is at least the smallest step.
                    double least = action.Op == "set" ? property.Least : property.Id == "hearts" ? 0.25 : 1;
                    CheckNumber(problems, label.Length == 0 ? what : $"{label} ({property.Words})", action.Number, least, property.Most,
                        whole: property.Id != "hearts", quarters: property.Id == "hearts");
                    break;
                default:
                    Say($"choose what to do.");
                    break;
            }
        }
        return problems;
    }

    /// <summary>What is wrong with one damage rule; empty when it is complete.</summary>
    public static List<string> ProblemsOf(DamageBlock rule)
    {
        var problems = new List<string>();
        if (rule.Side is not ("taken" or "dealt")) problems.Add("Choose whose hits the rule changes.");
        if (rule.From.Trim().Length > 0 && !TypeName.IsMatch(rule.From.Trim())) problems.Add("Who dealt it: a type name has letters, digits and _ only (or leave it empty for every hit).");
        if (rule.Target.Trim().Length > 0 && !TypeName.IsMatch(rule.Target.Trim())) problems.Add("Who is hit: a type name has letters, digits and _ only (or leave it empty).");
        var used = new[] { rule.Scale, rule.Add, rule.Min, rule.Max }.Count(text => text.Trim().Length > 0);
        if (used == 0) problems.Add("Say what the rule does to a hit: multiply it, add to it, or keep it above or below a number.");
        if (rule.Scale.Trim().Length > 0) CheckNumber(problems, "Multiply by", rule.Scale, 0, 1000);
        if (rule.Add.Trim().Length > 0) CheckNumber(problems, "Add (quarter hearts)", rule.Add, -1000, 1000, whole: true);
        if (rule.Min.Trim().Length > 0) CheckNumber(problems, "At least (quarter hearts)", rule.Min, 0, 1000, whole: true);
        if (rule.Max.Trim().Length > 0) CheckNumber(problems, "At most (quarter hearts)", rule.Max, 0, 1000, whole: true);
        if (ValidNumber(rule.Min, out double least) && ValidNumber(rule.Max, out double most) && least > most) problems.Add("The least a hit does cannot be more than the most.");
        return problems;
    }

    /// <summary>A new test of a subject, with a comparison and a value that suit it.</summary>
    public static BlockCondition NewTest(string subject = "flag") => subject switch
    {
        "map" => new("map", "", "eq", "KokiriForest_Child"),
        "age" => new("age", "", "eq", "child"),
        "hearts" or "max-hearts" => new(subject, "", "ge", "3"),
        "item" => new("item", "Item_Bomb", "ge", "1"),
        "flag" => new("flag", "", "eq", "1"),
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

    /// <summary>What is wrong with one test of a condition, in the words the row shows; empty when it is complete.</summary>
    public static List<string> ProblemsOf(BlockCondition test)
    {
        var problems = new List<string>();
        string arg = test.Arg.Trim(), value = test.Value.Trim();
        if (!Subjects.Any(item => item.Id == test.Subject)) { problems.Add("choose what to test."); return problems; }
        if (!OpsFor(test.Subject).Contains(test.Op)) { problems.Add("choose how it is compared."); return problems; }
        switch (test.Subject)
        {
            case "flag":
                if (arg.Length == 0) problems.Add("name the flag.");
                else if (!FlagHooks.ValidFlag(arg)) problems.Add("a flag's name has letters, digits, _ and . only.");
                break;
            case "item":
                if (!TypeName.IsMatch(arg)) problems.Add("name the item, such as Item_Bomb (letters, digits and _).");
                break;
            case "map":
                if (!MapName.IsMatch(value)) problems.Add("name the map, such as KokiriForest_Child.");
                return problems;
            case "age":
                if (value is not ("child" or "adult")) problems.Add("Link's age is child or adult.");
                return problems;
        }
        if (NeedsNumber(test.Op))
        {
            if (!ValidNumber(value, out double number)) problems.Add("the number to compare with is not a number.");
            else if (test.Subject is "hearts" or "max-hearts" && number * 4 != Math.Floor(number * 4)) problems.Add("hearts go by quarters (0.25).");
            else if (test.Subject is "rupees" or "magic" or "item" && number != Math.Floor(number)) problems.Add("the number is a whole number.");
        }
        return problems;
    }

    /// <summary>One test or group in words: "Link's hearts is at least 4", "(the map is A or the map is B)".</summary>
    public static string Words(BlockCondition item, bool top = false)
    {
        if (item.IsGroup)
        {
            string inner = string.Join(item.Group == "any" ? " or " : " and ", item.Children.Select(child => Words(child)));
            return top || item.Children.Count < 2 ? inner : "(" + inner + ")";
        }
        string subject = item.Subject switch
        {
            "flag" => item.Arg.Trim(), "item" => "how many Link holds of " + item.Arg.Trim(),
            _ => Subjects.FirstOrDefault(entry => entry.Id == item.Subject).Words ?? item.Subject,
        };
        return $"{subject} {OpWords(item.Subject, item.Op)}{(NeedsNumber(item.Op) || item.Subject is "map" or "age" ? " " + item.Value.Trim() : "")}";
    }

    /// <summary>
    /// A rule's conditions as one line of code, to show under them: <c>(game.map == "A" || game.map == "B") &amp;&amp; Link.hearts &gt;= 4</c>.
    /// Empty when there are none.
    /// </summary>
    public static string ConditionLine(IReadOnlyList<BlockCondition> conditions) =>
        conditions.Count == 0 ? "" : string.Join(" && ", conditions.Select(item => Line(item, conditions.Count > 1)));

    static string Line(BlockCondition item, bool inner)
    {
        if (item.IsGroup)
        {
            string text = string.Join(item.Group == "any" ? " || " : " && ", item.Children.Select(child => Line(child, item.Children.Count > 1)));
            return inner && item.Children.Count > 1 ? "(" + text + ")" : text;
        }
        string value = item.Value.Trim();
        string left = item.Subject switch
        {
            "flag" => $"flags[\"{item.Arg.Trim()}\"]", "map" => "game.map", "age" => "Link.age",
            "item" => $"Link.holds(\"{item.Arg.Trim()}\")", "max-hearts" => "Link.maxHearts", _ => "Link." + item.Subject,
        };
        return item.Op switch
        {
            "true" => left, "false" => "!" + left,
            _ => $"{left} {OpCode(item.Op)} {(item.Subject is "map" or "age" ? "\"" + value + "\"" : value)}",
        };
    }

    // ---- words ----

    static string Number(string text) => double.Parse(text.Trim(), CultureInfo.InvariantCulture).ToString("R", CultureInfo.InvariantCulture);

    static string Phrase(BlockAction action) => action.Kind switch
    {
        "log" => "write to the log",
        "set-flag" => $"set {action.Name.Trim()} to {action.Number.Trim()}",
        "give-item" => $"give Link {action.Number.Trim()} of {action.Name.Trim()}",
        "take-item" => $"take {action.Number.Trim()} of {action.Name.Trim()} from Link",
        "spawn" => $"make {action.Name.Trim()} appear {PlaceWords(action.At ?? new BlockPlace())}",
        "link" => action.Op switch
        {
            "add" => $"increase Link's {action.Name} by {action.Number.Trim()}",
            "sub" => $"decrease Link's {action.Name} by {action.Number.Trim()}",
            _ => $"set Link's {action.Name} to {action.Number.Trim()}",
        },
        _ => action.Kind,
    };

    /// <summary>
    /// An action as a line of code, such as <c>Link.hearts -= 0.5</c>, for the row to show under the action; empty for an
    /// action that is not a property change.
    /// </summary>
    public static string CodeLine(BlockAction action) => action.Kind switch
    {
        "link" => $"Link.{action.Name} {ChangeOps.FirstOrDefault(item => item.Op == action.Op).Code ?? "="} {action.Number.Trim()}",
        "spawn" => $"spawn(\"{action.Name.Trim()}\", {PlaceLine(action.At ?? new BlockPlace())})",
        _ => "",
    };

    /// <summary>A place in words: "2 metres in front of Link, facing Link", "at Obj_GossipStone_A_01 in KokiriForest_Child".</summary>
    public static string PlaceWords(BlockPlace at)
    {
        string where = at.Kind switch
        {
            "point" => $"at ({at.X.Trim()}, {at.Y.Trim()}, {at.Z.Trim()}) in {at.Map.Trim()}",
            "placement" => $"at {(at.Label.Trim().Length > 0 ? at.Label.Trim() : "a placed actor")} in {at.Map.Trim()}",
            _ => at.Side == "x" ? $"{at.Distance.Trim()} metres from Link along the map's x axis"
                : $"{at.Distance.Trim()} metres {(Sides.FirstOrDefault(item => item.Id == at.Side).Words ?? at.Side).Replace("him", "Link").Replace("his", "Link's")}",
        };
        return at.Facing is "link" or "toward" ? where + ", " + Facings.First(item => item.Id == at.Facing).Words : where;
    }

    /// <summary>A place as code: <c>Link.front(2)</c>, <c>at("KokiriForest_Child", 1, 2, 3)</c>, with <c>.facing(Link)</c> when it faces.</summary>
    static string PlaceLine(BlockPlace at)
    {
        string where = at.Kind is "point" or "placement"
            ? $"at(\"{at.Map.Trim()}\", {at.X.Trim()}, {at.Y.Trim()}, {at.Z.Trim()})"
            : $"Link.{(at.Side == "x" ? "alongX" : at.Side)}({at.Distance.Trim()})";
        return at.Facing switch { "link" => where + ".facingAsLink()", "toward" => where + ".facing(Link)", _ => where };
    }

    public static string Describe(BlockRow row)
    {
        string arg = row.When.Arg.Trim();
        string text = row.When.Kind switch
        {
            "map" => arg.Length > 0 ? $"When {arg} has loaded" : "When a map has loaded",
            "item" => arg.Length > 0 ? $"When Link gets {arg}" : "When Link gets an item",
            _ => $"When {arg} changes",
        };
        if (row.When.Kind == "flag" && row.If.Op != "any") text += $", if the new value {Ops.First(item => item.Op == row.If.Op).Words}{(NeedsNumber(row.If.Op) ? " " + row.If.Value.Trim() : "")}";
        if (row.And.Count > 0)
            text += (row.When.Kind == "flag" && row.If.Op != "any" ? ", and " : ", if ") + string.Join(" and ", row.And.Select(item => Words(item, row.And.Count == 1)));
        return text + ", " + (row.Then.Count == 0 ? "do nothing" : string.Join(", then ", row.Then.Select(Phrase)));
    }

    public static string Describe(DamageBlock rule)
    {
        var parts = new List<string>();
        if (rule.Scale.Trim().Length > 0) parts.Add("multiply it by " + rule.Scale.Trim());
        if (rule.Add.Trim().Length > 0) parts.Add("add " + rule.Add.Trim() + " quarter hearts");
        if (rule.Min.Trim().Length > 0) parts.Add("at least " + rule.Min.Trim());
        if (rule.Max.Trim().Length > 0) parts.Add("at most " + rule.Max.Trim());
        string who = rule.Side == "dealt" ? "a hit others take" : "a hit Link takes";
        if (rule.From.Trim().Length > 0) who += " from " + rule.From.Trim();
        if (rule.Target.Trim().Length > 0) who += " on " + rule.Target.Trim();
        return $"Always, for {who}: {string.Join(", ", parts)}";
    }

    static string Quote(string text) => JsonSerializer.Serialize(text);

    /// <summary>The log text as a template literal, with the holes filled from the event.</summary>
    static string Template(string text, string kind, string flag)
    {
        var holes = HolesOf(kind);
        var sb = new StringBuilder("`");
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '{')
            {
                var hole = Regex.Match(text[i..], @"^\{(\w+)\}");
                if (hole.Success && holes.Contains(hole.Groups[1].Value))
                {
                    sb.Append(kind == "flag" && hole.Groups[1].Value == "flag" ? Escape(flag) : "${e." + hole.Groups[1].Value + "}");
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

    // ---- compiling ----

    /// <summary>The test of a value: a switch reads 0 or 1, so on is "not 0" and off is "0".</summary>
    static string Check(string value, string op, string number) => op switch
    {
        "true" => $"{value} !== 0", "false" => $"{value} === 0",
        "gt" => $"{value} > {Number(number)}", "lt" => $"{value} < {Number(number)}", "ne" => $"{value} !== {Number(number)}",
        "ge" => $"{value} >= {Number(number)}", "le" => $"{value} <= {Number(number)}", _ => $"{value} === {Number(number)}",
    };

    /// <summary>The code of one thing a rule does.</summary>
    static string ActionCode(BlockAction action, string kind, string flag) => action.Kind switch
    {
        "log" => $"log.info({Template(action.Text, kind, flag)});",
        "set-flag" => $"setFlag({Quote(action.Name.Trim())}, {Number(action.Number)});",
        "give-item" => $"giveItem({Quote(action.Name.Trim())}, {Number(action.Number)});",
        "take-item" => $"takeItem({Quote(action.Name.Trim())}, {Number(action.Number)});",
        "spawn" => $"spawnAt({Quote(action.Name.Trim())}, () => {PlaceCode(action.At ?? new BlockPlace())});",
        "link" => $"changeLink({Quote(action.Name switch { "hearts" => "life", "magic" => "magic", _ => "rupees" })}, {Quote(action.Op)}, "
            + $"{(action.Name == "hearts" ? (double.Parse(action.Number.Trim(), CultureInfo.InvariantCulture) * 4).ToString("R", CultureInfo.InvariantCulture) : Number(action.Number))});",
        _ => "",
    };

    /// <summary>The code of a condition: a test, or a group in brackets when it stands beside others.</summary>
    static string Expression(BlockCondition item, bool inner)
    {
        if (item.IsGroup)
        {
            string text = string.Join(item.Group == "any" ? " || " : " && ", item.Children.Select(child => Expression(child, item.Children.Count > 1)));
            return inner && item.Children.Count > 1 ? "(" + text + ")" : text;
        }
        string value = item.Value.Trim();
        return item.Subject switch
        {
            "flag" => Check($"read({Quote(item.Arg.Trim())})", item.Op, value),
            "map" => $"state().map {(item.Op == "ne" ? "!==" : "===")} {Quote(value)}",
            "age" => $"state().age {(item.Op == "ne" ? "!==" : "===")} {Quote(value)}",
            "hearts" => Check("stat(\"life\")", item.Op, Quarters(value)),
            "max-hearts" => Check("stat(\"maxLife\")", item.Op, Quarters(value)),
            "rupees" => Check("stat(\"rupees\")", item.Op, value),
            "magic" => Check("magic()", item.Op, value),
            _ => Check($"held({Quote(item.Arg.Trim())})", item.Op, value),
        };

        static string Quarters(string hearts) =>
            (double.Parse(hearts, CultureInfo.InvariantCulture) * 4).ToString("R", CultureInfo.InvariantCulture);
    }

    /// <summary>A place as the generated code's call that finds it when the change is made.</summary>
    static string PlaceCode(BlockPlace at) => at.Kind is "point" or "placement"
        ? $"at({Quote(at.Map.Trim())}, {Number(at.X)}, {Number(at.Y)}, {Number(at.Z)}, {Quote(at.Facing)})"
        : $"near({Quote(at.Side)}, {Number(at.Distance)}, {Quote(at.Facing)})";

    /// <summary>The generated script for the rows and rules. One that is not complete is left out of the code and says why.</summary>
    public static BlocksCode Compile(IReadOnlyList<BlockRow> rows, IReadOnlyList<DamageBlock>? rules = null)
    {
        rules ??= [];
        var problems = rows.Select(row => (IReadOnlyList<string>)ProblemsOf(row))
            .Concat(rules.Select(rule => (IReadOnlyList<string>)ProblemsOf(rule))).ToList();
        var lines = new List<(int From, int To)?>(Enumerable.Repeat<(int, int)?>(null, rows.Count + rules.Count));
        var warnings = new List<string>();
        var complete = Enumerable.Range(0, rows.Count).Where(i => problems[i].Count == 0).ToList();
        var completeRules = Enumerable.Range(0, rules.Count).Where(j => problems[rows.Count + j].Count == 0).ToList();
        var code = new List<string> { Marker };
        if (complete.Count == 0 && completeRules.Count == 0)
        {
            code.Add("// No complete rows yet: this file does nothing until there is one.");
            return new BlocksCode(string.Join('\n', code) + "\n", lines, problems, warnings);
        }
        var done = complete.Select(i => rows[i]).ToList();
        var actions = done.SelectMany(row => row.Then.Select(action => action.Kind)).ToHashSet();
        bool flagRows = done.Any(row => row.When.Kind == "flag"), mapRows = done.Any(row => row.When.Kind == "map"),
            itemRows = done.Any(row => row.When.Kind == "item");
        var tested = done.SelectMany(row => Tests(row.And)).Select(test => test.Subject).ToHashSet();
        bool reads = tested.Contains("flag"), readsGame = tested.Contains("map") || tested.Contains("age"),
            readsLink = tested.Overlaps(["hearts", "max-hearts", "rupees"]), readsMagic = tested.Contains("magic"),
            readsItems = tested.Contains("item");
        bool setsFlags = actions.Contains("set-flag"), spawns = actions.Contains("spawn"),
            setsLink = actions.Contains("link"),
            changesMagic = done.Any(row => row.Then.Any(action => action is { Kind: "link", Name: "magic" })),
            gives = actions.Contains("give-item"), takes = actions.Contains("take-item");
        // The game queues a given item itself; the other changes it refuses outside play.
        bool waits = setsFlags || takes || spawns || setsLink;

        var game = new List<string>();
        if (flagRows || reads || setsFlags || changesMagic || readsMagic) game.Add("flags");
        if (flagRows) game.Add("flagChanged");
        if (flagRows || mapRows) game.Add("mapLoaded");
        if (waits || readsGame) game.Add("state");
        if (waits) game.Add("update");
        if (game.Count > 0) code.Add($"import {{ {string.Join(", ", game)} }} from \"longshot/game\";");
        if (done.Count > 0) code.Add("import log from \"longshot/log\";");
        if (itemRows || gives || takes || readsItems) code.Add("import items from \"longshot/items\";");
        if (spawns || setsLink || readsLink) code.Add("import player from \"longshot/player\";");
        if (spawns) code.Add("import actors from \"longshot/actors\";");
        var sides = completeRules.Select(j => rules[j].Side).Distinct().Order(StringComparer.Ordinal).ToList();
        if (sides.Count > 0)
            code.Add($"import {{ {string.Join(", ", sides.Select(side => side == "dealt" ? "damageDealt" : "damageTaken"))} }} from \"longshot/rules\";");
        code.Add("");

        if (flagRows)
            code.AddRange(
            [
                "// A flag is listened to once the game has it (the game's flags exist after the first map), so this asks again at each map.",
                "// A flag has one listener, however many rows name it.",
                "type Change = { previous: number; value: number };",
                "const handlers: Record<string, Array<(e: Change) => void>> = {};",
                "const listening: Record<string, boolean> = {};",
                "",
                "function when(flag: string, run: (e: Change) => void) {",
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
                "",
            ]);
        if (reads)
            code.AddRange(
            [
                "// A flag the game does not have reads as 0.",
                "function read(flag: string): number {",
                "  try { return flags.has(flag) ? flags.get(flag) : 0; } catch { return 0; }",
                "}",
                "",
            ]);
        if (readsLink)
            code.AddRange(
            [
                "// Link's hearts (life, in quarters), most hearts or rupees now; no Link (the title screen) reads as 0.",
                "function stat(what: \"life\" | \"maxLife\" | \"rupees\"): number {",
                "  try { return player.state()?.[what] ?? 0; } catch { return 0; }",
                "}",
                "",
            ]);
        if (readsMagic)
            code.AddRange(
            [
                "// Link's magic is the game's PlayerStatus.MP counter (a full meter read 480); a game without it reads as 0.",
                "function magic(): number {",
                "  try { return flags.has(\"PlayerStatus.MP\") ? flags.get(\"PlayerStatus.MP\") : 0; } catch { return 0; }",
                "}",
                "",
            ]);
        if (readsItems)
            code.AddRange(
            [
                "// How many of an item Link holds; none, or no save loaded, reads as 0.",
                "function held(item: string): number {",
                "  try { return items.held(item) ?? 0; } catch { return 0; }",
                "}",
                "",
            ]);
        if (waits)
            code.AddRange(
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
            code.AddRange(
            [
                "// A flag the game keeps read only is refused: the log says so.",
                "function setFlag(flag: string, value: number) {",
                "  inPlay(() => {",
                "    try {",
                "      if (!flags.set(flag, value)) log.warn(`${flag} was not set.`);",
                "    } catch (err) {",
                "      log.warn(`Cannot set ${flag}: ${err}`);",
                "    }",
                "  });",
                "}",
                "",
            ]);
        if (gives)
            code.AddRange(
            [
                "// The item waits in the mod's queue until the game can take it.",
                "function giveItem(item: string, count: number) {",
                "  try {",
                "    items.grant(item, { count }).catch((err) => log.warn(`Cannot give ${item}: ${err}`));",
                "  } catch (err) {",
                "    log.warn(`Cannot give ${item}: ${err}`);",
                "  }",
                "}",
                "",
            ]);
        if (takes)
            code.AddRange(
            [
                "function takeItem(item: string, count: number) {",
                "  inPlay(() => {",
                "    try {",
                "      if (!items.remove(item, { count })) log.warn(`${item} was not taken.`);",
                "    } catch (err) {",
                "      log.warn(`Cannot take ${item}: ${err}`);",
                "    }",
                "  });",
                "}",
                "",
            ]);
        if (spawns)
        {
            var places = done.SelectMany(row => row.Then).Where(action => action.Kind == "spawn").Select(action => action.At ?? new BlockPlace()).ToList();
            bool nearLink = places.Any(place => place.Kind == "link"), atPoint = places.Any(place => place.Kind != "link");
            code.AddRange(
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
                code.AddRange(
                [
                    "// Metres from Link: in front of him (the way he faces), behind, to his left or right, above, or along the map's x axis.",
                    "// Yaw 0 faces +z and 90 faces +x, and his right is +x at yaw 0 (as Longshot's camera rig on Link has x to his right).",
                    "function near(side: string, metres: number, facing: string): Spot | null {",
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
                code.AddRange(
                [
                    "// A point of one map, in the game's metres: nothing appears while another map is loaded.",
                    "function at(map: string, x: number, y: number, z: number, facing: string): Spot | null {",
                    "  if (state().map !== map) { log.warn(`Nothing made: the place is in ${map}, and the map is ${state().map}.`); return null; }",
                    "  const position = { x, y, z };",
                    "  return { position, yaw: faced(position, facing, facing === \"none\" ? null : link()) };",
                    "}",
                    "",
                ]);
            code.AddRange(
            [
                "function spawnAt(type: string, where: () => Spot | null) {",
                "  inPlay(() => {",
                "    const spot = where();",
                "    if (!spot) { log.warn(`Cannot make ${type} appear: there is no place for it (no Link, or another map).`); return; }",
                "    try {",
                "      actors.spawn(spot.yaw === null ? { type, position: spot.position } : { type, position: spot.position, rotation: { yaw: spot.yaw } })",
                "        .then((key) => { if (key === null) log.warn(`${type} was not made.`); })",
                "        .catch((err) => log.warn(`Cannot make ${type} appear: ${err}`));",
                "    } catch (err) {",
                "      log.warn(`Cannot make ${type} appear: ${err}`);",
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
            code.AddRange(
            [
                "// Link's hearts (life, in quarters)" + (changesMagic ? ", rupees or magic" : " or rupees") + ": set to, increased by or decreased by an amount. Read",
                "// when the change is made, so changes that waited add up. Hearts stay from a quarter heart to Link's most; rupees",
                "// from 0 to his wallet" + (changesMagic ? "; magic from 0 to PlayerStatus.MPMax (0 before he has magic)." : "."),
                "// The game makes a write after the frame, so a second change in the same frame starts from what the first wrote.",
                $"const written: {{ [what: string]: [number, number] }} = {{}};",
                $"function changeLink(what: {kinds}, op: \"set\" | \"add\" | \"sub\", amount: number) {{",
                "  inPlay(() => {",
                "    try {",
                "      const now = player.state();",
                "      if (!now) { log.warn(\"Cannot change Link: there is no Link.\"); return; }",
                "      // A field this build of the game lacks reads null: the most falls back to 20 hearts and 999 rupees.",
                "      let range: [number | null, number, number];",
            ]);
            if (changesMagic)
                code.AddRange(
                [
                    "      if (what === \"magic\") {",
                    "        if (!flags.has(\"PlayerStatus.MP\") || !flags.has(\"PlayerStatus.MPMax\")) { log.warn(\"Cannot change Link's magic: this game has no PlayerStatus.MP.\"); return; }",
                    "        range = [flags.get(\"PlayerStatus.MP\"), 0, flags.get(\"PlayerStatus.MPMax\")];",
                    "      } else if (what === \"life\") range = [now.life, 1, now.maxLife ?? 80];",
                ]);
            else code.Add("      if (what === \"life\") range = [now.life, 1, now.maxLife ?? 80];");
            code.AddRange(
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
                "      if (done) written[what] = [now.frame, value];",
                "      else log.warn(\"Link was not changed.\");",
                "    } catch (err) {",
                "      log.warn(`Cannot change Link: ${err}`);",
                "    }",
                "  });",
                "}",
                "",
            ]);
        }

        foreach (int i in complete)
        {
            var row = rows[i];
            string kind = row.When.Kind, arg = row.When.Arg.Trim();
            int from = code.Count + 1;
            code.Add(CleanName(row.Name) is { Length: > 0 } name
                ? $"// Row {i + 1}, {name}: {Describe(row)}." : $"// Row {i + 1}: {Describe(row)}.");
            var checks = new List<string>();
            if (kind == "flag" && row.If.Op != "any") checks.Add(Check("e.value", row.If.Op, row.If.Value));
            if (kind == "map" && arg.Length > 0) checks.Add($"e.map === {Quote(arg)}");
            if (kind == "item" && arg.Length > 0) checks.Add($"e.item === {Quote(arg)}");
            bool beside = row.And.Count > 1 || checks.Count > 0;
            checks.AddRange([.. row.And.Select(item => Expression(item, beside))]);
            code.Add(kind switch
            {
                "map" => "mapLoaded.on((e) => {",
                "item" => "items.granted.on((e) => {",
                _ => $"when({Quote(arg)}, (e) => {{",
            });
            string indent = checks.Count > 0 ? "    " : "  ";
            if (checks.Count > 0) code.Add($"  if ({string.Join(" && ", checks)}) {{");
            foreach (var action in row.Then) code.Add(indent + ActionCode(action, kind, arg));
            if (checks.Count > 0) code.Add("  }");
            code.Add("});");
            lines[i] = (from, code.Count);
            code.Add("");
        }
        foreach (int j in completeRules)
        {
            var rule = rules[j];
            int from = code.Count + 1;
            code.Add(CleanName(rule.Name) is { Length: > 0 } name
                ? $"// Damage rule {j + 1}, {name}: {Describe(rule)}." : $"// Damage rule {j + 1}: {Describe(rule)}.");
            code.Add((rule.Side == "dealt" ? "damageDealt" : "damageTaken") + ".add({");
            if (rule.Scale.Trim().Length > 0) code.Add($"  scale: {Number(rule.Scale)},");
            if (rule.Add.Trim().Length > 0) code.Add($"  add: {Number(rule.Add)},");
            if (rule.Min.Trim().Length > 0) code.Add($"  min: {Number(rule.Min)},");
            if (rule.Max.Trim().Length > 0) code.Add($"  max: {Number(rule.Max)},");
            var where = new List<string>();
            if (rule.Target.Trim().Length > 0) where.Add($"target: {Quote(rule.Target.Trim())}");
            if (rule.From.Trim().Length > 0) where.Add($"source: {{ owner: {Quote(rule.From.Trim())} }}");
            if (where.Count > 0) code.Add($"  where: {{ {string.Join(", ", where)} }},");
            code.Add("});");
            lines[rows.Count + j] = (from, code.Count);
            code.Add("");
        }
        if (flagRows)
        {
            code.Add("listen();");
            code.Add("mapLoaded.on(() => listen());");
        }
        else if (code[^1].Length == 0) code.RemoveAt(code.Count - 1);
        int flagCount = complete.Where(i => rows[i].When.Kind == "flag").Select(i => rows[i].When.Arg.Trim()).Distinct().Count();
        if (flagCount > WarnFlags)
            warnings.Add($"The blocks listen to {flagCount} flags. Longshot watches 256 at most, all mods together.");
        if (completeRules.Count > 64) warnings.Add("A mod has at most 64 rules at once, damage rules included.");
        return new BlocksCode(string.Join('\n', code) + "\n", lines, problems, warnings);
    }

    static string Hash(string text) => System.Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    // ---- writing ----

    /// <summary>
    /// Keeps the rows and rules and writes the script made from them, which the entry module imports. A script that was
    /// changed by hand (no marker, or not as Forge wrote it) is not overwritten: the new code goes to <c>mod/.blocks/main.new.ts</c>.
    /// </summary>
    public static BlocksSync Save(string projectDir, IReadOnlyList<BlockRow> rows, IReadOnlyList<DamageBlock>? rules = null)
    {
        rules ??= [];
        var code = Compile(rows, rules);
        string file = GeneratedPath(projectDir);
        var previous = Read(projectDir);
        string message;
        bool written = true;
        if (File.Exists(file) && (!File.ReadAllText(file).StartsWith(Marker, StringComparison.Ordinal)
            || (previous.Written is not null && Hash(File.ReadAllText(file)) != previous.Written)))
        {
            string aside = System.IO.Path.Combine(ModOverlay.Path(projectDir), Folder, "main.new.ts");
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(aside)!);
            RunJournal.Writing(aside);
            File.WriteAllText(aside, code.Text);
            written = false;
            message = $"{ModScripts.Folder}/{Generated} was changed by hand, so it was not overwritten. The code the blocks make is in "
                + $"mod/{Folder}/main.new.ts. Delete the script to have Forge write it again, or use Convert to script to keep your version.";
        }
        else
        {
            if (File.Exists(file))
            {
                RunJournal.Writing(file);
                File.WriteAllText(file, code.Text);
                ModScripts.AddNeeded(projectDir);
            }
            else
            {
                var template = new ScriptTemplate("blocks", "Blocks", "", Generated, ModScripts.Detect(code.Text), code.Text);
                if (!ModScripts.HasEntry(projectDir))
                    ModScripts.Create(projectDir, ModScripts.Templates.First(item => item.Id == "blank"), System.IO.Path.GetFileName(ModScripts.Entry));
                ModScripts.Create(projectDir, template, Generated);
            }
            message = $"Saved. The code is {ModScripts.Folder}/{Generated}, which {System.IO.Path.GetFileName(ModScripts.Entry)} imports.";
        }
        string json = System.IO.Path.GetDirectoryName(Path(projectDir))!;
        Directory.CreateDirectory(json);
        RunJournal.Writing(Path(projectDir));
        string hash = written ? Hash(code.Text) : previous.Written ?? "";
        File.WriteAllText(Path(projectDir), JsonSerializer.Serialize(new BlockFile(Format, [.. rows], hash.Length == 0 ? null : hash, [.. rules]), Json));
        return new BlocksSync(code, written, message);
    }

    /// <summary>
    /// Makes a script of your own from the generated code and takes the blocks away (the block file is kept as
    /// <c>main.json.bak</c>): from then on it is your code. One way.
    /// </summary>
    public static string Convert(string projectDir, string name)
    {
        if (!ModScripts.ValidName(name) || name.Contains(".generated.", StringComparison.Ordinal))
            throw new InvalidOperationException($"\"{name}\" is not a file name for a script: letters, digits, _ and -, then .ts.");
        if (File.Exists(System.IO.Path.Combine(ModScripts.Path(projectDir), name)))
            throw new InvalidOperationException($"{name} is already there.");
        string generated = GeneratedPath(projectDir);
        string text;
        if (File.Exists(generated)) text = File.ReadAllText(generated);
        else
        {
            var read = Read(projectDir);
            text = Compile(read.Rows, read.AllRules).Text;
        }
        text = text.StartsWith(Marker, StringComparison.Ordinal)
            ? "// Made from blocks by Ocarina Forge, then converted to a script. It is yours now: edit it freely.\n" + text[(Marker.Length + 1)..]
            : text;
        ModScripts.Create(projectDir, new ScriptTemplate("converted", "From blocks", "", name, ModScripts.Detect(text), text), name);
        if (File.Exists(generated)) ModScripts.Delete(projectDir, Generated);
        string blocks = Path(projectDir);
        if (File.Exists(blocks))
        {
            RunJournal.Writing(blocks + ".bak");
            File.Move(blocks, blocks + ".bak", overwrite: true);
        }
        string aside = System.IO.Path.Combine(ModOverlay.Path(projectDir), Folder, "main.new.ts");
        if (File.Exists(aside)) File.Delete(aside);
        return name;
    }
}
