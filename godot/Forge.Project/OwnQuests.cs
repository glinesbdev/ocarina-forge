using System.Text.RegularExpressions;

namespace OcarinaForge.Project;

/// <summary>
/// The author's own quests, new to the game's Threads of Time. Each is a file <c>mod/quests/&lt;id&gt;.json</c>. A conversation
/// moves one on (<see cref="TalkDo.Quest"/>), and so does a script with what <see cref="Generated"/> exports.
/// </summary>
public static partial class OwnQuests
{
    public const string Folder = ModFiles.Quests, Suffix = ".json";

    /// <summary>The script that keeps them in the save and moves them, in <c>mod/src</c>.</summary>
    public const string Generated = "quests.generated.ts";

    /// <summary>
    /// The game's own names for a quest that has not begun (it leaves the first by itself) and for one that is done. Every quest
    /// of the game has all three.
    /// </summary>
    public const string NotReady = "NotReady", Ready = "Ready", Complete = "Complete";

    /// <summary>How a script says that a quest is done, in place of a step.</summary>
    public const string Done = "done";

    /// <summary>What no step can be called: the names above, and what the title is called among the texts.</summary>
    public static readonly IReadOnlySet<string> Reserved = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { NotReady, Ready, Complete, Done, "Name" };

    public static string File(string projectDir, string id) => Path.Combine(ModOverlay.Path(projectDir), Folder, id + Suffix);

    /// <summary>The project's own quests, by their ids.</summary>
    public static List<string> Ids(string projectDir)
    {
        string folder = Path.Combine(ModOverlay.Path(projectDir), Folder);
        if (!Directory.Exists(folder)) return [];
        return Directory.EnumerateFiles(folder, "*" + Suffix).Select(Path.GetFileNameWithoutExtension).OfType<string>()
            .Where(OwnIds.Valid).Order(StringComparer.Ordinal).ToList();
    }

    /// <summary>An id made of a title that no quest of the project has yet.</summary>
    public static string NewId(string projectDir, string title) => OwnIds.New(title, "Quest", id => System.IO.File.Exists(File(projectDir, id)));

    /// <summary>The file as a message names it.</summary>
    public static string Shown(string id) => $"{ModOverlay.Folder}/{Folder}/{id}{Suffix}";

    /// <summary>The quest a file of the project is, by its path in <c>mod/</c>, or null.</summary>
    public static string? IdOf(string path) => path.Split('/') is [Folder, var name] && name.EndsWith(Suffix, StringComparison.Ordinal)
        && OwnIds.Valid(name[..^Suffix.Length]) ? name[..^Suffix.Length] : null;

    /// <exception cref="InvalidOperationException">There is none of that id, or its file cannot be read.</exception>
    public static OwnQuest Read(string projectDir, string id)
    {
        string file = File(projectDir, id);
        if (!System.IO.File.Exists(file)) throw new InvalidOperationException($"{Shown(id)} is not there any more.");
        return OwnQuest.Read(System.IO.File.ReadAllText(file), Shown(id));
    }

    /// <summary>Every quest that can be read, by its id. What is wrong with another is said in <paramref name="warnings"/>.</summary>
    public static List<(string Id, OwnQuest Quest)> All(string projectDir, ICollection<string>? warnings = null)
    {
        var all = new List<(string, OwnQuest)>();
        foreach (string id in Ids(projectDir))
            try { all.Add((id, Read(projectDir, id))); }
            catch (InvalidOperationException ex) { warnings?.Add(ex.Message); }
        return all;
    }

    /// <summary>Makes a new quest and returns its id.</summary>
    public static string Create(string projectDir, string title)
    {
        string id = NewId(projectDir, title);
        // (a quest that was renamed goes on under the name this file would give)
        var taken = All(projectDir).Select(item => Key(projectDir, item.Id, item.Quest)).ToHashSet(StringComparer.Ordinal);
        var quest = OwnQuest.New(title.Trim());
        quest.Key = FreeKey(projectDir, id, taken);
        Save(projectDir, id, quest);
        return id;
    }

