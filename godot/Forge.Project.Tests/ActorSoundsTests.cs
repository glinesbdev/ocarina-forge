using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

/// <summary>A made-up dump's actors with sounds: a wolf and a pale one that share theirs, a girl with her own, and a cub with none.</summary>
static class SyntheticActorSounds
{
    public const string Wolf = SyntheticActors.Wolf, Pale = SyntheticActors.Pale, Girl = SyntheticActors.Girl, Cub = SyntheticActors.Cub;

    public static void Add(string dump)
    {
        SyntheticActors.Write(dump);
        SyntheticMusic.Put(dump, "SLink2/slink2.Product.110.bslnk", CutsceneTimelineTests.SoundLinks((Wolf, ["Howl=SE_Howl"]), (Girl, ["Laugh=SE_Laugh"])));
        Link(Wolf, Wolf);
        Link(Pale, Wolf);
        Link(Girl, Girl);

        void Link(string actor, string set)
        {
            string path = $"Pack/Actor/{actor}.pack.zs", root = $"Actor/{actor}.engine__actor__ActorParam.bgyml";
            var pack = new SarcArchive(DumpFolder.Open(dump).Read(path));
            var files = pack.Names.ToDictionary(name => name, pack.Read, StringComparer.Ordinal);
            var param = (Dictionary<string, object?>)Byml.Load(files[root])!;
            ((Dictionary<string, object?>)param["Components"]!)["SLinkRef"] = $"?Component/SLink/{actor}.engine__component__SLinkParam.bgyml";
            files[root] = BymlWriter.Dump(param);
            // (the name comes from what the file is based on, as in many of the game's)
            files[$"Component/SLink/{actor}.engine__component__SLinkParam.bgyml"] = BymlWriter.Dump(new Dictionary<string, object?> { ["$parent"] = $"Work/Component/SLink/{actor}Base.engine__component__SLinkParam.gyml" });
            files[$"Component/SLink/{actor}Base.engine__component__SLinkParam.bgyml"] = BymlWriter.Dump(new Dictionary<string, object?> { ["UserName"] = set });
            SyntheticMusic.Put(dump, path, ZstdFrames.Compress(SarcArchive.Pack(files)));
        }
    }
}

/// <summary>Actors that sound like another one.</summary>
[Trait("Area", "Audio")]
public sealed class ActorSoundsTests : IDisposable
{
    const string Mod = "local/test", Wolf = SyntheticActorSounds.Wolf, Pale = SyntheticActorSounds.Pale, Girl = SyntheticActorSounds.Girl, Cub = SyntheticActorSounds.Cub;

    readonly TempFolder _root = new("forge-actor-sounds");
    readonly DumpFolder _dump;

    string Project => Path.Combine(_root.Path, "project");

    public ActorSoundsTests()
    {
        string dump = SyntheticDump.Write(Path.Combine(_root.Path, "dump"));
        SyntheticActorSounds.Add(dump);
        _dump = DumpFolder.Open(dump);
        Directory.CreateDirectory(Project);
    }

    public void Dispose() => _root.Dispose();

    [Fact]
    public void KnowsWhoHasSoundsAndWhoSharesThem()
    {
        var sounds = ActorSounds.Of(_dump);
        Assert.Equal([(Wolf, Wolf), (Pale, Wolf), (Girl, Girl)], sounds.Sets.Select(pair => (pair.Key, pair.Value)));
        Assert.Equal([Pale], sounds.Sharing(Wolf));
        Assert.Empty(sounds.Sharing(Girl));
        Assert.Same(sounds, ActorSounds.Known(_dump.Romfs));
        Assert.Contains("no sounds of its own", ActorSounds.Why(_dump, Cub, Wolf));
        Assert.Contains("no sounds of its own", ActorSounds.Why(_dump, Wolf, Cub));
        Assert.Contains("no actor Enemy_None", ActorSounds.Why(_dump, Wolf, "Enemy_None"));
        Assert.Null(ActorSounds.Why(_dump, Wolf, Girl));
    }

