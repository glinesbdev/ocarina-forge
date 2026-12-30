using OcarinaForge.Import;
using OcarinaForge.Project;
using Xunit;

namespace OcarinaForge.Project.Tests;

/// <summary>The palette read from the API's generated types, and the catalog of the game's flags found in a dump.</summary>
[Trait("Area", "Blocks")]
public sealed class BlocksPaletteTests : IDisposable
{
    readonly string _root = Path.Combine(Path.GetTempPath(), "forge-palette-" + Guid.NewGuid().ToString("N"));

    public BlocksPaletteTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch (IOException) { }
    }

    const string Types = """
        declare module "longshot/game" {
          /**
           * A flag changed. Only flags a listener named are read.
           *
           * @permission state.read
           * @feature game.flagChanged
           * @since 0.1
           */
          export const flagChanged: WatchedEvent<FlagChange, FlagFilter>;

          /**
           * A map finished loading.
           *
           * @permission state.read
           * @feature game.mapLoaded
           */
          export const mapLoaded: Event<MapLoaded>;

          export namespace flags {
            /**
             * Whether a flag exists.
             *
             * @permission state.read
             * @feature game.flags.has
             */
            export function has(name: string): boolean;
            /**
             * Writes a flag. **Preview**: not confirmed by a run yet.
             *
             * @permission state.write
             * @feature game.flags.set
             */
            export function set(name: string, value: number): boolean;
          }
        }
        declare module "longshot/log" {
          /**
           * An ordinary line.
           *
           * @permission none
           * @feature log.info
           */
          export function info(...parts: unknown[]): void;
        }
        declare module "longshot/rules" {
          export interface DamageRules {
            /**
             * Adds a rule on this side.
             *
             * @permission state.write
             * @feature `<binding>.add`
             */
            add(rule: DamageRule): Rule;
          }
          /**
           * The hits Link takes.
           *
           * @feature rules.damageTaken
           */
          export const damageTaken: DamageRules;
        }
        declare module "longshot/actors" {
          /**
           * An actor appeared.
           *
           * @permission actors.read
           * @feature actors.spawned
           */
          export const spawned: FilteredEvent<ActorEvent, ActorFilter>;
        }
        /** Say PlayerStatus.Life, PlayerStatus.MaxLife and Sequence_IsChildhood. */
        """;

    [Fact]
    public void ReadsEventsFunctionsAndTagsFromTheGeneratedTypes()
    {
        var members = ApiPalette.Read(Types);
        var flag = members.Single(item => item.Name == "flagChanged");
        Assert.Equal(("longshot/game", "event", "state.read", "game.flagChanged"), (flag.Module, flag.Kind, flag.Permission, flag.Feature));
        Assert.Equal("A flag changed.", flag.Summary);
        Assert.Contains(members, item => item.Name == "flags.has" && item.Kind == "function");
        Assert.Equal("none", members.Single(item => item.Module == "longshot/log" && item.Name == "info").Permission);
        Assert.Equal("state.write", members.Single(item => item.Name == "add" && item.Owner == "DamageRules").Permission);
        Assert.True(members.Single(item => item.Name == "flags.set").Preview);
        Assert.False(members.Single(item => item.Name == "flags.has").Preview);
    }

    [Fact]
    public void BuildsThePaletteWithPermissionsPreviewAndWhatCanBeBuilt()
    {
        var entries = ApiPalette.Entries(ApiPalette.Read(Types));
        var trigger = entries.Single(item => item.Title == "a game flag changes");
        Assert.Equal(("trigger", "state.read", true, false), (trigger.Kind, trigger.Permission, trigger.Buildable, trigger.Preview));
        Assert.True(entries.Single(item => item.Title == "a map loads").Buildable);
        Assert.True(trigger.Proven);
        Assert.False(entries.Single(item => item.Title == "a map loads").Proven);
        Assert.Equal("none", entries.Single(item => item.Title == "write to the log").Permission);
        var set = entries.Single(item => item.Title == "set a game flag");
        Assert.True(set.Preview);
        Assert.Equal("state.write", set.Permission);
        var rule = entries.Single(item => item.Title == "change the damage Link takes");
        Assert.Equal(("state.write", "rules.damageTaken"), (rule.Permission, rule.Feature));
        Assert.Contains(entries, item => item.Title == "an actor appears" && item.Permission == "actors.read");
        // The toggle's filter: with Preview hidden, those marked Preview are gone and the rest stay.
        Assert.DoesNotContain(entries.Where(item => !item.Preview), item => item.Title == "set a game flag");
    }

    [Fact]
    public void DocumentedFlagsAreTheStructPathsAndSequenceFlagsOfTheText()
    {
        Assert.Equal(["PlayerStatus.Life", "PlayerStatus.MaxLife", "Sequence_IsChildhood"], ApiPalette.DocumentedFlags(Types));
    }

    [Fact]
    public void VerifySaysWhenTheApiDisagreesWithTheBlocks()
    {
        Assert.Empty(ApiPalette.Verify(ApiPalette.Read(Types)));
        string changed = Types.Replace("@permission state.read\n   * @feature game.flagChanged", "@permission state.write\n   * @feature game.flagChanged");
        Assert.Contains(ApiPalette.Verify(ApiPalette.Read(changed)), item => item.Contains("flagChanged needs state.write"));
        Assert.Contains(ApiPalette.Verify([]), item => item.Contains("no flagChanged"));
    }

    [LongshotFact]
    public void TheRealBuildersTypesAgreeWithTheBlocks()
    {
        string program = LongshotFactAttribute.Program();
        string? types = ApiPalette.Generate(program, out string why);
        Assert.True(types is not null, why);
        var members = ApiPalette.Read(types);
        Assert.True(members.Count > 500, members.Count.ToString());
        Assert.Empty(ApiPalette.Verify(members));
        var entries = ApiPalette.Entries(members);
        Assert.Contains(entries, item => item.Title == "a game flag changes" && item.Buildable && item.Permission == "state.read");
        Assert.Contains(entries, item => item.Title == "change the damage Link takes" && item.Permission == "state.write");
        Assert.Contains(entries, item => item.Preview);
        Assert.Contains("PlayerStatus.Life", ApiPalette.DocumentedFlags(types));
        // The names a block offers from a list of Longshot's own: one added there has to be added to the block (AGENTS.md, "Blocks").
        string[] Names(string type) => [.. System.Text.RegularExpressions.Regex.Matches(
            System.Text.RegularExpressions.Regex.Match(types, $"export type {type} = ([^;]+);").Groups[1].Value, "\"(\\w+)\"").Select(match => match.Groups[1].Value).Order()];
        Assert.Equal(Names("DamageType"), BlockEvents.HitWith.Select(item => item.Name).Order());
        Assert.Equal(Names("GuardReaction").Append("other").Order(), BlockEvents.BlockReactions.Select(item => item.Name).Order());
        Assert.Equal(Names("EquipmentSlot"), BlockValues.Equipment.Select(item => item.Slot).Distinct().Order());
        Assert.Equal(Names("DamageSourceKind"), BlockEvents.AnyField("hit:kind")!.Choices!.Select(item => item.Name).Order());
        // A damage rate in the game's files is named by the same kinds.
        Assert.Equal(Names("DamageType"), ActorFacter.Weapons.Select(name => char.ToLowerInvariant(name[0]) + name[1..]).Order());
        Assert.Contains($"a mod has at most {Blocks.MostRules} of them at once", types);
        Assert.Equal(Names("Song"), GameBlocks.Songs.Select(item => item.Name).Order());
        // Every call the editor says it builds is there, and every trigger listens to an event that is, with the permission it says.
        Assert.All(ApiPalette.Built, key => Assert.Contains(members, item => item.Module + "." + item.Name == key || item.Module + "." + item.Name == key[..key.LastIndexOf('.')]));
        Assert.All(BlockEvents.All, when =>
        {
            var on = System.Text.RegularExpressions.Regex.Match(when.Listen, @"^(?:(actors)\.)?(\w+)\.on\(");
            if (!on.Success) return;
            string module = on.Groups[1].Length > 0 ? "longshot/actors" : members.First(item => item.Name == on.Groups[2].Value && item.Kind == "event").Module;
            Assert.Equal(when.Block.Permission, ApiPalette.PermissionOf(members, module, on.Groups[2].Value));
        });
        // What the other new blocks call.
        foreach (var (module, name, kind) in new[]
                 {
                     ("longshot/navi", "say", GameBlocks.NaviSays), ("longshot/audio", "play", GameBlocks.PlaySound),
                     ("longshot/world", "travel", GameBlocks.Travel), ("longshot/game", "state", GameBlocks.TimeIs), ("longshot/actors", "playSound", SoundBlocks.ActorSound),
                 })
            Assert.Equal(kind.Permission, ApiPalette.PermissionOf(members, module, name));
    }

    // ---- the flags of the game ----

    static Dictionary<string, object?> Row(string name) => new() { ["Hash"] = new BymlU32(Murmur3.Hash32(name)) };

    string Dump()
    {
        string dump = SyntheticDump.Write(Path.Combine(_root, "dump"));
        void Game(string path, byte[] data)
        {
            string file = Path.Combine(dump, "romfs", path);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllBytes(file, data);
        }
        Game("GameData/GameDataList.Product.100.byml", BymlWriter.Dump(new Dictionary<string, object?>
        {
            ["Data"] = new Dictionary<string, object?>
            {
                ["Bool"] = new List<object?> { Row("Story_Done"), Row("Hidden_Flag") },
                ["Int"] = new List<object?> { Row("Shop_SelectItemIndex") },
                ["Enum"] = new List<object?> { Row("Time_Of_Day") },
                ["Struct"] = new List<object?> { Row("PlayerStatus") },
            },
        }));
        var talker = new FlowActor("GameDataActor", "", "", ["EventTriggerSetGameDataBool"], [], []);
        Game("Event/EventFlow/Flags_Talk.bfevfl", SyntheticEventFlow.Write(new EventFile("Flags_Talk",
            [new Flowchart("Flags_Talk", [talker],
                [new ActionEvent("Set", -1, 0, "EventTriggerSetGameDataBool", [new("GameDataName", "Story_Done"), new("Other", "NotAFlag")])],
                [new("Talk", 0, [])])], [])));
        // A tree that names an Int flag by a constant.
        Game("AI/Loose.event.root.ainb", SyntheticAinb.Write("OneShotSetNonStructGameDataInt", "GameDataFullName", "Shop_SelectItemIndex"));
        // A map placement whose presence names a flag.
        Game("Banc/Test/Test_Static.bcett.byml", BymlWriter.Dump(new Dictionary<string, object?>
        {
            ["Actors"] = new List<object?>
            {
                new Dictionary<string, object?> { ["Presence"] = new Dictionary<string, object?> { ["FlagName"] = "Time_Of_Day" } },
            },
        }));
        return dump;
    }

    [Fact]
    public void CatalogHoldsEveryFlagOfTheListThatAnyTextNamesWithItsKindAndGroup()
    {
        string project = Path.Combine(_root, "project");
        Directory.CreateDirectory(project);
        ProjectFlags.Put(project, new ProjectFlag("Mine"));
        ProjectFlags.Put(project, new ProjectFlag("Count", Number: true));
        var catalog = GameFlagCatalog.Build(DumpFolder.Open(Dump()), project, ["PlayerStatus.Life", "Sequence_IsChildhood"]);

        GameFlag Find(string name) => catalog.Flags.SingleOrDefault(item => item.Name == name) ?? throw new Xunit.Sdk.XunitException(name + " is not in " + string.Join(", ", catalog.Flags.Select(item => item.Name)));
        Assert.Equal(("bool", "game", true), (Find("Story_Done").Kind, Find("Story_Done").Group, Find("Story_Done").Listenable));
        Assert.Equal("int", Find("Shop_SelectItemIndex").Kind);
        Assert.Equal("enum", Find("Time_Of_Day").Kind);
        // A name no text gives is not offered, and "NotAFlag" is not in the list.
        Assert.DoesNotContain(catalog.Flags, item => item.Name is "Hidden_Flag" or "NotAFlag");
        // Documented struct paths come with their struct as the group.
        Assert.Equal(("int", "PlayerStatus"), (Find("PlayerStatus.Life").Kind, Find("PlayerStatus.Life").Group));
        // The mod's own flags come first.
        Assert.Equal(("bool", "this mod"), (Find("Mine").Kind, Find("Mine").Group));
        Assert.Equal("int", Find("Count").Kind);
        Assert.Equal("this mod", catalog.Flags[0].Group);
        // How many the list holds, by kind, and how many have a name.
        Assert.Equal(5, catalog.TableTotal);
        Assert.Equal(2, catalog.TableCounts["Bool"]);
        Assert.Equal(1, catalog.TableCounts["Int"]);
        Assert.Equal(3, catalog.Named);
    }

    [Fact]
    public void CatalogKindsMapTheListsPartsAndOnlySwitchesNumbersAndEnumsAreMarkedHeard()
    {
        Assert.Equal(["bool", "int", "int", "enum", "float", "expression", "struct", "array", "text"],
            new[] { "Bool", "Int", "UInt64", "Enum", "Float", "BoolExp", "Struct", "IntArray", "String64" }.Select(GameFlagCatalog.KindOf));
    }
}
