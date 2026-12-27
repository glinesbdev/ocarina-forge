using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using OcarinaForge.Import;
using static OcarinaForge.Project.LongshotPackage;

namespace OcarinaForge.Project;

/// <summary>Where a part of a new exit stands, as a placement has it: metres, radians and scale.</summary>
public sealed record ExitPose(float[] Translate, float[] Rotate, float[] Scale);

/// <summary>An exit a map adds.</summary>
/// <param name="Path">Its node, to speak of it by. The same at every export, as the ids are made from it.</param>
/// <param name="Name">Its name in the map.</param>
/// <param name="Settings">Its <c>Dynamic</c>: where it leads and the events it plays.</param>
/// <param name="Box">The box Link walks into, or null when it has none left.</param>
/// <param name="Anchors">The places it links to, each by its name.</param>
public sealed record NewExit(string Path, string Name, IReadOnlyDictionary<string, object?> Settings, ExitPose Pose,
    ExitPose? Box, IReadOnlyList<(string Name, ExitPose Pose)> Anchors);

/// <summary>
/// New exits, made of the parts the game's own walk-in exits have (<c>docs/formats/new-maps.md</c>, "Left by an exit"): the exit itself, which
/// links to the place Link walks to as he leaves and the place his horse waits, the box he walks into, a logic group that
/// ties the box to the exit, and the two lists that load both together. All of it goes in one file of the map, the static
/// one, as neither a link nor a group reaches into another file.
/// </summary>
public sealed class NewExits(DumpFolder dump, string modId, ICollection<string> warnings)
{
    public const string Actor = "FieldAndDungeonEntranceEventRequestActor";
    public const string Anchor = "DestinationAnchor";

    /// <summary>The anchors every one of the game's walk-in exits links to: where Link walks to, and where the horse waits.</summary>
    public const string Go = "FieldDungeonEntranceGo", Horse = "HorsePos";

    /// <summary>The settings that say where an exit leads.</summary>
    public const string ChildMap = "NextBancParamNameChild", AdultMap = "NextBancParamNameAdult",
        StartPoint = "NextStartPosName", Leave = "FirstEventName", Arrive = "NextEventName";

    /// <summary>The scenes the game plays most as Link leaves and as he arrives, for exits he walks through.</summary>
    public const string PlainLeave = "Dm_SY_BancChangeGo", PlainArrive = "Dm_SY_BancChangeArrive";

    const string Module = "Common_FieldDungeonEntranceSet_bad1";
    const string Logic = $"Logic/Module/Common_FieldDungeonEntranceSet/{Module}.logic.module.ain";

    /// <summary>
    /// The names the logic finds its two placements by. They are written in the logic file itself, so every exit's group
    /// uses them, whatever its placements' hashes: with any others the exit does nothing (seen in the game, 2026-12-26).
    /// </summary>
    public const string BoxId = "Area_6674", ExitId = "FieldAndDungeonEntranceEventRequestActor_57cf";

    readonly List<(string Bank, string Path, ulong Box, ulong Exit)> _pairs = [];

    /// <summary>Every placement added for an exit.</summary>
    public HashSet<ulong> Hashes { get; } = [];

    /// <summary>The box of each exit added, by the file it is in and the exit's node.</summary>
    public List<(string Bank, string Path, ExitPose Box)> Boxes { get; } = [];

    /// <summary>The settings of an exit that leads nowhere yet.</summary>
    public static Dictionary<string, object?> Settings(string child = "", string adult = "", string start = "") =>
        new(StringComparer.Ordinal)
        {
            [Leave] = PlainLeave, [ChildMap] = child, [AdultMap] = adult, [Arrive] = PlainArrive, [StartPoint] = start,
        };

    /// <summary>Whether a name can be an exit's: the game finds one by it, so it is a plain word.</summary>
    public static bool IsName(string name) =>
        System.Text.RegularExpressions.Regex.IsMatch(name, @"\A[A-Za-z][A-Za-z0-9_]{0,63}\z");

