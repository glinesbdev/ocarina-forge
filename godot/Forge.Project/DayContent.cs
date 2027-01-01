using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using OcarinaForge.Import;
using static OcarinaForge.Project.LongshotPackage;

namespace OcarinaForge.Project;

/// <summary>A placed character with a day, as an export has it.</summary>
/// <param name="Shown">What the author calls it: its node.</param>
/// <param name="Actor">Its name in the game.</param>
/// <param name="From">The game's actor it is, or is a copy of.</param>
/// <param name="Bank">The map's static file.</param>
/// <param name="Placement">The placement's id in that file.</param>
/// <param name="New">The placement when the mod adds it: it is then placed by the content module, not by a patch of Forge's.</param>
/// <param name="Id">What the placement of a new one is called there (<see cref="DayContent.PlaceId"/>).</param>
public sealed record PlacedDay(string Shown, string Actor, string From, string Bank, ulong Placement, CharacterDay Day,
    PlacementAddition? New = null, string Id = "");

/// <summary>
/// Characters' days as Longshot takes them: its content module's <c>path()</c>, <c>place()</c>, <c>animationFile()</c> and
/// <c>schedule()</c>. Longshot makes each day's rail, anchors, links and schedule file from them. It looks a schedule's
/// placement up in the player's own copy of the map, where one a patch of Forge's adds is not, so a new character with a day is
/// placed by <c>place()</c>.
/// </summary>
public static partial class DayContent
{
    /// <summary>A patch for what <c>place()</c> cannot say of a placement: a script's numbers have no types.</summary>
    public const string PatchFolder = "patches/days";

    // Only a file of this name can be named: a map has to have an age.
    [GeneratedRegex(@"^Banc/([^/]+)/\1_(Child|Adult)_Static\.bcett\.byml(?:\.zs)?$")]
    private static partial Regex StaticFile();

    /// <summary>The map and the age (<c>child</c>, <c>adult</c>) a static file is, as Longshot's content names them, or null when it cannot name the file.</summary>
    public static (string Map, string Age)? MapOf(string bank) => StaticFile().Match(bank) is { Success: true } found
        ? (found.Groups[1].Value, found.Groups[2].Value.ToLowerInvariant()) : null;

    /// <summary>The name of a new character's placement, from what tells it from the others: 24 letters and digits are the most.</summary>
    public static string PlaceId(string key) => "Who" + GroundPickups.Word(key)[1..];

    /// <summary>The id Longshot gives what <c>place()</c> puts in a file: the FNV-1a 64 of the parts, each ended by a zero byte.</summary>
    public static ulong PlaceHash(string modId, string bank, string id) => Hash("longshot content place", modId, bank, id);

    /// <summary>The id Longshot gives what <c>path()</c> makes, which <c>walk</c> then names.</summary>
    public static ulong PathHash(string modId, string bank, string id) => Math.Max(1, Hash("longshot content path", modId, bank, id));

    static ulong Hash(params string[] parts)
    {
        ulong hash = 14695981039346656037;
        foreach (byte value in parts.SelectMany(part => Encoding.UTF8.GetBytes(part).Append((byte)0))) hash = (hash ^ value) * 1099511628211;
        return hash;
    }

    /// <summary>The name of an animation file of lent clips, and what a script calls it.</summary>
    static string LentId(WalkingBody body) => "Walk" + GroundPickups.Word(body.Lender + "\n" + string.Join('\n', body.Lent))[1..];

    /// <summary>The name Longshot gives the file of a body's lent clips, which an actor's <c>animations</c> take, or null when it needs none.</summary>
    public static string? Lent(string modId, WalkingBody body) => body.Lent.Count == 0 ? null : $"{GroundPickups.Word(modId)}_{LentId(body)}";

    /// <summary>The files of lent clips, for <see cref="ModOverlay.AddContent"/>: before the actors that take them.</summary>
    public static string LentModule(IEnumerable<WalkingBody> bodies)
    {
        var files = bodies.Where(body => body.Lent.Count > 0).DistinctBy(LentId).OrderBy(LentId, StringComparer.Ordinal).ToList();
        if (files.Count == 0) return "";
        return "\n// The clips of setting off, stopping, bends and slopes that the bodies of some characters with a day lack, from another\n"
            + "// body of the game's: without them they shuffle and stick. Longshot copies them from the player's own game.\n"
            + "import { animationFile as lentClips } from \"longshot/content\";\n\n"
            + string.Concat(files.Select(body => $"lentClips({{ id: {Quote(LentId(body))}, clips: [\n"
                + string.Concat(body.Lent.Select(clip => $"  {{ game: {Quote(body.Lender)}, clip: {Quote(clip)} }},\n")) + "] });\n"));
    }

