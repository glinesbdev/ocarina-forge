using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>A light of the author's own: that of a place of the game's, with what they changed at each time of its day.</summary>
public sealed class OwnLight
{
    /// <summary>The place it is made from, as the game names its map.</summary>
    public string From { get; set; } = "";

    /// <summary>
    /// What is changed, by the time of day (<see cref="LightMoment.Key"/>) and then by the value's path in a palette. A value is a
    /// number (<c>double</c>), a <c>bool</c> or a <see cref="LightColour"/> as the game has it.
    /// </summary>
    public SortedDictionary<string, SortedDictionary<string, object>> Times { get; } = new(StringComparer.Ordinal);

    /// <summary>Changes a value, or has it as the game has it with null.</summary>
    public void Set(string time, string path, object? value)
    {
        if (value is not null)
        {
            if (!Times.TryGetValue(time, out var changes)) Times[time] = changes = new(StringComparer.Ordinal);
            changes[path] = value;
        }
        else if (Times.TryGetValue(time, out var had) && had.Remove(path) && had.Count == 0) Times.Remove(time);
    }

    public int Count => Times.Values.Sum(changes => changes.Count);
}

/// <summary>A time of day of a place.</summary>
/// <param name="Key"><c>clear/Noon</c> or <c>cloudy/Noon</c>, with the game's name of the time, or <c>all</c> for a place with one light all day.</param>
/// <param name="Word">What it is called on the screen.</param>
/// <param name="Hour">An hour at which it is wholly that time.</param>
/// <param name="Palette">The game's file of it.</param>
public sealed record LightMoment(string Key, string Word, bool Cloudy, double Hour, string Palette);

/// <summary>
/// The author's own lights, <c>res://lights/&lt;name&gt;.json</c>, which any map can have (<see cref="MapLooks"/>). An export makes
/// the game's files of one that a map has, each with the game's as its parent and only what is changed in it.
/// </summary>
public static class OwnLights
{
    public const string Folder = "lights", All = "all", Clear = "clear/", Cloudy = "cloudy/";

    /// <summary>Below the project's folder.</summary>
    public static string Shown(string id) => $"{Folder}/{id}.json";
    public static string Disk(string projectDir, string id) => Path.Combine(projectDir, Folder, id + ".json");

    /// <summary>The name of the light a file is, or null.</summary>
    /// <param name="path">Below the project's folder.</param>
    public static string? IdOf(string path) =>
        path.Split('/') is [Folder, var file] && file.EndsWith(".json", StringComparison.Ordinal) && OwnIds.Valid(file[..^".json".Length]) ? file[..^".json".Length] : null;

    public static List<string> Ids(string projectDir) => Path.Combine(projectDir, Folder) is var folder && Directory.Exists(folder)
        ? [.. Directory.EnumerateFiles(folder, "*.json").Select(file => IdOf($"{Folder}/{Path.GetFileName(file)}")).OfType<string>().Order(StringComparer.Ordinal)] : [];

