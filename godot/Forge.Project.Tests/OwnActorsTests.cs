using System.Text.Json.Nodes;
using Xunit;

namespace OcarinaForge.Project.Tests;

/// <summary>The files of the author's own actors, and the names Longshot gives them.</summary>
[Trait("Area", "Actors")]
public sealed class OwnActorsTests : IDisposable
{
    readonly TempFolder _root = new("forge-own-actors");

    public void Dispose() => _root.Dispose();

    [Fact]
    public void KeepsWhatAnActorIsMadeFromAndWhatIsDifferent()
    {
        string id = OwnActors.NewId(_root.Path, "pale wolf");
        Assert.Equal("PaleWolf", id);
        OwnActors.Set(_root.Path, id, OwnActors.From, "Enemy_Wolfos");
        OwnActors.Set(_root.Path, id, OwnActors.Name, "Pale \"Wolf\"");
        // What another part of Forge keeps in the file stays as it is.
        OwnActors.Set(_root.Path, id, "health", 12);
        OwnActors.Set(_root.Path, id, OwnActors.Talk, "Growl");
        Assert.Equal(new OwnActor("PaleWolf", "Enemy_Wolfos", "Pale \"Wolf\"", "Growl"), OwnActors.Read(_root.Path, id));
        OwnActors.Set(_root.Path, id, OwnActors.Talk, " ");
        OwnActors.Set(_root.Path, id, OwnActors.Name, null);
        Assert.Equal(new OwnActor("PaleWolf", "Enemy_Wolfos"), OwnActors.Read(_root.Path, id));
        Assert.Equal(12, OwnActors.Root(_root.Path, id)["health"]!.GetValue<int>());

        Assert.Equal(["PaleWolf"], OwnActors.Ids(_root.Path));
        Assert.Equal("PaleWolf2", OwnActors.NewId(_root.Path, "Pale wolf"));
    }

    [Fact]
    public void AFileThatIsNotAnActorsIsNamedAndNeverWrittenOver()
    {
        OwnActors.Set(_root.Path, "Good", OwnActors.From, "Npc_Saria");
        OwnActors.Set(_root.Path, "Nameless", OwnActors.Name, "Nobody");
        Directory.CreateDirectory(Path.Combine(_root.Path, OwnActors.Folder, "Broken"));
        string broken = OwnActors.Disk(_root.Path, "Broken", OwnActors.File);
        File.WriteAllText(broken, "{ \"from\": ");
        var warnings = new List<string>();
        Assert.Equal(["Good"], OwnActors.All(_root.Path, warnings).Select(actor => actor.Id));
        Assert.Equal(2, warnings.Count);
        Assert.Contains("actors/Broken/actor.json could not be read", warnings[0]);
        Assert.Contains("actors/Nameless/actor.json does not say", warnings[1]);
        Assert.Throws<InvalidDataException>(() => OwnActors.Set(_root.Path, "Broken", OwnActors.Name, "x"));
        Assert.Equal("{ \"from\": ", File.ReadAllText(broken));
    }

    [Theory]
    [InlineData("Enemy_Wolfos", "Enemy_")]
    [InlineData("Npc_Kokiri_Girl", "Npc_")]
    [InlineData("Wolfos", "Mod_")]
    public void IsNamedAsLongshotNamesACopy(string from, string start) =>
        // (seen in the game with a mod of this id: the first word, the FNV-1a of the mod's id, and the actor's)
        Assert.Equal($"{start}{GroundPickups.Word("local/test")}_Pale", OwnActors.GameName("local/test", new OwnActor("Pale", from)));

    [Theory]
    [InlineData("res://actors/PaleWolf/PaleWolf.tscn", "PaleWolf")]
    [InlineData("res://actors/PaleWolf/Other.tscn", null)]
    [InlineData("res://props/PaleWolf/PaleWolf.tscn", null)]
    public void KnowsAnActorByItsScene(string scene, string? id) => Assert.Equal(id, OwnActors.IdOf(scene));

    [Fact]
    public void ListsTheProjectsOwnConversations()
    {
        Assert.Empty(OwnTalks.Ids(_root.Path));
        string id = OwnTalks.NewId(_root.Path, "lost sword"), file = OwnTalks.File(_root.Path, id);
        Assert.Equal("LostSword", id);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, new JsonObject().ToJsonString());
        File.WriteAllText(OwnTalks.File(_root.Path, "not an id"), "{}");
        Assert.Equal(["LostSword"], OwnTalks.Ids(_root.Path));
        Assert.Equal("LostSword2", OwnTalks.NewId(_root.Path, "Lost sword"));
    }
}
