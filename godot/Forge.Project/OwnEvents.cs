using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>
/// What an event of the mod's own is made of, a cutscene's (<see cref="CutsceneEvents"/>) and a conversation's
/// (<see cref="OwnTalkExport"/>) alike: rows in the game's two tables of events, a placed <c>EventRequestActor</c> with a logic
/// module that asks for the event while a flag is on, and the names of who speaks in it.
/// </summary>
public static class OwnEvents
{
    /// <summary>The talk step that takes any speaker, and the actors of the game's events that do such steps.</summary>
    public const string Talk = "EventTalkWithSpeakerName", TalkActor = "GameSystemActor", Requester = "EventRequestActor";

    /// <summary>The message file characters' names are in.</summary>
    public const string NameFile = "ActorMsg/Npc";

    /// <summary>The speaker of a line that names nobody: a character the game has no name for.</summary>
    public const string Nobody = "Npc_Hylia_MN_0XX_Default";

    /// <summary>The most characters Forge puts in a row of the text box by itself. (The game's own longest is a little more.)</summary>
    public const int RowWidth = ConversationExport.LineLength - 13;

    public const string Groups = ".groups"; // (the end of the patch that adds logic groups)

    /// <summary>The folders whose patches add logic groups to a map, in the order Longshot applies them.</summary>
    static readonly string[] Folders = [CutsceneEvents.PatchFolder, OwnTalkExport.PatchFolder, NewGame.PatchFolder];

    /// <summary>
    /// The game's tables of events: the first table's rows say what an event is made of, the second's what it uses, which the
    /// game has at hand as it starts. Null when one lacks the row to copy, whose table is then <paramref name="without"/>.
    /// </summary>
    public static List<string>? Tables(DumpFolder dump, string row, out string without)
    {
        var tables = new List<string>();
        foreach (string table in new[] { "EventSetting", "GameAnalyzedEventInfo" })
        {
            string? file = Table(dump, table);
            if (file is null || !HasRow(dump.ReadByml(file), row)) { without = table; return null; }
            tables.Add(file);
        }
        without = "";
        return tables;
    }

    static string? Table(DumpFolder dump, string name) =>
        dump.Files("RSDB", name + ".Product.*.rstbl.byml*").Order(StringComparer.Ordinal).LastOrDefault();

    internal static bool HasRow(object? table, string key) => (table switch
    {
        List<object?> rows => rows,
        Dictionary<string, object?> root => root.Values.OfType<List<object?>>().SelectMany(rows => rows),
        _ => [],
    }).OfType<Dictionary<string, object?>>().Any(row => row.GetValueOrDefault("__RowId") as string == key);

    /// <summary>The placement file of a map that takes the request: one that has logic groups, else its static one.</summary>
    public static string? Bank(DumpFolder dump, string map)
    {
        var banks = Banks(dump, map);
        return banks.FirstOrDefault(bank => HasGroups(dump, bank))
            ?? banks.FirstOrDefault(bank => bank.Contains("_Static.", StringComparison.Ordinal)) ?? banks.FirstOrDefault();
    }

    public static List<string> Banks(DumpFolder dump, string map) => dump.NewMaps.FirstOrDefault(made => made.Name == map) is { } made
        ? dump.NewMapBanks(made).ToList()
        : Directory.EnumerateDirectories(Path.Combine(dump.Romfs, "Banc")).Order(StringComparer.Ordinal)
            .SelectMany(folder => new[] { "Static", "Dynamic" }.SelectMany(kind => new[] { ".zs", "" }
                .Select(end => $"Banc/{Path.GetFileName(folder)}/{map}_{kind}.bcett.byml{end}"))).Where(dump.Exists).ToList();

    static bool HasGroups(DumpFolder dump, string bank) => (dump.ReadByml(bank) as Dictionary<string, object?>)?.ContainsKey("AiGroups") == true;

    /// <summary>The size of a piece of a map in metres. The game has a placed actor that asks for an event at hand up to 180 m away.</summary>
    const double Piece = 160;

    /// <summary>
    /// Where in a map to place what asks for an event that can start anywhere in it: one point in the midst of each piece of
    /// the map that has more than a few things in it.
    /// </summary>
    public static List<(double X, double Y, double Z)> Spots(DumpFolder dump, string map)
    {
        var points = Banks(dump, map).SelectMany(bank => (dump.ReadByml(bank) as Dictionary<string, object?>)?.GetValueOrDefault("Actors") as List<object?> ?? [])
            .OfType<Dictionary<string, object?>>().Select(actor => actor.GetValueOrDefault("Translate") as List<object?>).Where(at => at is { Count: 3 })
            .Select(at => at!.Select(value => Convert.ToDouble(value, System.Globalization.CultureInfo.InvariantCulture)).ToArray()).ToList();
        if (points.Count == 0) return [(0, 0, 0)];
        var pieces = points.GroupBy(at => (Math.Floor(at[0] / Piece), Math.Floor(at[2] / Piece))).OrderByDescending(piece => piece.Count()).ThenBy(piece => piece.Key).ToList();
        return [.. pieces.Where((piece, i) => i == 0 || piece.Count() > Few)
            .Select(piece => (piece.Average(at => at[0]), piece.Average(at => at[1]), piece.Average(at => at[2])))];
    }

