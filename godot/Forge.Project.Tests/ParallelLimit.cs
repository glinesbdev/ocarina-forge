using Xunit;

// Many tests build a project and start Godot, whose time limits are missed when a machine with many cores runs all of
// them at once. GodotPlace holds back the Godot runs further, together with those of other test runs.
[assembly: CollectionBehavior(MaxParallelThreads = 6)]
