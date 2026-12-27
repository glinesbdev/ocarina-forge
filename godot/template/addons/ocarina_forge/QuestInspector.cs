using Godot;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>The rows of a quest of the author's own in the Inspector, when its file is selected or opened: one section for it, one for each step.</summary>
[Tool]
public partial class QuestSettings : FileSettings
{
    const string Quest = "Quest", End = "When it is done", Used = "Where it is used";
    const string Up = "Move it up", Down = "Move it down", Below = "Add a step below it", Remove = "Remove it";
    static readonly string[] s_kinds = ["A side quest", "A quest of the story"];

    /// <summary>The new step whose first text is being typed: its id goes along with that until something else is changed. It stays the same from then on.</summary>
    int _naming = -1;

    static string StepSection(int at) => $"Step {at + 1}";

    private protected override IEnumerable<InspectorField> Rows()
    {
        var quest = OwnQuests.Read(Project, File.Name);
        var all = OwnQuests.All(Project);
        var problems = OwnQuestCheck.Problems(Project, File.Name, quest, all);
        var fields = new List<InspectorField>
        {
            Text(Quest, "title", "Title", "What the quest log, the Threads of Time, calls it.", quest.Title, (item, text) => item.Title = text.Trim()),
            new(Quest, "kind", "Kind", "A quest of the story has the look of the game's own story quests in the Threads of Time.")
            {
                Choices = [("", s_kinds)], Get = () => s_kinds[(int)quest.Kind],
                Set = value => Change("Change kind", item => item.Kind = (QuestKind)Math.Max(Array.IndexOf(s_kinds, value.AsString()), 0)),
            },
            Tick("fromStart", "In the log from the start", "On: it is at its first step as soon as Link can play. Off: a conversation, a script or a block begins it.",
                quest.FromStart, (item, on) => item.FromStart = on),
            Tick("opensLog", "Opens the quest log", "The story gives the player the Threads of Time only a little way in. On: it can be opened as soon as this quest begins.",
                quest.OpensLog, (item, on) => item.OpensLog = on),
        };
        Say(fields, Quest, problems.Where(problem => problem.Step < 0 && problem.Text != EndProblem(quest)));
        if (all.Any(other => other.Id != File.Name && OwnQuests.Key(Project, other.Id, other.Quest) == OwnQuests.Key(Project, File.Name, quest)))
            fields.Add(Button(Quest, "part", "Make it a quest of its own", "Gives it a name of its own in the game. A save made with the other one is not one of this.", _ =>
                Keep("Make it a quest of its own", () => OwnQuests.Part(Project, File.Name))));
        if (quest.Steps.Count == 0) fields.Add(Button(Quest, "add", "Add a step", "", _ => Change("Add step", item => item.Add(-1))));
        AddRefused(fields, Quest);

        for (int i = 0; i < quest.Steps.Count; i++)
        {
            int at = i;
            var step = quest.Steps[at];
            string section = StepSection(at);
            fields.Add(InspectorField.Fixed(section, "id", "Name", step.Id, "What conversations, scripts and the save know this step by. It is made of the first text you write, and then stays the same."));
            fields.Add(Text(section, "text", "What has happened", "What the quest log says while the quest is at this step.", step.Text, (item, text) => Name(item, at, text), lines: true));
            fields.Add(Text(section, "next", "What to do next", "What the quest log tells Link to do now.", step.Next, (item, text) => item.Steps[at].Next = text.TrimEnd(), lines: true));
            Say(fields, section, problems.Where(problem => problem.Step == at));
            fields.Add(new InspectorField(section, "change", "Move, add or remove...", "Moves this step, adds one below it, or removes it.")
            {
                Menu = [.. new[] { at > 0 ? Up : "", at < quest.Steps.Count - 1 ? Down : "", Below, Remove }.Where(text => text.Length > 0)],
                Press = chosen => Change(chosen switch { Below => "Add step", Remove => "Remove step", _ => "Move step" }, item =>
                {
                    if (chosen == Below) item.Add(at);
                    else if (chosen == Remove) item.Steps.RemoveAt(at);
                    else item.Move(at, chosen == Up ? -1 : 1);
                }),
            });
            AddRefused(fields, section);
        }

        fields.Add(Text(End, "end", "What the log says", "What the quest log says once the quest is done.", quest.End, (item, text) => item.End = text.TrimEnd(), lines: true));
        Say(fields, End, problems.Where(problem => problem.Text == EndProblem(quest)));
        AddRefused(fields, End);

        var users = OwnQuestUsers.Of(Project, File.Name);
        fields.Add(Note(Used, "users", users.Count > 0 ? $"Named by {string.Join(", ", users)}."
            : $"Nothing moves it yet. Add \"A quest to move on\" to a conversation or \"move a quest on\" to a rule in Blocks, or write quests.advance(\"{File.Name}\", \"a step\") in a script."));
        fields.Add(Note(Used, "preview", "Preview: not seen in the game yet. One written by hand in the same form was: in the log, moved by a conversation, and complete again after a load."));
        return fields;
    }

    /// <summary>What is wrong with the text of the end, which is no step.</summary>
    static string? EndProblem(OwnQuest quest) => OwnQuestCheck.Problems(quest).LastOrDefault(problem => problem.Step < 0 && (problem.Text.StartsWith("Its end ") || problem.Text == OwnQuestCheck.NoEnd))?.Text;

    static void Say(List<InspectorField> fields, string section, IEnumerable<QuestProblem> problems)
    {
        int n = 0;
        foreach (var problem in problems) fields.Add(Note(section, $"problem{n++}", problem.Text + (problem.Stops ? " It is not in your mod until then." : ""), warning: problem.Stops));
    }

    InspectorField Text(string section, string name, string label, string tip, string held, Action<OwnQuest, string> put, bool lines = false) => new(section, name, label, tip)
    {
        Hint = lines ? PropertyHint.MultilineText : PropertyHint.None, Get = () => held,
        Set = value => Change($"Change {label.ToLowerInvariant()}", item => put(item, value.AsString()), naming: name == "text"),
    };

    InspectorField Tick(string name, string label, string tip, bool on, Action<OwnQuest, bool> put) => new(Quest, name, label, tip)
    {
        Type = Variant.Type.Bool, Get = () => on, Set = value => Change($"Change {label.ToLowerInvariant()}", item => put(item, value.AsBool())),
        Revert = () => Change($"Change {label.ToLowerInvariant()}", item => put(item, false)), Changed = () => on,
    };

    static InspectorField Button(string section, string name, string label, string tip, Action<string> press) => new(section, name, label, tip) { Press = press };

    void Name(OwnQuest quest, int at, string text)
    {
        if (_naming == at) quest.Steps[at].Id = "";
        else _naming = quest.Steps[at].Id.Length == 0 ? at : -1;
        quest.SetText(at, text.TrimEnd());
    }

    void Change(string action, Action<OwnQuest> change, bool naming = false)
    {
        if (!naming) _naming = -1;
        Keep(action, () =>
        {
            var quest = OwnQuests.Read(Project, File.Name);
            change(quest);
            OwnQuests.Save(Project, File.Name, quest);
        });
    }
}