    [Fact]
    public void OneChoiceIsForAllWithTheSameSounds()
    {
        Assert.Contains("the same sounds", Assert.Throws<InvalidOperationException>(() => ActorSounds.Put(_dump, Project, Wolf, new(Pale))).Message);
        Assert.Throws<InvalidOperationException>(() => ActorSounds.Put(_dump, Project, Wolf, new(Cub)));
        Assert.False(File.Exists(OwnMusic.Path(Project)));

        ActorSounds.Put(_dump, Project, Wolf, new(Girl));
        Assert.Equal(new ActorSound(Girl), ActorSounds.Of(_dump, Project, Pale, out string at));
        Assert.Equal(Wolf, at);
        Assert.Null(ActorSounds.Of(_dump, Project, Girl, out _));
        // Said again on the other, it is the other's.
        ActorSounds.Put(_dump, Project, Pale, new(Girl, OwnVoice: false));
        Assert.Equal((Pale, new ActorSound(Girl, false)), (Assert.Single(OwnMusic.Actors(Project)).Key, OwnMusic.Actors(Project)[Pale]));
        // The music and the maps of the same file stay.
        OwnMusic.SoundLike(Project, "Town_Child", "Hills_Child");
        Assert.Single(OwnMusic.Actors(Project));
        ActorSounds.Put(_dump, Project, Wolf, null);
        Assert.Empty(OwnMusic.Actors(Project));
        Assert.Single(OwnMusic.Maps(Project));
        OwnMusic.SoundLike(Project, "Town_Child", null);
        Assert.False(File.Exists(OwnMusic.Path(Project)));
    }

    ModBuild Built()
    {
        var mod = new ModBuild(_dump, Project, Mod, current: true, [], []);
        var part = ModParts.All([]).Single(part => part.GetType().Name == "ActorSoundsPart");
        if (part.Any(Project)) part.Add(mod);
        return mod;
    }

    [Fact]
    public void TheModSaysItWithWhatElseItChangesOfTheActor()
    {
        Assert.Empty(Built().Actors);
        ActorSounds.Put(_dump, Project, Wolf, new(Girl, OwnVoice: false));
        // Written by hand: one with no sounds, and one that has a choice already.
        OwnMusic.SoundLike(Project, Cub, new(Girl), []);
        OwnMusic.SoundLike(Project, Pale, new(Girl), []);
        var mod = Built();
        Assert.Equal(2, mod.Warnings.Count);
        Assert.Contains(mod.Warnings, warning => warning.StartsWith($"{Cub} does not sound like {Girl} in your mod: ", StringComparison.Ordinal));
        Assert.Contains(mod.Warnings, warning => warning.Contains("another actor with the same sounds"));
        var change = Assert.Single(mod.Actors);
        string voiceless = $"changeActor({{ actor: \"{change.Actor}\", model: gameModel(\"X\"), sounds: {{ use: \"{Girl}\", voices: \"theirs\" }} }});";

        OwnMusic.SoundLike(Project, Cub, null, [Wolf, Pale]);
        ActorSounds.Put(_dump, Project, Wolf, new(Girl, OwnVoice: false));
        change = Assert.Single(Built().Actors);
        Assert.Contains(voiceless.Replace(Pale, Wolf), ActorChanges.Module([new ActorChange(Wolf, Model: "X"), change]));
        // Given alone it is still a change, and Longshot has to know the word.
        var family = ActorFamily.Settle(_dump, [change], [], [], Mod);
        Assert.Empty(family.Files);
        string module = ActorChanges.Module(family.Changes);
        Assert.Contains($"changeActor({{ actor: \"{Wolf}\", sounds: {{ use: \"{Girl}\", voices: \"theirs\" }} }});", module);
        Assert.Equal([LongshotNeeds.ActorSounds], Needs(module).Features);
        Assert.Equal([LongshotNeeds.ActorSounds], Needs(ActorChanges.Module([new ActorChange(Wolf, Sounds: new(Girl))])).Features);
        Assert.Empty(Needs(ActorChanges.Module([new ActorChange(Wolf, Model: "X")])).Features);
        // The same where Forge's lines stand beside a content module of the author's.
        List<(string Path, byte[] Data)> files = [];
        ModOverlay.AddContent(files, new ModManifest(Theirs: ModOverlay.ContentModule, Module: ModOverlay.OtherContentModule), module);
        Assert.Contains("add(() => changeActor({", System.Text.Encoding.UTF8.GetString(Assert.Single(files).Data));
        Assert.Equal([LongshotNeeds.ActorSounds], LongshotNeeds.Of(files).Features);

        static LongshotNeeds Needs(string module) => LongshotNeeds.Of([(ModOverlay.ContentModule, System.Text.Encoding.UTF8.GetBytes(module))]);
    }

