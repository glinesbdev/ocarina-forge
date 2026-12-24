using OcarinaForge.Project;

namespace OcarinaForge.Project.Tests;

static class BlocksCodeText
{
    /// <summary>Both generated files, the helpers first, for a test that does not mind which of them has a line.</summary>
    public static string Whole(this BlocksCode code) => code.Helpers + code.Text;
}
