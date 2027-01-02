using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

[Trait("Area", "Items")]
public sealed class DropContentsTests
{
    static ActorPlacement Placed(string gyaml, params (string Key, object? Value)[] parameters) => new()
    {
        Gyaml = gyaml,
        SourceRecord = new Dictionary<string, object?>
        {
            ["Gyaml"] = gyaml,
            ["Dynamic"] = parameters.ToDictionary(pair => pair.Key, pair => pair.Value),
        },
    };

    static readonly DropContents Game = DropContents.Of([
        Placed("Obj_TBox", (DropContents.Actor, "Rupee_Red")),
        Placed("Obj_TBox", (DropContents.Actor, "Rupee_Red")),
        Placed("Obj_TBox", (DropContents.Actor, "Compass"), (DropContents.Scene, "Temple_GetCompass")),
        Placed("Obj_TBox", (DropContents.Actor, "Compass"), (DropContents.Scene, "Well_GetCompass")),
        Placed("Obj_TBox", (DropContents.Actor, "Compass"), (DropContents.Scene, "Well_GetCompass")),
        Placed("Obj_TBox", (DropContents.Actor, "Bow"), (DropContents.Scene, "Temple_GetBow")),
        Placed("Pot", (DropContents.Actor, "Rupee_Green"), (DropContents.Table, "None")),
        Placed("Pot", (DropContents.Table, "Table_Heart")),
        Placed("Pot", (DropContents.Table, "Table_Heart")),
        Placed("Grass", (DropContents.Table, "Table_Bomb")),
        Placed("Grass", (DropContents.Actor, "")),
        Placed("Door", ("Locked", true)),
        new ActorPlacement { Gyaml = "Marker" },
    ]);

    [Fact]
    public void AnActorsKindTellsWhichContentsItHas()
    {
        Assert.Equal([DropContents.Actor], Game.KeysOf("Obj_TBox", null));
        Assert.Equal([DropContents.Actor, DropContents.Table], Game.KeysOf("Pot", null));
        // An empty value is no use of the key.
        Assert.Equal([DropContents.Table], Game.KeysOf("Grass", null));
        Assert.Empty(Game.KeysOf("Door", null));
        // An actor's own parameters can have a key its kind never uses in the game.
        Assert.Equal([DropContents.Table],
            Game.KeysOf("Door", new Dictionary<string, object?> { [DropContents.Table] = "Table_Heart" }));
    }

    [Fact]
    public void AnItemsChestsAreThoseTheGameHasItInTheMostUsedFirst()
    {
        var game = DropContents.Of([
            Placed("Obj_TBox_A_02", (DropContents.Actor, "Item_Dungeon_Map")),
            Placed("Obj_TBox_A_02_NoBake", (DropContents.Actor, "Item_Dungeon_Map")),
            Placed("Obj_TBox_A_02_NoBake", (DropContents.Actor, "Item_Dungeon_Map")),
            Placed("Obj_TBox_A_01", (DropContents.Actor, DungeonKeys.SmallKey)),
            Placed("Pot", (DropContents.Actor, DungeonKeys.SmallKey)),
        ]);
        Assert.Equal(["Obj_TBox_A_02_NoBake", "Obj_TBox_A_02"], game.ChestsOf("Item_Dungeon_Map"));
        // A pot is no chest, and an item no chest holds has none.
        Assert.Equal(["Obj_TBox_A_01"], game.ChestsOf(DungeonKeys.SmallKey));
        Assert.Empty(game.ChestsOf("Rupee_Red"));
    }

    [Fact]
    public void ChoicesListTheKindsOwnValuesFirstThenTheRest()
    {
        var (own, others) = Game.Choices("Obj_TBox", DropContents.Actor);
        Assert.Equal(["Compass", "Rupee_Red", "Bow"], own);
        Assert.Equal(["Rupee_Green"], others);

        // What only chests hold is offered to a pot too: the export drops a pickup of it (GroundPickups).
        (own, others) = Game.Choices("Pot", DropContents.Actor);
        Assert.Equal(["Rupee_Green"], own);
        Assert.Equal(["Compass", "Rupee_Red", "Bow"], others);
        (own, others) = Game.Choices("Enemy", DropContents.Actor);
        Assert.Empty(own);
        Assert.Equal(["Compass", "Rupee_Red", "Bow", "Rupee_Green"], others);

        (own, others) = Game.Choices("Door", DropContents.Table);
        Assert.Empty(own);
        Assert.Equal(["Table_Heart", "None", "Table_Bomb"], others);
    }

    [Fact]
    public void TheGamesPickupsNoPlacementDropsAreOfferedToDroppers()
    {
        // A Gold Skulltula gives its token through its behaviour, so no placement drops Obj_Token_Gold.
        var game = DropContents.Of([
            Placed("Pot", (DropContents.Actor, "Obj_Rupee_Green")),
        ]).WithPickups(["Obj_Token_Gold", "Obj_Rupee_Green", "Obj_Heart"]);
        Assert.Equal(["Obj_Heart", "Obj_Token_Gold"], game.Pickups("Enemy_Octorok", DropContents.Actor));
        // A chest hands over items, and a table is no actor.
        Assert.Empty(game.Pickups("Obj_TBox", DropContents.Actor));
        Assert.Empty(game.Pickups("Enemy_Octorok", DropContents.Table));
    }

    [Fact]
    public void AChestsSceneGoesWithTheItemItWasMadeFor()
    {
        Assert.True(Game.PlaysScenes("Obj_TBox"));
        Assert.False(Game.PlaysScenes("Pot"));
        Assert.Equal(["Well_GetCompass", "Temple_GetCompass"], Game.Scenes("Compass"));
        Assert.Empty(Game.Scenes("Rupee_Red"));

        var compass = new Dictionary<string, object?>
        {
            ["DefaultDungeonRoomIndex"] = 1, [DropContents.Actor] = "Compass", [DropContents.Scene] = "Well_GetCompass",
        };
        // A rupee has no scene of its own, so the compass's goes.
        var rupee = Game.Choose(compass, DropContents.Actor, "Rupee_Red");
        Assert.Equal("Rupee_Red", rupee[DropContents.Actor]);
        Assert.False(rupee.ContainsKey(DropContents.Scene));
        Assert.Equal(1, rupee["DefaultDungeonRoomIndex"]);
        // The original is left as it was.
        Assert.Equal("Compass", compass[DropContents.Actor]);

        // A scene the game also plays for the new item stays.
        var other = new Dictionary<string, object?>(compass) { [DropContents.Scene] = "Temple_GetCompass" };
        Assert.Equal("Temple_GetCompass", Game.Choose(other, DropContents.Actor, "Compass")[DropContents.Scene]);

        // A table is not a chest's item, so its scene stays.
        Assert.Equal("Well_GetCompass", Game.Choose(compass, DropContents.Table, "Table_Heart")[DropContents.Scene]);

        Assert.Equal("Temple_GetBow", DropContents.ChooseScene(rupee, "Temple_GetBow")[DropContents.Scene]);
        Assert.False(DropContents.ChooseScene(compass, null).ContainsKey(DropContents.Scene));
        Assert.Equal("Bow", Game.Choose(null, DropContents.Actor, "Bow")[DropContents.Actor]);
    }
}
