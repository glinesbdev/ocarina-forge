using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace OcarinaForge.Project;

/// <summary>How far a block has been seen to work.</summary>
public enum BlockStatus
{
    /// <summary>Run in a game by the owner.</summary>
    Proven,
    /// <summary>In Longshot's docs, not run by us.</summary>
    Documented,
    /// <summary>Marked Preview or limited by Longshot's own docs.</summary>
    Preview,
}

/// <summary>A block of the palette: what it is called, the API it compiles to, the permission it needs.</summary>
public sealed record BlockKind(string Id, string Title, string Api, string Permission, BlockStatus Status, string Note);

/// <summary>"When a game flag changes."</summary>
public sealed record FlagTrigger(string Flag);

/// <summary>"If the new value is more than 0." <c>Op</c> is <c>any</c> (no condition), <c>gt</c>, <c>lt</c> or <c>eq</c>.</summary>
public sealed record ValueCondition(string Op, string Value);

/// <summary>"Write to the log." The text may hold {value}, {previous} and {flag}.</summary>
public sealed record LogAction(string Text);

/// <summary>
/// One sentence of the list: when, if, then. <c>Name</c> is the card's title; it is optional (older files have none), and
/// <see cref="Blocks.NameOf"/> gives the one to show.
/// </summary>
public sealed record BlockRow(FlagTrigger When, ValueCondition If, LogAction Then, string? Name = null);

/// <summary>What a row's badge says: how far its blocks have been seen to work, or that it is not complete.</summary>
public enum RowBadge { Proven, Documented, Preview, Error }

/// <summary>The mod's blocks, as kept in <c>mod/.blocks/main.json</c>. <c>Written</c> is the hash of the code last written for them.</summary>
public sealed record BlockFile(int Format, List<BlockRow> Rows, string? Written);

/// <summary>The code made from the rows, the lines each row's code is on, and what is wrong with each row.</summary>
public sealed record BlocksCode(string Text, IReadOnlyList<(int From, int To)?> Lines,
    IReadOnlyList<IReadOnlyList<string>> Problems, IReadOnlyList<string> Warnings);

/// <summary>What writing the generated script did.</summary>
public sealed record BlocksSync(BlocksCode Code, bool Written, string Message);

/// <summary>
/// Blocks: "when / if / then" rows made in the Character tab, kept in <c>mod/.blocks/main.json</c> (Forge's own, not
/// exported) and compiled one way to <c>mod/src/blocks-main.generated.ts</c>, a script the entry module imports. The
/// permissions follow the code like any script's. Nothing reads hand-written code back into blocks.
/// </summary>
public static class Blocks
{
    public const string Folder = ".blocks";
    public const string FileName = "main.json";
    public const string Generated = "blocks-main.generated.ts";
    public const int Format = 1;
    /// <summary>The line every generated file starts with. A file that lacks it is not Forge's to overwrite.</summary>
    public const string Marker = "// Written by Ocarina Forge from mod/.blocks/main.json. Do not edit: change the blocks.";
    /// <summary>Flags one mod listens to before Forge warns (Longshot's limit is 256, all mods together).</summary>
    public const int WarnFlags = 32;

    public static readonly BlockKind FlagChanges = new("flag-changes", "a game flag changes",
        "flagChanged.on(fn, { flag }) of longshot/game, guarded by flags.has and tried again at mapLoaded", "state.read",
        BlockStatus.Proven, "Heard in a game run for PlayerStatus.* and the Shop_* flags of the Kokiri shop. A change and its change back within one frame are not seen.");
    public static readonly BlockKind NewValue = new("new-value", "the new value is more than / less than / equal to",
        "e.value > N (a plain comparison of the flag's new value)", "none", BlockStatus.Proven, "No permission of its own.");
    public static readonly BlockKind WriteLog = new("write-log", "write to the log",
        "log.info(text) of longshot/log", "none", BlockStatus.Proven, "The line goes to the game's log (start-log.txt). {value}, {previous} and {flag} are filled in.");

    public static IReadOnlyList<BlockKind> Triggers { get; } = [FlagChanges];
    public static IReadOnlyList<BlockKind> Conditions { get; } = [NewValue];
    public static IReadOnlyList<BlockKind> Actions { get; } = [WriteLog];

