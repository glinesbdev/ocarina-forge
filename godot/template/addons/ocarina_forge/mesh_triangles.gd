@tool
extends RefCounted
## Makes the triangles the editor's 3D view tests clicks against, on worker threads, before a scene is opened. The
## editor asks every mesh for them as it first shows it, one after another, and a mesh keeps them once made.
##
## This is not C#: there a mesh would get an object of its own, which keeps it in memory until it is collected.
##
## A mesh reads its data from the rendering server, which answers other threads only when this one lets it. So the
## editor's thread must never just wait for the workers: see [method _answer].

const FRAME_USEC := 8000

var _lock := Mutex.new()
var _queue: Array[ArrayMesh] = []
var _tasks: Array[int] = []
var _at_once := clampi(OS.get_processor_count() / 4, 1, 6)


## Queues a resource when it is a mesh.
func add(resource: Resource) -> void:
	if resource is ArrayMesh:
		_lock.lock()
		_queue.append(resource)
		_lock.unlock()


## Keeps the workers going, a little for each frame. True when nothing is left to do.
func step() -> bool:
	_start()
	_answer(Time.get_ticks_usec() + FRAME_USEC)
	return _tasks.is_empty()


## Drops what no worker has begun and waits for the rest.
func finish() -> void:
	_lock.lock()
	_queue.clear()
	_lock.unlock()
	_answer(-1)


func _start() -> void:
	_lock.lock()
	var left := _queue.size()
	_lock.unlock()
	while _tasks.size() < mini(_at_once, left):
		_tasks.append(WorkerThreadPool.add_task(_work, false, "Ocarina Forge: triangles to click on"))


func _work() -> void:
	while true:
		_lock.lock()
		var mesh: ArrayMesh = null if _queue.is_empty() else _queue.pop_back()
		_lock.unlock()
		if mesh == null:
			return
		mesh.generate_triangle_mesh()


## Answers the workers' questions to the rendering server until they are done or the time is up (-1: no limit).
func _answer(until: int) -> void:
	while not _tasks.is_empty():
		RenderingServer.force_sync()
		for i in range(_tasks.size() - 1, -1, -1):
			if WorkerThreadPool.is_task_completed(_tasks[i]):
				WorkerThreadPool.wait_for_task_completion(_tasks[i])
				_tasks.remove_at(i)
		if until >= 0 and Time.get_ticks_usec() >= until:
			return
