using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace OcarinaForge.Project;

/// <summary>
/// Reading and writing the block file, and the generated scripts.
/// </summary>
public static partial class Blocks
{
    static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
    };

    public static string Path(string projectDir) => System.IO.Path.Combine(ModOverlay.Path(projectDir), Folder, FileName);

    public static string GeneratedPath(string projectDir) => System.IO.Path.Combine(ModScripts.Path(projectDir), Generated);

    public static string HelpersPath(string projectDir) => System.IO.Path.Combine(ModScripts.Path(projectDir), GeneratedHelpers);

    // ---- the file ----

    /// <summary>The mod's blocks; none when the file is not there or is not one Forge can read. A file of format 1 is read as format 2.</summary>
    public static BlockFile Read(string projectDir) => ReadFile(Path(projectDir), $"{Folder}/{FileName}");

    /// <summary>A file of blocks: the mod's, or the user's library (<see cref="BlockLibrary"/>). <paramref name="name"/> is what a refusal calls it.</summary>
    internal static BlockFile ReadFile(string file, string name)
    {
        if (!File.Exists(file)) return new BlockFile(Format, [], null, []);
        try
        {
            var node = JsonNode.Parse(File.ReadAllText(file)) as JsonObject
                ?? throw new InvalidOperationException($"{name} is not a file of blocks, so it is left as it is.");
            if ((int?)node["format"] > Format)
                throw new InvalidOperationException($"{name} is of a newer Forge than this one, so it is left as it is.");
            return Normalise(Migrate(node).Deserialize<BlockFile>(Json));
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException)
        {
            if (ex is InvalidOperationException && ex.Message.StartsWith(name, StringComparison.Ordinal)) throw;
            throw new InvalidOperationException($"{name} is not a file of blocks, so it is left as it is.");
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
            Tunings = [.. (read.Tunings ?? []).Where(tuning => tuning is not null)],
        };
    }

    static BlockRow Fill(BlockRow row) => row with
    {
        And = row.And ?? [], Then = row.Then ?? [],
        Inputs = row.Inputs?.Where(input => input is not null).Select(input => new BlockInput(input.Name ?? "", input.Value ?? "", input.List is { Length: > 0 } list ? list : null)).ToList(),
    };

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
    public static string Serialize(IReadOnlyList<BlockRow> rows, IReadOnlyList<DamageBlock>? rules = null,
        IReadOnlyList<ActorTuning>? tunings = null) =>
        JsonSerializer.Serialize(new { rows, rules = rules ?? [], tunings = tunings ?? [] }, Json);

    /// <summary>The load-time changes of a <see cref="Serialize"/> text.</summary>
    public static List<ActorTuning> DeserializeTunings(string text) =>
        Normalise(Migrate(JsonNode.Parse(text) as JsonObject ?? new JsonObject()).Deserialize<BlockFile>(Json)).AllTunings;

    /// <summary>The rows of a <see cref="Serialize"/> text.</summary>
    public static List<BlockRow> Deserialize(string text) => DeserializeAll(text).Rows;

    /// <summary>The rows and rules of a <see cref="Serialize"/> text.</summary>
    public static (List<BlockRow> Rows, List<DamageBlock> Rules) DeserializeAll(string text)
    {
        var read = Normalise(Migrate(JsonNode.Parse(text) as JsonObject ?? new JsonObject()).Deserialize<BlockFile>(Json));
        return (read.Rows, read.AllRules);
    }

    internal static string Hash(string text) => System.Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    // ---- writing ----

    /// <summary>
    /// Keeps the rows and rules and writes the script made from them, which the entry module imports. A script that was
    /// changed by hand (no marker, or not as Forge wrote it) is not overwritten: the new code goes to <c>mod/.blocks/main.new.ts</c>.
    /// </summary>
    /// <param name="tunings">The load-time changes; null keeps the ones the file has.</param>
    public static BlocksSync Save(string projectDir, IReadOnlyList<BlockRow> rows, IReadOnlyList<DamageBlock>? rules = null,
        IReadOnlyList<ActorTuning>? tunings = null)
    {
        rules ??= [];
        var code = Compile(rows, rules, BlockProject.Of(projectDir));
        string file = GeneratedPath(projectDir), helpers = HelpersPath(projectDir);
        var previous = Read(projectDir);
        string message;
        string aside = System.IO.Path.Combine(ModOverlay.Path(projectDir), Folder, "main.new.ts"),
            helpersAside = System.IO.Path.Combine(ModOverlay.Path(projectDir), Folder, "helpers.new.ts");
        // The two are written together or not at all: a script kept by hand calls the helpers that were made for it.
        bool mine = ChangedByHand(file, Marker, previous.Written), helpersMine = ChangedByHand(helpers, HelpersMarker, previous.WrittenHelpers);
        bool written = !mine && !helpersMine;
        if (!written)
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(aside)!);
            RunJournal.Writing(aside);
            File.WriteAllText(aside, code.Text);
            RunJournal.Writing(helpersAside);
            File.WriteAllText(helpersAside, code.Helpers);
            string changed = $"{ModScripts.Folder}/{(mine ? Generated : GeneratedHelpers)}";
            message = $"{changed} was changed by hand, so it was not overwritten. The code the blocks make is in "
                + $"mod/{Folder}/main.new.ts and helpers.new.ts. Delete {changed} to have Forge write it again, or use Convert to script to keep your version.";
        }
        else
        {
            if (code.Helpers.Length > 0)
            {
                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(helpers)!);
                RunJournal.Writing(helpers);
                File.WriteAllText(helpers, code.Helpers);
            }
            else if (File.Exists(helpers))
            {
                RunJournal.Writing(helpers);
                File.Delete(helpers);
            }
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
            // (a script it imports that is not there would stop the whole mod)
            if ((code.Text + code.Helpers).Contains($"\"./{Cutscenes.Generated}\"", StringComparison.Ordinal)) Cutscenes.Refresh(projectDir, needed: true);
            if (code.Text.Contains($"\"./{TriggerAreas.Generated}\"", StringComparison.Ordinal)) TriggerAreas.Refresh(projectDir, needed: true);
            if ((code.Text + code.Helpers).Contains($"\"./{OwnTalks.Generated}\"", StringComparison.Ordinal)) OwnTalkScript.Refresh(projectDir, needed: true);
            if (code.Text.Contains($"\"./{PlacedSounds.Generated}\"", StringComparison.Ordinal)) PlacedSounds.Refresh(projectDir, needed: true);
            if (code.Helpers.Contains($"\"./{OwnItemEvents.Generated}\"", StringComparison.Ordinal)) OwnItemEvents.Refresh(projectDir);
            if (code.Text.Contains($"\"./{OwnQuests.Generated}\"", StringComparison.Ordinal)) OwnQuestScript.Refresh(projectDir, needed: true);
            if ((code.Text + code.Helpers).Contains($"\"./{OwnScreens.Generated}\"", StringComparison.Ordinal)) OwnScreens.Refresh(projectDir, needed: true);
            if (code.Helpers.Contains($"\"./{KeptFlags.Generated}\"", StringComparison.Ordinal)) KeptFlags.Refresh(projectDir);
            message = $"Saved. The code is {ModScripts.Folder}/{Generated}, which {System.IO.Path.GetFileName(ModScripts.Entry)} imports.";
        }
        string json = System.IO.Path.GetDirectoryName(Path(projectDir))!;
        Directory.CreateDirectory(json);
        RunJournal.Writing(Path(projectDir));
        string? hash = written ? Hash(code.Text) : previous.Written,
            helpersHash = !written ? previous.WrittenHelpers : code.Helpers.Length > 0 ? Hash(code.Helpers) : null;
        File.WriteAllText(Path(projectDir), JsonSerializer.Serialize(new BlockFile(Format, [.. rows], hash, [.. rules],
            [.. tunings ?? previous.AllTunings], helpersHash), Json));
        return new BlocksSync(code, written, message);
    }

    /// <summary>Whether a generated file is there and is not as Forge last wrote it (no marker, or another hash).</summary>
    internal static bool ChangedByHand(string file, string marker, string? written)
    {
        if (!File.Exists(file)) return false;
        string text = File.ReadAllText(file);
        return !text.StartsWith(marker, StringComparison.Ordinal) || (written is not null && Hash(text) != written);
    }

    /// <summary>
    /// Writes the script again when it is as Forge last wrote it but is not what the blocks make now: another version of
    /// Forge wrote it, so a rule this one knows (or makes differently) would be missing from the game. A script changed or
    /// deleted by hand is left as it is. True when it was written.
    /// </summary>
    public static bool Refresh(string projectDir)
    {
        string file = GeneratedPath(projectDir);
        if (!File.Exists(Path(projectDir)) || !File.Exists(file)) return false;
        var kept = Read(projectDir);
        string text = File.ReadAllText(file);
        if (!text.StartsWith(Marker, StringComparison.Ordinal) || kept.Written != Hash(text)
            || ChangedByHand(HelpersPath(projectDir), HelpersMarker, kept.WrittenHelpers)) return false;
        var now = Compile(kept.Rows, kept.AllRules, BlockProject.Of(projectDir));
        string helpers = File.Exists(HelpersPath(projectDir)) ? File.ReadAllText(HelpersPath(projectDir)) : "";
        if (now.Text == text && now.Helpers == helpers) return false;
        return Save(projectDir, kept.Rows, kept.AllRules, kept.AllTunings).Written;
    }

    /// <summary>
    /// Makes a script of your own from the generated code and takes the blocks away (the block file is kept as
    /// <c>main.json.bak</c>): from then on it is your code. The helpers it calls go with it, in a script of their own
    /// (<c>name-helpers.ts</c>), since the next blocks make theirs anew. One way.
    /// </summary>
    public static string Convert(string projectDir, string name)
    {
        if (!ModScripts.ValidName(name) || name.Contains(".generated.", StringComparison.Ordinal))
            throw new InvalidOperationException($"\"{name}\" is not a file name for a script: letters, digits, _ and -, then .ts.");
        if (File.Exists(System.IO.Path.Combine(ModScripts.Path(projectDir), name)))
            throw new InvalidOperationException($"{name} is already there.");
        string helpersName = System.IO.Path.GetFileNameWithoutExtension(name) + "-helpers" + System.IO.Path.GetExtension(name);
        if (File.Exists(System.IO.Path.Combine(ModScripts.Path(projectDir), helpersName)))
            throw new InvalidOperationException($"{helpersName}, where the functions of {name} would go, is already there.");
        string generated = GeneratedPath(projectDir), generatedHelpers = HelpersPath(projectDir);
        string text, helpers;
        if (File.Exists(generated))
        {
            text = File.ReadAllText(generated);
            helpers = File.Exists(generatedHelpers) ? File.ReadAllText(generatedHelpers) : "";
        }
        else
        {
            var read = Read(projectDir);
            var made = Compile(read.Rows, read.AllRules, BlockProject.Of(projectDir));
            (text, helpers) = (made.Text, made.Helpers);
        }
        text = text.Replace($"\"./{GeneratedHelpers}\"", $"\"./{helpersName}\"", StringComparison.Ordinal);
        text = text.StartsWith(Marker, StringComparison.Ordinal)
            ? "// Made from blocks by Ocarina Forge, then converted to a script. It is yours now: edit it freely.\n" + text[(Marker.Length + 1)..]
            : text;
        if (helpers.Length > 0)
        {
            string own = System.IO.Path.Combine(ModScripts.Path(projectDir), helpersName);
            Directory.CreateDirectory(ModScripts.Path(projectDir));
            RunJournal.Writing(own);
            File.WriteAllText(own, helpers.StartsWith(HelpersMarker, StringComparison.Ordinal)
                ? $"// The functions {name} uses. Made from blocks by Ocarina Forge, and yours now: edit them freely.\n" + helpers[(HelpersMarker.Length + 1)..] : helpers);
            if (File.Exists(generatedHelpers))
            {
                RunJournal.Writing(generatedHelpers);
                File.Delete(generatedHelpers);
            }
        }
        ModScripts.Create(projectDir, new ScriptTemplate("converted", "From blocks", "", name, ModScripts.Detect(text), text), name);
        if (File.Exists(generated)) ModScripts.Delete(projectDir, Generated);
        string blocks = Path(projectDir);
        if (File.Exists(blocks))
        {
            RunJournal.Writing(blocks + ".bak");
            File.Move(blocks, blocks + ".bak", overwrite: true);
        }
        foreach (string left in new[] { "main.new.ts", "helpers.new.ts" })
        {
            string aside = System.IO.Path.Combine(ModOverlay.Path(projectDir), Folder, left);
            if (File.Exists(aside)) File.Delete(aside);
        }
        return name;
    }
}
