using OcarinaForge.Project;
using Xunit;

namespace OcarinaForge.Project.Tests;

/// <summary>The catalog of events: every trigger, its holes, and conditions on what it brings.</summary>
public sealed class BlockEventsTests : IDisposable
{
    readonly string _root = Path.Combine(Path.GetTempPath(), "forge-events-" + Guid.NewGuid().ToString("N"));
    readonly string _project;

    public BlockEventsTests()
    {
        _project = Path.Combine(_root, "project");
        Directory.CreateDirectory(Path.Combine(_project, "mod"));
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch (IOException) { }
    }

    static BlockRow Of(BlockTrigger when, params BlockAction[] then) => new(when, new ValueCondition("any", "0"), [], [.. then]);

    static string? Builder() => new[]
    {
        Environment.GetEnvironmentVariable("LONGSHOT_BUILDER"),
        @"C:\Users\gline\src\longshot-mod-api-next\target\x86_64-pc-windows-gnullvm\release\longshot-builder.exe",
    }.FirstOrDefault(path => !string.IsNullOrEmpty(path) && File.Exists(path));

    [Fact]
    public void EveryTriggerComesFromTheCatalogAndANewRuleOfEachIsComplete()
    {
        Assert.Equal(["flag", "map", "item", "actor", "hit", "link-hit", "died"], Blocks.TriggerKinds.Select(item => item.Kind));
        Assert.Equal(Blocks.Triggers, BlockEvents.All.Select(item => item.Block));
        foreach (var when in BlockEvents.All)
        {
            string arg = when.Arg switch { "flag" => "Shop_Flag", "actor" => "Enemy_Octorok", _ => "" };
            var row = Blocks.NewRow(when.Kind, arg, null);
            Assert.Empty(Blocks.ProblemsOf(row));
            Assert.All(System.Text.RegularExpressions.Regex.Matches(row.Then[0].Text, @"\{(\w+)\}"),
                hole => Assert.Contains(hole.Groups[1].Value, when.Holes));
        }
        Assert.Equal("When Enemy_Octorok is hit", Blocks.NameOf(Blocks.NewRow("hit", "Enemy_Octorok", null)));
        Assert.Equal("When an actor is hit", Blocks.NameOf(Blocks.NewRow("hit", "", null)));
        Assert.Equal("When Link is hit", Blocks.NameOf(Blocks.NewRow("link-hit", "", null)));
        Assert.Equal("When an actor is defeated", Blocks.NameOf(Blocks.NewRow("died", "", null)));
        // The triggers that were there keep their titles.
        Assert.Equal("When KokiriForest_Child loads", Blocks.NameOf(Blocks.NewRow("map", "KokiriForest_Child", null)));
        Assert.Equal("Shop_Flag", Blocks.NameOf(Blocks.NewRow("flag", "Shop_Flag", null)));
        Assert.Equal("New rule", Blocks.NameOf(Blocks.NewRow("flag", "", null)));
        // An actor's hit and Link's were run in a game (2026-12-04); a defeat was not, nor what a hit brings.
        Assert.All(new[] { Blocks.ActorHit, Blocks.LinkHit }, kind => Assert.Equal(BlockStatus.Proven, kind.Status));
        Assert.Equal(BlockStatus.Preview, Blocks.ActorDefeated.Status);
        // What a hit brings, each on its own: its size, what hit and who dealt it were seen; the life it left was not; whose hit was
        // seen wrong (other for a blow from Link) and is left out.
        var hit = Blocks.NewRow("hit", "Enemy_Tektite_Blue", null);
        Assert.Equal(["the log's {life}"], Blocks.StatusesOf(hit).Where(item => item.Status != BlockStatus.Proven).Select(item => item.What));
        Assert.Equal(RowBadge.Proven, Blocks.BadgeOf(hit with { Then = [BlockValues.Change("hearts", "", "sub", "1")] }));
        Assert.Equal(RowBadge.Proven, Blocks.BadgeOf(hit with { Then = [BlockValues.Change("hearts", "", "sub", "1")], And = [new BlockCondition("event.owner", "", "eq", "Player")] }));
        Assert.Equal(RowBadge.Preview, Blocks.BadgeOf(hit with { Then = [BlockValues.Change("hearts", "", "sub", "1")], And = [new BlockCondition("event.life", "", "eq", "0")] }));
        var whose = hit with { And = [new BlockCondition("event.kind", "", "eq", "player")] };
        Assert.Equal(RowBadge.Error, Blocks.BadgeOf(whose));
        Assert.Contains(Blocks.ProblemsOf(whose), item => item.Contains("whose hit is left out") && item.Contains("who dealt it is Player"));
        Assert.DoesNotContain(Blocks.SubjectsFor("hit"), item => item.Id == "event.kind");
    }

