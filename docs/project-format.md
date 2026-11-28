# Godot project format

Godot scenes and resources are the editable project. `.ocarina/project.json` records the source dump, default map bank, and any explicit map selection. `.ocarina/manifest.json` indexes generated files with their source paths and hashes for reimport.

Map scenes live under `maps/child/`, `maps/adult/`, or `maps/shared/`. Their actor and navigation subscenes are compressed Godot scenes. Shared actor groups carry the original identities for both ages. See [the full layout and export workflow](godot-project.md).
