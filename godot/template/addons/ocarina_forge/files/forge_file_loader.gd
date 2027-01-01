@tool
class_name ForgeFileLoader
extends ResourceFormatLoader
## Lists the files of the author's mod in the FileSystem dock with Forge's icons, and lets the scripts and texts Godot has no
## reader for be opened. What it reads holds nothing but its path: Forge's editors read the file themselves.
##
## This is not C#: the files are listed, with their icons, while the project's code is not built. What each file is comes
## from the same rules as OcarinaForge.Project.ModFiles.

const SCRIPTS: PackedStringArray = ["ts", "tsx", "mts", "js"]
# Godot lists these itself, as it does JSON, which it can read too.
const TEXTS: PackedStringArray = ["md", "txt", "toml", "cfg", "ini", "log", "yml", "yaml", "xml"]


## The kind of a file by its path alone, or "" for one that is none of the author's work.
static func kind(path: String) -> String:
	var parts := path.trim_prefix("res://").split("/")
	var file := parts[-1]
	var ending := file.get_extension()
	if parts.size() == 2 and ending == "json" and file != ".json":
		if parts[0] == "looks":
			return "LinkLook" if file == "Link.json" else "Character"
		if parts[0] == "prefabs":
			return "Prefab"
		if parts[0] == "lights" and _is_id(file.get_basename()):
			return "Light"
	if parts.size() == 3 and parts[0] == "actors" and file == "actor.json" and _is_id(parts[1]):
		return "Actor"
	if parts.size() == 3 and parts[0] == "items" and file == "item.json" and _is_id(parts[1]):
		return "Item"
	if parts[0] != "mod" or parts.size() < 2:
		return ""
	if parts.size() == 2:
		if file == "flags.json":
			return "Flags"
		if file == "texts.json":
			return "Texts"
	if parts.size() == 3:
		if parts[1] == "flows" and file.ends_with(".edit.json"):
			return "Conversation"
		if parts[1] == "talks" and ending == "json" and _is_id(file.get_basename()):
			return "Talk"
		if parts[1] == "quests" and ending == "json" and _is_id(file.get_basename()):
			return "Quest"
		if parts[1] == "shops" and ending == "json" and _is_shop(file.get_basename()):
			return "Shop"
		if parts[1] == "characters" and file.ends_with(".edit.json"):
			return "Character"
		if parts[1] == "src" and file in ["blocks-main.generated.ts", "blocks-helpers.generated.ts"]:
			return "Blocks"
		if parts[1] == "src" and file in ["cutscenes.generated.ts", "cutscenes-player.generated.tsx"]:
			return "Cutscenes"
	if ending in SCRIPTS:
		return "Script"
	return "TextFile" if ending == "json" or ending in TEXTS else ""


## Whether a name is one of a conversation, a quest, an own actor or an own item: letters and digits, a letter first (OwnIds.Valid).
static func _is_id(name: String) -> bool:
	return name.length() <= 24 and name.is_valid_ascii_identifier() and not name.contains("_")


## Whether a name is one of the game's lists of goods, or that with a map's name before it (Shops.IdOf).
static func _is_shop(name: String) -> bool:
	var at := maxi(name.rfind(".Npc_"), 0)
	var map := name.substr(0, at)
	var list := name.substr(at + 1) if at > 0 else name
	return name.length() <= 200 and list.begins_with("Npc_") and list.is_valid_ascii_identifier() and (map == "" or _is_map(map))


## Whether a name can be a map's in the project (ProjectPaths.Safe).
static func _is_map(name: String) -> bool:
	return name.length() <= 80 and name.lstrip("_.") == name and name.rstrip("_.") == name \
			and ("_" + name.replace("-", "_").replace(".", "_")).is_valid_ascii_identifier()


func _reads(path: String) -> bool:
	return (path.get_extension() in SCRIPTS or path.get_extension() in TEXTS) and kind(path) != ""


## Not the texts: with those here, Godot no longer takes a text file outside the mod for one, such as an add-on's plugin.cfg.
func _get_recognized_extensions() -> PackedStringArray:
	return SCRIPTS


func _recognize_path(path: String, _type: StringName) -> bool:
	return _reads(path)


func _handles_type(type: StringName) -> bool:
	return type == &"Resource"


func _get_resource_type(path: String) -> String:
	return "Resource" if _reads(path) else ""


## Names the class whose icon the dock shows (the other scripts of this folder).
func _get_resource_script_class(path: String) -> String:
	var found := kind(path)
	return "" if found.is_empty() else "Forge" + found


## No ID: Godot would keep one in a file of its own beside each, in the author's mod.
func _get_resource_uid(_path: String) -> int:
	return ResourceUID.INVALID_ID


func _load(_path: String, _original_path: String, _use_sub_threads: bool, _cache_mode: int) -> Variant:
	return Resource.new()
