# Test with a local dump

Build a scratch project from the [desktop builder](builder.md). Choose one or more known map versions and open each generated scene in Godot. Check that the map, actor placement, terrain, and available navigation agree with the chosen version. Test animation playback on an imported actor and use the import log to identify missing models or textures.

To verify an export, make a small placement edit and inspect the resulting `.lsmod` with an archive viewer. Check that the patch targets the expected bank and original placement hash. A shared placement produces an edit for each selected age. A duplicate produces a new placement using the original actor class. See [the Godot project guide](godot-project.md#export-a-longshot-placement-mod).
