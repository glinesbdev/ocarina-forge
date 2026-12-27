namespace OcarinaForge.Project;

/// <summary>Something about a step of an own quest, by its place (-1: about all of it).</summary>
/// <param name="Stops">The quest is not exported with it. Otherwise it is only good to know.</param>
public sealed record QuestProblem(int Step, string Text, bool Stops = true);

/// <summary>What is wrong with an own quest, in words, each with the step it is about.</summary>
public static class OwnQuestCheck
{
    /// <summary>The longest of the game's own English texts in Threads of Time. Its page breaks a long text into rows by itself.</summary>
    public const int LongestTitle = 13, LongestText = 118, LongestNext = 76, LongestEnd = 297;

    public const string NoEnd = "Write what the log says once it is done.";

    public static List<QuestProblem> Problems(string projectDir, string id, OwnQuest quest, IReadOnlyList<(string Id, OwnQuest Quest)> all)
    {
        var found = Problems(quest);
        string key = OwnQuests.Key(projectDir, id, quest);
        if (all.FirstOrDefault(other => other.Id != id && OwnQuests.Key(projectDir, other.Id, other.Quest) == key) is { Quest: not null } same)
            found.Insert(0, new(-1, $"It has the same name in the game as {OwnQuests.Shown(same.Id)}, as a copy of a file has. "
                + "Press \"Make it a quest of its own\" in the Inspector for the newer of the two."));
        return found;
    }

    public static List<QuestProblem> Problems(OwnQuest quest)
    {
        var found = new List<QuestProblem>();
        if (quest.Key is { } key && !OwnQuests.KeyRule().IsMatch(key))
            found.Add(new(-1, "Its \"key\" is letters, digits and underscores, a letter first, at most 32. Take the line out of the file, and Forge makes one."));
        Say(-1, "title", quest.Title, "Give it a title.", LongestTitle + 12, note: LongestTitle);
        if (quest.Title.Trim().Contains('\n')) found.Add(new(-1, "The title is one line."));
        if (quest.Steps.Count == 0) found.Add(new(-1, "It has no step. Add one."));
        for (int i = 0; i < quest.Steps.Count; i++)
        {
            var step = quest.Steps[i];
            Say(i, "text", step.Text, "Write what the log says at this step.", LongestText);
            Say(i, "\"what to do next\"", step.Next, "Write what Link is to do next.", LongestNext);
            if (step.Id.Length == 0) { if (step.Text.Trim().Length > 0) found.Add(new(i, "It has no id. Write its text again, and Forge makes one.")); }
            else if (!OwnIds.Valid(step.Id)) found.Add(new(i, $"\"{step.Id}\" cannot be a step's id: letters and digits only, a letter first, at most {OwnIds.Longest}."));
            else if (OwnQuests.Reserved.Contains(step.Id)) found.Add(new(i, $"The game has a use of its own for a step called {step.Id}. Give it another id."));
            else if (quest.Steps.FindIndex(other => other.Id == step.Id) < i) found.Add(new(i, $"Another step has the id {step.Id} too."));
        }
        Say(-1, "end", quest.End, NoEnd, LongestEnd);
        return found;

        void Say(int step, string what, string text, string missing, int longest, int note = 0)
        {
            if (text.Trim().Length == 0) found.Add(new(step, missing));
            else if (GameTextEdits.ToPatchText(Plain(text), out string problem) is null) found.Add(new(step, $"Its {what} cannot be written, because of {problem}."));
            else if (OwnTalkCheck.Seen(text.Trim()) is var length && length > longest)
                found.Add(new(step, $"Its {what} has {length} characters, and the game's own have at most {(note > 0 ? note : longest)}: see in the game whether it fits.", Stops: false));
        }
    }

    /// <summary>A text as an export writes it: Longshot refuses a control character other than a new line, with every quest in the file.</summary>
    internal static string Plain(string text) => string.Concat(text.ReplaceLineEndings("\n").Select(c => char.IsControl(c) && c != '\n' ? ' ' : c)).Trim();

    /// <summary>What a problem is about, for a message that is read away from the Inspector.</summary>
    public static string Where(OwnQuest quest, int step) =>
        step < 0 || step >= quest.Steps.Count ? "" : $"step {step + 1}{(quest.Steps[step].Id is { Length: > 0 } id ? $" ({id})" : "")}: ";
}
