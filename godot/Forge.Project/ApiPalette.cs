using System.Diagnostics;
using System.Text.RegularExpressions;

namespace OcarinaForge.Project;

/// <summary>One member of Longshot's API as its generated types describe it.</summary>
/// <param name="Name">The name a script uses, such as <c>flagChanged</c> or <c>flags.set</c>.</param>
/// <param name="Kind"><c>event</c>, <c>function</c>, <c>method</c> (of an interface), <c>value</c> or <c>field</c>.</param>
/// <param name="Permission">The tag <c>@permission</c>, or empty; <c>none</c> when the API says no permission is needed.</param>
/// <param name="Feature">The tag <c>@feature</c>, the name <c>has()</c> answers for.</param>
/// <param name="Preview">The description says Preview or that a game run has not confirmed it.</param>
public sealed record ApiMember(string Module, string Name, string Kind, string Declaration, string Summary, string Permission,
    string Feature, string Since, bool Preview, string Owner = "");

/// <summary>A block of the palette made from the API.</summary>
/// <param name="Buildable">Whether the Blocks editor can compile it yet.</param>
/// <param name="Proven">Whether a game run by the owner showed it working (only for what is buildable).</param>
public sealed record PaletteEntry(string Kind, string Title, string Api, string Permission, string Feature, bool Preview,
    string Summary, bool Buildable, bool Proven = false);

/// <summary>
/// Longshot's API as <c>longshot-builder mod types</c> writes it (<c>types/longshot.d.ts</c>, made from the API's own
/// schema), read for what a block needs to say: which events there are, what each needs permission for, and which are
/// Preview. Nothing is listed by hand but the friendly names and which entries the editor can build.
/// </summary>
public static class ApiPalette
{
    /// <summary>Modules whose events and writes a non-coder is offered; the rest of the API is left to scripts.</summary>
    static readonly string[] Modules = ["longshot/game", "longshot/actors", "longshot/items", "longshot/rules", "longshot/player", "longshot/log",
        "longshot/navi", "longshot/audio", "longshot/ui", "longshot/world"];

    static readonly Dictionary<string, string> Friendly = new()
    {
        ["longshot/game.flagChanged"] = "a game flag changes",
        ["longshot/game.mapLoaded"] = "a map loads",
        ["longshot/game.mapLoading"] = "a map starts loading",
        ["longshot/game.paused"] = "the game is paused or resumes",
        ["longshot/actors.spawned"] = "an actor appears",
        ["longshot/actors.died"] = "an actor dies",
        ["longshot/actors.damaged"] = "an actor is hit",
        ["longshot/actors.removed"] = "an actor is gone",
        ["longshot/items.granted"] = "an item is given",
        ["longshot/items.equipmentChanged"] = "Link's equipment changes",
        ["longshot/items.checked"] = "an item is checked",
        ["longshot/log.info"] = "write to the log",
        ["longshot/game.songPlayed"] = "a song is played",
        ["longshot/game.saveWriting"] = "the game saves",
        ["longshot/actors.guarded"] = "a hit is blocked",
        ["longshot/actors.animated"] = "an animation starts",
        ["longshot/actors.lifted"] = "something is picked up to carry",
        ["longshot/actors.thrown"] = "something carried is thrown",
        ["longshot/navi.say"] = "have Navi call out, with her voice only",
        ["longshot/audio.play"] = "play a sound of your mod's",
        ["longshot/ui.notify"] = "show a short message",
        ["longshot/ui.hideGameHud"] = "hide the game's whole HUD",
        ["longshot/ui.setHudVisibility"] = "hide or show a part of the game's HUD",
        ["longshot/world.travel"] = "take Link to a map",
        ["longshot/rules.damageTaken"] = "change the damage Link takes",
        ["longshot/rules.damageDealt"] = "change the damage actors take",
        ["longshot/game.flags.set"] = "set a game flag",
        ["longshot/player.set"] = "change Link's life or rupees",
        ["longshot/items.grant"] = "give an item",
        ["longshot/items.setEquipment"] = "put on equipment",
        ["longshot/items.clearEquipment"] = "take off equipment",
    };

