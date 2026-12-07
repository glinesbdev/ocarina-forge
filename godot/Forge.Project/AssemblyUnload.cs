using System.Reflection;
using System.Runtime.Loader;
using System.Text.Json;

namespace OcarinaForge.Project;

/// <summary>
/// Lets the Godot editor unload Forge's assemblies when it builds the project again. The editor loads the project's code
/// (and Forge's libraries beside it) into a collectible load context and unloads it before loading the new build; anything
/// outside that context that still holds one of its types keeps it alive, the unload fails, and the editor is left half
/// working until it is restarted. System.Text.Json is one: its shared options cache the metadata of every type it has
/// serialized (Forge's manifests, blocks and settings), in the framework, which is never unloaded. When unloading starts,
/// this clears that cache, as .NET's own hot reload does. Checked with a collectible load context: after a Forge type was
/// serialized the context stayed alive; with the cache cleared it was collected.
/// </summary>
public static class AssemblyUnload
{
    static bool s_registered;

    /// <summary>Clears what would keep this load context alive once it starts unloading. Safe to call more than once.</summary>
    public static void Register()
    {
        if (s_registered) return;
        s_registered = true;
        var context = AssemblyLoadContext.GetLoadContext(typeof(AssemblyUnload).Assembly);
        // (the default context never unloads: a test run or the builder has nothing to clear)
        if (context is null || !context.IsCollectible) return;
        context.Unloading += _ => ClearJsonCache();
    }

    /// <summary>Empties System.Text.Json's caches of type metadata. True when the framework offered the way to.</summary>
    public static bool ClearJsonCache()
    {
        // The handler .NET's hot reload calls when types change (MetadataUpdateHandler); internal, so found by name.
        var handler = typeof(JsonSerializerOptions).Assembly.GetType("System.Text.Json.JsonSerializerOptionsUpdateHandler");
        var clear = handler?.GetMethod("ClearCache", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        if (clear is null) return false;
        clear.Invoke(null, [null]);
        return true;
    }
}
