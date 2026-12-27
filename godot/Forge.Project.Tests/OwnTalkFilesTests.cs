using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

/// <summary>An own conversation as the Dialog tab's cards, and as a file that is renamed and deleted in FileSystem.</summary>
[Trait("Area", "Dialogue")]
public sealed class OwnTalkFilesTests : IDisposable
{
    readonly TempFolder _root = new("forge-talk-files");
    string Project => Path.Combine(_root.Path, "project");

    public OwnTalkFilesTests() => Directory.CreateDirectory(Project);
    public void Dispose() => _root.Dispose();

    static OwnTalk Asks() => new()
    {
        Steps =
        [
            new TalkStep
            {
                Id = 1, Do = TalkDo.Ask, Text = "Well?", Speaker = "A voice",
                Answers = [new TalkAnswer { Text = "Yes", Steps = [new() { Id = 2, Do = TalkDo.Goto, To = 4 }] }, new TalkAnswer { Text = "No" }],
            },
            new TalkStep { Id = 3, Do = TalkDo.Set, Flag = "Told", Off = true },
            new TalkStep { Id = 4, Do = TalkDo.End },
        ],
    };

    [Fact]
    public void ItsCardsSayWhatItDoesAndWhereAStepCanGo()
    {
        var talk = Asks();
        var cards = new OwnTalkCards(talk);

        Assert.Equal([CardKind.Ask, CardKind.SetFlag, CardKind.End], cards.Cards.Select(card => card.Kind));
        Assert.Equal([1, 3, 4], cards.Cards.Select(card => card.Step));
        Assert.Equal(("A voice asks", "Well?"), (cards.Cards[0].Title, cards.Cards[0].Text));
        Assert.Equal("Told → off", cards.Cards[1].Text);
        var lanes = cards.Cards[0].Lanes;
        Assert.Equal(["Yes", "No"], lanes.Select(lane => lane.Label));
        // A way that goes elsewhere ends there; an empty one goes on below, and a step can go there too.
        Assert.Equal("4: ends", Assert.Single(lanes[0].Cards).Text);
        Assert.Equal((CardKind.Join, new TalkSlot(1, 1)), (Assert.Single(lanes[1].Cards).Kind, cards.Slots[lanes[1].Cards[0]]));
        Assert.Equal([new TalkSlot(0), new TalkSlot(1), new TalkSlot(3)], cards.Cards.Select(card => cards.Slots[card]));

        // Every place takes a step just before the card it is of.
        foreach (var (card, slot) in cards.Slots)
        {
            var made = Asks();
            var step = made.Make(TalkDo.Say);
            made.Insert(step, slot.After, slot.Lane);
            var (steps, at) = made.Where(step.Id)!.Value;
            Assert.Equal(Math.Max(card.Step, 0), at + 1 < steps.Count ? steps[at + 1].Id : 0);
        }
        Assert.Equal(["The conversation ends"], new OwnTalkCards(new OwnTalk()).Cards.Select(card => card.Title));
    }

    [Fact]
    public void ARenameAndADeleteSayWhatStillAsksForIt()
    {
        OwnTalks.Save(Project, "Lost", new OwnTalk { Steps = [new() { Id = 1, Do = TalkDo.Once, Then = [], Else = [] }] });
        OwnTalks.Save(Project, "Other", OwnTalk.New());
        OwnActors.Set(Project, "Robin", OwnActors.From, "Npc_Test");
        OwnActors.Set(Project, "Robin", OwnActors.Talk, "Lost");
        File.WriteAllText(Path.Combine(ModScripts.Path(Project), "door.ts"), "import { talks } from \"./talks.generated\";\ntalks.start('Lost');\n");
        File.WriteAllText(Path.Combine(ModScripts.Path(Project), "else.ts"), "const name = \"Lost\";\n");
        // (a log line and a flag that are only called the same)
        Blocks.Save(Project, [Blocks.NewRow("talk-ends", "Lost", null) with { Then = [Blocks.Log("Lost"), new("set-flag", Name: "Lost", Number: "1")] }]);
        Assert.Equal(["actors/Robin/actor.json", "mod/src/door.ts", "your blocks (the Blocks tab)"], OwnTalkUsers.Of(Project, "Lost"));
        Assert.Empty(OwnTalkUsers.Of(Project, "Other"));
        string blocks = File.ReadAllText(Blocks.Path(Project));
        string file = OwnTalks.File(Project, "Lost"), found = OwnTalks.File(Project, "Found");

        File.Move(file, found);
        var outcome = ModFileChanges.Moved(Project, [("mod/talks/Lost.json", "mod/talks/Found.json")], null);

        var (why, files) = Assert.Single(outcome.Problems);
        Assert.StartsWith("It is still asked for as Lost by mod/src/door.ts.", why);
        Assert.Equal(["mod/talks/Found.json"], files);
        Assert.Equal("Your blocks, actors/Robin/actor.json follow the new name.", outcome.Done[0]);
        Assert.Contains("its first time comes again", outcome.Done[1]);
        Assert.Equal("Found", OwnActors.All(Project)[0].Talk);
        var row = Assert.Single(Blocks.Read(Project).Rows);
        Assert.Equal(("Found", "Lost", "Lost"), (row.When.Arg, row.Then[0].Text, row.Then[1].Name));
        Assert.Contains("talks.onEnd(\"Found\"", File.ReadAllText(Blocks.GeneratedPath(Project)));
        string script = File.ReadAllText(OwnTalkScript.Path(Project));
        Assert.Contains("Found", script);
        Assert.DoesNotContain("Lost", script);
        // What is kept in the save follows, here and below.
        string Kept() => File.ReadAllText(Path.Combine(ModScripts.Path(Project), KeptFlags.Generated));
        Assert.Contains(OwnTalks.Key(Project, "Found"), Kept());
        Assert.DoesNotContain(OwnTalks.Key(Project, "Lost"), Kept());

        Assert.Empty(ModFileChanges.PutBack(Project, outcome.Back).Problems);
        Assert.Equal("Lost", OwnActors.All(Project)[0].Talk);
        Assert.Equal(blocks, File.ReadAllText(Blocks.Path(Project)));
        Assert.True(File.Exists(file));
        Assert.Contains("Lost", File.ReadAllText(OwnTalkScript.Path(Project)));
        Assert.Contains(OwnTalks.Key(Project, "Lost"), Kept());

        File.Delete(file);
        outcome = ModFileChanges.Deleted(Project, ["mod/talks/Lost.json"]);
        Assert.Contains("still ask for it", Assert.Single(outcome.Problems).Why);
        Assert.DoesNotContain("Lost", File.ReadAllText(OwnTalkScript.Path(Project)));
        Assert.Contains("No flag is kept in the save now.", Kept());
        // One nobody asks for goes without a word.
        File.Delete(OwnTalks.File(Project, "Other"));
        Assert.Empty(ModFileChanges.Deleted(Project, ["mod/talks/Other.json"]).Problems);
    }

