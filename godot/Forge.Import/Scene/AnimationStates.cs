namespace OcarinaForge.Import;

/// <summary>
/// An animation an actor can be asked for by name, and the clips behind it, the one that shows it best first. The game
/// asks for a state (<c>Act_Cheer</c>), whose clips have other names (<c>Act_Cheer_St</c>, <c>Act_Cheer_Wait</c>).
/// </summary>
/// <param name="Empty">The file holds the place of this state and nothing in it, as the walk of a character that the game never has walk.</param>
public sealed record AnimationState(string Name, IReadOnlyList<string> Clips, bool Empty = false);

/// <summary>Reads the states of an animation state file, <c>AS/&lt;name&gt;.root.asb.zs</c> (<c>docs/formats/animations.md</c>, "Animation states").</summary>
public static class AnimationStates
{
    const int CommandSize = 0x30, NodeSize = 0x24, Clip = 3, Nothing = 13;

    /// <summary>Where a node's list of children is in its body, the words of a child's record, and whether the last child shows it best.</summary>
    static readonly Dictionary<int, (int List, int Words, bool Last)> Children = new()
    {
        [1] = (0x18, 5, true), [2] = (0x18, 3, true), [6] = (0x10, 5, false), [7] = (0x1C, 1, true), [8] = (0x18, 3, true),
        [9] = (0x08, 1, false), [14] = (0x24, 3, false), [16] = (0x08, 2, true), [17] = (0x24, 5, false), [20] = (0x20, 1, true),
        [21] = (0x18, 1, true), [27] = (0x18, 1, false),
    };

    public static IReadOnlyList<AnimationState> Read(byte[] data)
    {
        if (data.Length < 0x80 || !data.AsSpan(0, 4).SequenceEqual("ASB "u8)) throw new ImportException("not an animation state file");
        if (Word(4) != 0x41B) throw new ImportException($"an animation state file of the unknown version 0x{Word(4):X}");
        int commands = Word(0x0C), nodes = Word(0x14), first = Word(0x18), texts = Word(0x3C);
        var found = new List<AnimationState>();
        for (int i = 0; i < commands; i++)
        {
            var clips = new List<string>();
            int root = Word(0x80 + CommandSize * i + 0x2C);
            Walk(root, clips, []);
            found.Add(new AnimationState(Text(Word(0x80 + CommandSize * i)), clips, root >= 0 && root < nodes && (Word(first + NodeSize * root) & 0xFFFF) == Nothing));
        }
        return found;

        int Word(int at) => at >= 0 && at <= data.Length - 4 ? Bin.I32(data, at) : throw new ImportException("an animation state file ends early");
        string Text(int at) => Bin.CString(data, texts + at, 512);

        void Walk(int node, List<string> clips, HashSet<int> seen)
        {
            if (node < 0 || node >= nodes || !seen.Add(node)) return;
            int at = first + NodeSize * node, kind = Word(at) & 0xFFFF, body = Word(at + 8);
            if (kind == Clip)
            {
                string name = Text(Word(body + 4));
                if (Word(body + 4) != 0 && name.Length > 0 && !clips.Contains(name)) clips.Add(name);
                return;
            }
            if (!Children.TryGetValue(kind, out var list)) return;
            int count = Word(body + list.List) & 0xFF;
            // A record's last word is the child's number.
            var next = Enumerable.Range(0, count).Select(i => Word(Word(body + list.List + 8 + 4 * i) + 4 * (list.Words - 1))).ToList();
            if (list.Last) next.Reverse();
            // Of a blend, the one in the middle: ahead, neither left nor right.
            else if (kind == 6) next = [.. next.Select((child, i) => (child, i)).OrderBy(item => Math.Abs(2 * item.i - (count - 1))).Select(item => item.child)];
            foreach (int child in next) Walk(child, clips, seen);
        }
    }

    /// <summary>
    /// The clip that shows a state, of those there are: one with the state's name in its own, else one of the state's first
    /// few, else none. (Later ones of a long state belong to what else it can go into.)
    /// </summary>
    public static string? Shown(AnimationState state, Func<string, bool> there)
    {
        var clips = state.Clips.Where(there).ToList();
        return clips.FirstOrDefault(clip => clip == state.Name)
            ?? clips.FirstOrDefault(clip => clip.Contains(state.Name, StringComparison.OrdinalIgnoreCase))
            ?? state.Clips.Take(3).FirstOrDefault(there);
    }

    static readonly Dictionary<(string Dump, string File), IReadOnlyList<AnimationState>> Known = [];

    /// <summary>The states of an actor, in the file's order; none for an actor without a state file. Kept for the session.</summary>
    public static IReadOnlyList<AnimationState> Of(DumpFolder dump, string actor)
    {
        if (StateFile(dump, actor) is not { } file) return [];
        lock (Known)
            if (Known.TryGetValue((dump.Root, file), out var known)) return known;
        IReadOnlyList<AnimationState> states;
        try { states = Read(dump.Read(file)); }
        catch (ImportException) { states = []; }
        lock (Known) Known[(dump.Root, file)] = states;
        return states;
    }

    static string? StateFile(DumpFolder dump, string actor)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        try
        {
            while (actor.Length > 0 && !actor.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('_' or '-')) && seen.Add(actor))
            {
                string pack = $"Pack/Actor/{actor}.pack.zs", member = $"Actor/{actor}.engine__actor__ActorParam.bgyml";
                if (!dump.Exists(pack)) pack = pack[..^3];
                if (!dump.Exists(pack)) return null;
                var files = new SarcArchive(dump.Read(pack));
                if (!files.Names.Contains(member) || Byml.Load(files.Read(member)) is not Dictionary<string, object?> parameters) return null;
                if ((parameters.GetValueOrDefault("Components") as Dictionary<string, object?>)?.GetValueOrDefault("ASRef") is string reference)
                {
                    string file = "AS/" + reference[(reference.LastIndexOf('/') + 1)..];
                    return new[] { file + ".zs", file }.FirstOrDefault(dump.Exists);
                }
                actor = parameters.GetValueOrDefault("$parent") is string parent ? parent[(parent.LastIndexOf('/') + 1)..].Split('.')[0] : "";
            }
        }
        catch (ImportException) { }
        return null;
    }
}
