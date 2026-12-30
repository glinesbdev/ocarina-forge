using System.Buffers.Binary;
using System.Text;
using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

/// <summary>
/// The blocks of sounds that come from somewhere, of a flag's number made more or less, and of the use of an item of the author's
/// own: what the cards say, the code, the files the mod gets, and what it all does in Longshot's fake game.
/// </summary>
[Trait("Area", "Blocks")]
public sealed class SoundBlocksTests : IDisposable
{
    readonly TempFolder _root = new("forge-sound-blocks");
    string Project => Path.Combine(_root.Path, "project");

    public SoundBlocksTests() => Directory.CreateDirectory(Project);
    public void Dispose() => _root.Dispose();

    static BlockRow When(string kind, string arg, params BlockAction[] then) => Blocks.NewRow(kind, arg, null) with { Then = [.. then] };
    static BlockAction Say(string text) => Blocks.Log(text);
    static BlockAction Play(string file, string? from = null, string actor = "", string? within = null, string op = "") => new("sound", actor, file, "", op, Which: from, Within: within);
    static BlockAction Add(string flag, string number = "1", string op = "add") => new("set-flag", Name: flag, Number: number, Op: op);
    static string Code(params BlockRow[] rows)
    {
        var code = Blocks.Compile(rows);
        Assert.Empty(code.Problems.SelectMany(said => said));
        return code.Whole();
    }
    static string Only(BlockRow row) => Assert.Single(Blocks.ProblemsOf(row));

    /// <summary>The first and the last page of an .ogg file of so many seconds, with nothing between them.</summary>
    static byte[] Ogg(double seconds)
    {
        byte[] Page(long samples, byte[] body)
        {
            var page = new byte[28 + body.Length];
            Encoding.ASCII.GetBytes("OggS").CopyTo(page, 0);
            BinaryPrimitives.WriteInt64LittleEndian(page.AsSpan(6), samples);
            page[26] = 1;
            page[27] = (byte)body.Length;
            body.CopyTo(page, 28);
            return page;
        }
        var head = new byte[30];
        Encoding.ASCII.GetBytes("\u0001vorbis").CopyTo(head, 0);
        head[11] = 1;
        BinaryPrimitives.WriteInt32LittleEndian(head.AsSpan(12), 44100);
        return [.. Page(0, head), .. Page((long)(seconds * 44100), new byte[40])];
    }