    /// <summary>A piece with no more than this many things is scenery far off, not a place Link comes to.</summary>
    const int Few = 20;

    /// <summary>What the logic module calls the placement that asks for the event of a key.</summary>
    public static string Instance(string key) => $"{Requester}_{key[^8..]}";

    /// <summary>The placement's number. Longshot takes a new number without a type for the unsigned one a hash is only from 2^63 up.</summary>
    public static ulong Hash(string key) => 0xC000000000000000 | (ulong)Murmur3.Hash32(key + "/request") << 20 | Murmur3.Hash32(key) & 0xFFFFF;

    /// <summary>The placed actor that asks for an event.</summary>
    public static JsonObject Placement(ulong hash, string row, double x, double y, double z) => new()
    {
        ["op"] = "add", ["hash"] = "0x" + hash.ToString("x16"),
        ["value"] = new JsonObject
        {
            ["Gyaml"] = Requester,
            ["Translate"] = JsonSerializer.SerializeToNode(new[] { (float)x, (float)y, (float)z }),
            ["Dynamic"] = new JsonObject { ["RequestEventName"] = row },
        },
    };

    /// <summary>The logic group that runs a module, with the placements the module works, each by its name in it.</summary>
    /// <param name="module">Its name: a word, <c>_</c> and eight letters or digits.</param>
    public static JsonObject Group(string module, IEnumerable<(string Instance, ulong Hash)> placed)
    {
        var all = placed.ToList();
        return new JsonObject
        {
            ["Hash"] = JsonValue.Create(all[0].Hash ^ 0x3FFFFFFFFFFFFFFF),
            ["Logic"] = $"Logic/Module/{module[..^9]}/{module}.logic.module.ain",
            ["References"] = new JsonArray([.. all.Select(item => (JsonNode?)new JsonObject
            {
                ["Id"] = item.Instance, ["Path"] = item.Instance, ["Reference"] = JsonValue.Create(item.Hash),
            })]),
        };
    }

    /// <summary>The patch that gives a map its logic groups: at the end of the list it has, or as a list of its own.</summary>
    public static JsonObject GroupsPatch(DumpFolder dump, string bank, IEnumerable<JsonObject> groups) => new()
    {
        ["target"] = bank,
        ["ops"] = HasGroups(dump, bank)
            ? new JsonArray([.. groups.Select(group => (JsonNode?)new JsonObject { ["op"] = "add", ["path"] = "AiGroups/-", ["value"] = group })])
            : new JsonArray(new JsonObject { ["op"] = "add", ["path"] = "AiGroups", ["value"] = new JsonArray([.. groups]) }),
    };

    /// <summary>
    /// A map whose file has no logic groups gets its list from the first patch that adds one. When the project's own changes
    /// or the cutscenes do that too, the groups of those that come after go to the end of their list, not in its place.
    /// </summary>
    public static void JoinGroups(List<(string Path, byte[] Data)> files)
    {
        for (int folder = 0; folder < Folders.Length; folder++)
            for (int i = 0; i < files.Count; i++)
            {
                if (!files[i].Path.StartsWith(Folders[folder] + "/", StringComparison.Ordinal) || !files[i].Path.EndsWith(Groups + ".json", StringComparison.Ordinal)
                    || Made(files[i].Data) is not { } mine) continue;
                string target = (string)mine["target"]!;
                var before = Folders.Take(folder).Prepend("patches").Select(name => $"{name}/{target}{Groups}.json").ToList();
                if (!files.Any(file => before.Contains(file.Path) && Made(file.Data) is not null)) continue;
                var list = (JsonArray)mine["ops"]![0]!["value"]!;
                mine["ops"] = new JsonArray([.. list.Select(group => (JsonNode?)new JsonObject { ["op"] = "add", ["path"] = "AiGroups/-", ["value"] = group!.DeepClone() })]);
                files[i] = (files[i].Path, Bytes(mine));
            }

        // The patch, when it makes the list.
        static JsonObject? Made(byte[] data) => JsonNode.Parse(data) is JsonObject patch && patch["ops"] is JsonArray ops
            && ops.Any(op => (string?)op?["path"] == "AiGroups" && (string?)op["op"] == "add") ? patch : null;
    }