    /// <summary>Writes a quest, and the script that keeps them.</summary>
    public static void Save(string projectDir, string id, OwnQuest quest)
    {
        if (!OwnIds.Valid(id)) throw new InvalidOperationException($"\"{id}\" cannot be a quest's name: letters and digits only, a letter first, at most {OwnIds.Longest}.");
        ModOverlay.Create(projectDir);
        OwnTalks.Put(File(projectDir, id), quest.Write());
        OwnQuestScript.Refresh(projectDir);
    }

    // ---- its names in the game ----

    static string FreeKey(string projectDir, string id, HashSet<string> taken)
    {
        string key = KeyOf(projectDir, id);
        for (int n = 2; taken.Contains(key); n++) key = KeyOf(projectDir, $"{id}/{n}");
        return key;
    }

    /// <summary>Gives a quest that was made by copying a file a name of its own in the game.</summary>
    public static void Part(string projectDir, string id)
    {
        var quest = Read(projectDir, id);
        quest.Key = FreeKey(projectDir, id, All(projectDir).Select(item => Key(projectDir, item.Id, item.Quest)).ToHashSet(StringComparer.Ordinal));
        Save(projectDir, id, quest);
    }

    internal static string KeyOf(string projectDir, string id) =>
        "SubEvent_F" + OcarinaForge.Import.Murmur3.Hash32($"{LongshotPackage.DefaultId(projectDir)}/quest/{id}").ToString("x8");

    /// <summary>
    /// A quest's name in the game, of which its flags are made. Its file says it, so that it stays the same when that is renamed:
    /// saves and maps go by it. For a file made by hand that says none, it is made of the file's name.
    /// </summary>
    public static string Key(string projectDir, string id, OwnQuest quest) => quest.Key is { Length: > 0 } own ? own : KeyOf(projectDir, id);

    [GeneratedRegex(@"\A[A-Za-z][A-Za-z0-9_]{0,31}\z")]
    internal static partial Regex KeyRule();

    /// <summary>The flag that holds which step a quest is at. The game knows it by this name, made of the quest's.</summary>
    public static string StepFlag(string key) => "Step_" + key;

    /// <summary>The flag by which the game itself leaves a step for the next one.</summary>
    public static string LeaveFlag(string key, string step) => $"{key}_Leave_{step}";

    /// <summary>On/off flags the script keeps in line with the step, for what can only look at one of those: whether an actor is there, a game conversation.</summary>
    public static string AtFlag(string key, string step) => $"{key}_At_{step}";
    /// <inheritdoc cref="AtFlag"/>
    public static string FromFlag(string key, string step) => $"{key}_From_{step}";
    /// <inheritdoc cref="AtFlag"/>
    public static string DoneFlag(string key) => key + "_Done";

    /// <summary>The on/off flags of a quest that an actor or a conversation of the game can go by, each with what it says.</summary>
    public static List<(string Flag, string Says)> Conditions(string key, OwnQuest quest) =>
    [
        .. quest.StepIds.Select(step => (AtFlag(key, step), $"at {step}")),
        .. quest.StepIds.Select(step => (FromFlag(key, step), $"{step} or later")),
        (DoneFlag(key), "done"),
    ];

    /// <summary>The same of every quest of the project that an export puts into the game.</summary>
    public static List<(string Flag, string Says)> Conditions(string projectDir) =>
        [.. Finished(projectDir).SelectMany(item => Conditions(item.Key, item.Quest).Select(flag => (flag.Flag, $"{item.Quest.Title.Trim()}: {flag.Says}")))];

    /// <summary>The quests an export puts into the game: those with nothing wrong.</summary>
    public static List<(string Id, string Key, OwnQuest Quest)> Finished(string projectDir)
    {
        if (Ids(projectDir).Count == 0) return [];
        var all = All(projectDir);
        return [.. all.Where(item => !OwnQuestCheck.Problems(projectDir, item.Id, item.Quest, all).Any(problem => problem.Stops))
            .Select(item => (item.Id, Key(projectDir, item.Id, item.Quest), item.Quest))];
    }
}