    void Put(string path, byte[] data)
    {
        string file = Path.Combine(Project, path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllBytes(file, data);
    }

    [Fact]
    public void ASoundThatIsHeardEverywhereIsAsItWas()
    {
        string old = Code(When("map", "", Play("sounds/chime.ogg"), Play("sounds/chime.ogg", op: "loop")), When("saved", "", new BlockAction("sound", Name: "sounds/chime.ogg", Op: "stop")));
        Assert.Contains("playSound(\"sounds/chime.ogg\", 100, false);", old);
        Assert.Contains("playSound(\"sounds/chime.ogg\", 100, true);", old);
        Assert.Contains("function playSound(file: string, percent: number, loop: boolean) {", old);
        Assert.Contains("voices.push({ file, loop, voice: audio.play(sound, { volume: Math.min(Math.max(percent, 0), 200) / 100, loop }) });", old);
        Assert.DoesNotContain("actors", old);
        // One of the project's, which is not long, is the same but for the place its file has in the mod.
        string Bare(string code) => string.Join('\n', code.Split('\n').Where(line => !line.StartsWith("//", StringComparison.Ordinal)));
        Assert.Equal(Bare(old).Replace("sounds/chime.ogg", "sounds/maps/sounds/chime.ogg"),
            Bare(Code(When("map", "", Play("res://sounds/chime.ogg"), Play("res://sounds/chime.ogg", op: "loop")), When("saved", "", new BlockAction("sound", Name: "res://sounds/chime.ogg", Op: "stop")))));
        Assert.Contains("playSound(\"sounds/maps/sounds/horn.wav\"", Code(When("map", "", Play("res://sounds/horn.mp3"))));
        // What the export puts in the mod as it is, keeps the path it had.
        Assert.Equal("sounds/chime.ogg", Blocks.SoundBox("res://mod/sounds/chime.ogg"));
        foreach (string other in new[] { "res://sounds/chime.ogg", "res://mod/music/BGM_Shop.ogg", "res://mod/sounds/chime.mp3" }) Assert.Equal(other, Blocks.SoundBox(other));
    }

    [Fact]
    public void ASoundComesFromAnActorOrAPlace()
    {
        Assert.Contains("playSound(\"a.ogg\", 100, false, 50, () => actorsByKey(e.key, \"\"));", Code(When("died", "", Play("a.ogg", "event"))));
        Assert.Contains("playSound(\"a.ogg\", 100, false, 20, () => actorsByKey(e.ownerKey ?? e.sourceKey, \"Enemy_Octorok\"));", Code(When("link-hit", "", Play("a.ogg", "dealer", "Enemy_Octorok", "20"))));
        string near = Code(When("saved", "", Play("a.ogg", "nearest", ":Bell", op: "loop"), Play("a.ogg", "link")));
        Assert.Contains("playSound(\"a.ogg\", 100, true, 50, () => actorsNear(own(\"Bell\"), 1000, true));", near);
        Assert.Contains("playSound(\"a.ogg\", 100, false, 50);", near);
        Assert.Contains("type Actors = ", near);
        // (only the place where he stands takes nothing of the actors)
        string link = Code(When("saved", "", Play("a.ogg", "link")));
        Assert.DoesNotContain("actors", link);
        Assert.Equal(["actors.read", "audio", "state.read"], ModScripts.Detect(near).Where(name => name is not "saves.read"));
        // A sound that is stopped is stopped wherever it is, so it has no place.
        Assert.Contains("stopSound(\"a.ogg\");", Code(When("saved", "", Play("a.ogg", "link", op: "stop"))));

        Assert.Contains("comes with another trigger", Only(When("saved", "", Play("a.ogg", "event"))));
        Assert.Contains("Choose where", Only(When("saved", "", Play("a.ogg", "every"))));
        Assert.Contains("Name the actor", Only(When("saved", "", Play("a.ogg", "nearest"))));
        Assert.Contains("from 1 to 1000", Only(When("saved", "", Play("a.ogg", "link", within: "0"))));
        Assert.Contains("play a.ogg from the Enemy_Octorok nearest Link", Blocks.Describe(When("saved", "", Play("a.ogg", "nearest", "Enemy_Octorok"))));
        Assert.Contains("play sounds/a.mp3 where Link is", Blocks.Describe(When("saved", "", Play("res://sounds/a.mp3", "link"))));
        Assert.Equal(["", "event", "dealer", "nearest", "link"], SoundBlocks.PlacesFor("hit"));
        Assert.Equal(["", "nearest", "link"], SoundBlocks.PlacesFor("map"));
        // The words of the actors are those of a change of an actor.
        Assert.All(SoundBlocks.Places.Where(place => place.Id is not ("" or "link")), place => Assert.EndsWith(Blocks.ActorTargets.First(target => target.Id == place.Id).Words[4..], place.Words));
    }

    [Fact]
    public void AFunctionTakesASoundAndAnActor()
    {
        var play = Blocks.NewFunction("cry") with { Inputs = [new("what", "res://sounds/a.mp3"), new("who", ""), new("far", "30")], Then = [Play("{what}", "nearest", "{who}", "{far}")] };
        string code = Code(play, When("saved", "", new BlockAction("run", Name: "cry", Inputs: new() { ["what"] = "res://sounds/b.wav", ["who"] = "Enemy_Octorok" })));
        Assert.Contains("playSound(what, 100, false, far, () => actorsNear(who, 1000, true));", code);
        Assert.Contains("cry(\"sounds/maps/sounds/b.wav\", \"Enemy_Octorok\", 30);", code);
        Assert.Contains(Blocks.UsesOf(play, "what", [play]), use => use.Kind == "sound");
        Assert.Contains(Blocks.UsesOf(play, "who", [play]), use => use.Kind == "actor");
        Assert.True(Blocks.UsesOf(play, "far", [play])[0].Number);
        // A new name of an actor or a sound of a map is taken there too.
        var file = Blocks.NewFunction("ring") with { Inputs = [new("which", "Bell")], Then = [new BlockAction("map-sound", Name: "{which}")] };
        Assert.Contains("sounds.play(which);", Code(file, When("saved", "", new BlockAction("run", Name: "ring", Inputs: new() { ["which"] = "Bell" }))));
    }

    [Fact]
    public void TheExportHasTheSoundsRulesPlay()
    {
        Put("sounds/long.ogg", Ogg(24));
        Put("sounds/short.ogg", Ogg(19));
        Put("sounds/there.ogg", Ogg(1));
        Put("mod/sounds/mine.ogg", Ogg(60));
        PlacedSounds.Put(Project, "res://maps/a/Test.tscn", [new("Bell", "test-field", 0, 0, 0, "res://sounds/there.ogg", 1, 1, 2, 20, false, false, 1)]);
        var function = Blocks.NewFunction("play it") with { Inputs = [new("what", "res://sounds/short.ogg")], Then = [Play("{what}")] };
        var sync = Blocks.Save(Project, [When("saved", "", Play("res://sounds/long.ogg"), Play("res://sounds/there.ogg"), Play("sounds/mine.ogg"), Play("res://sounds/gone.wav")), function,
            When("loaded", "", new BlockAction("run", Name: "play it", Inputs: []))]);
        Assert.Empty(sync.Code.Problems.SelectMany(said => said));
        Assert.Equal(["res://sounds/gone.wav", "res://sounds/long.ogg", "res://sounds/short.ogg", "res://sounds/there.ogg"], Blocks.SoundsOf(Project));
        // Only the long one is read as it plays, and one in the mod's own folder is as it always was.
        Assert.Contains("const streamed = [\"sounds/maps/sounds/long.ogg\"];", sync.Code.Whole());

        var mod = new ModBuild(null!, Project, "local/test", true, [], []) { Name = "test", Manifest = new() };
        var part = ModParts.All([]).Single(one => one.GetType().Name == "BlockSoundsPart");
        Assert.True(part.Any(Project));
        part.Add(mod);
        // (what is in a map is put in with the map's)
        Assert.Equal(["sounds/maps/sounds/long.ogg", "sounds/maps/sounds/short.ogg"], mod.Files.Select(file => file.Path));
        Assert.Contains("res://sounds/gone.wav: not heard when a rule plays it: the file is not there.", Assert.Single(mod.Warnings));
    }

    [Fact]
    public void ASoundOfAMapIsPlayedStoppedAndAskedFor()
    {
        string code = Code(When("saved", "", new BlockAction("map-sound", Name: "Bell"), new BlockAction("map-sound", Name: "Old bell", Op: "stop")) with { And = [new("map-sound", "Bell", "false", "")] },
            When("loaded", "", Say("on")) with { And = [new("map-sound", "Bell", "true", "")] }, When("map", "", Play("a.ogg")));
        Assert.Contains("if (!sounds.isPlaying(\"Bell\")) {", code);
        Assert.Contains("if (sounds.isPlaying(\"Bell\")) {", code);
        Assert.Contains("sounds.play(\"Bell\");", code);
        Assert.Contains("sounds.stop(\"Old bell\");", code);
        Assert.Contains($"import {{ sounds }} from \"./{PlacedSounds.Generated}\";", code);
        Assert.Contains("Name the sound", Only(When("saved", "", new BlockAction("map-sound"))));
        var row = When("saved", "", new BlockAction("map-sound", Name: "Bell")) with { And = [Blocks.NewTest("map-sound") with { Arg = "Bell" }] };
        Assert.Contains("if the sound Bell of the map is playing, play the sound Bell of the map", Blocks.Describe(row));
        // The script it is in is made with the rules, so that the mod can start.
        Blocks.Save(Project, [row]);
        Assert.True(File.Exists(Path.Combine(ModScripts.Path(Project), PlacedSounds.Generated)));
    }

    [Fact]
    public void AnActorMakesASoundOfItsOwn()
    {
        string code = Code(When("hit", "Npc_Saria", new BlockAction("actor-sound", Name: "Surprise", Which: "event")), When("saved", "", new BlockAction("actor-sound", "Npc_Saria", "Happy", Which: "nearest")));
        Assert.Contains("actorSound(\"Surprise\", () => actorsByKey(e.key, \"\"));", code);
        Assert.Contains("actorSound(\"Happy\", () => actorsNear(\"Npc_Saria\", 1000, true));", code);
        Assert.Contains("actors.sound", ModScripts.Detect(code));
        Assert.DoesNotContain("actors.sound", ModScripts.Detect(Code(When("saved", "", Play("a.ogg", "nearest", "Npc_Saria")))));
        Assert.Contains("Choose the sound", Only(When("saved", "", new BlockAction("actor-sound", "Npc_Saria", Which: "nearest"))));
        Assert.Contains("comes with another trigger", Only(When("saved", "", new BlockAction("actor-sound", "Npc_Saria", "Happy", Which: "link"))));
        Assert.Contains("have the Npc_Saria nearest Link make the sound Happy", Blocks.Describe(When("saved", "", new BlockAction("actor-sound", "Npc_Saria", "Happy", Which: "nearest"))));
        Assert.Equal(["event", "nearest"], new[] { "died", "saved" }.Select(kind => Blocks.NewAction("actor-sound", kind).Which));
    }

    [Fact]
    public void TheSoundsOfAnActorAreThoseOfItsSet()
    {
        string dump = SyntheticDump.Write(Path.Combine(_root.Path, "dump"));
        SyntheticActorSounds.Add(dump);
        SyntheticMusic.Put(dump, "SLink2/slink2.Product.110.bslnk", CutsceneTimelineTests.SoundLinks((SyntheticActorSounds.Wolf, ["Voice_Howl=SE_Howl", "BiteLong=SE_Bite"]), (SyntheticActorSounds.Girl, ["Laugh=SE_Laugh"])));
        SyntheticMusic.Put(dump, StreamFile.PathOf("SE_Howl"), [1]);
        var game = DumpFolder.Open(dump);
        IReadOnlyList<ActorKey> Of(string actor) => SoundBlocks.KeysOf(game, Project, actor);
        Assert.Equal([new("BiteLong", "Bite Long", ""), new("Voice_Howl", "Voice Howl", "SE_Howl")], Of(SyntheticActorSounds.Wolf));
        Assert.Equal(Of(SyntheticActorSounds.Wolf), Of(SyntheticActorSounds.Pale));
        Assert.Empty(Of(SyntheticActorSounds.Cub));
        Assert.Empty(Of("Npc_Gone"));
        // One of the author's own has those of the actor it is made from, or of the one it is said to sound like.
        OwnActors.Set(Project, "Guide", OwnActors.From, SyntheticActorSounds.Girl);
        Assert.Equal(["Laugh"], Of(":Guide").Select(key => key.Key));
        OwnActors.Set(Project, "Guide", ActorSounds.Key, SyntheticActorSounds.Pale);
        Assert.Equal(["BiteLong", "Voice_Howl"], Of(":Guide").Select(key => key.Key));
        Assert.Empty(Of(":Nobody"));
    }

    [Fact]
    public void RulesFollowASoundsNewName()
    {
        BlockRow[] rows = [When("map", "", Play("res://sounds/bell.ogg", "link"), Play("sounds/chime.ogg"), Play("res://sounds/other.ogg"))];
        Blocks.Save(Project, rows, []);
        var said = ModFileChanges.Moved(Project, [("sounds/bell.ogg", "sounds/tower/bell.ogg"), ("mod/sounds/chime.ogg", "sounds/chime.ogg")], null);
        Assert.Equal(["The rules in Blocks that play them follow their new names."], said.Done);
        Assert.Equal(["res://sounds/tower/bell.ogg", "res://sounds/chime.ogg", "res://sounds/other.ogg"], Blocks.Read(Project).Rows[0].Then.Select(action => action.Name));
        Assert.Contains("sounds/maps/sounds/tower/bell.ogg", File.ReadAllText(Path.Combine(ModScripts.Path(Project), "blocks-main.generated.ts")));
        Assert.Empty(ModFileChanges.Moved(Project, [("sounds/none.ogg", "sounds/nothing.ogg")], null).Done);
    }

    [Fact]
    public void AFlagIsAddedToAndTakenFrom()
    {
        string set = Code(When("died", "", new BlockAction("set-flag", Name: "Count", Number: "3")) with { And = [new("flag", "Count", "lt", "3")] });
        Assert.DoesNotContain("flagWrites", set);
        string code = Code(When("died", "", Add("Count"), Add("Count", "2", "sub"), new BlockAction("set-flag", Name: "Count", Number: "3")) with { And = [new("flag", "Count", "lt", "3")] });
        Assert.Contains("addToFlag(\"Count\", 1);", code);
        Assert.Contains("addToFlag(\"Count\", -2);", code);
        Assert.Contains("else flagWrites[flag] = [state().frame, value];", code);
        Assert.Contains("? flagNow(flag) : 0", code);
        Assert.Contains("whole number of 1 or more", Only(When("saved", "", Add("Count", "0"))));
        Assert.Contains("whole number of 1 or more", Only(When("saved", "", Add("Count", "1.5"))));
        Assert.Contains("Choose how the flag changes", Only(When("saved", "", Add("Count", "1", "times"))));
        var value = BlockValues.Of("flag")!;
        Assert.Equal(Add("Count", "2", "sub"), BlockValues.Change("flag", "Count", "sub", "2"));
        Assert.Equal(["add", "sub"], new[] { Add("Count"), Add("Count", "1", "sub") }.Select(BlockValues.OpOf));
        Assert.Equal(["increase by", "decrease by"], new[] { "add", "sub" }.Select(op => BlockValues.ChangeWords(value, op)));
        Assert.Contains("increase Count by 1", Blocks.Describe(When("saved", "", Add("Count"))));
        Assert.Equal(BlockStatus.Preview, Blocks.StatusOf(Add("Count"))!.Value.Status);
        // What it is above another rule for the same thing is said there, as of one that is set.
        Assert.Contains("Count", Assert.Single(Blocks.OrderNotes([When("died", "", Add("Count")), When("died", "", Say("three")) with { And = [new("flag", "Count", "eq", "3")] }], 1)));
    }

    [Fact]
    public void OnlyAnItemOfTheirOwnThatDoesSomethingIsWaitedFor()
    {
        OwnItems.Set(Project, "Horn", OwnItems.From, "Item_Boomerang");
        OwnItems.Set(Project, "Plain", OwnItems.From, "Item_Boomerang");
        OwnItems.Set(Project, "Horn", OwnItemUse.Key, OwnItemUse.Yours);
        string Said(string item) => string.Join(" | ", Blocks.Save(Project, [When("item-used", item, Say("{item:file}"))]).Code.Problems[0]);
        Assert.Equal("", Said(":Horn"));
        Assert.Equal("", Said(""));
        Assert.Contains("nothing is chosen for when Link uses Plain", Said(":Plain"));
        Assert.Contains("no item Gone", Said(":Gone"));
        Assert.Contains("an item of your own", Said("Item_Bomb"));
        string code = Blocks.Save(Project, [When("item-used", ":Horn", Say("{item:name} {item:file}"))]).Code.Whole();
        Assert.Contains("whenUsed(own(\"Horn\"), (e) => {", code);
        Assert.Contains("[\"Horn\", own(\"Horn\")]", code);
        Assert.DoesNotContain("Plain", code);
        Assert.Contains("nameOf(\"item\", e.item)", code);
        Assert.True(File.Exists(Path.Combine(ModScripts.Path(Project), OwnItemEvents.Generated)));
        // Another name of the item is taken by the rule.
        OwnItems.Set(Project, "Flute", OwnItems.From, "Item_Boomerang");
        Assert.NotNull(Blocks.RenameOwn(Project, "Horn", "Flute"));
        Assert.Equal(":Flute", Blocks.Read(Project).Rows[0].When.Arg);
    }

    [Fact]
    public void AnItemWithANumberOfItsOwnIsCounted()
    {
        OwnItems.Set(Project, "Charm", OwnItems.From, "Item_Boomerang");
        OwnItems.Set(Project, "Charm", OwnItemUse.Key, OwnItemUse.Yours);
        var full = When("saved", "", Say("{item:Charm:count} of {item:Charm:total}")) with { And = [new("item:total", ":Charm", "eq", "12"), new("item:count", ":Charm", "lt", "12")] };
        OwnItems.Set(Project, "Charm", OwnItemUse.UsesUpKey, false);
        Assert.Contains("nothing limits how many", string.Join(" ", Blocks.Save(Project, [full]).Code.Problems[0]));
        OwnItems.Set(Project, "Charm", OwnItemUse.UsesUpKey, true);
        OwnItems.Set(Project, "Charm", OwnItemUse.MostKey, 12);
        var code = Blocks.Save(Project, [full]).Code;
        Assert.Empty(code.Problems[0]);
        Assert.Contains("  Charm: 12,", code.Whole());
        Assert.Contains("held(own(\"Charm\"))", code.Whole());
    }

    /// <summary>The lists that name every kind of block, one beside the other: a new block is in all of them.</summary>
    [Fact]
    public void EveryListHasTheNewBlocks()
    {
        var kinds = Blocks.ActionKinds.Select(item => item.Kind).ToList();
        Assert.Equal(kinds.Count, kinds.Distinct().Count());
        // Every action can be chosen, by itself or as a change of a value, and says what it does and how far it was seen.
        foreach (var (kind, _, block) in Blocks.ActionKinds)
        {
            var action = Blocks.NewAction(kind, "hit");
            Assert.NotNull(Blocks.StatusOf(action));
            Assert.Contains(Blocks.ActionChoices, choice => choice.Kind == kind || choice.Kind == "change" && BlockValues.ValueOf(action) is not null);
            Assert.NotEqual(kind, Blocks.Describe(When("hit", "", action)).Split(", ")[^1]);
            Assert.Contains(block, Blocks.Actions);
        }
        // What any of them asks of Longshot is one the mod can be given.
        Assert.All(Blocks.Triggers.Concat(Blocks.Conditions).Concat(Blocks.Actions).SelectMany(block => block.Permission.Split(", ")).Select(name => name.Split(' ')[0]).Where(name => name is not ("none" or "" or "content.patch")),
            name => Assert.Contains(ModScripts.Catalog, known => known.Name == name));
        // A value with a name of its own has words for the name in a function's input.
        foreach (var (subject, kind) in new[] { ("flag", "flag"), ("quest", "quest"), ("screen", "screen"), ("hud", "hud"), ("map-sound", "map-sound"), ("world", "world") })
        {
            var function = Blocks.NewFunction("f") with { Inputs = [new("x", "")], And = [Blocks.NewTest(subject) with { Arg = "{x}" }], Then = [Say("x")] };
            Assert.Contains(Blocks.UsesOf(function, "x", [function]), use => use.Kind == kind);
        }
        // What the panel's own lists offer, box by box: a kind that one of them leaves out has no list there.
        string panel = string.Concat(Directory.EnumerateFiles(Path.Combine(Repo(), "godot/template/addons/ocarina_forge"), "BlocksPanel*.cs").Select(File.ReadAllText));
        foreach (string kind in new[] { "sound", "map-sound", "screen", "hud", "area" }) Assert.True(panel.Split($"\"{kind}\" => ").Length > 2, kind);
        foreach (string kind in Blocks.ListKinds.Select(item => item.Kind)) Assert.Contains($"\"{kind}\"", panel);
    }

    static string Repo()
    {
        var at = new DirectoryInfo(AppContext.BaseDirectory);
        while (at is not null && !File.Exists(Path.Combine(at.FullName, "AGENTS.md"))) at = at.Parent;
        return at!.FullName;
    }

    void Checked()
    {
        var check = ScriptCheck.Run(LongshotFactAttribute.Program(), Project, "local/test");
        Assert.True(check.Ran && check.Ok, string.Join("; ", check.Problems.Select(item => $"{item.File}:{item.Line} {item.Text}")));
    }

    [LongshotFact]
    public void TheyDoWhatTheySayInLongshotsFakeGame()
    {
        ProjectFlags.Put(Project, new ProjectFlag("Saved", Number: true, Kept: true));
        PlacedSounds.Put(Project, "res://maps/a/Test.tscn", [new("Bell", "test-field", 3, 1, -2, "res://sounds/there.wav", 1, 1, 2, 20, true, false, 1)]);
        BlockAction Run(string name) => new("map-sound", Name: "Bell", Op: name);
        Blocks.Save(Project,
        [
            // Two rules for each defeat, and a third that asks what they came to.
            When("died", "", Add("Count"), Add("Saved")),
            When("died", "Enemy_B", Add("Count")),
            When("died", "Enemy_C", Add("Count", "2", "sub"), Say("now {flag:Count}")),
            When("died", "Enemy_A", Play("res://sounds/cry.wav", "event", within: "20")),
            When("flag", "Go", Play("res://sounds/hum.wav", "nearest", "Enemy_N", op: "loop")) with { If = new("eq", "1") },
            When("flag", "Go", Play("a.wav", "link", within: "1")) with { If = new("eq", "2") },
            When("flag", "Go", Run("")) with { If = new("eq", "3"), And = [new("map-sound", "Bell", "false", "")] },
            When("flag", "Go", Run("stop")) with { If = new("eq", "4"), And = [new("map-sound", "Bell", "true", "")] },
            When("flag", "Go", new BlockAction("actor-sound", "Enemy_N", "Cry", Which: "nearest")) with { If = new("eq", "5") },
            When("flag", "Go", new BlockAction("actor-sound", "Enemy_N", "Nothing", Which: "nearest")) with { If = new("eq", "6") },
            When("flag", "Go", Play("a.wav")) with { If = new("eq", "7") },
            // Two rules in one frame.
            When("flag", "Go", Run("stop")) with { If = new("eq", "8") },
            When("flag", "Go", Run("")) with { If = new("eq", "8"), And = [new("map-sound", "Bell", "false", "")] },
            When("flag", "Go", Play("a.wav", op: "stop")) with { If = new("eq", "9") },
            When("flag", "Go", Play("a.wav", op: "loop")) with { If = new("eq", "9") },
            When("flag", "Go", Play("a.wav", op: "loop")) with { If = new("eq", "10") },
            When("flag", "Go", Play("a.wav", op: "stop")) with { If = new("eq", "10") },
            When("flag", "Go", Add("Count", "10", ""), Add("Saved", "10", "")) with { If = new("eq", "11") },
            When("flag", "Go", Add("Count"), Add("Saved")) with { If = new("eq", "11") },
            When("flag", "Go", Add("Count", "20", ""), Add("Saved", "20", "")) with { If = new("eq", "12") },
            When("flag", "Go", Say("then {flag:Count} {flag:Saved}")) with { If = new("eq", "12") },
        ]);
        Assert.Empty(Blocks.Read(Project).Rows.SelectMany(Blocks.ProblemsOf));
        Checked();
        FakeGame.Run(LongshotFactAttribute.Program(), Project, """
            const begin = async (game) => {
              for (const flag of ["Go", "Count", "Saved"]) game.setFlag(flag, 0, { kind: "int" });
              game.enterMap("test-field").setPlayer({ position: { x: 0, y: 0, z: 0 }, life: 12, maxLife: 12 });
              await game.frames(5);
            };
            const enemy = (game, file, x = 1) => game.setActor(file, { file, type: file, position: { x, y: 0, z: 0 }, life: 4, maxLife: 4 });
            const go = async (game, value, frames = 4) => { game.setFlag("Go", value); await game.frames(frames); };
            const texts = (game) => game.logs.map((l) => l.text).join("\n");
            export default {
              "two in one frame both count": { fake: true, run: async (game, assert) => {
                await begin(game);
                for (const file of ["Enemy_B", "Enemy_D", "Enemy_E"]) enemy(game, file);
                await game.frames(3);
                for (const file of ["Enemy_B", "Enemy_D", "Enemy_E"]) game.setActor(file, { life: 0 });
                await game.frames(4);
                // (one for each, and another for the first)
                assert.equal(game.flag("Count"), 4, texts(game));
                assert.equal(game.flag("Saved"), 3);
                enemy(game, "Enemy_C");
                await game.frames(3);
                game.setActor("Enemy_C", { life: 0 });
                await game.frames(4);
                assert.equal(game.flag("Count"), 3);
                assert.ok(texts(game).includes("now 3"), texts(game));
              } },
              "a flag set and increased in one frame goes on from what was set": { fake: true, run: async (game, assert) => {
                await begin(game);
                await go(game, 11);
                assert.deepEqual([game.flag("Count"), game.flag("Saved")], [11, 11], texts(game));
                await go(game, 12);
                assert.deepEqual([game.flag("Count"), game.flag("Saved")], [20, 20]);
                assert.ok(texts(game).includes("then 20 20"), texts(game));
                await go(game, 11);
                assert.deepEqual([game.flag("Count"), game.flag("Saved")], [11, 11]);
              } },
              "stopped and played in one frame it plays, and the other way it does not": { fake: true, run: async (game, assert) => {
                await begin(game);
                await go(game, 3);
                await go(game, 8);
                assert.deepEqual([game.audio.plays.length, game.audio.voices.length], [2, 1], texts(game));
                await go(game, 4);
                for (const times of [1, 2]) {
                  await go(game, 9);
                  assert.deepEqual(game.audio.voices.map((one) => [one.sound.split("/").pop(), one.loop]), [["a.wav", true]], `${times} ${texts(game)}`);
                  await go(game, 0);
                }
                await go(game, 10);
                assert.equal(game.audio.voices.length, 0);
                assert.equal(game.faults.length, 0);
              } },
              "a flag the game changes between is counted on from there": { fake: true, run: async (game, assert) => {
                await begin(game);
                enemy(game, "Enemy_D");
                await game.frames(3);
                game.setActor("Enemy_D", { life: 0 });
                await game.frames(3);
                game.setFlag("Count", 40);
                enemy(game, "Enemy_E");
                await game.frames(3);
                game.setActor("Enemy_E", { life: 0 });
                await game.frames(3);
                assert.equal(game.flag("Count"), 41);
              } },
              "a sound comes from the actor that falls": { fake: true, run: async (game, assert) => {
                await begin(game);
                enemy(game, "Enemy_A", 7);
                await game.frames(3);
                game.setActor("Enemy_A", { life: 0 });
                await game.frames(3);
                assert.equal(game.audio.plays.length, 1, texts(game));
                const cry = game.audio.plays[0];
                assert.deepEqual([cry.sound, cry.actor, cry.loop], ["sounds/maps/sounds/cry.wav", "Enemy_A", false]);
              } },
              "one that goes on is there once, and ends with its actor": { fake: true, run: async (game, assert) => {
                await begin(game);
                await go(game, 1);
                assert.ok(texts(game).includes("the actor it comes from is not here"), texts(game));
                enemy(game, "Enemy_N", 4);
                await go(game, 0);
                await go(game, 1);
                await go(game, 0);
                await go(game, 1);
                assert.equal(game.audio.voices.length, 1, texts(game));
                assert.equal(game.audio.plays[0].actor, "Enemy_N");
                game.removeActor("Enemy_N");
                await game.frames(5);
                assert.equal(game.audio.voices.length, 0);
              } },
              "where Link is, and everywhere": { fake: true, run: async (game, assert) => {
                await begin(game);
                game.setPlayer({ position: { x: 5, y: 1, z: 2 } });
                await go(game, 2);
                const [here] = game.audio.plays;
                assert.deepEqual({ ...here.at }, { x: 5, y: 1, z: 2 });
                await go(game, 7);
                assert.equal(game.audio.plays[1].at ?? null, null);
                assert.equal(game.faults.length, 0);
              } },
              "a sound of the map": { fake: true, run: async (game, assert) => {
                await begin(game);
                await go(game, 4);
                await go(game, 3);
                await go(game, 0);
                await go(game, 3);
                assert.equal(game.audio.plays.length, 1, texts(game));
                assert.equal(game.audio.plays[0].at.x, 3);
                await go(game, 4);
                assert.equal(game.audio.voices.length, 0);
                assert.ok(!texts(game).includes("no sound called"), texts(game));
              } },
              "an actor's own sound": { fake: true, run: async (game, assert) => {
                await begin(game);
                enemy(game, "Enemy_N");
                game.setSounds("Enemy_N", ["Cry"]);
                await game.frames(3);
                await go(game, 5);
                assert.deepEqual(game.actorWrites.filter((w) => w.sound).map((w) => [w.key, w.sound]), [["Enemy_N", "Cry"]], texts(game));
                await go(game, 6);
                assert.ok(texts(game).includes("An actor cannot make the sound Nothing"), texts(game));
              } },
            };
            """, more: mod =>
        {
            foreach (string file in new[] { "a.wav", "sounds/maps/sounds/hum.wav", "sounds/maps/sounds/cry.wav", "sounds/maps/sounds/there.wav" })
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(mod, file))!);
                File.WriteAllBytes(Path.Combine(mod, file), SyntheticMusic.Wav(44100, 44100, 440));
            }
        });
    }
}