    string Own(List<string> warnings) => OwnActorExport.Module(_dump, Project, Mod, OwnActorExport.Usable(_dump, Project, warnings), new Dictionary<string, string>(), [], warnings);

    [Fact]
    public void AnActorOfTheAuthorsOwnHasTheOthersSoundsAlone()
    {
        OwnActors.Set(Project, "Fang", OwnActors.From, Pale);
        OwnActors.Set(Project, "Fang", ActorSounds.Key, Girl);
        List<string> warnings = [];
        Assert.Contains($"components: {{ SLink: {{ \"UserName\": \"{Girl}\" }} }}", Own(warnings));
        Assert.Empty(warnings);
        // What it is made from has these already.
        OwnActors.Set(Project, "Fang", ActorSounds.Key, Wolf);
        Assert.DoesNotContain("SLink", Own(warnings));
        Assert.Empty(warnings);
        OwnActors.Set(Project, "Fang", ActorSounds.Key, Cub);
        Assert.DoesNotContain("SLink", Own(warnings));
        Assert.Contains("what it sounds like is left out", Assert.Single(warnings));
    }

    /// <summary>Longshot's own check of the module: its engine runs the declarations and refuses what it cannot make.</summary>
    [LongshotFact]
    public void LongshotTakesTheSounds()
    {
        OwnActors.Set(Project, "Fang", OwnActors.From, Pale);
        OwnActors.Set(Project, "Fang", ActorSounds.Key, Girl);
        string source = ModScripts.Path(Project);
        Directory.CreateDirectory(source);
        File.WriteAllText(Path.Combine(source, "main.ts"), "import \"./content.ts\";\n");
        File.WriteAllBytes(Path.Combine(ModOverlay.Path(Project), LongshotManifest.Toml), LongshotManifest.New(LongshotManifest.Toml, Mod, "Test",
            new ModManifest(Entry: ModScripts.Entry, ScriptPermissions: ["content.add"], Requires: [LongshotNeeds.ActorSounds])));
        File.WriteAllText(Path.Combine(source, "content.ts"), ActorChanges.Module([new ActorChange(Wolf, Sounds: new(Girl, false)), new ActorChange(Girl, Sounds: new(Wolf))]) + Own([]));
        var check = ScriptCheck.Run(LongshotFactAttribute.Program(), Project, Mod);
        Assert.True(check.Ran && check.Ok, string.Join("; ", check.Problems.Select(item => $"{item.File}:{item.Line} {item.Text}")));
    }
}

/// <summary>The same in the Inspector and in the Character tab, in a whole editor with the real add-ons.</summary>
[Collection("Headless editor")]
[Trait("Area", "Audio")]
public sealed class ActorSoundsEditorTests : IDisposable
{
    const string Child = "Banc/KokiriForest/KokiriForest_Child_Static.bcett.byml.zs";

    readonly TempFolder _folder = new("forge-actor-sounds-editor");

    public void Dispose() => _folder.Dispose();

