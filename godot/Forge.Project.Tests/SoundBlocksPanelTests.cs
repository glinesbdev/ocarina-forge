using OcarinaForge.Cli;
using OcarinaForge.Import;
using OcarinaForge.Import.Tests;
using Xunit;

namespace OcarinaForge.Project.Tests;

/// <summary>The blocks of sounds, of a flag's number made more or less, and of the use of an own item in the Blocks panel of a real editor.</summary>
[Trait("Area", "Blocks")]
public sealed class SoundBlocksPanelTests : IDisposable
{
    readonly TempFolder _root = new("forge-sound-panel");

    public void Dispose() => _root.Dispose();

    [GodotFact]
    public async Task WhatIsHeardAndFromWhereIsChosenInTheCards()
    {
        string dump = SyntheticDump.Write(Path.Combine(_root.Path, "dump")), project = Path.Combine(_root.Path, "project");
        SyntheticActorSounds.Add(dump);
        SyntheticItems.Write(dump);
        SyntheticMusic.Put(dump, "SLink2/slink2.Product.110.bslnk", CutsceneTimelineTests.SoundLinks((SyntheticActorSounds.Wolf, ["Howl=SE_Howl", "Bite=SE_Bite"]), (SyntheticActorSounds.Girl, ["Laugh=SE_Laugh"])));
        SyntheticMusic.Put(dump, StreamFile.PathOf("SE_Howl"), [1]);
        Assert.Equal(0, GodotRun.Forge("new", dump, project, "--template", ProjectScaffold.FindTemplate(null), "--map", FieldLoader.DefaultBanc[..^3]));
        void Put(string path, byte[] data)
        {
            string file = Path.Combine(project, path);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllBytes(file, data);
        }
        ModOverlay.Create(project);
        Put("noises/bell.wav", SyntheticMusic.Wav(8000, 800, 440));
        Put("mod/sounds/chime.wav", SyntheticMusic.Wav(8000, 800, 440));
        PlacedSounds.Put(project, "res://maps/a/Test.tscn", [new("Fountain", "KokiriForest_Child", 0, 0, 0, "res://noises/bell.wav", 1, 1, 2, 40, true, true, 1)]);
        foreach (string id in new[] { "StarBomb", "Plain" }) OwnItems.Set(project, id, OwnItems.From, "Item_Boomerang");
        OwnItems.Set(project, "StarBomb", OwnItemUse.Key, OwnItemUse.Yours);
        BlockRow When(string kind, string arg, params BlockAction[] then) => Blocks.NewRow(kind, arg, null) with { Then = [.. then] };
        // Each new kind, to be read into the panel and written back as it was; then the card the check builds on.
        List<BlockRow> before =
        [
            When("died", SyntheticActorSounds.Wolf, new("sound", "", "res://noises/bell.wav", "50", "loop", Which: "event", Within: "12"), new("sound", "Enemy_Keese", "sounds/chime.wav", "", "", Which: "nearest"),
                new("sound", "", "sounds/chime.wav", "", "", Which: "link"), new("sound", Name: "sounds/chime.wav", Op: "stop"), new("actor-sound", "", "Howl", Which: "event")),
            When("item-used", ":StarBomb", new("map-sound", Name: "Fountain"), new("map-sound", Name: "Fountain", Op: "stop"), new("set-flag", Name: "Try_Count", Number: "3", Op: "sub")) with { And = [new("map-sound", "Fountain", "false", "")] },
            Blocks.NewFunction("hush") with { Inputs = [new BlockInput("which", "Fountain", "map-sound")], Then = [new("map-sound", Name: "{which}", Op: "stop")] },
        ];
        Blocks.Save(project, [Blocks.NewRow("map", "KokiriForest_Child", null), .. before]);

        string shared = GameBlocksPanelTests.Check;
        GodotRun.AddPlugin(project, "more_check", (shared[..shared.IndexOf("func run()", StringComparison.Ordinal)] + Check).Replace("__MOD__", ModOverlay.Path(project).Replace('\\', '/')));
        string shell = Path.Combine(project, "project.godot");
        const string scripts = "\"res://addons/ocarina_forge/plugin.cfg\"";
        File.WriteAllText(shell, File.ReadAllText(shell).Replace(scripts, scripts + ", \"res://addons/more_check/plugin.cfg\""));

        await GodotRun.Checks(project, "MORE");

        Assert.Equal(Blocks.Serialize(before).Replace("noises/bell", "noises/gong"), Blocks.Serialize(Blocks.Read(project).Rows.Skip(1).ToList()));
    }

