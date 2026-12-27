# Godot project format

Godot scenes and resources are the editable project. `.ocarina/project.json` records the source dump, default map bank, and any explicit map selection. `.ocarina/manifest.json` indexes generated files with their source paths and hashes for reimport. `export_presets.cfg` holds the options the mod is exported with, in [its Longshot Mod preset](features/export.md#the-longshot-mod-preset); `.ocarina/export-preset` says that Forge made that preset once. `.ocarina/backups/<date-time>/` holds copies of generated scenes and materials that a later build wrote again. [Adding maps](builder.md#add-maps-to-a-project) extends the selection.

Map scenes live under `maps/child/`, `maps/adult/`, or `maps/shared/`. Their actor and navigation subscenes are compressed Godot scenes. Shared actor groups carry the original identities for both ages. See [the full layout and export workflow](godot-project.md).
