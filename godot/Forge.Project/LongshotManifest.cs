using System.Text;
using System.Text.Json;

namespace OcarinaForge.Project;

/// <summary>
/// A mod's manifest. Current Longshot reads <c>mod.toml</c> and nothing else; builds from before profiles read only
/// <c>mod.json</c>.
/// </summary>
public static class LongshotManifest
{
    public const string Toml = "mod.toml";
    public const string Json = "mod.json";

    /// <summary>What a manifest with code says of the API it was written for, and of what runs it.</summary>
    public const string Api = "0.1", Runtime = "js";

    const string Schema = "#:schema https://longshot.magicbean.dev/schemas/mod.schema.json";

    /// <summary>
    /// The manifest the Longshot that reads this <c>mods</c> folder takes. A profile's folder, beside its
    /// <c>profile.json</c>, is read by current builds. A game folder's is read only by builds from before profiles.
    /// Anywhere else gets the current one.
    /// </summary>
    public static string For(string modsDir)
    {
        string? parent = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(modsDir)));
        if (parent is null || File.Exists(Path.Combine(parent, "profile.json"))) return Toml;
        bool game = Directory.Exists(Path.Combine(parent, "romfs"))
            || new[] { "mods.json", "image.bin", "longshot.exe", "Longshot.exe" }
                .Any(name => File.Exists(Path.Combine(parent, name)));
        return game ? Json : Toml;
    }

    public const string FirstVersion = "0.1.0";

    /// <summary>Longshot takes three whole numbers from 0 to 65535, without zeros in front.</summary>
    public static bool ValidVersion(string version) => version.Split('.') is { Length: 3 } parts
        && parts.All(part => ushort.TryParse(part, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out ushort number)
            && part == number.ToString(System.Globalization.CultureInfo.InvariantCulture));

    /// <summary>
    /// The manifest of a mod that only changes files has no code and asks for nothing. A texture pack, or a mod with
    /// the content module Forge writes, says so.
    /// </summary>
    public static byte[] New(string format, string id, string name, ModManifest? needs = null, string version = FirstVersion)
    {
        var values = new Dictionary<string, object>
        {
            ["id"] = id, ["name"] = name, ["version"] = version,
        };
        if (needs?.Content is { } module || needs?.Entry is not null)
        {
            values["api"] = Api;
            values["runtime"] = Runtime;
        }
        if (needs?.Content is { } content)
        {
            values["content"] = content;
            // What a mod adds is part of the world everyone in a room plays in.
            values["multiplayer"] = "all";
        }
        if (needs?.Entry is { } entry) values["entry"] = entry;
        // Switches kept with the save, which Forge's scripts read and write (save.flags of longshot/storage).
        if (needs?.SaveFlags is { Count: > 0 } saveFlags)
            values["saveFlags"] = saveFlags.Select(flag => new Dictionary<string, string> { ["id"] = flag, ["kind"] = "switch" })
                .ToList();
        if (needs is { Permissions.Count: > 0 })
        {
            values["permissions"] = needs.Permissions;
            // Longshot refuses these as a mod each player chooses for themselves: they change the world everyone shares.
            if (needs.Permissions.Any(item => item is "state.write" or "items.grant" or "content.add" or "actors.spawn" or "actors.remove"))
                values["multiplayer"] = "all";
        }
        // (a build from before profiles knows none of these)
        if (format == Toml && needs?.Longshot is { } longshot)
        {
            if (longshot.Features.Count > 0) values["requires"] = longshot.Features;
            if (longshot.Depends is { } release)
            {
                values["dependencies"] = new[] { release };
                values["minNightly"] = longshot.Nightly;
            }
        }
        var fields = JsonSerializer.SerializeToElement(values);
        return format == Toml
            ? Write(fields)
            : JsonSerializer.SerializeToUtf8Bytes(fields, new JsonSerializerOptions { WriteIndented = true });
    }

    /// <summary>
    /// The manifest of an earlier Forge export that named Forge's content module (for tree changes), without that
    /// module and the <c>content.add</c> permission it asked for. Null when the manifest does not name it.
    /// </summary>
    public static byte[]? WithoutForgeContent(byte[] manifest, string module)
    {
        string text = Encoding.UTF8.GetString(manifest);
        string[] lines = text.Replace("\r\n", "\n").Split('\n');
        if (!lines.Any(line => System.Text.RegularExpressions.Regex.IsMatch(line,
                $"^\\s*\"?content\"?\\s*=\\s*[\"']{System.Text.RegularExpressions.Regex.Escape(module)}[\"']\\s*$"))) return null;
        var kept = new List<string>();
        foreach (string line in lines)
        {
            if (System.Text.RegularExpressions.Regex.IsMatch(line, @"^\s*""?content""?\s*=")) continue;
            kept.Add(System.Text.RegularExpressions.Regex.IsMatch(line, @"^\s*""?permissions""?\s*=")
                ? System.Text.RegularExpressions.Regex.Replace(
                    System.Text.RegularExpressions.Regex.Replace(line, @"\s*[""']content\.add[""']\s*,", ""),
                    @",\s*[""']content\.add[""']|[""']content\.add[""']", "")
                : line);
        }
        return new UTF8Encoding(false).GetBytes(string.Join("\n", kept));
    }

    /// <summary>
    /// The same manifest as a <c>mod.toml</c>, with every field of the <c>mod.json</c>. Null when that cannot be read.
    /// </summary>
    public static byte[]? FromJson(byte[] json)
    {
        try
        {
            ReadOnlySpan<byte> text = json;
            if (text.StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF])) text = text[3..];
            using var document = JsonDocument.Parse(text.ToArray());
            return document.RootElement.ValueKind == JsonValueKind.Object ? Write(document.RootElement) : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    static byte[] Write(JsonElement manifest)
    {
        var text = new StringBuilder(Schema).Append('\n');
        // "$schema" is the first line's job in TOML.
        foreach (var field in Fields(manifest).Where(field => field.Name != "$schema"))
            text.Append(Key(field.Name)).Append(" = ").Append(Value(field.Value)).Append('\n');
        return new UTF8Encoding(false).GetBytes(text.ToString());
    }

    /// <summary>TOML has no null; a field left out means the same.</summary>
    static IEnumerable<JsonProperty> Fields(JsonElement table) =>
        table.EnumerateObject().Where(field => field.Value.ValueKind != JsonValueKind.Null);

    static string Value(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => Quoted(value.GetString()!),
        JsonValueKind.Array => "[" + string.Join(", ", value.EnumerateArray()
            .Where(item => item.ValueKind != JsonValueKind.Null).Select(Value)) + "]",
        // An inline table: it stays on the line of its key.
        JsonValueKind.Object => "{" + string.Join(",", Fields(value)
            .Select(field => $" {Key(field.Name)} = {Value(field.Value)}")) + " }",
        _ => value.GetRawText(),
    };

    static string Key(string name) =>
        name.Length > 0 && name.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-') ? name : Quoted(name);

    /// <summary>A string as TOML writes it.</summary>
    internal static string Quoted(string value)
    {
        var text = new StringBuilder("\"");
        foreach (char c in value)
        {
            if (c is '"' or '\\') text.Append('\\').Append(c);
            else if (char.IsControl(c)) text.Append($"\\u{(int)c:X4}");
            else text.Append(c);
        }
        return text.Append('"').ToString();
    }
}
