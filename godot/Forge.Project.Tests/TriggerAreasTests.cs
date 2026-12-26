using Xunit;

namespace OcarinaForge.Project.Tests;

/// <summary>The list of the maps' trigger areas, and the script made from it.</summary>
[Trait("Area", "Maps")]
public sealed class TriggerAreasTests : IDisposable
{
    const string Child = "res://maps/child/Test.tscn", Adult = "res://maps/adult/Test.tscn";

    readonly TempFolder _root = new("forge-areas");
    string Project => _root.Path;

    public void Dispose() => _root.Dispose();

    static TriggerArea Box(string name, double x = 0, string map = "test-field", double yaw = 0) => new(name, map, x, 1, 0, 4, 2, 2, yaw);

    string Script => Path.Combine(ModScripts.Path(Project), TriggerAreas.Generated);

    [Fact]
    public void KeepsTheAreasOfEachScene()
    {
        // A map without areas leaves nothing behind.
        Assert.Empty(TriggerAreas.Put(Project, Child, []));
        Assert.False(Directory.Exists(ModOverlay.Path(Project)));

        Assert.Empty(TriggerAreas.Put(Project, Child, [Box("Gate"), Box("Bridge", 10)]));
        Assert.Empty(TriggerAreas.Put(Project, Adult, [Box("Gate", map: "other-field")]));
        Assert.Equal(["Bridge", "Gate"], TriggerAreas.Names(Project));
        Assert.Equal(3, TriggerAreas.Read(Project).Count);
        Assert.Contains("map: \"other-field\"", File.ReadAllText(Script));

        // Saved again, a scene's areas are the ones it has now, and the other scene keeps its own.
        TriggerAreas.Put(Project, Child, [Box("Well")]);
        Assert.Equal(["Gate", "Well"], TriggerAreas.Names(Project));
        // The script stays when the last is gone: a script that is not there stops a mod that imports it.
        TriggerAreas.Put(Project, Child, []);
        TriggerAreas.Put(Project, Adult, []);
        Assert.Empty(TriggerAreas.Names(Project));
        Assert.StartsWith(TriggerAreas.Marker, File.ReadAllText(Script));
    }

    [Fact]
    public void AnAreaThatIsNotCompleteIsLeftOutAndNamed()
    {
        var said = TriggerAreas.Put(Project, Child, [Box("Gate"), Box(""), Box("2nd gate"), Box("Flat") with { Height = 0 }, Box("Nowhere", map: "")]);
        Assert.Equal(4, said.Count);
        Assert.Contains("A trigger area with no name", said[0]);
        Assert.Contains("\"2nd gate\" cannot be its name", said[1]);
        Assert.Contains("no size", said[2]);
        Assert.Contains("no map", said[3]);
        Assert.Equal(["Gate"], TriggerAreas.Names(Project));
    }

    [Fact]
    public void AScriptChangedByHandIsLeftAsItIs()
    {
        TriggerAreas.Put(Project, Child, [Box("Gate")]);
        string mine = File.ReadAllText(Script) + "// mine\n";
        File.WriteAllText(Script, mine);
        Assert.Contains("changed by hand", Assert.Single(TriggerAreas.Put(Project, Child, [Box("Well")])));
        Assert.Equal(mine, File.ReadAllText(Script));
        Assert.Equal(["Well"], TriggerAreas.Names(Project));
        File.Delete(Script);
        Assert.False(TriggerAreas.Refresh(Project));
        Assert.True(TriggerAreas.Refresh(Project, needed: true));
        Assert.Contains("\"Well\"", File.ReadAllText(Script));
    }

    [Fact]
    public void AListThatCannotBeReadIsNeverWrittenOver()
    {
        TriggerAreas.Put(Project, Child, [Box("Gate")]);
        foreach (string text in new[] { "{", "{}", "{ \"format\": 99, \"scenes\": [] }" })
        {
            File.WriteAllText(TriggerAreas.Path(Project), text);
            Assert.Throws<InvalidOperationException>(() => TriggerAreas.Put(Project, Child, [Box("Well")]));
            Assert.Empty(TriggerAreas.Names(Project));
            Assert.Equal(text, File.ReadAllText(TriggerAreas.Path(Project)));
        }
    }

