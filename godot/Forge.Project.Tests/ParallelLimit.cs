using Xunit;

// Many tests start Godot, whose time limits (the build's version check allows 10 s) are missed when a machine with
// many cores runs all of them at once.
[assembly: CollectionBehavior(MaxParallelThreads = 6)]
