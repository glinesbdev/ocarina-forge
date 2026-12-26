using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace OcarinaForge.Project;

/// <summary>
/// A box in a map that something starts from when Link walks into it or out of it. Two boxes with one name are one area:
/// a child's and an adult's version of a map, or a place of two boxes.
/// </summary>
/// <param name="Map">The map as the game names it, such as <c>KokiriForest_Child</c> (<see cref="Blocks.GameMapName"/>).</param>
/// <param name="X">The box's middle, in the map's metres.</param>
/// <param name="Width">Its whole size along x, before it is turned.</param>
/// <param name="Yaw">How far it is turned about the up axis, in degrees, as Godot turns a node.</param>
public sealed record TriggerArea(string Name, string Map, double X, double Y, double Z, double Width, double Height, double Depth, double Yaw = 0);

/// <summary>
/// The trigger areas of the project's maps. They are nodes in the maps' scenes; what is kept here is a list of them, which
/// the editor writes as it saves a map, so that Blocks, a cutscene and a conversation can name one without the scene.
/// From the list comes <see cref="Generated"/>, a script that looks where Link is: Longshot has no trigger areas.
/// </summary>
public static class TriggerAreas
{
    public const string Folder = ".areas", FileName = "main.json", Generated = "areas.generated.ts";
    public const string Marker = "// Written by Ocarina Forge from the trigger areas of your maps. Do not edit: change them in the maps.";
    public const int Format = 1;

    /// <summary>How far above Link's feet he is looked for, so that a box that stands on the ground he stands on holds him.</summary>
    public const double Above = 0.1;

    static readonly Regex ValidName = new(@"^[A-Za-z][A-Za-z0-9_ ]{0,47}$", RegexOptions.Compiled);