    /// <summary>What the Blocks editor compiles: the module and the name of each, and which of them a game run has shown working.</summary>
    public static readonly string[] Built =
    [
        "longshot/game.flagChanged", "longshot/game.mapLoaded", "longshot/items.granted", "longshot/items.equipmentChanged", "longshot/log.info", "longshot/game.flags.set",
        "longshot/items.grant", "longshot/items.remove", "longshot/items.setEquipment", "longshot/items.clearEquipment", "longshot/items.setEquipmentWorn", "longshot/actors.spawn", "longshot/player.set",
        "longshot/rules.damageTaken", "longshot/rules.damageDealt",
        "longshot/game.songPlayed", "longshot/game.saveWriting",
        "longshot/actors.spawned", "longshot/actors.died", "longshot/actors.damaged", "longshot/actors.guarded", "longshot/actors.animated",
        "longshot/actors.lifted", "longshot/actors.thrown",
        "longshot/navi.say", "longshot/audio.play", "longshot/ui.notify", "longshot/ui.hideGameHud", "longshot/ui.setHudVisibility", "longshot/world.travel",
    ];

    static readonly string[] ProvenByRun = ["longshot/game.flagChanged", "longshot/log.info", "longshot/rules.damageTaken"];

    /// <summary>
    /// Members Longshot's own guide marks Preview ("read from the game's code, not confirmed by a run yet") where the generated
    /// description does not say it.
    /// </summary>
    static readonly string[] PreviewByGuide = ["heals.add", "falls.add", "rupees.add", "prices.add", "rewards.add", "skips.add", "bottles.add", "actorLife.add"];

    /// <summary>The builds of an editor session: the types are made once, by the builder, and kept.</summary>
    static string? _text;

