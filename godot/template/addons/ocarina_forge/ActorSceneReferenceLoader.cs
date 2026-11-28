using Godot;

namespace OcarinaForge.Generated;

/// <summary>Resolves private staging references without loading the actors or their textures.</summary>
[Tool]
public partial class ActorSceneReferenceLoader : ResourceFormatLoader
{
    readonly Dictionary<string, (string Destination, PackedScene Reference)> _references = new(StringComparer.Ordinal);

    public void Add(string stagingPath, string destination) =>
        _references.Add(stagingPath, (destination, new PackedScene()));

    public override string[] _GetRecognizedExtensions() => ["tscn"];

    public override bool _RecognizePath(string path, StringName type) => _references.ContainsKey(path);

    public override Variant _Load(string path, string originalPath, bool useSubThreads, int cacheMode) =>
        _references.TryGetValue(path, out var entry) ? Variant.From(entry.Reference) : Variant.From(Error.FileNotFound);

    public void BindDestinations()
    {
        // The text loader assigns its staging path to each stub. The binary
        // saver then uses this real path for the external scene dependency.
        foreach (var (destination, reference) in _references.Values)
            reference.SetPathCache(destination);
    }
}