    [GodotFact]
    public async Task WhatAnActorSoundsLikeIsChosenAndUndone()
    {
        string dump = SyntheticDump.Write(Path.Combine(_folder.Path, "dump")), project = Path.Combine(_folder.Path, "project");
        SyntheticActorSounds.Add(dump);
        static Dictionary<string, object?> Placed(string actor, ulong hash) => new() { ["Gyaml"] = actor, ["Hash"] = new BymlU64(hash), ["Translate"] = new List<object?> { (float)hash, 0f, 0f } };
        SyntheticMusic.Put(dump, Child, ZstdFrames.Compress(BymlWriter.Dump(new Dictionary<string, object?>
        {
            ["Actors"] = new List<object?> { Placed(SyntheticActors.Wolf, 1), Placed(SyntheticActors.Pale, 2), Placed(SyntheticActors.Cub, 3) }, ["Rails"] = new List<object?>(),
        })));
        var log = new System.Collections.Concurrent.ConcurrentQueue<string>();
        Assert.True(GodotRun.Build(dump, project, [Child], log.Enqueue) == 0, string.Join(Environment.NewLine, log));
        ModOverlay.Create(project);
        OwnActors.Set(project, "Fang", OwnActors.From, SyntheticActors.Wolf);
        File.WriteAllText(Path.Combine(project, OwnActors.Folder, "Fang", "Fang.tscn"), "[gd_scene format=3]\n\n[node name=\"Fang\" type=\"Node3D\"]\n");
        GodotRun.AddPlugin(project, "sounds_check", ModFilesDockTests.Shared.Replace("__PROJECT__", project.Replace('\\', '/'))
            + Check.Replace("__ACTORS__", MapPaths.ForBanc(Child).Actors));
        string shell = Path.Combine(project, "project.godot");
        const string forge = "\"res://addons/ocarina_forge/plugin.cfg\"";
        File.WriteAllText(shell, File.ReadAllText(shell).Replace(forge, forge + ", \"res://addons/sounds_check/plugin.cfg\""));

        string said = await GodotRun.Checks(project, "FILES");

        Assert.Contains("the end", said);
        Assert.DoesNotContain("Exception", said);
        Assert.Equal(new ActorSound(SyntheticActors.Girl), Assert.Single(OwnMusic.Actors(project)).Value);
        Assert.Equal(SyntheticActors.Girl, ActorSounds.OfOwn(project, "Fang"));

        string mods = Path.Combine(_folder.Path, "mods");
        await GodotRun.Passes(project, "--", "--export-longshot", mods, "--mod-id", "local/sounds");
        string all = string.Join('\n', Directory.GetFiles(Path.Combine(mods, "sounds"), "*.ts", SearchOption.AllDirectories).Select(File.ReadAllText));
        Assert.Contains($"sounds: \"{SyntheticActors.Girl}\" }});", all);
        Assert.Contains($"SLink: {{ \"UserName\": \"{SyntheticActors.Girl}\" }}", all);
        Assert.Contains(LongshotNeeds.ActorSounds, File.ReadAllText(Path.Combine(mods, "sounds", LongshotManifest.Toml)));
    }

