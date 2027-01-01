using System.Text;
using System.Text.Json.Nodes;
using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

/// <summary>What Link holds up as somebody gives him something: never what he wears or has in his hand itself, which closes the game.</summary>
[Trait("Area", "Dialogue")]
public sealed class HandedItemsTests : IDisposable
{
    const string Mod = "local/gifts", Shield = "Weapon_Shield_Zz", Lies = "Obj_Shield_Zz", Mask = "Armor_Child_Mask_Zz", Nut = "Item_Nut_Zz", Song = "Item_Melody_Zz", Bomb = "Item_Bomb_Zz", Talk = "Zz_Talk";

    readonly TempFolder _root = new("forge-handed");

    public void Dispose() => _root.Dispose();

    static string Work(string actor) => $"Work/Actor/{actor}.engine__actor__ActorParam.gyml";

    /// <summary>The bag's row and the actors' row of one thing.</summary>
    static (string Actor, bool Turns, string Named, (string Key, object? Value)[] Bag) Thing(string actor, bool turns, string named = "", params (string, object?)[] bag) => (actor, turns, named.Length > 0 ? named : actor, bag);

    static readonly (string Actor, bool Turns, string Named, (string Key, object? Value)[] Bag)[] s_things =
    [
        Thing(Shield, false), Thing("Shop_Shield_Zz", true, "", ("ChildEquipment", Work(Shield))), Thing("TBox_Shield_Zz", true, Shield, ("ChildEquipment", Work(Shield))),
        Thing(Lies, true, Shield, ("ChildEquipment", Work(Shield)), ("AdultEquipment", Work(Shield)), ("BundleActorNum", 1)),
        Thing(Mask, false), Thing("Item_Mask_Zz", true, Mask, ("ChildEquipment", Work(Mask))),
        // (a bow in his hand, which only its name ties to what is held up)
        Thing("Weapon_Range_Zz", false), Thing("Item_Range_Zz", true, "Weapon_Range_Zz"),
        // (the page of the bag has one of its own of everything)
        Thing(Song, false), Thing("Pouch_Melody_Zz", true, Song),
        Thing(Bomb, false), Thing("Item_BombBundle_Zz", true, "", ("BundleActor", Work(Bomb)), ("BundleActorNum", 5)), Thing("Obj_Bomb_Zz", true, Bomb, ("BundleActorNum", 1)),
        Thing("Item_Seed_Zz", false), Thing("TBox_Seeds_Zz", true, "", ("BundleActor", Work("Item_Seed_Zz")), ("BundleActorNum", 5)), Thing("Obj_Seeds_Zz", true, "", ("BundleActor", Work("Item_Seed_Zz")), ("BundleActorNum", 3)), Thing("Shop_Seeds_Zz", true, "", ("BundleActor", Work("Item_Seed_Zz"))),
        Thing("Tbox_Jar_Zz", true),
        Thing(Nut, true), Thing("Weapon_Bottle_Zz", true),
    ];

    static Dictionary<string, Dictionary<string, object?>> Bag() => s_things.ToDictionary(thing => thing.Actor, thing => thing.Bag.Prepend(("__RowId", thing.Actor)).ToDictionary(pair => pair.Item1, pair => pair.Item2));

    static Dictionary<string, Dictionary<string, object?>> Actors(bool says = true) => s_things.ToDictionary(thing => thing.Actor, thing => new Dictionary<string, object?>
    {
        ["__RowId"] = thing.Actor, ["ActorName"] = thing.Named,
        ["AnimationResources"] = new List<object?> { new Dictionary<string, object?> { ["ModelProjectName"] = thing.Turns && says ? "Item_Common_Animation" : $"{thing.Actor}_Animation" } },
    });

