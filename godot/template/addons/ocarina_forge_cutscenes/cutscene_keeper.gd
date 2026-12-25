@tool
extends Node
## In a cutscene's scene while the editor has it open, without being part of it: takes the game's clips off its performers
## while the editor writes the scene and puts them back after, so that its file does not hold them.
##
## This is not C#: an open scene would then hold on to the project's assembly while a build replaces it.

const LIBRARIES: Array[StringName] = [&"", &"state", &"event"]

var players: Array[AnimationPlayer] = []
var _taken := []


func _notification(what: int) -> void:
	if what == NOTIFICATION_EDITOR_PRE_SAVE:
		_taken.clear()
		for player in players:
			if not is_instance_valid(player):
				continue
			for library in LIBRARIES:
				if player.has_animation_library(library):
					_taken.append([player, library, player.get_animation_library(library)])
					player.remove_animation_library(library)
	elif what == NOTIFICATION_EDITOR_POST_SAVE:
		for item in _taken:
			if is_instance_valid(item[0]) and not item[0].has_animation_library(item[1]):
				item[0].add_animation_library(item[1], item[2])
		_taken.clear()