    static readonly JsonSerializerOptions Json = new()
        { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>The areas of one scene, by its path (<c>res://maps/...</c>).</summary>
    sealed record Placed(string Scene, List<TriggerArea> Areas);

    /// <param name="Written">The hash of the script as Forge last wrote it, which tells whether it was changed by hand.</param>
    sealed record Kept(int Format, List<Placed> Scenes, string? Written = null);

    public static string Path(string projectDir) => System.IO.Path.Combine(ModOverlay.Path(projectDir), Folder, FileName);
    static string ScriptPath(string projectDir) => System.IO.Path.Combine(ModScripts.Path(projectDir), Generated);

    public static bool IsName(string name) => ValidName.IsMatch(name);

    /// <summary>What keeps an area from working, in words; none when it is complete.</summary>
    public static List<string> ProblemsOf(TriggerArea area)
    {
        var problems = new List<string>();
        if (area.Name.Length == 0) problems.Add("It has no name.");
        else if (!IsName(area.Name)) problems.Add($"\"{area.Name}\" cannot be its name: a name starts with a letter, and has letters, digits, spaces and _ only (at most 48).");
        if (area.Map.Length == 0) problems.Add("It is in no map of the game.");
        if (!(area.Width > 0 && area.Height > 0 && area.Depth > 0)) problems.Add("Its box has no size.");
        return problems;
    }

    /// <summary>Every area of the project's maps, scene by scene.</summary>
    /// <exception cref="InvalidOperationException">The list is there and is not one this Forge can read.</exception>
    public static List<TriggerArea> Read(string projectDir) => [.. ReadKept(projectDir).Scenes.SelectMany(scene => scene.Areas)];

    /// <summary>The scenes that have areas in the list.</summary>
    /// <exception cref="InvalidOperationException">The list is there and is not one this Forge can read.</exception>
    public static List<string> Scenes(string projectDir) => [.. ReadKept(projectDir).Scenes.Select(scene => scene.Scene)];

    /// <summary>The areas' names, each once: what a list to choose from shows. None when the list cannot be read.</summary>
    public static List<string> Names(string projectDir)
    {
        try { return [.. Read(projectDir).Select(area => area.Name).Distinct(StringComparer.Ordinal).Order(StringComparer.OrdinalIgnoreCase)]; }
        catch (InvalidOperationException) { return []; }
    }

    static Kept ReadKept(string projectDir)
    {
        string file = Path(projectDir);
        if (!File.Exists(file)) return new Kept(Format, []);
        Kept? kept;
        try { kept = JsonSerializer.Deserialize<Kept>(File.ReadAllText(file), Json); }
        catch (JsonException ex) { throw new InvalidOperationException($"mod/{Folder}/{FileName} could not be read: {ex.Message}"); }
        if (kept?.Scenes is null || kept.Scenes.Any(scene => scene?.Areas is null || scene.Areas.Any(area => area?.Name is null || area.Map is null)))
            throw new InvalidOperationException($"mod/{Folder}/{FileName} is not a list of trigger areas.");
        if (kept.Format > Format) throw new InvalidOperationException($"mod/{Folder}/{FileName} was written by a newer Forge (format {kept.Format}).");
        return kept;
    }

    /// <summary>
    /// Keeps the areas of one scene in place of the ones it had, and writes the script. An area that is not complete
    /// (<see cref="ProblemsOf"/>) is left out. A scene that is gone has none.
    /// </summary>
    /// <returns>What the author is told: what was left out, and that a script changed by hand is as it was.</returns>
    public static List<string> Put(string projectDir, string scene, IReadOnlyList<TriggerArea> areas)
    {
        var kept = ReadKept(projectDir);
        var said = new List<string>();
        var whole = new List<TriggerArea>();
        foreach (var area in areas)
            if (ProblemsOf(area) is { Count: > 0 } problems)
                said.Add($"{(area.Name.Length > 0 ? $"The trigger area \"{area.Name}\"" : "A trigger area with no name")} in {scene} is left out. {string.Join(" ", problems)}");
            else whole.Add(area);
        var scenes = kept.Scenes.Where(item => item.Scene != scene).ToList();
        if (whole.Count > 0) scenes.Add(new Placed(scene, whole));
        scenes.Sort((one, other) => string.CompareOrdinal(one.Scene, other.Scene));
        if (scenes.Count == 0 && kept.Scenes.Count == 0) return said;
        if (!Write(projectDir, kept with { Scenes = scenes }))
            said.Add($"{ModScripts.Folder}/{Generated} was changed by hand, so it was not overwritten and the game does not have these areas. Delete it to have Forge write it again.");
        return said;
    }

    /// <summary>
    /// Writes the script when something imports it and it is not there, since a script that is not there stops the whole mod,
    /// or when another version of Forge wrote it. True when it was written.
    /// </summary>
    public static bool Refresh(string projectDir, bool needed = false)
    {
        string script = ScriptPath(projectDir);
        if (!File.Exists(script) && !needed) return false;
        var kept = ReadKept(projectDir);
        return (!File.Exists(script) || File.ReadAllText(script) != Compile(Areas(kept))) && Write(projectDir, kept);
    }

    static IEnumerable<TriggerArea> Areas(Kept kept) => kept.Scenes.SelectMany(scene => scene.Areas);

    static bool Write(string projectDir, Kept kept)
    {
        string script = ScriptPath(projectDir), code = Compile(Areas(kept));
        bool mine = Blocks.ChangedByHand(script, Marker, kept.Written);
        if (!mine) Put(script, code);
        Put(Path(projectDir), JsonSerializer.Serialize(kept with { Format = Format, Written = mine ? kept.Written : Blocks.Hash(code) }, Json) + "\n");
        if (!mine && ModScripts.HasEntry(projectDir)) ModScripts.AddNeeded(projectDir);
        return !mine;
    }

    static void Put(string file, string text)
    {
        if (File.Exists(file) && File.ReadAllText(file) == text) return;
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(file)!);
        RunJournal.Writing(file);
        File.WriteAllText(file, text);
    }

