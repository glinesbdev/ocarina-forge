using Xunit;

namespace OcarinaForge.Project.Tests;

[Trait("Area", "Maps")]
public sealed class HiddenNodesTests
{
    static string Scene(string line, params string[] hidden)
    {
        string Node(string name, string rest) => $"[node name=\"{name}\" {rest}]"
            + (hidden.Contains(name) ? line + "visible = false" : "");
        return string.Join(line, "[gd_scene format=3]", "", "[node name=\"Map\" type=\"Node3D\"]", "",
            Node("Sun", "type=\"DirectionalLight3D\" parent=\".\" unique_id=5"), "light_energy = 2.6", "",
            Node("TerrainOccluder", "type=\"OccluderInstance3D\" parent=\".\""), "",
            Node("Navigation", "parent=\".\" instance=ExtResource(\"a\")"), "",
            Node("Actors", "parent=\".\" instance=ExtResource(\"b\")"), "",
            Node("Sun2", "type=\"Node3D\" parent=\"Actors\""), "");
    }

    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    public void ANewMapHidesItsHelpersAndARebuiltOneKeepsWhatAPersonChose(string line)
    {
        string written = Scene(line);
        Assert.Equal(Scene(line, "TerrainOccluder", "Navigation"), HiddenNodes.Keep(null, written));
        Assert.Equal(written, HiddenNodes.Keep(written, written));
        Assert.Equal(Scene(line, "Sun", "Navigation"), HiddenNodes.Keep(Scene(line, "Sun", "Navigation"), written));
        // One the map did not have before starts as in a new map; one that is hidden already is left so.
        Assert.Equal(Scene(line, "Navigation"),
            HiddenNodes.Keep(Scene(line).Replace("\"Navigation\"", "\"Old\""), Scene(line, "Navigation")));
        // A part further down is not one of these.
        Assert.Equal(written, HiddenNodes.Keep(Scene(line, "Sun2"), written));
    }
}