    [Fact]
    public void EachThingHasWhatTheGameHoldsUpForIt()
    {
        var all = HandedItems.Find(Bag(), Actors());
        Assert.Equal(new HandedItem(Nut), all[Nut]);
        // The game's conversations name the thing that lies about, before a chest's and a merchant's.
        Assert.Equal(new HandedItem(Lies), all[Shield]);
        Assert.Equal(new HandedItem("Item_Mask_Zz"), all[Mask]);
        Assert.Equal(new HandedItem("Item_Range_Zz"), all["Weapon_Range_Zz"]);
        Assert.Equal(new HandedItem("Tbox_Jar_Zz"), all["Tbox_Jar_Zz"]);
        // One of it, if the game has that, and else the fewest. A merchant's pack only where there is nothing else.
        Assert.Equal(new HandedItem("Obj_Bomb_Zz"), all[Bomb]);
        Assert.Equal(new HandedItem("Obj_Seeds_Zz", 3), all["Item_Seed_Zz"]);
        Assert.Null(all[Song]);
        Assert.Null(all["Weapon_Bottle_Zz"]);
        // Nothing that is worn is ever what is held up.
        Assert.DoesNotContain(all.Values, held => held is not null && (held.Name.StartsWith("Weapon_") || held.Name.StartsWith("Armor_") || held.Name.StartsWith("Pouch_")));
        // Tables that say nothing of it change nothing.
        Assert.Empty(HandedItems.Find(Bag(), Actors(says: false)));
    }

    /// <summary>A dump with a conversation of the game's in which Link is given a mask.</summary>
    DumpFolder Dump()
    {
        string dump = SyntheticDump.Write(Path.Combine(_root.Path, "dump"));
        SyntheticTalks.Add(dump);
        Game("RSDB/PouchActorInfo.Product.110.rstbl.byml", BymlWriter.Dump(Bag().Values.Cast<object?>().ToList()));
        Game("RSDB/ActorInfo.Product.110.rstbl.byml", BymlWriter.Dump(Actors().Values.Cast<object?>().ToList()));
        Game($"Event/EventFlow/{Talk}.bfevfl", SyntheticEventFlow.Write(new EventFile(Talk, [Chart()], [])));
        Directory.CreateDirectory(Project);
        return DumpFolder.Open(dump);

        void Game(string path, byte[] data) => File.WriteAllBytes(Path.Combine(DumpFolder.Open(dump).Romfs, path), data);
    }

    static Flowchart Chart() => new(Talk, [new("Npc_EventStarter", "", "", ["EventTalk"], [], []), new("PouchActor", "", "", [], ["EventQueryIsExistInPouch"], [])],
    [
        new ActionEvent("Hello", 1, 0, "EventTalk", [new("ChoiceNumber", 0), new("MessageId", "Talk/Test:Hello")]),
        new SubFlowEvent("Gift", 2, OwnTalkFlow.GiveFlow, OwnTalkFlow.GiveByCharacter, [new("ActorName", "Item_Mask_Zz"), new("ASName", "Wait")]),
        new SwitchEvent("Has", 1, "EventQueryIsExistInPouch", [new("Actor", Mask), new("Num", 1)], [new(0, 3), new(1, 3)]),
        new ActionEvent("Bye", -1, 0, "EventTalk", [new("ChoiceNumber", 0), new("MessageId", "Talk/Test:Bye")]),
    ], [new("Talk", 0, [])]);

    string Project => Path.Combine(_root.Path, "project");

    [Fact]
    public void AConversationOfTheModsHandsOverWhatIsHeldUpAndLooksForTheThingItself()
    {
        var dump = Dump();
        OwnTalks.Save(Project, "Gift", new OwnTalk { Steps = [new() { Id = 1, Do = TalkDo.If, Item = Shield, Then = [new() { Id = 2, Do = TalkDo.Say, Text = "You have it." }], Else = [new() { Id = 3, Do = TalkDo.Give, Item = Shield }] }] });
        var mod = new ModBuild(dump, Project, Mod, current: true, [], []);
        new OwnTalkExport().Add(mod);
        var chart = EventFlowReader.Read(mod.Files.First(file => file.Path.Contains("/EventFlow/", StringComparison.Ordinal)).Data).Flowcharts.Single();
        Assert.Equal(Lies, chart.Events.OfType<SubFlowEvent>().Single(step => step.Flowchart == OwnTalkFlow.GiveFlow).Parameters.Single(value => value.Name == "ActorName").Value);
        Assert.Equal(Shield, chart.Events.OfType<SwitchEvent>().Single(step => step.Query == "EventQueryIsExistInPouch").Parameters.Single(value => value.Name == "Actor").Value);
    }

