extends Node
## What happens in this cutscene at a time, besides the camera, who moves and which animations play. Each is a key on a
## method track of this node in the Animation panel: the panel's + button adds them, and so does a right click on the track.
## Nothing here runs in Godot: Ocarina Forge reads the keys as the scene is saved, and the game does them.
##
## "who" is the name of a performer: a node of this scene added with the Cutscenes tab. "target" is one too, or any
## other node of the scene, such as a Marker3D, for a place.


## Someone says a line, in the game's own text box. The cutscene stands still, its camera too, until the player presses A,
## and goes on from there; with "meanwhile" the rest goes on for the line's seconds while the box is open.
## The speaker is a performer, a character's name in the game, or empty.
func say(_speaker: String = "", _text: String = "", _seconds: float = 2.5, _meanwhile: bool = false) -> void: pass

## Someone plays an animation, by the game's name for it (for one whose clip Godot cannot show).
func play_animation(_who: String = "", _animation: String = "") -> void: pass

## Someone is put beside Link or another performer, wherever that one is by then: "{link:position}", or a performer's name
## in place of "link". Metres ahead of them, to their right and up. "faces" is "{link:position}" to face them or
## "{link:direction}" to face the way they do, and "turned" adds degrees to that.
func put_beside(_who: String = "", _place: String = "{link:position}", _ahead: float = 1.5, _right: float = 0.0, _up: float = 0.0,
		_faces: String = "{link:position}", _turned: float = 0.0) -> void: pass

## Someone turns around to a performer or a place. "{link:position}" and "{link:direction}" can be the target too.
func turn_to(_who: String = "", _target: String = "") -> void: pass

## Someone looks at a performer or a place, with the head only.
func look_towards(_who: String = "", _target: String = "") -> void: pass

## Someone looks ahead again.
func look_ahead(_who: String = "") -> void: pass

## Someone's face changes, for a character that has moods. 0 to 5: what each number is differs, so try them.
func show_mood(_who: String = "", _mood: int = 0) -> void: pass

## Someone goes out of sight.
func hide_performer(_who: String = "") -> void: pass

## An on/off flag of the game or of this mod is set.
func set_flag(_flag: String = "", _on: bool = true) -> void: pass

## A flag that holds a whole number is set. The value can be one of the game's too, as the cutscene begins: "{link:rupees}",
## "{link:hearts}", "{link:maxHearts}" or "{link:magic}".
func set_number(_flag: String = "", _value: Variant = 1) -> void: pass

## A flag that holds a whole number goes up, or down with a number below 0.
func add_to_number(_flag: String = "", _amount: int = 1) -> void: pass

## The picture fades to black, or to white. Length 0 is at once, 3 the longest the game uses.
func fade_out(_white: bool = false, _length: int = 1) -> void: pass

## The picture comes back from black, or from white.
func fade_in(_white: bool = false, _length: int = 1) -> void: pass

## The camera shakes. The game uses powers from 0.1 to 3, and the patterns 1, 2, 4 and 7 the most.
func shake_camera(_power: float = 1.0, _pattern: int = 1) -> void: pass

## A sound of the game's, by its name in the game's data. (One of your own is a key on an audio track.)
func play_sound(_sound: String = "") -> void: pass

## Music of the game's starts, by its name in the game's data.
func start_music(_music: String = "") -> void: pass

## That music stops.
func stop_music(_music: String = "") -> void: pass

## The map's own music stops.
func stop_map_music() -> void: pass

## The map's own music goes on.
func resume_map_music() -> void: pass

## A moment with a name, which the mod's scripts and blocks are told of ("a cutscene reaches a moment").
func reach_moment(_moment: String = "") -> void: pass
