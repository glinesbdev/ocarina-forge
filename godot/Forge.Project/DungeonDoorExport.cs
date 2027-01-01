using OcarinaForge.Import;
using static OcarinaForge.Project.LongshotPackage;

namespace OcarinaForge.Project;

/// <summary>A door of a dungeon that a map adds, with what its author said of it.</summary>
/// <param name="Path">Its node, for messages.</param>
/// <param name="Bank">The map's file it is in.</param>
/// <param name="Actor">Its kind, by the game's name.</param>
public sealed record DoorTie(string Path, string Bank, ulong Hash, string Actor)
{
    public DoorLock Lock { get; init; }

    /// <summary>The flags that all have to be on for the bars in front of it to open. None: no bars there.</summary>
    public IReadOnlyList<string> Front { get; init; } = [];

    /// <summary>The same for those behind it.</summary>
    public IReadOnlyList<string> Behind { get; init; } = [];
}

/// <summary>
/// Builds the doors a map adds: beside each door its locks, bars, the wall that pushes Link through and the camera's places, as placements
/// linked to it, and its logic group. A door whose logic the game has as a module by itself names that one; for one with bars Forge writes
/// its own (<see cref="DungeonDoorLogic"/>), as the flags are asked for there.
/// </summary>
public static class DungeonDoorExport
{
    const string Word = "ForgeDoor";