    /// <summary>
    /// The script: <c>areas.onEnter(name, fn)</c>, <c>areas.onLeave(name, fn)</c> and <c>areas.isInside(name)</c>. A map that
    /// loads with Link in an area is entering it, and a map that goes is leaving it.
    /// </summary>
    public static string Compile(IEnumerable<TriggerArea> areas)
    {
        static string Number(double value) => Math.Round(value, 4).ToString("0.####", CultureInfo.InvariantCulture) is "-0" ? "0"
            : Math.Round(value, 4).ToString("0.####", CultureInfo.InvariantCulture);
        static string Quote(string text) => JsonSerializer.Serialize(text);
        var boxes = new StringBuilder();
        foreach (var area in areas)
        {
            double turned = area.Yaw * Math.PI / 180;
            boxes.Append($"  {{ area: {Quote(area.Name)}, map: {Quote(area.Map)}, x: {Number(area.X)}, y: {Number(area.Y)}, z: {Number(area.Z)}, ")
                .Append($"w: {Number(area.Width / 2)}, h: {Number(area.Height / 2)}, d: {Number(area.Depth / 2)}, ")
                .Append($"sin: {Number(Math.Sin(turned))}, cos: {Number(Math.Cos(turned))} }},\n");
        }
        return Marker + "\n" + Code.Replace("\r", "").Replace("//BOXES\n", boxes.ToString()).Replace("ABOVE", Number(Above));
    }

    const string Code = """
        // In a script: import { areas } from "./areas.generated.ts"; then areas.onEnter("Cave mouth", () => { ... });
        import { state, update } from "longshot/game";
        import log from "longshot/log";
        import player from "longshot/player";

        /** A box: its middle and half its size in the map's metres, and how it is turned about the up axis. */
        type Box = { area: string; map: string; x: number; y: number; z: number; w: number; h: number; d: number; sin: number; cos: number };

        const boxes: readonly Box[] = [
        //BOXES
        ];

        /** What is told of an area Link walks into or out of. */
        export type AreaEvent = { area: string; map: string };
        type Listener = { area: string; fn: (e: AreaEvent) => void };

        const entering: Listener[] = [], leaving: Listener[] = [];
        let inside = new Set<string>();
        let where = "";

        function tell(listeners: Listener[], area: string): void {
          for (const listener of listeners) {
            if (listener.area !== area) continue;
            try { listener.fn({ area, map: where }); }
            catch (error) { log.error(`The trigger area "${area}": ${error}`); }
          }
        }

        function holds(box: Box, at: { x: number; y: number; z: number }): boolean {
          const x = at.x - box.x, y = at.y + ABOVE - box.y, z = at.z - box.z;
          return Math.abs(y) <= box.h && Math.abs(x * box.cos - z * box.sin) <= box.w && Math.abs(x * box.sin + z * box.cos) <= box.d;
        }

        function change(now: Set<string>): void {
          const before = inside;
          inside = now;
          for (const area of before) if (!now.has(area)) tell(leaving, area);
          for (const area of now) if (!before.has(area)) tell(entering, area);
        }

        if (boxes.length > 0) update.on(() => {
          const game = state(), map = game.map ?? "", loading = game.mode === "loading";
          if (inside.size > 0 && (loading || map !== where)) change(new Set());
          where = map;
          // (no Link: a menu is open, and he is where he was)
          const link = loading ? null : player.state()?.position;
          if (!link) return;
          const now = new Set<string>();
          for (const box of boxes) if (box.map === map && holds(box, link)) now.add(box.area);
          change(now);
        });

        function known(area: string): void {
          if (!boxes.some((box) => box.area === area)) log.warn(`No map has a trigger area called "${area}".`);
        }

        export const areas = {
          /** Calls fn each time Link comes into the area, also when its map loads with him in it. */
          onEnter(area: string, fn: (e: AreaEvent) => void): void { known(area); entering.push({ area, fn }); },
          /** Calls fn each time Link leaves the area, also when its map goes. */
          onLeave(area: string, fn: (e: AreaEvent) => void): void { known(area); leaving.push({ area, fn }); },
          /** Whether Link is in the area. */
          isInside(area: string): boolean { return inside.has(area); },
        };

        """;
}
