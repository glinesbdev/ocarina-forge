using Xunit;

namespace OcarinaForge.Project.Tests;

/// <summary>A flag that resets on load (<see cref="ProjectFlag.Resets"/>): what is kept of it, and what the script does.</summary>
[Trait("Area", "Quests")]
public sealed class ResetFlagsTests : IDisposable
{
    readonly TempFolder _root = new("forge-resets");

    string Project => _root.Path;

    string Script => Path.Combine(ModScripts.Path(Project), KeptFlags.Generated);

    public void Dispose() => _root.Dispose();

    [Fact]
    public void AFlagIsKeptOrResetsOrNeitherAndOnlyWhatIsSaidIsWritten()
    {
        ProjectFlags.Put(Project, new ProjectFlag("Plain"));
        Assert.DoesNotContain("resets", File.ReadAllText(ProjectFlags.File(Project)));
        ProjectFlags.Put(Project, new ProjectFlag("Again", Resets: true));
        ProjectFlags.Put(Project, new ProjectFlag("Mine", Kept: true));
        Assert.Equal([new ProjectFlag("Plain"), new ProjectFlag("Again", Resets: true), new ProjectFlag("Mine", Kept: true)], ProjectFlags.Read(Project).Flags);
        Assert.Equal(["Again", "Mine"], KeptFlags.Of(Project).Select(flag => flag.Name));

        // A file by hand that says both: what the save holds is not to be lost.
        File.WriteAllText(ProjectFlags.File(Project), """{"flags":[{"name":"Both","kept":true,"resets":true}]}""");
        Assert.Equal([new ProjectFlag("Both", Kept: true)], ProjectFlags.Read(Project).Flags);
    }

    [Fact]
    public void TheScriptOfAProjectWithoutSuchAFlagIsWhatItWas()
    {
        string plain = KeptFlags.Compile([new ProjectFlag("Mine", Kept: true)]);
        Assert.DoesNotContain("resets", plain);
        Assert.Contains("\"Mine\": flag(false, 0),", plain);

        string both = KeptFlags.Compile([new ProjectFlag("Mine", Kept: true), new ProjectFlag("Again", Default: 1, Resets: true)]);
        Assert.Contains("\"Mine\": flag(false, 0),", both);
        Assert.Contains("\"Again\": flag(false, 1, true),", both);
        Assert.Contains("if (!one.resets) try { value = save.get(name); }", both);
        Assert.Contains("if (all[name].resets) return;", both);
    }

    [Fact]
    public void OneFlagThatResetsIsEnoughForTheScript()
    {
        ProjectFlags.Put(Project, new ProjectFlag("Again"));
        Assert.False(File.Exists(Script));
        ProjectFlags.Put(Project, new ProjectFlag("Again", Resets: true));
        Assert.Contains("\"Again\": flag(false, 0, true),", File.ReadAllText(Script));
        Assert.Contains($"import \"./{KeptFlags.Generated}\";", File.ReadAllText(Path.Combine(ModOverlay.Path(Project), ModScripts.Entry)));
    }

    [LongshotFact]
    public void EachLoadPutsItBackInLongshotsFakeGame()
    {
        ProjectFlags.Put(Project, new ProjectFlag("Again", Resets: true));
        ProjectFlags.Put(Project, new ProjectFlag("Lit", Default: 1, Resets: true));
        ProjectFlags.Put(Project, new ProjectFlag("Mine", Kept: true));
        ProjectFlags.Put(Project, new ProjectFlag("Plain"));
        var check = ScriptCheck.Run(LongshotFactAttribute.Program(), Project, "local/test");
        Assert.True(check.Ran && check.Ok, string.Join("; ", check.Problems.Select(item => $"{item.File}:{item.Line} {item.Text}")));
        FakeGame.Run(LongshotFactAttribute.Program(), Project, """
            export default {
              "puts it back at each load": { fake: true, run: async (game, assert) => {
                await game.start();
                const names = ["Again", "Lit", "Mine", "Plain"];
                const now = () => names.map((name) => game.flag(name)).join("");
                // (the game itself changes none of a mod's flags as a save loads)
                const play = async (map) => {
                  game.setState({ mode: "loading" });
                  await game.frames(1);
                  game.enterMap(map);
                  await game.frames(6);
                };
                const press = async () => {
                  for (const name of names) game.setFlag(name, name === "Lit" ? 0 : 1, { kind: "bool" });
                  await game.frames(3);
                };
                for (const name of names) game.setFlag(name, name === "Lit" ? 1 : 0, { kind: "bool" });
                await play("test-field");
                assert.equal(now(), "0100");
                await press();
                assert.equal(now(), "1011");
                // Another map is no load: all stay.
                await play("ask-field");
                assert.equal(now(), "1011");
                game.saveGame(2);
                await game.frames(2);

                // The same save, loaded again in the same run.
                game.reload();
                await play("test-field");
                assert.equal(now(), "0111");
                assert.equal(JSON.stringify(game.storedData("save", 2)).includes("Again"), false);

                // Another slot, in which nothing was ever kept.
                await press();
                game.loadSlot(5);
                await play("test-field");
                assert.equal(now(), "0101");

                // The title and a new game.
                await press();
                game.toTitle();
                await game.frames(2);
                game.loadSlot(7);
                await play("test-field");
                assert.equal(now(), "0101");
              } },
            };
            """);
    }
}