    const string Check = """

        const LIST = "res://mod/.music/main.json"
        const GIRL = "Npc_Zz_Girl"
        const EVERY = "Sounds of every one"

        func section(root, title):
        	for node in walk(root):
        		if node is FoldableContainer and node.title == title and not node.is_queued_for_deletion():
        			return node
        	return null

        func row(root, title, name):
        	var part = section(root, title)
        	return null if part == null else part.get_child(0).get_node_or_null(name)

        func value(root, title, name):
        	var field = row(root, title, name)
        	return null if field == null else field.get_edited_object().get(field.get_edited_property())

        func edit(root, title, name, to):
        	var field = row(root, title, name)
        	if field == null:
        		fail("no row %s/%s" % [title, name])
        		return
        	field.emit_changed(field.get_edited_property(), to)
        	await wait(10)

        func select(node):
        	EditorInterface.get_selection().clear()
        	EditorInterface.get_selection().add_node(node)
        	EditorInterface.edit_node(node)
        	await wait(10)

        func undo(history):
        	get_undo_redo().get_history_undo_redo(history).undo()
        	await wait(10)

        func run():
        	var inspector = EditorInterface.get_inspector()
        	EditorInterface.open_scene_from_path("__ACTORS__")
        	await wait(30)
        	var nodes = {}
        	for node in walk(EditorInterface.get_edited_scene_root()):
        		nodes[node.scene_file_path.get_file().get_basename()] = node
        	await select(nodes["Enemy_Zz_Cub"])
        	expect("an actor without sounds has the rows", section(inspector, EVERY) == null)
        	await select(nodes["Enemy_Zz_Wolf_Pale"])
        	expect("it does not sound as in the game", value(inspector, EVERY, "sounds_like") == "As the game has it")
        	var titles = walk(inspector).filter(func(node): return node is FoldableContainer and not node.is_queued_for_deletion()).map(func(node): return node.title)
        	expect("its sounds are above what it is: %s" % [titles], titles.has("Actor") and titles.find("Actor") < titles.find(EVERY))

        	# The names are read as they are asked for.
        	var box = row(inspector, EVERY, "sounds_like").find_children("*", "LineEdit", true, false)[0]
        	box.grab_focus()
        	box.text = "Girl"
        	box.text_changed.emit("Girl")
        	await wait(120)
        	box.text_changed.emit("Girl")
        	await wait(10)
        	var offered = false
        	for node in walk(get_tree().root):
        		if node is ItemList:
        			for i in node.item_count:
        				offered = offered or node.get_item_text(i).contains(GIRL)
        		elif node is PopupMenu:
        			for i in node.item_count:
        				offered = offered or node.get_item_text(i).contains(GIRL)
        	expect("the name is not offered", offered)
        	box.text = "As the game has it"
        	box.release_focus()
        	await wait(10)

        	await edit(inspector, EVERY, "sounds_like", "Enemy_Zz_Cub")
        	expect("one without sounds is taken", says(inspector, "Enemy_Zz_Cub has no sounds of its own") and not FileAccess.file_exists(LIST))
        	await edit(inspector, EVERY, "sounds_like", GIRL)
        	expect("the choice is not kept", text_of(LIST).contains(GIRL))
        	expect("who else changes is not said", says(inspector, "Enemy_Zz_Wolf has the same sounds, and changes with it."))
        	await edit(inspector, EVERY, "own_voice", false)
        	expect("the voice is not kept", text_of(LIST).contains("\"ownVoice\": false"))
        	await undo(EditorUndoRedoManager.GLOBAL_HISTORY)
        	expect("the undo leaves the voice", text_of(LIST).contains("\"ownVoice\": true") and value(inspector, EVERY, "own_voice") == true)
        	await select(nodes["Enemy_Zz_Wolf"])
        	expect("the other with the same sounds says otherwise", value(inspector, EVERY, "sounds_like") == GIRL and says(inspector, "It was chosen for Enemy_Zz_Wolf_Pale"))

        	# On its page in the Character tab.
        	EditorInterface.set_main_screen_editor("Character")
        	await wait(30)
        	var page = EditorInterface.get_editor_main_screen().get_children().filter(func(node): return node.has_method("OpenActor"))[0]
        	page.OpenActor("Enemy_Zz_Wolf")
        	for i in 200:
        		await wait(2)
        		if row(page, EVERY, "sounds_like") != null:
        			break
        	expect("the page has another choice", value(page, EVERY, "sounds_like") == GIRL)
        	await edit(page, EVERY, "sounds_like", "")
        	expect("the page does not give the sounds back", not FileAccess.file_exists(LIST) and value(page, EVERY, "sounds_like") == "As the game has it")
        	await undo(EditorUndoRedoManager.GLOBAL_HISTORY)
        	expect("the page does not show the undo", value(page, EVERY, "sounds_like") == GIRL)
        	page.OpenActor("Enemy_Zz_Cub")
        	for i in 200:
        		await wait(2)
        		if says(page, "Enemy_Zz_Cub has no sounds of its own"):
        			break
        	expect("the page does not say that one has no sounds", says(page, "Enemy_Zz_Cub has no sounds of its own"))
        	EditorInterface.set_main_screen_editor("3D")

        	# An actor of the author's own.
        	EditorInterface.open_scene_from_path("res://actors/Fang/Fang.tscn")
        	await wait(30)
        	var fang = EditorInterface.get_edited_scene_root()
        	await select(fang)
        	expect("the own actor does not sound as what it is made from", value(inspector, "Sounds", "sounds_like") == "As in the game (Enemy_Zz_Wolf)")
        	await edit(inspector, "Sounds", "sounds_like", "Enemy_Gone")
        	expect("an actor there is none of is taken", says(inspector, "no actor Enemy_Gone"))
        	await edit(inspector, "Sounds", "sounds_like", GIRL)
        	expect("the own actor's choice is not kept", text_of("res://actors/Fang/actor.json").contains("\"sounds\": \"%s\"" % GIRL) and says(inspector, "is silent"))
        	await undo(get_undo_redo().get_object_history_id(fang))
        	expect("the undo leaves the own actor's", not text_of("res://actors/Fang/actor.json").contains("sounds"))
        	await edit(inspector, "Sounds", "sounds_like", GIRL)
        	print("the end")
        """;
}