    [Fact]
    public void AHitListensForTheGamesHitsAndItsConditionsTestWhatHitAndHowHard()
    {
        var arrow = Blocks.NewRow("hit", "Enemy_Octorok", "Arrow") with
        {
            And = [new BlockCondition("event.source", "", "eq", "Item_Arrow"), new BlockCondition("event.amount", "", "ge", "2")],
        };
        Assert.Empty(Blocks.ProblemsOf(arrow));
        string code = Blocks.Compile([arrow]).Text;
        Assert.Contains("actors.damaged.on((e) => {", code);
        Assert.Contains("  if (e.sourceType === \"Item_Arrow\" && e.amount >= 2) {", code);
        Assert.Contains("log.info(`${e.file} was hit by ${e.sourceType} for ${e.amount}, ${e.life} left`);", code);
        Assert.Contains("}, { file: \"Enemy_Octorok\" });", code);
        Assert.Contains("import actors from \"longshot/actors\";", code);
        Assert.Equal("event.source == \"Item_Arrow\" && event.amount >= 2", Blocks.ConditionLine(arrow.And));
        Assert.Contains("if what hit is Item_Arrow and the hit's size is at least 2", Blocks.Describe(arrow));
        // Every actor: no filter. Link: the game's type for him.
        Assert.EndsWith("});", Blocks.Compile([Blocks.NewRow("hit", "", null)]).Text.TrimEnd().Split('\n').Last());
        Assert.Contains("}, { type: \"Player\" });", Blocks.Compile([Blocks.NewRow("link-hit", "", null)]).Text);
        Assert.Contains("actors.died.on((e) => {", Blocks.Compile([Blocks.NewRow("died", "Enemy_Keese", null)]).Text);
        // What hit is a name: is / is not; the hit's size a number.
        Assert.Equal(["eq", "ne"], Blocks.OpsFor("event.source"));
        Assert.Equal("is not", Blocks.OpWords("event.source", "ne"));
        Assert.Contains("ge", Blocks.OpsFor("event.amount"));
        // The subjects of a hit's rule are every value and then what the hit brings.
        Assert.Equal(["event.amount", "event.life", "event.source", "event.owner"],
            Blocks.SubjectsFor("hit").Skip(Blocks.Subjects.Length).Select(item => item.Id));
        Assert.Equal(Blocks.Subjects.Length, Blocks.SubjectsFor("map").Length);
        Assert.Equal(new BlockCondition("event.source", "", "eq", ""), Blocks.NewTest("event.source"));

        // What is missing, and a test of what another trigger brings.
        Assert.Contains(Blocks.ProblemsOf(arrow with { And = [new BlockCondition("event.source", "", "eq", "")] }), item => item.Contains("name what what hit is"));
        Assert.Contains(Blocks.ProblemsOf(arrow with { And = [new BlockCondition("event.amount", "", "ge", "x")] }), item => item.Contains("not a number"));
        var onMap = arrow with { When = new BlockTrigger("map", "") };
        Assert.Contains(Blocks.ProblemsOf(onMap), item => item.Contains("the hit's size comes with another trigger"));
        // A change of trigger drops the old event's tests (and an emptied group), and keeps a log line that reads values.
        var mixed = arrow with
        {
            And = [new BlockCondition("hearts", "", "ge", "1"), BlockCondition.Of("any", new BlockCondition("event.life", "", "eq", "0"))],
            Then = [Blocks.Log("{hearts} hearts")],
        };
        var moved = Blocks.WithTrigger(mixed, "map");
        Assert.Equal([new BlockCondition("hearts", "", "ge", "1")], moved.And);
        Assert.Equal("{hearts} hearts", moved.Then[0].Text);
        Assert.Empty(Blocks.ProblemsOf(moved));
    }