    public static readonly (string Op, string Words)[] Ops =
        [("any", "has any value"), ("gt", "is more than"), ("lt", "is less than"), ("eq", "is equal to")];

    static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>The longest name a rule's card keeps.</summary>
    public const int MaxName = 80;

    /// <summary>A name as kept: one line, no control characters, trimmed, not longer than <see cref="MaxName"/>.</summary>
    public static string CleanName(string? name)
    {
        string one = new([.. (name ?? "").Where(c => !char.IsControl(c))]);
        one = one.Trim();
        return one.Length > MaxName ? one[..MaxName].TrimEnd() : one;
    }

    /// <summary>The title a rule's card shows: its name, else its flag, else "New rule".</summary>
    public static string NameOf(BlockRow row) =>
        CleanName(row.Name) is { Length: > 0 } name ? name : row.When.Flag.Trim().Length > 0 ? row.When.Flag.Trim() : "New rule";

    /// <summary>The badge of a row: an error when it is not complete, else the least proven of the blocks it uses.</summary>
    public static RowBadge BadgeOf(BlockRow row)
    {
        if (ProblemsOf(row).Count > 0) return RowBadge.Error;
        var worst = new[] { FlagChanges, NewValue, WriteLog }.Max(kind => kind.Status);
        return worst switch { BlockStatus.Proven => RowBadge.Proven, BlockStatus.Documented => RowBadge.Documented, _ => RowBadge.Preview };
    }

    public static string Path(string projectDir) => System.IO.Path.Combine(ModOverlay.Path(projectDir), Folder, FileName);

    public static string GeneratedPath(string projectDir) => System.IO.Path.Combine(ModScripts.Path(projectDir), Generated);

    public static BlockRow NewRow(string flag = "", string? name = null) =>
        new(new FlagTrigger(flag), new ValueCondition("any", "0"), new LogAction("{flag}: {previous} -> {value}"), name);

    // ---- the file ----

    /// <summary>The mod's blocks; none when the file is not there or is not one Forge can read.</summary>
    public static BlockFile Read(string projectDir)
    {
        string file = Path(projectDir);
        if (!File.Exists(file)) return new BlockFile(Format, [], null);
        try
        {
            var read = JsonSerializer.Deserialize<BlockFile>(File.ReadAllText(file), Json);
            if (read is null || read.Format > Format || read.Rows is null)
                throw new InvalidOperationException($"{Folder}/{FileName} is of a newer Forge than this one, so it is left as it is.");
            return read with { Rows = [.. read.Rows.Where(row => row?.When is not null && row.If is not null && row.Then is not null)] };
        }
        catch (JsonException)
        {
            throw new InvalidOperationException($"{Folder}/{FileName} is not a file of blocks, so it is left as it is.");
        }
    }

    /// <summary>The rows as text, for undo and for comparing.</summary>
    public static string Serialize(IReadOnlyList<BlockRow> rows) => JsonSerializer.Serialize(rows, Json);

    public static List<BlockRow> Deserialize(string text) => JsonSerializer.Deserialize<List<BlockRow>>(text, Json) ?? [];

    // ---- compiling ----