    /// <summary>The days, for <see cref="ModOverlay.AddContent"/>: after the actors they name.</summary>
    /// <param name="days">Each without a problem (<see cref="CharacterDay.Problems"/>), in a file <see cref="MapOf"/> can name.</param>
    /// <param name="warnings">What a rail lost on the way.</param>
    public static string Module(string modId, IReadOnlyList<PlacedDay> days, ICollection<string> warnings)
    {
        if (days.Count == 0) return "";
        var paths = new Dictionary<string, string>(StringComparer.Ordinal);
        var text = new StringBuilder();
        foreach (var placed in days)
        {
            var (map, age) = MapOf(placed.Bank)!.Value;
            string here = $"map: {Quote(map)}, age: {Quote(age)}";
            text.Append($"\n// {Regex.Replace(placed.Shown, @"\s+", " ")}\n");
            if (placed.New is { } added)
            {
                var settings = added.Parameters is { Count: > 0 } parameters ? PatchValues.Json(parameters)!.ToJsonString(Plain) : null;
                double radius = added.Extra?.GetValueOrDefault("ExtraCreateRadius") is float range ? range : 0;
                text.Append($"dayPlace({{ id: {Quote(placed.Id)}, {here}, layer: \"static\", actor: {Quote(placed.Actor)}, position: {List(added.Translate)}, "
                    + $"rotation: {List([.. added.Rotate.Select(turn => MathF.Round(turn * 180 / MathF.PI, 4))])}"
                    + (added.Scale.All(size => size == 1) ? "" : $", scale: {List(added.Scale)}")
                    + (radius > 0 ? $", createRange: {Number(radius)}" : "") + (settings is null ? "" : $", params: {settings}") + " });\n");
            }
            string? walk = null;
            if (placed.Day.All.Select(item => item.Part.Rail).FirstOrDefault(rail => rail is not null) is { } rail) walk = Path(placed, rail, here);
            text.Append($"daySchedule({{\n  actor: {Quote(placed.Actor)}, placement: \"{placed.Placement:x16}\", {here},\n");
            if (Spot(placed.Day, DayDoes.GoesHome) is { } home) text.Append($"  home: {{ at: {List(home.Position)}, face: {Number(Turn(home.Face))} }},\n");
            if (Spot(placed.Day, DayDoes.Sleeps) is { } bed)
                text.Append($"  bed: {{ at: {List(bed.Position)}, face: {Number(Turn(bed.Face))}{(placed.Day.All.Any(item => item.Part is { Does: DayDoes.Sleeps, InBed: true }) ? ", inBed: true" : "")} }},\n");
            if (placed.Day.Parts.Count > 0) text.Append($"  actions: [\n{Actions(placed.Day.Parts, walk, "    ")}  ],\n");
            if (placed.Day.Others.Count > 0)
            {
                text.Append("  states: [\n");
                foreach (var other in placed.Day.Others)
                    text.Append($"    {{ flag: {Quote(other.Flag)}{(other.WhileOff ? ", not: true" : "")}, actions: [\n{Actions(other.Parts, walk, "      ")}    ] }},\n");
                text.Append("  ],\n");
            }
            text.Append("});\n");
        }
        string Used(string function, string name) => text.ToString().Contains(name + "(", StringComparison.Ordinal) ? $", {function} as {name}" : "";
        return "\n// Characters' days (Day in the Inspector): where each goes by the hour. Longshot makes the rail, the places and the\n"
            + "// schedule of each from these lines. A new character with a day is placed here too, as its schedule asks for it.\n"
            + $"import {{ schedule as daySchedule{Used("path", "dayPath")}{Used("place", "dayPlace")} }} from \"longshot/content\";\n" + text;

        string Path(PlacedDay placed, DayRail rail, string here)
        {
            string key = $"{placed.Bank}\n{rail.Name}\n{rail.Closed}\n{string.Join(' ', rail.Points.SelectMany(point => point.Position).Select(value => value.ToString("R", CultureInfo.InvariantCulture)))}";
            if (paths.TryGetValue(key, out string? had)) return had;
            string id = "Rail" + GroundPickups.Word(key)[1..];
            var path = DayPaths.Of(rail.Points, rail.Closed);
            if (path.Apart >= DayPaths.Noticed)
                warnings.Add(string.Create(CultureInfo.InvariantCulture, $"{placed.Shown}: Longshot bends the way along {rail.Name} by a rule of its own, and with {path.Points.Count} points it still lies up to {path.Apart:0.0} m beside the line you drew."));
            text.Append($"dayPath({{ id: {Quote(id)}, {here}, closed: {(rail.Closed ? "true" : "false")}, points: [ // {Regex.Replace(rail.Name, @"\s+", " ")}\n");
            foreach (var point in path.Points)
                text.Append(point is { Corner: false, Wait: 0 } ? $"  {List(point.At)},\n" : $"  {{ at: {List(point.At)}{(point.Corner ? ", corner: true" : "")}"
                    + (point.Wait > 0 ? $", wait: {Number(Math.Min(point.Wait, 3600))}" + (point.Animation.Length > 0 ? $", animation: {Quote(point.Animation)}" : "")
                        + (point.Face is { } face ? $", face: {Number(face)}" : "") : "") + " },\n");
            text.Append("] });\n");
            return paths[key] = $"0x{PathHash(modId, placed.Bank, id):x16}";
        }
    }

