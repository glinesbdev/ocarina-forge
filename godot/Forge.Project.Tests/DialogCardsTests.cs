using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

[Trait("Area", "Dialogue")]
public sealed class DialogCardsTests
{
    const string Name = "Test_Talk";

    static ActionEvent Talk(string name, int next, int answers = 0) => new(name, next, 1, "EventTalk",
    [
        new("ChoiceNumber", answers), new("MessageId", "Talk/Test:" + name),
    ]);

    static ActionEvent Camera(string name, int next) => new(name, next, 1, "EventCameraMove", []);

    static GameFlow Flow(FlowEvent[] events, params FlowEntryPoint[] entries)
    {
        var data = new FlowActor("GameDataActor", "", "", [GameFlow.SetFlag], [FlowPatching.FlagQuery], []);
        var talker = new FlowActor("Npc_EventStarter", "", "", ["EventTalk", "EventCameraMove"], [], []);
        return new GameFlow(Name, "Event/EventFlow/" + Name + ".bfevfl",
            new Flowchart(Name, [data, talker], events, entries));
    }

    static string? Text(string key) => "Game says " + key;

    [Fact]
    public void ShowsAQuestionAsALanePerAnswerAndLinksToAStepAlreadyShown()
    {
        var flow = Flow(
        [
            Talk("Ask", 1, answers: 2),
            new SwitchEvent("Pick", 0, "EventQueryTalkChoice2", [], [new(0, 2), new(1, 3)]),
            Talk("Yes", 4),
            Talk("No", 4),
            Talk("Bye", -1),
        ], new FlowEntryPoint("Talk", 0, []));

        var cards = DialogCards.Build(flow, "Talk", Text);

        Assert.Equal([CardKind.Ask, CardKind.Switch], cards.Select(card => card.Kind));
        Assert.Equal("Game says Talk/Test:Ask", cards[0].Text);
        var lanes = cards[1].Lanes;
        Assert.Equal(2, lanes.Count);
        Assert.Equal([CardKind.Say, CardKind.Say, CardKind.End], lanes[0].Cards.Select(card => card.Kind));
        // The second answer reaches "Bye" too, which the first lane already shows.
        Assert.Equal([CardKind.Say, CardKind.Goto], lanes[1].Cards.Select(card => card.Kind));
        Assert.Equal("Bye", lanes[1].Cards[1].Target);
    }

    [Fact]
    public void ReadsAFlagCheckAndAFlagSet()
    {
        var flow = Flow(
        [
            new SwitchEvent("Met", 0, FlowPatching.FlagQuery, [new("GameDataName", "Story")], [new(0, 1), new(1, 2)]),
            new ActionEvent("Set", -1, 0, GameFlow.SetFlag, [new("GameDataName", "Story"), new("Value", true)]),
            Talk("Hello", -1),
        ], new FlowEntryPoint("Talk", 0, []));

        var cards = DialogCards.Build(flow, "Talk", Text);

        var check = Assert.Single(cards);
        Assert.Equal(CardKind.CheckFlag, check.Kind);
        Assert.Equal("Story", check.Flag);
        Assert.Equal(["Yes, it is on", "No, it is off"], check.Lanes.Select(lane => lane.Label));
        var set = check.Lanes[0].Cards[0];
        Assert.Equal(CardKind.SetFlag, set.Kind);
        Assert.Equal("Story → on", set.Text);
    }

    [Fact]
    public void FoldsRunsOfPlainStepsButNotALoneOneOrAChangedOne()
    {
        var flow = Flow(
        [
            Camera("A", 1), Camera("B", 2), Camera("C", 3), Talk("Line", 4), Camera("Lone", 5), Talk("End", -1),
            Camera("Changed1", 7), Camera("Changed2", -1),
        ], new FlowEntryPoint("Talk", 0, []), new FlowEntryPoint("Edited", 6, []));

        var cards = DialogCards.Build(flow, "Talk", Text);

        Assert.Equal([CardKind.Folded, CardKind.Say, CardKind.Action, CardKind.Say, CardKind.End],
            cards.Select(card => card.Kind));
        Assert.Equal(3, cards[0].Hidden.Count);
        Assert.Equal("3 game steps", cards[0].Title);

        var edit = new ConversationEdit(Name, [new ConversationStep("Changed1", [new ConversationChange("Hi")])]);
        var kept = DialogCards.Build(flow, "Edited", Text, edit);
        Assert.Equal([CardKind.Action, CardKind.Action, CardKind.End], kept.Select(card => card.Kind));
        Assert.Equal(1, kept[0].Changes);
    }

    [Fact]
    public void ShowsAForkAsLanesThenGoesOnAtItsJoin()
    {
        var flow = Flow(
        [
            new ForkEvent("Fork", 3, [1, 2]),
            Talk("One", 3),
            Talk("Two", 3),
            new JoinEvent("Join", 4),
            Talk("After", -1),
        ], new FlowEntryPoint("Forked", 0, []));

        var cards = DialogCards.Build(flow, "Forked", Text);

        Assert.Equal([CardKind.Fork, CardKind.Join, CardKind.Say, CardKind.End], cards.Select(card => card.Kind));
        Assert.All(cards[0].Lanes, lane => Assert.Single(lane.Cards));
        Assert.Equal(["One", "Two"], cards[0].Lanes.Select(lane => lane.Cards[0].Name));
    }

    [Fact]
    public void StopsAtALoop()
    {
        var flow = Flow([Talk("A", 1), Talk("B", 0)], new FlowEntryPoint("Talk", 0, []));

        var cards = DialogCards.Build(flow, "Talk", Text);

        Assert.Equal([CardKind.Say, CardKind.Say, CardKind.Goto], cards.Select(card => card.Kind));
        Assert.Equal("A", cards[2].Target);
    }

    [Fact]
    public void GivesNothingForAnEntryThatIsNotThere()
    {
        var flow = Flow([Talk("A", -1)], new FlowEntryPoint("Talk", 0, []));

        Assert.Empty(DialogCards.Build(flow, "Nowhere", Text));
    }

    [Theory]
    [InlineData("EventQueryHaveTalked", "Have talked")]
    [InlineData("EventTriggerSetGameDataBool", "Set game data bool")]
    [InlineData("Wait", "Wait")]
    public void NamesACallAsWords(string call, string words) => Assert.Equal(words, DialogCards.Pretty(call));
}