    public static bool ValidNumber(string text, out double value) =>
        double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value) && double.IsFinite(value);

    /// <summary>What is wrong with one row, in the words the row shows; empty when it is complete.</summary>
    public static List<string> ProblemsOf(BlockRow row)
    {
        var problems = new List<string>();
        if (row.When.Flag.Trim().Length == 0) problems.Add("Name the flag.");
        else if (!FlagHooks.ValidFlag(row.When.Flag.Trim()))
            problems.Add("A flag's name has letters, digits, _ and . only (a struct path such as PlayerStatus.Life is fine).");
        if (row.If.Op != "any")
        {
            if (!Ops.Any(item => item.Op == row.If.Op)) problems.Add("Choose how the new value is compared.");
            else if (!ValidNumber(row.If.Value, out _)) problems.Add("The number to compare with is not a number.");
        }
        if (row.Then.Text.Trim().Length == 0) problems.Add("Write what the log line says.");
        foreach (Match hole in Regex.Matches(row.Then.Text, @"\{(\w+)\}"))
            if (hole.Groups[1].Value is not ("value" or "previous" or "flag"))
                problems.Add($"{{{hole.Groups[1].Value}}} is not known here: use {{value}}, {{previous}} or {{flag}}.");
        return problems;
    }

    public static string Describe(BlockRow row)
    {
        string text = $"When {row.When.Flag.Trim()} changes";
        if (row.If.Op != "any") text += $", if the new value {Ops.First(item => item.Op == row.If.Op).Words} {row.If.Value.Trim()}";
        return text + ", write to the log";
    }

    static string Quote(string text) => JsonSerializer.Serialize(text);

    /// <summary>The log text as a template literal, with the three holes filled from the event.</summary>
    static string Template(string text, string flag)
    {
        var sb = new StringBuilder("`");
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '{')
            {
                var hole = Regex.Match(text[i..], @"^\{(value|previous|flag)\}");
                if (hole.Success)
                {
                    sb.Append(hole.Groups[1].Value == "flag" ? Escape(flag) : "${e." + hole.Groups[1].Value + "}");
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

    /// <summary>The generated script for the rows. A row that is not complete is left out of the code and says why.</summary>
    public static BlocksCode Compile(IReadOnlyList<BlockRow> rows)
    {
        var problems = rows.Select(row => (IReadOnlyList<string>)ProblemsOf(row)).ToList();
        var lines = new List<(int From, int To)?>(Enumerable.Repeat<(int, int)?>(null, rows.Count));
        var warnings = new List<string>();
        var complete = Enumerable.Range(0, rows.Count).Where(i => problems[i].Count == 0).ToList();
        var code = new List<string> { Marker };
        if (complete.Count == 0)
        {
            code.Add("// No complete rows yet: this file does nothing until there is one.");
            return new BlocksCode(string.Join('\n', code) + "\n", lines, problems, warnings);
        }
        code.AddRange(
        [
            "import { flags, flagChanged, mapLoaded } from \"longshot/game\";",
            "import log from \"longshot/log\";",
            "",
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
        foreach (int i in complete)
        {
            var row = rows[i];
            string flag = row.When.Flag.Trim();
            int from = code.Count + 1;
            code.Add(CleanName(row.Name) is { Length: > 0 } name
                ? $"// Row {i + 1}, {name}: {Describe(row)}." : $"// Row {i + 1}: {Describe(row)}.");
            code.Add($"when({Quote(flag)}, (e) => {{");
            string log = $"log.info({Template(row.Then.Text, flag)});";
            if (row.If.Op == "any") code.Add("  " + log);
            else
            {
                string op = row.If.Op switch { "gt" => ">", "lt" => "<", _ => "===" };
                code.Add($"  if (e.value {op} {double.Parse(row.If.Value.Trim(), CultureInfo.InvariantCulture).ToString("R", CultureInfo.InvariantCulture)}) {{");
                code.Add("    " + log);
                code.Add("  }");
            }
            code.Add("});");
            lines[i] = (from, code.Count);
            code.Add("");
        }
        code.Add("listen();");
        code.Add("mapLoaded.on(() => listen());");
        int flagCount = complete.Select(i => rows[i].When.Flag.Trim()).Distinct().Count();
        if (flagCount > WarnFlags)
            warnings.Add($"The blocks listen to {flagCount} flags. Longshot watches 256 at most, all mods together.");
        return new BlocksCode(string.Join('\n', code) + "\n", lines, problems, warnings);
    }

    static string Hash(string text) => System.Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    // ---- writing ----

    /// <summary>
    /// Keeps the rows and writes the script made from them, which the entry module imports. A script that was changed by
    /// hand (no marker, or not as Forge wrote it) is not overwritten: the new code goes to <c>mod/.blocks/main.new.ts</c>.
    /// </summary>
    public static BlocksSync Save(string projectDir, IReadOnlyList<BlockRow> rows)
    {
        var code = Compile(rows);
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
        File.WriteAllText(Path(projectDir), JsonSerializer.Serialize(new BlockFile(Format, [.. rows], hash.Length == 0 ? null : hash), Json));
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
        string text = File.Exists(generated) ? File.ReadAllText(generated) : Compile(Read(projectDir).Rows).Text;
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
