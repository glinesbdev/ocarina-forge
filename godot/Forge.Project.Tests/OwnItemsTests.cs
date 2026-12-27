using Xunit;

namespace OcarinaForge.Project.Tests;

/// <summary>The files of the author's own items, and how one is named among the game's.</summary>
[Trait("Area", "Items")]
public sealed class OwnItemsTests : IDisposable
{
    readonly TempFolder _root = new("forge-own-items");

    public void Dispose() => _root.Dispose();

    [Fact]
    public void KeepsWhatAnItemIsMadeFromAndWhatIsDifferent()
    {
        string id = OwnItems.NewId(_root.Path, "moon disc");
        Assert.Equal("MoonDisc", id);
        OwnItems.Set(_root.Path, id, OwnItems.From, "Item_Boomerang");
        OwnItems.Set(_root.Path, id, OwnItems.Name, "Moon Disc");
        // What another part of Forge keeps in the file stays as it is.
        OwnItems.Set(_root.Path, id, "price", 40);
        Assert.Equal(new OwnItem("MoonDisc", "Item_Boomerang", "Moon Disc"), OwnItems.Read(_root.Path, id));
        OwnItems.Set(_root.Path, id, OwnItems.Name, null);
        Assert.Equal(new OwnItem("MoonDisc", "Item_Boomerang"), Assert.Single(OwnItems.All(_root.Path)));
        Assert.Equal(40, OwnItems.Root(_root.Path, id)["price"]!.GetValue<int>());
        Assert.Equal("MoonDisc2", OwnItems.NewId(_root.Path, "Moon disc"));
    }

    [Fact]
    public void AFileThatIsNotAnItemsIsNamedAndNeverWrittenOver()
    {
        OwnItems.Set(_root.Path, "Nameless", OwnItems.Name, "Nothing");
        Directory.CreateDirectory(Path.Combine(_root.Path, OwnItems.Folder, "Broken"));
        string broken = OwnItems.Disk(_root.Path, "Broken", OwnItems.File);
        File.WriteAllText(broken, "[1]");
        var warnings = new List<string>();
        Assert.Empty(OwnItems.All(_root.Path, warnings));
        Assert.Equal(["items/Broken/item.json is not an item's file.",
            "items/Nameless/item.json does not say which of the game's items it is made from (\"from\")."], warnings);
        Assert.Throws<InvalidDataException>(() => OwnItems.Set(_root.Path, "Broken", OwnItems.Name, "x"));
        Assert.Equal("[1]", File.ReadAllText(broken));
    }

    [Fact]
    public void IsNamedByItsIdAmongTheGamesItems()
    {
        OwnItem[] own = [new("MoonDisc", "Item_Boomerang")];
        // (the name seen in the game, with a mod of this id)
        Assert.Equal("Item_Mb5adcfb4_MoonDisc", OwnItems.InGame("local/r1-item", own, OwnItems.Named("MoonDisc")));
        Assert.Equal("Item_Bomb", OwnItems.InGame("local/r1-item", own, "Item_Bomb"));
        Assert.Null(OwnItems.InGame("local/r1-item", own, ":Gone"));
        Assert.Null(OwnItems.InGame("local/r1-item", own, ":not an id"));
        Assert.Equal("MoonDisc", OwnItems.IdOf(":MoonDisc"));
        Assert.Null(OwnItems.IdOf("Item_Bomb"));
        Assert.Null(OwnItems.IdOf(null));
    }
}
