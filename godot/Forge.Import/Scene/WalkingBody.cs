namespace OcarinaForge.Import;

/// <summary>An animation a character can hold at a place: the name the game asks for, and the clip that shows it.</summary>
/// <param name="Clip">The clip as the body's animation file names it: the one that goes on, where there are others for a change now and then.</param>
public sealed record HeldAnimation(string Name, string Clip)
{
    /// <summary>What a name of the game's looks like, where the name alone misleads, else empty.</summary>
    public string Looks => Name switch
    {
        "Rest" => "sits on the ground",
        "Rest_Sleep" => "asleep, sitting on the ground",
        "Act_SitChair_Wait" => "sits on a chair",
        "Act_SitChair_Sleep" => "asleep, sitting on a chair",
        "Sleep" or "Act_Sleep_R" => "asleep, lying down",
        _ => "",
    };

    public bool Sleeps => Name.Contains("Sleep", StringComparison.Ordinal);
}

/// <summary>What a character's body can do when its schedule sends it somewhere, read from its animation files and states.</summary>
/// <param name="Walks">It has a clip of walking straight ahead and a state that plays it. Without one it cannot go anywhere: a girl without the state had no normal steps in the game (2026-12-31).</param>
/// <param name="Runs">It has the clips of running and of slowing down to a walk. Without the second it stops before it arrives (a game run, 2026-12-31).</param>
/// <param name="Missing">The clips of setting off, stopping, bends and slopes that its walk asks for and its files do not have.</param>
/// <param name="Lender">An animation file whose clips fill <paramref name="Missing"/>, or empty when none was found or none is needed.</param>
/// <param name="Lent">The clips of <paramref name="Lender"/> to take, by their names there.</param>
/// <param name="Animations">What it can do at a place, in the order of the names.</param>
public sealed record WalkingBody(bool Walks, bool Runs, IReadOnlyList<string> Missing, string Lender, IReadOnlyList<string> Lent,
    IReadOnlyList<HeldAnimation> Animations)
{
    /// <summary>Clips of the "cba" kind end so in the files; the states name them without it.</summary>
    const string Ending = "_Cba";

    const string Straight = "Def_Move_Walk", Running = "Def_Move_Run", Slowing = "Def_Move_RunToWalk_";

    /// <summary>The most a lender's bones may lie from the body's own, on average, in metres: a Goron's walk on a Kokiri is 0.09.</summary>
    const double MostApart = 0.05;

    /// <summary>The walk of every people of the game, for a body whose states do not say what they ask for.</summary>
    static readonly string[] Usual =
    [
        "U45", "D45", "Curve_L90", "Curve_R90",
        .. new[] { "L0", "L90", "L135", "L180", "R0", "R90", "R135", "R180" }.Select(side => $"St_{side}"),
        .. new[] { "000", "025", "050", "075" }.SelectMany(at => new[] { "", "_L90", "_L180", "_R90", "_R180" }.Select(side => $"Ed_{at}{side}")),
    ];

    /// <summary>How the states to stand and do something begin. The others belong to talking, fighting, doors and the like.</summary>
    static readonly string[] Doing = ["Act_", "Rest", "Sleep", "Crouch", "Playing", "Slow_Dance", "Fast_Dance"];

    /// <summary>Of those, the ones that lead into or out of something, or move only a part of the body.</summary>
    static bool Between(string state) => state.EndsWith("_Ed", StringComparison.Ordinal) || state.EndsWith("_St", StringComparison.Ordinal)
        || state.Contains("_Ed_", StringComparison.Ordinal) || state.Contains("Finger", StringComparison.Ordinal)
        || state.StartsWith("Act_Passing", StringComparison.Ordinal) || state.StartsWith("Act_Turn_", StringComparison.Ordinal)
        || state is "Act_JumpIn" or "Act_Dive" or "Act_Lift_Rock_To_Stand" or "Act_Lift_Rock_To_Crouch";

    static readonly Dictionary<(string Dump, string Actor), WalkingBody> Known = [];

    /// <summary>Reads a character's body. The first one that has to look for a lender takes some seconds, so call it in the background. Kept for the session.</summary>
    /// <param name="actor">One of the game's, also for a character made from it.</param>
    public static WalkingBody Of(DumpFolder dump, string actor)
    {
        lock (Known)
            if (Known.TryGetValue((dump.Root, actor), out var known)) return known;
        var body = Read(dump, actor);
        lock (Known) Known[(dump.Root, actor)] = body;
        return body;
    }

    static WalkingBody Read(DumpFolder dump, string actor)
    {
        var files = AnimationLocator.Named(dump, actor);
        var clips = files.SelectMany(file => ClipNames.Of(dump, file)).Select(clip => clip.Name).ToHashSet(StringComparer.Ordinal);
        string? There(string clip) => clips.Contains(clip) ? clip : clips.Contains(clip + Ending) ? clip + Ending : null;
        var states = AnimationStates.Of(dump, actor);
        var held = states.Where(state => Doing.Any(start => state.Name.StartsWith(start, StringComparison.Ordinal)) && !Between(state.Name))
            // The first clip is one that stays; a state whose first is not there falls into another animation.
            .Select(state => (state.Name, Clip: state.Clips.Count > 0 && There(state.Clips[0]) is { } first ? GoesOn(first, state.Clips) : null))
            .Where(state => state.Clip is not null).DistinctBy(state => state.Name)
            .Select(state => new HeldAnimation(state.Name, state.Clip!)).OrderBy(state => state.Name, StringComparer.Ordinal).ToList();

        string GoesOn(string first, IReadOnlyList<string> of) => first.IndexOf("_Random", StringComparison.Ordinal) is > 0 and var at
            ? of.Select(There).FirstOrDefault(clip => clip is not null && !clip.Contains("_Random", StringComparison.Ordinal) && clip.StartsWith(first[..at], StringComparison.Ordinal)
                && !clip.EndsWith("_St", StringComparison.Ordinal)) ?? first : first;

        var moving = states.Where(state => state.Name is "Walk" or "Stop").SelectMany(state => state.Clips).Distinct(StringComparer.Ordinal).ToList();
        var asked = moving.Where(clip => clip.StartsWith(Straight + "_", StringComparison.Ordinal)).ToList();
        if (asked.Count == 0) asked = [.. Usual.Select(step => $"{Straight}_{step}")];
        bool walks = clips.Contains(Straight) && !states.Any(state => state is { Name: "Walk", Empty: true });
        var slowing = moving.Where(clip => clip.StartsWith(Slowing, StringComparison.Ordinal)).ToList();
        bool runs = walks && clips.Contains(Running) && slowing.Count > 0 && slowing.All(clip => There(clip) is not null);
        var missing = walks ? asked.Where(clip => There(clip) is null).ToList() : [];
        var (lender, lent) = missing.Count > 0 ? Lend(dump, actor, files, missing) : ("", []);
        return new(walks, runs, missing, lender, lent, held);
    }

    /// <summary>
    /// The file with all the missing clips whose bones lie closest to the body's own. One of the body's own people comes first:
    /// the boys of the forest for its girls, who walked with them in the game (2026-12-31).
    /// </summary>
    static (string File, IReadOnlyList<string> Clips) Lend(DumpFolder dump, string actor, IReadOnlyList<string> files, IReadOnlyList<string> missing)
    {
        if (Bones(dump, files) is not { } own) return ("", []);
        string people = string.Join('_', actor.Split('_').Take(2)) + "_";
        var found = new List<(string File, IReadOnlyList<string> Clips, double Apart)>();
        foreach (string file in dump.Files("Model", "Npc_*_Animation.anim.bfres*").Select(path => Path.GetFileName(path).Split('.')[0])
            .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            var names = ClipNames.Of(dump, file).Select(clip => clip.Name).ToHashSet(StringComparer.Ordinal);
            var clips = missing.Select(clip => names.Contains(clip + Ending) ? clip + Ending : names.Contains(clip) ? clip : null).OfType<string>().ToList();
            if (clips.Count < missing.Count || Bones(dump, [file]) is not { } other) continue;
            var same = own.Where(bone => other.ContainsKey(bone.Key)).ToList();
            if (same.Count * 2 < own.Count) continue;
            found.Add((file, clips, same.Average(bone => Apart(bone.Value, other[bone.Key]))));
        }
        var best = found.Where(item => item.Apart <= MostApart).OrderBy(item => item.File.StartsWith(people, StringComparison.Ordinal) ? 0 : 1)
            .ThenBy(item => item.Apart).ThenBy(item => item.File, StringComparer.Ordinal).FirstOrDefault();
        return best.File is null ? ("", []) : (best.File, best.Clips);

        static double Apart(ImportedPoseKey a, ImportedPoseKey b) =>
            Math.Sqrt((a.Px - b.Px) * (a.Px - b.Px) + (a.Py - b.Py) * (a.Py - b.Py) + (a.Pz - b.Pz) * (a.Pz - b.Pz));
    }

    /// <summary>Where each bone is at the start of the walk, from the bone it hangs on: how long the limbs are. Not those of cloth, hair and fins.</summary>
    static Dictionary<string, ImportedPoseKey>? Bones(DumpFolder dump, IEnumerable<string> files)
    {
        if (files.FirstOrDefault(file => ClipNames.Of(dump, file).Any(clip => clip.Name == Straight)) is not { } from) return null;
        string path = $"Model/{from}.anim.bfres.zs";
        if (!dump.Exists(path)) path = path[..^3];
        try
        {
            return FskaReader.ReadFile(dump.Read(path), name => name == Straight).FirstOrDefault()?.Bones
                .Where(track => track.Bone != "Root" && !track.Bone.StartsWith("Ph_", StringComparison.Ordinal) && track.Keys.Count > 0).DistinctBy(track => track.Bone)
                .ToDictionary(track => track.Bone, track => track.Keys[0], StringComparer.Ordinal);
        }
        catch (ImportException) { return null; }
    }
}
