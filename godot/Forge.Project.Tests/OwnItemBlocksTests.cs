using OcarinaForge.Import;
using Xunit;
using static OcarinaForge.Project.Tests.SyntheticItems;

namespace OcarinaForge.Project.Tests;

/// <summary>The author's own items in blocks and in conversations: where one can be named, what is said of one that cannot be, and its new name.</summary>
[Trait("Area", "Blocks")]
public sealed class OwnItemBlocksTests : IDisposable
{
    const string Moon = ":MoonDisc";

    readonly TempFolder _root = new("forge-item-blocks");
    string Project => Path.Combine(_root.Path, "project");

    public void Dispose() => _root.Dispose();

    /// <summary>A project with a dump, which says what an item can be made from.</summary>
    DumpFolder Prepare()
    {
        string dump = SyntheticDump.Write(Path.Combine(_root.Path, "dump"));
        SyntheticActors.Write(dump);
        SyntheticTalks.Add(dump);
        Write(dump);
        ManifestStore.SaveRequest(Project, new ProjectRequest { Dump = dump });
        OwnItems.Set(Project, "MoonDisc", OwnItems.From, Disc);
        return DumpFolder.Open(dump);
    }

    static BlockRow When(string kind, string arg, params BlockAction[] then) => Blocks.NewRow(kind, arg, null) with { Then = [.. then] };
    static BlockAction Say(string text) => Blocks.Log(text);
    static BlockAction Give(string item, string count = "1") => new("give-item", "", item, count);
    static BlockAction Take(string item) => new("take-item", "", item, "1");
    static BlockCondition Holds(string item) => new("item:count", item, "ge", "1");

    static List<BlockRow> Everywhere(string item) =>
    [
        When("item", item, Say("{item:file}")),
        When("saved", "", Give(item, "2"), Take(item)) with { And = [Holds(item)] },
        Blocks.NewFunction("hand") with { Inputs = [new BlockInput("which", item)], Then = [Give("{which}")] },
        When("loaded", "", new BlockAction("run", Name: "hand", Inputs: new() { ["which"] = item })),
    ];

    [Fact]
    public void OneIsNamedWhereverAnItemIs()
    {
        Prepare();
        var rows = Everywhere(Moon);
        var sync = Blocks.Save(Project, rows);
        Assert.Empty(sync.Code.Problems.SelectMany(said => said));
        Assert.Empty(sync.Code.Warnings);
        string code = File.ReadAllText(Blocks.GeneratedPath(Project));
        Assert.Contains("e.item === own(\"MoonDisc\")", code);
        Assert.Contains("held(own(\"MoonDisc\"))", code);
        Assert.Contains("hand(own(\"MoonDisc\"))", code);
        // (the rest of the code is what a rule with one of the game's items has)
        var game = Blocks.Compile(Everywhere("Item_Bomb"), [], BlockProject.Of(Project));
        Assert.Equal(game.Text.Replace("Item_Bomb", "MoonDisc"), sync.Code.Text.Replace("((got) => {\n  const e = { ...got, item: itself(got.item) };", "((e) => {").Replace("itself, ", "").Replace("own(\"MoonDisc\")", "\"MoonDisc\"").Replace(", own }", " }").Replace("own, ", ""));
        // Its words are its name, without the colon the file keeps.
        Assert.Equal("When a save is made, if how many Link holds of MoonDisc is at least 1, give Link 2 of MoonDisc, then take 1 of MoonDisc from Link",
            Blocks.Describe(rows[1]).Replace("When the game is saved", "When a save is made"));
        Assert.Equal("MoonDisc", Blocks.ItemWords(Moon));
        // Giving one of the game's was seen in a game; giving one of the author's own was not.
        Assert.Equal(RowBadge.Proven, Blocks.BadgeOf(When("map", "", Give("Item_Bomb"))));
        Assert.Equal(RowBadge.Preview, Blocks.BadgeOf(When("map", "", Give(Moon))));
    }