    /// <summary>Why an exit cannot be made, in words that follow its name, or null when it can.</summary>
    public static string? Missing(NewExit exit)
    {
        if (!IsName(exit.Name))
            return $"name its node {ExitPrefix}<name>, with a name of letters, digits and underscores that starts with a letter";
        if (exit.Box is null)
            return "it has no box for Link to walk into (a marker named Trigger_... under it). Add one with \"Add exit\" instead";
        foreach (string needed in new[] { Go, Horse })
            if (!exit.Anchors.Any(anchor => anchor.Name == needed))
                return $"it has no {needed} (a marker named Anchor_{needed} under it). Add one with \"Add exit\" instead";
        return new[] { ChildMap, AdultMap }.All(key => exit.Settings.GetValueOrDefault(key) is not string { Length: > 0 })
            ? "it leads nowhere yet. Choose a map for it in the Inspector" : null;
    }

    /// <summary>What an exit's node name starts with; the rest is the exit's name.</summary>
    public const string ExitPrefix = "Exit_", AnchorPrefix = "Anchor_", BoxPrefix = "Trigger_";

    /// <summary>
    /// Adds an exit's placements to a map's file. Returns the exit's hash, or zero when it is left out, which is then said.
    /// </summary>
    /// <param name="target">The map's static file, or its only one.</param>
    /// <param name="used">The hashes that are taken.</param>
    public ulong Add(string target, NewExit exit, HashSet<ulong> used, Dictionary<string, List<PlacementAddition>> additions)
    {
        if (Missing(exit) is { } why)
        {
            warnings.Add($"{exit.Path}: this new exit is not exported: {why}.");
            return 0;
        }
        if (!additions.TryGetValue(target, out var list)) additions.Add(target, list = []);
        ulong own = Hash("exit"), box = Hash("box");
        var links = new List<object?>();
        foreach (var (name, pose) in exit.Anchors)
        {
            ulong anchor = Hash($"anchor {name}");
            list.Add(new PlacementAddition(anchor, Anchor, pose.Translate, pose.Rotate, pose.Scale, null,
                Extra: new Dictionary<string, object?>(StringComparer.Ordinal) { ["Name"] = name }));
            links.Add(new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["Dst"] = new BymlU64(anchor), ["Gyaml"] = "Reference", ["Name"] = "Reference", ["Src"] = new BymlU64(own),
            });
        }
        list.Add(new PlacementAddition(own, Actor, exit.Pose.Translate, exit.Pose.Rotate, exit.Pose.Scale, exit.Settings,
            Extra: new Dictionary<string, object?>(StringComparer.Ordinal) { ["Name"] = exit.Name, ["Links"] = links }));
        list.Add(new PlacementAddition(box, MapGroups.TriggerActor, exit.Box!.Translate, exit.Box.Rotate, exit.Box.Scale, null));
        _pairs.Add((target, exit.Path, box, own));
        Boxes.Add((target, exit.Path, exit.Box));
        return own;

        ulong Hash(string part)
        {
            ulong hash = NewPlacements.NewHash($"{modId}\n{target}\n{exit.Path}\n{part}", used);
            Hashes.Add(hash);
            return hash;
        }
    }

    /// <summary>
    /// Ties each new exit to its box, once everything else that adds groups and lists to the maps is done: a file that has
    /// no such list yet has it made by the first that is added to it, and only by that one.
    /// </summary>
    /// <param name="changes">Gives the changes of a file, made when it has none.</param>
    public void Finish(Func<string, BankChanges> changes)
    {
        var used = new HashSet<ulong>(Hashes);
        foreach (var file in _pairs.GroupBy(pair => pair.Bank))
        {
            var root = dump.ReadByml(file.Key) as Dictionary<string, object?>;
            var change = changes(file.Key);
            foreach (var (bank, path, box, exit) in file)
            {
                ulong hash = NewPlacements.NewHash($"{modId}\n{bank}\n{path}\ngroup", used);
                change.Groups.Add(new GroupAddition(hash, Module, new Dictionary<string, object?>(StringComparer.Ordinal)
                {
                    ["Hash"] = new BymlU64(hash),
                    ["Logic"] = Logic,
                    ["References"] = new List<object?> { Member(BoxId, box), Member(ExitId, exit) },
                }, root?.ContainsKey("AiGroups") != true && change.Groups.Count == 0));
                foreach (string key in new[] { "SimultaneousGroups", "FarDeleteGroups" })
                    change.Lists.Add(new ListAddition(key, [box, exit],
                        root?.ContainsKey(key) != true && !change.Lists.Any(list => list.Key == key)));
            }
        }

        static Dictionary<string, object?> Member(string id, ulong hash) =>
            new(StringComparer.Ordinal) { ["Id"] = id, ["Path"] = id, ["Reference"] = new BymlU64(hash) };
    }
}
