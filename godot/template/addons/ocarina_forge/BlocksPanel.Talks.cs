using Godot;
using OcarinaForge.Project;

namespace OcarinaForge.Generated;

/// <summary>The Blocks panel's side of the mod's own conversations: what its lists offer, and the notes about one that a rule names.</summary>
public partial class BlocksPanel : HSplitContainer
{
    static string TalkNote(BlockTalk talk, string finished) => talk.Unfinished is null ? finished : "not finished";

    /// <summary>All of them, to hear or to test.</summary>
    IEnumerable<(string Name, string Note, bool Dim)> TalkNames() => BlockTalk.Of(_project).OrderBy(talk => talk.Key, StringComparer.Ordinal)
        .Select(talk => (talk.Key, TalkNote(talk.Value, "this mod's"), talk.Value.Unfinished is not null));

    /// <summary>Those that can start by themselves first: the game script starts no other.</summary>
    IEnumerable<(string Name, string Note, bool Dim)> StartableTalks() => BlockTalk.Of(_project)
        .Select(talk => (Name: talk.Key, Talk: talk.Value, Can: talk.Value.Unfinished is null && talk.Value.Maps.Count > 0))
        .OrderByDescending(item => item.Can).ThenBy(item => item.Name, StringComparer.Ordinal)
        .Select(item => (item.Name, TalkNote(item.Talk, item.Can ? "in " + string.Join(", ", item.Talk.Maps) : "needs \"Can start by itself in\", in the conversation"), !item.Can));

    void AttachTalks(LineEdit box, Func<IEnumerable<(string Name, string Note, bool Dim)>> names, Action commit) =>
        FlagSuggest.AttachNames(box, "TalkList", names, () => Try(commit));

    /// <summary>The notes of a card, looking the conversations up only when it names one.</summary>
    IEnumerable<string> TalkNotes(BlockRow row) => Blocks.TalkNotes(row, _rows, () => BlockTalk.Of(_project)).Select(note => "Note: " + note);
}
