@tool
extends Node
## Beside the AnimationPlayer of a model scene open in the editor: takes the game's clips off it while the editor
## writes the scene and puts them back after, so the scene's file does not name them and a map opens without them.
##
## This is not C#: an open scene would then hold on to the project's assembly while a build replaces it.

var player: AnimationPlayer
var _clips: AnimationLibrary
var _shown := ""


func _notification(what: int) -> void:
	if not is_instance_valid(player):
		return
	if what == NOTIFICATION_EDITOR_PRE_SAVE and player.has_animation_library(&""):
		_shown = player.assigned_animation
		_clips = player.get_animation_library(&"")
		player.remove_animation_library(&"")
	elif what == NOTIFICATION_EDITOR_POST_SAVE and _clips:
		if not player.has_animation_library(&""):
			player.add_animation_library(&"", _clips)
		if player.has_animation(_shown):
			player.assigned_animation = _shown
		_clips = null
