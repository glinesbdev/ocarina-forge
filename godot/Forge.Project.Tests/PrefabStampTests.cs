using System.Diagnostics;
using System.Text.Json;
using OcarinaForge.Cli;
using OcarinaForge.Import;
using Xunit;
using static OcarinaForge.Project.LongshotPackage;
using Town = OcarinaForge.Import.Tests.PrefabFixture;

namespace OcarinaForge.Project.Tests;

public sealed class PrefabStampTests : IDisposable
{
    readonly string _root = Path.Combine(Path.GetTempPath(), "forge-stamp-" + Guid.NewGuid().ToString("N"));

    public PrefabStampTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        // A headless Godot may still hold a file for a moment.
        try { Directory.Delete(_root, true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    (DumpFolder Dump, PrefabRecipe Recipe) House()
    {
        string path = Town.Write(Path.Combine(_root, "dump"));
        string project = Path.Combine(_root, "project");
        Directory.CreateDirectory(project);
        File.WriteAllText(Path.Combine(project, "project.godot"), "");
        Assert.Equal(0, PrefabCommand.Run([path, "Town_Child", "Land_Town_House_A_01"], null, project, "House",
            new StringWriter(), new StringWriter()));
        return (DumpFolder.Open(path), PrefabRecipes.Load(PrefabRecipes.PathOf(project, "House")));
    }

    [Fact]
    public void SetsThePartsAboutTheMiddleOfTheBuilding()
    {
        var (dump, recipe) = House();
        var variant = PrefabStamps.Variant(recipe, "child");

        var plan = PrefabStamps.Plan(dump, variant, ModelBoxes.Read(dump));

        Assert.Empty(plan.Problems);
        Assert.Equal("child", plan.Age);
        // The meshes' boxes span x 2 to 8 and z -3 to 3 beside the origin, so the middle is 5 m along its X.
        var shell = plan.Parts.Single(part => part.Actor.Hash == Town.Shell);
        Assert.Equal(-5, shell.Local[3], 3);
        Assert.Equal(0, shell.Local[11], 3);
        var table = plan.Parts.Single(part => part.Actor.Hash == Town.Table);
        Assert.Equal(0, table.Local[3], 3);
        Assert.Equal(1, table.Local[7], 3);
        Assert.Equal(Math.Sqrt(18), plan.Radius, 3);
        Assert.Equal([PrefabStamps.Source(Town.ChildStatic, PrefabRecipes.Text(Town.BedGroup))], plan.Groups);
        Assert.DoesNotContain(plan.Parts, part => part.Actor.Hash == Town.Room);

        var indoor = PrefabStamps.Plan(dump, variant, ModelBoxes.Read(dump), indoorAreas: true);
        Assert.Equal(plan.Parts.Count + 1, indoor.Parts.Count);
        Assert.Contains(indoor.Parts, part => part.Actor.Hash == Town.Room);

        Assert.Equal("adult", PrefabStamps.Variant(recipe, "adult").Age);
        Assert.Equal("child", PrefabStamps.Variant(recipe, "").Age);
    }

    [Fact]
    public void ASourceNamesAFileAndAHashAndNewHashesAreLarge()
    {
        string text = PrefabStamps.Source(Town.ChildStatic, "000000000000010a");

        Assert.True(PrefabStamps.TryParseSource(text, out string bank, out ulong hash));
        Assert.Equal((Town.ChildStatic, Town.Anchor), (bank, hash));
        Assert.False(PrefabStamps.TryParseSource("no hash", out _, out _));
        Assert.False(PrefabStamps.TryParseSource("#1", out _, out _));
        for (int i = 0; i < 20; i++) Assert.Equal(PrefabStamps.HighBits, PrefabStamps.NewHash() & PrefabStamps.HighBits);
    }

    const string Static = "Banc/Home/Home_Child_Static.bcett.byml";
    const string Into = "Banc/Away/Away_Child_Static.bcett.byml";

    static ActorPlacement Actor(string gyaml, ulong hash, params ulong[] links) =>
        new()
        {
            Gyaml = gyaml, Hash = hash,
            SourceRecord = new Dictionary<string, object?>
            {
                ["Links"] = links.Select(to => (object?)new Dictionary<string, object?>
                {
                    ["Dst"] = new BymlU64(to), ["Gyaml"] = "Reference", ["Name"] = "Reference",
                    ["Src"] = new BymlU64(hash),
                }).ToList(),
            },
        };

    static StampedPart Part(string scope, ActorPlacement source, ulong hash, float x = 0) =>
        new("map", scope, $"{scope}/{source.Gyaml}_{hash:x}", Static, source, Into,
            PrefabStamps.HighBits | hash, [x, 0, 0]);

    static List<ulong> Targets(PrefabLinks links, StampedPart part) =>
        ((List<object?>)links.Extra[part.Hash]["Links"]!).Cast<Dictionary<string, object?>>()
            .Select(link => ((BymlU64)link["Dst"]!).Value).ToList();

    [Fact]
    public void LinksEachCopyOfAPrefabToItsOwnPartsInTheGamesOrder()
    {
        ActorPlacement bed = Actor("Obj_Bed", 2), anchor = Actor("Anchor", 3),
            request = Actor("Request", 1, 3, 2, 99);
        StampedPart[] parts =
        [
            Part("a", request, 10), Part("a", bed, 11, 1), Part("a", anchor, 12, 2),
            Part("b", request, 20, 50), Part("b", bed, 21, 51), Part("b", anchor, 22, 52),
        ];
        var warnings = new List<string>();

        var links = PrefabExport.Links(parts, warnings);

        Assert.Equal([parts[2].Hash, parts[1].Hash], Targets(links, parts[0]));
        Assert.Equal([parts[5].Hash, parts[4].Hash], Targets(links, parts[3]));
        var first = (Dictionary<string, object?>)((List<object?>)links.Extra[parts[0].Hash]["Links"]!)[0]!;
        Assert.Equal(parts[0].Hash, ((BymlU64)first["Src"]!).Value);
        Assert.Equal("Reference", first["Name"]);
        Assert.Equal(4, links.Links);
        Assert.False(links.Extra.ContainsKey(parts[1].Hash));
        Assert.Contains("Request to 0x0000000000000063 x2", Assert.Single(warnings));
    }

    [Fact]
    public void ACopyThatLostAPartDoesNotUseAnotherCopysButFindsOneMovedOut()
    {
        ActorPlacement bed = Actor("Obj_Bed", 2), request = Actor("Request", 1, 2);
        StampedPart[] without = [Part("a", request, 10), Part("b", bed, 21)];
        Assert.Equal(0, PrefabExport.Links(without, []).Links);

        StampedPart[] moved = [Part("a", request, 10), Part("b", bed, 21), Part("", bed, 31, 9)];
        var links = PrefabExport.Links(moved, []);
        Assert.Equal([moved[2].Hash], Targets(links, moved[0]));

        // A part moved out of its prefab finds the only one there is, wherever that is.
        StampedPart[] left = [Part("", request, 10), Part("a", bed, 11)];
        Assert.Equal([left[1].Hash], Targets(PrefabExport.Links(left, []), left[0]));
        // Another map's parts are never used.
        StampedPart[] apart = [Part("a", request, 10), Part("a", bed, 11) with { Map = "other" }];
        Assert.Equal(0, PrefabExport.Links(apart, []).Links);
    }

    [Fact]
    public void AWalkersReachCoversWhatItsPartsWereMovedTo()
    {
        var walker = Actor("Npc", 1, 2);
        var record = (Dictionary<string, object?>)walker.SourceRecord!;
        record["MoveRadius"] = 3f;
        record["IsPhysicsStable"] = true;
        record["Name"] = "Performer";
        record["Bakeable"] = true;

        var near = PrefabExport.Links([Part("a", walker, 10), Part("a", Actor("Anchor", 2), 11, 1)], []);
        var far = PrefabExport.Links([Part("a", walker, 10), Part("a", Actor("Anchor", 2), 11, 8)], []);

        var extra = near.Extra[PrefabStamps.HighBits | 10];
        Assert.Equal(3f, extra["MoveRadius"]);
        Assert.Equal(true, extra["IsPhysicsStable"]);
        Assert.Equal("Performer", extra["Name"]);
        Assert.False(extra.ContainsKey("Bakeable"));
        Assert.Equal(8f, far.Extra[PrefabStamps.HighBits | 10]["MoveRadius"]);
    }

    /// <summary>
    /// The Phantom Ganon room's painting riders follow rails of their own map. Placed elsewhere, each prefab node gets
    /// a copy of the rail, moved and turned as the riders were, and its riders share it.
    /// </summary>
    [Fact]
    public void APrefabsRidersGetACopyOfTheirRailMovedWithThem()
    {
        var file = new Dictionary<string, object?>
        {
            ["Rails"] = new List<object?>
            {
                new Dictionary<string, object?>
                {
                    ["Gyaml"] = "Guide", ["Hash"] = new BymlU64(0x77), ["IsClosed"] = false, ["Name"] = "Guide",
                    ["Points"] = new List<object?>
                    {
                        new Dictionary<string, object?>
                        {
                            ["Gyaml"] = "Guide", ["Hash"] = new BymlU64(0x701), ["NextDistance"] = 10f,
                            ["Translate"] = new List<object?> { 1f, 0f, 0f },
                        },
                        new Dictionary<string, object?>
                        {
                            ["Gyaml"] = "Guide", ["Hash"] = new BymlU64(0x702), ["PrevDistance"] = 10f,
                            ["Translate"] = new List<object?> { 1f, 0f, 10f },
                        },
                    },
                },
            },
        };
        ActorPlacement Rider(string gyaml, ulong hash) => new()
        {
            Gyaml = gyaml, Hash = hash, X = 1, Y = 0, Z = 0,
            SourceRecord = new Dictionary<string, object?>
            {
                ["Rails"] = new List<object?>
                {
                    new Dictionary<string, object?> { ["Dst"] = new BymlU64(0x77), ["Gyaml"] = "Reference",
                        ["Name"] = "Reference" },
                },
            },
        };
        // Each node moves its parts 100 m along x and turns them half a turn about y, as the owner's room was.
        double[] Pose(ActorPlacement source, double x) => BindPose.Matrix(x, source.Y, source.Z, 0, Math.PI, 0, 1, 1, 1);
        ActorPlacement horse = Rider("Horse", 1), ganon = Rider("Ganon", 2), lost = Rider("Lost", 3);
        ((List<object?>)((Dictionary<string, object?>)lost.SourceRecord!)["Rails"]!)[0] =
            new Dictionary<string, object?> { ["Dst"] = new BymlU64(0x99) };
        StampedPart[] parts =
        [
            Part("a", horse, 10) with { Pose = Pose(horse, 100) },
            Part("a", ganon, 11) with { Pose = Pose(ganon, 100) },
            Part("b", horse, 20) with { Pose = Pose(horse, 200) },
            Part("a", lost, 12) with { Pose = Pose(lost, 100) },
            Part("a", ganon, 13),
            Part("a", ganon, 14) with { Pose = Pose(ganon, 100), Target = Into.Replace("_Static", "_Dynamic") },
        ];
        var warnings = new List<string>();

        var result = PrefabExport.Rails(bank => bank == Static ? file : null, "mod", parts, warnings);

        Assert.Equal(2, result.Rails.Count);
        Assert.All(result.Rails, item => Assert.Equal(Into, item.Bank));
        ulong Dst(StampedPart part) =>
            ((BymlU64)((Dictionary<string, object?>)result.References[part.Hash].Single()!)["Dst"]!).Value;
        Assert.Equal(Dst(parts[0]), Dst(parts[1]));
        Assert.NotEqual(Dst(parts[0]), Dst(parts[2]));
        var first = result.Rails.Single(item => item.Rail.Hash == Dst(parts[0])).Rail;
        Assert.False(first.Replaces);
        Assert.Equal(PrefabStamps.HighBits, first.Hash & PrefabStamps.HighBits);
        Assert.Equal("Guide", first.Rail["Gyaml"]);
        var points = MapRails.Points(first.Rail);
        // The riders stood at the rail's start; turned half about y and moved to x 100, the rail runs back along -z.
        Assert.Equal([100f, 0f, 0f], points[0].Position.Select(v => MathF.Round(v, 3)).ToArray());
        Assert.Equal([100f, 0f, -10f], points[1].Position.Select(v => MathF.Round(v, 3)).ToArray());
        Assert.Equal("Guide", points[0].Extra!["Gyaml"]);
        Assert.Equal(10f, (float)((Dictionary<string, object?>)((List<object?>)first.Rail["Points"]!)[0]!)["NextDistance"]!,
            3);
        Assert.NotEqual(0x701UL, points[0].Hash);
        Assert.Equal("Reference", ((Dictionary<string, object?>)result.References[parts[0].Hash][0]!)["Name"]);
        // A rail the file lacks, a part whose rail was set in the editor, and one bound for a dynamic file get none.
        Assert.False(result.References.ContainsKey(parts[3].Hash));
        Assert.False(result.References.ContainsKey(parts[4].Hash));
        Assert.False(result.References.ContainsKey(parts[5].Hash));
        string warning = Assert.Single(warnings);
        Assert.Contains("Lost (Banc/Home/Home_Child_Static.bcett.byml has no rail 0x0000000000000099)", warning);
        Assert.Contains("Ganon (its rail is set in the editor)", warning);
        Assert.Contains("Ganon (only a map's static file holds rails)", warning);
    }

    /// <summary>A number below 2^63, which a patch would add with the wrong type.</summary>
    const ulong Module = 0x4c41aba686208b63;

    /// <summary>
    /// A map file with a bed, its event request, the group that ties them with a module of its own, and lists naming
    /// them together, beside an empty map.
    /// </summary>
    DumpFolder Grouped(bool targetHasGroups = true)
    {
        string dump = SyntheticDump.Write(Path.Combine(_root, "grouped"));
        static Dictionary<string, object?> Member(ulong hash, string id) => new()
        {
            ["Id"] = id, ["Path"] = id, ["Reference"] = new BymlU64(hash),
        };
        static List<object?> Hashes(params ulong[] hashes) =>
            hashes.Select(hash => (object?)new BymlU64(hash)).ToList();
        Write(dump, Static, new Dictionary<string, object?>
        {
            ["Actors"] = new List<object?> { Placement("Obj_Bed", 2), Placement("Request", 1) },
            ["AiGroups"] = new List<object?>
            {
                new Dictionary<string, object?>
                {
                    ["Hash"] = new BymlU64(7), ["Logic"] = "Logic/Module/Common_Bed/Common_Bed_1a.logic.module.ain",
                    ["References"] = new List<object?>
                    {
                        Member(2, "Bed_1"),
                        new Dictionary<string, object?>
                        {
                            ["Id"] = "AiGroup", ["InstanceName"] = "Warp_1",
                            ["Logic"] = "Logic/Module/Warp/Warp_1.logic.module.ain", ["Path"] = "_1/AiGroup",
                            ["Reference"] = new BymlU64(Module),
                        },
                        Member(1, "Request_1"),
                    },
                },
            },
            // The second list also names a placement no copy here has, and the third none of the group.
            ["SimultaneousGroups"] = new List<object?> { Hashes(2, 1) },
            ["FarDeleteGroups"] = new List<object?> { Hashes(2, 1, 5), Hashes(2, 6) },
        });
        var into = new Dictionary<string, object?> { ["Actors"] = new List<object?>() };
        if (targetHasGroups)
            foreach (string key in new[] { "AiGroups", "SimultaneousGroups", "FarDeleteGroups" })
                into[key] = new List<object?>();
        Write(dump, Into, into);
        return DumpFolder.Open(dump);
    }

    static void Write(string dump, string path, Dictionary<string, object?> root)
    {
        string file = Path.Combine(dump, "romfs", path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllBytes(file, BymlWriter.Dump(root));
    }

    static Dictionary<string, object?> Placement(string actor, ulong hash, params ulong[] links)
    {
        var placement = new Dictionary<string, object?> { ["Gyaml"] = actor, ["Hash"] = new BymlU64(hash) };
        if (links.Length > 0)
            placement["Links"] = links.Select(to => (object?)new Dictionary<string, object?>
            {
                ["Dst"] = new BymlU64(to), ["Gyaml"] = "Reference", ["Name"] = "Reference", ["Src"] = new BymlU64(hash),
            }).ToList();
        return placement;
    }

    [Fact]
    public void AddsAGroupForEachCopyThatHasEveryMember()
    {
        var dump = Grouped();
        ActorPlacement bed = Actor("Obj_Bed", 2), request = Actor("Request", 1);
        StampedPart[] parts = [Part("a", bed, 11), Part("a", request, 10), Part("b", bed, 21)];
        StampedGroup[] wanted = [new("map", "a", Static, 7), new("map", "b", Static, 7), new("map", "c", Static, 7)];
        var warnings = new List<string>();

        var groups = PrefabExport.Groups(dump, "local/test", wanted, parts, warnings);

        var (bank, group) = Assert.Single(groups);
        Assert.Equal((Into, "Common_Bed_1a", false), (bank, group.Module, group.Creates));
        Assert.Equal(PrefabStamps.HighBits, group.Hash & PrefabStamps.HighBits);
        Assert.Equal(group.Hash, ((BymlU64)group.Group["Hash"]!).Value);
        var references = ((List<object?>)group.Group["References"]!).Cast<Dictionary<string, object?>>().ToList();
        var numbers = references.Select(reference => ((BymlU64)reference["Reference"]!).Value).ToList();
        Assert.Equal([parts[0].Hash, parts[1].Hash], [numbers[0], numbers[2]]);
        Assert.Equal(["Bed_1", "AiGroup", "Request_1"], references.Select(reference => (string)reference["Id"]!));
        // The module stays itself, under a number of its own that a patch gives the game's type.
        Assert.Equal("Warp_1", references[1]["InstanceName"]);
        Assert.Equal(PrefabStamps.HighBits, numbers[1] & PrefabStamps.HighBits);
        Assert.NotEqual(Module, numbers[1]);
        var again = (List<object?>)PrefabExport.Groups(dump, "local/test", wanted, parts, []).Single()
            .Group.Group["References"]!;
        Assert.Equal(numbers[1], ((BymlU64)((Dictionary<string, object?>)again[1]!)["Reference"]!).Value);
        // The second copy has the bed and no request, and the third no part at all, which asks for nothing.
        Assert.Contains("not every member is placed (Request)", Assert.Single(warnings));
        Assert.Equal(group.Hash,
            PrefabExport.Groups(dump, "local/test", wanted, parts, []).Single().Group.Hash);
    }

    [Fact]
    public void SaysWhichGroupsAreOffThoughEveryMemberIsPlaced()
    {
        var dump = Grouped();
        ActorPlacement bed = Actor("Obj_Bed", 2), request = Actor("Request", 1);
        // "a" has every member and leaves the group off, and "b" lacks the request. A part moved out of every prefab
        // node belongs to none, and a node of another map asking for the group says nothing of this one.
        StampedPart[] parts = [Part("a", bed, 11), Part("a", request, 10), Part("b", bed, 21), Part("", bed, 41),
            Part("", request, 40)];
        var warnings = new List<string>();

        PrefabExport.GroupsLeftOff(dump, [new("other", "c", Static, 7)], parts, warnings);

        // Another node of the same map that adds the group, as a second Well room does, leaves nothing to say.
        var none = new List<string>();
        PrefabExport.GroupsLeftOff(dump, [new("map", "c", Static, 7)],
            [.. parts, Part("c", bed, 31), Part("c", request, 30)], none);
        Assert.Empty(none);
        Assert.Equal("a: a logic group is off though every member is placed, so the game runs none of that logic (a "
            + "door such a group opens stays shut): Common_Bed_1a (Obj_Bed, Request). Turn on those the parts need in "
            + "the prefab's settings.", Assert.Single(warnings));
    }

    [Fact]
    public void NamesGroupsOfOneNameOnceWithHowMany()
    {
        string root = SyntheticDump.Write(Path.Combine(_root, "gimmicks"));
        static Dictionary<string, object?> Group(ulong hash, ulong member) => new()
        {
            ["Hash"] = new BymlU64(hash), ["Logic"] = "Logic/Module/Gimmick/Gimmick_Web_1a.logic.module.ain",
            ["References"] = new List<object?>
            {
                new Dictionary<string, object?> { ["Id"] = "Web", ["Path"] = "Web", ["Reference"] = new BymlU64(member) },
            },
        };
        Write(root, Static, new Dictionary<string, object?>
        {
            ["Actors"] = new List<object?> { Placement("Web", 1), Placement("Web", 2) },
            ["AiGroups"] = new List<object?> { Group(7, 1), Group(8, 2) },
        });
        var warnings = new List<string>();

        PrefabExport.GroupsLeftOff(DumpFolder.Open(root), [],
            [Part("a", Actor("Web", 1), 11), Part("a", Actor("Web", 2), 12)], warnings);

        Assert.Contains("2 logic groups are off", Assert.Single(warnings));
        Assert.Contains("): Gimmick_Web_1a (Web) x2. Turn on", warnings[0]);
    }

    [Fact]
    public void SaysWhenACopyHasPartsButNoneOfItsGroups()
    {
        var dump = Grouped();
        StampedPart[] parts = [Part("a", Actor("Obj_Post", 9), 11)];
        // The second node has no part left, and so asks for nothing.
        StampedGroup[] wanted = [new("map", "a", Static, 7), new("map", "b", Static, 7)];
        var warnings = new List<string>();

        Assert.Empty(PrefabExport.Groups(dump, "local/test", wanted, parts, warnings));

        // Members that no map holds are named by what the group's own file places there.
        Assert.Equal("a: the logic group Common_Bed_1a is left out, because not every member is placed "
            + "(Obj_Bed, Request).", Assert.Single(warnings));
    }

    [Fact]
    public void SaysWhichNewPlacementsLackAGroupOrEveryLinkTheGameGivesThem()
    {
        string root = SyntheticDump.Write(Path.Combine(_root, "linked"));
        Write(root, Static, new Dictionary<string, object?>
        {
            ["Actors"] = new List<object?>
            {
                Placement("Boss", 1, 9), Placement("Boss", 2, 9),
                // Not every one of these has a link, and the other is placed only once.
                Placement("Rock", 3, 9), Placement("Rock", 4), Placement("Only", 5, 9),
            },
        });
        var dump = DumpFolder.Open(root);
        float[] zero = [0, 0, 0], one = [1, 1, 1];
        var waits = new Dictionary<string, object?> { ["IsIntendedForEventAppear"] = true };
        var stays = new Dictionary<string, object?> { ["IsIntendedForEventAppear"] = false };
        PlacementAddition Add(string actor, ulong hash, Dictionary<string, object?>? parameters = null,
            Dictionary<string, object?>? extra = null) => new(hash, actor, zero, zero, one, parameters, Extra: extra);
        List<string> Check(BankChanges? change, params PlacementAddition[] added)
        {
            var changes = new Dictionary<string, BankChanges>();
            if (change is not null) changes.Add(Into, change);
            var warnings = new List<string>();
            NewPlacements.Check(dump, new Dictionary<string, List<PlacementAddition>> { [Into] = [.. added] }, changes,
                warnings);
            return warnings;
        }

        var bare = Check(null, Add("Boss", 10, waits), Add("Boss", 11, stays), Add("Rock", 12), Add("Only", 13),
            Add("Unplaced", 14));

        Assert.Equal(2, bare.Count);
        Assert.Contains("they may never appear: Boss.", bare[0]);
        Assert.Contains("or at all: Boss x2.", bare[1]);

        // A link from the game or the user's own, and a group that holds the one that waits.
        var tied = new BankChanges();
        tied.Links.Add(new PlacementLink(11, 10, false));
        tied.Groups.Add(new GroupAddition(20, "Room", new Dictionary<string, object?>
        {
            ["References"] = new List<object?>
            {
                new Dictionary<string, object?> { ["Reference"] = new BymlU64(10) },
            },
        }));
        var links = new Dictionary<string, object?> { ["Links"] = Placement("Boss", 10, 11)["Links"] };
        Assert.Empty(Check(tied, Add("Boss", 10, waits, links), Add("Boss", 11)));

        // A rail to follow is not a link.
        var rail = new BankChanges();
        rail.Links.Add(new PlacementLink(10, 30, true));
        Assert.Contains("or at all: Boss.", Assert.Single(Check(rail, Add("Boss", 10))));
    }

    [Fact]
    public void NamesAGroupsPartsTogetherAsTheGameDoes()
    {
        var dump = Grouped();
        ActorPlacement bed = Actor("Obj_Bed", 2), request = Actor("Request", 1);
        StampedPart[] parts = [Part("a", bed, 11), Part("a", request, 10), Part("b", bed, 21)];
        var groups = PrefabExport.Groups(dump, "local/test", [new("map", "a", Static, 7)], parts, []);

        var lists = PrefabExport.Lists(dump, parts, groups);

        // The whole list, and the members of one that holds the group; not a list the other copy has only a part of.
        Assert.Equal(["SimultaneousGroups", "FarDeleteGroups"], lists.Select(item => item.List.Key));
        Assert.All(lists, item => Assert.Equal((Into, false), (item.Bank, item.List.Creates)));
        Assert.All(lists, item => Assert.Equal([parts[0].Hash, parts[1].Hash], item.List.Members));
        // Without the group, only a list whose every member is placed comes.
        Assert.Equal("SimultaneousGroups", Assert.Single(PrefabExport.Lists(dump, parts, [])).List.Key);
    }

    [Fact]
    public void WritesNewPlacementsWithTheirLinksAndTheGroupAsPatches()
    {
        var dump = Grouped(targetHasGroups: false);
        ActorPlacement bed = Actor("Obj_Bed", 2), request = Actor("Request", 1, 2);
        StampedPart[] parts = [Part("a", bed, 11), Part("a", request, 10)];
        var links = PrefabExport.Links(parts, []);
        var groups = PrefabExport.Groups(dump, "local/test", [new("map", "a", Static, 7)], parts, []);
        Assert.True(Assert.Single(groups).Group.Creates);
        var changes = new BankChanges();
        changes.Groups.Add(groups[0].Group);
        changes.Lists.AddRange(PrefabExport.Lists(dump, parts, groups).Select(item => item.List));
        var extra = new Dictionary<string, object?>(links.Extra[parts[1].Hash])
        {
            ["Presence"] = new Dictionary<string, object?>
            {
                ["FlagName"] = "Home_Flag", ["IsCheckLazy"] = false, ["IsNegation"] = true,
            },
        };
        float[] zero = [0, 0, 0], one = [1, 1, 1];
        var additions = new Dictionary<string, List<PlacementAddition>>
        {
            [Into] =
            [
                new(parts[0].Hash, "Obj_Bed", zero, zero, one),
                new(parts[1].Hash, "Request", zero, zero, one, Extra: extra),
            ],
        };
        string mods = Path.Combine(_root, "mods");

        Assert.True(WriteFolder(mods, "local/test", "test", new Dictionary<string, List<PlacementEdit>>(),
            additions, changes: new Dictionary<string, BankChanges> { [Into] = changes }));

        string patches = Path.Combine(mods, "test", "patches", Into);
        using var main = JsonDocument.Parse(File.ReadAllBytes(patches + ".json"));
        var added = main.RootElement.GetProperty("placements").EnumerateArray()
            .Single(op => op.GetProperty("value").GetProperty("Gyaml").GetString() == "Request")
            .GetProperty("value");
        Assert.Equal(parts[0].Hash, added.GetProperty("Links")[0].GetProperty("Dst").GetUInt64());
        Assert.Equal("Home_Flag", added.GetProperty("Presence").GetProperty("FlagName").GetString());
        // A new hash this large gets the game's unsigned type by itself; the retype says so all the same.
        using var later = JsonDocument.Parse(File.ReadAllBytes(patches + ".later.json"));
        Assert.Contains(later.RootElement.GetProperty("placements").EnumerateArray(), op =>
            op.GetProperty("path").GetString() == "Links/0/Dst" && op.GetProperty("type").GetString() == "uint64");
        using var grouped = JsonDocument.Parse(File.ReadAllBytes(patches + ".groups.json"));
        var ops = grouped.RootElement.GetProperty("ops").EnumerateArray().ToList();
        // The file has none of the three lists, so each is made with its first item.
        Assert.Equal(["AiGroups", "FarDeleteGroups", "SimultaneousGroups"],
            ops.Select(op => op.GetProperty("path").GetString()));
        Assert.Equal(parts[0].Hash,
            ops[0].GetProperty("value")[0].GetProperty("References")[0].GetProperty("Reference").GetUInt64());
        Assert.Equal([parts[0].Hash, parts[1].Hash],
            ops[2].GetProperty("value")[0].EnumerateArray().Select(member => member.GetUInt64()));

        // A build from before profiles is not given groups.
        var notes = new List<string>();
        string older = Path.Combine(_root, "game");
        Directory.CreateDirectory(Path.Combine(older, "romfs"));
        Assert.True(WriteFolder(Path.Combine(older, "mods"), "local/test", "test",
            new Dictionary<string, List<PlacementEdit>>(), additions,
            changes: new Dictionary<string, BankChanges> { [Into] = changes }, notes: notes));
        Assert.Empty(Directory.GetFiles(older, "*.groups.json", SearchOption.AllDirectories));
        Assert.Contains(notes, note => note.StartsWith("1 logic group is not exported"));
    }

    [Fact]
    public void CarriesAPlacementGroupThatAFlagMovesWithItsMembers()
    {
        // The Well's water: a plane and the actor that moves it, one group that the ocarina's flag drives. A second
        // group has a member no copy placed.
        string dumpPath = SyntheticDump.Write(Path.Combine(_root, "moving"));
        static Dictionary<string, object?> Member(string actor, ulong hash, ulong guid, int id) => new()
        {
            ["Gyaml"] = actor, ["Hash"] = new BymlU64(hash), ["Translate"] = new List<object?> { 0f, 0f, 0f },
            ["Phive"] = new Dictionary<string, object?>
            {
                ["Placement"] = new Dictionary<string, object?>
                {
                    ["GroupGUID"] = new BymlU64(guid), ["GroupID"] = id, ["ID"] = new BymlU64(hash),
                },
            },
        };
        static List<object?> Trans(float x, float y, float z) => [x, y, z];
        static Dictionary<string, object?> Group(ulong guid, int id, float y) => new()
        {
            ["GroupGUID"] = new BymlU64(guid), ["GroupID"] = id, ["ParentGroupGUID"] = new BymlU64(0),
            ["ParentLocalID"] = -1, ["Rot"] = Trans(0, 0, 1.5707964f), ["Trans"] = Trans(1, y, 3),
            ["Type"] = "ResidentMoveTo",
            ["TypeData"] = new Dictionary<string, object?>
            {
                ["MoveSpeed"] = 0.7f, ["RotateBasedMoving"] = false,
                ["Transforms"] = new List<object?>
                {
                    new Dictionary<string, object?> { ["Rot"] = Trans(0, 0, 1.5707964f), ["Trans"] = Trans(1, y, 3) },
                    new Dictionary<string, object?> { ["Rot"] = Trans(0, 0, 1.5707964f), ["Trans"] = Trans(1, y - 2, 3) },
                },
            },
        };
        static Dictionary<string, object?> Row(ulong guid) => new()
        {
            ["GameDataPath"] = "Work/GameData/Entity/Well_Lowered.gmdentity.json?Well_Lowered",
            ["GameDataType"] = "Bool", ["PlgGuid"] = new BymlU64(guid),
        };
        Write(dumpPath, Static, new Dictionary<string, object?>
        {
            ["Actors"] = new List<object?>
            {
                Member("Obj_WaterPlane", 0x31, 0x900, 8929), Member("GroundControlActor_ResidentMoveTo", 0x32, 0x900, 8929),
                Member("Obj_WaterPlane", 0x33, 0x901, 8930), Member("GroundControlActor_ResidentMoveTo", 0x34, 0x901, 8930),
            },
            ["PhiveHeader"] = new Dictionary<string, object?>
            {
                ["PlacementGroups"] = new List<object?> { Group(0x900, 8929, 100), Group(0x901, 8930, 90) },
            },
            ["PlgGdTable"] = new List<object?> { Row(0x900), Row(0x901) },
        });
        // The map it goes into has a group of the same number already, and no table of flags.
        Write(dumpPath, Into, new Dictionary<string, object?>
        {
            ["Actors"] = new List<object?>(),
            ["PhiveHeader"] = new Dictionary<string, object?>
            {
                ["PlacementGroups"] = new List<object?> { Group(0x777, 8929, 0) },
            },
        });
        var dump = DumpFolder.Open(dumpPath);
        StampedPart Placed(string actor, ulong hash, double x, double y, double z, ulong to) =>
            new("map", "well", $"well/{actor}_{hash:x}", Static,
                new ActorPlacement { Gyaml = actor, Hash = hash, X = x, Y = y, Z = z }, Into,
                PrefabStamps.HighBits | to, [(float)(x + 10), (float)y, (float)z]);
        StampedPart[] parts =
        [
            Placed("Obj_WaterPlane", 0x31, 1, 100, 3, 1), Placed("GroundControlActor_ResidentMoveTo", 0x32, 4, 120, 6, 2),
            Placed("GroundControlActor_ResidentMoveTo", 0x34, 7, 110, 9, 4),
        ];
        var warnings = new List<string>();

        var placed = PrefabExport.PlacementGroups(dump, "local/test", parts, warnings);

        var (bank, group) = Assert.Single(placed.Groups);
        Assert.Equal(Into, bank);
        // After the map's own group, under a number it has free, and moved as far as the prefab.
        Assert.Equal((1, GroupHeader.List, 0, true), (group.Index, group.Header, group.RowIndex, group.CreatesRows));
        Assert.Equal(8930, group.Group["GroupID"]);
        Assert.Equal(group.Guid, ((BymlU64)group.Group["GroupGUID"]!).Value);
        Assert.Equal(PrefabStamps.HighBits, group.Guid & PrefabStamps.HighBits);
        Assert.Equal([11f, 100f, 3f], (List<object?>)group.Group["Trans"]!);
        var moves = ((List<object?>)((Dictionary<string, object?>)group.Group["TypeData"]!)["Transforms"]!)
            .Cast<Dictionary<string, object?>>().Select(move => (List<object?>)move["Trans"]!).ToList();
        Assert.Equal([[11f, 100f, 3f], [11f, 98f, 3f]], moves);
        var row = Assert.Single(group.Rows);
        Assert.Equal(group.Guid, ((BymlU64)row["PlgGuid"]!).Value);
        Assert.Equal("Bool", row["GameDataType"]);
        // Its members name it; the other group's plane was not placed, so that group is left out and said.
        Assert.Equal([parts[0].Hash, parts[1].Hash], group.Members);
        Assert.Equal(group.Guid, ((BymlU64)placed.Members[parts[0].Hash]["GroupGUID"]!).Value);
        Assert.Equal(8930, placed.Members[parts[1].Hash]["GroupID"]);
        Assert.False(placed.Members.ContainsKey(parts[2].Hash));
        Assert.Contains("is left out, because not every member is placed (Obj_WaterPlane)",
            Assert.Single(warnings));

        // Written at its place in the list, its uint64 of 0 named, and the table made with its row.
        var changes = new BankChanges();
        changes.PlacementGroups.Add(group);
        float[] zero = [0, 0, 0], one = [1, 1, 1];
        var additions = new Dictionary<string, List<PlacementAddition>>
        {
            [Into] = [new(parts[0].Hash, "Obj_WaterPlane", zero, zero, one)],
        };
        string mods = Path.Combine(_root, "mods");
        Assert.True(WriteFolder(mods, "local/test", "test", new Dictionary<string, List<PlacementEdit>>(),
            additions, changes: new Dictionary<string, BankChanges> { [Into] = changes }));
        using var grouped = JsonDocument.Parse(File.ReadAllBytes(
            Path.Combine(mods, "test", "patches", Into) + ".groups.json"));
        var ops = grouped.RootElement.GetProperty("ops").EnumerateArray()
            .Select(op => (op.GetProperty("op").GetString(), op.GetProperty("path").GetString(),
                op.TryGetProperty("type", out var type) ? type.GetString() : null)).ToList();
        Assert.Equal(("add", "PhiveHeader/PlacementGroups/1", null), ops[0]);
        Assert.Contains(("set", "PhiveHeader/PlacementGroups/1/ParentGroupGUID", "uint64"), ops);
        Assert.Contains(("add", "PlgGdTable", null), ops);
    }

    [Theory]
    [InlineData(10, true)]
    [InlineData(14, false)]
    public void CarriesAPlacementGroupWhoseMembersTwoPrefabsPlacedAsTheyLie(float apart, bool carried)
    {
        // Two rooms of the Well: the water plane in one prefab, the actor that moves it in the other. Placed as they
        // lie in the Well (both moved 10 in x), the group goes once; moved apart, it is left out and said why.
        string dumpPath = SyntheticDump.Write(Path.Combine(_root, $"rooms{apart}"));
        static Dictionary<string, object?> Member(string actor, ulong hash) => new()
        {
            ["Gyaml"] = actor, ["Hash"] = new BymlU64(hash), ["Translate"] = new List<object?> { 0f, 0f, 0f },
            ["Phive"] = new Dictionary<string, object?>
            {
                ["Placement"] = new Dictionary<string, object?>
                {
                    ["GroupGUID"] = new BymlU64(0x900), ["GroupID"] = 8931, ["ID"] = new BymlU64(hash),
                },
            },
        };
        Write(dumpPath, Static, new Dictionary<string, object?>
        {
            ["Actors"] = new List<object?>
            {
                Member("Obj_WaterPlane", 0x31), Member("GroundControlActor_ResidentMoveTo", 0x32),
            },
            ["PhiveHeader"] = new Dictionary<string, object?>
            {
                ["PlacementGroups"] = new List<object?>
                {
                    new Dictionary<string, object?>
                    {
                        ["GroupGUID"] = new BymlU64(0x900), ["GroupID"] = 8931, ["ParentGroupGUID"] = new BymlU64(0),
                        ["Trans"] = new List<object?> { 1f, 100f, 3f }, ["Type"] = "ResidentMoveTo",
                    },
                },
            },
        });
        Write(dumpPath, Into, new Dictionary<string, object?> { ["Actors"] = new List<object?>() });
        var dump = DumpFolder.Open(dumpPath);
        StampedPart Placed(string scope, string actor, ulong hash, double x, float by, ulong to) =>
            new("map", scope, $"{scope}/{actor}", Static,
                new ActorPlacement { Gyaml = actor, Hash = hash, X = x, Y = 100, Z = 3 }, Into,
                PrefabStamps.HighBits | to, [(float)x + by, 100f, 3f]);
        StampedPart[] parts =
        [
            Placed("room13", "Obj_WaterPlane", 0x31, 1, apart, 1),
            Placed("room01", "GroundControlActor_ResidentMoveTo", 0x32, 5, 10, 2),
            Placed("room01", "Obj_Pot", 0x40, 8, 10, 3),
        ];
        var warnings = new List<string>();

        var placed = PrefabExport.PlacementGroups(dump, "local/test", parts, warnings);

        if (carried)
        {
            var (_, group) = Assert.Single(placed.Groups);
            Assert.Equal([parts[0].Hash, parts[1].Hash], group.Members);
            Assert.Equal([11f, 100f, 3f], (List<object?>)group.Group["Trans"]!);
            Assert.Equal(2, placed.Members.Count);
            Assert.Empty(warnings);
        }
        else
        {
            Assert.Empty(placed.Groups);
            Assert.Empty(placed.Members);
            Assert.All(warnings, warning => Assert.Contains("not moved as far as this prefab", warning));
            Assert.Contains(warnings, warning => warning.StartsWith("room01:")
                && warning.Contains("Obj_WaterPlane of it is placed by room13"));
        }
    }

    [Fact]
    public void KnowsWhichValuesAnAddedItemKeepsTheTypeOf()
    {
        foreach (object? kept in new object?[] { null, true, "a", 1, 1.5f, 1L << 40, new BymlU64(1UL << 63),
            new List<object?> { 1, "a" } })
            Assert.True(PatchValues.Inferred(kept), $"{kept}");
        foreach (object? changed in new object?[] { 1u, 1L, 1.5, new BymlU64(1UL << 62), new BymlU32(1),
            new Dictionary<string, object?> { ["a"] = new BymlU32(1) } })
            Assert.False(PatchValues.Inferred(changed), $"{changed}");
    }

    const ulong Lamp = 0x501, Post = 0x502, Request = 0x503, Anchor = 0x504, Room = 0x505, Group = 0x600;
    const string HomeStatic = "Banc/Home/Home_Child_Static.bcett.byml";
    const string HomeDynamic = "Banc/Home/Home_Child_Dynamic.bcett.byml";

    /// <summary>
    /// The synthetic dump with a home map no project holds: a lamp that is the building, a post, and the bed set's like.
    /// </summary>
    static string HomeDump(string root)
    {
        string dump = SyntheticDump.Write(root);
        string romfs = Path.Combine(dump, "romfs");
        foreach (string actor in new[] { "Obj_Lamp", "Obj_Post" })
        {
            string pack = Path.Combine(romfs, "Pack", "Actor", actor + ".pack");
            Directory.CreateDirectory(Path.GetDirectoryName(pack)!);
            File.WriteAllBytes(pack, SarcArchive.Pack(new Dictionary<string, byte[]> { ["Actor/note.txt"] = [1] }));
            File.WriteAllBytes(Path.Combine(romfs, "Model", $"{actor}.{actor}.bfres"), SyntheticDump.TreeBytes());
        }
        Directory.CreateDirectory(Path.Combine(romfs, "RSDB"));
        static Dictionary<string, object?> Corner(float value) =>
            new() { ["X"] = value, ["Y"] = value, ["Z"] = value };
        File.WriteAllBytes(Path.Combine(romfs, "RSDB", "ActorInfo.Product.111.rstbl.byml"), BymlWriter.Dump(
            new List<object?>
            {
                new Dictionary<string, object?>
                {
                    ["__RowId"] = "Obj_Lamp", ["ModelAabbMin"] = Corner(-2), ["ModelAabbMax"] = Corner(2),
                },
            }));

        static Dictionary<string, object?> Place(string actor, ulong hash, float x,
            params ulong[] links)
        {
            var placement = new Dictionary<string, object?>
            {
                ["Gyaml"] = actor, ["Hash"] = new BymlU64(hash),
                ["Translate"] = new List<object?> { 100f + x, 0f, 100f },
            };
            if (links.Length > 0)
                placement["Links"] = links.Select(to => (object?)new Dictionary<string, object?>
                {
                    ["Dst"] = new BymlU64(to), ["Gyaml"] = "Reference", ["Name"] = "Reference",
                    ["Src"] = new BymlU64(hash),
                }).ToList();
            return placement;
        }
        var lamp = Place("Obj_Lamp", Lamp, 0, Anchor);
        lamp["Presence"] = new Dictionary<string, object?>
        {
            ["FlagName"] = "Home_IsLit", ["IsCheckLazy"] = false, ["IsNegation"] = false,
        };
        var anchor = Place("AnchorSleep", Anchor, 3);
        anchor["Name"] = "center";
        var post = Place("Obj_Post", Post, 1);
        post["Dynamic"] = new Dictionary<string, object?> { ["Height"] = 2 };
        Town.Bank(dump, HomeDynamic, [post], []);
        Town.Bank(dump, HomeStatic,
        [
            lamp, Place("EventRequestActor", Request, 2, Lamp, Anchor), anchor, Place("IndoorAreaBox", Room, 0),
        ],
        [
            new Dictionary<string, object?>
            {
                ["Hash"] = new BymlU64(Group),
                ["Logic"] = "Logic/Module/Common_Lamp/Common_Lamp_1a.logic.module.ain",
                ["References"] = new[] { Lamp, Request }.Select(member => (object?)new Dictionary<string, object?>
                {
                    ["Id"] = $"m{member:x}", ["Path"] = $"m{member:x}", ["Reference"] = new BymlU64(member),
                }).Append(new Dictionary<string, object?>
                {
                    ["Id"] = "AiGroup", ["InstanceName"] = "Glow_1",
                    ["Logic"] = "Logic/Module/Glow/Glow_1.logic.module.ain", ["Path"] = "_1/AiGroup",
                    ["Reference"] = new BymlU64(Module),
                }).ToList(),
            },
        ]);
        // The two are made and removed together.
        string home = Path.Combine(dump, "romfs", HomeStatic);
        var file = (Dictionary<string, object?>)Byml.Load(File.ReadAllBytes(home))!;
        file["SimultaneousGroups"] = new List<object?>
        {
            new List<object?> { new BymlU64(Lamp), new BymlU64(Request) },
        };
        File.WriteAllBytes(home, BymlWriter.Dump(file));
        return dump;
    }

    static PrefabRecipe HomeRecipe()
    {
        static PrefabPart Part(string actor, ulong hash, string bank, string layer, bool on = true) => new()
        {
            Actor = actor, Hash = PrefabRecipes.Text(hash), Bank = bank, Layer = layer, On = on,
        };
        return new PrefabRecipe
        {
            Name = "Shed",
            Variants =
            [
                new PrefabVariant
                {
                    Age = "child", Map = "Banc/Home/Home_Child",
                    Origin = new PrefabSource
                    {
                        Bank = HomeStatic, Hash = PrefabRecipes.Text(Lamp), Actor = "Obj_Lamp",
                    },
                    Parts =
                    [
                        Part("Obj_Lamp", Lamp, HomeStatic, "structure"),
                        Part("Obj_Post", Post, HomeDynamic, "fixtures"),
                        Part("EventRequestActor", Request, HomeStatic, "gameplay"),
                        Part("AnchorSleep", Anchor, HomeStatic, "gameplay"),
                        Part("IndoorAreaBox", Room, HomeStatic, "gameplay", on: false),
                    ],
                    Groups =
                    [
                        new PrefabGroup
                        {
                            Bank = HomeStatic, Hash = PrefabRecipes.Text(Group), Logic = "Common_Lamp", On = true,
                        },
                    ],
                },
            ],
        };
    }

    [Fact]
    public async Task HeadlessPlacingAndExportingAddAPrefabToAnotherMap()
    {
        string dump = HomeDump(Path.Combine(_root, "dump"));
        string? godot = Environment.GetEnvironmentVariable("GODOT") ?? Environment.GetEnvironmentVariable("GODOT_BIN");
        if (string.IsNullOrEmpty(godot) || !File.Exists(godot))
        {
            if (Environment.GetEnvironmentVariable("REQUIRE_GODOT") == "1") Assert.Fail("Set GODOT to Godot .NET.");
            return;
        }
        string project = Path.Combine(_root, "project");
        string map = FieldLoader.DefaultBanc[..^3];
        var log = new System.Collections.Concurrent.ConcurrentQueue<string>();
        Assert.True(Generator.BuildSelected(dump, project, [map], godot, ProjectScaffold.FindTemplate(null),
            log.Enqueue) == 0, string.Join(Environment.NewLine, log));
        PrefabRecipes.Save(project, HomeRecipe());

        async Task<string> Godot(params string[] arguments)
        {
            var start = new ProcessStartInfo(godot) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (string argument in new[] { "--headless", "--path", project, "--" }.Concat(arguments))
                start.ArgumentList.Add(argument);
            using var process = Process.Start(start)!;
            var streams = await Task.WhenAll(process.StandardOutput.ReadToEndAsync(), process.StandardError.ReadToEndAsync());
            await process.WaitForExitAsync();
            string output = string.Concat(streams);
            Assert.True(process.ExitCode == 0, output);
            return output;
        }

        var paths = MapPaths.ForBanc(map);
        string scene = ProjectPaths.Disk(project, paths.Scene);
        string before = File.ReadAllText(scene);
        // Twice: each copy is its own.
        string first = await Godot("--place-prefab", "Shed", "--map", paths.Scene, "--at", "5,6,7");
        // The recipe has no adult variant.
        string second = await Godot("--place-prefab", "Shed", "--map", paths.Scene, "--at", "-20,6,7", "--age",
            "adult");

        Assert.Contains("Shed: 4 parts of the child variant, 2 of them markers", first);
        Assert.Contains("Home_IsLit", first);
        Assert.DoesNotContain("has no child variant", first);
        Assert.Contains("The recipe has no adult variant, so the child one is used.", second);
        string after = File.ReadAllText(scene);
        Assert.Contains("metadata/ocarina_prefab = \"Shed\"", after);
        Assert.Contains("type=\"Marker3D\"", after);
        // The map still takes its actors from their own scene, and was kept as it was before.
        Assert.Contains(paths.Actors, after);
        Assert.True(after.Length < before.Length + 20_000, "the saved map holds more than the placed prefabs");
        Assert.Equal(2, Directory.GetFiles(Path.Combine(project, Backups.Folder), Path.GetFileName(scene),
            SearchOption.AllDirectories).Length);
        Assert.Equal(["Obj_Lamp", "Obj_Post"], ManifestStore.LoadRequest(project).LibraryActors);

        string mods = Path.Combine(_root, "mods");
        string export = await Godot("--export-longshot", mods, "--mod-id", "local/shed", "--remove-actors");

        Assert.Contains("Added 8 prefab parts to ", export);
        Assert.Contains("Common_Lamp_1a", export);
        Assert.DoesNotContain("the mod removes", export);
        var added = new Dictionary<ulong, (string File, JsonElement Value)>();
        var groups = new List<JsonElement>();
        var together = new List<JsonElement>();
        var retyped = new List<ulong>();
        foreach (string file in Directory.GetFiles(Path.Combine(mods, "shed", "patches"), "*.json",
            SearchOption.AllDirectories))
        {
            using var patch = JsonDocument.Parse(File.ReadAllBytes(file));
            if (patch.RootElement.TryGetProperty("ops", out var ops))
            {
                // The synthetic map has neither list, so the first item of each makes it.
                foreach (var op in ops.EnumerateArray())
                {
                    var value = op.GetProperty("value").Clone();
                    string at = op.GetProperty("path").GetString()!;
                    var into = at.StartsWith("AiGroups", StringComparison.Ordinal) ? groups : together;
                    bool made = !at.EndsWith("/-", StringComparison.Ordinal);
                    Assert.Equal(made, into.Count == 0);
                    if (made) into.AddRange(value.EnumerateArray());
                    else into.Add(value);
                }
                continue;
            }
            foreach (var op in patch.RootElement.GetProperty("placements").EnumerateArray())
            {
                ulong hash = Convert.ToUInt64(op.GetProperty("hash").GetString(), 16);
                if (op.GetProperty("op").GetString() == "add")
                    added.Add(hash, (Path.GetFileName(file), op.GetProperty("value").Clone()));
                else if (op.GetProperty("path").GetString()!.EndsWith("/Dst")) retyped.Add(hash);
            }
        }

        Assert.Equal(8, added.Count);
        Assert.All(added.Keys, hash => Assert.Equal(PrefabStamps.HighBits, hash & PrefabStamps.HighBits));
        List<ulong> Of(string actor) => added.Where(pair => pair.Value.Value.GetProperty("Gyaml").GetString() == actor)
            .Select(pair => pair.Key).ToList();
        // Each part goes in the kind of file its placement is in.
        Assert.All(Of("Obj_Post"), hash => Assert.Contains("_Dynamic", added[hash].File));
        Assert.All(Of("Obj_Lamp"), hash => Assert.Contains("_Static", added[hash].File));
        Assert.All(Of("Obj_Post"), hash =>
            Assert.Equal(2, added[hash].Value.GetProperty("Dynamic").GetProperty("Height").GetInt32()));
        Assert.All(Of("Obj_Lamp"), hash =>
            Assert.Equal("Home_IsLit", added[hash].Value.GetProperty("Presence").GetProperty("FlagName").GetString()));

        // Each copy's request leads to its own lamp and anchor, 25 m from the other's.
        float X(ulong hash) => added[hash].Value.GetProperty("Translate")[0].GetSingle();
        foreach (ulong request in Of("EventRequestActor"))
        {
            var to = added[request].Value.GetProperty("Links").EnumerateArray()
                .Select(link => link.GetProperty("Dst").GetUInt64()).ToList();
            Assert.Equal(["Obj_Lamp", "AnchorSleep"],
                to.Select(hash => added[hash].Value.GetProperty("Gyaml").GetString()));
            Assert.All(to, hash => Assert.InRange(Math.Abs(X(hash) - X(request)), 0, 4));
            Assert.Contains(request, retyped);
        }
        // The parts stand about the lamp as they did at home, around the point the prefab was placed at.
        var lamps = Of("Obj_Lamp").Select(X).Order().ToList();
        Assert.Equal(-20, lamps[0], 3);
        Assert.Equal(5, lamps[1], 3);
        Assert.Equal([6f, 7f], added[Of("Obj_Lamp")[0]].Value.GetProperty("Translate").EnumerateArray().Skip(1)
            .Select(value => value.GetSingle()));

        Assert.Equal(2, groups.Count);
        foreach (var group in groups)
        {
            var references = group.GetProperty("References").EnumerateArray().ToList();
            var members = references.Take(2)
                .Select(reference => reference.GetProperty("Reference").GetUInt64()).ToList();
            Assert.Equal(["Obj_Lamp", "EventRequestActor"],
                members.Select(hash => added[hash].Value.GetProperty("Gyaml").GetString()));
            Assert.InRange(Math.Abs(X(members[0]) - X(members[1])), 0, 4);
            Assert.Equal("Glow_1", references[2].GetProperty("InstanceName").GetString());
            // Each copy's list names its own two.
            Assert.Contains(together, list => list.EnumerateArray().Select(member => member.GetUInt64())
                .SequenceEqual(members));
        }
        Assert.Equal(2, together.Count);
        // Each copy's module has a number of its own.
        Assert.Equal(2, groups.Select(group => group.GetProperty("References")[2].GetProperty("Reference")
            .GetUInt64()).Distinct().Count());
        Assert.All(Of("AnchorSleep"), hash =>
            Assert.Equal("center", added[hash].Value.GetProperty("Name").GetString()));
    }

    [Fact]
    public async Task ABuildThatWritesAMapAgainKeepsItsPlacedPrefabs()
    {
        string dump = HomeDump(Path.Combine(_root, "dump"));
        string? godot = Environment.GetEnvironmentVariable("GODOT") ?? Environment.GetEnvironmentVariable("GODOT_BIN");
        if (string.IsNullOrEmpty(godot) || !File.Exists(godot))
        {
            if (Environment.GetEnvironmentVariable("REQUIRE_GODOT") == "1") Assert.Fail("Set GODOT to Godot .NET.");
            return;
        }
        string project = Path.Combine(_root, "project");
        string map = FieldLoader.DefaultBanc[..^3];
        var log = new System.Collections.Concurrent.ConcurrentQueue<string>();
        Assert.True(Generator.BuildSelected(dump, project, [map], godot, ProjectScaffold.FindTemplate(null),
            log.Enqueue) == 0, string.Join(Environment.NewLine, log));
        PrefabRecipes.Save(project, HomeRecipe());

        async Task<string> Godot(params string[] arguments)
        {
            var start = new ProcessStartInfo(godot) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (string argument in new[] { "--headless", "--path", project, "--" }.Concat(arguments))
                start.ArgumentList.Add(argument);
            using var process = Process.Start(start)!;
            var streams = await Task.WhenAll(process.StandardOutput.ReadToEndAsync(), process.StandardError.ReadToEndAsync());
            await process.WaitForExitAsync();
            string output = string.Concat(streams);
            Assert.True(process.ExitCode == 0, output);
            return output;
        }

        // One in the map's scene, under its actors, and one in the actors' own scene, as the dock places them.
        var paths = MapPaths.ForBanc(map);
        await Godot("--place-prefab", "Shed", "--map", paths.Scene, "--at", "5,6,7");
        await Godot("--place-prefab", "Shed", "--map", paths.Actors, "--at", "-20,6,7", "--age", "child");
        string scene = ProjectPaths.Disk(project, paths.Scene);
        string actors = ProjectPaths.Disk(project, paths.Actors);
        Assert.Contains("metadata/ocarina_prefab = \"Shed\"", File.ReadAllText(scene));
        byte[] placedActors = File.ReadAllBytes(actors);

        // An older Forge made the project, so the map is written again.
        var manifest = ManifestStore.Load(project)!;
        manifest.Importer = "older";
        ManifestStore.Save(project, manifest);
        string generate = await Godot("--generate");

        Assert.Contains($"generate map written {paths.Scene}", generate);
        Assert.Contains($"generate map {paths.Scene} kept 2 placed prefabs: Prefab_Shed, Prefab_Shed", generate);
        Assert.DoesNotContain("did not keep", generate);
        string after = File.ReadAllText(scene);
        Assert.Contains("metadata/ocarina_prefab = \"Shed\"", after);
        Assert.Contains("parent=\"Actors/Prefab_Shed\"", after);
        Assert.Contains("transform = Transform3D(1, 0, 0, 0, 1, 0, 0, 0, 1, 5, 6, 7)", after);
        Assert.Contains(paths.Actors, after);
        Assert.NotEqual(placedActors, File.ReadAllBytes(actors));

        // The prefab in the actors' scene is there, where it was put, with its parts.
        string check = await Godot("--prefabs-in", paths.Actors);
        Assert.Contains("prefabs-in Prefab_Shed Shed (-20, 6, 7) parts 4", check);
        // A copy of each scene as it was before.
        string copies = Path.Combine(project, Backups.Folder);
        Assert.Contains(Directory.GetFiles(copies, "Actors.scn", SearchOption.AllDirectories),
            file => File.ReadAllBytes(file).SequenceEqual(placedActors));

        // Another build keeps them again, once each: whether it writes the map or leaves it alone.
        await Godot("--generate");
        string twice = File.ReadAllText(scene);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(twice, "metadata/ocarina_prefab = "));
        Assert.Contains("prefabs-in Prefab_Shed Shed (-20, 6, 7) parts 4", await Godot("--prefabs-in", paths.Actors));
    }
}