    static DaySpot? Spot(CharacterDay day, DayDoes does) => day.All.Where(item => item.Part.Does == does).Select(item => item.Part.Spot).FirstOrDefault();

    static string Actions(IReadOnlyList<DayPart> parts, string? walk, string indent)
    {
        var text = new StringBuilder();
        foreach (var (_, part) in CharacterDay.InOrder(parts))
        {
            var fields = new List<string>();
            // (the hour of a day of one part means nothing: it holds all day)
            if (parts.Count > 1) fields.Add($"at: \"{CharacterDay.Clock(part.From ?? 0)}\"");
            fields.Add(part.Does switch
            {
                DayDoes.Walks => $"walk: {Quote(walk!)}",
                DayDoes.Sleeps => "sleep: true",
                DayDoes.GoesHome => "home: true",
                _ => $"go: {List(part.Spot!.Position)}, face: {Number(Turn(part.Spot.Face))}",
            });
            if (part.Animation.Length > 0 && part.Does is DayDoes.Goes or DayDoes.Sleeps) fields.Add($"animation: {Quote(part.Animation)}");
            if (part.AtOnce && part.Does != DayDoes.Walks) fields.Add("warp: true");
            else if (part.Runs) fields.Add("gait: \"run\"");
            text.Append($"{indent}{{ {string.Join(", ", fields)} }},\n");
        }
        return text.ToString();
    }

    /// <summary>
    /// The patch that gives the settings of a new character their types: <c>place()</c> writes them as a script's numbers, where 5
    /// is a whole number and a large one is not exact. Longshot applies a mod's own patches after what its content makes.
    /// </summary>
    public static IEnumerable<(string Path, byte[] Data)> Patches(IEnumerable<PlacedDay> days)
    {
        foreach (var file in days.Where(day => day.New?.Parameters is { Count: > 0 }).GroupBy(day => day.Bank, StringComparer.Ordinal).OrderBy(group => group.Key, StringComparer.Ordinal))
        {
            var ops = new JsonArray();
            foreach (var day in file)
                foreach (var (path, value, type) in Typed("Dynamic", day.New!.Parameters))
                    ops.Add(new JsonObject { ["op"] = "set", ["hash"] = $"0x{day.Placement:x16}", ["path"] = path, ["value"] = PatchValues.Json(value), ["type"] = type });
            if (ops.Count == 0) continue;
            var root = new JsonObject { ["target"] = file.Key, ["description"] = "Forge: the settings of new characters with a day", ["placements"] = ops };
            yield return ($"{PatchFolder}/{System.IO.Path.GetFileName(file.Key).Split('.')[0]}.json", Encoding.UTF8.GetBytes(root.ToJsonString(Indented) + "\n"));
        }
    }

    static IEnumerable<(string Path, object Value, string Type)> Typed(string path, object? value)
    {
        if (value is IReadOnlyDictionary<string, object?> map) return map.SelectMany(pair => Typed($"{path}/{PatchValues.Part(pair.Key)}", pair.Value));
        if (value is IList<object?> list) return list.SelectMany((item, index) => Typed($"{path}/{index}", item));
        string? type = value is float number ? number == MathF.Floor(number) ? "float" : null : PatchValues.NamedType(value);
        return type is null ? [] : [(path, value!, type)];
    }

    static readonly JsonSerializerOptions Indented = new() { WriteIndented = true }, Plain = new() { WriteIndented = false };

    /// <summary>A turn as the game's content takes it, between -360 and 360 degrees.</summary>
    static double Turn(float degrees) => Math.Round(Math.IEEERemainder(degrees, 360), 1);

    static string List(IReadOnlyList<float> numbers) => $"[{string.Join(", ", numbers.Select(number => Number(MathF.Round(number, 4))))}]";

    static string Number(double value) => (value == 0 ? 0 : value).ToString("0.####", CultureInfo.InvariantCulture);

    static string Quote(string text) => JsonSerializer.Serialize(text);
}
