using System.Text.Json.Nodes;
using OcarinaForge.Import;

namespace OcarinaForge.Project;

/// <summary>
/// Makes what the first form of a conversation's changes cannot hold, for the export and for the Dialog tab, and keeps what they
/// share between conversations: the speakers' names and the flags.
/// </summary>
public sealed class GameTalkExport
{
    public const string PatchFolder = "patches/forge-talk-own";

    readonly DumpFolder _dump;
    readonly string _projectDir, _modId;
    readonly OwnEvents.Speakers _speakers;
    readonly GameTalkTools _tools;
    readonly List<string> _told = [];
    readonly JsonArray _flags = [];
    TalkWorld _world;
    string _shown = "";

    /// <param name="modId">Names what is added.</param>
    /// <param name="lines">The game's texts, or null for none.</param>
    /// <param name="mod">The mod that is built, or null where only a look at it is wanted.</param>
    public GameTalkExport(DumpFolder dump, string projectDir, string modId, IReadOnlyList<EventScripts.Source> sources, GameLines? lines, ModBuild? mod = null, TalkWorld? world = null)
    {
        (_dump, _projectDir, _modId) = (dump, projectDir, modId);
        _world = world ?? TalkWorld.Of(projectDir, dump);
        _speakers = new(dump, mod?.Files);
        var flows = new SubFlows(dump, sources);
        var said = flows.Flow(CutsceneEvents.Flow)?.Chart.Events.OfType<ActionEvent>().FirstOrDefault(step => step.Action == OwnEvents.Talk);
        var labels = new Dictionary<string, IReadOnlySet<string>>(StringComparer.Ordinal);
        string id = mod?.Manifest.IdOr(mod.Id) ?? modId;
        var items = mod is null ? null : OwnItemExport.Usable(dump, projectDir, null);
        _tools = new(_world, said?.Parameters ?? [], who => _speakers.Of(who, _shown, _told),
            file => labels.TryGetValue(file, out var there) ? there : labels[file] = (lines?.Labels(file) ?? []).Select(line => line.Label).ToHashSet(StringComparer.Ordinal))
        {
            Gives = flows.Has(OwnTalkFlow.GiveFlow, OwnTalkFlow.GiveByCharacter) && flows.Has(OwnTalkFlow.GiveFlow, OwnTalkFlow.GiveByNobody),
            ItemOf = items is null ? item => item : item => GearHeld.Handed(dump, projectDir, id, items, item, mod!.HeldUp) ?? item,
            BagOf = items is null ? item => item : item => ItemChoices.InGame(id, items, item) ?? item,
        };
    }

    /// <summary>The same with other flags, items, quests and cutscenes of the project's.</summary>
    public void Know(TalkWorld world) => _world = world;

    /// <summary>Whether a step's changes can be made in the first form, which a stable Longshot takes.</summary>
    public static bool Plain(GameFlow flow, ConversationStep step)
    {
        int at = flow.Find(step.Step);
        return at < 0 || (step.Changes.All(change => change.Balloon || change.Say.Trim().Length == 0) || flow.Template(at) is not null)
            && (step.Changes.All(change => !change.Balloon) || flow.BalloonTemplate(at) is not null);
    }

    /// <summary>Whether all changes of a flow can.</summary>
    public static bool Plain(GameFlow flow, ConversationEdit edit) => edit.IsPlain && edit.Steps.All(step => Plain(flow, step));

    /// <summary>The changes as what the mod has, with what is wrong by the numbers of <paramref name="talk"/>'s steps, and for own texts and values by the game's step.</summary>
    public CompiledConversation Compile(GameFlow flow, GameTalkEdit talk, FlagBook flags, List<string> warnings, out List<TalkProblem> problems, out List<(string Step, string Text)> values)
    {
        _shown = ConversationExport.Shown(flow.Name);
        var made = GameTalkFlow.Compile(flow, talk, _modId, GameTalkFlow.Key(_projectDir, flow.Name), flags, _tools with { World = _world }, warnings, out problems, out values);
        return new CompiledConversation(flow, made.Ops, made.Lines, []) { Flows = made.Flows, Flags = made.Flags };
    }

    /// <summary>What is wrong with a conversation's changes, and with its own texts and values by the game's step.</summary>
    public (List<TalkProblem> Steps, List<(string Step, string Text)> Values) Problems(GameFlow flow, GameTalkEdit talk)
    {
        if (talk.Steps.Count + talk.Here.Count + talk.Values.Count == 0) return ([], []);
        Compile(flow, talk, _world.Book(), [], out var problems, out var values);
        return (problems, values);
    }

    /// <summary>The same for an export, with everything wrong in the warnings. Null when nothing is left of it.</summary>
    public CompiledConversation? Compile(GameFlow flow, ConversationEdit edit, FlagBook flags, List<string> warnings)
    {
        string shown = ConversationExport.Shown(flow.Name);
        var talk = new GameTalkEdit(edit, step => Plain(flow, step));
        var made = Compile(flow, talk, flags, warnings, out var problems, out var values);
        var plain = talk.Edit().Steps.Select(step => step.Step).ToHashSet();
        foreach (var problem in problems)
        {
            var part = talk.PlaceOf(problem.Step)!;
            // (the first form says its own)
            if (part.Part!.At is { Kind: TalkAt.Step } at && plain.Contains(at.Name)) continue;
            warnings.Add($"{shown}: {(problem.Stops ? "what is put in " : "")}{GameTalkEdit.Words(part.Part.At)}{(problem.Stops ? " is not exported" : "")}: {(problem.Step > 0 ? OwnTalkExport.Where(part.Then!, problem.Step) : "")}{problem.Text}");
        }
        foreach (var (step, text) in values) warnings.Add($"{shown}: what is changed in {step} is not exported: {text.TrimEnd('.')}.");
        foreach (string word in _told.Distinct()) if (!warnings.Contains(word)) warnings.Add(word);
        foreach (var (name, number) in made.Flags) _flags.Add(OwnEvents.Flag(name, number));
        return made.Ops.Count > 0 ? made : null;
    }

    /// <summary>What belongs to no one conversation: the flags, and the speakers' names.</summary>
    /// <param name="list">The game's list of flags.</param>
    public void Finish(List<(string Path, byte[] Data)> files, string? list, List<(string Source, string Code, HashSet<string> Members)>? languages)
    {
        if (_flags.Count > 0 && list is not null) files.Add(($"{PatchFolder}/flags.json", OwnEvents.Bytes(new JsonObject { ["target"] = list, ["flags"] = _flags })));
        foreach (var language in languages ?? [])
            if (_speakers.Texts(PatchFolder, language) is { } names) files.Add(names);
        files.AddRange(_speakers.Rows(PatchFolder));
    }
}
