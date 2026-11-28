# Longshot mapping

Forge exports `.lsmod` packages containing `mod.json` and placement patches. A patch names the original Static or Dynamic banc and identifies a placement by its 64-bit hash. Position, rotation in radians, and scale use `Translate`, `Rotate`, and `Scale`.

Shared instances resolve to the original placement hash for each age. A duplicate of a generated instance is an `add` placement with a separate ID, the original actor class, and the new transform. Longshot creates the placement using that actor's defaults. Map-specific links, behavior parameters, and baked collision are separate concerns.

See [the export workflow](godot-project.md#export-a-longshot-placement-mod), [format notes](formats.md), and [Longshot's placement patch documentation](https://git.magicbean.dev/MagicBeanDev/Longshot/src/branch/mod-api/docs/modding/files.md).