    [Fact]
    public void WhereNoneCanBeIsSaidInWords()
    {
        OwnItems.Set(Project, "MoonDisc", OwnItems.From, Disc);
        string Only(BlockRow row) => Assert.Single(Blocks.Save(Project, [row]).Code.Problems[0]);
        foreach (string slot in new[] { "link:sword", "link:shield", "link:tunic", "link:mask", "link:boots" })
            Assert.Contains(slot is "link:sword" or "link:shield" or "link:tunic" ? "is no sword, shield or tunic" : "only swords, shields and tunics can be made", Only(When("saved", "", Say("x")) with { And = [new(slot, "", "eq", Moon)] }));
        Assert.Contains("is no sword, shield or tunic", Only(When("equipment", Moon, Say("x"))));
        Assert.Contains("is no sword, shield or tunic", Only(When("saved", "", new BlockAction("equip", "shield", Moon, "", "give"))));
        // An actor's box is of an actor: an item with that name is not made there.
        foreach (var row in new[] { When("actor", Moon, Say("x")), When("saved", "", new BlockAction("spawn", Name: Moon, At: new BlockPlace())), When("hit", "", Say("x")) with { And = [new("hit:source", "", "eq", Moon)] } })
            Assert.Contains("MoonDisc is an item of yours, and this names an actor", Only(row));
        Assert.Contains("this names an actor", Assert.Single(Blocks.Save(Project, [], [Blocks.NewRule() with { Target = Moon }]).Code.Problems[0]));
    }

    [Fact]
    public void OneThatCannotBeMadeIsSaidAndItsRuleIsLeftOut()
    {
        Prepare();
        OwnItems.Set(Project, "Brew", OwnItems.From, Bottle);
        foreach (var (item, why) in new[] { (":Gone", "your project has no item Gone"), (":Brew", "bottle") })
        {
            var sync = Blocks.Save(Project, Everywhere(item));
            Assert.All(sync.Code.Problems, said => Assert.Contains(why, said[0]));
            Assert.DoesNotContain("own(", sync.Code.Text);
            var warnings = new List<string>();
            Blocks.ExportWarnings(Project, warnings);
            Assert.Equal(4, warnings.Count(line => line.StartsWith("Blocks: ", StringComparison.Ordinal) && line.Contains("is left out. ") && line.Contains(why)));
        }
    }

    [Fact]
    public void ANewNameIsTakenInItemBoxesAndNoOthers()
    {
        OwnItems.Set(Project, "MoonDisc", OwnItems.From, Disc);
        Blocks.Save(Project, [.. Everywhere(Moon), When("map", "", Say(Moon), Give("Item_Bomb"), Give(":StarDisc")) with { And = [new("flag", Moon, "true", "")] }]);
        Assert.True(Blocks.NamesOwn(Project, "MoonDisc"));
        Assert.Contains(OwnItemUsers.Of(Project, "MoonDisc"), user => user.Contains("Blocks") || user.Contains("block"));
        // (its folder has the new name by then)
        OwnItems.Set(Project, "SunDisc", OwnItems.From, Disc);
        Assert.NotNull(Blocks.RenameOwn(Project, "MoonDisc", "SunDisc"));
        var kept = Blocks.Read(Project).Rows;
        Assert.Equal(Blocks.Serialize(Everywhere(":SunDisc")), Blocks.Serialize([.. kept.Take(4)]));
        Assert.Equal((Moon, "Item_Bomb", ":StarDisc", Moon), (kept[4].Then[0].Text, kept[4].Then[1].Name, kept[4].Then[2].Name, kept[4].And[0].Arg));
        Assert.False(Blocks.NamesOwn(Project, "MoonDisc"));

        // An actor and an item had one name, which a mod cannot have: the new name of the item is the item's alone.
        OwnActors.Set(Project, "Twin", OwnActors.From, "Enemy_Wolfos");
        OwnItems.Set(Project, "Other", OwnItems.From, Disc);
        Blocks.Save(Project, [When("actor", ":Twin", Give(":Twin"))]);
        Assert.NotNull(Blocks.RenameOwn(Project, "Twin", "Other"));
        var both = Assert.Single(Blocks.Read(Project).Rows);
        Assert.Equal((":Twin", ":Other"), (both.When.Arg, both.Then[0].Name));
    }

    [Fact]
    public void ANewNameInFileSystemIsFollowedByRulesAndConversationsAndADeletedOneIsSaid()
    {
        OwnItems.Set(Project, "MoonDisc", OwnItems.From, Disc);
        Blocks.Save(Project, [When("saved", "", Give(Moon))]);
        OwnTalks.Save(Project, "Wren", new OwnTalk { Steps = [new() { Id = 1, Do = TalkDo.Give, Item = Moon }] });
        Directory.Move(Path.Combine(Project, OwnItems.Folder, "MoonDisc"), Path.Combine(Project, OwnItems.Folder, "SunDisc"));
        var moved = ModFileChanges.Moved(Project, [($"{OwnItems.Folder}/MoonDisc/", $"{OwnItems.Folder}/SunDisc/")], null);
        Assert.Contains(moved.Done, line => line.Contains("Wren") && line.Contains("your blocks") && line.Contains("follow the new name"));
        Assert.Equal(":SunDisc", Blocks.Read(Project).Rows[0].Then[0].Name);
        Assert.Contains("own(\"SunDisc\")", File.ReadAllText(Blocks.GeneratedPath(Project)));
        Assert.Equal(":SunDisc", OwnTalks.All(Project).Single().Talk.Steps[0].Item);

        Directory.Delete(Path.Combine(Project, OwnItems.Folder, "SunDisc"), recursive: true);
        var gone = ModFileChanges.Deleted(Project, [$"{OwnItems.Folder}/SunDisc/"]);
        Assert.Contains(gone.Problems, problem => problem.Why.Contains("Wren") && problem.Why.Contains("a rule in Blocks") && problem.Why.Contains("choose another item"));
    }