    /// <param name="added">Every flag the mod adds, by the hash of its name, with its kind.</param>
    /// <param name="named">Whether the mod's scripts, blocks or conversations name a flag.</param>
    /// <param name="turnedOn">The flags the maps' switches turn on.</param>
    /// <param name="changes">Gives the changes of a file, made when it has none.</param>
    /// <param name="solid">Told of each new piece, and of a door that was turned, for its collision.</param>
    /// <returns>The modules.</returns>
    public static List<(string Path, byte[] Data)> Add(DumpFolder dump, string modId, IReadOnlyList<DoorTie> doors, IReadOnlyList<ProjectFlag> flags,
        IReadOnlyDictionary<uint, string> added, Func<string, bool> named, IReadOnlySet<string> turnedOn, IReadOnlyDictionary<string, List<PlacementAddition>> additions,
        Func<string, BankChanges> changes, Action<string, PlacementAddition, string> solid, List<string> warnings)
    {
        var files = new List<(string Path, byte[] Data)>();
        if (doors.Count == 0) return files;
        var game = ProjectFlags.Game(dump, out _);
        var known = flags.ToDictionary(flag => flag.Name, StringComparer.Ordinal);
        var used = additions.Values.SelectMany(list => list).Select(placed => placed.Hash).ToHashSet();
        var waited = new List<(string Flag, string Path)>();
        foreach (var file in doors.GroupBy(door => door.Bank, StringComparer.Ordinal).OrderBy(group => group.Key, StringComparer.Ordinal))
        {
            var root = dump.ReadByml(file.Key) as Dictionary<string, object?>;
            var change = changes(file.Key);
            var brought = change.Groups.SelectMany(group => SwitchTies.Members(group.Group)).ToHashSet();
            var list = additions[file.Key];
            foreach (var door in file.OrderBy(door => door.Path, StringComparer.Ordinal))
            {
                // (a building brings its doors with their logic)
                if (brought.Contains(door.Hash) || DungeonDoors.Of(dump, door.Actor) is not { } kind) continue;
                int at = list.FindIndex(placed => placed.Hash == door.Hash);
                if (at < 0) continue;
                string? not = !kind.Offered ? kind.Why : file.Key.Contains("_Dynamic.", StringComparison.Ordinal) ? "The map has no static file, where doors have to be." : null;
                if (not is not null)
                {
                    warnings.Add($"{door.Path}: this door does not open. {not}");
                    continue;
                }
                var (front, behind) = (Flags(door, door.Front, kind.Front, "in front"), Flags(door, door.Behind, kind.Behind, "behind"));
                if (front.Count > 0 && behind.Count > 0 && DungeonDoors.OneSide(kind, door.Lock))
                {
                    warnings.Add($"{door.Path}: a locked gate has bars on one side alone, as in the game. Those behind it are exported, and those in front are not.");
                    front = [];
                }
                var plan = DungeonDoors.Plan(kind, door.Actor, door.Lock, front, behind);
                string name = plan.Module, logic = $"Logic/Module/{name[..name.LastIndexOf('_')]}/{name}.logic.module.ain";
                try
                {
                    var module = AinbFile.Read(dump.Read($"Logic/{plan.Module}.logic.module.ainb"));
                    var missing = plan.Parts.Select(part => part.Id).OfType<string>().Append(plan.DoorId).Except(module.Nodes.SelectMany(node => node.Params)
                        .Where(param => param.Name == "InstanceName").Select(param => param.Value as string ?? ""), StringComparer.Ordinal).ToList();
                    if (missing.Count > 0) throw new ImportException($"{plan.Module} has no {string.Join(", ", missing)}");
                    if (plan.Inputs is not null)
                    {
                        // (by the door and not by its number in the list: a second export writes the same names)
                        name = $"{Word}_{Murmur3.Hash32($"{modId}\n{door.Bank}\n{door.Path}\n{door.Hash:x16}"):x8}";
                        logic = $"Logic/Module/{Word}/{name}.logic.module.ain";
                        files.Add(($"romfs/Logic/{name}.logic.module.ainb", LogicModuleWriter.Write(name + ".logic.module", DungeonDoorLogic.Nodes(module, plan.Inputs, plan.Without))));
                    }
                }
                catch (Exception ex) when (ex is ImportException or IOException)
                {
                    warnings.Add($"{door.Path}: this door does not open, because the dump differs from the game Forge knows ({ex.Message}).");
                    continue;
                }
                waited.AddRange(front.Concat(behind).Distinct(StringComparer.Ordinal).Select(flag => (flag, door.Path)));
                Build(door, plan, list, at, name, logic, root, change);
            }
        }
        foreach (var flag in waited.GroupBy(item => item.Flag, item => item.Path, StringComparer.Ordinal))
            if (known.ContainsKey(flag.Key) && !turnedOn.Contains(flag.Key) && !named(flag.Key))
                warnings.Add($"{string.Join(", ", flag.Take(3))}: its bars wait for {flag.Key}, and nothing in this mod turns that flag on.");
        return files;

        List<string> Flags(DoorTie door, IReadOnlyList<string> said, bool can, string where)
        {
            var found = said.Distinct(StringComparer.Ordinal).ToList();
            if (found.Count == 0) return [];
            if (!can)
            {
                warnings.Add($"{door.Path}: the bars {where} are not exported. {DungeonDoors.Of(dump, door.Actor)!.Why}");
                return [];
            }
            if (found.Select(flag => SwitchTies.Problem(flag, false, known, added, game)).FirstOrDefault(problem => problem is not null) is not { } problem) return found;
            warnings.Add($"{door.Path}: the bars {where} are not exported. {problem}");
            return [];
        }

        void Build(DoorTie door, DoorPlan plan, List<PlacementAddition> list, int at, string name, string logic, Dictionary<string, object?>? root, BankChanges change)
        {
            var placed = list[at];
            if (plan.Turned)
            {
                placed = placed with { Rotate = Round(placed.Rotate) };
                solid(door.Bank, placed, door.Path);
            }
            // Its pieces, each where the game has it from the door.
            var members = new List<(string Id, ulong Hash)> { (plan.DoorId, placed.Hash) };
            var links = new List<object?>((placed.Extra?.GetValueOrDefault("Links") as List<object?>) ?? []);
            object? condition = placed.Extra?.GetValueOrDefault(PlacementCondition.Key), room = placed.Parameters?.GetValueOrDefault(NewMapSource.RoomKey);
            foreach (var part in plan.Parts)
            {
                ulong hash = NewPlacements.NewHash($"{modId}\n{door.Bank}\n{door.Hash:x16}\n{part.Role}", used);
                var extra = new Dictionary<string, object?>(StringComparer.Ordinal);
                if (part.Name is not null) extra["Name"] = part.Name;
                if (condition is not null) extra[PlacementCondition.Key] = condition;
                var parameters = part.Parameters;
                if (room is not null) parameters = new Dictionary<string, object?>(parameters ?? new Dictionary<string, object?>(), StringComparer.Ordinal) { [NewMapSource.RoomKey] = room };
                var (where, turn) = Pose(placed, part);
                var piece = new PlacementAddition(hash, part.Actor, where, turn, [.. part.Scale.Zip(placed.Scale, (own, of) => own * of)], parameters, Extra: extra.Count > 0 ? extra : null);
                list.Add(piece);
                solid(door.Bank, piece, door.Path);
                if (part.Id is not null) members.Add((part.Id, hash));
                links.Add(new Dictionary<string, object?>(StringComparer.Ordinal)
                {
                    ["Dst"] = new BymlU64(hash), ["Gyaml"] = "Reference", ["Name"] = "Reference", ["Src"] = new BymlU64(placed.Hash),
                });
            }
            var own = new Dictionary<string, object?>(placed.Extra ?? new Dictionary<string, object?>(), StringComparer.Ordinal) { ["Links"] = links };
            if (plan.Name is not null) own["Name"] = plan.Name;
            var events = new Dictionary<string, object?>(placed.Parameters ?? new Dictionary<string, object?>(), StringComparer.Ordinal);
            foreach (var (key, value) in plan.Events) events.TryAdd(key, value);
            foreach (string key in plan.Events.Keys)
                if (events[key] is string said && !said.StartsWith("Common_", StringComparison.Ordinal))
                    warnings.Add($"{door.Path}: as it is opened it plays {said}, a scene the game made for one of its own doors. Take {key} out of its parameters to have it open as the others do.");
            list[at] = placed with { Extra = own, Parameters = events.Count > 0 ? events : placed.Parameters };

            ulong group = NewPlacements.NewHash($"{modId}\n{door.Bank}\n{door.Hash:x16}\ngroup", used);
            change.Groups.Add(new GroupAddition(group, name, new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["Hash"] = new BymlU64(group), ["Logic"] = logic,
                ["References"] = members.Select(member => (object?)new Dictionary<string, object?>(StringComparer.Ordinal)
                {
                    ["Id"] = member.Id, ["Path"] = member.Id, ["Reference"] = new BymlU64(member.Hash),
                }).ToList(),
            }, root?.ContainsKey("AiGroups") != true && change.Groups.Count == 0));
            SwitchTies.Together([.. members.Select(member => member.Hash)], root, change);
        }
    }

    /// <summary>Where a piece of a placed door stands, and how it is turned.</summary>
    public static (float[] Translate, float[] Rotate) Pose(PlacementAddition door, DoorPart part)
    {
        var m = BindPose.Matrix(door.Translate[0], door.Translate[1], door.Translate[2], door.Rotate[0], door.Rotate[1], door.Rotate[2], door.Scale[0], door.Scale[1], door.Scale[2]);
        float[] at = [.. Enumerable.Range(0, 3).Select(row => (float)(m[4 * row] * part.At[0] + m[4 * row + 1] * part.At[1] + m[4 * row + 2] * part.At[2] + m[4 * row + 3]))];
        return (at, part.Round ? Round(door.Rotate) : door.Rotate);
    }

    /// <summary>A rotation followed by half a turn about the thing's own up axis.</summary>
    public static float[] Round(float[] rotate)
    {
        var m = BindPose.Matrix(0, 0, 0, rotate[0], rotate[1], rotate[2], 1, 1, 1);
        var (x, y, z) = BindPose.Angles(-m[0], -m[4], -m[8], m[1], m[5], -m[2], -m[6]);
        return [Clean(x), Clean(y), Clean(z)];

        // (the cosine of a quarter turn is not quite nothing)
        static float Clean(double value) => Math.Abs(value) < 1e-6 ? 0 : (float)value;
    }
}