    [Fact]
    public void AChangedConversationOfTheGamesDoesTheSame()
    {
        var dump = Dump();
        var flow = new GameFlow(Talk, $"Event/EventFlow/{Talk}.bfevfl", Chart());
        string Patch(params (string Step, string Value, string Item)[] values)
        {
            var talk = new GameTalkEdit(new ConversationEdit(Talk, []), step => GameTalkExport.Plain(flow, step));
            var part = talk.Put(new TalkSpot(TalkAt.Step, "Bye"));
            part.Part!.After = ConversationThen.Before;
            part.Then!.Add(new TalkStep { Id = part.Id + 1, Do = TalkDo.Give, Item = Shield });
            foreach (var (step, value, item) in values) talk.Change(step, value, item);
            string file = Conversations.File(Project, Talk);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, talk.Write());
            var mod = ModOverlay.Collect(dump, Project, LongshotManifest.Toml, Mod);
            return string.Join("\n", mod.Files.Where(made => made.Path.StartsWith("patches/", StringComparison.Ordinal)).Select(made => Encoding.UTF8.GetString(made.Data)).Concat(mod.Warnings));
        }
        string said = Patch();
        Assert.Contains(Lies, said);
        Assert.DoesNotContain(Shield, said);
        // Another item in the game's own gift is handed over the same way, and in its question about the bag it is the thing itself.
        said = Patch(("Gift", "ActorName", "Weapon_Range_Zz"), ("Has", "Actor", Shield));
        Assert.Contains("\"Item_Range_Zz\"", said);
        Assert.DoesNotContain("Weapon_Range_Zz", said);
        Assert.Contains($"\"{Shield}\"", said);
        // What cannot be held up stays out, and is said.
        said = Patch(("Gift", "ActorName", Song), ("Has", "Actor", Song));
        Assert.Contains("never holds up", said);
        Assert.Contains($"\"{Song}\"", said);
        Assert.True(GameStepValues.Of(Chart(), 1).Single(value => value.Name == "ActorName").Handed);
        Assert.False(GameStepValues.Of(Chart(), 2).Single(value => value.Name == "Actor").Handed);
    }

    [Fact]
    public void WhatNobodyCanHandToLinkIsSaidAtItsStep()
    {
        var dump = Dump();
        foreach (var (id, from) in new[] { ("Acorn", Nut), ("SixteenLettersXY", Nut), ("SeventeenLettersX", Nut), ("Firework", Bomb) }) OwnItems.Set(Project, id, OwnItems.From, JsonValue.Create(from));
        var world = TalkWorld.Of(Project, dump) with { ItemProblem = _ => null };
        List<TalkProblem> Said(string item) => [.. OwnTalkCheck.Problems(new OwnTalk { Steps = [new() { Id = 1, Do = TalkDo.Give, Item = item }] }, world).Where(problem => !problem.Text.Contains("each time"))];
        foreach (string fine in new[] { Shield, Nut, Mask, Bomb, ":Acorn", ":SixteenLettersXY" }) Assert.DoesNotContain(Said(fine), problem => problem.Text.Contains("hand"));
        Assert.Contains(Said(Song), problem => problem is { Stops: true, Step: 1 } && problem.Text.Contains("never holds up"));
        Assert.Contains(Said("Item_Seed_Zz"), problem => !problem.Stops && problem.Text.Contains("gets 3 of them"));
        // The game reads 31 letters of a name, and its own word and the mod's are 15 of them.
        Assert.Contains(Said(":SeventeenLettersX"), problem => problem.Stops && problem.Text.Contains("16 letters at most, and it has 17"));
        Assert.Contains(Said(":Firework"), problem => problem.Stops && problem.Text.Contains("Firework is made from"));
        // To look for one in the bag is fine.
        Assert.DoesNotContain(OwnTalkCheck.Problems(new OwnTalk { Steps = [new() { Id = 1, Do = TalkDo.If, Item = Song, Then = [new() { Id = 2, Do = TalkDo.Say, Text = "You know it." }], Else = [] }] }, world), problem => problem.Stops);
    }
}
