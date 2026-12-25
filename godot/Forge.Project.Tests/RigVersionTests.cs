using OcarinaForge.Import;
using Xunit;

namespace OcarinaForge.Project.Tests;

/// <summary>Which of the models a project holds are imported again when the way rigs or colours are written changes.</summary>
[Trait("Area", "Actors")]
public sealed class RigVersionTests
{
    [Fact]
    public void FindsModelsRiggedTheOldWayFromWhatTheProjectHolds()
    {
        string root = Path.Combine(Path.GetTempPath(), "forge-rig-" + Guid.NewGuid().ToString("N"));
        try
        {
            var dump = DumpFolder.Open(SyntheticDump.Write(Path.Combine(root, "dump")));
            string project = Path.Combine(root, "project");
            var files = new Dictionary<string, ManifestEntry>(StringComparer.Ordinal);
            const string bone = "bones/0/name = \"Root\"\nbones/0/scale = Vector3(1, 1, 1)\n";
            const string under = "[node name=\"Body\" type=\"MeshInstance3D\" parent=\"Skeleton\" unique_id=1]\n";
            const string beside = "[node name=\"Legs\" type=\"MeshInstance3D\" parent=\".\" unique_id=2]\n";

            void Model(string name, string scene, string? version = null, bool animated = false, params string[] meshes)
            {
                string path = ProjectPaths.ModelScene(name);
                Directory.CreateDirectory(Path.GetDirectoryName(ProjectPaths.Disk(project, path))!);
                File.WriteAllText(ProjectPaths.Disk(project, path), scene);
                files[path] = new ManifestEntry { Kind = "model", Version = version ?? ProjectPlan.TintVersion };
                if (animated) files[ProjectPaths.Animations(name)] = new ManifestEntry { Kind = "animations" };
                foreach (string mesh in meshes)
                    files[ProjectPaths.Mesh(name, mesh, 0)] = new ManifestEntry { Kind = "mesh" };
            }

            Model("Animated", bone + under, ProjectPlan.TintVersion + "|bfres-rig-binding-1", animated: true);
            Model("Unskinned", bone + under + beside, meshes: ["Body", "Legs"]);
            Model("Uneven", bone.Replace("Vector3(1, 1, 1)", "Vector3(1, 1.2, 1)") + under, meshes: ["Body"]);
            Model("Current", bone + under + beside, ProjectPlan.TintVersion + "|" + ProjectPlan.RigVersion, true, "Body", "Legs");
            Model("Static", bone + under, meshes: ["Body"]);
            // A node a person added beside the skeleton is not a mesh Forge wrote.
            Model("Edited", bone + under + beside, meshes: ["Body"]);
            Model("NoSkeleton", beside, meshes: ["Legs"]);
            // From before the game's tints were read. Any model can have one.
            Model("Untinted", beside, "bfres-uv-origin-1", meshes: ["Legs"]);

            var reuse = new Reuse(dump, new ManifestDocument { Files = files }, project);
            Assert.Equal(new[] { "Animated", "Uneven", "Unskinned", "Untinted" }, reuse.Outdated(files).Order(StringComparer.Ordinal));
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }
}
