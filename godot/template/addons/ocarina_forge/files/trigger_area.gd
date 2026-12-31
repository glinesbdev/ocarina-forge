@tool
@icon("res://addons/ocarina_forge/files/trigger_area.svg")
class_name ForgeTriggerArea
extends Area3D
## A named box in a map. Something of your mod starts when Link walks into it or out of it.
##
## Name the node for the place, such as "Cave mouth". Blocks has "when Link enters an area" and "when Link leaves an area",
## which name it. Size the box with the handles of its shape. An area can have several boxes, and two areas with one name are
## one area. It writes nothing into the game's map: Forge looks where Link is.
##
## This is not C#: the map stays open while the project's code is built again.

const GROUP := &"_forge_trigger_areas"
## As a name can be in the mod's scripts (OcarinaForge.Project.TriggerAreas.IsName).
const NAME := "^[A-Za-z][A-Za-z0-9_ ]{0,47}$"
## An area with music in it needs no name (OcarinaForge.Project.ZoneMusic.Meta).
const MUSIC := &"ocarina_zone_music"
## The size of a new area's box, which stands on the ground, in metres.
const SIZE := Vector3(4, 3, 4)

var _label: Label3D
var _said: PackedStringArray
var _wait := 0.0


func _enter_tree() -> void:
	set_process(Engine.is_editor_hint())
	if not Engine.is_editor_hint():
		return
	add_to_group(GROUP)
	if _label == null:
		_label = Label3D.new()
		_label.billboard = BaseMaterial3D.BILLBOARD_ENABLED
		_label.fixed_size = true
		_label.no_depth_test = true
		_label.pixel_size = 0.0008
		_label.outline_size = 10
		_label.modulate = Color("e5a63c")
		add_child(_label, false, INTERNAL_MODE_FRONT)
	# A node of a saved scene has its owner by now, and a new one gets its owner after this.
	_settle.call_deferred(owner == null)


## Gives a new area its box, and one that was taken out and put back by an undo the box it had: Godot saves what has an owner.
func _settle(added: bool) -> void:
	if not is_inside_tree():
		return
	if added and get_child_count() == 0:
		var box := CollisionShape3D.new()
		box.name = "Box"
		box.shape = BoxShape3D.new()
		box.shape.size = SIZE
		box.position.y = SIZE.y / 2
		add_child(box)
	if added:
		for box in get_children():
			if box.owner == null:
				box.owner = owner if owner else self
	_look()


func _process(delta: float) -> void:
	# What is wrong can come from another node, the shape or the map, which do not all say when they change.
	_wait += delta
	if _wait > 0.4:
		_look()


func _look() -> void:
	_wait = 0.0
	if not is_inside_tree():
		return
	var top := 0.0
	for box in _boxes():
		top = maxf(top, box.position.y + (box.shape as BoxShape3D).size.y * box.scale.y / 2)
	_label.text = name
	_label.position.y = top
	var now := _problems()
	if now != _said:
		_said = now
		update_configuration_warnings()


## Its boxes: the game is told of nothing but these.
func _boxes() -> Array[CollisionShape3D]:
	var found: Array[CollisionShape3D]
	for child in get_children():
		if child is CollisionShape3D and child.shape is BoxShape3D and not child.disabled:
			found.append(child)
	return found


func _get_configuration_warnings() -> PackedStringArray:
	return _problems()


func _problems() -> PackedStringArray:
	var said: PackedStringArray
	if not is_inside_tree():
		return said
	if RegEx.create_from_string(NAME).search(name) == null:
		said.append("\"%s\" cannot be its name. A name starts with a letter, and has letters, digits, spaces and _ only (at most 48)." % name)
	elif not has_meta(MUSIC) and (name.begins_with("ForgeTriggerArea") or name.begins_with("New area")):
		said.append("It has no name of its own yet. Name the node for the place, such as \"Cave mouth\": that is what you choose in Blocks.")
	var same := 1
	for other in get_tree().get_nodes_in_group(GROUP):
		if other != self and other.name == name and _map(other) == _map(self):
			same += 1
	if same > 1:
		said.append("%d areas of this map are named \"%s\". They count as one: Link leaves it only when he is in none of them." % [same, name])
	var boxes := _boxes()
	if boxes.is_empty() and get_children().any(func(child: Node) -> bool: return child is CollisionShape3D):
		said.append("It needs a box: give its CollisionShape3D a BoxShape3D. No other shape is used.")
	for box in boxes:
		var size := (box.shape as BoxShape3D).size * box.global_basis.get_scale().abs()
		if minf(size.x, minf(size.y, size.z)) < 0.01:
			said.append("%s has no size." % box.name)
		elif absf(box.global_basis.y.normalized().dot(Vector3.UP)) < 0.999:
			said.append("%s is tilted. In the game it stands upright: turn it about the up axis (Y) only." % box.name)
	return said


## The scene a node is in, as it is open.
static func _map(node: Node) -> Node:
	while node.owner != null:
		node = node.owner
	return node