    [Fact]
    public void AnActorMadeToAppearCanBeLimitedAtATimeOrInAll()
    {
        var map = new BlockTrigger("actor", "Enemy_Octorok");
        BlockAction Spawn(string number, string op) => new("spawn", "", "Npc_Hylia_Malon_Child", number, op, new BlockPlace(Side: "behind", Facing: "toward"));
        // No limit: the code it always made, and Proven (a run made it near Link).
        var free = Of(map, Spawn("", ""));
        Assert.Empty(Blocks.ProblemsOf(free));
        Assert.Contains("  spawnAt(\"Npc_Hylia_Malon_Child\", () => near(\"behind\", 2, \"toward\"));", Blocks.Compile([free]).Text);
        Assert.Equal(RowBadge.Proven, Blocks.BadgeOf(free));
        // At most 2 at a time, and 5 in all: the action's own slot (row 1, action 1) is counted.
        var two = Of(map, Spawn("2", "alive"));
        Assert.Empty(Blocks.ProblemsOf(two));
        string code = Blocks.Compile([two]).Text;
        Assert.Contains("spawnAt(\"Npc_Hylia_Malon_Child\", () => near(\"behind\", 2, \"toward\"), \"1.1\", 2, true);", code);
        Assert.Contains("if ((alive ? m.keys.length + m.asked : m.all) >= most) return;", code);
        Assert.Contains("spawnAt(\"Npc_Hylia_Malon_Child\", () => near(\"behind\", 2, \"toward\"), \"1.1\", 5, false);", Blocks.Compile([Of(map, Spawn("5", "total"))]).Text);
        Assert.Contains("at most 2 at a time", Blocks.Describe(two));
        Assert.EndsWith(".atMost(2)", Blocks.CodeLine(two.Then[0]));
        // At a time was run in a game (2026-12-04); in all was not.
        Assert.Equal(RowBadge.Proven, Blocks.BadgeOf(two));
        Assert.Equal(RowBadge.Preview, Blocks.BadgeOf(Of(map, Spawn("5", "total"))));
        // The count is a whole number from 1 to 64.
        Assert.Contains(Blocks.ProblemsOf(Of(map, Spawn("0", "alive"))), item => item.Contains("from 1 to 64"));
        Assert.Contains(Blocks.ProblemsOf(Of(map, Spawn("65", "total"))), item => item.Contains("from 1 to 64"));
        Assert.Contains(Blocks.ProblemsOf(Of(map, Spawn("2", "often"))), item => item.Contains("how many it makes"));
    }

    [Fact]
    public void TheNewTriggersPassLongshotsCheck()
    {
        if (Builder() is not { } program) return;
        var rows = new List<BlockRow>
        {
            Blocks.NewRow("hit", "Enemy_Octorok", null) with
            {
                And = [new BlockCondition("event.source", "", "eq", "Item_Arrow"), new BlockCondition("event.owner", "", "eq", "Player"),
                    new BlockCondition("event.amount", "", "ge", "2"), new BlockCondition("event.life", "", "eq", "0"),
                    new BlockCondition("event.owner", "", "ne", "Player")],
            },
            Blocks.NewRow("hit", "", null),
            Blocks.NewRow("link-hit", "", null) with { Then = [Blocks.Log("{source} {owner} {kind} {amount} {life} {hearts}")] },
            Blocks.NewRow("died", "Enemy_Keese", null),
            Blocks.NewRow("died", "", null),
            Blocks.NewRow("actor", "Enemy_Octorok", null) with
            {
                Then = [new BlockAction("spawn", "", "Npc_Hylia_Malon_Child", "2", "alive", new BlockPlace(Side: "behind", Facing: "toward")),
                    new BlockAction("spawn", "", "Enemy_Keese", "5", "total", new BlockPlace())],
            },
        };
        Blocks.Save(_project, rows, []);
        var result = ScriptCheck.Run(program, _project, "local/test");
        Assert.True(result.Ran && result.Ok, string.Join("; ", result.Problems.Select(item => $"{item.File}:{item.Line} {item.Text}")));
        Assert.Contains("actors.read", ModScripts.Permissions(_project));
    }
}
