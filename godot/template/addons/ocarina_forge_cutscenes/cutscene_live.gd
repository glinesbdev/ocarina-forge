@tool
class_name CutsceneLive
extends Node3D
## A node that goes with someone, looks at someone, or both. In the game that is where they really are then, not where this
## scene has them. Put anything under it, such as a camera, and move, turn and key that as you always do: it is kept from here.
##
## Every value can be keyed in the Animation panel. Without a follow target the node's own position is keyed as any node's, and
## without a look target (and a turn of 0) so is its own rotation.

@export_group("Follow")
## Whom or what it goes with: a performer, or any other node of the scene.
@export_node_path("Node3D") var follow: NodePath: set = _set_follow
## The bone of theirs it goes with, such as Head. Empty: where they stand.
@export var follow_bone := ""
## How far it is with them: 1 is all the way, 0 is at home, and between is between.
@export_range(0, 1, 0.01) var follow_weight := 1.0
## How far it turns as they turn: at 1 its +z is ahead of them. At 0 its own rotation counts.
@export_range(0, 1, 0.01) var turn_weight := 1.0
## Where it is when it follows with a weight of 0, in its parent's space.
@export var home := Vector3.ZERO

@export_group("Look")
## Whom or what it looks at: its -z, the way a camera looks, is toward them.
@export_node_path("Node3D") var look: NodePath: set = _set_look
## The bone of theirs it looks at, such as Head. Empty: where they stand.
@export var look_bone := ""
## How far it is turned to them: 1 is right at them.
@export_range(0, 1, 0.01) var look_weight := 1.0

@export_group("In the game")
## Seconds over which the small movements of a bone are evened out, so that a camera does not shake with each breath.
@export_range(0, 2, 0.01) var steady := 0.15


func _init() -> void:
	process_priority = 100


func _set_follow(value: NodePath) -> void:
	follow = value
	notify_property_list_changed()
	update_configuration_warnings()


func _set_look(value: NodePath) -> void:
	look = value
	notify_property_list_changed()
	update_configuration_warnings()


func _process(_delta: float) -> void:
	if Engine.is_editor_hint():
		settle()


## Puts it where its targets have it now.
func settle() -> void:
	var over := get_parent_node_3d()
	var from := over.global_transform.orthonormalized() if over else Transform3D.IDENTITY
	var whom := _node(follow)
	var at := _node(look)
	if whom:
		var place := (from * home).lerp(_point(whom, follow_bone), follow_weight)
		if not place.is_equal_approx(global_position):
			global_position = place
	var turns := whom != null and turn_weight > 0.0
	if not turns and at == null:
		return
	var way := from.basis.get_rotation_quaternion()
	if turns:
		var ahead := whom.global_basis.z
		way = way.slerp(Quaternion(Vector3.UP, atan2(ahead.x, ahead.z)), turn_weight)
	if at:
		var toward := _point(at, look_bone) - global_position
		if toward.length() > 0.01:
			var up := Vector3.FORWARD if absf(toward.normalized().y) > 0.999 else Vector3.UP
			way = way.slerp(Basis.looking_at(toward, up).get_rotation_quaternion(), look_weight)
	var turned := Basis(way)
	if not turned.is_equal_approx(global_basis):
		global_basis = turned


func _node(path: NodePath) -> Node3D:
	return get_node_or_null(path) as Node3D if is_inside_tree() and not path.is_empty() else null


func _point(of: Node3D, bone: String) -> Vector3:
	var skeleton := _skeleton(of)
	var index := skeleton.find_bone(bone) if skeleton and bone != "" else -1
	return (skeleton.global_transform * skeleton.get_bone_global_pose(index)).origin if index >= 0 else of.global_position


func _skeleton(of: Node3D) -> Skeleton3D:
	if of == null:
		return null
	var found := of.find_children("*", "Skeleton3D", true, false)
	return found[0] as Skeleton3D if found.size() > 0 else null


func _validate_property(property: Dictionary) -> void:
	if property.name == "follow_bone" or property.name == "look_bone":
		var skeleton := _skeleton(_node(follow if property.name == "follow_bone" else look))
		if skeleton:
			var names := PackedStringArray()
			for i in skeleton.get_bone_count():
				names.append(skeleton.get_bone_name(i))
			property.hint = PROPERTY_HINT_ENUM_SUGGESTION
			property.hint_string = ",".join(names)


func _get_configuration_warnings() -> PackedStringArray:
	if follow.is_empty() and look.is_empty():
		return ["Choose whom it follows or looks at, in the Inspector."]
	for path: NodePath in [follow, look]:
		var node := _node(path)
		if is_inside_tree() and not path.is_empty() and node == null:
			return ["There is no node %s." % path]
		if node != null and (node == self or is_ancestor_of(node)):
			return ["It cannot follow or look at itself or what is under it."]
	return []
