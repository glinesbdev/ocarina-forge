# Selecting and placing individual assets

A placement names an actor by its `Gyaml`. The actor pack, referenced model and textures usually live outside the map's banc and are reusable between maps. The banc carries its transform, placement identity and optional map-specific fields such as `Links`, `Presence`, and `Dynamic`.

Forge can export a duplicate of a generated placement, in its own map or copied into another generated map, as a new actor using its class and a new transform. That addition uses the class defaults. Baked scene collision, actor links, rails, and group membership depend on the source map and do not follow by class alone. A future asset picker can use these constraints to explain which dependencies a placement will have in its destination map.

See [the asset pipeline](../asset-pipeline.md) and [format notes](../formats.md).
