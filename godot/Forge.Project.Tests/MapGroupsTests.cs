using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

[Trait("Area", "Maps")]
public sealed class MapGroupsTests
{
    [Fact]
    public void AnExitsTriggerIsUnderItWithItsAnchors()
    {
        var exit = Placement(0xe1, "FieldAndDungeonEntranceEventRequestActor", "Gate", [10, 12, 0], links: [0xe2]);
        exit = new ActorPlacement
        {
            Gyaml = exit.Gyaml, Hash = exit.Hash, Name = exit.Name, X = exit.X, Y = exit.Y, Z = exit.Z,
            SourceRecord = new Dictionary<string, object?>(exit.SourceRecord!)
            {
                ["Dynamic"] = new Dictionary<string, object?> { ["NextBancParamNameChild"] = "HyruleCastle" },
            },
        };
        var anchor = Placement(0xe2, "DestinationAnchor", "FieldDungeonEntranceGo", [10, 0, -7]);
        var trigger = Placement(0xe3, "Area", "", [9, 0, -1], scale: [5.5, 5, 11]);
        // An area in a group with something else than the exit is not its trigger, nor one in no group with it.
        var music = Placement(0xe4, "Area", "", [0, 0, 0]);
        var npc = Placement(0xe5, "Npc_Guard", "", [0, 0, 0]);
        var other = Placement(0xe6, "Area", "", [3, 0, 3]);
        LogicGroup[] groups =
        [
            new("Banc/T/T_Child_Static.bcett.byml.zs", 0x91, "Logic/Module/Common_FieldDungeonEntranceSet/x.ain",
                [0xe3, 0xe1]),
            new("Banc/T/T_Child_Static.bcett.byml.zs", 0x92, "Logic/Module/Other/y.ain", [0xe4, 0xe1, 0xe5]),
        ];

        var markers = MapGroups.Markers([exit, anchor, trigger, music, npc, other], _ => "T", groups);

        Assert.Equal(["Exit_Gate", "Anchor_FieldDungeonEntranceGo", "Trigger_e3"], markers.Select(m => m.Name));
        var under = markers.Single(m => m.Kind == MapGroups.Trigger);
        Assert.Equal("T/Exits/Exit_Gate", under.Parent);
        Assert.Same(trigger, under.Actor);
        // Its transform is from its exit, its box's size kept: moving the exit moves where it fires.
        var world = BindPose.Multiply(exit.Matrix(), under.Matrix);
        for (int i = 0; i < 16; i++) Assert.Equal(trigger.Matrix()[i], world[i], 4);
        Assert.True(MapGroups.UnderExit(MapGroups.Trigger) && MapGroups.UnderExit(MapGroups.Anchor));
        Assert.False(MapGroups.UnderExit(MapGroups.Exit));

        // Without the map's groups, as before, an exit has its anchors alone.
        Assert.Equal(2, MapGroups.Markers([exit, anchor, trigger], _ => "T").Count);
    }

    [Fact]
    public void APlaceZoneIsAMarkerOfItsOwnNamedForItsPlace()
    {
        var zone = Placement(0x38e2, MapGroups.ZoneActor, "", [-10, 96.7, -0.9], scale: [60, 8, 67]);
        zone = new ActorPlacement
        {
            Gyaml = zone.Gyaml, Hash = zone.Hash, X = zone.X, Y = zone.Y, Z = zone.Z, Sx = 60, Sy = 8, Sz = 67,
            SourceRecord = new Dictionary<string, object?>(zone.SourceRecord!)
            {
                ["Dynamic"] = new Dictionary<string, object?> { ["Location"] = "Market" },
            },
        };
        var bare = Placement(0x77, MapGroups.ZoneActor, "", [0, 0, 0]);

        var markers = MapGroups.Markers([zone, bare], _ => "T");

        Assert.Equal(["Zone_77", "Zone_Market_38e2"], markers.Select(m => m.Name));
        var market = markers.Single(m => m.Name == "Zone_Market_38e2");
        Assert.Equal((MapGroups.Zone, "T/Places"), (market.Kind, market.Parent));
        // Its own transform, its box's size in its scale: moving and scaling the marker moves and sizes the zone.
        for (int i = 0; i < 16; i++) Assert.Equal(zone.Matrix()[i], market.Matrix[i], 4);
        Assert.False(MapGroups.UnderExit(MapGroups.Zone));
        Assert.Equal("Other", MapGroups.Of(MapGroups.Places));
    }

    static ActorPlacement Placement(ulong hash, string gyaml, string name, double[] at, ulong[]? links = null,
        double[]? scale = null)
    {
        var record = new Dictionary<string, object?> { ["Gyaml"] = gyaml, ["Hash"] = new BymlU64(hash) };
        if (links is not null)
            record["Links"] = links.Select(to => (object?)new Dictionary<string, object?>
                { ["Dst"] = new BymlU64(to), ["Gyaml"] = "Reference", ["Src"] = new BymlU64(hash) }).ToList();
        return new ActorPlacement
        {
            Gyaml = gyaml, Hash = hash, Name = name, X = at[0], Y = at[1], Z = at[2], SourceRecord = record,
            Sx = scale?[0] ?? 1, Sy = scale?[1] ?? 1, Sz = scale?[2] ?? 1,
        };
    }
}