    public static JsonObject Flag(string name, bool number) => new()
    {
        ["op"] = "add", ["name"] = name, ["kind"] = number ? "int" : "bool",
        ["default"] = number ? JsonValue.Create(0) : JsonValue.Create(false),
    };

    public static byte[] Bytes(JsonObject patch) => JsonSerializer.SerializeToUtf8Bytes(patch,
        new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping });

    public static string Literal(string text) => text.Replace("{", "{{").Replace("}", "}}");

    /// <summary>The names over the text box that are the mod's own, gathered from the lines of all its events.</summary>
    /// <param name="files">
    /// The mod's files so far. A name another part has put in (a speaker of a cutscene and of a conversation) is there already,
    /// and Longshot refuses a second row of one key.
    /// </param>
    public sealed class Speakers(DumpFolder dump, IReadOnlyList<(string Path, byte[] Data)>? files = null)
    {
        readonly Dictionary<string, ConversationLine> _names = new(StringComparer.Ordinal);

        /// <summary>
        /// The speaker the talk step is given: a character of the game, or for any other name an actor name of the mod's own with
        /// a label for it. The game shows the label only for an actor its tables know as one with a name (<see cref="Files"/>).
        /// </summary>
        public string Of(string who, string shown, List<string> warnings)
        {
            if (who.Length == 0) return Nobody;
            if (Regex.IsMatch(who, @"\A[A-Za-z0-9_]+\z") && dump.Exists($"Pack/Actor/{who}.pack.zs")) return who;
            if (Regex.IsMatch(who, @"\A(Npc|Animal|Enemy|Obj)_\w+\z"))
                warnings.Add($"{shown}: the game has no character {who}, so no name of the game's goes with the line. "
                    + "The name in the Scene list, without the number at its end, is the character's.");
            string own = "ForgeSpeaker_" + Murmur3.Hash32(who).ToString("x8");
            _names.TryAdd(own, new ConversationLine(own + "_Name", NameFile, ConversationExport.Line(Literal(who), out _, out _) ?? who));
            return own;
        }

        /// <summary>The texts of the names in one language, when the game has the file they go into.</summary>
        internal (string Path, byte[] Data)? Texts(string folder, (string Source, string Code, HashSet<string> Members) language)
        {
            string file = $"texts/{language.Code}/names.json";
            var there = There(file, "texts", "label");
            var lines = _names.Values.Where(line => !there.Contains(line.Label)).ToList();
            return lines.Count > 0 && language.Members.Contains(NameFile + ".msbt")
                ? ($"{folder}/{file}", ConversationExport.Texts(language.Source, NameFile + ".msbt", create: false, lines)) : null;
        }

        /// <summary>What the mod's patches of this name have already: the <paramref name="key"/> of each entry of their list.</summary>
        HashSet<string> There(string file, string list, string key) =>
            [.. (files ?? []).Where(item => item.Path.StartsWith("patches/forge-", StringComparison.Ordinal) && item.Path.EndsWith("/" + file, StringComparison.Ordinal))
                .SelectMany(item => JsonNode.Parse(item.Data)![list]!.AsArray()).Select(entry => (string)entry![key]!)];

        /// <summary>The actor whose rows are copied: one the game has only to speak a line, with no body.</summary>
        const string Copied = "SystemTextNPC";

        /// <summary>
        /// The rows that make the game show the names: the game looks up the text <c>&lt;ActorName&gt;_Name</c> of the speaker's row in
        /// <c>ActorInfo</c>, and only where its row in <c>GameActorInfo</c> says that it has a name to show.
        /// </summary>
        public IEnumerable<(string Path, byte[] Data)> Rows(string folder)
        {
            if (_names.Count == 0) yield break;
            string? info = Table(dump, "ActorInfo"), game = Table(dump, "GameActorInfo");
            if (info is null || game is null || !HasRow(dump.ReadByml(info), Copied) || !HasRow(dump.ReadByml(game), Copied)) yield break;
            // (each name is in both tables or in neither)
            var there = There("speakers0.json", "rows", "key");
            var names = _names.Keys.Where(name => !there.Contains(name)).Order(StringComparer.Ordinal).ToList();
            if (names.Count == 0) yield break;
            yield return ($"{folder}/speakers0.json", Patch(info, name => new JsonObject { ["ActorName"] = name }));
            yield return ($"{folder}/speakers1.json", Patch(game, _ => new JsonObject { ["HasSpeakerName"] = true }));

            byte[] Patch(string table, Func<string, JsonObject> set) => Bytes(new JsonObject
            {
                ["target"] = table,
                ["rows"] = new JsonArray([.. names.Select(name =>
                    (JsonNode?)new JsonObject { ["op"] = "add", ["key"] = name, ["from"] = Copied, ["set"] = set(name) })]),
            });
        }
    }
}