    [Fact]
    public void ADeletedScriptIsWrittenAgainWhileThereAreAreas()
    {
        TriggerAreas.Put(Project, Child, [Box("Gate")]);
        string path = $"mod/{ModScripts.Folder}/{TriggerAreas.Generated}";
        Assert.True(ScriptImports.IsGenerated(path["mod/".Length..]));
        File.Delete(Script);
        var outcome = ModFileChanges.Deleted(Project, [path]);
        Assert.Contains("from the mod's maps' trigger areas", Assert.Single(outcome.Done));
        Assert.True(File.Exists(Script));
        TriggerAreas.Put(Project, Child, []);
        File.Delete(Script);
        Assert.Empty(ModFileChanges.Deleted(Project, [path]).Done);
        Assert.False(File.Exists(Script));
    }

    [LongshotFact]
    public void LinkWalkingInAndOutIsToldInLongshotsFakeGame()
    {
        // The second box is turned a quarter: long along z, where the first is long along x.
        TriggerAreas.Put(Project, Child, [Box("Gate"), Box("Turned", 20, yaw: 90), Box("Two", 40), Box("Two", 43), Box("Away", map: "other-field")]);
        ModScripts.Create(Project, new ScriptTemplate("mine", "Mine", "", "main.ts", [], $$"""
            import { areas } from "./{{TriggerAreas.Generated}}";
            import log from "longshot/log";
            for (const area of ["Gate", "Turned", "Two", "Away", "Nothing"]) {
              areas.onEnter(area, (e) => log.info(`in ${e.area} ${e.map} ${areas.isInside(area)}`));
              areas.onLeave(area, (e) => log.info(`out ${e.area} ${e.map} ${areas.isInside(area)}`));
            }
            areas.onEnter("Gate", () => { throw new Error("mine"); });
            areas.onEnter("Gate", () => log.info("still told"));
            """), "main.ts");
        ModScripts.AddNeeded(Project);
        var check = ScriptCheck.Run(LongshotFactAttribute.Program(), Project, "local/test");
        Assert.True(check.Ran && check.Ok, string.Join("; ", check.Problems.Select(item => $"{item.File}:{item.Line} {item.Text}")));
        FakeGame.Run(LongshotFactAttribute.Program(), Project, """
            export default {
              "tells where Link is": { fake: true, run: async (game, assert) => {
                const at = async (x, y, z) => {
                  const from = game.logs.length;
                  game.setPlayer({ position: { x, y, z } });
                  await game.frames(3);
                  return game.logs.slice(from).map((l) => l.text).join("; ");
                };
                game.enterMap("test-field");
                await at(-5, 0, 0);
                assert.ok(game.logs.some((l) => l.text === 'No map has a trigger area called "Nothing".'), JSON.stringify(game.logs));
                assert.ok(!game.logs.some((l) => l.text.startsWith("in ")));
                // On the ground the box stands on; a listener that throws does not stop the next.
                const first = await at(-1.9, 0, 0);
                assert.ok(first.startsWith("in Gate test-field true"), first);
                assert.ok(first.includes("mine") && first.endsWith("still told"), first);
                assert.equal(await at(1.9, 0, 0.9), "");
                assert.equal(await at(1.9, 0, 1.1), "out Gate test-field false");
                assert.equal(await at(1.9, 2.5, 0), "");
                assert.equal(await at(21.5, 0, 0), "");
                assert.equal(await at(20, 0, 1.9), "in Turned test-field true");
                // From one box of an area into its other is no leaving.
                assert.equal(await at(40, 0, 0), "out Turned test-field false; in Two test-field true");
                assert.equal(await at(43, 0, 0), "");
                // A map that goes is left, and one that loads around him is entered.
                const from = game.logs.length;
                game.setPlayer({ position: { x: 0, y: 0, z: 0 } });
                game.enterMap("other-field");
                await game.frames(6);
                assert.equal(game.logs.slice(from).map((l) => l.text).join("; "), "out Two test-field false; in Away other-field true");
              } },
            };
            """);
    }
}