    /// <summary>
    /// Asks the builder for the API's types: a scratch folder with a bare manifest, in the temporary folder, removed
    /// after. Returns null with the reason when it cannot (no builder, or one without the mod tools).
    /// </summary>
    public static string? Generate(string builder, out string why)
    {
        why = "";
        if (_text is not null) return _text;
        if (ScriptCheck.Refusal(builder) is { } refusal) { why = refusal; return null; }
        string folder = Path.Combine(Path.GetTempPath(), "forge-apitypes-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(Path.Combine(folder, "src"));
            File.WriteAllText(Path.Combine(folder, LongshotManifest.Toml),
                "id = \"local/forge-types\"\nname = \"types\"\nversion = \"0.1.0\"\napi = \"0.1\"\nruntime = \"js\"\nentry = \"src/main.ts\"\n");
            File.WriteAllText(Path.Combine(folder, "src", "main.ts"), "");
            var start = new ProcessStartInfo(builder)
                { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
            foreach (string argument in new[] { "mod", "types", folder }) start.ArgumentList.Add(argument);
            start.Environment["LONGSHOT_CACHE"] = folder + "-cache";
            using var process = Process.Start(start) ?? throw new InvalidOperationException("The builder did not start.");
            process.StandardOutput.ReadToEndAsync();
            process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(TimeSpan.FromSeconds(60))) { process.Kill(true); why = "The builder did not finish in 60 seconds."; return null; }
            string file = Path.Combine(folder, "types", "longshot.d.ts");
            if (!File.Exists(file)) { why = "The builder wrote no types."; return null; }
            return _text = File.ReadAllText(file);
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            why = ex.Message;
            return null;
        }
        finally
        {
            foreach (string leftover in new[] { folder, folder + "-cache" })
            {
                try { if (Directory.Exists(leftover)) Directory.Delete(leftover, true); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }

    static readonly Regex Module = new(@"^declare module ""([^""]+)"" \{", RegexOptions.Compiled);
    static readonly Regex Namespace = new(@"^  export namespace (\w+) \{", RegexOptions.Compiled);
    static readonly Regex Interface = new(@"^  export interface (\w+)", RegexOptions.Compiled);
    static readonly Regex EventConst = new(@"^\s*export const (\w+): (?:Watched|Filtered)?Event<[^;]*;$", RegexOptions.Compiled);
    static readonly Regex ValueConst = new(@"^\s*export const (\w+): ([\w<>, ]+);$", RegexOptions.Compiled);
    static readonly Regex Function = new(@"^\s*export function (\w+)\(.*;$", RegexOptions.Compiled);
    static readonly Regex Method = new(@"^    (\w+)\(.*\): .+;$", RegexOptions.Compiled);
    static readonly Regex Field = new(@"^    readonly (\w+)\??: .+;$", RegexOptions.Compiled);
    static readonly Regex PreviewText = new(@"\bPreview\b|not confirmed by a run|not yet (?:played|run)", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    /// <summary>Reads the members of the types.</summary>
    public static List<ApiMember> Read(string types)
    {
        var members = new List<ApiMember>();
        string module = "", space = "", owner = "";
        var doc = new List<string>();
        bool inDoc = false;
        foreach (string raw in types.Split('\n'))
        {
            string line = raw.TrimEnd('\r');
            string trimmed = line.Trim();
            if (inDoc)
            {
                // (longshot/ui's comments end on a line of their text)
                if (trimmed.EndsWith("*/", StringComparison.Ordinal)) { inDoc = false; trimmed = trimmed[..^2].TrimEnd(); }
                doc.Add(trimmed.TrimStart('*').TrimStart());
                continue;
            }
            if (trimmed.StartsWith("/**", StringComparison.Ordinal))
            {
                doc.Clear();
                if (!trimmed.EndsWith("*/", StringComparison.Ordinal)) inDoc = true;
                else doc.Add(trimmed[3..^2].Trim());
                continue;
            }
            if (Module.Match(line) is { Success: true } m) { module = m.Groups[1].Value; space = owner = ""; doc.Clear(); continue; }
            if (Namespace.Match(line) is { Success: true } n) { space = n.Groups[1].Value; doc.Clear(); continue; }
            if (line == "  }") { space = owner = ""; doc.Clear(); continue; }
            if (Interface.Match(line) is { Success: true } i) { owner = i.Groups[1].Value; doc.Clear(); continue; }

            string? name = null, kind = null;
            if (EventConst.Match(line) is { Success: true } e) (name, kind) = (e.Groups[1].Value, "event");
            else if (Function.Match(line) is { Success: true } f) (name, kind) = (f.Groups[1].Value, "function");
            else if (owner.Length > 0 && Method.Match(line) is { Success: true } me) (name, kind) = (me.Groups[1].Value, "method");
            else if (owner.Length > 0 && Field.Match(line) is { Success: true } fi) (name, kind) = (fi.Groups[1].Value, "field");
            else if (owner.Length == 0 && ValueConst.Match(line) is { Success: true } v) (name, kind) = (v.Groups[1].Value, "value");
            if (name is null || kind is null) { if (trimmed.Length > 0) doc.Clear(); continue; }
            members.Add(Describe(module, space.Length > 0 ? space + "." + name : name, kind, trimmed, owner, doc));
            doc.Clear();
        }
        return members;
    }

    static ApiMember Describe(string module, string name, string kind, string declaration, string owner, List<string> doc)
    {
        string Tag(string tag) => doc.FirstOrDefault(item => item.StartsWith("@" + tag + " ", StringComparison.Ordinal) || item == "@" + tag) is { } found
            ? found[(tag.Length + 1)..].Trim() : "";
        var description = doc.TakeWhile(item => !item.StartsWith('@')).ToList();
        string text = string.Join(' ', description.Where(item => item.Length > 0));
        string summary = Regex.Match(text, @"^.*?[.!?](?=\s|$)").Value is { Length: > 0 } sentence ? sentence : text;
        return new ApiMember(module, name, kind, declaration, summary, Tag("permission"), Tag("feature"), Tag("since"),
            PreviewText.IsMatch(text), owner);
    }

    /// <summary>The flag names the API's text documents (struct paths such as <c>PlayerStatus.Life</c> and the sequence flags).</summary>
    public static List<string> DocumentedFlags(string types) =>
        [.. Regex.Matches(types, @"\b(?:PlayerStatus\.[A-Za-z0-9]+|Sequence_[A-Za-z0-9]+)\b").Select(match => match.Value)
            .Distinct().Order(StringComparer.Ordinal)];

    /// <summary>The names to offer when the builder's types are not at hand: what the owner's runs and Longshot's docs name.</summary>
    public static IReadOnlyList<string> FallbackFlags { get; } =
        ["PlayerStatus.CurrentRupee", "PlayerStatus.Life", "PlayerStatus.MaxLife", "Sequence_IsChildhood", "Sequence_IsLoadingBanc"];

    /// <summary>
    /// The palette: the events and writes of the modules a non-coder is offered, each with the permission the API
    /// tags it with and a Preview mark where the API says so. What the editor can build now is marked.
    /// </summary>
    public static List<PaletteEntry> Entries(IReadOnlyList<ApiMember> members)
    {
        var entries = new List<PaletteEntry>();
        var rules = members.Where(item => item.Kind == "method" && item.Name == "add" && item.Owner.EndsWith("Rules", StringComparison.Ordinal)).ToList();
        foreach (var member in members.Where(item => Modules.Contains(item.Module)))
        {
            string key = member.Module + "." + member.Name;
            bool buildable = Built.Contains(key);
            bool proven = ProvenByRun.Contains(key);
            string plain = Friendly.GetValueOrDefault(key, member.Name + " (" + member.Module["longshot/".Length..] + ")");
            if (member.Kind == "event" && member.Module is ("longshot/game" or "longshot/actors" or "longshot/items"))
            {
                if (member.Name is "frame" or "update" or "stopping") continue;
                entries.Add(new PaletteEntry("trigger", plain, member.Name + ".on(...)",
                    member.Permission, member.Feature, member.Preview, member.Summary, buildable, proven));
            }
            else if (member.Kind == "function" && (member.Permission is "state.write" or "items.grant" or "actors.write" or "actors.spawn" or "actors.remove"
                || buildable))
            {
                entries.Add(new PaletteEntry("action", plain, member.Name + "(...)",
                    // (notify's comment names its permission in its text only)
                    member.Permission.Length > 0 ? member.Permission : member.Name == "notify" ? "ui.hud" : "none", member.Feature,
                    member.Preview || PreviewByGuide.Contains(member.Name), member.Summary, buildable, proven));
            }
            else if (member.Kind == "value" && member.Declaration.Contains("Rules;", StringComparison.Ordinal) && rules.Count > 0)
            {
                var add = rules.FirstOrDefault(item => member.Declaration.Contains(item.Owner + ";", StringComparison.Ordinal));
                if (add is null) continue;
                entries.Add(new PaletteEntry("action", plain, member.Name + ".add({...})",
                    add.Permission, member.Feature.Length > 0 ? member.Feature : add.Feature,
                    member.Preview || add.Preview || PreviewByGuide.Contains(member.Name + ".add"),
                    add.Summary, Built.Contains(key), proven));
            }
        }
        return [.. entries.OrderBy(item => item.Kind, StringComparer.Ordinal).ThenBy(item => item.Title, StringComparer.Ordinal)];
    }

    /// <summary>
    /// What is wrong between the blocks Forge builds and the API: a call that is not there, or a permission that is
    /// not the one the block says. Empty when they agree.
    /// </summary>
    public static List<string> Verify(IReadOnlyList<ApiMember> members)
    {
        var problems = new List<string>();
        void Expect(string module, string name, string permission)
        {
            var found = members.FirstOrDefault(item => item.Module == module && item.Name == name);
            if (found is null) problems.Add($"{module} has no {name}.");
            else if ((found.Permission.Length == 0 ? "none" : found.Permission) != permission)
                problems.Add($"{name} needs {found.Permission}, not {permission}.");
        }
        Expect("longshot/game", "flagChanged", Blocks.FlagChanges.Permission);
        Expect("longshot/game", "mapLoaded", Blocks.FlagChanges.Permission);
        Expect("longshot/game", "flags.has", Blocks.FlagChanges.Permission);
        Expect("longshot/log", "info", Blocks.WriteLog.Permission);
        return problems;
    }

    /// <summary>The permission the API tags a member with: what a block says it needs.</summary>
    public static string? PermissionOf(IReadOnlyList<ApiMember> members, string module, string name) =>
        members.FirstOrDefault(item => item.Module == module && item.Name == name)?.Permission;
}