    internal const string Check = """
        func names(items):
        	return items.map(func(item): return item.get_slice("    [", 0))

        func box(list, nth = 0):
        	return card().find_children(list, "PanelContainer", true, false)[nth].get_parent()

        func then(n = 0):
        	return first()["then"][n]

        # Drags files from FileSystem to a box, and lets go of them there (as Godot has it for who uses no mouse).
        func drop(on, files):
        	on.force_drag({"type": "files", "files": PackedStringArray(files)}, null)
        	await wait(3)
        	on.accessibility_drop()
        	await wait(5)
        	if get_viewport().gui_is_dragging():
        		get_viewport().gui_cancel_drag()

        func run():
        	await wait(120)
        	EditorInterface.set_main_screen_editor("Forge")
        	await wait()
        	blocks = EditorInterface.get_editor_main_screen().find_child("Blocks", true, false)
        	EditorInterface.get_editor_main_screen().find_child("OpenBlocks", true, false).pressed.emit()
        	await wait(20)
        	if card() == null:
        		fail("the cards are not shown")
        		return finish()
        	# Only an item that does something is waited for.
        	await choose(card(), "Link uses an item of yours")
        	var offered = names(offers(card(), "ItemList"))
        	if offered != [":StarBomb"]:
        		fail("the items to wait for are %s" % [offered])
        	await drop(box("ItemList"), ["res://items/StarBomb/item.json"])
        	if first()["when"] != {"kind": "item-used", "arg": ":StarBomb"}:
        		fail("the item that was dragged is not kept: %s" % [first()["when"]])
        	await drop(box("ItemList"), ["res://noises/bell.wav"])
        	if first()["when"]["arg"] != ":StarBomb":
        		fail("the box of an item takes a sound: %s" % [first()["when"]])
        	# A sound file: from the list, or dragged.
        	await choose(card(), "play a sound")
        	offered = names(offers(card(), "SoundList"))
        	if offered != ["sounds/chime.wav", "res://noises/bell.wav"]:
        		fail("the sounds offered are %s" % [offered])
        	await drop(box("SoundList"), ["res://mod/sounds/chime.wav"])
        	if then()["name"] != "sounds/chime.wav":
        		fail("a sound of the mod's folder is kept as %s" % [then()])
        	await drop(box("SoundList"), ["res://noises/bell.wav"])
        	if then()["name"] != "res://noises/bell.wav" or then().has("which"):
        		fail("a sound of the project is kept as %s" % [then()])
        	# This event is about no actor: from the nearest of a file, or where Link is.
        	var from = card().find_child("SoundFrom", true, false)
        	var places = range(from.item_count).map(func(i): return from.get_item_text(i))
        	if places != ["everywhere", "from the nearest to Link of", "from where Link is"]:
        		fail("a sound comes from %s" % [places])
        	if from.get_parent().find_children("*", "LineEdit", true, false).filter(func(one): return one.is_visible_in_tree()).size() != 2:
        		fail("a sound that is heard everywhere has more boxes than its file and its volume")
        	await choose(card(), "from the nearest to Link of")
        	if not said(card()).contains("Name the actor the sound comes from"):
        		fail("the actor that is missing is not said: " + said(card()).replace("\n", " / "))
        	await pick(card(), "ActorList", "Enemy_")
        	await write(hinted(card(), "50 metres"), "8")
        	if then()["which"] != "nearest" or not then()["text"].begins_with("Enemy_") or then()["within"] != "8":
        		fail("where the sound comes from is %s" % [then()])
        	# Stopped, it has neither; and all is there again when it is played.
        	await choose(card(), "stop it")
        	if card().find_child("SoundFrom", true, false) != null or then()["op"] != "stop":
        		fail("the stop is %s" % [then()])
        	await choose(card(), "again and again")
        	if then().get("which") != "nearest" or then()["within"] != "8" or then()["op"] != "loop":
        		fail("what it came from is lost: %s" % [then()])
        	await write(box("SoundList"), "res://noises/none.ogg")
        	if not said(card()).contains("this project has no file res://noises/none.ogg"):
        		fail("a file that is not there is not said: " + said(card()))
        	await press(blocks, "Undo")
        	# A sound of a map, and whether it plays.
        	await choose(card(), "play a sound in a map")
        	if offers(card(), "MapSoundList") != ["Fountain    [KokiriForest_Child]"]:
        		fail("the sounds of the maps are %s" % [offers(card(), "MapSoundList")])
        	await pick(card(), "MapSoundList", "Fountain")
        	await choose(card(), "stop it")
        	if then()["kind"] != "map-sound" or then()["name"] != "Fountain" or then()["op"] != "stop" or then().get("number", "") != "":
        		fail("the sound of a map is %s" % [then()])
        	await write(box("MapSoundList"), "Gone")
        	if not said(card()).contains("no map has a sound called Gone"):
        		fail("a sound no map has is not said: " + said(card()))
        	await press(blocks, "Undo")
        	await press(card(), "AddCondition")
        	await choose(card(), "a sound in a map", -1)
        	await pick(card(), "MapSoundList", "Fountain", 0)
        	await choose(card(), "is not playing")
        	if first()["and"][0]["subject"] != "map-sound" or first()["and"][0]["arg"] != "Fountain" or first()["and"][0]["op"] != "false":
        		fail("the question is %s" % [first()["and"]])
        	# An actor's own sounds are those of the actor it names, read once somebody asks.
        	await choose(card(), "have an actor make a sound")
        	await write(box("ActorList"), "Enemy_Zz_Wolf")
        	await wait(60)
        	offered = names(offers(card(), "ActorSoundList"))
        	if offered != ["Bite", "Howl"]:
        		fail("the wolf's sounds are %s" % [offered])
        	await pick(card(), "ActorSoundList", "Howl")
        	var listen = card().find_child("Listen", true, false)
        	if then()["name"] != "Howl" or then()["which"] != "nearest" or not listen.visible:
        		fail("the wolf's sound is %s, to be heard %s" % [then(), listen.visible])
        	if said(card()).contains("Note:"):
        		fail("something is said of a sound that is there: " + said(card()))
        	await pick(card(), "ActorSoundList", "Bite")
        	if listen.visible:
        		fail("a sound without a file of its own can be heard")
        	await write(box("ActorSoundList"), "Purr")
        	if not said(card()).contains("has no sound called Purr"):
        		fail("a sound the wolf has not is not said: " + said(card()))
        	# Where the event has an actor, its sounds are offered without its name.
        	await choose(card(), "actors are defeated")
        	await write(card().find_children("ActorList", "PanelContainer", true, false)[0].get_parent(), "Enemy_Zz_Wolf")
        	await choose(card(), "the event's actor")
        	await write(box("ActorList", 1), "")
        	offered = names(offers(card(), "ActorSoundList"))
        	if offered != ["Bite", "Howl"] or then().get("which") != "event":
        		fail("the sounds of the event's actor are %s for %s" % [offered, then()])
        	# A flag's number is made more or less.
        	await choose(card(), "change")
        	await choose(card(), "a flag", -1)
        	await write(box("FlagList"), "Try_Count")
        	await choose(card(), "increase by")
        	await write(card().find_children("*", "LineEdit", true, false).filter(func(one): return one.placeholder_text == "number" and one.is_visible_in_tree())[-1], "2")
        	if then()["kind"] != "set-flag" or then()["op"] != "add" or then()["number"] != "2":
        		fail("the flag's change is %s" % [then()])
        	# The boxes of a card read from the file are written back as they were.
        	for n in [2, 3, 4]:
        		for one in card(n).find_children("*", "LineEdit", true, false):
        			if one.is_visible_in_tree() and one.editable:
        				one.text_submitted.emit(one.text)
        				await wait(1)
        	# (what the dock does at a rename)
        	DirAccess.rename_absolute(ProjectSettings.globalize_path("res://noises/bell.wav"), ProjectSettings.globalize_path("res://noises/gong.wav"))
        	EditorInterface.get_file_system_dock().files_moved.emit("res://noises/bell.wav", "res://noises/gong.wav")
        	await wait(150)
        	if card(2).find_children("SoundList", "PanelContainer", true, false)[0].get_parent().text != "res://noises/gong.wav":
        		fail("the cards do not follow the new name of a sound")
        	finish()

        func finish():
        	print("MORE done")
        	get_tree().quit()
        """;
}
