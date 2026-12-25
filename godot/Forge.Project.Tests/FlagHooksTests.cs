using OcarinaForge.Project;
using Xunit;

namespace OcarinaForge.Project.Tests;

[Trait("Area", "Quests")]
public sealed class FlagHooksTests : IDisposable
{
    readonly string _project = Path.Combine(Path.GetTempPath(), "forge-hooks-" + Guid.NewGuid().ToString("N"));

    public FlagHooksTests() => Directory.CreateDirectory(_project);

    public void Dispose()
    {
        try { Directory.Delete(_project, true); } catch (IOException) { }
    }

    string Src(string name) => Path.Combine(ModScripts.Path(_project), name);

    [Fact]
    public void MakesAScriptOfItsOwnAndLeavesTheMainScriptBeAndImportsIt()
    {
        Directory.CreateDirectory(ModScripts.Path(_project));
        File.WriteAllText(Src("main.ts"), "// mine\nlog.info(\"hi\");\n");
        var (name, created) = FlagHooks.Add(_project, "Shop_SelectItemIndex");
        Assert.True(created);
        Assert.Equal("hook-Shop_SelectItemIndex.ts", name);
        string text = File.ReadAllText(Src(name));
        Assert.Contains("const FLAG = \"Shop_SelectItemIndex\";", text);
        Assert.Contains("flags.has(FLAG)", text);
        Assert.Contains("flagChanged.on(", text);
        Assert.Contains("mapLoaded.on(", text);
        string entry = File.ReadAllText(Src("main.ts"));
        Assert.Contains("import \"./hook-Shop_SelectItemIndex.ts\";", entry);
        Assert.Contains("// mine\nlog.info(\"hi\");", entry);
        Assert.Contains("state.read", ModScripts.Permissions(_project));
        Assert.Contains(name, ModScripts.Files(_project));
    }

    [Fact]
    public void AnExistingHookIsNeverOverwrittenAndImportsAreNotRepeated()
    {
        FlagHooks.Add(_project, "PlayerStatus.Life");
        string file = Src("hook-PlayerStatus-Life.ts");
        File.WriteAllText(file, File.ReadAllText(file) + "// player's change\n");
        var (_, created) = FlagHooks.Add(_project, "PlayerStatus.Life");
        Assert.False(created);
        Assert.EndsWith("// player's change\n", File.ReadAllText(file));
        string entry = File.ReadAllText(Src("main.ts"));
        Assert.Equal(1, entry.Split("hook-PlayerStatus-Life.ts").Length - 1);
    }

    [Fact]
    public void MakesTheEntryScriptWhenTheModHasNone()
    {
        Assert.False(ModScripts.HasEntry(_project));
        FlagHooks.Add(_project, "Shop_SelectItemPrice");
        Assert.True(ModScripts.HasEntry(_project));
        Assert.Contains("hook-Shop_SelectItemPrice.ts", File.ReadAllText(Src("main.ts")));
    }

    [Theory]
    [InlineData("a\"b")]
    [InlineData("")]
    [InlineData("x y")]
    [InlineData("a;b")]
    [InlineData("../x")]
    public void RefusesANameThatCouldBreakOutOfTheString(string flag)
    {
        Assert.False(FlagHooks.ValidFlag(flag));
        Assert.Throws<InvalidOperationException>(() => FlagHooks.Add(_project, flag));
        Assert.Empty(ModScripts.Files(_project));
    }

    [Fact]
    public void TheScriptUsesOnlyThePermissionItAsksFor()
    {
        Assert.Equal(["state.read"], ModScripts.Detect(FlagHooks.Text("Shop_Flag")));
    }
}