    /// <exception cref="InvalidOperationException">There is none, or it cannot be read, and why.</exception>
    public static OwnLight Read(string projectDir, string id)
    {
        string file = Disk(projectDir, id);
        if (!File.Exists(file)) throw new InvalidOperationException($"there is no {Shown(id)}");
        JsonObject? root;
        try { root = JsonNode.Parse(File.ReadAllText(file), documentOptions: new() { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip }) as JsonObject; }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException) { throw new InvalidOperationException($"{Shown(id)} cannot be read: {ex.Message.TrimEnd('.')}", ex); }
        var light = new OwnLight { From = root?["from"] is JsonValue from && from.TryGetValue(out string? place) ? place : "" };
        if (light.From.Length == 0) throw new InvalidOperationException($"{Shown(id)} does not say which place it is made from (\"from\")");
        foreach (var (time, changes) in root!["times"] as JsonObject ?? [])
            foreach (var (path, value) in changes as JsonObject ?? [])
                light.Set(time, path, Value(value) ?? throw new InvalidOperationException($"{Shown(id)}: {path} at {time} is no number, no true or false, and no colour of three numbers"));
        return light;
    }

    static object? Value(JsonNode? node) => node switch
    {
        JsonArray { Count: 3 } parts when parts.All(part => part is JsonValue number && number.TryGetValue(out double _)) =>
            new LightColour(parts[0]!.GetValue<double>(), parts[1]!.GetValue<double>(), parts[2]!.GetValue<double>()),
        JsonValue value when value.TryGetValue(out bool flag) => flag,
        JsonValue value when value.TryGetValue(out double number) => number,
        _ => null,
    };

    public static void Save(string projectDir, string id, OwnLight light)
    {
        var times = new JsonObject();
        foreach (var (time, changes) in light.Times)
        {
            var kept = new JsonObject();
            foreach (var (path, value) in changes)
                kept[path] = value switch
                {
                    LightColour colour => new JsonArray(Short(colour.R), Short(colour.G), Short(colour.B)),
                    bool flag => flag,
                    _ => Short(Convert.ToDouble(value, CultureInfo.InvariantCulture)),
                };
            times[time] = kept;
        }
        string file = Disk(projectDir, id);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        RunJournal.Writing(file);
        File.WriteAllText(file, new JsonObject { ["from"] = light.From, ["times"] = times }.ToJsonString(new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }).ReplaceLineEndings("\n") + "\n", new UTF8Encoding(false));

        static JsonNode Short(double value) => JsonValue.Create(Math.Round(value, 5));
    }

    /// <summary>A name for a light made for a map: <c>KokiriForestChild</c>.</summary>
    public static string NewId(string projectDir, string name)
    {
        var ids = Ids(projectDir).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return OwnIds.New(name, "Light", ids.Contains);
    }

    /// <summary>
    /// The place to make a map's light from. A new map of the author's has the light of the game's map it was made from, by whose
    /// name the file still means something when the new map is gone.
    /// </summary>
    public static string Source(LightFiles game, string map) => game.Dump.NewMapOf(MapLightFiles.FileOf(map)) is { } made ? made.From : map;

    /// <summary>The times of a place's day, those of a cloudy one last.</summary>
    public static List<LightMoment> Moments(LightWorld world)
    {
        if (world.Clear is null && world.Cloudy is null) return world.One.Length > 0 ? [new(All, "All day", false, 12, world.One)] : [];
        var all = new List<LightMoment>();
        if (world.Clear is { } clear) Add(clear, Clear, false, "");
        if (world.Cloudy is { } cloudy && cloudy.Path != world.Clear?.Path) Add(cloudy, Cloudy, true, ", cloudy sky");
        return all;

        void Add(LightTable table, string sky, bool isCloudy, string word)
        {
            for (int at = 0; at < table.Times.Count; at++)
            {
                var time = table.Times[at];
                // (between where it has wholly come and where the next begins)
                double length = table.Times.Count == 1 ? 24 : (table.Times[(at + 1) % table.Times.Count].Hour - time.Hour + 24) % 24, come = Math.Min(time.Blend / 60, length);
                string key = sky + time.Name, said = LightWords.Time(time, table) + word;
                if (all.Any(had => had.Key == key)) continue;
                all.Add(new(key, all.Any(had => had.Word == said) ? $"{said} ({time.Name})" : said, isCloudy, table.Times.Count == 1 ? 12 : (time.Hour + (come + length) / 2) % 24, time.Palette));
            }
        }
    }

    /// <summary>The time of day it is at an hour.</summary>
    public static LightMoment? At(IReadOnlyList<LightMoment> moments, LightWorld world, double hour, bool cloudy)
    {
        cloudy &= world.HasCloudy;
        string name = world.Day(cloudy) is { } table ? (cloudy ? Cloudy : Clear) + table.At(hour).To.Name : All;
        return moments.FirstOrDefault(moment => moment.Key == name) ?? moments.FirstOrDefault();
    }

    /// <summary>What a palette of the mod's own says in place of the game's: what is changed, and what has to be so for that to be used.</summary>
    /// <param name="before">The game's palette, with its parents'.</param>
    public static Dictionary<string, object?> Changed(LightValues before, IReadOnlyDictionary<string, object> changes)
    {
        var values = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var (path, value) in changes)
        {
            object? had = before.Value(path);
            object? now = value switch
            {
                LightColour colour => new Dictionary<string, object?>(StringComparer.Ordinal)
                    { ["R"] = (float)colour.R, ["G"] = (float)colour.G, ["B"] = (float)colour.B, ["A"] = (float)(before.Colour(path)?.A ?? 1) },
                bool flag => flag,
                _ when had is int => (int)Math.Round(Convert.ToDouble(value, CultureInfo.InvariantCulture)),
                _ => (float)Convert.ToDouble(value, CultureInfo.InvariantCulture),
            };
            Put(path, now);
            foreach (var (flag, on) in LightRows.Needs(path))
                if (before.Flag(flag, on) != on && !changes.ContainsKey(flag)) Put(flag, on);
        }
        return values;

        void Put(string path, object? value)
        {
            var at = values;
            string[] parts = path.Split('/');
            foreach (string part in parts[..^1]) at = LightDocs.Group(at, part);
            at[parts[^1]] = value;
        }
    }

    /// <summary>Makes the game's files of a light for a mod.</summary>
    /// <param name="word">The mod's word, for the names of its files (<see cref="GroundPickups.Word"/>).</param>
    /// <returns>Its world parameter and set of effects of the air, and what of it is left out. With nothing changed, they are those of the place it is made from.</returns>
    /// <exception cref="InvalidOperationException">It cannot be made, and why.</exception>
    public static (string World, string EnvSet, List<string> Left) Build(LightDocs docs, string id, OwnLight light, string word)
    {
        var game = docs.Game;
        if (MapLightFiles.Of(game, light.From) is not { World.Length: > 0 } of || LightWorld.Read(game, of.World) is not { } world)
            throw new InvalidOperationException($"{Shown(id)} is made from {light.From}, and the game has no light of a place of that name");
        var moments = Moments(world);
        var left = light.Times.Keys.Where(time => moments.All(moment => moment.Key != time)).Select(time => $"{Shown(id)}: {light.From} has no time {time}, so what is changed for it is left out.").ToList();
        // The palettes: one for each time of day with something changed.
        var own = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var moment in moments)
        {
            if (!light.Times.TryGetValue(moment.Key, out var changes)) continue;
            var values = Changed(new LightValues(game.Read(moment.Palette) ?? []), changes);
            if (values.Count == 0) continue;
            string name = $"{id}_{(moment.Key == All ? "" : ProjectPaths.Safe(moment.Key.Replace("clear/", "").Replace('/', '_')).Replace('.', '_') + "_")}{word}";
            values[LightFiles.Parent] = LightFiles.ReferenceTo(moment.Palette);
            values["Name"] = name;
            docs.Add(own[moment.Key] = $"WorldMgr/ResEnvPalette/{name}.game__wm__ResEnvPalette.bgyml", values);
        }
        if (own.Count == 0) return (of.World, of.EnvSet, left);

        string named = $"{id}_{word}", path = LightWorld.FileOf(named);
        var param = new Dictionary<string, object?>(StringComparer.Ordinal) { [LightFiles.Parent] = LightFiles.ReferenceTo(of.World), ["Name"] = named };
        docs.Add(path, param);
        if (own.TryGetValue(All, out var one))
        {
            param["DefaultEnvPalette"] = LightFiles.ReferenceTo(one);
            return (path, of.EnvSet, left);
        }
        string? clear = Table(world.Clear, Clear, named), cloudy = world.Cloudy?.Path == world.Clear?.Path ? clear : Table(world.Cloudy, Cloudy, $"{id}_Cloudy_{word}");
        if (clear is not null) param["BasePalette_Bluesky"] = clear;
        if (cloudy is not null) param["BasePalette_Cloudy"] = cloudy;
        // The place gets other tables once something in the story is so. The author's light is meant then too.
        if (game.Read(of.World)?.GetValueOrDefault("ConditionEnvTimePalette") is List<object?> { Count: > 0 } later)
            param["ConditionEnvTimePalette"] = later.Select(item => item is Dictionary<string, object?> had
                ? new Dictionary<string, object?>(had, StringComparer.Ordinal)
                {
                    ["BasePalette_Bluesky"] = clear ?? Kept(world.Clear), ["BasePalette_Cloudy"] = cloudy ?? Kept(world.Cloudy),
                } : item).ToList();
        return (path, of.EnvSet, left);

        static string Kept(LightTable? table) => table is null ? "" : LightFiles.ReferenceTo(table.Path);

        // (a list is not merged with the parent's, so it is there whole)
        string? Table(LightTable? table, string sky, string name)
        {
            if (table is null || !own.Keys.Any(key => key.StartsWith(sky, StringComparison.Ordinal))) return null;
            var entries = new List<object?>();
            foreach (var entry in (game.Read(table.Path)!["TimeTableArray"] as List<object?> ?? []).OfType<Dictionary<string, object?>>())
            {
                var copy = new Dictionary<string, object?>(entry, StringComparer.Ordinal);
                if (own.TryGetValue(sky + (entry.GetValueOrDefault("Name") as string ?? ""), out var palette)) copy["EnvPalette"] = LightFiles.ReferenceTo(palette);
                entries.Add(copy);
            }
            string file = $"WorldMgr/ResEnvPaletteTimeTable/{name}.game__wm__ResEnvPaletteTimeTable.bgyml";
            docs.Add(file, new(StringComparer.Ordinal) { [LightFiles.Parent] = LightFiles.ReferenceTo(table.Path), ["Name"] = name, ["TimeTableArray"] = entries });
            return LightFiles.ReferenceTo(file);
        }
    }
}
