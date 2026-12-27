using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Text.Json;
using Xunit;

namespace OcarinaForge.Project.Tests;

/// <summary>
/// The Godot editor unloads the project's code (Forge's libraries with it) from a collectible load context when it builds
/// again. These load Forge's library into one, serialize one of its types as the editor's blocks and manifests do, and
/// unload it: with <see cref="AssemblyUnload.Register"/> it is collected, without it System.Text.Json's cache keeps it.
/// </summary>
[Trait("Area", "Core")]
public sealed class AssemblyUnloadTests
{
    [Fact]
    public void TheFrameworkStillOffersTheWayToClearItsJsonCache() => Assert.True(AssemblyUnload.ClearJsonCache());

    [Fact]
    public void ForgesLibraryUnloadsAfterItSerializedOneOfItsTypes()
    {
        Assert.True(Collected(UseAndUnload(register: true)), "with the hook the context is collected");
    }

    [Fact]
    public void WithoutTheHookTheJsonCacheKeepsTheLibraryLoaded()
    {
        // (the test's own check: without it, the test above could pass for another reason)
        var alive = UseAndUnload(register: false);
        bool collected = Collected(alive);
        AssemblyUnload.ClearJsonCache();
        Assert.False(collected, "System.Text.Json's cache holds the unloaded library");
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static WeakReference UseAndUnload(bool register)
    {
        string folder = Path.GetDirectoryName(typeof(AssemblyUnload).Assembly.Location)!;
        var context = new AssemblyLoadContext("project-" + Guid.NewGuid().ToString("N"), isCollectible: true);
        context.Resolving += (ctx, name) =>
        {
            string path = Path.Combine(folder, name.Name + ".dll");
            return File.Exists(path) ? ctx.LoadFromAssemblyPath(path) : null;
        };
        var library = context.LoadFromAssemblyPath(Path.Combine(folder, "OcarinaForge.Project.dll"));
        if (register)
            library.GetType("OcarinaForge.Project.AssemblyUnload")!.GetMethod("Register")!.Invoke(null, null);
        var action = library.GetType("OcarinaForge.Project.Blocks")!.GetMethod("NewAction", BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, ["log", "flag"])!;
        Assert.NotEmpty(JsonSerializer.Serialize(action, action.GetType()));
        context.Unload();
        return new WeakReference(context);
    }

    static bool Collected(WeakReference context)
    {
        for (int i = 0; i < 20 && context.IsAlive; i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }
        return !context.IsAlive;
    }
}