    [Fact]
    public void TwoCanSwapTheirNamesAndBlocksThatCannotBeReadAreSaid()
    {
        foreach (string id in new[] { "Lost", "Found" }) OwnTalks.Save(Project, id, OwnTalk.New());
        Blocks.Save(Project, [Blocks.NewRow("talk-ends", "Lost", null) with { Then = [new("talk", Name: "Found")] }]);
        var swapped = ModFileChanges.Moved(Project, [("mod/talks/Lost.json", "mod/talks/Found.json"), ("mod/talks/Found.json", "mod/talks/Lost.json")], null);
        Assert.Equal("Your blocks follow the new names.", Assert.Single(swapped.Done));
        Assert.Empty(swapped.Problems);
        var row = Assert.Single(Blocks.Read(Project).Rows);
        Assert.Equal(("Found", "Lost"), (row.When.Arg, row.Then[0].Name));

        File.WriteAllText(Blocks.Path(Project), "{ \"format\": 999, \"rows\": [{ \"arg\": \"Lost\" }] }");
        Assert.Contains("newer Forge", Assert.Single(ModFileChanges.Moved(Project, [("mod/talks/Lost.json", "mod/talks/New.json")], null).Problems).Why);
        Assert.Empty(ModFileChanges.Moved(Project, [("mod/talks/Else.json", "mod/talks/New.json")], null).Problems);
    }

    [Fact]
    public void AFolderOfThemThatIsDeletedIsMissedByTheActorsThatHaveOne()
    {
        OwnTalks.Save(Project, "Lost", OwnTalk.New());
        OwnActors.Set(Project, "Robin", OwnActors.From, "Npc_Test");
        OwnActors.Set(Project, "Robin", OwnActors.Talk, "Lost");
        Directory.Delete(Path.Combine(ModOverlay.Path(Project), OwnTalks.Folder), true);

        Assert.Equal(["mod/talks/Lost.json"], Assert.Single(ModFileChanges.Deleted(Project, ["mod/talks/"]).Problems).Files);
    }

    [Fact]
    public void TheInspectorSaysWhatItHoldsAndWhatItLacks()
    {
        OwnTalks.Save(Project, "Lost", Asks());

        var said = ModFileSummary.Of(Project, ModFiles.Of("mod/talks/Lost.json")!, null);

        Assert.Contains("4 steps, 1 question", said.Lines[0]);
        Assert.Contains(said.Lines, line => line.StartsWith("Nobody says it yet"));
        Assert.Contains("no flag Told", Assert.Single(said.Problems));
        Assert.Contains("letters and digits", Assert.Single(ModFileSummary.Of(Project, ModFiles.Of("mod/talks/lost sword.json")!, null).Problems));

        // The script of Forge's own is written again as long as there are conversations.
        string script = OwnTalkScript.Path(Project);
        File.Delete(script);
        Assert.Contains("wrote it again", Assert.Single(ModFileChanges.Deleted(Project, ["mod/src/talks.generated.ts"]).Done));
        Assert.True(File.Exists(script));
    }
}
