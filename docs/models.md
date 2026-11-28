# Actor models

Forge resolves an actor's model through its actor pack and the dump's BFRES resources. The Godot project has one scene per resolved actor type under `models/`. Its mesh, material, and animation resources are external files. Native map scenes instance those actor scenes using each bank's placement transform.

Open an actor scene and select an animation in Godot's Animation panel to check its pose and skin. Export coverage is described in [the asset pipeline](asset-pipeline.md). Mesh, material, and texture layouts are recorded in [the format notes](formats.md).