    [Fact]
    public void AConversationSaysWhyOneCannotBeGivenAndGivesOneThatCan()
    {
        var dump = Prepare();
        List<TalkProblem> Problems(string item) => [.. OwnTalkCheck.Problems(new OwnTalk { Steps = [new() { Id = 1, Do = TalkDo.Give, Item = item }] }, TalkWorld.Of(Project, dump)).Where(problem => problem.Stops)];
        Assert.Empty(Problems(Moon));
        Assert.Equal(ItemChoices.Problem(dump, Project, ":Gone"), Assert.Single(Problems(":Gone")).Text);
        OwnItems.Set(Project, "Board", OwnItems.From, Shield);
        Assert.Equal(ItemChoices.Problem(dump, Project, ":Board"), Assert.Single(Problems(":Board")).Text);
        var card = new OwnTalkCards(new OwnTalk { Steps = [new() { Id = 1, Do = TalkDo.Give, Item = Moon }] }).Cards[0];
        Assert.Equal("MoonDisc", card.Text);
    }

    [LongshotFact]
    public void ARuleHearsHoldsGivesAndTakesOneInLongshotsFakeGame()
    {
        OwnItems.Set(Project, "MoonDisc", OwnItems.From, "Item_Boomerang");
        string named = OwnItems.GameName("local/test", OwnItems.Read(Project, "MoonDisc"));
        string copy = OwnItemDrops.PickupName(Project, "local/test", "MoonDisc");
        Blocks.Save(Project,
        [
            When("item", Moon, Say("got {item:got}")), When("flag", "Look", Say("has it")) with { And = [Holds(Moon)] }, When("flag", "Look", Say("has none")) with { And = [new("item:count", Moon, "lt", "1")] },
            When("flag", "Give", Give(Moon)), When("flag", "Take", Take(Moon)),
        ]);
        var check = ScriptCheck.Run(LongshotFactAttribute.Program(), Project, "local/test");
        Assert.True(check.Ran && check.Ok, string.Join("; ", check.Problems.Select(item => $"{item.File}:{item.Line} {item.Text}")));
        FakeGame.Run(LongshotFactAttribute.Program(), Project, $$"""
            import * as items from "longshot/items";
            const disc = "{{named}}";
            let n = 0;
            const turn = async (game, name) => {
              const from = game.logs.length;
              game.setFlag(name, ++n); await game.frames(200);
              return game.logs.slice(from).map((l) => l.text).join("; ");
            };
            export default {
              "the mod's own item is heard, held, given and taken": { fake: true, run: async (game, assert) => {
                game.enterMap("test-field").setPlayer({ position: { x: 0, y: 0, z: 0 }, life: 12, maxLife: 12 });
                for (const flag of ["Look", "Give", "Take"]) game.setFlag(flag, 0, { kind: "int" });
                await game.frames(5);
                assert.equal(await turn(game, "Look"), "has none");
                assert.equal(await turn(game, "Give"), "got 1");
                assert.deepEqual(game.pickUpWindows.map((w) => w.item), [disc]);
                assert.equal(items.held(disc), 1);
                assert.equal(await turn(game, "Look"), "has it");
                await turn(game, "Take");
                assert.equal(await turn(game, "Look"), "has none");
                const from = game.logs.length;
                await game.give(disc, 2);
                await game.frames(5);
                assert.equal(game.logs.slice(from).map((l) => l.text).join("; "), "got 2");
                // What lies on the ground, is for sale or is held up has a name of its own, and gives the item all the same.
                const more = game.logs.length;
                await game.give("{{copy}}", 1);
                await game.give("{{copy.Replace(GroundPickups.Word("local/test"), "M00000000")}}", 1);
                await game.frames(5);
                assert.equal(game.logs.slice(more).map((l) => l.text).join("; "), "got 1");
              } },
            };
            """, """
            import { item } from "longshot/content";
            item({ id: "MoonDisc", from: "Item_Boomerang", name: "Moon Disc", slot: { with: "Item_Boomerang" } });

            """);
    }
}
